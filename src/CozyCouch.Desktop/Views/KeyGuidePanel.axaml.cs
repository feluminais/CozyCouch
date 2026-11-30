using Avalonia.Controls;
using Avalonia.Input;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>How to get a TMDB and an OMDb key, with a box for each.</summary>
public partial class KeyGuidePanel : UserControl
{
    public KeyGuidePanel()
    {
        InitializeComponent();
    }

    /// <summary>Puts the focus on a button: the guide is read from the top, and a focused key box would scroll to itself.</summary>
    public void TakeFocus() => GuideCloseButton.Focus();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
        if (DataContext is not KeyGuideViewModel guide) return;

        guide.CloseCommand.Execute(null);
        e.Handled = true;
    }

    private void OnRootPressed(object? sender, PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) GuideRoot.Focus();
    }
}
