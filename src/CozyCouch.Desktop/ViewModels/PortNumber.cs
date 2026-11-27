using System.Globalization;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>A port as typed into Settings or the Sharing page.</summary>
internal static class PortNumber
{
    public const string Problem = "The port is a number from 1 to 65535.";

    public static bool TryRead(string text, out int port) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 1 and <= 65535;
}
