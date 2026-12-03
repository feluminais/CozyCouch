using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Agreement.JPake;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Security;

namespace ReelCabin.Core.Remote;

public enum PairingSide { Device, Server }

// Every number is the base64 of its unsigned big-endian bytes, which any J-PAKE library can read.

public sealed record PairRound1(string Gx1, string Gx2, string[] Proof1, string[] Proof2);

public sealed record PairRound2(string A, string[] Proof);

/// <summary>The other end sent something the exchange can't use: malformed, or a proof that doesn't hold.</summary>
public sealed class PairingMessageException(Exception? innerException = null) : Exception("The pairing message was refused.", innerException);

/// <summary>
/// One end of a J-PAKE exchange (RFC 8236) over the 6-digit code. Both ends come out with the same key only if they
/// hold the same code, and watching or tampering with the messages gives nothing to test guesses against: each try
/// costs a live exchange. The tags then show which certificate each end saw, so a relay in the middle, which has to
/// present its own, can't pass. One instance serves one exchange.
/// </summary>
public sealed class PairingExchange
{
    // Keep the original protocol v1 identities and proof label for mixed-version pairing.
    private const string DeviceId = "cozycouch-device";
    private const string ServerId = "cozycouch-server";

    // The group's numbers are 3072 bits. Anything longer is no answer of an honest peer, and costs time to work on.
    private const int MaxNumberBytes = 384;

    private readonly PairingSide _side;
    private readonly JPakeParticipant _participant;
    private byte[]? _key;

    public PairingExchange(PairingSide side, string code)
        : this(side, code, new SecureRandom())
    {
    }

    /// <param name="random">Fixed only to write an exchange another client's tests can replay.</param>
    internal PairingExchange(PairingSide side, string code, SecureRandom random)
    {
        _side = side;
        _participant = new JPakeParticipant(
            side == PairingSide.Device ? DeviceId : ServerId,
            code.ToCharArray(),
            JPakePrimeOrderGroups.NIST_3072,
            new Sha256Digest(),
            random);

        var round = _participant.CreateRound1PayloadToSend();
        Round1 = new PairRound1(Text(round.Gx1), Text(round.Gx2), Texts(round.KnowledgeProofForX1), Texts(round.KnowledgeProofForX2));
    }

    /// <summary>What this end sends first.</summary>
    public PairRound1 Round1 { get; }

    private string PeerId => _side == PairingSide.Device ? ServerId : DeviceId;

    /// <returns>What this end sends second.</returns>
    /// <exception cref="PairingMessageException">The message was refused.</exception>
    public PairRound2 Receive(PairRound1 other) => Checked(() =>
    {
        _participant.ValidateRound1PayloadReceived(new JPakeRound1Payload(
            PeerId, Number(other.Gx1), Number(other.Gx2), Proof(other.Proof1), Proof(other.Proof2)));

        var round = _participant.CreateRound2PayloadToSend();
        return new PairRound2(Text(round.A), Texts(round.KnowledgeProofForX2s));
    });

    /// <summary>Ends the exchange: <see cref="Tag"/> works from here on.</summary>
    /// <exception cref="PairingMessageException">The message was refused.</exception>
    public void Receive(PairRound2 other) => Checked(() =>
    {
        _participant.ValidateRound2PayloadReceived(new JPakeRound2Payload(PeerId, Number(other.A), Proof(other.Proof)));

        _key = SHA256.HashData(_participant.CalculateKeyingMaterial().ToByteArrayUnsigned());
        return true;
    });

    /// <summary>What <paramref name="of"/> sends to show it got the same key, over this certificate.</summary>
    /// <exception cref="InvalidOperationException">The exchange hasn't finished.</exception>
    public string Tag(PairingSide of, string session, string fingerprint)
    {
        if (_key is null) throw new InvalidOperationException("The exchange hasn't finished.");

        var side = of == PairingSide.Device ? "device" : "server";
        var message = $"cozycouch-pair|{side}|{session}|{fingerprint.ToLowerInvariant()}";
        return Convert.ToBase64String(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(message)));
    }

    public static bool TagsMatch(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static T Checked<T>(Func<T> step)
    {
        try
        {
            return step();
        }
        catch (Exception e) when (e is CryptoException or ArgumentException or FormatException or ArithmeticException)
        {
            throw new PairingMessageException(e);
        }
    }

    // The JSON comes from whoever connected, so the record's non-null types promise nothing yet.
    private static BigInteger Number(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > (MaxNumberBytes + 2) / 3 * 4) throw new PairingMessageException();

        var bytes = Convert.FromBase64String(text);
        return bytes.Length is > 0 and <= MaxNumberBytes ? new BigInteger(1, bytes) : throw new PairingMessageException();
    }

    private static BigInteger[] Proof(string[]? parts) =>
        parts is { Length: 2 } ? [Number(parts[0]), Number(parts[1])] : throw new PairingMessageException();

    private static string Text(BigInteger number) => Convert.ToBase64String(number.ToByteArrayUnsigned());

    private static string[] Texts(BigInteger[] numbers) => [.. numbers.Select(Text)];
}
