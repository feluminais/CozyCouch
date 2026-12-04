using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.ViewModels;
using SkiaSharp;

namespace ReelCabin.Desktop.Views;

/// <summary>
/// Places a photo in a poster: drag or the arrow keys move it, the wheel or the slider zooms, and a colour or the
/// blurred photo fills what it leaves. Closes with true on Save.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A window releases what it holds when it closes.")]
public partial class PhotoEditorDialog : Window
{
    private const double KeyStep = 8;

    private readonly PhotoEditorViewModel? _model;
    private readonly SKImage? _image;
    private WriteableBitmap? _bitmap;
    private Point? _grabbed;
    private bool _drawPending;
    private bool _closed;

    public PhotoEditorDialog()
    {
        InitializeComponent();
        DialogFrame.Apply(this, Title ?? "ReelCabin");
    }

    public PhotoEditorDialog(PhotoEditorViewModel model)
        : this()
    {
        _model = model;
        _image = SKImage.FromBitmap(model.Photo);
        DataContext = model;
        model.Changed += Redraw;
        SwatchList.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if ((e.Source as Control)?.DataContext is PhotoSwatch swatch) model.Choose(swatch);
        });
        SaveButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
        Frame.PointerPressed += Grab;
        Frame.PointerMoved += Drag;
        Frame.PointerReleased += (_, e) => Let(e.Pointer);
        Frame.PointerCaptureLost += (_, _) => _grabbed = null;
        Frame.PointerWheelChanged += (_, e) =>
        {
            model.ZoomBy(Math.Pow(1.1, e.Delta.Y));
            e.Handled = true;
        };
        Frame.KeyDown += Nudge;
        Opened += (_, _) =>
        {
            Draw();
            Frame.Focus();
        };
        Closed += (_, _) =>
        {
            _closed = true;
            model.Changed -= Redraw;
            _image.Dispose();
            _bitmap?.Dispose();
        };
    }

    private void Grab(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Frame).Properties.IsLeftButtonPressed) return;

        _grabbed = e.GetPosition(Frame);
        e.Pointer.Capture(Frame);
        Frame.Focus();
        e.Handled = true;
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        if (_grabbed is not { } from || _model is null) return;

        var at = e.GetPosition(Frame);
        _grabbed = at;
        _model.MoveBy(at.X - from.X, at.Y - from.Y, Frame.Bounds.Width, Frame.Bounds.Height);
    }

    private void Let(IPointer pointer)
    {
        _grabbed = null;
        pointer.Capture(null);
    }

    private void Nudge(object? sender, KeyEventArgs e)
    {
        if (_model is null) return;

        var (dx, dy) = e.Key switch
        {
            Key.Left => (-KeyStep, 0d),
            Key.Right => (KeyStep, 0d),
            Key.Up => (0d, -KeyStep),
            Key.Down => (0d, KeyStep),
            _ => (0d, 0d),
        };
        if (dx == 0 && dy == 0) return;

        _model.MoveBy(dx, dy, Frame.Bounds.Width, Frame.Bounds.Height);
        e.Handled = true;
    }

    // A drag moves the photo many times a frame: the poster is drawn once for all of them.
    private void Redraw()
    {
        if (_drawPending) return;

        _drawPending = true;
        Dispatcher.UIThread.Post(Draw, DispatcherPriority.Render);
    }

    private void Draw()
    {
        _drawPending = false;
        if (_closed || _model is null || _image is null) return;

        var scale = RenderScaling;
        var size = new PixelSize((int)Math.Round(Frame.Width * scale), (int)Math.Round(Frame.Height * scale));
        if (_bitmap?.PixelSize != size)
        {
            _bitmap?.Dispose();
            // Keep the source rectangle in pixels. The Image fits the full bitmap to the preview frame.
            _bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }

        using (var buffer = _bitmap.Lock())
        {
            var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info, buffer.Address, buffer.RowBytes);
            PosterPhoto.Draw(surface.Canvas, _image, _model.Placement, _model.Fill, _model.Swatch.Value, size.Width, size.Height);
        }

        Preview.Source = _bitmap;
        Preview.InvalidateVisual();
    }
}
