using ReelCabin.Core.Library;
using ReelCabin.Core.Remote;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ReelCabin.Server.Endpoints;

/// <summary>
/// The subtitle and audio files beside a video (<see cref="FileExtras"/>), which a player loads with it. They are reached
/// through the video: one the viewer can't reach has none, and a number past the list is not found.
/// </summary>
internal static class Extras
{
    public static void Map(IEndpointRouteBuilder api, SharedLibrary shared)
    {
        api.MapGet("files/{id:int}/extras", (HttpContext context, int id) =>
        {
            if (Of(context, shared, id) is not { } extras) return ApiResults.Error(ApiErrorCode.NotFound);

            // The name alone: the path holds the owner's folders. One that went since the list was read is left out,
            // and the others keep their numbers.
            var replies = extras
                .Select((extra, n) => (extra, n, info: new FileInfo(extra.Path)))
                .Where(item => item.info.Exists)
                .Select(item => new ExtraReply(item.n, item.extra.Kind, item.info.Name, item.info.Length))
                .ToList();
            return ApiResults.Ok(replies);
        });

        api.MapGet("files/{id:int}/extras/{n:int}", (HttpContext context, int id, int n) =>
        {
            if (Of(context, shared, id) is not { } extras || n < 0 || n >= extras.Count) return ApiResults.Error(ApiErrorCode.NotFound);

            var path = extras[n].Path;
            try
            {
                return Results.Stream(FileStreamResult.OpenFile(path), enableRangeProcessing: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return ApiResults.Error(FileStreamResult.ProblemWith(path));
            }
        });
    }

    private static IReadOnlyList<(string Path, ExtraKind Kind)>? Of(HttpContext context, SharedLibrary shared, int id) =>
        shared.Access.File(DeviceAuth.Viewer(context).Viewer, id) is { } file ? FileExtras.Beside(file.FullPath) : null;
}
