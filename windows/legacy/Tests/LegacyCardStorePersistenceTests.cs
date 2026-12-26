using System.Security.Cryptography;
using static MoldSign.Core.Tests.SigningCoreTests;

namespace MoldSign.Core.Tests;

public sealed class LegacyCardStorePersistenceTests
{
    private static readonly (LegacyCertificate First, LegacyCertificate Renewal) Cards = MakeCards();
    private const int TooLarge = LegacyCardDetails.MaximumCertificateBytes + 4097;

    private static (LegacyCertificate, LegacyCertificate) MakeCards()
    {
        using var fixture = new TestIdentity(withSecond: true);
        return (Eid(fixture.Certificate), Eid(fixture.Second!.Certificate));
    }

    private static LegacyCertificate Eid(byte[] der, string reader = "Fixture reader") =>
        new(reader, Hex.Decode("3BDF96008131FE4580738421E0574D44415F415350810F78"), der, null);

    // Only opaque random handles are written. Reopened stores can resolve them through this fixture.
    private sealed class Records
    {
        private readonly Dictionary<string, byte[]> _payloads = new();
        internal int Opens { get; private set; }
        internal int Seals => _payloads.Count;

        internal byte[] Seal(byte[] der)
        {
            var handle = Guid.NewGuid().ToByteArray();
            _payloads.Add(Convert.ToHexString(handle), der.ToArray());
            return handle;
        }

        internal byte[] Open(byte[] handle)
        {
            Opens++;
            return _payloads.TryGetValue(Convert.ToHexString(handle), out var der)
                ? der.ToArray() : throw new CryptographicException();
        }

        internal LegacyCardStore Store(string? folder) => new(folder, Seal, Open);
    }

    private static string Folder(TestFiles files) => Path.Combine(files.DirectoryPath, "Cards");
    private static string Record(string folder, LegacyCertificate card) => Path.Combine(folder, card.Sha256 + ".card");

    [Fact]
    public void A_saved_identity_round_trips_only_the_public_DER_and_a_second_reader_does_not_duplicate_it()
    {
        using var files = new TestFiles();
        var folder = Folder(files);
        var records = new Records();
        var store = records.Store(folder);
        var card = Cards.First;
        Assert.False(LegacyCardStore.CanSavePin);
        Assert.Empty(store.SavedCards());
        Assert.True(store.Save(card));
        var path = Assert.Single(Directory.GetFiles(folder));
        var expected = card.CopyDer();
        Assert.Equal(Path.Combine(folder, Convert.ToHexString(SHA256.HashData(expected)) + ".card"), path);
        var handle = File.ReadAllBytes(path);
        Assert.Equal(expected, records.Open(handle));

        var reopened = records.Store(folder);
        Assert.True(reopened.Contains(card.Sha256.ToLowerInvariant()));
        Assert.True(reopened.Save(Eid(expected, "Different reader")));
        Assert.Equal(1, records.Seals);
        Assert.Equal(handle, File.ReadAllBytes(path));
        var saved = Assert.Single(reopened.SavedCards());
        Assert.Equal(card.Holder, saved.Holder);
        Assert.Equal(card.Sha256, saved.Sha256);
        var exported = saved.ExportDer();
        Array.Clear(exported);
        Assert.Equal(expected, saved.ExportDer());
        var carousel = LegacySignCarousel.Create([], [saved], null, null);
        Assert.Null(Assert.Single(carousel.Pages).Connected);
    }

    [Fact]
    public void Same_holder_renewals_require_their_own_exact_record_and_only_the_requested_identity_is_forgotten()
    {
        using var files = new TestFiles();
        var folder = Folder(files);
        var store = new Records().Store(folder);
        var (first, renewal) = Cards;
        Assert.Equal(first.Holder, renewal.Holder);
        Assert.NotEqual(first.Sha256, renewal.Sha256);
        Assert.True(store.Save(first));
        File.Copy(Record(folder, first), Record(folder, renewal));
        Assert.False(store.Contains(renewal.Sha256));
        Assert.Equal(first.Sha256, Assert.Single(store.SavedCards()).Sha256);
        Assert.True(store.Save(renewal));
        var expected = new[] { first.Sha256, renewal.Sha256 }.Order(StringComparer.Ordinal);
        Assert.Equal(expected, store.SavedCards().Select(item => item.Sha256));
        Assert.True(store.Forget(first.Sha256.ToLowerInvariant()));
        Assert.False(File.Exists(Record(folder, first)));
        Assert.True(store.Forget(first.Sha256));
        Assert.False(store.Contains(first.Sha256));
        Assert.Equal(renewal.CopyDer(), Assert.Single(store.SavedCards()).ExportDer());
    }

    [Fact]
    public void A_USB_identity_is_never_admitted_even_if_its_certificate_matches_a_saved_eID()
    {
        using var files = new TestFiles();
        using var identity = new TestIdentity(withSecond: true);
        using var pki = new FakePki(identity);
        var service = LegacySigningTests.Service(identity, pki, () => new SimulatedEPass2003(identity));
        service.ExperimentalTokens = true;
        var token = service.Certificates(SimulatedEPass2003.Name)[0];
        var records = new Records();
        var folder = Folder(files);
        var store = records.Store(folder);
        Assert.False(store.Save(token));
        Assert.False(Directory.Exists(folder));
        Assert.True(store.Save(Eid(token.CopyDer())));
        Assert.False(store.Save(token));
        Assert.Equal(1, records.Seals);
        Assert.Equal(0, records.Opens);
        Assert.Equal(token.CopyDer(), Assert.Single(store.SavedCards()).ExportDer());
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("oversized")]
    [InlineData("unknown")]
    [InlineData("invalid-der")]
    [InlineData("trailing-data")]
    public void Corruption_is_isolated_and_an_exact_live_certificate_can_repair_its_record(string damage)
    {
        using var files = new TestFiles();
        var folder = Folder(files);
        var records = new Records();
        var store = records.Store(folder);
        var (first, renewal) = Cards;
        Assert.True(store.Save(first));
        Assert.True(store.Save(renewal));
        var path = Record(folder, first);
        var damaged = damage switch
        {
            "empty" => Array.Empty<byte>(),
            "oversized" => new byte[TooLarge],
            "unknown" => new byte[] { 1 },
            "invalid-der" => records.Seal([1, 2]),
            _ => records.Seal([.. first.CopyDer(), 0])
        };
        File.WriteAllBytes(path, damaged);
        Assert.False(store.Contains(first.Sha256));
        Assert.Equal(damage is "empty" or "oversized" ? 0 : 1, records.Opens);
        Assert.Equal(renewal.Sha256, Assert.Single(store.SavedCards()).Sha256);
        Assert.Equal(damaged, File.ReadAllBytes(path));
        Assert.True(store.Save(first));
        Assert.Equal(first.CopyDer(), records.Open(File.ReadAllBytes(path)));
        Assert.True(store.Contains(renewal.Sha256));
        File.WriteAllBytes(path, damaged);
        Assert.True(store.Forget(first.Sha256));
        Assert.False(File.Exists(path));
        Assert.True(store.Contains(renewal.Sha256));
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("oversized")]
    [InlineData("denied")]
    [InlineData("deleted")]
    public void Failed_repair_preserves_the_old_file_or_respects_a_concurrent_deletion_and_cleans_up(string problem)
    {
        using var files = new TestFiles();
        var folder = Directory.CreateDirectory(Folder(files)).FullName;
        var records = new Records();
        var path = Record(folder, Cards.First);
        byte[] corrupt = [9, 8, 7];
        File.WriteAllBytes(path, corrupt);
        byte[] Seal(byte[] der)
        {
            if (problem == "empty") return [];
            if (problem == "oversized") return new byte[TooLarge];
            if (problem == "denied") throw new UnauthorizedAccessException();
            File.Delete(path); // Another writer forgot the record between inspection and replacement.
            return records.Seal(der);
        }

        var store = new LegacyCardStore(folder, Seal, records.Open);
        Assert.False(store.Save(Cards.First));
        if (problem == "deleted") Assert.Empty(Directory.GetFiles(folder));
        else Assert.Equal(corrupt, File.ReadAllBytes(Assert.Single(Directory.GetFiles(folder))));
    }

    [Fact]
    public void A_directory_occupying_the_record_path_cannot_be_deleted_or_replaced_as_a_saved_card()
    {
        using var files = new TestFiles();
        var folder = Folder(files);
        var card = Cards.First;
        var blocked = Directory.CreateDirectory(Record(folder, card)).FullName;
        var sentinel = Path.Combine(blocked, "unrelated");
        File.WriteAllBytes(sentinel, [7]);
        var store = new Records().Store(folder);
        Assert.False(store.Save(card));
        Assert.False(store.Forget(card.Sha256));
        Assert.Empty(store.SavedCards());
        Assert.Empty(Directory.GetFiles(folder));
        Assert.Equal(new byte[] { 7 }, File.ReadAllBytes(sentinel));
    }

    [Fact]
    public void Only_full_SHA256_names_may_lookup_or_delete_an_identity()
    {
        using var files = new TestFiles();
        var records = new Records();
        var store = records.Store(Folder(files));
        var card = Cards.First;
        Assert.True(store.Forget(card.Sha256)); // Absent directory.
        Assert.True(store.Save(card));
        foreach (var bad in new[] { "", card.Details.Sha1, card.Sha256[..63], card.Sha256 + "0",
            "X" + card.Sha256[1..], "../" + card.Sha256[3..] })
        {
            Assert.False(store.Contains(bad));
            Assert.False(store.Forget(bad));
        }
        Assert.Equal(0, records.Opens);
        Assert.True(store.Contains(card.Sha256));
        var unavailable = records.Store(null);
        Assert.False(unavailable.Save(card));
        Assert.False(unavailable.Contains(card.Sha256));
        Assert.False(unavailable.Forget(card.Sha256));
        Assert.Empty(unavailable.SavedCards());
    }

    [Fact]
    public void Reparse_points_never_admit_or_overwrite_a_target_even_when_its_bytes_are_valid()
    {
        using var files = new TestFiles();
        var target = Directory.CreateDirectory(Path.Combine(files.DirectoryPath, "target")).FullName;
        var folder = Directory.CreateDirectory(Folder(files)).FullName;
        var records = new Records();
        var card = Cards.First;
        var protectedDer = records.Seal(card.CopyDer());
        var path = Record(target, card);
        File.WriteAllBytes(path, protectedDer);
        var linkedFolder = Path.Combine(files.DirectoryPath, "linked-folder");
        Directory.CreateSymbolicLink(linkedFolder, target);
        File.CreateSymbolicLink(Record(folder, card), path);
        foreach (var store in new[] { records.Store(linkedFolder), records.Store(folder) })
        {
            Assert.False(store.Contains(card.Sha256));
            Assert.Empty(store.SavedCards());
            Assert.False(store.Save(card));
        }
        Assert.False(records.Store(linkedFolder).Forget(card.Sha256));
        Assert.True(records.Store(folder).Forget(card.Sha256)); // Unlink only the entry.
        Assert.False(File.Exists(Record(folder, card)));
        Assert.Equal(protectedDer, File.ReadAllBytes(path));
        Assert.Equal(1, records.Seals);
        Assert.Equal(0, records.Opens);
    }
}
