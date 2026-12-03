using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SkiaSharp;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>A colour the poster's background can take.</summary>
public sealed partial class PhotoSwatch(SKColor colour, string name) : ObservableObject
{
    public SKColor Value => colour;

    public Color Colour => Color.FromRgb(colour.Red, colour.Green, colour.Blue);

    public string Name => name;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// The photo editor: where the photo sits in the poster, how far it is zoomed, and what fills the rest. The photo is
/// owned by whoever opened the editor.
/// </summary>
public sealed partial class PhotoEditorViewModel : ObservableObject
{
    private readonly SKBitmap _photo;

    public PhotoEditorViewModel(SKBitmap photo)
    {
        _photo = photo;
        Swatches =
        [
            new PhotoSwatch(PosterPhoto.Average(photo), "From photo"),
            new PhotoSwatch(SKColors.Black, "Black"),
            new PhotoSwatch(new SKColor(0x2A, 0x2A, 0x2E), "Charcoal"),
            new PhotoSwatch(new SKColor(0x80, 0x80, 0x80), "Grey"),
            new PhotoSwatch(new SKColor(0xF2, 0xF2, 0xF2), "White"),
            new PhotoSwatch(new SKColor(0x1F, 0x2E, 0x4D), "Navy"),
            new PhotoSwatch(new SKColor(0x4A, 0x1F, 0x24), "Wine"),
            new PhotoSwatch(new SKColor(0x23, 0x3B, 0x2C), "Forest"),
        ];
        Swatch = Swatches[0];
    }

    public SKBitmap Photo => _photo;

    public ObservableCollection<PhotoSwatch> Swatches { get; }

    /// <summary>Raised when the poster looks different.</summary>
    public event Action? Changed;

    public PhotoPlacement Placement { get; private set; } = new();

    public double MinZoom => 1;

    public double MaxZoom => PosterPhoto.MaxZoom;

    /// <summary>The zoom, 1 showing the whole photo.</summary>
    public double Zoom
    {
        get => Placement.Zoom;
        set => Place(Placement with { Zoom = value });
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsColour), nameof(Fill))]
    public partial bool IsBlur { get; set; }

    public bool IsColour
    {
        get => !IsBlur;
        set => IsBlur = !value;
    }

    public PhotoFill Fill => IsBlur ? PhotoFill.Blur : PhotoFill.Colour;

    [ObservableProperty]
    public partial PhotoSwatch Swatch { get; set; }

    /// <summary>Moves the photo by a distance on a preview of this size.</summary>
    public void MoveBy(double dx, double dy, double width, double height) =>
        Place(Placement with { X = Placement.X + (dx / width), Y = Placement.Y + (dy / height) });

    /// <summary>Zooms by a factor, as a wheel notch does.</summary>
    public void ZoomBy(double factor) => Zoom *= factor;

    public void Choose(PhotoSwatch swatch)
    {
        Swatch = swatch;
        IsBlur = false;
    }

    /// <summary>The poster as it is kept.</summary>
    public byte[] ToPng() => PosterPhoto.ToPng(_photo, Placement, Fill, Swatch.Value);

    partial void OnIsBlurChanged(bool value) => Changed?.Invoke();

    partial void OnSwatchChanged(PhotoSwatch oldValue, PhotoSwatch newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        newValue.IsSelected = true;
        Changed?.Invoke();
    }

    private void Place(PhotoPlacement placement)
    {
        var kept = PosterPhoto.Kept(new SKSize(_photo.Width, _photo.Height), placement);
        if (kept == Placement) return;

        var zoomed = kept.Zoom != Placement.Zoom;
        Placement = kept;
        if (zoomed) OnPropertyChanged(nameof(Zoom));
        Changed?.Invoke();
    }
}
