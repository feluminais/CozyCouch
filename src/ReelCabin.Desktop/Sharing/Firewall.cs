using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ReelCabin.Desktop.Sharing;

/// <summary>What Windows Firewall does with connections to the app on one kind of network.</summary>
public enum FirewallAccess
{
    /// <summary>A rule lets connections in.</summary>
    Allowed,

    /// <summary>A rule blocks them. A block rule wins over an allow rule.</summary>
    Blocked,

    /// <summary>No rule names the app, so Windows asks the first time the app listens.</summary>
    NoRule,

    /// <summary>The firewall is off for that kind of network, so it lets everything in.</summary>
    Off,
}

public sealed record FirewallState(FirewallAccess Private, FirewallAccess Public);

/// <summary>One inbound rule as Windows Firewall keeps it.</summary>
/// <param name="Program">The program the rule names, or null for a rule on every program.</param>
/// <param name="Profiles">The NET_FW_PROFILE_TYPE2 bits: 1 Domain, 2 Private, 4 Public.</param>
/// <param name="Protocol">6 for TCP, 17 for UDP, 256 for any.</param>
public sealed record FirewallRule(string? Program, bool Enabled, bool Allow, int Profiles, int Protocol);

/// <summary>Windows Firewall's rules for this app, and the one change the app makes to them.</summary>
public interface IFirewall
{
    /// <returns>Null when the firewall can't be read.</returns>
    FirewallState? Read();

    /// <summary>
    /// Replaces every inbound rule for the app with one that lets it in on Private networks, and on Public ones too when
    /// <paramref name="publicToo"/> is set. Windows asks for an administrator's consent first.
    /// </summary>
    /// <returns>False when the owner said no to Windows' question.</returns>
    /// <exception cref="InvalidOperationException">The rules couldn't be changed.</exception>
    Task<bool> AllowAsync(bool publicToo);

    /// <summary>Opens Windows' list of apps allowed through the firewall.</summary>
    void OpenSettings();
}

/// <summary>Windows Firewall, read through its COM policy object and changed through an elevated netsh.</summary>
public sealed class WindowsFirewall(string program) : IFirewall
{
    private const int PrivateProfile = 2;
    private const int PublicProfile = 4;
    private const int Inbound = 1;
    private const int Cancelled = 1223; // ERROR_CANCELLED: the owner said no to the consent prompt.

    public FirewallState? Read()
    {
        if (!OperatingSystem.IsWindows() || Type.GetTypeFromProgID("HNetCfg.FwPolicy2") is not { } type) return null;
        dynamic? policy = null;
        try
        {
            policy = Activator.CreateInstance(type)!;
            var rules = new List<FirewallRule>();
            foreach (var rule in policy.Rules)
            {
                if ((int)rule.Direction != Inbound) continue;
                rules.Add(new FirewallRule((string?)rule.ApplicationName, (bool)rule.Enabled, (int)rule.Action == 1,
                    (int)rule.Profiles, (int)rule.Protocol));
            }

            return Evaluate(rules, program, (bool)policy.FirewallEnabled[PrivateProfile], (bool)policy.FirewallEnabled[PublicProfile]);
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidCastException
                                      or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return null;
        }
        finally
        {
            if (policy is not null) Marshal.FinalReleaseComObject(policy);
        }
    }

    public async Task<bool> AllowAsync(bool publicToo)
    {
        if (program.Contains('"', StringComparison.Ordinal)) throw new InvalidOperationException("The program path holds a quote.");
        var profiles = publicToo ? "private,public" : "private";
        // One consent prompt for both steps. netsh's delete fails when nothing matches, so "&" rather than "&&".
        var commands =
            $"netsh advfirewall firewall delete rule name=all dir=in program=\"{program}\" & " +
            $"netsh advfirewall firewall add rule name=\"ReelCabin\" dir=in action=allow enable=yes profile={profiles} program=\"{program}\"";
        var start = new ProcessStartInfo("cmd.exe", $"/c \"{commands}\"")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Cancelled)
        {
            return false;
        }

        if (process is null) throw new InvalidOperationException("netsh didn't start.");
        using (process)
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(FormattableString.Invariant($"netsh failed with exit code {process.ExitCode}."));
            }
        }

        return true;
    }

    public void OpenSettings() =>
        Process.Start(new ProcessStartInfo("control.exe", "/name Microsoft.WindowsFirewall /page pageConfigureApps")
        {
            UseShellExecute = true,
        })?.Dispose();

    /// <summary>What the rules do with TCP connections to <paramref name="program"/> on Private and Public networks.</summary>
    public static FirewallState Evaluate(IEnumerable<FirewallRule> rules, string program, bool privateOn, bool publicOn)
    {
        var mine = rules.Where(r => r.Enabled && r.Protocol is 6 or 256 && Names(r.Program, program)).ToList();
        return new FirewallState(Access(mine, PrivateProfile, privateOn), Access(mine, PublicProfile, publicOn));
    }

    private static FirewallAccess Access(List<FirewallRule> rules, int profile, bool firewallOn)
    {
        if (!firewallOn) return FirewallAccess.Off;
        var covering = rules.Where(r => (r.Profiles & profile) != 0).ToList();
        if (covering.Any(r => !r.Allow)) return FirewallAccess.Blocked;
        return covering.Count > 0 ? FirewallAccess.Allowed : FirewallAccess.NoRule;
    }

    private static bool Names(string? ruleProgram, string program)
    {
        if (string.IsNullOrEmpty(ruleProgram)) return false;
        try
        {
            return string.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(ruleProgram)), Path.GetFullPath(program),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
