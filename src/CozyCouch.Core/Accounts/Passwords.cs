using System.Globalization;
using System.Security.Cryptography;

namespace CozyCouch.Core.Accounts;

/// <summary>
/// PBKDF2-SHA256 with a salt per password. The work factor is stored in the hash, so raising
/// <see cref="Iterations"/> later leaves old hashes verifiable. Synchronous and slow on purpose: keep it off the UI thread.
/// </summary>
public static class Passwords
{
    public const int MinLength = 10;

    private const string Scheme = "pbkdf2-sha256";
    private const int Iterations = 600_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    private static readonly byte[] DummySalt = new byte[SaltBytes];

    // A password that walks one of these, either way, is among the first a guesser tries.
    private static readonly string[] Runs = BothWays(
        string.Concat(Enumerable.Repeat("1234567890", 5)),
        "abcdefghijklmnopqrstuvwxyz",
        "qwertyuiopasdfghjklzxcvbnm");

    // The longest block that, repeated, still counts as no password: "1234" in "123412341234".
    private const int LongestRepeated = 4;

    private static readonly Lazy<HashSet<string>> Common = new(ReadCommon);

    /// <summary>
    /// True for a password a guesser tries early, however long it is: a listed one, a listed word or the account's name
    /// with only digits and symbols around it, a short block repeated, or a run along the digits, the alphabet or the
    /// keyboard. Asked when a password is set, never when one is checked, so a password stored earlier keeps working.
    /// </summary>
    public static bool IsTooEasy(string password, string accountName)
    {
        var text = password.Trim().ToLowerInvariant();
        var name = accountName.Trim().ToLowerInvariant();
        var word = WithoutPadding(text);

        return string.Equals(text, name, StringComparison.Ordinal) || string.Equals(word, name, StringComparison.Ordinal)
            || Common.Value.Contains(text) || Common.Value.Contains(word)
            || IsRepeated(text) || Runs.Any(run => run.Contains(text, StringComparison.Ordinal));
    }

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(password, salt, Iterations, HashBytes);
        return string.Create(CultureInfo.InvariantCulture, $"{Scheme}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}");
    }

    /// <summary>False for a wrong password and for a stored value that is not one of ours.</summary>
    public static bool Verify(string password, string stored)
    {
        var parts = stored.Split('$');
        if (parts is not [Scheme, var iterationText, var saltText, var hashText]
            || !int.TryParse(iterationText, NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
            || iterations <= 0
            || !TryBase64(saltText, out var salt)
            || !TryBase64(hashText, out var expected)
            || expected.Length == 0)
            return false;

        var actual = Derive(password, salt, iterations, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>The work of a failed <see cref="Verify"/>, so an unknown name costs the same time as a wrong password.</summary>
    public static void VerifyNothing(string password) => Derive(password, DummySalt, Iterations, HashBytes);

    // What is left of "!!password2026" once what surrounds the word is gone.
    private static string WithoutPadding(string text)
    {
        var first = 0;
        var end = text.Length;
        while (first < end && !char.IsLetter(text[first])) first++;
        while (end > first && !char.IsLetter(text[end - 1])) end--;
        return text[first..end];
    }

    private static bool IsRepeated(string text) =>
        Enumerable.Range(1, LongestRepeated).Any(block =>
            text.Length > block && Enumerable.Range(block, text.Length - block).All(i => text[i] == text[i - block]));

    private static string[] BothWays(params string[] runs) =>
        [.. runs, .. runs.Select(run => new string([.. run.Reverse()]))];

    private static HashSet<string> ReadCommon()
    {
        using var stream = typeof(Passwords).Assembly.GetManifestResourceStream("CommonPasswords.txt")
            ?? throw new InvalidOperationException("The list of common passwords is missing from the build.");
        using var reader = new StreamReader(stream);

        var common = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0) common.Add(line);
        }

        return common;
    }

    private static byte[] Derive(string password, byte[] salt, int iterations, int length) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, length);

    private static bool TryBase64(string text, out byte[] bytes)
    {
        try
        {
            bytes = Convert.FromBase64String(text);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }
}
