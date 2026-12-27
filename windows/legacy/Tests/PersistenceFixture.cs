using System.Security.Cryptography;
using System.Text;

namespace MoldSign.Core.Tests;

/// <summary>Test-only authenticated envelope; no OS key store or user directory is accessed.</summary>
internal sealed class PersistenceFixture
{
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    internal readonly List<(string Purpose, bool Seal)> Calls = [];

    internal byte[] Protect(string purpose, byte[] input, bool seal)
    {
        Calls.Add((purpose, seal));
        using var cipher = new AesGcm(_key, 16);
        var associated = Encoding.UTF8.GetBytes(purpose);
        if (seal)
        {
            var result = new byte[28 + input.Length];
            RandomNumberGenerator.Fill(result.AsSpan(0, 12));
            cipher.Encrypt(result.AsSpan(0, 12), input, result.AsSpan(28), result.AsSpan(12, 16), associated);
            return result;
        }
        if (input.Length < 28) throw new CryptographicException();
        var plain = new byte[input.Length - 28];
        cipher.Decrypt(input.AsSpan(0, 12), input.AsSpan(28), input.AsSpan(12, 16), plain, associated);
        return plain;
    }

    internal byte[] Seal(byte[] data) => Protect("documents", data, true);
    internal byte[] Open(byte[] data) => Protect("documents", data, false);
    internal static byte[] Binary(Action<BinaryWriter> write)
    {
        using var memory = new MemoryStream();
        using (var writer = new BinaryWriter(memory, new UTF8Encoding(false, true), true)) write(writer);
        return memory.ToArray();
    }
}
