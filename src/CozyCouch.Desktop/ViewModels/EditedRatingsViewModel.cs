using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Settings;
using CozyCouch.Core.Storage;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// Settings › Edited ratings: every rating entered by hand beside the provider's score for the same episode. The
/// provider's score is the one the cache has stored until "Check providers" asks the providers again; a score they
/// just sent stays on its row until the list is next read.
/// </summary>
/// <remarks>
/// A row offers "Use IMDb" or "Use TMDB" only with the score the episode will show once the edit is gone: the stored
/// one, read when the row was built and read again at the press, or the one the last check just received and
/// stored. A season whose check failed offers none.
/// </remarks>
public sealed partial class EditedRatingsViewModel(EpisodeRatingStore store, MetadataCache metadata, ActivityHub hub)
    : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyCanExecuteChangedFor(nameof(CheckProvidersCommand), nameof(UseProviderRatingCommand))]
    public partial IReadOnlyList<EditedRatingRow> Rows { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyCanExecuteChangedFor(nameof(CheckProvidersCommand), nameof(UseProviderRatingCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasLoaded { get; private set; }

    /// <summary>How the last action ended; null when there is nothing to say.</summary>
    [ObservableProperty]
    public partial string? Status { get; private set; }

    public bool IsEmpty => HasLoaded && !IsBusy && Rows.Count == 0;

    /// <summary>Reads the edits and the stored provider scores. Does nothing while another action runs.</summary>
    public async Task LoadAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        Status = null;
        try
        {
            Rows = await Task.Run(() => ReadRows(checkedNow: null));
            HasLoaded = true;
        }
        catch (Exception e)
        {
            Status = "Couldn't load the edited ratings.";
            hub.Log(ActivityLevel.Error, Status, e.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The page was left: a check in progress stops asking.</summary>
    public void Stop() => CheckProvidersCommand.Cancel();

    // A season's answer from the check that just ran: what the providers sent, or null when they could not be asked.
    private sealed record Answer(SeasonDetails? Season);

    // Thread pool. Seasons the check did not cover (none, on a plain load) show what is stored.
    private List<EditedRatingRow> ReadRows(IReadOnlyDictionary<(int Show, int Season), Answer>? checkedNow) =>
        store.All().GroupBy(edit => edit.ShowId).SelectMany(show =>
        {
            var name = metadata.Stored(show.Key, TitleKind.Show)?.Name ?? $"Show {show.Key.ToString(CultureInfo.InvariantCulture)}";
            return show.GroupBy(edit => edit.Episode.Season).SelectMany(season =>
            {
                var stored = metadata.StoredSeason(show.Key, season.Key);
                var answer = checkedNow?.GetValueOrDefault((show.Key, season.Key));
                return season.Select(edit => RowOf(edit, name, stored, answer));
            });
        })
        .OrderBy(row => row.Show, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(row => row.Edit.Episode.Season)
        .ThenBy(row => row.Edit.Episode.Episode)
        .ThenBy(row => row.Edit.Episode.Source)
        .ToList();

    private static EditedRatingRow RowOf(EditedEpisodeRating edit, string show, SeasonDetails? stored, Answer? answer)
    {
        var title = stored?.Episodes.FirstOrDefault(e => e.Number == edit.Episode.Episode)?.Name;
        if (answer is null)
        {
            return ScoreOf(stored, edit.Episode) is { } known
                ? new(edit, show, title, known, $"{EditedRatingRow.Format(known)} (last known)")
                : new(edit, show, title, null, "no stored rating");
        }

        var failed = answer.Season is null
            || (edit.Episode.Source == RatingSource.Imdb && answer.Season.RatingsIssue == SeasonRatingsIssue.ImdbUnavailable);
        if (failed) return new(edit, show, title, null, "check failed");

        return ScoreOf(answer.Season, edit.Episode) is { } sent
            ? new(edit, show, title, sent, EditedRatingRow.Format(sent))
            : new(edit, show, title, null, "no rating");
    }

    // A provider's zero means nobody voted.
    private static double? ScoreOf(SeasonDetails? season, EpisodeRatingKey key)
    {
        var episode = season?.Episodes.FirstOrDefault(e => e.Number == key.Episode);
        return (key.Source == RatingSource.Imdb ? episode?.ImdbRating : episode?.TmdbValue) is > 0 and var score ? score : null;
    }

    private bool CanCheckProviders() => !IsBusy && Rows.Count > 0;

    /// <summary>Asks the providers for every season that has an edit, one season at a time.</summary>
    [RelayCommand(CanExecute = nameof(CanCheckProviders))]
    private async Task CheckProvidersAsync(CancellationToken ct)
    {
        if (!CanCheckProviders()) return;

        IsBusy = true;
        try
        {
            var answers = new Dictionary<(int Show, int Season), Answer>();
            var failed = 0;
            string? reason = null;
            var seasons = Rows.Select(row => (row.Edit.ShowId, row.Edit.Episode.Season)).Distinct().ToList();
            foreach (var (show, season) in seasons)
            {
                Status = string.Create(CultureInfo.CurrentCulture, $"Checking {answers.Count + 1} of {seasons.Count}…");
                try
                {
                    var sent = await Task.Run(() => metadata.RefreshEpisodeRatingsAsync(show, season, ct), ct);
                    answers[(show, season)] = new(sent);
                    if (sent.RatingsIssue is not null) failed++;
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    answers[(show, season)] = new(null);
                    reason ??= e.Message;
                    failed++;
                }

                ct.ThrowIfCancellationRequested();
            }

            Rows = await Task.Run(() => ReadRows(answers), ct);
            Status = failed switch
            {
                0 => "Providers checked.",
                1 => "1 season couldn't be checked.",
                _ => string.Create(CultureInfo.CurrentCulture, $"{failed} seasons couldn't be checked."),
            };
            if (failed > 0) hub.Log(ActivityLevel.Warning, "Couldn't check every edited rating with its provider.", reason, CheckKey);
            else hub.Resolve(CheckKey);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Status = null;
        }
        catch (Exception e)
        {
            Status = "Couldn't check the providers.";
            hub.Log(ActivityLevel.Error, Status, e.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private const string CheckKey = "edited-ratings-check";

    private bool CanUseProviderRating(EditedRatingRow? row) =>
        !IsBusy && row is { HasProviderRating: true } && Rows.Contains(row);

    /// <summary>Takes the row's edit away, so the episode shows the provider's score again.</summary>
    [RelayCommand(CanExecute = nameof(CanUseProviderRating))]
    private async Task UseProviderRatingAsync(EditedRatingRow? row)
    {
        if (row is null || !CanUseProviderRating(row)) return;

        IsBusy = true;
        try
        {
            // Both are read again at the press: the row may be minutes old, and a title page can change either meanwhile.
            var removed = await Task.Run(() =>
                ScoreOf(metadata.StoredSeason(row.Edit.ShowId, row.Edit.Episode.Season), row.Edit.Episode) == row.ProviderRating
                && store.RemoveIfUnchanged(row.Edit));
            if (removed)
            {
                Rows = Rows.Where(item => item != row).ToArray();
                Status = $"{row.Show} {row.EpisodeCode} now shows the {row.Provider} rating.";
            }
            else
            {
                Rows = await Task.Run(() => ReadRows(checkedNow: null));
                Status = "That rating changed. The list is up to date now.";
            }
        }
        catch (Exception e)
        {
            Status = "Couldn't remove the edit.";
            hub.Log(ActivityLevel.Error, Status, e.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <param name="ProviderRating">The score the row's "Use IMDb" or "Use TMDB" would bring back; null when the row offers none.</param>
/// <param name="ProviderResult">What the row says after the provider's name: the score, or why there is none.</param>
public sealed record EditedRatingRow(EditedEpisodeRating Edit, string Show, string? EpisodeTitle, double? ProviderRating, string ProviderResult)
{
    public string EpisodeCode => string.Create(CultureInfo.InvariantCulture, $"S{Edit.Episode.Season:00}E{Edit.Episode.Episode:00}");

    public string Episode => string.IsNullOrWhiteSpace(EpisodeTitle) ? EpisodeCode : $"{EpisodeCode} · {EpisodeTitle}";

    public string Provider => ProviderLinks.Name(Edit.Episode.Source);

    public string ManualScore => Format(Edit.Rating);

    /// <summary>"Edited: 7.5".</summary>
    public string EditedScore => $"Edited: {ManualScore}";

    /// <summary>"Use IMDb", "Use TMDB": the provider whose score the row brings back.</summary>
    public string UseLabel => $"Use {Provider}";

    /// <summary>"IMDb: 8.6 (last known)", "TMDB: no rating".</summary>
    public string ProviderScore => $"{Provider}: {ProviderResult}";

    public bool HasProviderRating => ProviderRating is not null;

    internal static string Format(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
}
