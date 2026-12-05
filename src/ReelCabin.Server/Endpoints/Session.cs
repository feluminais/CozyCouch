using System.Data;
using ReelCabin.Core.Accounts;
using ReelCabin.Core.Remote;
using ReelCabin.Core.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ReelCabin.Server.Endpoints;

/// <summary>The signed-in device's own session.</summary>
internal static class Session
{
    public static void Map(IEndpointRouteBuilder api, AccountService service, AccountStore accounts)
    {
        api.MapGet("me", (HttpContext context) =>
        {
            var account = DeviceAuth.Viewer(context).Account;
            return ApiResults.Ok(new MeReply(account.Name, accounts.Get(LibraryDatabase.OwnerId)!.Name, account.CanDownload));
        });

        api.MapPost("sign-out", (HttpContext context) =>
        {
            service.SignOutDevice(DeviceAuth.Viewer(context).Device.Id);
            return Results.NoContent();
        });

        api.MapPut("me/password", async (HttpContext context) =>
        {
            var body = await ApiResults.ReadJson<ChangePasswordRequest>(context);
            if (body is not { Current: { } current, Next: { } next }) return ApiResults.Error(ApiErrorCode.BadRequest);

            var who = DeviceAuth.Viewer(context);
            try
            {
                // A check waits in a gate and then hashes for a while, which mustn't hold a request thread.
                await Task.Run(() => service.ChangePassword(who.Account.Id, current, next, who.Device.Id));
                return Results.NoContent();
            }
            catch (PasswordRefusedException e)
            {
                return ApiResults.Error(Public.CodeOf(e.Failure));
            }
        });

        api.MapPut("me/name", async (HttpContext context) =>
        {
            var body = await ApiResults.ReadJson<RenameAccountRequest>(context);
            var trimmed = body?.Name?.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.Length > AccountStore.MaxNameLength)
                return ApiResults.Error(ApiErrorCode.BadRequest);

            var who = DeviceAuth.Viewer(context);
            try
            {
                var updated = service.Rename(who.Account.Id, trimmed);
                return ApiResults.Ok(new MeReply(updated.Name, accounts.Get(LibraryDatabase.OwnerId)!.Name, updated.CanDownload));
            }
            catch (DuplicateNameException)
            {
                return ApiResults.Error(ApiErrorCode.NameTaken);
            }
            catch (ArgumentException)
            {
                return ApiResults.Error(ApiErrorCode.BadRequest);
            }
        });
    }
}
