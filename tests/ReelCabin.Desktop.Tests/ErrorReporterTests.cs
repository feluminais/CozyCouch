using Avalonia.Headless.XUnit;
using ReelCabin.Core.Activity;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public sealed class ErrorReporterTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("reelcabin-errors-").FullName;
    private readonly ActivityHub _hub = new();

    private string LogPath => Path.Combine(_dir, "error.log");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Report_AppendsToErrorLog_AndLogsToTheActivityPanel()
    {
        var reporter = new ErrorReporter(_hub, LogPath, () => null);

        reporter.Report(new InvalidOperationException("first"), "UI thread");
        reporter.Report(new IOException("second"), "background task");

        var text = File.ReadAllText(LogPath);
        Assert.Contains("UI thread", text);
        Assert.Contains("System.InvalidOperationException: first", text);
        Assert.Contains("System.IO.IOException: second", text);
        var entry = _hub.Recent[^1];
        Assert.Equal(ActivityLevel.Error, entry.Level);
        Assert.Equal("Something went wrong: second", entry.Message);
        Assert.Equal("Details are in error.log in the ReelCabin data folder.", entry.Hint);
    }

    [Fact]
    public void Report_NeverWritesTheTmdbKey()
    {
        var reporter = new ErrorReporter(_hub, LogPath, () => "0123456789abcdef");

        reporter.Report(new HttpRequestException("GET https://api.themoviedb.org/3/movie/1?api_key=0123456789abcdef&language=en-US failed"), "background task");

        var text = File.ReadAllText(LogPath);
        Assert.DoesNotContain("0123456789abcdef", text);
        Assert.DoesNotContain("0123456789abcdef", _hub.Recent[^1].Message);
    }

    [Fact]
    public void Report_WhenTheLogCannotBeWritten_StillLogsToTheActivityPanel()
    {
        var reporter = new ErrorReporter(_hub, Path.Combine(_dir, "missing", "sub", "error.log"), () => null);
        Directory.CreateDirectory(Path.Combine(_dir, "missing"));
        File.WriteAllText(Path.Combine(_dir, "missing", "sub"), "a file where the folder should be");

        reporter.Report(new InvalidOperationException("boom"), "UI thread");

        Assert.Equal("Something went wrong: boom", _hub.Recent[^1].Message);
    }

    [Fact]
    public void Report_TheSameErrorAgainWithinAMinute_IsCounted_NotWrittenAgain()
    {
        var clock = new Clock();
        var reporter = new ErrorReporter(_hub, LogPath, () => null, clock);
        var layout = new InvalidOperationException("layout cycle");
        var render = new InvalidOperationException("render");

        // Two errors taking turns, as a broken control throws on every frame.
        for (var i = 0; i < 500; i++)
        {
            reporter.Report(layout, "UI thread");
            reporter.Report(render, "UI thread");
        }

        Assert.Equal(1, Count(File.ReadAllText(LogPath), "layout cycle"));
        Assert.Equal(1, Count(File.ReadAllText(LogPath), "InvalidOperationException: render"));
        Assert.Equal(2, _hub.Recent.Count(e => e.Level == ActivityLevel.Error));

        clock.Advance(TimeSpan.FromMinutes(2));
        reporter.Report(layout, "UI thread");

        var text = File.ReadAllText(LogPath);
        Assert.Equal(2, Count(text, "layout cycle"));
        Assert.Contains("Repeated 499 more times.", text);
        Assert.Equal(3, _hub.Recent.Count(e => e.Level == ActivityLevel.Error));
    }

    [Fact]
    public void Report_AnErrorThatCameOnceMore_SaysSoInTheSingular()
    {
        var clock = new Clock();
        var reporter = new ErrorReporter(_hub, LogPath, () => null, clock);
        var error = new InvalidOperationException("layout cycle");
        reporter.Report(error, "UI thread");
        reporter.Report(error, "UI thread");

        clock.Advance(TimeSpan.FromMinutes(2));
        reporter.Report(error, "UI thread");

        Assert.Contains("Repeated 1 more time.", File.ReadAllText(LogPath));
    }

    [Fact]
    public void Report_OnceTheLogIsFull_StartsANewOne_AndKeepsOnlyTheLastFullOne()
    {
        var reporter = new ErrorReporter(_hub, LogPath, () => null);
        File.WriteAllText(LogPath, new string('a', (int)ErrorReporter.MaxLogBytes));
        File.WriteAllText(LogPath + ".old", "an older full log");

        reporter.Report(new InvalidOperationException("after the cap"), "UI thread");

        Assert.Contains("after the cap", File.ReadAllText(LogPath));
        Assert.True(new FileInfo(LogPath).Length < 10_000);
        Assert.StartsWith("aaaa", File.ReadAllText(LogPath + ".old"));
        Assert.Equal([LogPath, LogPath + ".old"], Directory.GetFiles(_dir).Order());
    }

    [Fact]
    public void Report_AnErrorOfAnyLength_WritesABoundedEntry()
    {
        var reporter = new ErrorReporter(_hub, LogPath, () => null);

        reporter.Report(new InvalidOperationException(new string('x', 5_000_000)), "UI thread");

        Assert.True(new FileInfo(LogPath).Length < 200_000);
        Assert.True(_hub.Recent[^1].Message.Length < 1_000);
    }

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    private sealed class Clock : TimeProvider
    {
        private long _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;

        public override long GetTimestamp() => _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    }

    [AvaloniaFact]
    public async Task BackgroundQuery_ApplyThatThrows_IsLogged_NotLost()
    {
        var query = new BackgroundQuery(_hub, "Home");

        await query.RunAsync(() => 1, _ => throw new InvalidOperationException("bad row"));
        Ui.Flush();

        var entry = Assert.Single(_hub.Recent);
        Assert.Equal(ActivityLevel.Error, entry.Level);
        Assert.Equal("Couldn't load Home: bad row", entry.Message);
    }

    [Fact]
    public void Report_UnwrapsAggregateException_AndMasksBearerAndOmdbKeys()
    {
        var reporter = new ErrorReporter(_hub, LogPath, () => "tmdbsecret", omdbKey: () => "omdbsecret");
        var aggregate = new AggregateException(
            "A Task's exception(s) were not observed either by Waiting on the Task or accessing its Exception property.",
            new InvalidOperationException("Header failed with Bearer eyJhbGci.token and apikey=omdbsecret"));

        reporter.Report(aggregate, "background task");

        var message = Assert.Single(_hub.Recent).Message;
        Assert.DoesNotContain("unobserved exception", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Header failed", message);
        Assert.DoesNotContain("eyJhbGci.token", message);
        Assert.DoesNotContain("omdbsecret", message);
        var logText = File.ReadAllText(LogPath);
        Assert.DoesNotContain("eyJhbGci.token", logText);
        Assert.DoesNotContain("omdbsecret", logText);
    }
}
