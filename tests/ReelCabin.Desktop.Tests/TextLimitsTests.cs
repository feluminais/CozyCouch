using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public class TextLimitsTests
{
    [AvaloniaFact]
    public void ATextBox_WithNoLimitOfItsOwn_TakesTheAppWideOne()
    {
        var box = new TextBox();
        var window = new Window { Content = box };
        window.Show();

        // A megabyte pasted into search or a filter would otherwise reach layout, the database and a TMDB address.
        Assert.Equal(512, box.MaxLength);
        window.Close();
    }

    [Fact]
    public void ANamePrompt_ThatSetsNoLimit_StillHasOne() =>
        Assert.Equal(512, new NamePromptViewModel(new NamePrompt("Rename", "Heat", "Save")).MaxLength);

    [AvaloniaFact]
    public void ATextBox_WithALimitOfItsOwn_KeepsIt()
    {
        var box = new TextBox { MaxLength = 8192 };
        var window = new Window { Content = box };
        window.Show();

        Assert.Equal(8192, box.MaxLength);
        window.Close();
    }
}
