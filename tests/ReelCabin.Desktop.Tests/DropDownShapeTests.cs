using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.VisualTree;
using ReelCabin.Desktop.Tests.Support;

namespace ReelCabin.Desktop.Tests;

// Dropdowns and menus have rounded corners, so a square highlight running to their edges shows square corners inside
// round ones. Each row sits inside the frame with a smaller radius of its own.
public class DropDownShapeTests
{
    [AvaloniaFact]
    public void DropDownRows_SitInsideTheRoundedFrame_WithRoundedCorners()
    {
        var box = new ComboBox { ItemsSource = new[] { "Light", "Dark", "Gruvbox Dark" }, SelectedIndex = 2 };
        var window = new Window { Width = 400, Height = 300, Content = box };
        window.Show();
        try
        {
            box.IsDropDownOpen = true;
            Ui.Flush();
            AssertInset(Rows<ComboBoxItem>(box));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void MenuRows_SitInsideTheRoundedFrame_WithRoundedCorners()
    {
        var button = new Button { Content = "More", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var menu = new ContextMenu { ItemsSource = new[] { new MenuItem { Header = "Play" }, new MenuItem { Header = "Remove" } } };
        button.ContextMenu = menu;
        var window = new Window { Width = 400, Height = 300, Content = button };
        window.Show();
        try
        {
            menu.Open(button);
            Ui.Flush();
            AssertInset(Rows<MenuItem>(button));
        }
        finally
        {
            menu.Close();
            window.Close();
        }
    }

    // The highlight alone marks the chosen row: no accent strip along one of its sides.
    [AvaloniaFact]
    public void ChosenMenuRow_HasNoSideStrip()
    {
        var button = new Button { Content = "More", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var play = new MenuItem { Header = "Play" };
        var menu = new ContextMenu { ItemsSource = new[] { play, new MenuItem { Header = "Remove" } } };
        button.ContextMenu = menu;
        var window = new Window { Width = 400, Height = 300, Content = button };
        window.Show();
        try
        {
            menu.Open(button);
            play.IsSelected = true;
            Ui.Flush();
            Assert.Equal(default, play.BorderThickness);
        }
        finally
        {
            menu.Close();
            window.Close();
        }
    }

    private static List<T> Rows<T>(Control owner) where T : TemplatedControl =>
        owner.GetVisualDescendants().OfType<T>()
            .Concat(TopLevel.GetTopLevel(owner)!.GetVisualDescendants().OfType<T>()).Distinct().ToList();

    private static void AssertInset<T>(List<T> rows) where T : TemplatedControl
    {
        Assert.True(rows.Count >= 2);
        var frame = rows[0].GetVisualAncestors().OfType<Border>().First(b => b.CornerRadius != default);
        var edge = frame.BorderThickness;

        foreach (var row in rows)
        {
            var bounds = In(frame, row);
            Assert.True(bounds.Left - edge.Left >= 2, $"row starts {bounds.Left - edge.Left} px from the frame's inner edge");
            var right = frame.Bounds.Width - edge.Right - bounds.Right;
            Assert.True(right >= 2, $"row ends {right} px from the frame's inner edge");

            // The template's outermost border or presenter paints the highlight and takes the row's corner radius.
            var radius = row.GetVisualDescendants().First(v => v is Border or ContentPresenter) switch
            {
                Border b => b.CornerRadius,
                var p => ((ContentPresenter)p).CornerRadius,
            };
            Assert.True(radius.TopLeft > 0, "row highlight has square corners");
            Assert.True(radius.TopLeft < frame.CornerRadius.TopLeft, "row radius is not smaller than the frame's");
        }

        var top = In(frame, rows[0]).Top - edge.Top;
        Assert.True(top >= 2, $"first row starts {top} px from the frame's top");
        var bottom = frame.Bounds.Height - edge.Bottom - In(frame, rows[^1]).Bottom;
        Assert.True(bottom >= 2, $"last row ends {bottom} px from the frame's bottom");
    }

    private static Rect In(Visual frame, Visual row) => new Rect(row.Bounds.Size).TransformToAABB(row.TransformToVisual(frame)!.Value);
}
