using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>Turns <see cref="MenuEntry"/> lists into menu items, for the card menus and the selection bar's submenus.</summary>
internal static class MenuViews
{
    public static List<Control> Items(IReadOnlyList<MenuEntry> entries) => entries.Select(Item).ToList();

    private static Control Item(MenuEntry entry)
    {
        if (entry.IsSeparator) return new Separator();

        // An underscore in a header marks an access key, and a name may hold one.
        var item = new MenuItem { Header = entry.Header.Replace("_", "__", StringComparison.Ordinal) };
        if (entry.IsDanger) item.Classes.Add("danger");
        if (entry.IsChecked)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = true;
        }

        if (entry.Submenu is { } submenu) item.ItemsSource = Items(submenu());
        else if (entry.Run is { } run) item.Command = new AsyncRelayCommand(run);
        return item;
    }
}
