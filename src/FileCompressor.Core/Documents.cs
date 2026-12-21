using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace FileCompressor.Core;

internal sealed class ZipModule : ICompressionModule
{
    public string Name => "Lossless ZIP / Office";
    public bool Accepts(byte[] h, string e) => h.AsSpan().StartsWith("PK\u0003\u0004"u8) &&
        e is ".zip" or ".docx" or ".xlsx" or ".pptx" or ".odt" or ".ods" or ".odp" or ".docm" or ".xlsm" or ".pptm";
    private readonly List<byte[]> hashes = [];

    public async Task<string> Encode(string input, string work, long target, CompressionRequest request, IProgress<EngineProgress>? progress, CancellationToken token)
    {
        string output = Path.Combine(work, "result" + Path.GetExtension(input));
        using var src = ZipFile.OpenRead(input);
        if (src.Entries.Count > 100_000) throw new NotSupportedException("ZIP entry limit exceeded.");
        long expanded = 0;
        foreach (var entry in src.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Length > (16L << 30) - expanded) throw new NotSupportedException("ZIP expanded size exceeds 16 GiB.");
            expanded += entry.Length;
            string name = entry.FullName.Replace('\\', '/');
            if (entry.IsEncrypted || name.StartsWith("_xmlsignatures/", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) && name.Contains("signatures", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Signed or encrypted package.");
        }
        var level = (request.ArchiveLevel == 0 ? request.Profile switch
        {
            ProcessingProfile.Fast => 1, ProcessingProfile.BestQuality => 9, _ => 6
        } : request.ArchiveLevel) switch { <= 2 => CompressionLevel.Fastest, >= 8 => CompressionLevel.SmallestSize, _ => CompressionLevel.Optimal };
        if (request.Maximum) level = CompressionLevel.SmallestSize;
        using var dst = ZipFile.Open(output, ZipArchiveMode.Create);
        dst.Comment = src.Comment;
        var buffer = new byte[131072];
        long current = 0, last = 0;
        foreach (var entry in src.Entries)
        {
            token.ThrowIfCancellationRequested();
            var copy = dst.CreateEntry(entry.FullName, entry.FullName == "mimetype" ? CompressionLevel.NoCompression : level);
            copy.LastWriteTime = entry.LastWriteTime;
            copy.ExternalAttributes = entry.ExternalAttributes;
            copy.Comment = entry.Comment;
            using var a = entry.Open();
            using var b = copy.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long remaining = entry.Length;
            int read;
            while ((read = await a.ReadAsync(buffer, token)) != 0)
            {
                if ((remaining -= read) < 0) throw new InvalidDataException("ZIP member exceeds declared size.");
                hash.AppendData(buffer, 0, read);
                await b.WriteAsync(buffer.AsMemory(0, read), token);
                current += read;
                if (Environment.TickCount64 - last > 150)
                {
                    last = Environment.TickCount64;
                    progress?.Report(new("Encode ZIP", .8 * current / expanded));
                }
            }
            if (remaining != 0) throw new InvalidDataException("Truncated ZIP entry.");
            hashes.Add(hash.GetHashAndReset());
        }
        return output;
    }

    public async Task Validate(string input, string output, CancellationToken token)
    {
        using var a = ZipFile.OpenRead(input);
        using var b = ZipFile.OpenRead(output);
        if (a.Entries.Count != b.Entries.Count || a.Comment != b.Comment) throw new InvalidDataException("ZIP directory mismatch.");
        for (int i = 0; i < a.Entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var x = a.Entries[i]; var y = b.Entries[i];
            if (x.FullName != y.FullName || x.Length != y.Length || x.Crc32 != y.Crc32 || x.Comment != y.Comment)
                throw new InvalidDataException("ZIP contents changed.");
            using var stream = y.Open();
            if (!Enumerable.SequenceEqual(hashes[i], await SHA256.HashDataAsync(stream, token))) throw new InvalidDataException("ZIP hash mismatch.");
        }
    }
}

internal sealed class PdfModule : ICompressionModule
{
    public string Name { get; private set; } = "qpdf";
    public bool Accepts(byte[] h, string e) => e == ".pdf" && h.AsSpan().StartsWith("%PDF-"u8);
    public async Task<string> Encode(string input, string work, long target, CompressionRequest request, IProgress<EngineProgress>? progress, CancellationToken token)
    {
        using (var stream = File.OpenRead(input))
        {
            byte[] buffer = new byte[65536];
            int n;
            string overlap = "";
            while ((n = await stream.ReadAsync(buffer, token)) > 0)
            {
                string text = overlap + System.Text.Encoding.Latin1.GetString(buffer, 0, n);
                if (text.Contains("/ByteRange", StringComparison.Ordinal) || text.Contains("/DocMDP", StringComparison.Ordinal))
                    throw new NotSupportedException("Signed PDF.");
                overlap = text.Length > 32 ? text[^32..] : text;
            }
        }
        using var doc = JsonDocument.Parse(await ToolRunner.Run("qpdf", ["--json", "--json-key=encrypt", "--json-key=acroform", input], token));
        if (doc.RootElement.GetProperty("acroform").GetProperty("fields").EnumerateArray().Any(field =>
            field.TryGetProperty("fieldtype", out var type) && type.GetString() == "/Sig"))
            throw new NotSupportedException("Signed PDF.");
        if (doc.RootElement.GetProperty("encrypt").GetProperty("encrypted").GetBoolean())
            throw new NotSupportedException("Encrypted PDF.");
        string output = Path.Combine(work, "result.pdf");
        int level = request.Maximum || request.Profile == ProcessingProfile.BestQuality ? 9 :
            request.Profile == ProcessingProfile.Fast ? 3 : 6;
        List<string> args = ["--object-streams=generate", "--stream-data=compress", $"--compression-level={level}"];
        if (level >= 6) args.Add("--recompress-flate");
        if (request.OptimizeImages) args.AddRange(["--optimize-images", $"--jpeg-quality={request.Quality}"]);
        Name = request.OptimizeImages ? "qpdf + JPEG" : "qpdf lossless";
        args.AddRange([input, output]);
        await ToolRunner.Run("qpdf", args, token);
        return output;
    }

    public async Task Validate(string input, string output, CancellationToken token)
    {
        await ToolRunner.Run("qpdf", ["--check", output], token);
        if (await ToolRunner.Run("qpdf", ["--show-npages", input], token) != await ToolRunner.Run("qpdf", ["--show-npages", output], token))
            throw new InvalidDataException("PDF page count changed.");
    }
}

internal sealed class ArchiveModule : ICompressionModule
{
    public string Name => "7-Zip lossless (.7z)";
    public bool Accepts(byte[] h, string e) => false; // Only an explicit format selection can route here.
    public async Task<string> Encode(string input, string work, long target, CompressionRequest request, IProgress<EngineProgress>? progress, CancellationToken token)
    {
        string output = Path.Combine(work, "result.7z");
        int level = request.Maximum ? 9 : request.ArchiveLevel != 0 ? request.ArchiveLevel :
            request.Profile switch { ProcessingProfile.Fast => 1, ProcessingProfile.BestQuality => 9, _ => 5 };
        await ToolRunner.Run("7z", ["a", "-t7z", $"-mx={level}", level < 5 ? "-md=4m" : "-md=32m",
            $"-mmt={Math.Min(4, request.Threads)}", "-bd", "-y", "-spd", output, "--", input], token);
        return output;
    }

    public async Task Validate(string input, string output, CancellationToken token)
    {
        // Streaming extraction checks the archive CRC and exact source bytes in the same pass.
        byte[] extracted = await ToolRunner.HashOutput("7z", ["x", "-so", "-bd", output], token);
        using var source = File.OpenRead(input);
        if (!Enumerable.SequenceEqual(extracted, await SHA256.HashDataAsync(source, token)))
            throw new InvalidDataException("Archive bytes differ from original.");
    }
}
