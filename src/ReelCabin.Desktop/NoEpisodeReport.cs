using System.Globalization;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop;

/// <summary>
/// One Activity entry per show that has files linked to no episode, holding the count and a link to the show. It
/// changes with the count and leaves at zero. Nothing is written while files wait for identification: the count would
/// climb file by file.
/// </summary>
internal sealed class NoEpisodeReport(IOwnerLibrary library, ActivityHub hub)
{
    public const string KeyPrefix = "no-episode:";

    private const string FailedKey = "no-episode-count";

    private readonly object _gate = new();

    public void Update()
    {
        if (hub.Current.PendingIdentification > 0) return;

        lock (_gate)
        {
            IReadOnlyList<ShowLooseFiles> shows;
            try
            {
                shows = library.ShowsWithLooseFiles();
            }
            catch (Exception e)
            {
                hub.Log(ActivityLevel.Warning, "Couldn't count the files with no episode.", e.Message, FailedKey);
                return;
            }

            hub.Resolve(FailedKey);
            var listed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var show in shows)
            {
                var key = KeyPrefix + show.TitleId.ToString(CultureInfo.InvariantCulture);
                listed.Add(key);
                var message = show.Count == 1
                    ? $"{show.Name}: 1 file has no episode"
                    : string.Create(CultureInfo.InvariantCulture, $"{show.Name}: {show.Count} files have no episode");
                hub.Log(
                    ActivityLevel.Info, message, "Right-click a file under Other files and choose Set episode.", key,
                    [new ActivityTarget.LibraryTitle(show.TitleId).Link("Go to show")]);
            }

            hub.ResolveAll(key => key.StartsWith(KeyPrefix, StringComparison.Ordinal) && !listed.Contains(key));
        }
    }
}
