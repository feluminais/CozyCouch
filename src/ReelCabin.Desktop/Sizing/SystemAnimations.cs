using System.Runtime.InteropServices;

namespace ReelCabin.Desktop.Sizing;

/// <summary>Windows' own "Animation effects" setting (Settings > Accessibility > Visual effects).</summary>
internal static class SystemAnimations
{
    private const uint GetClientAreaAnimation = 0x1042;

    /// <summary>True also when Windows doesn't say.</summary>
    public static bool Enabled()
    {
        var enabled = 1;
        return !SystemParametersInfo(GetClientAreaAnimation, 0, ref enabled, 0) || enabled != 0;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint flags);
}
