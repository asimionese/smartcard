using System.Security.Cryptography;
using System.Text;

namespace MoldSign.Legacy;

// The installer checks Authenticode trust separately. Here the pinned length and
// SHA-256 bind every byte of the prepared image except the two signing fields.
// https://learn.microsoft.com/windows/win32/debug/pe-format#the-attribute-certificate-table-image-only
internal static class PdfiumImagePin
{
    private const int MaxTable = 1024 * 1024;

    internal static void Verify(Stream file, bool x64, int bodyLength, string bodySha256)
    {
        long length = file.Length;
        if (!BitConverter.IsLittleEndian || file.Position != 0 || bodyLength is < 64 or > 16 * 1024 * 1024 ||
            length < bodyLength || length > bodyLength + 7 + MaxTable)
            throw new InvalidDataException();

        // Leave the caller's read lock intact through LoadLibraryExW and FreeLibrary.
        using var reader = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        var bytes = reader.ReadBytes((int)length);
        if (bytes.Length != length || BitConverter.ToUInt16(bytes, 0) != 0x5a4d) throw new InvalidDataException();
        int pe = BitConverter.ToInt32(bytes, 60);
        if (pe < 64 || pe > bodyLength - 24 || BitConverter.ToInt32(bytes, pe) != 0x4550 ||
            BitConverter.ToUInt16(bytes, pe + 4) != (x64 ? 0x8664 : 0x14c))
            throw new InvalidDataException();

        int optional = pe + 24, size = BitConverter.ToUInt16(bytes, pe + 20);
        int directories = x64 ? 112 : 96;
        if (size < directories + 5 * 8 || size > bodyLength - optional ||
            BitConverter.ToUInt16(bytes, optional) != (x64 ? 0x20b : 0x10b))
            throw new InvalidDataException();
        int count = BitConverter.ToInt32(bytes, optional + directories - 4);
        if (count < 5 || count > (size - directories) / 8) throw new InvalidDataException();

        int security = optional + directories + 4 * 8;
        int start = BitConverter.ToInt32(bytes, security);
        int tableSize = BitConverter.ToInt32(bytes, security + 4);
        if (start == 0 && tableSize == 0)
        {
            if (length != bodyLength) throw new InvalidDataException();
        }
        else
        {
            // The file cannot choose how much is hashed. Only the minimum zero
            // alignment and a bounded certificate table ending at EOF may follow.
            if (start != Align(bodyLength) || tableSize is <= 8 or > MaxTable || length != start + tableSize)
                throw new InvalidDataException();
            RequireZeros(bytes, bodyLength, start);
            CheckCertificates(bytes, start);
            // An unsigned DLL must still match the entire original byte for byte.
            Array.Clear(bytes, optional + 64, 4);
            Array.Clear(bytes, security, 8);
        }

        using var sha = SHA256.Create();
        var actual = BitConverter.ToString(sha.ComputeHash(bytes, 0, bodyLength)).Replace("-", "");
        if (!actual.Equals(bodySha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
    }

    private static int Align(int size) => (size + 7) & ~7;

    private static void RequireZeros(byte[] bytes, int start, int end)
    {
        for (int i = start; i < end; i++)
            if (bytes[i] != 0) throw new InvalidDataException();
    }

    // WIN_CERTIFICATE entries. Only revision 2 PKCS signed-data containers are expected.
    private static void CheckCertificates(byte[] bytes, int offset)
    {
        while (offset < bytes.Length)
        {
            int remaining = bytes.Length - offset;
            if (remaining < 8) throw new InvalidDataException();
            int size = BitConverter.ToInt32(bytes, offset);
            if (size <= 8 || size > remaining || Align(size) > remaining ||
                BitConverter.ToUInt16(bytes, offset + 4) != 0x200 || BitConverter.ToUInt16(bytes, offset + 6) != 2)
                throw new InvalidDataException();
            int next = offset + Align(size);
            RequireZeros(bytes, offset + size, next);
            offset = next;
        }
    }
}
