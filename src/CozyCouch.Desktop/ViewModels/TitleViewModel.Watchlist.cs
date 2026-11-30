using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// The title page's watchlist button. A TMDB title that is not in the library can be added and removed; a library title
/// that is on the list can be removed.
/// </summary>
public sealed partial class TitleViewModel
{
    private bool _adding;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchlistText), nameof(ShowWatchlist))]
    public partial bool IsOnWatchlist { get; private set; }

    /// <summary>Why the last Add saved nothing, in a few words; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWatchlistNote))]
    public partial string? WatchlistNote { get; private set; }

    public bool HasWatchlistNote => WatchlistNote is not null;

    public bool ShowWatchlist => _s.Watchlist is not null && _refreshTmdbId is not null && (IsOnline || IsOnWatchlist);

    public string WatchlistText => IsOnWatchlist ? "Remove from Watchlist" : _adding ? "Adding…" : "Add to Watchlist";

    private bool CanToggleWatchlist => !_adding;

    [RelayCommand(CanExecute = nameof(CanToggleWatchlist))]
    private async Task ToggleWatchlistAsync()
    {
        if (_s.Watchlist is not { } watchlist || _refreshTmdbId is not { } tmdbId) return;

        var kind = _refreshKind;
        WatchlistNote = null;
        try
        {
            if (IsOnWatchlist)
            {
                await Task.Run(() => watchlist.Remove(tmdbId, kind));
                IsOnWatchlist = false;
                return;
            }

            SetAdding(true);
            var add = Task.Run(() => watchlist.AddAsync(tmdbId, kind, CancellationToken.None));
            await add;
            IsOnWatchlist = true;
        }
        catch (MetadataUnavailableException e)
        {
            WatchlistNote = e.Reason switch
            {
                UnavailableReason.Offline => "Offline",
                UnavailableReason.NoKey => "Add a TMDB or OMDb key in Settings",
                UnavailableReason.KeyRejected => "TMDB rejected the key",
                UnavailableReason.RateLimited => "Request limit reached",
                _ => "TMDB didn't answer",
            };
        }
        catch (Exception e)
        {
            _s.Hub.Log(ActivityLevel.Error, $"Couldn't change the watchlist: {e.Message}");
        }
        finally
        {
            SetAdding(false);
        }
    }

    private void SetAdding(bool adding)
    {
        _adding = adding;
        OnPropertyChanged(nameof(WatchlistText));
        ToggleWatchlistCommand.NotifyCanExecuteChanged();
    }

    // Asked on every load: the list may have changed elsewhere.
    private async Task SyncWatchlistAsync()
    {
        if (_s.Watchlist is not { } watchlist || _refreshTmdbId is not { } tmdbId) return;

        var kind = _refreshKind;
        try
        {
            IsOnWatchlist = await Task.Run(() => watchlist.Contains(tmdbId, kind));
            OnPropertyChanged(nameof(ShowWatchlist));
        }
        catch (Exception e)
        {
            _s.Hub.Log(ActivityLevel.Warning, $"Couldn't read the watchlist: {e.Message}");
        }
    }
}
