using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Controls;

namespace CozyCouch.Desktop.Sizing;

/// <summary>
/// Keeps the size resources in step with the Display settings, the main window's width and its display scaling, and
/// low-spec mode in force: still motion (Sizing/StillMotion) while nothing should move, and a smaller poster cache with
/// lighter posters. It writes only when something actually changes, so dragging the window edge rewrites
/// nothing between steps.
/// </summary>
public sealed class UiSizeController
{
    private readonly Window _window;
    private readonly IResourceDictionary _resources;
    private AppSettings _settings;
    private UiSizes? _applied;
    private double _appliedScaling;

    public UiSizeController(Window window, SettingsStore store, IResourceDictionary resources)
    {
        _window = window;
        _resources = resources;
        _settings = store.Load();
        if (Application.Current is { } current) current.RequestedThemeVariant = Appearance.Resolve(_settings.ThemeId);
        store.Changed += saved => Dispatcher.UIThread.Post(() =>
        {
            if (_settings.ThemeId != saved.ThemeId && Application.Current is { } app)
                app.RequestedThemeVariant = Appearance.Resolve(saved.ThemeId);
            _settings = saved;
            Refresh();
        });
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == TopLevel.ClientSizeProperty) Refresh();
        };
        window.ScalingChanged += (_, _) => Refresh();
        window.Activated += (_, _) => Refresh(); // Windows' animation effects may have been switched meanwhile
        Refresh();
    }

    private void Refresh()
    {
        var sizes = UiSizes.For(_settings, _window.ClientSize.Width, SystemAnimations.Enabled());
        var scaling = _window.RenderScaling;
        if (sizes == _applied && scaling == _appliedScaling) return;

        sizes.Apply(_resources, scaling);
        ApplyMotion(sizes.Motion);
        PosterImage.SharedCacheCapacity = sizes.LightPosters ? PosterImage.LightCacheCapacity : PosterImage.CacheCapacity;
        _applied = sizes;
        _appliedScaling = scaling;
    }

    private void ApplyMotion(bool motion)
    {
        IEnumerable<Visual> windows = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows
            : [_window];
        StillMotion.Set(!motion, windows);
    }
}
