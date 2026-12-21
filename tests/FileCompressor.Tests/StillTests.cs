using System.IO;
using FileCompressor.Core;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Security.Cryptography;

internal static class StillTests
{
    private const string Orientation = "/app1/ifd/{ushort=274}";
    private static void Create(string path, BitmapEncoder encoder, BitmapSource source, int count = 1, BitmapMetadata? metadata = null)
    {
        for (int i = 0; i < count; ++i)
            encoder.Frames.Add(BitmapFrame.Create(source, null, metadata, null));
        using var output = File.Create(path);
        encoder.Save(output);
    }
    private static BitmapFrame Load(string path)
    {
        using var file = File.OpenRead(path);
        return BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
    }
    private static int Rotation(string path)
    {
        var m = (BitmapMetadata?)Load(path).Metadata;
        return Convert.ToInt32(m?.GetQuery(Orientation));
    }
    private static byte[] Rgba(string path)
    {
        var image = new FormatConvertedBitmap(Load(path), PixelFormats.Bgra32, null, 0);
        byte[] bytes = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(bytes, image.PixelWidth * 4, 0);
        return bytes;
    }

    // A real uncompressed RGB image stream and optional synthetic signature field.
    // The marker exercises signed-file refusal. It does not assert signature validity.
    private static void CreatePdf(string file, bool signature = false, bool escaped = false)
    {
        using var stream = File.Create(file);
        List<long> offsets = [];
        void Put(string text) => stream.Write(Encoding.ASCII.GetBytes(text));
        void Begin(string body)
        {
            offsets.Add(stream.Position);
            Put($"{offsets.Count} 0 obj\n{body}");
        }
        Put("%PDF-1.7\n");
        Begin("<< /Type /Catalog /Pages 2 0 R " + (signature ? "/AcroForm << /Fields [6 0 R] >> " : "") + ">>\nendobj\n");
        Begin("<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
        Begin("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 256 256] /Resources << /XObject << /Photo 5 0 R >> >> /Contents 4 0 R " + (signature ? "/Annots [6 0 R] " : "") + ">>\nendobj\n");
        const string content = "q 256 0 0 256 0 0 cm /Photo Do Q\n";
        Begin($"<< /Length {content.Length} >>\nstream\n{content}endstream\nendobj\n");
        var rgb = new byte[256 * 256 * 3];
        for (int i = 0; i < 256 * 256; i++)
        {
            rgb[i*3] = (byte)(i % 256);
            rgb[i*3+1] = (byte)(i / 256);
            rgb[i*3+2] = (byte)(i % 32);
        }
        Begin($"<< /Type /XObject /Subtype /Image /Width 256 /Height 256 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Length {rgb.Length} >>\nstream\n");
        stream.Write(rgb); Put("\nendstream\nendobj\n");
        if (signature)
        {
            Begin("<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature) /Rect [0 0 1 1] /V 7 0 R >>\nendobj\n");
            Begin("<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached " +
                (escaped ? "/Byte#52ange" : "/ByteRange") + " [0 1 2 3] /Contents <00> >>\nendobj\n");
        }
        long xref = stream.Position;
        Put($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Put($"{offset:D10} 00000 n \n");
        Put($"trailer\n<< /Root 1 0 R /Size {offsets.Count + 1} >>\nstartxref\n{xref}\n%%EOF\n");
    }

    public static async Task Run(string root, Action<bool, string> check)
    {
        var engine = new CompressionEngine();
        string folder = Directory.CreateDirectory(Path.Combine(root, "still-fixtures")).FullName;
        string P(string name) => Path.Combine(folder, name);
        const int w = 320, h = 192;
        var rgb = new byte[w * h * 3];
        new Random(3489).NextBytes(rgb);
        var photo = BitmapSource.Create(w, h, 96, 96, PixelFormats.Rgb24, null, rgb, w * 3);
        var metadata = new BitmapMetadata("jpg");
        metadata.SetQuery(Orientation, (ushort)6);
        metadata.Title = "Orientation";
        string oriented = P("oriented.jpg");
        Create(oriented, new JpegBitmapEncoder { QualityLevel = 100 }, photo, metadata: metadata);
        var original = SHA256.HashData(File.ReadAllBytes(oriented));
        check(Rotation(oriented) == 6, "JPEG fixture carries EXIF orientation 6");
        foreach (string format in new[] { "original", "jpeg" })
        {
            var result = await engine.Compress(new(oriented, Format: format, Mode: CompressionMode.Quality, Quality: 60));
            check(result.Output != null && Rotation(result.Output) == 6, "JPEG orientation retained for " + format);
        }
        foreach (string format in new[] { "webp", "avif" })
        {
            var result = (await Batch.Run([new(oriented, Format: format, Mode: CompressionMode.Quality, Quality: 60)]))[0];
            bool safe = result.Status == "Unsupported";
            if (result.Output != null)
            {
                var probe = await ToolRunner.Run("ffprobe", ["-v", "error", "-show_entries", "stream=width,height",
                    "-of", "json", result.Output], default);
                var stream = JsonSerializer.Deserialize<JsonElement>(probe).GetProperty("streams")[0];
                safe = stream.GetProperty("width").GetInt32() == h && stream.GetProperty("height").GetInt32() == w;
            }
            check(safe, "Oriented JPEG to " + format + " rotates or refuses lossy metadata changes");
        }
        check(original.SequenceEqual(SHA256.HashData(File.ReadAllBytes(oriented))), "JPEG source unchanged");

        var rgba = Enumerable.Range(0, w * h * 4).Select(i => (byte)(i % 4 == 3 ? i / 4 % 146 : i % 4 * 47)).ToArray();
        var alpha = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, rgba, w * 4);
        Create(P("alpha.png"), new PngBitmapEncoder(), alpha);
        await ToolRunner.Run("ffmpeg", ["-nostdin", "-v", "error", "-i", P("alpha.png"), "-c:v", "png",
            "-compression_level", "0", "-update", "1", P("rgba.png")], default);
        Create(P("alpha.tif"), new TiffBitmapEncoder { Compression = TiffCompressOption.None }, alpha);
        foreach (string filename in new[] { "rgba.png", "alpha.tif" })
        {
            var result = await engine.Compress(new(P(filename), Mode: CompressionMode.Lossless));
            check(result.Output != null && Rgba(result.Output).SequenceEqual(Rgba(P(filename))),
                filename + " exact colors and transparency");
        }

        var sparse = Enumerable.Repeat((byte)255, w * h * 4).ToArray();
        sparse[3] = 0;
        var sparseImage = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, sparse, w * 4);
        Create(P("sparse.png"), new PngBitmapEncoder(), sparseImage);
        var index = BitmapSource.Create(w, h, 96, 96, PixelFormats.Indexed8, BitmapPalettes.Gray256, rgb, w);
        Create(P("static.gif"), new GifBitmapEncoder(), index);
        Create(P("multi.gif"), new GifBitmapEncoder(), index, 2);
        Create(P("multi.tif"), new TiffBitmapEncoder { Compression = TiffCompressOption.None }, alpha, 2);
        Create(P("opaque.png"), new PngBitmapEncoder(), photo);
        var png = File.ReadAllBytes(P("opaque.png"));
        // Insert a complete eXIf chunk (one little-endian orientation=6 entry and its CRC) after IHDR.
        var exif = Convert.FromHexString("0000001A6558496649492A0008000000010012010300010000000600000000000000B7481129");
        File.WriteAllBytes(P("oriented.png"), [..png[..33], ..exif, ..png[33..]]);
        foreach (string container in new[] { "apng", "webp" })
        {
            string[] options = container == "apng" ? ["-plays", "0"] : ["-c:v", "libwebp_anim"];
            string output = container == "apng" ? "animated.png" : "animated.webp";
            await ToolRunner.Run("ffmpeg", ["-nostdin", "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=2",
                "-frames:v", "2", ..options, "-f", container, P(output)], default);
        }
        var refused = await Batch.Run([new(P("multi.gif")), new(P("multi.tif")), new(P("animated.png")), new(P("animated.webp")),
            new(P("rgba.png"), Format: "jpg"), new(P("sparse.png"), Format: "jpg", MaxHeight: 2), new(P("rgba.png"), Format: "avif"),
            new(P("oriented.png"), Format: "jpg")]);
        check(refused.All(r => r.Status == "Unsupported" && r.Output == null),
            "Multipage, animation, PNG orientation and alpha-losing conversions blocked");
        var gif = await engine.Compress(new(P("static.gif"), Mode: CompressionMode.Lossless));
        check(gif.Status == "NoGain" || gif.Output != null && Rgba(gif.Output).SequenceEqual(Rgba(P("static.gif"))),
            "Single-frame GIF lossless result or no gain");
        var linear = Enumerable.Range(0, w * h * 3).Select(i => (byte)(i % 128)).ToArray();
        var pattern = BitmapSource.Create(w, h, 96, 96, PixelFormats.Rgb24, null, linear, w * 3);
        Create(P("pattern.bmp"), new BmpBitmapEncoder(), pattern);
        var webp = await engine.Compress(new(P("pattern.bmp"), Mode: CompressionMode.Lossless, Format: "webp"));
        check(webp.Output != null && webp.Status == "Lossless", "BMP to verified lossless WebP");
        await TestPdf(P, engine, check);
    }

    private static async Task TestPdf(Func<string, string> path, CompressionEngine engine, Action<bool, string> check)
    {
        string input = path("images.pdf");
        CreatePdf(input);
        CreatePdf(path("signed.pdf"), true);
        CreatePdf(path("escaped.pdf"), true, true);
        foreach (string password in new[] { "", "fixture-user" })
            await ToolRunner.Run("qpdf", ["--encrypt", password, "fixture-owner", "256", "--", input,
                path(password == "" ? "locked.pdf" : "secret.pdf")], default);

        var refused = await Batch.Run([new(path("signed.pdf")), new(path("escaped.pdf")),
            new(path("locked.pdf")), new(path("secret.pdf"))]);
        check(refused.All(Batch.Failed), "Signature fields and encrypted PDFs refused without output");
        var lossless = await engine.Compress(new(input, Mode: CompressionMode.Lossless));
        var lossy = await engine.Compress(new(input, Mode: CompressionMode.Quality, OptimizeImages: true, Quality: 45));
        check(lossless.Output != null && lossy.Output != null && lossy.ActualBytes < lossless.ActualBytes,
            "Explicit PDF image optimization reduces eligible RGB image");
        static async Task<JsonElement> Page(string file) => JsonSerializer.Deserialize<JsonElement>(
            await ToolRunner.Run("qpdf", ["--json", "--json-key=pages", file], default)).GetProperty("pages")[0];
        static Task<byte[]> StreamHash(string file, JsonElement reference) =>
            ToolRunner.HashOutput("qpdf", ["--show-object=" + reference.GetString()!.Split(' ')[0], "--filtered-stream-data", file], default);
        var before = await Page(input);
        var after = await Page(lossless.Output!);
        var jpeg = await Page(lossy.Output!);
        var expected = await StreamHash(input, before.GetProperty("images")[0].GetProperty("object"));
        var actual = await StreamHash(lossless.Output!, after.GetProperty("images")[0].GetProperty("object"));
        check(expected.SequenceEqual(actual) && jpeg.GetProperty("images")[0].GetProperty("filter")[0].GetString() == "/DCTDecode",
            "Lossless PDF keeps RGB stream and only explicit optimization introduces JPEG");
        var content = await StreamHash(input, before.GetProperty("contents")[0]);
        var optimized = await StreamHash(lossy.Output!, jpeg.GetProperty("contents")[0]);
        check(content.SequenceEqual(optimized), "PDF page instructions unchanged after image optimization");
    }
}
