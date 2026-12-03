using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Org.BouncyCastle.Crypto.Prng;
using Org.BouncyCastle.Security;
using ReelCabin.Core.Accounts;
using ReelCabin.Core.Remote;

namespace ReelCabin.Server.Tests;

/// <summary>
/// What a client in another language has to produce or read byte for byte, beside the API's JSON: a pairing exchange
/// (tests/fixtures/pairing), the discovery datagrams (tests/fixtures/discovery) and an invite string
/// (tests/fixtures/invite). Each comes from the desktop's own code with fixed inputs. With REELCABIN_WRITE_FIXTURES=1
/// the files are written instead of compared.
/// </summary>
public sealed class ClientFixturesTests
{
    private const string Code = "481516";
    private const string Session = "pairing-session";
    private const string Fingerprint = "3f9a0c1d5e7b2468ace013579bdf2468ace013579bdf2468ace013579bdf2468";

    // Each end's randoms are SHA-256(label + big-endian 32-bit block number), blocks from 0, bytes taken in order.
    private const string DeviceRandom = "reelcabin-fixture-device";
    private const string ServerRandom = "reelcabin-fixture-server";

    private static readonly InvitePayload Payload = new(
        "Бібліотека Анни", ["192.168.1.20:47880", "[fd00::20]:47880", "media.example.net:47880"], Fingerprint, "invite-code");

    private static JsonSerializerOptions FileOptions { get; } = new() { WriteIndented = true, NewLine = "\n" };

    [Fact]
    public void PairingExchange_MatchesItsFixture()
    {
        var device = new PairingExchange(PairingSide.Device, Code, Fixed(DeviceRandom));
        var server = new PairingExchange(PairingSide.Server, Code, Fixed(ServerRandom));
        var fromServer = server.Receive(device.Round1);
        var fromDevice = device.Receive(server.Round1);
        server.Receive(fromDevice);
        device.Receive(fromServer);

        var deviceTag = device.Tag(PairingSide.Device, Session, Fingerprint);
        var serverTag = server.Tag(PairingSide.Server, Session, Fingerprint);
        Assert.True(PairingExchange.TagsMatch(deviceTag, server.Tag(PairingSide.Device, Session, Fingerprint)));

        var fixture = new JsonObject
        {
            ["code"] = Code,
            ["session"] = Session,
            ["fingerprint"] = Fingerprint,
            ["deviceRandom"] = DeviceRandom,
            ["serverRandom"] = ServerRandom,
            ["round1"] = Json(new PairRound1Request(device.Round1)),
            ["round1Reply"] = Json(new PairRound1Reply(Session, server.Round1)),
            ["round2"] = Json(new PairRound2Request(Session, fromDevice)),
            ["round2Reply"] = Json(new PairRound2Reply(fromServer)),
            ["confirm"] = Json(new PairConfirmRequest(Session, deviceTag)),
            ["confirmReply"] = Json(new PairConfirmReply { Tag = serverTag, Invite = InviteString.Encode(Payload) }),
        };

        MatchOrWrite(fixture, "pairing", "exchange.json");
    }

    [Fact]
    public void DiscoveryDatagrams_MatchTheirFixture()
    {
        const string nonce = "00112233445566778899aabbccddeeff";
        var fixture = new JsonObject
        {
            ["port"] = Discovery.Port,
            ["maxBytes"] = Discovery.MaxBytes,
            ["probe"] = Datagram(Discovery.Probe(nonce, null), new JsonObject { ["nonce"] = nonce, ["fingerprint"] = null }),
            ["probeForOne"] = Datagram(Discovery.Probe(nonce, Fingerprint), new JsonObject { ["nonce"] = nonce, ["fingerprint"] = Fingerprint }),
            ["reply"] = Datagram(
                Discovery.Reply(nonce, 47880, Fingerprint, "Бібліотека Анни"),
                new JsonObject { ["nonce"] = nonce, ["port"] = 47880, ["fingerprint"] = Fingerprint, ["api"] = ApiVersion.Current, ["name"] = "Бібліотека Анни" }),
            ["replyUnnamed"] = Datagram(
                Discovery.Reply(nonce, 47881, Fingerprint, null),
                new JsonObject { ["nonce"] = nonce, ["port"] = 47881, ["fingerprint"] = Fingerprint, ["api"] = ApiVersion.Current, ["name"] = null }),
        };

        MatchOrWrite(fixture, "discovery", "datagrams.json");
    }

    [Fact]
    public void InviteString_MatchesItsFixture()
    {
        var text = InviteString.Encode(Payload);
        Assert.True(InviteString.TryDecode(text, out _));

        var fixture = new JsonObject
        {
            ["text"] = text,
            ["payload"] = new JsonObject
            {
                ["serverName"] = Payload.ServerName,
                ["addresses"] = new JsonArray([.. Payload.Addresses.Select(address => (JsonNode)address)]),
                ["fingerprint"] = Payload.Fingerprint,
                ["code"] = Payload.Code,
            },
        };

        MatchOrWrite(fixture, "invite", "invite.json");
    }

    private static JsonNode Json<T>(T value) => JsonSerializer.SerializeToNode(value, ApiJson.Options)!;

    private static JsonObject Datagram(byte[] data, JsonObject fields)
    {
        fields["base64"] = Convert.ToBase64String(data);
        return fields;
    }

    private static SecureRandom Fixed(string label) => new(new FixedGenerator(label));

    private static void MatchOrWrite(JsonObject fixture, string folderName, string fileName)
    {
        var folder = Path.Combine(ApiFixturesTests.RepoRoot(), "tests", "fixtures", folderName);
        var path = Path.Combine(folder, fileName);
        if (Environment.GetEnvironmentVariable("REELCABIN_WRITE_FIXTURES") == "1")
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, fixture.ToJsonString(FileOptions) + "\n");
            return;
        }

        Assert.True(File.Exists(path), $"{folderName}/{fileName} is missing. Run with REELCABIN_WRITE_FIXTURES=1 to write it.");
        Assert.True(
            JsonNode.DeepEquals(fixture, JsonNode.Parse(File.ReadAllText(path))),
            $"{folderName}/{fileName} is out of date. Run with REELCABIN_WRITE_FIXTURES=1 to write it.");
    }

    /// <summary>The same bytes every run, so the exchange comes out the same.</summary>
    private sealed class FixedGenerator(string label) : IRandomGenerator
    {
        private readonly byte[] _label = Encoding.UTF8.GetBytes(label);
        private byte[] _block = [];
        private int _blocks;
        private int _used;

        public void AddSeedMaterial(byte[] seed)
        {
            // Fixed: nothing changes the stream.
        }

        public void AddSeedMaterial(ReadOnlySpan<byte> seed)
        {
            // Fixed: nothing changes the stream.
        }

        public void AddSeedMaterial(long seed)
        {
            // Fixed: nothing changes the stream.
        }

        public void NextBytes(byte[] bytes) => NextBytes(bytes.AsSpan());

        public void NextBytes(byte[] bytes, int start, int len) => NextBytes(bytes.AsSpan(start, len));

        public void NextBytes(Span<byte> bytes)
        {
            for (var i = 0; i < bytes.Length; i++)
            {
                if (_used == _block.Length)
                {
                    var input = new byte[_label.Length + 4];
                    _label.CopyTo(input, 0);
                    BinaryPrimitives.WriteInt32BigEndian(input.AsSpan(_label.Length), _blocks++);
                    _block = SHA256.HashData(input);
                    _used = 0;
                }

                bytes[i] = _block[_used++];
            }
        }
    }
}
