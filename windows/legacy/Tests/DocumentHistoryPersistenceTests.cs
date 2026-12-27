using System.Security.Cryptography;
using System.Text;
using static MoldSign.Core.Tests.SigningCoreTests;

namespace MoldSign.Core.Tests;

public sealed class DocumentHistoryPersistenceTests
{
    private static string Store(TestFiles files) => Path.Combine(files.DirectoryPath, "isolated-history");
    private static DocumentHistory History(string folder, PersistenceFixture protection,
        Func<string, string?>? identify = null, Func<string, string, bool>? delete = null) =>
        new(folder, protection.Seal, protection.Open, identify, delete);

    [Fact]
    public void Encrypted_history_reopens_without_reconnecting_saved_outputs_to_inputs()
    {
        using var files = new TestFiles();
        var folder = Store(files); var protection = new PersistenceFixture();
        var input = files.Write("confidential-original.pdf", MinimalPdf());
        var output = files.Write("saved.xml", "synthetic signed document"u8.ToArray());
        var history = History(folder, protection, _ => "synthetic-file-identity");
        Assert.True(history.Record(input, output, "XAdES-C", "Semnat"));
        var entry = Assert.Single(history.Entries());
        Assert.Equal(input, entry.InputPath);
        Assert.False(entry.CanDelete);
        Assert.Equal(output, entry.OutputPath);
        var stored = File.ReadAllBytes(Path.Combine(folder, "documents.v1"));
        Assert.DoesNotContain(input, Encoding.UTF8.GetString(stored));
        Assert.DoesNotContain(output, Encoding.UTF8.GetString(stored));
        var reopened = History(folder, protection);
        var saved = Assert.Single(reopened.SavedOutputs());
        Assert.Equal(entry.Id, saved.Id);
        Assert.Equal("", saved.InputPath);
        Assert.Equal(output, saved.OutputPath);
        Assert.True(saved.CanDelete);
        Assert.Equal("XAdES-C · Semnat", saved.ToString());
        Assert.True(reopened.RemoveHistory());
        Assert.Empty(History(folder, protection).Entries());
        Assert.Single(History(folder, protection).SavedOutputs());
        Assert.True(File.Exists(input) && File.Exists(output));
    }

    [Fact]
    public void Deletion_requires_the_recorded_output_identity_and_never_targets_an_input()
    {
        using var files = new TestFiles(); var protection = new PersistenceFixture();
        var folder = Store(files);
        var source = files.Write("source.pdf", MinimalPdf());
        var output = files.Write("signed.pdf", "first output"u8.ToArray());
        string? Identify(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        var deleted = new List<string>();
        bool Delete(string path, string identity)
        {
            Assert.Equal(output, path);
            if (Identify(path) != identity) return false;
            deleted.Add(path); File.Delete(path); return true;
        }
        var history = History(folder, protection, Identify, Delete);
        Assert.True(history.Record(source, output, "PAdES-T", "Semnat"));
        var old = Assert.Single(history.SavedOutputs());
        File.WriteAllText(output, "different replacement at the same path");
        Assert.False(history.DeleteOutput(old.Id));
        Assert.Empty(deleted);
        Assert.Single(history.SavedOutputs());
        Assert.True(history.Record(source, output, "PAdES-T", "Semnat"));
        var current = Assert.Single(history.SavedOutputs());
        Assert.NotEqual(old.Id, current.Id);
        Assert.False(history.DeleteOutput(old.Id));
        Assert.True(history.DeleteOutput(current.Id));
        Assert.Equal(new[] { output }, deleted);
        Assert.False(File.Exists(output));
        Assert.Equal(MinimalPdf(), File.ReadAllBytes(source));
        Assert.Empty(History(folder, protection).SavedOutputs());
        Assert.Equal(2, history.Entries().Count);
    }

    [Fact]
    public void Forget_only_removes_metadata_and_missing_capability_cannot_delete_files()
    {
        using var files = new TestFiles(); var protection = new PersistenceFixture();
        var input = files.Write("input.pdf", MinimalPdf());
        var output = files.Write("signed.pdf", "keep output"u8.ToArray());
        var calls = 0;
        var history = History(Store(files), protection, _ => null, (_, _) => { calls++; return true; });
        Assert.True(history.Record(input, output, "PDF", "Valid"));
        var saved = Assert.Single(history.SavedOutputs());
        Assert.False(saved.CanDelete);
        Assert.False(history.DeleteOutput(saved.Id));
        Assert.Equal(0, calls);
        Assert.True(history.ForgetOutput(saved.Id));
        Assert.False(history.ForgetOutput(saved.Id));
        Assert.Single(history.Entries());
        Assert.Empty(history.SavedOutputs());
        Assert.Equal("keep output", File.ReadAllText(output));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void History_is_bounded_while_saved_files_have_an_independent_lifetime()
    {
        using var files = new TestFiles(); var protection = new PersistenceFixture();
        var folder = Store(files); var history = History(folder, protection, _ => null);
        var source = Path.Combine(files.DirectoryPath, "source.pdf");
        for (var i = 0; i < 103; i++)
            Assert.True(history.Record(source, Path.Combine(files.DirectoryPath, $"signed-{i}.pdf"), "untrusted text", "untrusted error"));
        var reopened = History(folder, protection);
        Assert.Equal(100, reopened.Entries().Count);
        Assert.Equal(103, reopened.SavedOutputs().Count);
        Assert.EndsWith("signed-102.pdf", reopened.Entries()[0].OutputPath);
        Assert.EndsWith("signed-3.pdf", reopened.Entries()[99].OutputPath);
        Assert.All(reopened.Entries(), entry => { Assert.Equal("Document", entry.Format); Assert.Equal("Operație", entry.Outcome); });
    }

    [Theory]
    [InlineData("same")]
    [InlineData("extension")]
    [InlineData("control")]
    [InlineData("long")]
    public void Invalid_paths_never_create_a_store_or_deletion_capability(string invalid)
    {
        using var files = new TestFiles(); var folder = Store(files); var protection = new PersistenceFixture();
        var input = Path.Combine(files.DirectoryPath, "source.pdf");
        var calls = 0;
        var history = History(folder, protection, _ => { calls++; return "identity"; });
        var output = invalid switch
        {
            "same" => input,
            "extension" => Path.Combine(files.DirectoryPath, "output.exe"),
            "control" => input + "\n.pdf",
            _ => new string('a', 4093) + ".pdf"
        };
        Assert.False(history.Record(input, output, "PDF", "Semnat"));
        Assert.False(Directory.Exists(folder));
        Assert.Equal(0, calls);
    }

    public static IEnumerable<object[]> MalformedStores()
    {
        yield return [Array.Empty<byte>()];
        yield return [PersistenceFixture.Binary(w => { w.Write(2); w.Write(0); w.Write(0); })];
        yield return [PersistenceFixture.Binary(w => { w.Write(1); w.Write(-1); })];
        yield return [PersistenceFixture.Binary(w => { w.Write(1); w.Write(101); })];
        yield return [PersistenceFixture.Binary(w => { w.Write(1); w.Write(0); w.Write(10001); })];
        yield return [PersistenceFixture.Binary(w => { w.Write(1); w.Write(0); w.Write(0); w.Write((byte)1); })];
        // A saved-output record cannot lack an output path.
        yield return [PersistenceFixture.Binary(w =>
        {
            w.Write(1); w.Write(0); w.Write(1); w.Write(new byte[16]);
            w.Write(false); w.Write("PDF"); w.Write("Valid"); w.Write(0L); w.Write(false);
        })];
        // One claimed activity item without its GUID/body.
        yield return [PersistenceFixture.Binary(w => { w.Write(1); w.Write(1); w.Write((byte)0); })];
    }

    [Theory]
    [MemberData(nameof(MalformedStores))]
    public void Malformed_records_are_not_replaced_by_an_empty_history(byte[] plain)
    {
        using var files = new TestFiles(); var protection = new PersistenceFixture();
        var folder = Store(files); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "documents.v1");
        var encrypted = protection.Seal(plain); File.WriteAllBytes(path, encrypted);
        var history = History(folder, protection);
        Assert.False(history.TryRead(false, out var rows)); Assert.Empty(rows);
        Assert.False(history.Record(Path.Combine(files.DirectoryPath, "input.pdf"), null, "PDF", "Valid"));
        Assert.False(history.RemoveHistory());
        Assert.Equal(encrypted, File.ReadAllBytes(path));
    }

    [Fact]
    public void Authentication_failure_and_failed_save_preserve_the_last_complete_store()
    {
        using var files = new TestFiles(); var protection = new PersistenceFixture();
        var folder = Store(files); var history = History(folder, protection);
        var input = Path.Combine(files.DirectoryPath, "source.pdf");
        Assert.True(history.Record(input, null, "PDF", "Valid"));
        var path = Path.Combine(folder, "documents.v1"); var original = File.ReadAllBytes(path);
        var denied = new DocumentHistory(folder, _ => throw new CryptographicException("synthetic denial"), protection.Open);
        Assert.False(denied.RemoveHistory());
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Single(History(folder, protection).Entries());
        original[^1] ^= 1; File.WriteAllBytes(path, original);
        Assert.False(history.TryRead(true, out var saved)); Assert.Empty(saved);
        Assert.False(history.RemoveHistory());
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(new[] { "documents.v1", "writer.lock" }, Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToArray());
    }

    [Fact]
    public void A_save_failing_after_the_temporary_file_exists_removes_it()
    {
        using var files = new TestFiles(); var protection = new PersistenceFixture();
        var folder = Store(files); var path = Path.Combine(folder, "documents.v1");
        var raced = new DocumentHistory(folder,
            data => { Directory.CreateDirectory(path); return protection.Seal(data); }, protection.Open);
        Assert.False(raced.Record(Path.Combine(files.DirectoryPath, "input.pdf"), null, "PDF", "Valid"));
        Assert.True(Directory.Exists(path));
        Assert.Equal("writer.lock", Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8 * 1024 * 1024 + 1)]
    public void Envelope_size_limits_are_checked_before_unprotecting_or_replacing_it(int length)
    {
        using var files = new TestFiles(); var folder = Store(files); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "documents.v1");
        using (var stream = File.Create(path)) stream.SetLength(length);
        var opens = 0;
        var history = new DocumentHistory(folder, data => data, data => { opens++; return data; });
        Assert.False(history.TryRead(false, out var rows)); Assert.Empty(rows);
        Assert.False(history.RemoveHistory());
        Assert.Equal(0, opens); Assert.Equal(length, new FileInfo(path).Length);
    }

    [Fact]
    public void Linked_store_folder_and_linked_envelope_are_rejected_without_touching_targets()
    {
        using var files = new TestFiles(); var protection = new PersistenceFixture();
        var target = Path.Combine(files.DirectoryPath, "target"); Directory.CreateDirectory(target);
        var link = Path.Combine(files.DirectoryPath, "link"); Directory.CreateSymbolicLink(link, target);
        var input = Path.Combine(files.DirectoryPath, "input.pdf");
        Assert.False(History(link, protection).Record(input, null, "PDF", "Valid"));
        Assert.Empty(Directory.GetFiles(target));
        File.WriteAllBytes(Path.Combine(target, "documents.v1"),
            protection.Seal(PersistenceFixture.Binary(w => { w.Write(1); w.Write(0); w.Write(0); })));
        Assert.True(History(target, protection).TryRead(false, out _));
        Assert.False(History(link, protection).TryRead(false, out _));
        var folder = Store(files); Directory.CreateDirectory(folder);
        var preserved = files.Write("preserved", protection.Seal(PersistenceFixture.Binary(w => { w.Write(1); w.Write(0); w.Write(0); })));
        var before = File.ReadAllBytes(preserved);
        File.CreateSymbolicLink(Path.Combine(folder, "documents.v1"), preserved);
        Assert.False(History(folder, protection).TryRead(false, out _));
        Assert.False(History(folder, protection).RemoveHistory());
        Assert.Equal(before, File.ReadAllBytes(preserved));
    }
}
