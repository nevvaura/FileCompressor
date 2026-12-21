using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using FileCompressor.Core;

namespace FileCompressor.App;

public partial class App : Application
{
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern ushort GetUserDefaultUILanguage();

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern ushort SetThreadUILanguage(ushort language);

    internal static bool ApplyLanguage(Settings settings)
    {
        // Query Windows, independent of a previous in-app override. Match Explorer's primary LANGID.
        const int langRussian = 0x19;
        bool ru = settings.UsesRussian((GetUserDefaultUILanguage() & 0x3ff) == langRussian);
        var culture = CultureInfo.GetCultureInfo(ru ? "ru-RU" : "en-US");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = culture;
        SetThreadUILanguage((ushort)culture.LCID); // Common dialogs use installed Windows resources.
        return ru;
    }

    // Setup checks for this handle before an update or removal. Multiple jobs may coexist.
    private readonly Mutex installerGuard = new(false, @"Local\nevvaura.FileCompressor.Running");

    protected override void OnExit(ExitEventArgs e)
    {
        try { base.OnExit(e); }
        finally { installerGuard.Dispose(); }
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var settings = Settings.Load();
        bool ru = ApplyLanguage(settings);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ||
            RuntimeInformation.OSArchitecture != RuntimeInformation.ProcessArchitecture)
        {
            if (!e.Args.Contains("--cli"))
                MessageBox.Show(ru
                    ? "Используйте сборку FileCompressor для архитектуры вашей Windows 11."
                    : "Use the FileCompressor build matching your Windows 11 system type.",
                    "FileCompressor", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        ThemeMode = settings.Theme switch { "light" => ThemeMode.Light, "dark" => ThemeMode.Dark, _ => ThemeMode.System };
        if (e.Args.Contains("--cli"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { Shutdown(await CommandLine(e.Args, settings, ru)); }
            catch (Exception) { Shutdown(1); }
            return;
        }
        try { var window = new MainWindow(e.Args, settings, ru); MainWindow = window; window.Show(); }
        catch (Exception)
        {
            MessageBox.Show(ru ? "Не удалось открыть окно. Проверьте установку FileCompressor."
                : "Could not open the window. Check your FileCompressor installation.",
                "FileCompressor", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static async Task<int> CommandLine(string[] args, Settings settings, bool ru)
    {
        var inputs = new List<string>();
        var options = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
        {
            string key = args[i];
            if (key == "--input") inputs.Add(Path.GetFullPath(args[++i]));
            else if (key is "--cli" or "--maximum" or "--lossless" or "--combined" or "--optimize-images") options.Add(key, "");
            else if (key is "--percent" or "--quality" or "--target" or "--format" or "--encoder" or "--profile" or "--output" or "--suffix"
                or "--height" or "--fps" or "--video-codec" or "--audio-codec" or "--video-kbps" or "--audio-kbps"
                or "--sample-rate" or "--channels" or "--archive-level" or "--report") options.Add(key, args[++i]);
            else throw new ArgumentException(key);
        }
        string Value(string key, string fallback) => options.GetValueOrDefault("--" + key, fallback);
        int Numeric(string key, int fallback = 0) => int.Parse(Value(key, fallback.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
        bool Has(string key) => options.ContainsKey("--" + key);
        string report = Value("report", inputs.First() + ".result.json");
        // Even an erroneous --report pointing at an input must never overwrite it or a previous report.
        using var stream = new FileStream(report, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            if (new[] { "percent", "quality", "target", "maximum", "lossless" }.Count(Has) > 1 || Has("combined") && !Has("target"))
            {
                JsonSerializer.Serialize(stream, new { Error = ru ? "Укажите один режим сжатия. Для --combined нужен --target."
                    : "Specify one compression mode. --combined requires --target." });
                return 1;
            }
            long? target = Has("target") ? long.Parse(Value("target", ""), CultureInfo.InvariantCulture) : null;
            long[]? budgets = Has("combined") ? Batch.Allocate(inputs.Select(x => new FileInfo(x).Length).ToArray(), target!.Value) : null;
            var mode = Has("maximum") ? CompressionMode.Maximum : Has("lossless") ? CompressionMode.Lossless :
                Has("quality") ? CompressionMode.Quality : target.HasValue ? CompressionMode.Size : CompressionMode.Percent;
            var profile = Enum.Parse<ProcessingProfile>(Value("profile", settings.Profile.ToString()), true);
            var requests = inputs.Select((path, i) => new CompressionRequest(path,
                double.Parse(Value("percent", "25"), CultureInfo.InvariantCulture), budgets?[i] ?? target,
                Encoder: Value("encoder", settings.Encoder), Mode: mode, Profile: profile, Quality: Numeric("quality", 82),
                Format: Value("format", "original"), MaxHeight: Numeric("height"), FrameRate: Numeric("fps"),
                VideoCodec: Value("video-codec", "auto"), AudioCodec: Value("audio-codec", "auto"),
                VideoKbps: Numeric("video-kbps"), AudioKbps: Numeric("audio-kbps"), SampleRate: Numeric("sample-rate"),
                Channels: Numeric("channels"), ArchiveLevel: Numeric("archive-level"), OptimizeImages: Has("optimize-images"),
                OutputFolder: Value("output", ""), Suffix: Value("suffix", ".compressed"))).ToArray();
            var results = await Batch.Run(requests);
            for (int i = 0; i < results.Length; i++) results[i] = ResultText.ForReport(results[i], ru);
            JsonSerializer.Serialize<object>(stream, results.Length == 1 ? results[0] : results, new JsonSerializerOptions { WriteIndented = true });
            return results.Any(Batch.Failed) ? 1 : 0;
        }
        catch (Exception ex)
        {
            string message = ex switch
            {
                IOException or UnauthorizedAccessException => ru ? "Проверьте доступ к исходным файлам." : "Check access to the input files.",
                _ => ru ? "Проверьте параметры командной строки и размеры файлов." : "Check the command-line options and file sizes."
            };
            JsonSerializer.Serialize(stream, new { Error = message });
            return 1;
        }
    }
}
