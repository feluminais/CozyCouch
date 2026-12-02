using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CozyCouch.Desktop.Sizing;
using CozyCouch.Desktop.Tests.Support;

namespace CozyCouch.Desktop.Tests;

public class LowSpecStylesTests
{
    private static T Part<T>(Control owner, string name)
        where T : Control =>
        owner.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static Grid Knob(ToggleSwitch toggle) => Part<Grid>(toggle, "PART_MovingKnobs");

    [AvaloniaFact]
    public void StillMotion_TakesAwayTransitions_StopsBusyBars_AndShadows_UntilItEnds()
    {
        var toggle = new ToggleSwitch();
        var busy = new ProgressBar { IsIndeterminate = true, Width = 100 };
        var button = new Button { Content = "b" };
        var floating = new Border { Classes = { "floating" }, Width = 50, Height = 50 };
        var panel = new StackPanel { Children = { toggle, busy, button, floating } };
        var window = new Window { Width = 400, Height = 400, Content = panel };
        window.Show();
        Ui.Flush();
        Assert.NotEmpty(Knob(toggle).Transitions!);
        Assert.NotEmpty(button.Transitions!);
        Assert.True(Part<Border>(busy, "IndeterminateProgressBarIndicator").IsVisible);
        Assert.NotEqual(0, floating.BoxShadow.Count);

        StillMotion.Set(true, [window]);
        try
        {
            Ui.Flush();
            Assert.Null(Knob(toggle).Transitions);
            Assert.Null(button.Transitions);
            Assert.False(Part<Border>(busy, "IndeterminateProgressBarIndicator").IsVisible);
            Assert.Equal(0, floating.BoxShadow.Count);

            var later = new ToggleSwitch();
            panel.Children.Add(later);
            Ui.Flush();
            Assert.Null(Knob(later).Transitions);
        }
        finally
        {
            StillMotion.Set(false, [window]);
        }

        Ui.Flush();
        Assert.NotEmpty(Knob(toggle).Transitions!);
        Assert.NotEmpty(button.Transitions!);
        Assert.True(Part<Border>(busy, "IndeterminateProgressBarIndicator").IsVisible);
        Assert.NotEqual(0, floating.BoxShadow.Count);
        window.Close();
    }
}
