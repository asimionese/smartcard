using System.Buffers.Binary;
using System.Security.Cryptography;
using MoldSign.Legacy;

namespace MoldSign.Core.Tests;

public sealed class PdfiumImagePinTests
{
    // Synthetic PE32 and PE32+ byte layouts. No executable is loaded or signed.
    private const int Optional = 0x98, Checksum = 0xd8, Table = 1024;
    private static int Security(bool x64) => x64 ? 0x128 : 0x118;
    private static void Put(byte[] bytes, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);

    private static byte[] Body(bool x64, int padding = 0)
    {
        var bytes = new byte[Table - padding];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        Put(bytes, 60, 0x80);
        bytes[0x80] = (byte)'P';
        bytes[0x81] = (byte)'E';
        Put(bytes, 0x84, x64 ? 0x8664 : 0x14c);
        Put(bytes, 0x94, x64 ? 240 : 224);
        Put(bytes, Optional, x64 ? 0x20b : 0x10b);
        Put(bytes, x64 ? 0x104 : 0xf4, 16);
        bytes[^1] = 0xab;
        return bytes;
    }

    private static byte[] WithCertificate(byte[] body, bool x64)
    {
        var bytes = new byte[Table + 16];
        body.CopyTo(bytes, 0);
        Put(bytes, Checksum, 0x12345678);
        Put(bytes, Security(x64), Table);
        Put(bytes, Security(x64) + 4, 16);
        Put(bytes, Table, 13);
        Put(bytes, Table + 4, 0x00020200);
        // Opaque test data, with three bytes of alignment after the entry.
        new byte[] { 0x30, 3, 2, 1, 7 }.CopyTo(bytes, Table + 8);
        return bytes;
    }

    private static void Verify(byte[] image, bool x64, byte[] original)
    {
        using var input = new MemoryStream(image, writable: false);
        PdfiumImagePin.Verify(input, x64, original.Length, Convert.ToHexString(SHA256.HashData(original)));
        Assert.True(input.CanRead);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Original_and_aligned_signing_metadata_share_the_exact_body_pin(bool x64)
    {
        for (int pad = 0; pad <= 7; pad++)
        {
            var original = Body(x64, pad);
            Verify(original, x64, original);
            var signed = WithCertificate(original, x64);
            Verify(signed, x64, original);
            Put(signed, Table, 16); // Some signers include the padding in dwLength.
            signed[Table + 12] ^= 1;
            signed[Checksum] ^= 1;
            Verify(signed, x64, original);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_certificate_cannot_hide_a_modified_header_body_or_suffix(bool x64)
    {
        var original = Body(x64, 3);
        var unsigned = original.ToArray();
        unsigned[Checksum] ^= 1;
        Assert.Throws<InvalidDataException>(() => Verify(unsigned, x64, original));
        var signed = WithCertificate(original, x64);
        foreach (int offset in new[] { 2, Checksum - 1, Checksum + 4, Security(x64) - 1, Security(x64) + 8,
            512, original.Length - 1, original.Length, Table - 1, Table + 15 })
        {
            var changed = signed.ToArray();
            changed[offset] ^= 1;
            Assert.Throws<InvalidDataException>(() => Verify(changed, x64, original));
        }
        Assert.Throws<InvalidDataException>(() => Verify([.. original, 0], x64, original));
        Assert.Throws<InvalidDataException>(() => Verify([.. signed, 0], x64, original));
        Assert.Throws<InvalidDataException>(() => Verify(signed[..^1], x64, original));
        Assert.Throws<InvalidDataException>(() => Verify(original[..^1], x64, original));
        Assert.Throws<InvalidDataException>(() => Verify(signed, !x64, original));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Certificate_offsets_lengths_and_entries_must_describe_one_complete_trailing_table(bool x64)
    {
        var original = Body(x64);
        int directory = Security(x64);
        foreach (var (offset, value) in new[]
        {
            (directory, 0), (directory, Table - 8), (directory, Table + 1), (directory, int.MaxValue),
            (directory + 4, 0), (directory + 4, 8), (directory + 4, -1), (directory + 4, int.MaxValue),
            (Table, 0), (Table, 8), (Table, 17), (Table, int.MaxValue), (Table + 4, 0x00020100), (Table + 4, 0x00010200)
        })
        {
            var damaged = WithCertificate(original, x64);
            Put(damaged, offset, value);
            Assert.Throws<InvalidDataException>(() => Verify(damaged, x64, original));
        }
        var signed = WithCertificate(original, x64);
        var second = signed.Concat(new byte[16]).ToArray();
        Put(second, directory + 4, 32);
        Put(second, Table + 16, 16);
        Put(second, Table + 20, 0x00020200);
        Verify(second, x64, original);
        Put(second, Table + 20, 0x00020100);
        Assert.Throws<InvalidDataException>(() => Verify(second, x64, original));
        var extraPadding = new byte[signed.Length + 8];
        signed.AsSpan(0, Table).CopyTo(extraPadding);
        signed.AsSpan(Table).CopyTo(extraPadding.AsSpan(Table + 8));
        Put(extraPadding, directory, Table + 8);
        Assert.Throws<InvalidDataException>(() => Verify(extraPadding, x64, original));
        var truncated = signed.Concat(new byte[7]).ToArray();
        Put(truncated, directory + 4, 23);
        Assert.Throws<InvalidDataException>(() => Verify(truncated, x64, original));
        var oversized = new byte[Table + 1024 * 1024 + 8];
        signed.CopyTo(oversized, 0);
        Put(oversized, directory + 4, oversized.Length - Table);
        Put(oversized, Table, oversized.Length - Table);
        Assert.Throws<InvalidDataException>(() => Verify(oversized, x64, original));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Invalid_PE_structure_fails_even_if_the_digest_matches(bool x64)
    {
        foreach (var (offset, value) in new[]
        {
            (0, 0), (60, -1), (60, 63), (60, int.MaxValue), (0x80, 0), (0x84, 0), (0x94, 8),
            (0x94, 0xffff), (Optional, 0), (x64 ? 0x104 : 0xf4, 4), (x64 ? 0x104 : 0xf4, 17)
        })
        {
            var malformed = Body(x64);
            Put(malformed, offset, value);
            Assert.Throws<InvalidDataException>(() => Verify(malformed, x64, malformed));
        }
    }
}
