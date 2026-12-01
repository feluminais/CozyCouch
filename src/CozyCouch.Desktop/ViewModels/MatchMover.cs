using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>Moving a title to the TMDB title picked in "Fix match", for the title page and a card's menu.</summary>
internal static class MatchMover
{
    /// <summary>The files a fix moves: the ones the title page lists, one for each episode and each loose file.</summary>
    public static IReadOnlyList<int> FilesOf(TitleDetailsView title) =>
        title.Seasons.SelectMany(s => s.Episodes).Where(e => e.FileId is not null).Select(e => e.FileId!.Value)
            .Concat(title.Files.Select(f => f.FileId))
            .Distinct().ToList();

    /// <summary>
    /// The library fixes one file at a time, so every file is moved, one after the other. The first failure stops the
    /// run; what already moved stays moved, and the problem says how many did.
    /// </summary>
    /// <returns>How many files moved, and why not all of them; a null problem means all did.</returns>
    public static async Task<(int Moved, string? Problem)> MoveAsync(
        ILibrary library, ActivityHub hub, IReadOnlyList<int> fileIds, SearchCandidate choice)
    {
        var moved = 0;
        string? problem = null;
        try
        {
            await Task.Run(async () =>
            {
                foreach (var fileId in fileIds)
                {
                    await library.FixMatchAsync(fileId, choice.TmdbId, choice.Kind, CancellationToken.None);
                    moved++;
                }
            });
        }
        catch (MetadataUnavailableException e)
        {
            problem = MatchProblems.Of(e.Problem);
        }
        catch (Exception e)
        {
            hub.Log(ActivityLevel.Error, $"Couldn't fix the match: {e.Message}");
            problem = $"Couldn't fix the match: {e.Message}";
        }

        if (problem is not null && moved > 0) problem = $"{problem.TrimEnd('.')}. Moved {moved} of {Plural.Of(fileIds.Count, "file")}.";
        return (moved, problem);
    }

    /// <summary>
    /// Takes back the picks behind a title and queues its files, unless identification can't ask right now: the pick
    /// stays while the files would only wait.
    /// </summary>
    /// <returns>The files queued, and why none were; a null problem means nothing went wrong.</returns>
    public static async Task<(IReadOnlyList<int> Files, string? Problem)> ForgetAsync(ILibrary library, ActivityHub hub, int titleId)
    {
        if (MatchProblems.OfAutomatic(hub.Current) is { } unreachable) return ([], unreachable);

        try
        {
            return (await Task.Run(() => library.ForgetMatch(titleId)), null);
        }
        catch (Exception e)
        {
            var problem = $"Couldn't match automatically: {e.Message}";
            hub.Log(ActivityLevel.Error, problem);
            return ([], problem);
        }
    }

    /// <summary>
    /// A fix stores the match and requeues the folder's other files; the new matches show up as identification
    /// finishes and the library announces it.
    /// </summary>
    public static async Task IdentifyRestAsync(TitleServices services)
    {
        try
        {
            await services.IdentifyPending();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            services.Hub.Log(ActivityLevel.Warning, $"Couldn't identify the rest: {e.Message}");
        }
    }
}
