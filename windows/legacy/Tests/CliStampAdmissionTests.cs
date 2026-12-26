using System.Security.Cryptography;
using MoldSign.Cli;
using static MoldSign.Core.Tests.SigningCoreTests;

namespace MoldSign.Core.Tests;

public sealed class CliStampAdmissionTests
{
    private static byte[] Page(int width, int height) => TestPdf.Build([
        (1, $"<< /Type /Pages /Kids [2 0 R] /Count 1 /MediaBox [0 0 {width} {height}] >>"),
        (2, "<< /Type /Page /Parent 1 0 R >>"), (3, "<< /Type /Catalog /Pages 1 0 R >>")], 3);
    private static readonly byte[] Svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 20'><rect width='10' height='20' fill='#ff0000'/></svg>"u8.ToArray();

    [Theory]
    [InlineData(600, 800)]
    [InlineData(1600, 900)]
    [InlineData(2000, 200)]
    public void Default_stamp_fits_portrait_slides_and_extremely_short_pages_without_distorting_the_artwork(int width, int height)
    {
        var pdf = Page(width, height);
        var stamp = StampCommand.Parse(CliOptions.Parse(["sign", "not-opened.pdf", "--stamp", "all"]), pdf);
        var place = stamp.Place;
        Assert.True(place.X >= 0 && place.Y >= 0 && place.Width > 0 && place.Height > 0);
        Assert.True(place.X + place.Width <= 1.000001 && place.Y + place.Height <= 1.000001);
        Assert.Equal(2.5, place.Width * width / (place.Height * height), 10);
        if (width > height) Assert.True(place.Y < .72 && place.Y >= (1 - place.Height) / 2 - 1e-9);
        else Assert.Equal(.72, place.Y);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(pdf)), stamp.DocumentSHA256);
        Assert.Equal(new[] { 0 }, stamp.StampedPages(1)); Assert.True(stamp.CanApplyTo(pdf));
    }

    [Theory]
    [InlineData("svg", "ro", "approved", "Aprobat")]
    [InlineData("png", "ru", "endorsed", "Согласовано")]
    public void Legacy_command_form_signs_with_a_snapshot_of_the_custom_emblem_language_and_reason(string kind, string language, string reason, string pdfReason)
    {
        using var files = new TestFiles(); using var signer = new TestIdentity(); using var pki = new FakePki(signer);
        var source = Page(1600, 900); var input = files.Write("slide.pdf", source); var output = Path.Combine(files.DirectoryPath, "signed.pdf");
        var image = kind == "svg" ? Svg : Assert.IsType<byte[]>(PdfStampEmblem.EncodeRaster(1, 1, [255, 0, 0, 255]));
        var path = files.Write("custom." + kind, image);
        var options = CliOptions.Parse([input, output, "--stamp", "1", "--stamp-emblem", path, "--stamp-language", language, "--reason", reason, "--pin-stdin"]);
        var placement = StampCommand.Parse(options, source);
        Assert.Equal(language == "ro" ? PdfStampLanguage.Ro : PdfStampLanguage.Ru, placement.Language);
        var emblem = Assert.IsType<PdfStampEmblem>(placement.Emblem);
        Assert.Equal(kind == "svg" ? PdfStampEmblemKind.Svg : PdfStampEmblemKind.Raster, emblem.Kind);
        Assert.Equal(image, (kind == "svg" ? emblem.SvgData : emblem.RasterData).ToArray());
        File.WriteAllText(path, "changed after the placement snapshot");
        Assert.Equal(image, (kind == "svg" ? emblem.SvgData : emblem.RasterData).ToArray());
        File.WriteAllBytes(path, image);
        var host = new RemainingCliHost(); var cards = new List<LegacySigningTests.Eid>();
        LegacySigningService Service() => LegacySigningTests.Service(signer, pki, () =>
        { var card = new LegacySigningTests.Eid(signer); cards.Add(card); return card; });
        Assert.Equal(0, CliApp.Run([input, output, "--stamp", "1", "--stamp-emblem", path, "--stamp-language", language, "--reason", reason, "--pin-stdin"],
            host.Value("72948316\n", service: Service)));
        var signed = File.ReadAllBytes(output); LegacySigningTests.VerifyPdf(source, signed, signer);
        var document = new PdfStructure(signed);
        var form = document.Resolve(document.Catalog()["/AcroForm"])!.DictValue!;
        var field = document.Resolve(Assert.Single(document.Resolve(form["/Fields"])!.ArrayValue!))!.DictValue!;
        var signature = document.Resolve(field["/V"])!.DictValue!;
        Assert.Equal(pdfReason, signature["/Reason"]!.TextValue);
        Assert.Contains("/Widget", Assert.Single(TestPdf.Annotations(signed)));
        Assert.Equal(source, File.ReadAllBytes(input)); Assert.Equal(1, cards.Sum(card => card.PinAttempts));
        Assert.Equal(1, signer.SignCalls); Assert.Equal(1, pki.TimestampRequests); Assert.Empty(host.Prompts); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData("jpeg")]
    [InlineData("unsupported-svg")]
    [InlineData("oversized-svg")]
    [InlineData("oversized-file")]
    [InlineData("link")]
    public void Unusable_or_linked_custom_emblems_are_rejected_before_reader_discovery(string kind)
    {
        using var files = new TestFiles(); var source = Page(600, 800); var input = files.Write("source.pdf", source);
        var output = Path.Combine(files.DirectoryPath, "must-not-exist.pdf");
        var image = Path.Combine(files.DirectoryPath, "custom.image");
        if (kind == "oversized-file") { using var stream = File.Create(image); stream.SetLength(PdfStampEmblem.MaximumRasterBytes + 1); }
        else if (kind == "link")
        {
            var target = files.Write("synthetic-target.svg", Svg); File.CreateSymbolicLink(image, target);
        }
        else
        {
            byte[] data = kind switch
            {
                "jpeg" => [0xff, 0xd8, 0xff, 0, 0, 0xff, 0xd9],
                "unsupported-svg" => "<svg viewBox='0 0 1 1'><text>unsupported</text></svg>"u8.ToArray(),
                _ => [..Svg, ..Enumerable.Repeat((byte)' ', 512 * 1024 + 1 - Svg.Length)]
            };
            File.WriteAllBytes(image, data);
        }
        var before = File.ReadAllBytes(image); var host = new RemainingCliHost(); var opens = 0;
        using var signer = new TestIdentity(); using var pki = new FakePki(signer);
        LegacySigningService Service() => LegacySigningTests.Service(signer, pki, () =>
        { opens++; throw new InvalidOperationException("No reader for an invalid emblem"); });
        Assert.Equal(1, CliApp.Run(["sign", input, output, "--stamp", "all", "--stamp-emblem", image, "--pin-stdin"], host.Value("72948316\n", service: Service)));
        if (kind is "jpeg" or "unsupported-svg" or "oversized-svg")
            Assert.Contains("error: Use a PNG, JPEG, simple SVG, coat-of-arms or none.", host.Error.ToString());
        Assert.NotNull(StampCommand.Parse(CliOptions.Parse(["sign", input, output, "--stamp", "all"]), source));
        Assert.False(File.Exists(output)); Assert.Equal(source, File.ReadAllBytes(input)); Assert.Equal(before, File.ReadAllBytes(image));
        Assert.Equal(0, opens + host.Access.Lists + signer.SignCalls + pki.TimestampRequests); Assert.Empty(host.Prompts);
        Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads); host.NoPhysicalAccess();
    }

    [Theory]
    [InlineData("pages")]
    [InlineData("language")]
    [InlineData("unselected-page")]
    [InlineData("duplicate-page")]
    public void Invalid_page_or_language_choices_fail_before_any_authorization(string issue)
    {
        using var files = new TestFiles(); var source = TestPdf.Pages(2); var input = files.Write("source.pdf", source);
        var output = Path.Combine(files.DirectoryPath, "must-not-exist.pdf");
        string[] options = issue switch
        {
            "pages" => ["--stamp", "0,3"],
            "language" => ["--stamp", "all", "--stamp-language", "arbitrary"],
            "unselected-page" => ["--stamp", "1", "--stamp-at-page", "2,0.1,0.1,0.2"],
            _ => ["--stamp", "all", "--stamp-at-page", "1,0.1,0.1,0.2", "--stamp-at-page", "1,0.2,0.2,0.2"]
        };
        var host = new RemainingCliHost();
        Assert.Equal(1, CliApp.Run(["sign", input, output, "--pin-stdin", ..options], host.Value("72948316\n")));
        var expected = issue switch
        {
            "pages" => "Use --stamp all, last or a page list such as 1,3,5-7 (PDF has 2 pages).",
            "language" => "Use --stamp-language ro, en or ru.",
            _ => "Use --stamp-at-page page,x,y[,width] once per page selected by --stamp."
        };
        Assert.Contains("error: " + expected, host.Error.ToString());
        Assert.False(File.Exists(output)); Assert.Equal(source, File.ReadAllBytes(input));
        Assert.Equal(0, host.Access.Lists); Assert.Empty(host.Prompts); Assert.DoesNotContain("MSIGN_PIN", host.EnvironmentReads); host.NoPhysicalAccess();
    }

    [Fact]
    public void Help_flag_explains_stamp_and_private_input_options_without_loading_a_service()
    {
        var host = new RemainingCliHost();
        Assert.Equal(0, CliApp.Run(["--help"], host.Value()));
        Assert.Contains("--stamp-emblem", host.Out.ToString()); Assert.Contains("--pin-stdin", host.Out.ToString());
        Assert.Equal(0, host.Access.Lists); Assert.Empty(host.Prompts); Assert.Empty(host.EnvironmentReads); host.NoPhysicalAccess();
    }

    public static IEnumerable<object[]> ConflictingOptions()
    {
        yield return [new[] { "sign" }];
        yield return [new[] { "readers", "extra" }];
        yield return [new[] { "sign", "source.pdf", "--out", "new.pdf" }];
        yield return [new[] { "readers", "--enveloping" }];
        yield return [new[] { "xades", "unsupported", "input.txt", "output.xml" }];
        yield return [new[] { "sign", "source.pdf", "--mrz-stdin" }];
        yield return [new[] { "card", "--pin-stdin" }];
        yield return [new[] { "sign", "source.pdf", "--digest", "SHA-256" }];
        yield return [new[] { "sign", "source.pdf", "--stamp-emblem", "none" }];
        yield return [new[] { "verify", "source.pdf", "--reason", "approved" }];
        yield return [new[] { "cert", "--safenet-client", "--reader", "fixture" }];
        yield return [new[] { "cert", "--safenet", "--epass2003", "--reader", "fixture" }];
    }

    [Theory]
    [MemberData(nameof(ConflictingOptions))]
    public void Conflicting_command_options_do_not_reach_private_input_or_file_operations(string[] args)
    {
        var host = new RemainingCliHost(); var factories = 0;
        if (args[0] == "verify") Assert.Throws<UsageException>(() => CliOptions.Parse(args));
        Assert.Equal(1, CliApp.Run(args, host.Value(service: () => { factories++; throw new InvalidOperationException("Options must be checked first"); })));
        Assert.Equal(0, factories + host.Access.Lists); Assert.Empty(host.Prompts); Assert.Empty(host.EnvironmentReads);
        Assert.Empty(host.Out.ToString()); Assert.Contains("error:", host.Error.ToString()); host.NoPhysicalAccess();
    }
}
