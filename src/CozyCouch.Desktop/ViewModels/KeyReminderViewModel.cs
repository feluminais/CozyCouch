using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// The reminder card above the status bar while no key is saved, and the key guide that opens by itself the first time.
/// Only a PC with its own library has one.
/// </summary>
public sealed partial class KeyReminderViewModel : ObservableObject
{
    private readonly SettingsStore _settings;
    private readonly Func<Task> _showGuide;
    private readonly ActivityHub _hub;

    // Both last as long as the app runs; the lasting choice is in the settings, which may not take it.
    private bool _closed;
    private bool _muted;

    /// <param name="settings">Where the keys and the choices are.</param>
    /// <param name="showGuide">Opens the key guide; finishes when it has closed.</param>
    /// <param name="hub">Hears about a choice that couldn't be saved.</param>
    public KeyReminderViewModel(SettingsStore settings, Func<Task> showGuide, ActivityHub hub)
    {
        _settings = settings;
        _showGuide = showGuide;
        _hub = hub;
        Apply(settings.Load());
        settings.Changed += OnSettingsChanged;
    }

    [ObservableProperty]
    public partial bool IsCardShown { get; private set; }

    /// <summary>The guide this opened has closed; what had the focus before it may be gone.</summary>
    public event Action? GuideClosed;

    /// <summary>Opens the guide if it never opened by itself and no key is saved.</summary>
    public async Task OpenOnFirstLaunchAsync()
    {
        if (_settings.TryLoad() is SettingsReadResult.Unreadable) return;

        var saved = _settings.Load();
        if (saved.KeyGuideShown || saved.TitleKey is not null) return;

        Save(s => s with { KeyGuideShown = true });
        await SetUpAsync();
    }

    [RelayCommand]
    private async Task SetUpAsync()
    {
        await _showGuide();
        GuideClosed?.Invoke();
    }

    /// <summary>Hides the card until the next launch, or until a key is saved and removed again.</summary>
    [RelayCommand]
    private void Close()
    {
        _closed = true;
        IsCardShown = false;
    }

    /// <summary>Hides the card for good.</summary>
    [RelayCommand]
    private void Mute()
    {
        _muted = true;
        IsCardShown = false;
        Save(s => s with { KeyReminderOff = true });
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

    private void Apply(AppSettings saved)
    {
        var hasKey = saved.TitleKey is not null;
        if (hasKey) _closed = false;
        IsCardShown = !hasKey && !_closed && !_muted && !saved.KeyReminderOff;
    }

    private void Save(Func<AppSettings, AppSettings> change)
    {
        try
        {
            _settings.Update(change);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _hub.Log(ActivityLevel.Error, $"Couldn't save settings: {e.Message}", "Make sure you can write to the CozyCouch data folder.");
        }
    }
}
