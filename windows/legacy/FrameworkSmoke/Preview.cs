using Fields = System.Collections.Generic.Dictionary<string, object>;

namespace MoldSign.Legacy.FrameworkSmoke;

internal static partial class Program
{
    private static int CheckPreview()
    {
        try
        {
            CheckPreviewImagePin();
            var files = (Fields)Load("manifest.json")["files"];
            var pdf = Convert.FromBase64String((string)((Fields)files["object-streams"])["pdfBase64"]);
            var rendered = PdfRenderer.Render(pdf, 0);
            Require(rendered.PageCount == 2 && rendered.Width == 595 && rendered.Height == 842 &&
                rendered.Image.PixelWidth > 0 && rendered.Image.PixelHeight > 0, "native preview");
            Console.WriteLine($"PDF preview rendered {rendered.Image.PixelWidth} by {rendered.Image.PixelHeight} pixels.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"PDF preview failed ({error.GetType().Name}).");
            return 1;
        }
    }

    private static void CheckPreviewImagePin()
    {
        bool x64 = IntPtr.Size == 8;
        // Independent golden values for the original no-V8 release DLLs. Their
        // checksum and certificate-directory fields were zero in the pinned files.
        int bodyLength = x64 ? 7_876_608 : 7_274_496;
        string expected = x64 ?
            "1e87882fd4e480fc1ced12d6fb5c1b39f0d920f00a228832422cc8bbc128cb8f" :
            "1b6527cd7a9d07bf50489369434ab2bc70b4a71a5a046a781256562700d1a5c3";
        const int checksum = 208;
        int security = x64 ? 288 : 272;
        var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "native", "pdfium.dll");
        byte[] body;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Pdfium.VerifyImage(file, x64);
            Require(file.CanRead, "PDFium pin leaves the caller's stream open");
            file.Position = 0;
            using var reader = new BinaryReader(file);
            body = reader.ReadBytes(bodyLength);
        }
        Require(body.Length == bodyLength, "PDFium original body length");
        // These fixed offsets belong to the independently pinned release image;
        // neither the production normalizer nor its output supplies the expected hash.
        Array.Clear(body, checksum, 4);
        Array.Clear(body, security, 8);
        Require(PreviewPinDigest(body) == expected, "PDFium independent original-body golden");
        void Verify(Stream input) => Pdfium.VerifyImage(input, x64);
        PreviewPinAccept(body, Verify, "PDFium original unsigned body");

        var wrapped = PreviewPinCertificate(body, checksum, security);
        // This is the old whole-file check's counterfactual: the allowed metadata
        // changes the file digest, while the production body pin must still accept it.
        Require(PreviewPinDigest(wrapped) != expected, "old whole-file PDFium pin rejects the metadata fixture");
        PreviewPinAccept(wrapped, Verify, "PDFium Authenticode-only metadata");

        var changed = (byte[])wrapped.Clone();
        changed[bodyLength / 2] ^= 1;
        PreviewPinReject(changed, Verify, "PDFium mid-body tampering");
        changed = (byte[])wrapped.Clone();
        PreviewPinWrite(changed, security, bodyLength - 8, 4);
        PreviewPinReject(changed, Verify, "PDFium certificate table inside the pinned body");
        changed = (byte[])wrapped.Clone();
        PreviewPinWrite(changed, security, int.MaxValue, 4);
        PreviewPinReject(changed, Verify, "PDFium overflowing certificate-table offset");
        changed = (byte[])wrapped.Clone();
        PreviewPinWrite(changed, security + 4, 24, 4);
        PreviewPinReject(changed, Verify, "PDFium certificate table beyond EOF");
        changed = new byte[wrapped.Length + 1];
        Buffer.BlockCopy(wrapped, 0, changed, 0, wrapped.Length);
        changed[changed.Length - 1] = 1;
        PreviewPinReject(changed, Verify, "PDFium trailing overlay");
        PreviewPinReject(PreviewPinCertificate(body, checksum, security, 8), Verify,
            "PDFium extra alignment block");
        changed = (byte[])wrapped.Clone();
        PreviewPinWrite(changed, bodyLength + 4, 0x100, 2);
        PreviewPinReject(changed, Verify, "PDFium certificate revision");
        changed = (byte[])wrapped.Clone();
        PreviewPinWrite(changed, bodyLength + 6, 1, 2);
        PreviewPinReject(changed, Verify, "PDFium certificate type");

        CheckPreviewPinAlignment(x64);
        Console.WriteLine("PDFIUM PIN PASS ORIGINAL AUTHENTICODE BODY-TAMPER BOUNDS OVERLAY ALIGNMENT");
    }

    private static void CheckPreviewPinAlignment(bool x64)
    {
        // SHA-256 goldens computed independently over the fixture bytes below,
        // before adding any signing metadata. Each body needs 1 through 7 zero bytes.
        string[] hashes = x64 ?
        [
            "fc7cc6bc1fcf9f6f4bb859ba29a25fc8b5641ae85df5d6088ff5a557d5cc37ab",
            "3ab76d5eaa2d486c63b37ec827e35f6c814111529c48fae058d264931b8456c4",
            "e079211f10068f2f3d374e9b9b549fa3e802f2b7f25ee93543320b329229ea85",
            "23f672eb830d85553ce58549384fdc08135a68619844208f2cba3336fca02bfd",
            "5b9e1fbf8c6d73c10f82233f3a7b7cd39b7d1d63a5e17c0c6553e529c626ec6e",
            "e16a410d44d1763f5f0215afb4a3da83fda761504f3e6d71aff789b877bcf4eb",
            "f9a44dffaa5b71e381faa9bd09b9a7b518d9b6456fbbf6d529aa0951d2819b1b"
        ] :
        [
            "775cc5bc579a53a655c8c387f9d2966d279b5d8667cc4ead84d62bd43fd48397",
            "8930fd6561e32c12f7424036730c43f1e992c91e30dc0eb4fe936db8c34fc637",
            "1640017e89c8d71a59a2bdd97b6ccf9fe781d0313f9ef8242715db23f4c97235",
            "ce32331b2203af556c539725df20ebc95ce5a2984adc770b58e03673b93042a1",
            "0cb008023f49b7ab235be6c401b2cc032fbdedb307a078ffa65b28745402f943",
            "3febc1d03810bff1cb9be873dded3e63bed14e964f0730a8e28939fb5543974d",
            "ab4749605e5d599c44bb8394e6c6561a58822282460e74a648e7ea33b1901f12"
        ];
        int security = x64 ? 296 : 280;
        for (int tail = 1; tail <= 7; tail++)
        {
            var body = new byte[1024 + tail];
            body[0] = (byte)'M'; body[1] = (byte)'Z';
            PreviewPinWrite(body, 60, 128, 4);
            body[128] = (byte)'P'; body[129] = (byte)'E';
            PreviewPinWrite(body, 132, x64 ? 0x8664 : 0x14c, 2);
            PreviewPinWrite(body, 134, 1, 2);
            PreviewPinWrite(body, 148, x64 ? 240 : 224, 2);
            PreviewPinWrite(body, 152, x64 ? 0x20b : 0x10b, 2);
            PreviewPinWrite(body, x64 ? 260 : 244, 16, 4);
            for (int i = 512; i < body.Length; i++) body[i] = unchecked((byte)(i * 29 + 7));
            string expected = hashes[tail - 1];
            Require(PreviewPinDigest(body) == expected, "independent PE alignment fixture golden");
            void Verify(Stream input) => PdfiumImagePin.Verify(input, x64, body.Length, expected);
            PreviewPinAccept(body, Verify, "unsigned PE alignment fixture");
            var wrapped = PreviewPinCertificate(body, 216, security);
            PreviewPinAccept(wrapped, Verify, "minimal zero PE alignment");
            wrapped[body.Length] = 1;
            PreviewPinReject(wrapped, Verify, "nonzero PE alignment");
            PreviewPinReject(PreviewPinCertificate(body, 216, security, 8), Verify, "excess zero PE alignment");
        }
    }

    private static byte[] PreviewPinCertificate(byte[] body, int checksum, int security, int extraAlignment = 0)
    {
        int table = ((body.Length + 7) & ~7) + extraAlignment;
        var result = new byte[table + 16];
        Buffer.BlockCopy(body, 0, result, 0, body.Length);
        PreviewPinWrite(result, checksum, 0x13579bdf, 4);
        PreviewPinWrite(result, security, table, 4);
        PreviewPinWrite(result, security + 4, 16, 4);
        // Structurally framed, opaque test metadata only: never loaded as a DLL,
        // treated as a valid signature, or passed to a trust store.
        PreviewPinWrite(result, table, 16, 4);
        PreviewPinWrite(result, table + 4, 0x200, 2);
        PreviewPinWrite(result, table + 6, 2, 2);
        for (int i = 0; i < 8; i++) result[table + 8 + i] = (byte)(0xa0 + i);
        return result;
    }

    private static void PreviewPinWrite(byte[] bytes, int offset, int value, int count)
    {
        for (int i = 0; i < count; i++) bytes[offset + i] = unchecked((byte)((uint)value >> (i * 8)));
    }

    private static string PreviewPinDigest(byte[] bytes)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    private static void PreviewPinAccept(byte[] bytes, Action<Stream> verify, string label)
    {
        using var input = new MemoryStream(bytes, writable: false);
        verify(input);
        Require(input.CanRead, label + " leaves the caller's stream open");
    }

    private static void PreviewPinReject(byte[] bytes, Action<Stream> verify, string label)
    {
        using var input = new MemoryStream(bytes, writable: false);
        try { verify(input); }
        catch (InvalidDataException) { return; }
        Require(false, label + " must be refused");
    }
}
