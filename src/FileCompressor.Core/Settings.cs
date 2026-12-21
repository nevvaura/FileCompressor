using System.Text.Json;
using Microsoft.Win32;

namespace FileCompressor.Core;

public sealed class Settings
{
    public string Language { get; set; } = "system";
    public bool UsesRussian(bool windowsUsesRussian) =>
        Language == "ru" || Language == "system" && windowsUsesRussian;
    public string Theme { get; set; } = "system";
    public string Encoder { get; set; } = "auto";
    public long[] FixedSizes { get; set; } = [1048576, 5242880, 10485760];
    public ProcessingProfile Profile { get; set; } = ProcessingProfile.Balanced;
    public string OutputFolder { get; set; } = "";
    public string Suffix { get; set; } = ".compressed";
    public int[] Presets { get; set; } = [10, 25, 50, 75, 90];
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FileCompressor");
    public static Settings Load()
    {
        try { var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(Folder, "settings.json"))) ?? new(); s.Validate(); return s; }
        catch (Exception e) when (e is IOException or JsonException or ArgumentException or UnauthorizedAccessException) { return new(); }
    }
    public void Validate()
    {
        if (FixedSizes is not { Length: 3 } || FixedSizes.Any(x => x < 1) || !Enum.IsDefined(Profile) || OutputFolder is null || !ValidSuffix(Suffix)) throw new ArgumentException("Invalid preferences.");
        if (Presets is null || Presets.Length != 5 || Presets.Any(x => x is < 1 or > 99)) throw new ArgumentException("Five presets between 1 and 99 required.");
        if (Language is not ("system" or "ru" or "en") || Theme is not ("system" or "light" or "dark") || Encoder is not ("auto" or "software" or "h264_nvenc" or "h264_amf" or "h264_qsv")) throw new ArgumentException("Invalid settings.");
    }
    public static bool ValidSuffix(string? value) => value is { Length: <= 48 } && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static void WriteJson<T>(string name, T contents, JsonSerializerOptions? options = null)
    {
        Directory.CreateDirectory(Folder);
        string file = Path.Combine(Folder, name);
        string temp = file + "." + Guid.NewGuid().ToString("N");
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) JsonSerializer.Serialize(stream, contents, options);
            File.Move(temp, file, true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    public static void SaveReport(IEnumerable<CompressionResult> results) => WriteJson("last-results.json", results);

    public void Save()
    {
        Validate();
        WriteJson("settings.json", this, new JsonSerializerOptions { WriteIndented = true });
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\FileCompressor");
        // Explorer resolves "system" when opening the menu, even after a Windows language change.
        key.SetValue("Language", Language);
        key.SetValue("FixedSizes", string.Join(",", FixedSizes));
        key.SetValue("Presets", string.Join(",", Presets));
    }
}

public enum ProcessingProfile { Fast, Balanced, BestQuality }
public enum CompressionMode { Percent, Size, Quality, Maximum, Lossless }

public record CompressionRequest(string Input, double Reduction = 25, long? TargetBytes = null, bool Maximum = false, string Encoder = "auto",
    CompressionMode Mode = CompressionMode.Percent, ProcessingProfile Profile = ProcessingProfile.Balanced,
    int Quality = 82, string Format = "original", int MaxHeight = 0, int FrameRate = 0,
    string VideoCodec = "auto", string AudioCodec = "auto", int VideoKbps = 0, int AudioKbps = 0,
    int SampleRate = 0, int Channels = 0, int Threads = 0, int ArchiveLevel = 0, bool OptimizeImages = false,
    string OutputFolder = "", string Suffix = ".compressed");
public record CompressionResult(string Input, string? Output, string Format, long OriginalBytes, long? TargetBytes, long ActualBytes, bool TargetMet, string Status, string Detail);
public record EngineProgress(string Stage, double? Fraction = null);
public static class Sizes
{
    public static long Target(long original, CompressionRequest r) => r.TargetBytes ?? Math.Max(1, (long)(original * (100m - (decimal)r.Reduction) / 100m));
}
