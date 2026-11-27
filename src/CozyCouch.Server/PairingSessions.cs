using System.Security.Cryptography;
using CozyCouch.Core.Accounts;
using CozyCouch.Core.Remote;

namespace CozyCouch.Server;

/// <summary>
/// The pairing exchanges under way, all for the code active now: a new code, or none, drops the lot. Strangers can
/// start them, so their number is limited, both at once and per code.
/// </summary>
/// <param name="codes">The code the owner is showing, if any.</param>
internal sealed class PairingSessions(PairingCodes codes)
{
    private const int MostOpen = 8;
    private const int MostOpenPerAddress = 2;

    // Each costs this PC some arithmetic before anything is proven. A person needs a handful.
    private const int MostPerCode = 30;

    private const int SessionBytes = 16;

    private readonly Lock _gate = new();
    private readonly List<Exchange> _open = [];
    private PairingTicket? _ticket;
    private int _started;

    /// <returns>The first reply, or why there is none.</returns>
    public (PairRound1Reply? Reply, ApiErrorCode? Refusal) Start(string address, PairRound1 theirs)
    {
        if (codes.Active is not { } ticket) return (null, ApiErrorCode.NotFound);

        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(SessionBytes));
        lock (_gate)
        {
            Follow(ticket);
            if (_started >= MostPerCode) return (null, ApiErrorCode.Busy);

            // A device that gave up half way left its exchange behind, which mustn't keep it from trying again.
            var own = _open.Where(e => e.Address == address).ToList();
            if (own.Count >= MostOpenPerAddress) _open.Remove(own[0]);
            else if (_open.Count >= MostOpen) return (null, ApiErrorCode.Busy);

            _started++;
        }

        PairingExchange exchange;
        PairRound2 mine;
        try
        {
            // Outside the gate: this is the slow part.
            exchange = new PairingExchange(PairingSide.Server, ticket.Code);
            mine = exchange.Receive(theirs);
        }
        catch (PairingMessageException)
        {
            return (null, ApiErrorCode.BadRequest);
        }

        lock (_gate)
        {
            if (!ReferenceEquals(_ticket, ticket)) return (null, ApiErrorCode.NotFound);
            // Others got here while this one was being worked out.
            if (_open.Count >= MostOpen) return (null, ApiErrorCode.Busy);

            _open.Add(new Exchange(id, address, exchange, mine));
        }

        return (new PairRound1Reply(id, exchange.Round1), null);
    }

    public (PairRound2Reply? Reply, ApiErrorCode? Refusal) Continue(string address, string session, PairRound2 theirs)
    {
        Exchange found;
        lock (_gate)
        {
            if (Find(address, session) is not { } exchange) return (null, ApiErrorCode.NotFound);
            // Each message is taken once.
            if (exchange.Continued) return (null, ApiErrorCode.BadRequest);

            exchange.Continued = true;
            found = exchange;
        }

        try
        {
            found.Pairing.Receive(theirs);
        }
        catch (PairingMessageException)
        {
            lock (_gate) _open.Remove(found);
            return (null, ApiErrorCode.BadRequest);
        }

        lock (_gate) found.Ready = true;
        return (new PairRound2Reply(found.Mine), null);
    }

    /// <summary>
    /// Takes one exchange's try at the code. It spends the exchange, and a wrong tag counts against the code.
    /// </summary>
    /// <returns>The account that was joined and the server's own tag, or why not.</returns>
    public (PairingTicket? Ticket, string? Tag, ApiErrorCode? Refusal) Confirm(string address, string session, string tag, string fingerprint)
    {
        PairingTicket ticket;
        Exchange found;
        lock (_gate)
        {
            if (Find(address, session) is not { } exchange) return (null, null, ApiErrorCode.NotFound);
            if (!exchange.Ready) return (null, null, ApiErrorCode.BadRequest);

            _open.Remove(exchange);
            (ticket, found) = (_ticket!, exchange);
        }

        var matched = PairingExchange.TagsMatch(tag, found.Pairing.Tag(PairingSide.Device, session, fingerprint));
        if (!codes.TryRedeem(ticket, matched))
            return matched ? (null, null, ApiErrorCode.NotFound) : (ticket, null, ApiErrorCode.WrongCode);

        return (ticket, found.Pairing.Tag(PairingSide.Server, session, fingerprint), null);
    }

    // Called with _gate held.
    private void Follow(PairingTicket ticket)
    {
        if (ReferenceEquals(_ticket, ticket)) return;

        _ticket = ticket;
        _open.Clear();
        _started = 0;
    }

    // Called with _gate held. Only the address that started an exchange can go on with it.
    private Exchange? Find(string address, string session)
    {
        if (codes.Active is not { } ticket || !ReferenceEquals(ticket, _ticket)) return null;

        return _open.Find(e => e.Id == session && e.Address == address);
    }

    private sealed class Exchange(string id, string address, PairingExchange pairing, PairRound2 mine)
    {
        public string Id { get; } = id;

        public string Address { get; } = address;

        public PairingExchange Pairing { get; } = pairing;

        public PairRound2 Mine { get; } = mine;

        public bool Continued { get; set; }

        public bool Ready { get; set; }
    }
}
