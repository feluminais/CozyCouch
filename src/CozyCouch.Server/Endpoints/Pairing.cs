using System.Net;
using CozyCouch.Core.Accounts;
using CozyCouch.Core.Remote;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CozyCouch.Server.Endpoints;

/// <summary>
/// The three routes a new device joins through with the code on the owner's screen. They need no token, and answer
/// 404 while no code is shown, and to any caller that isn't nearby. A body is read only after those checks.
/// </summary>
internal static class Pairing
{
    public static void Map(
        IEndpointRouteBuilder api, PairingCodes codes, ServerIdentity identity, AccountStore accounts, InviteStore invites, SharingLog log)
    {
        var sessions = new PairingSessions(codes);
        bool Closed(HttpContext context) =>
            codes.Active is null || context.Connection.RemoteIpAddress is not { } caller || !identity.IsNearby(caller);

        api.MapPost("pair/round1", async (HttpContext context) =>
        {
            if (Closed(context)) return ApiResults.Error(ApiErrorCode.NotFound);

            var body = await ApiResults.ReadJson<PairRound1Request>(context);
            if (body is not { Round1: { } round }) return ApiResults.Error(ApiErrorCode.BadRequest);

            var address = ClientAddress.Of(context);
            // The arithmetic mustn't hold a request thread.
            var (reply, refusal) = await Task.Run(() => sessions.Start(address, round));
            return reply is null ? ApiResults.Error(refusal!.Value) : ApiResults.Ok(reply);
        });

        api.MapPost("pair/round2", async (HttpContext context) =>
        {
            if (Closed(context)) return ApiResults.Error(ApiErrorCode.NotFound);

            var body = await ApiResults.ReadJson<PairRound2Request>(context);
            if (body is not { Session: { } session, Round2: { } round }) return ApiResults.Error(ApiErrorCode.BadRequest);

            var address = ClientAddress.Of(context);
            var (reply, refusal) = await Task.Run(() => sessions.Continue(address, session, round));
            return reply is null ? ApiResults.Error(refusal!.Value) : ApiResults.Ok(reply);
        });

        api.MapPost("pair/confirm", async (HttpContext context) =>
        {
            if (Closed(context)) return ApiResults.Error(ApiErrorCode.NotFound);

            var body = await ApiResults.ReadJson<PairConfirmRequest>(context);
            if (body is not { Session: { } session, Tag: { } tag }) return ApiResults.Error(ApiErrorCode.BadRequest);

            // An account disabled or removed since its code was shown joins nothing.
            if (codes.Active is { } shown && accounts.Get(shown.UserId) is not { Disabled: false })
            {
                codes.Stop(shown);
                return ApiResults.Error(ApiErrorCode.NotFound);
            }

            var address = ClientAddress.Of(context);
            var (ticket, answer, refusal) = sessions.Confirm(address, session, tag, identity.Fingerprint);
            if (refusal is { } code)
            {
                // At most three of these a code, so they can't crowd out the log.
                if (code == ApiErrorCode.WrongCode) log.Add(SharingEvent.WrongPairingCode, ticket!.UserId, address);
                return ApiResults.Error(code);
            }

            var invite = new InvitePayload(identity.Name, AddressesFor(context, identity), identity.Fingerprint, invites.Create(ticket!.UserId));
            return ApiResults.Ok(new PairConfirmReply { Tag = answer!, Invite = InviteString.Encode(invite) });
        });
    }

    // The address this device reached comes first, so an invite is never without one.
    private static IReadOnlyList<string> AddressesFor(HttpContext context, ServerIdentity identity)
    {
        var connection = context.Connection;
        var reached = connection.LocalIpAddress is { } local
            ? new IPEndPoint(local.IsIPv4MappedToIPv6 ? local.MapToIPv4() : local, connection.LocalPort).ToString()
            : null;
        return [.. new[] { reached }.OfType<string>().Concat(identity.Addresses()).Distinct(StringComparer.OrdinalIgnoreCase)];
    }
}
