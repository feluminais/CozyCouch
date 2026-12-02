using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

public partial class SettingsView : UserControl
{
    private AccountViewModel? _account;
    private SettingsViewModel? _model;

    public SettingsView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_account is not null) _account.PropertyChanged -= OnAccountChanged;
        _account = (DataContext as SettingsViewModel)?.Account;
        if (_account is not null) _account.PropertyChanged += OnAccountChanged;
        if (_model is not null) _model.RevealRequested -= ShowReveal;
        _model = DataContext as SettingsViewModel;
        if (_model is not null) _model.RevealRequested += ShowReveal;
        base.OnDataContextChanged(e);
        ShowReveal();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ShowReveal();
    }

    // Another page sent the viewer to a part of this one: scroll it to the top of the view once the page is laid out.
    private void ShowReveal() => Dispatcher.UIThread.Post(() =>
    {
        if (!this.IsAttachedToVisualTree() || _model?.TakeReveal() is not { } part) return;

        Control target = part switch
        {
            SettingsPart.TmdbKey => TmdbKeyPart,
            SettingsPart.OmdbKey => OmdbKeyPart,
            _ => ImdbDataPanel,
        };
        UpdateLayout();
        if (target.FindAncestorOfType<ScrollViewer>() is { } scroller && target.TranslatePoint(default, scroller.Presenter ?? (Control)scroller) is { } at)
            scroller.Offset = scroller.Offset.WithY(Math.Max(0, scroller.Offset.Y + at.Y));
    }, DispatcherPriority.Loaded);

    // The password form opens and closes under the focus, and its Save button is disabled during a request. Either would
    // leave the keyboard in something hidden.
    private void OnAccountChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountViewModel.IsChangingPassword) || (e.PropertyName == nameof(AccountViewModel.IsBusy) && _account is { IsBusy: false }))
            FocusAccount();
    }

    // The controls show in the layout pass, so wait for it. Silent: no cue on code focus.
    private void FocusAccount() => Dispatcher.UIThread.Post(() =>
    {
        UpdateLayout();
        (_account is { IsChangingPassword: true } ? (Control)CurrentPasswordBox : ChangePasswordButton).Focus();
    }, DispatcherPriority.Loaded);
}
