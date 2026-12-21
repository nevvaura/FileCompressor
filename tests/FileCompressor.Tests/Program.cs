using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FileCompressor.Core;

internal static class Program
{
    private static readonly List<object> Results = [];
    private static string root = "";
    [STAThread]
    public static int Main(string[] args)
    {
        root = Path.GetFullPath(args.FirstOrDefault() ?? Path.Combine("artifacts", "test-files", Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        if (Directory.EnumerateFileSystemEntries(root).Any())
        {
            Console.Error.WriteLine("Use an empty test directory to avoid overwriting existing files.");
            return 1;
        }
        try { Run().GetAwaiter().GetResult(); File.WriteAllText(Path.Combine(root, "test-results.json"), JsonSerializer.Serialize(Results, new JsonSerializerOptions { WriteIndented = true })); Console.WriteLine($"PASS: {Results.Count} checks"); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); File.WriteAllText(Path.Combine(root, "test-results.json"), JsonSerializer.Serialize(new { Results, Failure = ex.ToString() }, new JsonSerializerOptions { WriteIndented = true })); return 1; }
    }
    private static void Check(bool value, string label) { if (!value) throw new Exception(label); Console.WriteLine("PASS " + label); Results.Add(new { Check = label }); }
    private static async Task Test(string name, double percent = 25, long? target = null, bool requireTarget = false, string? expected = null)
    {
        string path = Path.Combine(root, name); byte[] hash = SHA256.HashData(File.ReadAllBytes(path)); var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await new CompressionEngine().Compress(new(path, percent, target, Format: expected == ".7z" ? "7z" : "original")); clock.Stop();
        Check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))), name + " original hash unchanged");
        if (requireTarget) Check(result.TargetMet, name + " meets target");
        if (expected != null) Check(result.Format == expected, name + " format " + expected);
        if (result.Output != null) Check(result.ActualBytes < result.OriginalBytes, name + " is smaller");
        Results.Add(new { Result = result, ElapsedMs = clock.ElapsedMilliseconds, ProcessWorkingSet = Environment.WorkingSet });
        Console.WriteLine(JsonSerializer.Serialize(result));
    }
    private static void Image(string name, bool png)
    {
        int w = 800, h = 600; byte[] pixels = new byte[w * h * 3]; var random = new Random(42); random.NextBytes(pixels);
        var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Rgb24, null, pixels, w * 3); BitmapEncoder encoder = png ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 100 }; encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(Path.Combine(root, name)); encoder.Save(file);
    }
    private static async Task Run()
    {
        LocalizationTests.Run(Check);
        Image("изображение.jpg", false); Image("alpha.png", true);
        File.WriteAllText(Path.Combine(root, "notes.txt"), string.Concat(Enumerable.Repeat("Local compression, no network. Русский текст.\n", 20000)));
        File.WriteAllBytes(Path.Combine(root, "empty.bin"), []);
        byte[] random = new byte[512 * 1024]; RandomNumberGenerator.Fill(random); File.WriteAllBytes(Path.Combine(root, "random.bin"), random);
        File.WriteAllText(Path.Combine(root, "misnamed.mp4"), string.Concat(Enumerable.Repeat("Not actually video\n", 10000)));
        File.WriteAllText(Path.Combine(root, "broken.jpg"), "\u00ff\u00d8\u00ffbroken");
        foreach (string ext in new[] { "zip", "docx", "xlsx", "pptx", "odt" })
        {
            using var zip = ZipFile.Open(Path.Combine(root, "document." + ext), ZipArchiveMode.Create);
            var data = zip.CreateEntry("word/document.xml", CompressionLevel.NoCompression); using var writer = new StreamWriter(data.Open()); writer.Write("<document>" + new string('A', 300000) + "</document>");
        }
        using (var z = ZipFile.Open(Path.Combine(root, "signed.docx"), ZipArchiveMode.Create)) { var e = z.CreateEntry("_xmlsignatures/sig1.xml", CompressionLevel.NoCompression); using var w = new StreamWriter(e.Open()); w.Write(new string('S', 10000)); }
        await ToolRunner.Run("ffmpeg", ["-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=640x360:rate=25", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-t", "8", "-c:v", "libx264", "-crf", "12", "-threads", "2", "-c:a", "aac", "-b:a", "192k", Path.Combine(root, "video.mp4")], default);
        await ToolRunner.Run("ffmpeg", ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=523:sample_rate=48000", "-t", "10", "-c:a", "libmp3lame", "-b:a", "320k", Path.Combine(root, "audio.mp3")], default);
        await ToolRunner.Run("ffmpeg", ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=220", "-t", "4", "-c:a", "pcm_s24le", Path.Combine(root, "audio.wav")], default);
        await Test("изображение.jpg", 50, requireTarget: true, expected: ".jpg");
        await Test("изображение.jpg", 90, requireTarget: true);
        await Test("изображение.jpg", target: 100);
        await Test("alpha.png", expected: ".png");
        await Test("video.mp4", 50, requireTarget: true, expected: ".mp4");
        await Test("audio.mp3", 50, requireTarget: true, expected: ".mp3");
        await Test("audio.wav", 25, expected: ".wav");
        foreach (string ext in new[] { "zip", "docx", "xlsx", "pptx", "odt" }) await Test("document." + ext, 50, requireTarget: true, expected: "." + ext);
        await Test("notes.txt", 75, requireTarget: true, expected: ".7z");
        await ExtendedTests.Run(root, Check);
        await MediaTests.Run(root, Check);
        await StillTests.Run(root, Check);
        await Test("signed.docx", expected: ".7z");
        await Test("misnamed.mp4", expected: ".7z");
        await Test("random.bin", expected: ".7z"); await Test("empty.bin", expected: ".7z");
        var unreachable = await new CompressionEngine().Compress(new(Path.Combine(root, "изображение.jpg"), TargetBytes: 1)); Check(!unreachable.TargetMet, "unreachable target reported honestly");
        try { await new CompressionEngine().Compress(new(Path.Combine(root, "notes.txt"), double.NaN)); throw new Exception("NaN accepted"); } catch (ArgumentException) { Check(true, "reject NaN"); }
        using (var cts = new CancellationTokenSource()) { cts.Cancel(); try { await new CompressionEngine().Compress(new(Path.Combine(root, "video.mp4")), token: cts.Token); throw new Exception("cancel ignored"); } catch (OperationCanceledException) { Check(true, "pre-cancellation"); } }
        using (var cts = new CancellationTokenSource()) { cts.CancelAfter(100); try { await ToolRunner.Run("ffmpeg", ["-re", "-f", "lavfi", "-i", "testsrc2", "-t", "120", "-f", "null", "-"], cts.Token); throw new Exception("process cancel ignored"); } catch (OperationCanceledException) { Check(true, "child process cancellation"); } }
        string[] streamArgs = ["-nostdin", "-re", "-f", "lavfi", "-i", "sine", "-t", "60", "-f", "s16le", "pipe:1"];
        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150)))
        {
            try { await ToolRunner.HashOutput("ffmpeg", streamArgs, cts.Token); throw new Exception("validation cancel ignored"); }
            catch (OperationCanceledException) { Check(true, "Cancellation during streamed validation"); }
        }
        try { await ToolRunner.Run("ffmpeg", streamArgs, default, TimeSpan.FromMilliseconds(150)); throw new Exception("tool timeout ignored"); }
        catch (TimeoutException) { Check(true, "Tool timeout distinguished from user cancellation"); }
        using (var cts = new CancellationTokenSource())
        {
            var progress = new CancelOnEncode(cts);
            try { await new CompressionEngine().Compress(new(Path.Combine(root, "video.mp4"), 90), progress, cts.Token); throw new Exception("active engine cancellation ignored"); }
            catch (OperationCanceledException) { Check(true, "active engine cancellation and cleanup"); }
        }
        File.WriteAllBytes(Path.Combine(root, "corrupt.zip"), [80, 75, 3, 4, 0, 1, 2, 3]);
        try { await new CompressionEngine().Compress(new(Path.Combine(root, "corrupt.zip"))); throw new Exception("corrupt ZIP accepted"); } catch (InvalidDataException) { Check(true, "corrupt ZIP rejected without output"); }
        Check(File.ReadAllBytes(Path.Combine(root, "corrupt.zip")).SequenceEqual(new byte[] { 80, 75, 3, 4, 0, 1, 2, 3 }), "corrupt original unchanged");
        Check(!Directory.EnumerateDirectories(root, ".filecompressor-*").Any(), "temporary directories removed");
        var maximum=await new CompressionEngine().Compress(new(Path.Combine(root,"изображение.jpg"),Maximum:true));
        Check(maximum.TargetBytes==null && maximum.Status=="Maximum" && !maximum.TargetMet,"maximum has no invented numeric target");
        string source = Path.Combine(root, "изображение.jpg");
        byte[] sourceHash = SHA256.HashData(File.ReadAllBytes(source));
        var noSuffix = await new CompressionEngine().Compress(new(source, Suffix: ""));
        Check(noSuffix.Output != null && noSuffix.Output != source && SHA256.HashData(File.ReadAllBytes(source)).SequenceEqual(sourceHash),
            "An empty suffix never overwrites the original");
        try{new Settings{Presets=null!}.Validate();throw new Exception("null presets accepted");}catch(ArgumentException){Check(true,"reject null preset configuration");}
        var second = await new CompressionEngine().Compress(new(Path.Combine(root, "notes.txt"), Format: "7z")); Check(second.Output != null && second.Output.Contains("("), "output collision does not overwrite");
        string archive = second.Output!; string extracted = Path.Combine(root, "extracted"); Directory.CreateDirectory(extracted); await ToolRunner.Run("7z", ["x", "-y", "-o" + extracted, archive], default);
        Check(SHA256.HashData(File.ReadAllBytes(Path.Combine(extracted, "notes.txt"))).SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, "notes.txt")))), "7z extracted bytes equal original");
    }
    private sealed class CancelOnEncode(CancellationTokenSource cts) : IProgress<EngineProgress>
    {
        public void Report(EngineProgress progress) { if (progress.Stage.StartsWith("Encode", StringComparison.Ordinal)) cts.CancelAfter(20); }
    }
}
