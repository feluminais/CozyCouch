using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

public partial class EditedRatingsView : UserControl
{
    public EditedRatingsView() => InitializeComponent();

    private EditedRatingsViewModel? Model => DataContext as EditedRatingsViewModel;

    // Enter saves the typed rating, Escape puts the saved one back.
    private void OnDraftKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: EditedRatingRow row }) return;

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = Model?.SaveDraftAsync(row);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            row.Draft = row.ManualScore;
        }
    }

    private void OnDraftLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: EditedRatingRow row } && row.Draft != row.ManualScore) _ = Model?.SaveDraftAsync(row);
    }

    // The pressed button leaves with its row. Focus then goes to "Check providers", or to the heading above when
    // the list is empty and that button is off.
    private void OnReset(object? sender, RoutedEventArgs e)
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
