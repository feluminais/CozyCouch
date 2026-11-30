using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace CozyCouch.Desktop.Controls;

/// <summary>Where the focus goes when what had it is gone.</summary>
internal static class FocusTargets
{
    /// <summary>
    /// What to give the focus back to once something the focused control started is over: that control, or, when it
    /// sits in a menu, the button the menu opened from, because the menu will have closed by then.
    /// </summary>
    public static InputElement? Opener(IInputElement? focused) =>
        (focused as ILogical)?.FindLogicalAncestorOfType<Popup>()?.PlacementTarget as InputElement ?? focused as InputElement;

    /// <summary>
    /// The first control under <paramref name="scope"/> the viewer can Tab to and press. A text box is skipped: the
    /// focus landing in one would send the next typed letters into it.
    /// </summary>
    public static InputElement? First(Visual? scope) =>
        scope?.GetVisualDescendants().OfType<InputElement>()
            .FirstOrDefault(c => c is not TextBox && c is { Focusable: true, IsTabStop: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
}
