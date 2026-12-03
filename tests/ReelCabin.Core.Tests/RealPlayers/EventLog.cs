using System.Collections.Concurrent;
using System.Diagnostics;
using ReelCabin.Core.Players;

namespace ReelCabin.Core.Tests.RealPlayers;

/// <summary>What a session reported, with the time of each event written to the test output.</summary>
public sealed class EventLog
{
    private readonly ConcurrentQueue<PlaybackEvent> _events = new();
    private readonly ITestOutputHelper? _output = TestContext.Current.TestOutputHelper;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public void Add(PlaybackEvent e)
    {
        _events.Enqueue(e);
        Note(e.ToString());
    }

    /// <summary>A line in the test output, stamped like the events.</summary>
    public void Note(string text) => _output?.WriteLine($"{_clock.Elapsed.TotalSeconds,7:0.000}s  {text}");

    public List<T> OfType<T>() where T : PlaybackEvent => _events.OfType<T>().ToList();

    /// <summary>The first matching event, also one that came before the call. Fails the test when none comes in time.</summary>
    public async Task<T> WaitFor<T>(TimeSpan timeout, Func<T, bool>? match = null) where T : PlaybackEvent
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var found = _events.OfType<T>().FirstOrDefault(e => match?.Invoke(e) ?? true);
            if (found is not null) return found;
            if (waited.Elapsed > timeout)
                Assert.Fail($"No matching {typeof(T).Name} within {timeout.TotalSeconds:0} s; got: {string.Join(", ", _events)}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Asks until the answer passes. Fails the test with the last answer when none passes in time.</summary>
    /// <returns>The answer that passed and how long it took.</returns>
    public async Task<(T Value, TimeSpan After)> Until<T>(Func<Task<T>> ask, Func<T, bool> passes, TimeSpan timeout, string what)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var value = await ask();
            if (passes(value))
            {
                Note($"{what}: {value} after {waited.Elapsed.TotalSeconds:0.00} s");
                return (value, waited.Elapsed);
            }

            if (waited.Elapsed > timeout) Assert.Fail($"{what}: not within {timeout.TotalSeconds:0} s; last answer {value}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
