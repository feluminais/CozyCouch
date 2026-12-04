using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

/// <summary>
/// A guide table as a grid: the header, then a row per thing compared, a hairline under each (styled as
/// <c>Grid.guideTable</c> in the guide). A player's row starts with its own icon, or the drawn one when it is not on this PC.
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
        grid.ColumnDefinitions.Add(new ColumnDefinition(15, GridUnitType.Star));
        for (var c = 1; c < table.Columns.Count; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(10, GridUnitType.Star));

        for (var r = 0; r <= table.Rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            if (r < table.Rows.Count) Place(grid, new Border(), r, 0, table.Columns.Count);
        }

        for (var c = 0; c < table.Columns.Count; c++) Place(grid, Text(table.Columns[c], muted: true), 0, c);

        for (var r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            Place(grid, RowName(row), r + 1, 0);
            for (var c = 0; c < row.Cells.Count; c++) Place(grid, Text(row.Cells[c]), r + 1, c + 1);
        }

        return grid;
    }

    private static Control RowName(GuideTableRow row)
    {
        var name = new DockPanel();
        var icon = Icon(row);
        // A row with no icon keeps its place, so every name starts at the same x.
        Control mark = icon is null ? new Border { Width = 20 } : new Image { Source = icon, Classes = { "playerIcon" } };
        // Level with the name's first line, which sits 5 below the row's top.
        mark.Margin = new Thickness(0, 3, 8, 3);
        mark.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(mark, Dock.Left);
        name.Children.Add(mark);
        name.Children.Add(Text(row.Name));
        return name;
    }

    private static IImage? Icon(GuideTableRow row) =>
        (IImage?)PlayerIcons.For(row.IconPath)
        ?? (row.FallbackIcon is { } key && Application.Current?.TryFindResource(key, out var drawn) == true ? drawn as IImage : null);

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
