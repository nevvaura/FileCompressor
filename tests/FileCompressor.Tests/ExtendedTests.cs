using System.IO;
using CompressionMode = FileCompressor.Core.CompressionMode;
using FileCompressor.Core;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;

internal static class ExtendedTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        string PathOf(string name) => Path.Combine(root, name);
        var engine = new CompressionEngine();
        string image = PathOf("изображение.jpg"), video = PathOf("video.mp4"), audio = PathOf("audio.wav");
        var budgets = Batch.Allocate([0, 10, 20, 30], 1024);
        check(budgets.Sum() == 1024 && budgets.Min() == 1 && budgets[1] < budgets[2], "Combined budget is conserved");
        try { Batch.Allocate([1, 2, 3], 2); throw new Exception("Underflow"); }
        catch (ArgumentException) { check(true, "Unrepresentable budget rejected"); }
        var outDir = Directory.CreateDirectory(PathOf("Экспорт #1")).FullName;
        var mixed = await Batch.Run([
            new(image, TargetBytes: budgets[2], Profile: ProcessingProfile.Fast),
            new(PathOf("signed.docx")), new(PathOf("notes.txt")), new(PathOf("misnamed.mp4")),
            new(PathOf("missing.zip")), new(image, Mode: CompressionMode.Quality, Quality: 75, MaxHeight: 300,
                Suffix: "-mini", OutputFolder: outDir), new(PathOf("document.zip"), Mode: CompressionMode.Lossless),
            new(image, Mode: CompressionMode.Lossless), new(image, Suffix: @"..\evil")
        ]);
        check(mixed[0].Status == "BestEffort" && !mixed[0].TargetMet, "Unreachable share reported");
        check(mixed[1..5].All(Batch.Failed) && mixed[1..5].All(r => r.Format != ".7z"), "No implicit archive, missing file isolated");
        check(mixed[5].Output == Path.Combine(outDir, "изображение-mini.jpg") && mixed[5].Status == "Quality", "Quality, suffix and destination");
        using (var file = File.OpenRead(mixed[5].Output!))
            check(BitmapDecoder.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0].PixelHeight == 300, "Resized JPEG");
        check(mixed[6].Status == "Lossless" && mixed[6].TargetBytes == null, "Lossless has no made-up target");
        check(mixed[7].Status == "Unsupported" && mixed[8].Status == "Invalid", "Reject lossy transform and unsafe suffix");
        var retry = await engine.Compress(new(PathOf("signed.docx"), Format: "7z", Mode: CompressionMode.Lossless, ArchiveLevel: 3));
        check(retry.Output != null && retry.Format == ".7z", "Retry by explicitly selecting archival preservation");
        var large = Path.Combine(root, new string('a', 130), new string('б', 130));
        Directory.CreateDirectory(large);
        var longResult = await engine.Compress(new(image, OutputFolder: large, Profile: ProcessingProfile.BestQuality));
        check(longResult.Output?.Length > 260 && File.Exists(longResult.Output), "Long Unicode destination");
        string docm = PathOf("macro.docm");
        byte[] macro = new byte[10000];
        RandomNumberGenerator.Fill(macro);
        using (var z = ZipFile.Open(docm, ZipArchiveMode.Create))
        {
            using (var data = z.CreateEntry("word/vbaProject.bin").Open()) data.Write(macro);
            using var text = z.CreateEntry("word/document.xml", CompressionLevel.NoCompression).Open();
            text.Write(new byte[100000]);
        }
        var original = SHA256.HashData(File.ReadAllBytes(docm));
        var result = await engine.Compress(new(docm, Mode: CompressionMode.Lossless));
        using (var z = ZipFile.OpenRead(result.Output!))
        using (var data = z.GetEntry("word/vbaProject.bin")!.Open())
            check(SHA256.HashData(data).SequenceEqual(SHA256.HashData(macro)), "Macro bytes preserved");
        check(SHA256.HashData(File.ReadAllBytes(docm)).SequenceEqual(original), "Macro document original preserved");

        var audioResult = await engine.Compress(new(audio, Mode: CompressionMode.Lossless, Format: "flac"));
        check(audioResult.Output != null && audioResult.Format == ".flac", "PCM to verified FLAC");
        var fallback = await engine.Compress(new(video, 50, Encoder: "h264_amf", MaxHeight: 240, FrameRate: 20));
        check(fallback.Output != null && fallback.Detail.Contains("264"), "Hardware request or CPU fallback with frame and resolution cap");
        var webp = await engine.Compress(new(image, Mode: CompressionMode.Quality, Quality: 72, Format: "webp"));
        check(webp.Output != null, "Static WebP conversion");
        var avif = await engine.Compress(new(image, Mode: CompressionMode.Quality, Quality: 55, Format: "avif"));
        check(avif.Output != null, "Static AVIF conversion");
        foreach (string file in new[] { webp.Output!, avif.Output! })
        {
            var still = await engine.Compress(new(file, Maximum: true));
            check(still.Format == Path.GetExtension(file), "Static same-format validation " + still.Format);
        }
    }
}
