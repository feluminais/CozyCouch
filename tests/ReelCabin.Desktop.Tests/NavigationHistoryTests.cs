using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public class NavigationHistoryTests
{
    private sealed class Page(string name) : PageViewModel(name);

    [Fact]
    public void BackAndForward_WalkThePagesLeft_AndANewPageDropsTheForwardOnes()
    {
        var (home, shows, title, settings) = (new Page("Home"), new Page("Shows"), new Page("Title"), new Page("Settings"));
        var history = new NavigationHistory();
        history.Leave(home, shows);
        history.Leave(shows, title);

        Assert.Same(shows, history.Back(title));
        Assert.Same(home, history.Back(shows));
        Assert.Null(history.Back(home));
        Assert.Same(shows, history.Forward(home));
        Assert.Same(title, history.Forward(shows));
        Assert.Null(history.Forward(title));

        Assert.Same(shows, history.Back(title));
        history.Leave(shows, settings);
        Assert.Null(history.Forward(settings));
        Assert.Same(shows, history.Back(settings));
    }

    [Fact]
    public void OpeningThePageThatIsOpen_AddsNothing()
    {
        var home = new Page("Home");
        var history = new NavigationHistory();

        history.Leave(home, home);

        Assert.Null(history.Back(home));
    }

    [Fact]
    public void OnlyTheNewestPagesAreKept()
    {
        var pages = Enumerable.Range(0, NavigationHistory.Limit + 10).Select(i => new Page($"Page {i}")).ToList();
        var history = new NavigationHistory();
        for (var i = 1; i < pages.Count; i++) history.Leave(pages[i - 1], pages[i]);

        var current = pages[^1];
        var steps = 0;
        while (history.Back(current) is { } previous)
        {
            current = (Page)previous;
            steps++;
        }

        Assert.Equal(NavigationHistory.Limit, steps);
        Assert.Same(pages[^(NavigationHistory.Limit + 1)], current);
    }
}
