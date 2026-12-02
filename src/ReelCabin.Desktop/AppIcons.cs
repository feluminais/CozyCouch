using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Platform;

namespace ReelCabin.Desktop;

/// <summary>The window, taskbar and tray icon, in the colours of the theme that is on.</summary>
public static class AppIcons
{
    private static readonly Uri Standard = new("avares://ReelCabin.Desktop/Assets/app.ico");
    private static readonly Uri Haze = new("avares://ReelCabin.Desktop/Assets/app-haze.ico");

    /// <summary>The icon for the theme that is on now.</summary>
    public static WindowIcon Current() =>
        new(AssetLoader.Open(Application.Current?.ActualThemeVariant == Appearance.Haze ? Haze : Standard));

    /// <summary>Keeps every window that has an icon on the icon of the theme, also when the theme changes.</summary>
    public static void Follow(Application app)
    {
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => Apply(window));
        app.ActualThemeVariantChanged += (_, _) =>
        {
            if (app.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
            foreach (var window in desktop.Windows) Apply(window);
        };
    }

    // Dialogs carry no icon of their own and stay that way.
    private static void Apply(Window window)
    {
        if (window.Icon is not null) window.Icon = Current();
    }
}
