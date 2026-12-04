using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace ReelCabin.Desktop.Controls;

/// <summary>
/// The root of every dialog: a title strip and close button drawn by the app, over the dialog's own content. The
/// window keeps the system's border and resize edge but not its title bar. The look is in App.axaml.
/// </summary>
public class DialogFrame : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<DialogFrame, string?>(nameof(Title));

    public static readonly StyledProperty<object?> CaptionButtonsProperty =
        AvaloniaProperty.Register<DialogFrame, object?>(nameof(CaptionButtons));

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>More buttons in the title strip, left of Close.</summary>
    public object? CaptionButtons
    {
        get => GetValue(CaptionButtonsProperty);
        set => SetValue(CaptionButtonsProperty, value);
    }

    /// <summary>Puts <paramref name="window"/> into the app's dialog chrome, around the content it already has.</summary>
    public static void Apply(Window window, string title)
    {
        Decorate(window);
        var content = window.Content;
        window.Content = null;
        window.Content = new DialogFrame { Title = title, Content = content };
    }

    /// <summary>Takes the system's title bar off <paramref name="window"/>, whose content is a frame of its own.</summary>
    public static void Decorate(Window window)
    {
        window.WindowDecorations = WindowDecorations.BorderOnly;
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaTitleBarHeightHint = 40;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<Button>("PART_Close") is { } close)
            close.Click += OnCloseClick;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => (TopLevel.GetTopLevel(this) as Window)?.Close();
}
