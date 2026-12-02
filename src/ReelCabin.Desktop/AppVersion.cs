using System.Reflection;

namespace ReelCabin.Desktop;

/// <summary>The version this build says it is.</summary>
public static class AppVersion
{
    /// <summary>Such as "0.2.0-beta", without the commit hash the SDK appends.</summary>
    public static string Running { get; } = Read();

    private static string Read()
    {
        var assembly = typeof(AppVersion).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3)
            ?? "1.0.0";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus > 0 ? version[..plus] : version;
    }
}
