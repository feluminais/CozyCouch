using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>
/// How to get a TMDB and an OMDb key, with a box for each. It saves through the Settings page's own view model, so a key
/// saved here is a key saved there.
/// </summary>
public partial class KeyGuideDialog : Window
{
    public KeyGuideDialog()
    {
        InitializeComponent();
        DialogFrame.Apply(this, "CozyCouch");
        // A button: the guide is read from the top, and a focused key box would scroll down to itself.
        Opened += (_, _) => GuideCloseButton.Focus();
    }

    public KeyGuideDialog(SettingsViewModel keys)
        : this() => DataContext = keys;

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OnRootPressed(object? sender, PointerPressedEventArgs e)
    {
        if (FocusManager?.GetFocusedElement() is TextBox) GuideRoot.Focus();
    }
}
