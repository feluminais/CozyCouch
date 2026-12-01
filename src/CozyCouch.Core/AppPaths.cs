namespace CozyCouch.Core;

public static class AppPaths
{
    public const string DataDirEnvVar = "COZYCOUCH_DATA_DIR";

    // Read on every access so a test can override the root per run.
    public static string DataDir
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(DataDirEnvVar);
            var dir = string.IsNullOrWhiteSpace(overridden)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CozyCouch")
                : overridden;
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string DatabasePath => Path.Combine(DataDir, "library.db");

    public static string ImagesDir => Path.Combine(DataDir, "images");

    /// <summary>IMDb's ratings as loaded from its files; a database apart from the library's.</summary>
    public static string ImdbDataPath => Path.Combine(DataDir, "imdb.db");

    public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    /// <summary>Where unhandled exceptions are written, for a bug report.</summary>
    public static string ErrorLogPath => Path.Combine(DataDir, "error.log");
}
