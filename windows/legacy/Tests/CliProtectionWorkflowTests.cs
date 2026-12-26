using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using MoldSign.Cli;
using static MoldSign.Core.Tests.SigningCoreTests;

namespace MoldSign.Core.Tests;

public sealed class CliProtectionWorkflowTests
{
    private static byte[] Vector(string name) => File.ReadAllBytes(Path.Combine(VectorFile.RepoRoot, "spec", "vectors", "encryption", name));
    private const string SyntheticPin = "72948316";
    private static string Fingerprint => Convert.ToHexString(SHA256.HashData(Vector("test-recipient.der")));

    // Synthetic eID and independent recipient key from the committed vendor interoperability vectors.
    // Each invocation opens a fresh authenticated handle; no native transport or user certificate store.
    private sealed class EncryptionEid : ICardTransport
    {
        private readonly CosmoXCardTests.ScriptedTransport _authentication = new(CosmoXCardTests.AuthenticationScript());
        private int _remaining = CosmoXCardTests.AuthenticationScript().Length;
        internal readonly CosmoXCardTests.SimulatedSmCard Card;
        internal EncryptionEid(TestIdentity signer, RSA recipient, ushort pinStatus)
        {
            var (enc, mac, ssc) = CosmoXCardTests.SessionAfterAuthentication();
            Card = new(enc, mac, ssc)
            {
                EfContent = signer.Certificate, VerifyStatus = pinStatus,
                Decipher = wrapped => recipient.Decrypt(wrapped, RSAEncryptionPadding.Pkcs1)
            };
            static byte[] T(byte tag, params byte[][] children)
            {
                var body = children.SelectMany(bytes => bytes).ToArray();
                return [tag, checked((byte)body.Length), ..body];
            }
            Card.ExtraFiles[0x7001] = T(0x30, T(0x30, []), T(0x30, T(4, [1])),
                T(0xa1, T(0x30, T(3, [0, 8]), T(10, [2]), T(2, [4]), T(2, [8]), T(0x80, [3]))));
            Card.ExtraFiles[0x7002] = T(0x30, T(0x30, T(12, "Encryption key"u8.ToArray()), T(4, [1])),
                T(0x30, T(4, [2]), T(3, [6, 0x40]), T(2, [2])), T(0xa1, T(0x30, T(0x30, T(4, [])), T(2, [8, 0]))));
            Card.ExtraFiles[0x7005] = T(0x30, T(0x30, []), T(0x30, T(4, [2])),
                T(0xa1, T(0x30, T(0x30, T(4, [0, 2])))));
            Card.ExtraFiles[2] = Vector("test-recipient.der");
        }
        public string ReaderName => LegacySigningTests.EidReader;
        public byte[] Atr => Hex.Decode("3BDF96008131FE4580738421E0574D44415F415350810F78");
        public byte[] Transmit(byte[] command) => _remaining-- > 0 ? _authentication.Transmit(command) : Card.Transmit(command);
        public void Dispose() { _authentication.Dispose(); Card.Dispose(); }
    }

    private sealed class Rig : IDisposable
    {
        internal readonly TestIdentity Signer = new();
        internal readonly FakePki Pki;
        internal readonly RSA Recipient = RSA.Create();
        internal readonly List<EncryptionEid> Cards = [];
        internal ushort Status = 0x9000;
        internal Rig()
        {
            Pki = new(Signer);
            Recipient.ImportPkcs8PrivateKey(Vector("test-private-key.pk8"), out _);
        }
        internal LegacySigningService Service() => LegacySigningTests.Service(Signer, Pki, () =>
        { var card = new EncryptionEid(Signer, Recipient, Status); Cards.Add(card); return card; });
        internal int Commands(int instruction) => Cards.Sum(card => card.Card.Commands.Count(command => command[1] == instruction));
        internal void NoSigning() => Assert.Equal(0, Signer.SignCalls + Pki.TimestampRequests);
        public void Dispose() { Recipient.Dispose(); Pki.Dispose(); Signer.Dispose(); }
    }

    [Fact]
    public void Encryption_certificate_listing_export_and_unmatched_selection_never_request_a_PIN()
    {
        using var files = new TestFiles(); using var rig = new Rig(); var host = new RemainingCliHost();
        Assert.Equal(0, CliApp.Run(["encryption-certs", "--reader", LegacySigningTests.EidReader], host.Value(service: rig.Service)));
        Assert.Contains(Fingerprint, host.Out.ToString()); Assert.Contains("Encryption key", host.Out.ToString());
        var export = Path.Combine(files.DirectoryPath, "recipient.cer");
        Assert.Equal(0, CliApp.Run(["encryption-certs", "--card", Fingerprint.ToLowerInvariant(), "--out", export], host.Value(service: rig.Service)));
        Assert.Equal(Vector("test-recipient.der"), File.ReadAllBytes(export));
        var missing = Path.Combine(files.DirectoryPath, "missing.cer");
        Assert.Equal(1, CliApp.Run(["encryption-certs", "--card", new string('0', 64), "--out", missing], host.Value(service: rig.Service)));
        Assert.False(File.Exists(missing));
        var connections = rig.Cards.Count;
        Assert.Equal(1, CliApp.Run(["encryption-certs", "--card", Fingerprint[..^1], "--out", missing], host.Value(service: rig.Service)));
        Assert.False(File.Exists(missing)); Assert.Equal(connections, rig.Cards.Count);
        Assert.Equal(1, CliApp.Run(["encryption-certs", "--card", Fingerprint, "--out", export], host.Value(service: rig.Service)));
        Assert.Equal(connections, rig.Cards.Count); Assert.Equal(Vector("test-recipient.der"), File.ReadAllBytes(export));
        Assert.Equal(0, rig.Commands(0x20) + rig.Commands(0x2a)); rig.NoSigning();
        Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads); Assert.Empty(host.Prompts); host.NoPhysicalAccess();
    }

    [Fact]
    public void Card_recipient_encryption_uses_the_selected_public_key_without_any_PIN()
    {
        using var files = new TestFiles(); using var rig = new Rig(); var host = new RemainingCliHost();
        var plain = Vector("plain-17.bin"); var input = files.Write("input.bin", plain);
        var output = Path.Combine(files.DirectoryPath, "recipient.p7m");
        Assert.Equal(0, CliApp.Run(["encrypt", input, output, "--card", Fingerprint, "--reader", LegacySigningTests.EidReader], host.Value(service: rig.Service)));
        var cms = new EnvelopedCms(); cms.Decode(File.ReadAllBytes(output));
        Assert.Single(cms.RecipientInfos.Cast<RecipientInfo>());
        cms.Decrypt(cms.RecipientInfos[0], rig.Recipient);
        Assert.Equal(plain, cms.ContentInfo.Content);
        Assert.Equal(plain, File.ReadAllBytes(input));
        Assert.Contains("Saved: " + output, host.Out.ToString());
        Assert.Equal(0, rig.Commands(0x20) + rig.Commands(0x2a)); rig.NoSigning();
        Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads); Assert.Empty(host.Prompts); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData("stdin")]
    [InlineData("environment")]
    [InlineData("prompt")]
    public void Vendor_recipient_envelope_decrypts_with_one_explicit_PIN_and_preserves_its_source(string source)
    {
        using var files = new TestFiles(); using var rig = new Rig(); var host = new RemainingCliHost();
        var original = Vector("vendor-certificate.asymmetric.p7m"); var input = files.Write("vendor.p7m", original);
        var output = Path.Combine(files.DirectoryPath, "restored.bin");
        if (source == "environment") host.Environment["MSIGN_PIN"] = SyntheticPin;
        if (source == "prompt") host.Replies.Enqueue(SyntheticPin);
        string[] flags = source == "stdin" ? ["--pin-stdin", "--silent"] : [];
        Assert.Equal(0, CliApp.Run(["decrypt", input, output, "--card", Fingerprint, ..flags],
            host.Value(source == "stdin" ? SyntheticPin + "\n" : "", redirected: source != "prompt", service: rig.Service)));
        Assert.Equal(Vector("plain-1024.bin"), File.ReadAllBytes(output)); Assert.Equal(original, File.ReadAllBytes(input));
        Assert.Equal(1, rig.Commands(0x20)); Assert.Equal(1, rig.Commands(0x2a)); rig.NoSigning();
        if (source == "stdin") Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads);
        Assert.Equal(source == "prompt" ? 1 : 0, host.Prompts.Count);
        Assert.Contains("does not authenticate", host.Error.ToString());
        Assert.DoesNotContain(SyntheticPin, host.Out.ToString() + host.Error.ToString()); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData(0x63c2, 3)]
    [InlineData(0x6983, 4)]
    [InlineData(0x6985, 1)]
    public void Recipient_PIN_refusals_stop_once_without_output_or_decipher(int status, int exit)
    {
        using var files = new TestFiles(); using var rig = new Rig(); var host = new RemainingCliHost(); rig.Status = (ushort)status;
        var original = Vector("vendor-certificate.asymmetric.p7m"); var input = files.Write("vendor.p7m", original);
        var output = Path.Combine(files.DirectoryPath, "must-not-exist.bin");
        Assert.Equal(exit, CliApp.Run(["decrypt", input, output, "--card", Fingerprint, "--pin-stdin"], host.Value(SyntheticPin + "\n", service: rig.Service)));
        Assert.Equal(1, rig.Commands(0x20)); Assert.Equal(0, rig.Commands(0x2a));
        Assert.False(File.Exists(output)); Assert.Equal(original, File.ReadAllBytes(input));
        Assert.Empty(host.Prompts); Assert.DoesNotContain(SyntheticPin, host.Error.ToString()); rig.NoSigning(); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("short")]
    [InlineData("unmatched")]
    public void Unavailable_authorization_or_recipient_never_falls_back_to_an_environment_PIN(string issue)
    {
        using var files = new TestFiles(); using var rig = new Rig(); var host = new RemainingCliHost();
        host.Environment["MSIGN_PIN"] = "must-not-fallback";
        var input = files.Write("vendor.p7m", Vector("vendor-certificate.asymmetric.p7m"));
        var output = Path.Combine(files.DirectoryPath, "restored.bin");
        var fingerprint = issue == "unmatched" ? new string('0', 64) : Fingerprint;
        Assert.Equal(1, CliApp.Run(["decrypt", input, output, "--card", fingerprint, "--pin-stdin"], host.Value(issue switch { "short" => "123\n", "unmatched" => SyntheticPin + "\n", _ => "\n" }, service: rig.Service)));
        Assert.Contains(issue switch
        {
            "empty" => "No decryption PIN supplied",
            "short" => "No PIN command was sent",
            _ => "card or certificate changed"
        }, host.Error.ToString());
        Assert.False(File.Exists(output)); Assert.Equal(0, rig.Commands(0x20) + rig.Commands(0x2a));
        Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads); Assert.Empty(host.Prompts); rig.NoSigning(); host.NoPhysicalAccess();
    }

    [Fact]
    public void Confirmed_removal_deletes_only_its_file_on_Windows_and_is_refused_on_other_hosts()
    {
        using var files = new TestFiles(); var host = new RemainingCliHost();
        var remove = files.Write("remove.bin", "synthetic disposable"u8.ToArray());
        var keep = files.Write("keep.bin", "unrelated"u8.ToArray());
        Assert.Equal(1, CliApp.Run(["remove-file", remove], host.Value()));
        Assert.True(File.Exists(remove)); Assert.Equal("synthetic disposable", File.ReadAllText(remove));
        Assert.Contains("--confirm-removal", host.Error.ToString());
        var exit = CliApp.Run(["remove-file", remove, "--confirm-removal", "--verbose"], host.Value());
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(0, exit);
            Assert.False(File.Exists(remove));
            Assert.Contains("SSD remnants", host.Out.ToString());
        }
        else
        {
            // The product permits handle-bound overwrite/removal only on Windows.
            // Confirmation cannot authorize a weaker path-based deletion on another host.
            Assert.Equal(1, exit);
            Assert.Equal("synthetic disposable", File.ReadAllText(remove));
            Assert.Empty(host.Out.ToString());
            Assert.Contains("File protection could not complete", host.Error.ToString());
        }
        Assert.Equal("unrelated", File.ReadAllText(keep));
        Assert.Contains("debug: command=remove-file", host.Error.ToString());
        Assert.Contains("debug: exit=" + exit, host.Error.ToString());
        Assert.Equal(0, host.Access.Lists); Assert.Empty(host.Prompts); Assert.Empty(host.EnvironmentReads); host.NoPhysicalAccess();
    }
}
