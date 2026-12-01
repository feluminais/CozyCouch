using CozyCouch.Core.Activity;

namespace CozyCouch.Desktop;

/// <summary>What the activity log says when a corrupt settings file was moved aside and the app runs on defaults.</summary>
public static class SettingsNotice
{
    /// <param name="hub">Where the entry goes.</param>
    /// <param name="keptAs">The full path the corrupt file was moved to.</param>
    public static void LogReset(ActivityHub hub, string keptAs) => hub.Log(
        ActivityLevel.Warning,
        "Settings were reset",
        $"The settings file couldn't be read, so CozyCouch runs on default settings. Enter your keys and choices again in Settings. The old file is kept as {Path.GetFileName(keptAs)} in {Path.GetDirectoryName(keptAs)}.");
}
