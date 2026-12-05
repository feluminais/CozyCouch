using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReelCabin.Core.Activity;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Views;

namespace ReelCabin.Desktop.Tests;

/// <summary>
/// The icon buttons under a title's poster share one line: Play, Watch together, the watched mark and the menu are the
/// same height with their icons centered on one horizontal line, and Resume's progress bar takes no height of its own.
/// </summary>
public class TitleActionsLayoutTests
{
    private readonly ActivityHub _hub = new();
    private readonly FakeLibrary _library = new();
    private readonly Titles _t;

    public TitleActionsLayoutTests()
    {
        _hub.SetOnline(true);
        _hub.SetKeyState(KeyState.Ok);
        _t = new Titles(_library, _hub);
        var party = new PartyWorld(_hub, _t.Playback);
        _t.Party = party.Bar;
        party.Parties.Room = PartyWorld.Room();
    }

    private static void Settle(Window window)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private async Task<(Grid Row, Window Window)> Shown(int? position)
    {
        var cast = Enumerable.Range(1, 14).Select(i => new ReelCabin.Core.Metadata.CastMember(i, $"Actor {i}", $"Role {i}")).ToList();
        _library.Details[1] = FakeLibrary.Movie(1, "Bridge of Spies", position: position ?? 0) with
        {
            TmdbId = 1,
            Overview = "During the Cold War, an American lawyer is recruited to defend an arrested Soviet spy in court.",
            Facts = new ReelCabin.Core.Metadata.TitleFacts(["Drama", "Thriller", "History"], [], cast.Take(8).Select(c => new ReelCabin.Core.Metadata.PersonRef(c.Id, c.Name)).ToList()),
        };
        _library.Next[1] = 10;
        var page = _t.Page(1);
        await page.RefreshAsync();
        page.Facts.ShowCast(1, ReelCabin.Core.Metadata.TitleKind.Movie, cast);
        var window = new Window { Width = 1100, Height = 700, Content = new TitleView { DataContext = page } };
        window.Show();
        Settle(window);
        var row = window.GetVisualDescendants().OfType<Grid>()
            .First(g => g.Children.OfType<Button>().Any(b => b.Name == "PlayButton"));
        return (row, window);
    }

    private static double IconMiddle(Button button, Visual row)
    {
        var icon = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().First(p => p.IsEffectivelyVisible);
        var top = icon.TranslatePoint(new Point(0, 0), row)!.Value.Y;
        return top + icon.Bounds.Height / 2;
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(3730)]
    public async Task ActionButtons_ShareOneHeight_AndOneIconLine(int? position)
    {
        var (row, window) = await Shown(position);
        try
        {
            var buttons = row.Children.OfType<Button>().Where(b => b.IsVisible).ToList();
            Assert.Equal(4, buttons.Count);
            var play = buttons[0];
            foreach (var button in buttons.Skip(1))
            {
                Assert.Equal(play.Bounds.Height, button.Bounds.Height, 0.5);
                Assert.Equal(IconMiddle(play, row), IconMiddle(button, row), 0.5);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Resume_IsNoTallerThanPlay()
    {
        var (playRow, playWindow) = await Shown(null);
        var playHeight = playRow.Children.OfType<Button>().First().Bounds.Height;
        playWindow.Close();

        var (resumeRow, resumeWindow) = await Shown(3730);
        try
        {
            var resume = resumeRow.Children.OfType<Button>().First();
            Assert.Equal(playHeight, resume.Bounds.Height, 0.5);
            var bar = resume.GetVisualDescendants().OfType<ProgressBar>().Single(p => p.Name == "PlayProgressBar");
            Assert.True(bar.IsEffectivelyVisible);
            // Flush with the button's bottom edge, inside its border.
            var barBottom = bar.TranslatePoint(new Point(0, bar.Bounds.Height), resume)!.Value.Y;
            Assert.Equal(resume.Bounds.Height - resume.BorderThickness.Bottom, barBottom, 0.5);

            var shot = Environment.GetEnvironmentVariable("REELCABIN_SHOT");
            if (shot is not null)
            {
                using var frame = Assert.IsAssignableFrom<Bitmap>(resumeWindow.CaptureRenderedFrame());
                frame.Save(shot, PngBitmapEncoderOptions.Default);
            }
        }
        finally
        {
            resumeWindow.Close();
        }
    }
}
