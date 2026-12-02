using System.Security.Cryptography;
using ReelCabin.Core.Accounts;

namespace ReelCabin.Core.Tests.Accounts;

public sealed class PasswordsTests
{
    [Fact]
    public void Hash_RoundTrips()
    {
        var stored = Passwords.Hash("correct horse battery");

        Assert.StartsWith("pbkdf2-sha256$600000$", stored, StringComparison.Ordinal);
        Assert.True(Passwords.Verify("correct horse battery", stored));
        Assert.False(Passwords.Verify("correct horse batterx", stored));
    }

    [Fact]
    public void Hash_IsSaltedDifferently()
    {
        Assert.NotEqual(Passwords.Hash("same password"), Passwords.Hash("same password"));
    }

    [Fact]
    public void Verify_KeepsWorkingAfterIterationsChange()
    {
        // A hash made when the work factor was lower, as an older version of the app would have stored it.
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2("old password!", salt, 1000, HashAlgorithmName.SHA256, 32);
        var stored = $"pbkdf2-sha256$1000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";

        Assert.True(Passwords.Verify("old password!", stored));
        Assert.False(Passwords.Verify("new password!", stored));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain text")]
    [InlineData("pbkdf2-sha256$abc$AAAA$AAAA")]
    [InlineData("pbkdf2-sha256$0$AAAA$AAAA")]
    [InlineData("pbkdf2-sha256$1000$not base64!$AAAA")]
    [InlineData("pbkdf2-sha256$1000$AAAA$")]
    [InlineData("md5$1000$AAAA$AAAA")]
    public void Verify_RejectsAStoredValueThatIsNotOurs(string stored)
    {
        Assert.False(Passwords.Verify("anything at all", stored));
    }

    [Theory]
    [InlineData("1234567890")] // a run of digits
    [InlineData("0987654321")]
    [InlineData("qwertyuiop")] // a run along the keyboard
    [InlineData("abcdefghijkl")]
    [InlineData("aaaaaaaaaaaa")] // a short run repeated
    [InlineData("abababababab")]
    [InlineData("123412341234")]
    [InlineData("password123")] // a listed word with digits and symbols around it
    [InlineData("Password2026!")]
    [InlineData("!!iloveyou!!")]
    [InlineData("123456qwerty")]
    [InlineData("1q2w3e4r5t")] // listed whole
    [InlineData("1QAZ2WSX3EDC")]
    [InlineData("ReelCabin2026")]
    [InlineData("  password123  ")]
    public void IsTooEasy_ForWhatGuessersTryFirst(string password) => Assert.True(Passwords.IsTooEasy(password, "Anna"));

    [Theory]
    [InlineData("Maximilian Roth", "maximilian roth")]
    [InlineData("Maximilian", "MAXIMILIAN2026")]
    public void IsTooEasy_ForTheAccountsOwnName(string name, string password) => Assert.True(Passwords.IsTooEasy(password, name));

    [Theory]
    [InlineData("correct horse battery")]
    [InlineData("a brand new password")]
    [InlineData("long enough now")]
    [InlineData("summer-rain-on-tuesdays")]
    [InlineData("password123 but then some more")]
    [InlineData("7391046258")]
    [InlineData("Tr4m-lines-at-dusk")]
    public void IsTooEasy_NotForOtherPasswords(string password) => Assert.False(Passwords.IsTooEasy(password, "Anna"));

    [Fact]
    public void VerifyNothing_DoesNotThrow() => Passwords.VerifyNothing("whatever");
}
