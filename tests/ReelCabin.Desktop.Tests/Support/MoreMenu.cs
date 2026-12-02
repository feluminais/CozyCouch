using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;

namespace ReelCabin.Desktop.Tests.Support;

/// <summary>The "⋯" menus, opened and pressed the way a window shows them.</summary>
internal static class MoreMenu
{
    /// <summary>Opens the button's menu and returns the entries it shows.</summary>
    public static List<MenuItem> Open(Button more)
    {
        var flyout = (MenuFlyout)more.Flyout!;
        flyout.ShowAt(more);
        Ui.Flush();
        return flyout.Items.OfType<MenuItem>().Where(i => i.IsVisible).ToList();
    }

    /// <summary>With the focus on the button, opens its menu and presses Enter on one entry.</summary>
    public static void Choose(Window window, Button more, string header)
    {
        more.Focus();
        var item = Open(more).Single(i => (string?)i.Header == header);
        item.Focus();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        Ui.Flush();
    }
}
