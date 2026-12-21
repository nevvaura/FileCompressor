using System.Security.AccessControl;
using System.Security.Principal;

namespace FileCompressor.Core;

public interface ICompressionModule
{
    string Name { get; }
    bool Accepts(byte[] header, string extension);
    Task<string> Encode(string input, string work, long target, CompressionRequest request, IProgress<EngineProgress>? progress, CancellationToken token);
    Task Validate(string input, string output, CancellationToken token);
}

public sealed class CompressionEngine
{
    public static int CpuBudget => Math.Clamp(Environment.ProcessorCount - 1, 1, 32);

    public async Task<CompressionResult> Compress(CompressionRequest request, IProgress<EngineProgress>? progress = null, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        string input = Path.GetFullPath(request.Input);
        var mode = request.Maximum ? CompressionMode.Maximum :
            request.Mode == CompressionMode.Percent && request.TargetBytes != null ? CompressionMode.Size : request.Mode;
        request = request with { Mode = mode, Maximum = mode == CompressionMode.Maximum,
            Threads = request.Threads <= 0 ? CpuBudget : Math.Min(request.Threads, CpuBudget) };
        if (request.Reduction is <= 0 or >= 100 || !double.IsFinite(request.Reduction) ||
            request.TargetBytes is <= 0 || mode == CompressionMode.Size && request.TargetBytes == null ||
            request.Quality is < 1 or > 100 || request.ArchiveLevel is < 0 or > 9 ||
            !Enum.IsDefined(mode) || !Enum.IsDefined(request.Profile) ||
            request.MaxHeight is < 0 or > 16384 || !Settings.ValidSuffix(request.Suffix))
            throw new ArgumentException("Invalid compression settings.");
        if (request.Encoder is not ("auto" or "software" or "h264_nvenc" or "h264_amf" or "h264_qsv"))
            throw new ArgumentException("Invalid video encoder.");
        if (mode == CompressionMode.Lossless && (request.MaxHeight != 0 || request.OptimizeImages))
            throw new NotSupportedException("Lossless mode does not allow resizing or JPEG optimization.");
        if (input.StartsWith(@"\\.\", StringComparison.Ordinal) || input.AsSpan(Path.GetPathRoot(input)!.Length).Contains(':'))
            throw new NotSupportedException("Device paths and alternate streams are unsupported.");

        using var source = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read);
        long original = source.Length;
        long? target = mode is CompressionMode.Percent or CompressionMode.Size ? Sizes.Target(original, request) : null;
        byte[] header = new byte[Math.Min(original, 64)];
        await source.ReadExactlyAsync(header, token);
        string extension = Path.GetExtension(input).ToLowerInvariant();
        ICompressionModule[] modules = [new ImageModule(), new ZipModule(), new PdfModule(), new MediaModule()];
        var module = request.Format == "7z" ? new ArchiveModule() :
            modules.FirstOrDefault(m => m.Accepts(header, extension)) ??
            throw new NotSupportedException("Unsupported format. Select 7z to archive the original.");
        if ((module is PdfModule or ZipModule && request.Format != "original") ||
            (mode == CompressionMode.Quality && (module is ArchiveModule or ZipModule || module is PdfModule && !request.OptimizeImages)))
            throw new NotSupportedException("The selected format or quality mode does not apply to this file.");
        string folder = request.OutputFolder.Length == 0 ? Path.GetDirectoryName(input)! : Path.GetFullPath(request.OutputFolder);
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
        string work = Path.Combine(folder, ".filecompressor-" + Guid.NewGuid().ToString("N"));
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        using var identity = WindowsIdentity.GetCurrent();
        security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(work).Create(security);
        try
        {
            progress?.Report(new("Analyze: " + module.Name));
            string candidate = await module.Encode(input, work, target ?? 1, request, progress, token);
            token.ThrowIfCancellationRequested();
            progress?.Report(new("Verify", .98));
            await module.Validate(input, candidate, token);
            token.ThrowIfCancellationRequested();
            long actual = new FileInfo(candidate).Length;
            string ext = Path.GetExtension(candidate);
            if (actual == 0) throw new InvalidDataException("Empty candidate.");
            if (actual >= original) return new(input, null, ext, original, target, original, false, "NoGain", module.Name);

            string stem = (module is ArchiveModule ? Path.GetFileName(input) : Path.GetFileNameWithoutExtension(input)) + request.Suffix;
            for (int i = 0; i < 10000; i++)
            {
                token.ThrowIfCancellationRequested();
                string tail = (i == 0 ? "" : $" ({i})") + ext;
                int length = Math.Min(255 - tail.Length, stem.Length);
                if (length > 0 && char.IsHighSurrogate(stem[length - 1])) length--;
                string path = Path.Combine(folder, stem[..length] + tail);
                try { File.Move(candidate, path, false); }
                catch (IOException) when (File.Exists(path) || Directory.Exists(path)) { continue; }
                bool met = actual <= target;
                return new(input, path, ext, original, target, actual, met,
                    target == null ? mode.ToString() : met ? "TargetMet" : "BestEffort", module.Name);
            }
            throw new IOException("Cannot allocate output filename.");
        }
        finally
        {
            for (int attempt = 0; ; attempt++)
            {
                try { Directory.Delete(work, true); break; }
                catch (DirectoryNotFoundException) { break; }
                catch (IOException) when (attempt < 3) { await Task.Delay(75); }
            }
        }
    }
}
