using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;

namespace ReelCabin.Desktop.Views;

public partial class EditedRatingsView : UserControl
{
    public EditedRatingsView() => InitializeComponent();

    // The pressed button leaves with its row. Focus then goes to "Check providers", or to the heading above when
    // the list is empty and that button is off.
    private void OnUseProviderRating(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { IsFocused: true } button) return;

        Dispatcher.UIThread.Post(async () =>
        {
            if (button.Command is IAsyncRelayCommand { ExecutionTask: { } removing }) await removing;
            if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } top) return;
            if (top.FocusManager?.GetFocusedElement() is Control { IsEffectivelyEnabled: true, IsEffectivelyVisible: true }) return;

            if (!CheckButton.Focus()) this.FindAncestorOfType<SettingsView>()?.FindControl<Button>("EditedRatingsHeading")?.Focus();
        }, DispatcherPriority.Loaded);
    }
}
