using Avalonia;
using Avalonia.Controls;

namespace CozyCouch.Desktop.Controls;

/// <summary>
/// Shows its child only where the whole of it fits the width on offer, and takes no room otherwise, so a row that
/// gets narrow drops the child instead of cutting it off in the middle.
/// </summary>
public sealed class WholeOrNothing : Decorator
{
    private bool _fits = true;

    public WholeOrNothing() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child is not { } child) return default;

        child.Measure(availableSize.WithWidth(double.PositiveInfinity));
        _fits = child.DesiredSize.Width <= availableSize.Width;
        return _fits ? child.DesiredSize : default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(_fits ? new Rect(finalSize) : default);
        return finalSize;
    }
}
