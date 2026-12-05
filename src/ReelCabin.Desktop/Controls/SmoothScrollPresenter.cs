using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ReelCabin.Desktop.Controls;

/// <summary>Eases wheel steps and carousel paging using the window's render frames.</summary>
public sealed class SmoothScrollPresenter : ScrollContentPresenter
{
    public static readonly StyledProperty<bool> SmoothScrollingProperty =
        AvaloniaProperty.Register<SmoothScrollPresenter, bool>(nameof(SmoothScrolling), defaultValue: true);

    private const double WheelStep = 90;
    private static readonly TimeSpan WheelDuration = TimeSpan.FromMilliseconds(120);

    private readonly Action<TimeSpan> _onFrame;
    private Vector? _target;
    private Vector _from;
    private TimeSpan _duration;
    private long _start;
    private bool _framePending;
    private bool _applyingFrame;

    public SmoothScrollPresenter() => _onFrame = OnFrame;

    public bool SmoothScrolling
    {
        get => GetValue(SmoothScrollingProperty);
        set => SetValue(SmoothScrollingProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(ScrollContentPresenter);

    internal Vector TargetOffset => _target is { } target ? Clamp(target) : Offset;

    internal void ScrollTo(Vector target, TimeSpan duration)
    {
        target = Clamp(target);
        if (!SmoothScrolling || target == Offset || !IsEffectivelyVisible || TopLevel.GetTopLevel(this) is null)
        {
            _target = null;
            SetCurrentValue(OffsetProperty, target);
            return;
        }

        _target = target;
        _from = Offset;
        _start = Stopwatch.GetTimestamp();
        _duration = duration;
        RequestFrame();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var delta = e.Delta;
        // Precision wheel input and wheel scrolling during a card drag follow the pointer directly.
        if (!SmoothScrolling || !double.IsInteger(delta.X) || !double.IsInteger(delta.Y)
            || e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || Child is ILogicalScrollable { IsLogicalScrollEnabled: true }
            || HorizontalSnapPointsType != SnapPointsType.None || VerticalSnapPointsType != SnapPointsType.None
            || FlowDirection == FlowDirection.RightToLeft || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift))
        {
            base.OnPointerWheelChanged(e);
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Shift && delta.X == 0) delta = new Vector(delta.Y, 0);

        var at = TargetOffset;
        var target = Clamp(new Vector(
            WheelTarget(Offset.X, at.X, -delta.X * WheelStep),
            WheelTarget(Offset.Y, at.Y, -delta.Y * WheelStep)));
        if (target != at)
        {
            ScrollTo(target, WheelDuration);
            e.Handled = true;
        }
        else if (!IsScrollChainingEnabled && (Extent.Width > Viewport.Width || Extent.Height > Viewport.Height))
        {
            e.Handled = true;
        }
    }

    // Accumulate repeated ticks. A reversal starts from the position the user can see.
    private static double WheelTarget(double offset, double target, double step) =>
        ((target - offset) * step < 0 ? offset : target) + step;

    private Vector Clamp(Vector offset) => new(
        Math.Clamp(offset.X, 0, CanHorizontallyScroll ? Math.Max(0, Extent.Width - Viewport.Width) : 0),
        Math.Clamp(offset.Y, 0, CanVerticallyScroll ? Math.Max(0, Extent.Height - Viewport.Height) : 0));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == OffsetProperty && !_applyingFrame) _target = null;
        base.OnPropertyChanged(change);
        if (change.Property == SmoothScrollingProperty && !SmoothScrolling && _target is { } target)
            ScrollTo(target, _duration);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _target = null;
        _framePending = false;
        base.OnDetachedFromVisualTree(e);
    }

    private void RequestFrame()
    {
        if (_framePending || TopLevel.GetTopLevel(this) is not { } top) return;
        _framePending = true;
        top.RequestAnimationFrame(_onFrame);
    }

    private void OnFrame(TimeSpan _)
    {
        _framePending = false;
        if (_target is not { } target) return;

        target = Clamp(target);
        var progress = Math.Min(1, Stopwatch.GetElapsedTime(_start) / _duration);
        var done = progress >= 1 || !IsEffectivelyVisible;
        var eased = 1 - Math.Pow(1 - progress, 3);
        if (done) _target = null;

        _applyingFrame = true;
        try
        {
            SetCurrentValue(OffsetProperty, done ? target : Clamp(_from + (target - _from) * eased));
        }
        finally
        {
            _applyingFrame = false;
        }

        if (!done) RequestFrame();
    }
}
