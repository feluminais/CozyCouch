using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// Which ratings the pages show, following settings.json. <see cref="Current"/> is kept in memory, because pages ask
/// while they build their cards.
/// </summary>
public sealed class RatingSwitches
{
    private volatile AppSettings _current;

    public RatingSwitches(SettingsStore settings)
    {
        _current = settings.Load();
        settings.Changed += saved =>
        {
            var previous = _current;
            _current = saved;
            if (saved.VisibleRatings != previous.VisibleRatings || saved.LeadRating != previous.LeadRating) Changed?.Invoke();
        };
    }

    public RatingVisibility Current => _current.VisibleRatings;

    public RatingSource Lead => _current.LeadRating;

    /// <summary>Other ratings are to be shown now. Raised on the thread that saved the settings.</summary>
    public event Action? Changed;
}
