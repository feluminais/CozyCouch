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

    private const double MinWheelStep = 100;
    private const double ViewportStepFraction = 0.15;
    private const double DefaultImpulseX1 = 0.25;
    private const double MinImpulseX1 = 0.05;
    private const double ImpulseMinDurationMs = 200;
    private const double ImpulseMaxDurationMs = 500;
    private const double ImpulseMsPerPixel = 1.5;

    private readonly Action<TimeSpan> _onFrame;
    private Vector? _target;
    private Vector _from;
    private TimeSpan _duration;
    private double _curveX1 = DefaultImpulseX1;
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

    internal void ScrollTo(Vector target, TimeSpan duration, double curveX1 = DefaultImpulseX1)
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
        _curveX1 = curveX1;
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
            WheelTarget(Offset.X, at.X, -delta.X * WheelStepFor(Viewport.Width)),
            WheelTarget(Offset.Y, at.Y, -delta.Y * WheelStepFor(Viewport.Height))));
        if (target != at)
        {
            var velocity = CurrentVelocity();
            var deltaOffset = target - Offset;
            var distance = deltaOffset.Length;
            var duration = ImpulseDuration(distance);
            var curveX1 = DefaultImpulseX1;
            if (distance > 0)
            {
                var along = (velocity.X * deltaOffset.X + velocity.Y * deltaOffset.Y) / distance;
                if (along > 0)
                {
                    var desiredSlope = along * (duration.TotalSeconds / distance);
                    curveX1 = Math.Clamp(1 / Math.Max(1 / DefaultImpulseX1, desiredSlope), MinImpulseX1, DefaultImpulseX1);
                }
            }
            ScrollTo(target, duration, curveX1);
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

    internal static double WheelStepFor(double viewport) =>
        Math.Max(MinWheelStep, Math.Round(viewport * ViewportStepFraction));

    internal static TimeSpan ImpulseDuration(double distance) =>
        TimeSpan.FromMilliseconds(Math.Clamp(distance * ImpulseMsPerPixel, ImpulseMinDurationMs, ImpulseMaxDurationMs));

    // Cubic Bezier (0,0)-(x1,1)-(0,1)-(1,1): steep impulse launch with a smooth zero-overshoot settle.
    internal static double ImpulseEase(double t, double x1 = DefaultImpulseX1)
    {
        var oneMinusU = 1 - SolveImpulseU(t, x1);
        return 1 - oneMinusU * oneMinusU * oneMinusU;
    }

    private static double SolveImpulseU(double t, double x1)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        var u = t;
        for (var i = 0; i < 8; i++)
        {
            var oneMinusU = 1 - u;
            var x = 3 * x1 * u * oneMinusU * oneMinusU + u * u * u;
            var dx = 3 * x1 * oneMinusU * (1 - 3 * u) + 3 * u * u;
            var step = (x - t) / dx;
            u = Math.Clamp(u - step, 0, 1);
            if (Math.Abs(step) < 1e-6) break;
        }
        return u;
    }

    private Vector CurrentVelocity()
    {
        if (_target is not { } target || _duration <= TimeSpan.Zero) return default;
        var t = Math.Clamp(Stopwatch.GetElapsedTime(_start) / _duration, 0, 1);
        if (t >= 1) return default;
        var u = SolveImpulseU(t, _curveX1);
        var oneMinusU = 1 - u;
        var dx = 3 * _curveX1 * oneMinusU * (1 - 3 * u) + 3 * u * u;
        var dy = 3 * oneMinusU * oneMinusU;
        return (target - _from) * (dy / dx / _duration.TotalSeconds);
    }

    private void OnFrame(TimeSpan _)
    {
        _framePending = false;
        if (_target is not { } target) return;

        target = Clamp(target);
        var progress = Math.Min(1, Stopwatch.GetElapsedTime(_start) / _duration);
        var done = progress >= 1 || !IsEffectivelyVisible;
        var eased = ImpulseEase(progress, _curveX1);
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
