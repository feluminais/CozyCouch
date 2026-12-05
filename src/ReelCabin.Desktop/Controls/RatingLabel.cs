using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Settings;

namespace ReelCabin.Desktop.Controls;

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

    public static readonly StyledProperty<bool> IsEditedProperty = AvaloniaProperty.Register<RatingLabel, bool>(nameof(IsEdited));

    public static readonly StyledProperty<bool> AlignInRowsProperty = AvaloniaProperty.Register<RatingLabel, bool>(nameof(AlignInRows));

    public static readonly StyledProperty<int> VotesProperty = AvaloniaProperty.Register<RatingLabel, int>(nameof(Votes));

    public static Geometry Pencil { get; } = Geometry.Parse("M1.3,8.7 L2.0,5.9 7.3,0.7 9.3,2.7 4.1,8.0 Z M6.1,1.9 L8.1,3.9");
    private const double EditMarkSize = 12;
    private static readonly FontFeatureCollection TabularDigits = FontFeatureCollection.Parse("tnum");

    // An outlined five-pointed star in a 24 by 24 box.
    private static readonly Geometry Star = Geometry.Parse(
        "M12,2.5 L14.9,8.4 L21.4,9.3 L16.7,13.9 L17.8,20.4 L12,17.3 L6.2,20.4 L7.3,13.9 L2.6,9.3 L9.1,8.4 Z");

    private Avalonia.Controls.Shapes.Path? _star;
    private TextBlock? _valueText;

    static RatingLabel()
    {
        ValueProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
        SourceProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
        ShowStarProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
        IsEditedProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
        AlignInRowsProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
        VotesProperty.Changed.AddClassHandler<RatingLabel>((label, _) => label.Rebuild());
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

    public bool IsEdited
    {
        get => GetValue(IsEditedProperty);
        set => SetValue(IsEditedProperty, value);
    }

    /// <summary>Reserve room for a two-digit score and an edit mark in lists sharing a rating column.</summary>
    public bool AlignInRows
    {
        get => GetValue(AlignInRowsProperty);
        set => SetValue(AlignInRowsProperty, value);
    }

    public int Votes
    {
        get => GetValue(VotesProperty);
        set => SetValue(VotesProperty, value);
    }

    /// <summary>"8.4", the way the label shows a value.</summary>
    public static string Format(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    public static string FormatVotes(int votes) => votes switch
    {
        >= 1_000_000 => string.Create(CultureInfo.CurrentCulture, $"({votes / 1_000_000.0:0.#}M)"),
        >= 1_000 => string.Create(CultureInfo.CurrentCulture, $"({votes / 1_000.0:0.#}K)"),
        _ => string.Create(CultureInfo.CurrentCulture, $"({votes:N0})"),
    };

    private void Rebuild()
    {
        Children.Clear();
        _star = null;
        _valueText = null;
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

        _valueText = new TextBlock { Text = Format(value), VerticalAlignment = VerticalAlignment.Center };
        if (AlignInRows)
        {
            _valueText.FontFeatures = TabularDigits;
            _valueText.TextAlignment = TextAlignment.Right;
            FitValue();
        }

        Children.Add(_valueText);
        if (Source is { } source) Children.Add(SourcePill.For(source));
        if (IsEdited)
        {
            var pencil = new Avalonia.Controls.Shapes.Path
            {
                Data = Pencil,
                Width = EditMarkSize,
                Height = EditMarkSize,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1,
                StrokeJoin = PenLineJoin.Round,
                VerticalAlignment = VerticalAlignment.Center,
                [!Avalonia.Controls.Shapes.Path.StrokeProperty] = new DynamicResourceExtension("MutedTextBrush"),
            };
            ToolTip.SetTip(pencil, "Edited rating");
            Children.Add(pencil);
        }
        else if (AlignInRows)
            Children.Add(new Border { Width = EditMarkSize, IsHitTestVisible = false });

        if (Votes > 0)
        {
            var count = new TextBlock { Text = FormatVotes(Votes), VerticalAlignment = VerticalAlignment.Center };
            count[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("MutedTextBrush");
            count[!TextBlock.FontSizeProperty] = new DynamicResourceExtension("CaptionFontSize");
            var description = Votes == 1 ? "1 vote" : string.Create(CultureInfo.CurrentCulture, $"{Votes:N0} votes");
            AutomationProperties.SetName(count, description);
            ToolTip.SetTip(count, description);
            Children.Add(count);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextElement.ForegroundProperty || change.Property == TextElement.FontSizeProperty) FitStar();
        if (change.Property == TextElement.FontSizeProperty || change.Property == TextElement.FontFamilyProperty
            || change.Property == TextElement.FontWeightProperty || change.Property == TextElement.FontStyleProperty
            || change.Property == TextElement.FontStretchProperty) FitValue();
    }

    private void FitValue()
    {
        if (!AlignInRows || _valueText is not { } text) return;

        var typeface = new Typeface(GetValue(TextElement.FontFamilyProperty), GetValue(TextElement.FontStyleProperty),
            GetValue(TextElement.FontWeightProperty), GetValue(TextElement.FontStretchProperty));
        var widest = new FormattedText("10.0", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface,
            GetValue(TextElement.FontSizeProperty), Brushes.Transparent);
        widest.SetFontFeatures(TabularDigits);
        text.MinWidth = Math.Ceiling(widest.Width);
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
    public static readonly StyledProperty<string?> TrailingTextProperty =
        AvaloniaProperty.Register<RatingLine, string?>(nameof(TrailingText));

    static RatingLine()
    {
        RatingsProperty.Changed.AddClassHandler<RatingLine>((line, _) => line.Rebuild());
        TrailingTextProperty.Changed.AddClassHandler<RatingLine>((line, _) => line.Rebuild());
    }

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

    public string? TrailingText
    {
        get => GetValue(TrailingTextProperty);
        set => SetValue(TrailingTextProperty, value);
    }

    private void Rebuild()
    {
        Children.Clear();
        foreach (var rating in Ratings ?? [])
            Children.Add(new RatingLabel { Value = rating.Value, Source = rating.Icon, IsEdited = rating.IsEdited, Votes = rating.Votes });
        if (TrailingText is { Length: > 0 } text)
            Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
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
