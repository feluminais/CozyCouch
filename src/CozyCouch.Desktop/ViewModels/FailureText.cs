using CozyCouch.Core.Remote;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>What a viewer is told when something stands between them and the library. One place, so the Connect screen and the panel can't drift apart.</summary>
public static class FailureText
{
    public const string SignedOut = "You've been signed out of this library.";
    public const string IdentityChanged = "This server's identity changed. Ask for a new invite.";
    public const string InviteDead = "This invite no longer works. Ask for a new one.";
    public const string Locked = "Too many tries. Wait 15 minutes.";
    public const string Busy = "The server is busy. Try again in a moment.";
    public const string WrongCode = "Wrong code. Check it and try again.";
    public const string NewCode = "Get a new code.";
    public const string NoNearbyAnswer = "Can't reach that PC. Check that both devices are on the same network.";
    public const string NoAnswerAtAddress = "Can't reach that PC. Check the address and that both devices are on the same network.";
    public const string NotVerified = "Couldn't verify that PC. Get a new code and try again.";
    public const string NothingFound =
        "No library found. Check that both devices are on the same network, not a guest Wi-Fi, and that a code is showing on the other PC.";
    public const string FileMissing = "File missing";
    public const string NothingShared = "Nothing is shared with you yet.";
    public const string LoadFailed = "Couldn't load this page.";

    public static string Unreachable(string server) => $"Can't reach {server}. Their PC may be off or asleep, or sharing is off.";

    /// <param name="state">The state of the link.</param>
    /// <param name="server">The server's name.</param>
    /// <param name="serverVersion">The API version it last gave, which says which side is behind on a mismatch.</param>
    public static string For(ConnectionState state, string server, int? serverVersion) => state switch
    {
        ConnectionState.Unreachable => Unreachable(server),
        ConnectionState.SignedOut => SignedOut,
        ConnectionState.IdentityChanged => IdentityChanged,
        ConnectionState.VersionMismatch when serverVersion < ApiVersion.Current => "Update CozyCouch on the owner's PC.",
        ConnectionState.VersionMismatch => "Update CozyCouch on this PC.",
        _ => $"Connecting to {server}…",
    };
}
