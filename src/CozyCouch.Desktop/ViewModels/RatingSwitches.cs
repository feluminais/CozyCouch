using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// Which ratings the pages show, following settings.json. <see cref="Current"/> is kept in memory, because pages ask
/// while they build their cards.
/// </summary>
public sealed class RatingSwitches
{
    private volatile RatingVisibility _current;

    public RatingSwitches(SettingsStore settings)
    {
        _current = settings.Load().VisibleRatings;
        settings.Changed += saved =>
        {
            var next = saved.VisibleRatings;
            if (next == _current) return;

            _current = next;
            Changed?.Invoke();
        };
    }

    public RatingVisibility Current => _current;

    /// <summary>Other ratings are to be shown now. Raised on the thread that saved the settings.</summary>
    public event Action? Changed;
}
