using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using ReelCabin.Desktop.ViewModels;

using Path = Avalonia.Controls.Shapes.Path;

namespace ReelCabin.Desktop.Views;

/// <summary>
/// A guide table as a grid: the header, then a row per thing compared, a hairline under each (styled as
/// <c>Grid.guideTable</c> in the guide). A row can start with an icon: a player's own, the drawn one when the player is
/// not on this PC, or one of the app's stroke icons as its button shows it.
/// </summary>
public sealed class GuideTableView : UserControl
{
    public static readonly StyledProperty<GuideTable?> TableProperty =
        AvaloniaProperty.Register<GuideTableView, GuideTable?>(nameof(Table));

    public GuideTable? Table
    {
        get => GetValue(TableProperty);
        set => SetValue(TableProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TableProperty) Content = Table is { } table ? Build(table) : null;
    }

    private static Grid Build(GuideTable table)
    {
        var grid = new Grid { Classes = { "guideTable" } };
        for (var c = 0; c < table.Columns.Count; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(table.Widths?[c] ?? (c == 0 ? 15 : 10), GridUnitType.Star));

        for (var r = 0; r <= table.Rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            if (r < table.Rows.Count) Place(grid, new Border(), r, 0, table.Columns.Count);
        }

        for (var c = 0; c < table.Columns.Count; c++) Place(grid, Text(table.Columns[c], muted: true), 0, c);

        var marked = table.Rows.Any(r => r.PlayerIds is not null || r.FallbackIcon is not null);
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            Place(grid, marked ? RowName(row) : Text(row.Name), r + 1, 0);
            for (var c = 0; c < row.Cells.Count; c++) Place(grid, Text(row.Cells[c]), r + 1, c + 1);
        }

        return grid;
    }

    // In a table with icons: a row with no icon keeps the icon's place, so every name starts at the same x.
    private static DockPanel RowName(GuideTableRow row)
    {
        var name = new DockPanel();
        Control mark = Icon(row) switch
        {
            IImage image => new Image { Source = image, Classes = { "playerIcon" } },
            Geometry stroke => new Path { Data = stroke, Classes = { "icon" } },
            _ => new Border { Width = 20 },
        };
        // Level with the name's first line, which sits 5 below the row's top.
        mark.Margin = new Thickness(0, 3, 8, 3);
        mark.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(mark, Dock.Left);
        name.Children.Add(mark);
        name.Children.Add(Text(row.Name));
        return name;
    }

    // An image, a stroke geometry, or null for none.
    private static object? Icon(GuideTableRow row) =>
        (object?)PlayerIcons.For(row.IconPath)
        ?? (row.FallbackIcon is { } key && Application.Current?.TryFindResource(key, out var drawn) == true ? drawn : null);

    private static SelectableTextBlock Text(string text, bool muted = false)
    {
        var block = new SelectableTextBlock { Text = text, IsTabStop = false };
        if (muted) block.Classes.Add("muted");
        return block;
    }

    private static void Place(Grid grid, Control control, int row, int column, int span = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, span);
        grid.Children.Add(control);
    }
}
