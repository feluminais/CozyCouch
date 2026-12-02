namespace ReelCabin.Core;

public static class AppPaths
{
    public const string DataDirEnvVar = "REELCABIN_DATA_DIR";
    private const string LegacyDataDirEnvVar = "COZYCOUCH_DATA_DIR";

    // Read on every access so a test can override the root per run.
    public static string DataDir
    {
        get
        {
            var dir = ResolveDataDir(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetEnvironmentVariable(DataDirEnvVar),
                Environment.GetEnvironmentVariable(LegacyDataDirEnvVar));
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    internal static string ResolveDataDir(string localAppData, string? currentOverride, string? legacyOverride)
    {
        if (!string.IsNullOrWhiteSpace(currentOverride)) return currentOverride;
        if (!string.IsNullOrWhiteSpace(legacyOverride)) return legacyOverride;

        var current = Path.Combine(localAppData, "ReelCabin");
        var legacy = Path.Combine(localAppData, "CozyCouch");
        // Keep upgrades on their original library, settings, and sharing keys, including during a rollback.
        return !Directory.Exists(current) && Directory.Exists(legacy) ? legacy : current;
    }

    public static string DatabasePath => Path.Combine(DataDir, "library.db");

    public static string ImagesDir => Path.Combine(DataDir, "images");

    /// <summary>IMDb's ratings as loaded from its files; a database apart from the library's.</summary>
    public static string ImdbDataPath => Path.Combine(DataDir, "imdb.db");

    public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    /// <summary>Where unhandled exceptions are written, for a bug report.</summary>
    public static string ErrorLogPath => Path.Combine(DataDir, "error.log");
}
