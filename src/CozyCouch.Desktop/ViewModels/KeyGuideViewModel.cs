using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// The key guide above the status bar. It opens by itself while no key is saved, stays until closed, and can be opened
/// again at any time. Only a PC with its own library has one.
/// </summary>
public sealed partial class KeyGuideViewModel : ObservableObject
{
    private readonly SettingsStore _settings;
    private readonly ActivityHub _hub;

    // Both last as long as the app runs; the lasting choice is in the settings, which may not take it.
    private bool _closed;
    private bool _muted;

    /// <param name="settings">Where the keys and the choice to stop reminding are.</param>
    /// <param name="keys">The Settings page's view model: a key saved in the guide is a key saved there.</param>
    /// <param name="hub">Hears about a choice that couldn't be saved.</param>
    public KeyGuideViewModel(SettingsStore settings, SettingsViewModel keys, ActivityHub hub)
    {
        _settings = settings;
        _hub = hub;
        Keys = keys;
        Apply(settings.Load());
        settings.Changed += OnSettingsChanged;
    }

    public SettingsViewModel Keys { get; }

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    /// <summary>No key is saved and the guide still opens by itself, so there is a reminder to stop.</summary>
    [ObservableProperty]
    public partial bool CanMute { get; private set; }

    /// <summary>
    /// The guide was asked for, so the focus may move into it. Raised before it opens, while what asked still has the
    /// focus.
    /// </summary>
    public event Action? Asked;

    [RelayCommand]
    private void Open()
    {
        Asked?.Invoke();
        IsOpen = true;
    }

    /// <summary>Closes the guide until the next launch, or until a key is saved and removed again.</summary>
    [RelayCommand]
    private void Close()
    {
        _closed = true;
        IsOpen = false;
    }

    /// <summary>Closes the guide and keeps it from opening by itself again.</summary>
    [RelayCommand]
    private void Mute()
    {
        _muted = true;
        CanMute = false;
        IsOpen = false;
        try
        {
            _settings.Update(s => s with { KeyReminderOff = true });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _hub.Log(ActivityLevel.Error, $"Couldn't save settings: {e.Message}", "Make sure you can write to the CozyCouch data folder.");
        }
    }

    // Off the UI thread, what is saved by the time this runs is read again: a newer change may have been applied already.
    private void OnSettingsChanged(AppSettings saved)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Apply(saved);
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_settings.TryLoad() is SettingsReadResult.Ok current) Apply(current.Settings);
        });
    }

    // Only ever opens: a key saved in the guide leaves it open for the second one.
    private void Apply(AppSettings saved)
    {
        var hasKey = saved.TitleKey is not null;
        if (hasKey) _closed = false;
        CanMute = !hasKey && !_muted && !saved.KeyReminderOff;
        if (CanMute && !_closed) IsOpen = true;
    }
}
