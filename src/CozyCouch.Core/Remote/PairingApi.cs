namespace CozyCouch.Core.Remote;

// What the three pairing routes take and give. A request's parts are nullable: a body that left one out is refused.

public sealed record PairRound1Request(PairRound1? Round1);

/// <param name="Session">Names this exchange in the two requests that follow.</param>
public sealed record PairRound1Reply(string Session, PairRound1 Round1);

public sealed record PairRound2Request(string? Session, PairRound2? Round2);

public sealed record PairRound2Reply(PairRound2 Round2);

/// <param name="Tag">See <see cref="PairingExchange.Tag"/>.</param>
public sealed record PairConfirmRequest(string? Session, string? Tag);

// A class, not a record: a record's ToString would print the invite into any log that formats one.
public sealed class PairConfirmReply
{
    public required string Tag { get; init; }

    /// <summary>An invite string, to be redeemed like any other.</summary>
    public required string Invite { get; init; }
}
