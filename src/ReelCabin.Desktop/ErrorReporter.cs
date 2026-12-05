using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using ReelCabin.Core.Activity;

namespace ReelCabin.Desktop;

/// <summary>
/// The last-chance handler: an exception nothing else caught (on the UI thread, on any thread, or in a task nobody
/// awaited) is appended to error.log in the data folder and shown in the activity panel. Saved API keys, URL key
/// parameters and bearer tokens never reach either: they are masked first.
/// <para>
/// A handled error on the UI thread can come back on every frame, so the log is bounded three ways: an error seen in
/// the last minute is counted instead of written, one entry holds at most <see cref="MaxEntryChars"/>, and a log of
/// <see cref="MaxLogBytes"/> becomes error.log.old, replacing the one before it.
/// </para>
/// </summary>
public sealed partial class ErrorReporter(
    ActivityHub hub,
    string logPath,
    Func<string?> tmdbKey,
    TimeProvider? time = null,
    Func<string?>? omdbKey = null)
{
    public const long MaxLogBytes = 1024 * 1024;
    private const int MaxEntryChars = 64 * 1024;
    private const int MaxMessageChars = 300;
    private const int MaxRemembered = 16;
    private const string Hint = "Details are in error.log in the ReelCabin data folder.";
    private static readonly TimeSpan RepeatWindow = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Seen> _seen = [];
    private bool _installed;

    /// <summary>Hooks the three unhandled-exception events. Call once, after the services are built.</summary>
    public void Install()
    {
        lock (_gate)
        {
            if (_installed) return;
            _installed = true;
        }

        // The window stays usable: the problem shows on the status bar instead of closing the app.
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            Report(e.Exception, "UI thread");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Report(ex, e.IsTerminating ? "background thread, closing" : "background thread");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Report(e.Exception, "background task");
            e.SetObserved();
        };
    }

    /// <summary>Writes the exception to error.log and logs it to the activity panel. Never throws.</summary>
    public void Report(Exception exception, string source)
    {
        var details = Cut(Mask(exception.ToString()), MaxEntryChars);
        lock (_gate)
        {
            var key = $"{source}|{details}";
            var now = _time.GetTimestamp();
            var repeats = 0;
            if (_seen.TryGetValue(key, out var seen))
            {
                if (_time.GetElapsedTime(seen.WrittenAt, now) < RepeatWindow)
                {
                    seen.Repeats++;
                    return;
                }

                repeats = seen.Repeats;
            }
            else if (_seen.Count >= MaxRemembered)
            {
                _seen.Remove(_seen.MinBy(s => s.Value.WrittenAt).Key);
            }

            _seen[key] = new Seen { WrittenAt = now };
            try
            {
                StartANewLogWhenFull();
                var counted = repeats switch
                {
                    0 => "",
                    1 => $"Repeated 1 more time.{Environment.NewLine}",
                    _ => string.Create(CultureInfo.InvariantCulture, $"Repeated {repeats} more times.{Environment.NewLine}"),
                };
                File.AppendAllText(logPath,
                    string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:O} ({source}){Environment.NewLine}{counted}{details}{Environment.NewLine}{Environment.NewLine}"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The activity panel still gets it.
            }
        }

        hub.Log(ActivityLevel.Error, $"Something went wrong: {Cut(Mask(UserMessage(exception)), MaxMessageChars)}", Hint);
    }

    private static string UserMessage(Exception exception)
    {
        if (exception is AggregateException aggregate)
        {
            var inner = aggregate.Flatten().InnerExceptions.FirstOrDefault();
            if (inner is not null && !string.IsNullOrWhiteSpace(inner.Message)) return inner.Message;
            return "An unexpected background error occurred.";
        }

        return string.IsNullOrWhiteSpace(exception.Message)
            ? "An unexpected error occurred."
            : exception.Message;
    }

    private void StartANewLogWhenFull()
    {
        if (new FileInfo(logPath) is { Exists: true, Length: >= MaxLogBytes }) File.Move(logPath, logPath + ".old", overwrite: true);
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : string.Concat(text.AsSpan(0, max), "…");

    private sealed class Seen
    {
        public long WrittenAt { get; init; }

        public int Repeats { get; set; }
    }

    private string Mask(string text)
    {
        text = ApiKeyParameter().Replace(text, "api_key=***");
        text = OmdbKeyParameter().Replace(text, "apikey=***");
        text = BearerToken().Replace(text, "Bearer ***");
        text = MaskSecret(text, tmdbKey);
        if (omdbKey is not null) text = MaskSecret(text, omdbKey);
        return text;
    }

    private static string MaskSecret(string text, Func<string?> readKey)
    {
        string? key;
        try
        {
            key = readKey()?.Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            key = null;
        }

        return string.IsNullOrEmpty(key) ? text : text.Replace(key, "***", StringComparison.Ordinal);
    }

    [GeneratedRegex("api_key=[^&\\s\"']+", RegexOptions.IgnoreCase)]
    private static partial Regex ApiKeyParameter();

    [GeneratedRegex("apikey=[^&\\s\"']+", RegexOptions.IgnoreCase)]
    private static partial Regex OmdbKeyParameter();

    [GeneratedRegex("Bearer\\s+[A-Za-z0-9._\\-]+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerToken();
}
