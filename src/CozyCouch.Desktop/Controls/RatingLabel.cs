using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.Controls;

/// <summary>
/// A rating as the app shows it: an outlined star, the value with one decimal, and a small pill in the colours of the
/// source it came from. Hidden while <see cref="Value"/> is null. The star and the number take the text colour around it.
/// </summary>
public sealed class RatingLabel : StackPanel
{
    public static readonly StyledProperty<double?> ValueProperty = AvaloniaProperty.Register<RatingLabel, double?>(nameof(Value));

    public static readonly StyledProperty<RatingSource?> SourceProperty = AvaloniaProperty.Register<RatingLabel, RatingSource?>(nameof(Source));

    /// <summary>Off where the star would repeat, as in the second rating of a pair.</summary>
    public static readonly StyledProperty<bool> ShowStarProperty = AvaloniaProperty.Register<RatingLabel, bool>(nameof(ShowStar), true);

    // An outlined five-pointed star in a 24 by 24 box.
    private static readonly Geometry Star = Geometry.Parse(
        "M12,2.5 L14.9,8.4 L21.4,9.3 L16.7,13.9 L17.8,20.4 L12,17.3 L6.2,20.4 L7.3,13.9 L2.6,9.3 L9.1,8.4 Z");

    private Avalonia.Controls.Shapes.Path? _star;

    static RatingLabel()
    {
        ValueProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
        SourceProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
        ShowStarProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
    }

    public RatingLabel()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        VerticalAlignment = VerticalAlignment.Center;
        Rebuild();
    }

    public double? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public RatingSource? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public bool ShowStar
    {
        get => GetValue(ShowStarProperty);
        set => SetValue(ShowStarProperty, value);
    }

    /// <summary>"8.4", the way the label shows a value.</summary>
    public static string Format(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private void Rebuild()
    {
        Children.Clear();
        _star = null;
        IsVisible = Value is not null;
        if (Value is not { } value) return;

        if (ShowStar)
        {
            _star = new Avalonia.Controls.Shapes.Path
            {
                Data = Star,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.6,
                StrokeJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
            };
            FitStar();
            Children.Add(_star);
        }

        Children.Add(new TextBlock { Text = Format(value), VerticalAlignment = VerticalAlignment.Center });
        if (Source is { } source) Children.Add(SourcePill.For(source));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextElement.ForegroundProperty || change.Property == TextElement.FontSizeProperty) FitStar();
    }

    // The star is drawn in the text colour, a little smaller than the text.
    private void FitStar()
    {
        if (_star is null) return;

        var size = GetValue(TextElement.FontSizeProperty) * 0.85;
        _star.Width = size;
        _star.Height = size;
        _star.Stroke = GetValue(TextElement.ForegroundProperty);
    }
}

/// <summary>The ratings of a card side by side, each as a <see cref="RatingLabel"/>; they wrap where there is no room.</summary>
public sealed class RatingLine : WrapPanel
{
    public static readonly StyledProperty<IReadOnlyList<RatingPick>?> RatingsProperty =
        AvaloniaProperty.Register<RatingLine, IReadOnlyList<RatingPick>?>(nameof(Ratings));

    static RatingLine() => RatingsProperty.Changed.AddClassHandler<RatingLine>((line, _) => line.Rebuild());

    public RatingLine()
    {
        ItemSpacing = 6; // two ratings with their icons fit a medium card
        LineSpacing = 2;
    }

    public IReadOnlyList<RatingPick>? Ratings
    {
        get => GetValue(RatingsProperty);
        set => SetValue(RatingsProperty, value);
    }

    private void Rebuild()
    {
        Children.Clear();
        foreach (var rating in Ratings ?? []) Children.Add(new RatingLabel { Value = rating.Value, Source = rating.Icon });
    }
}

/// <summary>The name of a rating source in that source's own colours: TMDB's navy with its teal-to-blue lettering, IMDb's yellow with black.</summary>
public static class SourcePill
{
    private static readonly IBrush TmdbBackground = new SolidColorBrush(Color.Parse("#0D253F"));

    private static readonly IBrush TmdbText = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#90CEA1"), 0), new GradientStop(Color.Parse("#01B4E4"), 1) },
    };

    private static readonly IBrush ImdbBackground = new SolidColorBrush(Color.Parse("#F5C518"));

    public static string Name(RatingSource source) => source == RatingSource.Imdb ? "IMDb" : "TMDB";

    public static Border For(RatingSource source)
    {
        var imdb = source == RatingSource.Imdb;
        var text = new TextBlock
        {
            Text = Name(source),
            FontWeight = imdb ? FontWeight.Black : FontWeight.Bold,
            LetterSpacing = imdb ? 0 : 0.6,
            Foreground = imdb ? Brushes.Black : TmdbText,
            VerticalAlignment = VerticalAlignment.Center,
        };
        text[!TextBlock.FontSizeProperty] = new DynamicResourceExtension("CaptionFontSize");

        return new Border
        {
            Background = imdb ? ImdbBackground : TmdbBackground,
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(4, 0, 4, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = text,
            [ToolTip.TipProperty] = imdb ? "Rating from IMDb" : "Rating from TMDB",
        };
    }
}
