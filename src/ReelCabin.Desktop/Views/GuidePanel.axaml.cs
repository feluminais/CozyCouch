using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

/// <summary>The guide: its pages in a sidebar, the page chosen beside them, and the buttons that close it.</summary>
public partial class GuidePanel : UserControl
{
    private GuideViewModel? _guide;

    public GuidePanel()
    {
        InitializeComponent();
    }

    /// <summary>Puts the focus on a button: a page is read from the top, and a focused key box would scroll to itself.</summary>
    public void TakeFocus() => GuideCloseButton.Focus();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_guide is not null) _guide.PropertyChanged -= OnGuideChanged;
        _guide = DataContext as GuideViewModel;
        if (_guide is not null) _guide.PropertyChanged += OnGuideChanged;
    }

    // Another page starts at its top.
    private void OnGuideChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GuideViewModel.Current)) GuideBody.Offset = default;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || _guide is null) return;

        _guide.CloseCommand.Execute(null);
        e.Handled = true;
    }

    private void OnRootPressed(object? sender, PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) GuideRoot.Focus();
    }
}
