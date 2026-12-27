using System.Security.Cryptography;
using MoldSign.Cli;
using static MoldSign.Core.Tests.SigningCoreTests;

namespace MoldSign.Core.Tests;

/// <summary>Authorization uses injected synthetic input; no process environment or real terminal.</summary>
public sealed class CliPinSourceAdmissionTests
{
    private sealed class Provider(TestIdentity signer, string reader, string pin)
        : InstalledClientProviderFixture(signer, reader, pin, "Synthetic client");
    private sealed class PassiveReader(string reader, string atr) : ICardTransport
    {
        public string ReaderName => reader;
        public byte[] Atr => Hex.Decode(atr);
        internal int Commands;
        internal bool Disposed;
        public byte[] Transmit(byte[] command) { Commands++; throw new InvalidOperationException("Client discovery must be passive"); }
        public void Dispose() => Disposed = true;
    }

    [Theory]
    [InlineData("eid", "PIN QSCD: ")]
    [InlineData("user", "Token PIN: ")]
    [InlineData("signature", "Signature PIN: ")]
    [InlineData("java", "SafeNet token password: ")]
    [InlineData("acs", "Token PIN: ")]
    public void Fresh_hidden_authorization_uses_the_selected_PIN_role_exactly_once(string mode, string prompt)
    {
        using var signer = new TestIdentity(withSecond: mode == "signature"); using var pki = new FakePki(signer);
        var selected = mode == "signature" ? signer.Second! : signer; var host = new RemainingCliHost();
        var eid = new List<LegacySigningTests.Eid>(); var prime = new List<SimulatedIDPrime>(); var passive = new List<PassiveReader>();
        var reader = mode switch { "java" => "SafeNet Token JC 0", "acs" => "ACS CryptoMate64 0", "eid" => LegacySigningTests.EidReader, _ => SimulatedIDPrime.Name };
        var pin = mode switch { "signature" => SimulatedIDPrime.SignaturePin, "user" => SimulatedIDPrime.UserPin, "eid" => "72948316", _ => "synthetic-client" };
        var provider = new Provider(signer, reader, pin) { CheckReleased = () => Assert.All(passive, card => Assert.True(card.Disposed)) };
        ICardTransport Open()
        {
            if (mode == "eid") { var card = new LegacySigningTests.Eid(signer); eid.Add(card); return card; }
            if (mode is "user" or "signature") { var card = new SimulatedIDPrime(signer); prime.Add(card); return card; }
            var card2 = new PassiveReader(reader, mode == "java" ? "3BD518008131FE7D8073C82110F4" : "3BBE18000041052000A1B2C3D4E5F600009000");
            passive.Add(card2); return card2;
        }
        LegacySigningService Service() => LegacySigningTests.Service(signer, pki, Open, family =>
        { Assert.Equal(mode == "java" ? TokenFamily.SafeNetJava : TokenFamily.CryptoMate64, family); return provider; });
        host.Access.Readers = [new(reader, true)];
        if (mode != "eid") host.Environment["MSIGN_PIN"] = "unrelated-eID-environment-value";
        host.Replies.Enqueue(pin); var message = "synthetic hidden CLI authorization"u8.ToArray();
        string[] token = mode == "eid" ? [] :
            [mode switch { "java" => "--safenet-client", "acs" => "--cryptomate-client", _ => "--safenet" }, "--experimental-tokens", "--signing-certificate", Convert.ToHexString(SHA256.HashData(selected.Certificate))];
        Assert.Equal(0, CliApp.Run(["sign-hex", Hex.Encode(DigestInfo.Sha256(message)), "--reader", reader, ..token], host.Value(redirected: false, service: Service)));
        Assert.Equal(new[] { prompt }, host.Prompts);
        var signature = Convert.FromHexString(host.Out.ToString().Trim()); Assert.Equal(selected.Key.KeySize / 8, signature.Length);
        Assert.True(selected.Key.VerifyData(message, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Assert.Equal(1, eid.Sum(card => card.PinAttempts) + prime.Sum(card => card.PinAttempts) + provider.LoginCount);
        Assert.Equal(1, selected.SignCalls); Assert.Equal(0, pki.TimestampRequests);
        if (mode == "signature") Assert.Equal((byte)0x83, Assert.Single(prime, card => card.PinAttempts != 0).PinReference);
        if (mode is "java" or "acs") Assert.NotEmpty(passive);
        Assert.All(passive, card => { Assert.True(card.Disposed); Assert.Equal(0, card.Commands); });
        if (mode != "eid") Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads);
        Assert.DoesNotContain(pin, host.Error.ToString()); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("invalid")]
    [InlineData("missing-stdin")]
    [InlineData("too-long-stdin")]
    [InlineData("interactive-stdin")]
    public void Unusable_fresh_input_never_falls_back_or_sends_a_PIN(string issue)
    {
        using var signer = new TestIdentity(); using var pki = new FakePki(signer);
        var host = new RemainingCliHost(); var cards = new List<LegacySigningTests.Eid>();
        LegacySigningService Service() => LegacySigningTests.Service(signer, pki, () =>
        { var card = new LegacySigningTests.Eid(signer); cards.Add(card); return card; });
        var stdin = issue is "missing-stdin" or "too-long-stdin" or "interactive-stdin";
        if (stdin) host.Environment["MSIGN_PIN"] = "72948316";
        if (issue is "cancel" or "invalid") host.Replies.Enqueue(issue == "cancel" ? null : "not-a-valid-PIN");
        var input = issue == "too-long-stdin" ? new string('7', 129) + "\n" : "\n";
        string[] flags = stdin ? ["--pin-stdin"] : [];
        Assert.Equal(1, CliApp.Run(["sign-hex", Hex.Encode(DigestInfo.Sha256("synthetic"u8)), ..flags],
            host.Value(input, redirected: issue is "missing-stdin" or "too-long-stdin", service: Service)));
        string? expected = issue switch
        {
            "missing-stdin" => "error: No PIN line was supplied.",
            "too-long-stdin" => "error: Secret input exceeds its size limit.",
            "interactive-stdin" => "error: Pipe the PIN with --pin-stdin.",
            _ => null
        };
        if (expected != null) Assert.Contains(expected, host.Error.ToString());
        Assert.Equal(1, host.Access.Lists);
        Assert.Equal(0, cards.Sum(card => card.PinAttempts) + signer.SignCalls + pki.TimestampRequests);
        Assert.Equal(stdin ? 0 : 1, host.Prompts.Count);
        if (stdin) Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads);
        Assert.Empty(host.Out.ToString()); Assert.DoesNotContain("not-a-valid-PIN", host.Error.ToString());
        Assert.DoesNotContain(new string('7', 129), host.Error.ToString()); host.NoPhysicalAccess();
    }

    [Fact]
    public void Explicit_eID_environment_authorization_works_silently_without_a_prompt()
    {
        using var signer = new TestIdentity(); using var pki = new FakePki(signer);
        var host = new RemainingCliHost(); host.Environment["MSIGN_PIN"] = "72948316"; var cards = new List<LegacySigningTests.Eid>();
        LegacySigningService Service() => LegacySigningTests.Service(signer, pki, () =>
        { var card = new LegacySigningTests.Eid(signer); cards.Add(card); return card; });
        var message = "explicit environment synthetic input"u8.ToArray();
        Assert.Equal(0, CliApp.Run(["sign-hex", Hex.Encode(DigestInfo.Sha256(message)), "--silent"], host.Value(service: Service)));
        Assert.True(signer.Key.VerifyData(message, Convert.FromHexString(host.Out.ToString().Trim()), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Assert.Equal(1, cards.Sum(card => card.PinAttempts)); Assert.Equal(1, signer.SignCalls);
        Assert.Empty(host.Prompts); Assert.Empty(host.Error.ToString()); Assert.Equal(0, pki.TimestampRequests); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Silent_mode_does_not_turn_a_missing_or_interactive_PIN_source_into_approval(bool pinStdin)
    {
        var host = new RemainingCliHost(); var factories = 0; string[] flags = pinStdin ? ["--pin-stdin"] : [];
        Assert.Equal(1, CliApp.Run(["sign-hex", Hex.Encode(DigestInfo.Sha256("synthetic"u8)), "--silent", ..flags],
            host.Value(redirected: false, service: () => { factories++; throw new InvalidOperationException("Admission must finish first"); })));
        Assert.Contains(pinStdin ? "error: Silent PIN input must be redirected." : "error: No PIN supplied. Pipe --pin-stdin", host.Error.ToString());
        Assert.Equal(0, factories + host.Access.Lists); Assert.Empty(host.Prompts); Assert.Empty(host.Out.ToString()); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Token_PIN_source_itself_refuses_implicit_authorization(bool redirected, bool silent)
    {
        using var signer = new TestIdentity(); using var pki = new FakePki(signer);
        var cards = new List<SimulatedIDPrime>();
        var service = LegacySigningTests.Service(signer, pki, () =>
        { var card = new SimulatedIDPrime(signer); cards.Add(card); return card; });
        service.ExperimentalTokens = true;
        var selected = Assert.Single(service.Certificates(SimulatedIDPrime.Name));
        var options = new CliOptions { UsbFamily = TokenFamily.IdPrime, Mode = silent ? CliMode.Silent : CliMode.Normal, SigningCertificate = selected.Sha256 };
        var host = new RemainingCliHost(); host.Environment["MSIGN_PIN"] = "unrelated-eID-environment-value";
        Assert.Throws<UsageException>(() => PinSource.Obtain(host.Value(redirected: redirected), options, selected));
        Assert.Equal(0, cards.Sum(card => card.PinAttempts)); Assert.Empty(host.Prompts); Assert.Empty(host.EnvironmentReads);
        Assert.Equal(0, signer.SignCalls + pki.TimestampRequests); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData("certificate")]
    [InlineData("family")]
    public void A_stale_identity_is_refused_before_reading_authorization(string mismatch)
    {
        using var signer = new TestIdentity(); var selected = new LegacyCertificate(LegacySigningTests.EidReader, [], signer.Certificate, null);
        var options = new CliOptions { PinStdin = true, UsbFamily = mismatch == "family" ? TokenFamily.IdPrime : null,
            SigningCertificate = mismatch == "certificate" ? new string('0', 64) : null };
        var host = new RemainingCliHost(); host.Environment["MSIGN_PIN"] = "72948316";
        var injected = host.Value("72948316\n");
        var error = Assert.Throws<CardException>(() => PinSource.Obtain(injected, options, selected));
        Assert.Equal((int)'7', injected.In.Peek());
        Assert.Equal(CardErrorKind.CardChanged, error.Kind); Assert.Empty(host.Prompts); Assert.Empty(host.EnvironmentReads);
        Assert.Equal(0, host.Access.Lists); host.NoPhysicalAccess();
    }
}
