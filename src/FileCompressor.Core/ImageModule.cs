using System.Buffers.Binary;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FileCompressor.Core;

internal sealed class ImageModule : ICompressionModule
{
    public string Name { get; private set; } = "Windows Imaging Component";
    private int width, height;
    private bool comparePixels, external;
    private string format = "";

    public bool Accepts(byte[] h, string e) => e switch
    {
        ".jpg" or ".jpeg" => h.AsSpan().StartsWith(new byte[] { 255, 216, 255 }),
        ".png" => h.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        ".bmp" => h.AsSpan().StartsWith("BM"u8),
        ".tiff" or ".tif" => h.AsSpan().StartsWith("II*\0"u8) || h.AsSpan().StartsWith("MM\0*"u8),
        ".gif" => h.AsSpan().StartsWith("GIF8"u8),
        ".webp" => h.Length >= 20 && h.AsSpan().StartsWith("RIFF"u8) && h.AsSpan(8).StartsWith("WEBP"u8),
        ".avif" => h.Length >= 16 && h.AsSpan(4).StartsWith("ftypavif"u8),
        _ => false
    };

    private static void CheckChunks(string input, bool png, bool converting, CancellationToken token)
    {
        using var file = File.OpenRead(input);
        file.Position = png ? 8 : 12;
        Span<byte> block = stackalloc byte[8];
        while (file.Position < file.Length)
        {
            token.ThrowIfCancellationRequested();
            file.ReadExactly(block);
            long size = png ? BinaryPrimitives.ReadUInt32BigEndian(block) + 4L : BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
            if (!png) size += size & 1;
            if (size > file.Length - file.Position) throw new InvalidDataException("Truncated image chunk.");
            var type = png ? block[4..] : block[..4];
            if (png && converting && type.SequenceEqual("eXIf"u8))
                throw new NotSupportedException("Keep PNG format to preserve EXIF metadata.");
            if (type.SequenceEqual("acTL"u8) || type.SequenceEqual("ANIM"u8) || type.SequenceEqual("ANMF"u8))
                throw new NotSupportedException("Animated images require archival preservation.");
            if (!png && (type.SequenceEqual("EXIF"u8) || type.SequenceEqual("XMP "u8) || type.SequenceEqual("ICCP"u8)))
                throw new NotSupportedException("WebP metadata requires archival preservation.");
            file.Position += size;
            if (png && type.SequenceEqual("IEND"u8)) return;
        }
        if (png) throw new InvalidDataException("Missing PNG end.");
    }

    public Task<string> Encode(string input, string work, long target, CompressionRequest r, IProgress<EngineProgress>? progress, CancellationToken token)
    {
        string source = Path.GetExtension(input).ToLowerInvariant()[1..];
        format = r.Format == "original" ? source : r.Format;
        if (format is not ("jpg" or "jpeg" or "png" or "tiff" or "tif" or "bmp" or "gif" or "avif" or "webp") ||
            format is "gif" or "bmp" && format != source)
            throw new NotSupportedException("Unsupported image conversion.");
        if (source is "png" or "webp") CheckChunks(input, source == "png", source != format, token);
        external = source is "avif" or "webp" || format is "avif" or "webp";
        bool lossless = r.Mode == CompressionMode.Lossless;
        bool adjustable = format is "jpg" or "jpeg" or "avif" || format == "webp" && !lossless;
        if (lossless && adjustable || !adjustable && r.Mode == CompressionMode.Quality)
            throw new NotSupportedException("Choose a compatible image format.");
        bool sameFamily = format == source || format is "jpg" or "jpeg" && source is "jpg" or "jpeg"
            || format is "tif" or "tiff" && source is "tif" or "tiff";
        if (!sameFamily && source is "jpg" or "jpeg" or "tif" or "tiff")
        {
            using var stream = File.OpenRead(input);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand).Frames[0];
            string query = source is "jpg" or "jpeg" ? "/app1/ifd/{ushort=274}" : "/ifd/{ushort=274}";
            if (frame.Metadata is BitmapMetadata metadata && metadata.GetQuery(query) is ushort orientation && orientation > 1)
                throw new NotSupportedException("Keep the image format to preserve orientation.");
        }
        if (external)
        {
            if (source is "gif" or "tif" or "tiff" || format is "tif" or "tiff" or "jpeg" or "jpg")
                throw new NotSupportedException("Choose PNG for this conversion.");
            return External(input, work, target, r, progress, token, adjustable);
        }

        return Task.Run(() =>
        {
            using var original = File.OpenRead(input);
            var decoder = BitmapDecoder.Create(original, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
            if (decoder.Frames.Count != 1) throw new NotSupportedException("Animated or multipage image.");
            var frame = decoder.Frames[0];
            Dimensions(frame.PixelWidth, frame.PixelHeight, r.MaxHeight);
            bool resized = height != frame.PixelHeight;
            comparePixels = !adjustable;
            BitmapSource pixels = frame;
            if (resized) pixels = new TransformedBitmap(frame, new ScaleTransform((double)width / frame.PixelWidth, (double)height / frame.PixelHeight));
            if (adjustable && decoder is not JpegBitmapDecoder && HasAlpha(frame, token))
                throw new NotSupportedException("JPEG cannot preserve transparency.");
            // Cache a single decoded frame for all search attempts. WIC objects stay on their creating thread.
            if (adjustable) pixels = new CachedBitmap(pixels, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var result = BitmapFrame.Create(pixels, resized ? null : frame.Thumbnail,
                sameFamily ? frame.Metadata as BitmapMetadata : null, frame.ColorContexts);
            return Search(work, target, r, progress, token, adjustable, (file, quality) =>
            {
                BitmapEncoder encoder = format switch
                {
                    "jpg" or "jpeg" => new JpegBitmapEncoder { QualityLevel = quality },
                    "tif" or "tiff" => new TiffBitmapEncoder { Compression = TiffCompressOption.Zip },
                    "gif" => new GifBitmapEncoder(),
                    "bmp" => new BmpBitmapEncoder(),
                    _ => new PngBitmapEncoder()
                };
                encoder.Frames.Add(result);
                using var stream = File.Create(file);
                encoder.Save(stream);
                return Task.CompletedTask;
            }).GetAwaiter().GetResult();
        }, token);
    }

    private const int PixelLimit = 100_000_000;

    private void Dimensions(int w, int h, int limit)
    {
        if (w <= 0 || h <= 0 || (long)w * h > PixelLimit || w > 100000 || h > 100000)
            throw new NotSupportedException("Image dimensions exceed the decode budget.");
        height = limit == 0 ? h : Math.Min(h, limit);
        width = Math.Max(1, (int)Math.Round((double)w * height / h));
    }

    private async Task<string> Search(string work, long target, CompressionRequest request, IProgress<EngineProgress>? progress,
        CancellationToken token, bool adjustable, Func<string, int, Task> encode)
    {
        string best = Path.Combine(work, "best." + format), temp = Path.Combine(work, "image." + format);
        int limit = !adjustable || request.Maximum || request.Mode == CompressionMode.Quality ? 1 :
            request.Profile switch { ProcessingProfile.Fast => 4, ProcessingProfile.BestQuality => 8, _ => 6 };
        int low = 1, high = 100;
        long bestSize = long.MaxValue;
        for (int i = 0; i < limit && low <= high; i++)
        {
            token.ThrowIfCancellationRequested();
            int quality = request.Maximum ? 1 : limit == 1 ? request.Quality :
                i == limit - 1 && bestSize > target ? low : (low + high) / 2;
            progress?.Report(new("Encode image", (double)i / limit));
            await encode(temp, quality);
            long size = new FileInfo(temp).Length;
            if (size <= target ? bestSize > target || size > bestSize : bestSize > target && size < bestSize)
            {
                File.Move(temp, best, true);
                bestSize = size;
            }
            if (size <= target && size >= target * (request.Profile == ProcessingProfile.Fast ? .93 : .99)) break;
            if (size <= target) low = quality + 1; else high = quality - 1;
        }
        return best;
    }

    private static BitmapSource Bgra(BitmapSource image) => new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
    private static bool HasAlpha(BitmapSource image, CancellationToken token)
    {
        var pixels = Bgra(image);
        var line = new byte[4 * pixels.PixelWidth];
        for (int y = 0; y < pixels.PixelHeight; y++)
        {
            token.ThrowIfCancellationRequested();
            pixels.CopyPixels(new(0, y, pixels.PixelWidth, 1), line, line.Length, 0);
            for (int j = 3; j < line.Length; j += 4) if (line[j] != 255) return true;
        }
        return false;
    }

    public Task Validate(string input, string output, CancellationToken token) => external ? CheckExternal(input, output, token) : Task.Run(() =>
    {
        using var b = File.OpenRead(output);
        var y = BitmapDecoder.Create(b, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Single();
        if (width != y.PixelWidth || height != y.PixelHeight) throw new InvalidDataException("Image dimensions changed.");
        using var a = File.OpenRead(input);
        BitmapSource? x = null;
        if (comparePixels)
        {
            x = BitmapDecoder.Create(a, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Single();
            if (height != x.PixelHeight) x = new TransformedBitmap(x, new ScaleTransform((double)width / x.PixelWidth, (double)height / x.PixelHeight));
        }
        var pixelFormat = x?.Format.BitsPerPixel > 32 ? PixelFormats.Rgba64 : PixelFormats.Bgra32;
        var actual = new FormatConvertedBitmap(y, pixelFormat, null, 0);
        var expected = x == null ? null : new FormatConvertedBitmap(x, pixelFormat, null, 0);
        int stride = width * pixelFormat.BitsPerPixel / 8;
        var result = new byte[stride * 16];
        var source = new byte[result.Length];
        for (int row = 0; row < height; row += 16)
        {
            token.ThrowIfCancellationRequested();
            var rect = new System.Windows.Int32Rect(0, row, width, Math.Min(height - row, 16));
            actual.CopyPixels(rect, result, stride, 0);
            if (expected == null) continue;
            expected.CopyPixels(rect, source, stride, 0);
            if (!source.AsSpan().SequenceEqual(result)) throw new InvalidDataException("Decoded pixels differ.");
        }
    }, token);

    private static string[] InputOptions(string path) => ["-f", Path.GetExtension(path).ToLowerInvariant() switch {
        ".jpg" or ".jpeg" => "jpeg_pipe", ".avif" => "mov", ".webp" => "webp_pipe",
        ".png" => "png_pipe", ".bmp" => "bmp_pipe", _ => throw new NotSupportedException() },
        "-max_pixels", PixelLimit.ToString(System.Globalization.CultureInfo.InvariantCulture), "-max_alloc", "536870912","-v", "error", "-protocol_whitelist", "file", "-format_whitelist",
        "jpeg_pipe,png_pipe,webp_pipe,bmp_pipe,mov,mp4,m4a,3gp,3g2,mj2", "-threads", "2"];
    private static async Task<(int W, int H, string Pixel)> Probe(string path, CancellationToken token)
    {
        using var info = JsonDocument.Parse(await ToolRunner.Run("ffprobe",
            [.. InputOptions(path), "-show_streams", "-of", "json", path], token, TimeSpan.FromSeconds(30)));
        var streams = info.RootElement.GetProperty("streams");
        if (streams.GetArrayLength() != 1) throw new NotSupportedException("Multiple image streams.");
        var image = streams[0];
        if (image.TryGetProperty("nb_frames", out var n) && n.ToString() != "1" ||
            image.TryGetProperty("color_transfer", out var t) && t.GetString() is "smpte2084" or "arib-std-b67" ||
            image.TryGetProperty("side_data_list", out _))
            throw new NotSupportedException("Complex image metadata or animation.");
        string pixel = image.GetProperty("pix_fmt").GetString()!;
        if (pixel is not ("yuv420p" or "yuvj420p" or "yuvj422p" or "yuvj444p" or "rgb24" or "bgr24" or "rgba" or "bgra" or "argb" or "yuva420p"))
            throw new NotSupportedException("Unsupported pixel format.");
        return (image.GetProperty("width").GetInt32(), image.GetProperty("height").GetInt32(), pixel);
    }

    private async Task<string> External(string input, string work, long target, CompressionRequest r, IProgress<EngineProgress>? progress,
        CancellationToken token, bool adjustable)
    {
        var image = await Probe(input, token);
        Dimensions(image.W, image.H, r.MaxHeight);
        if (image.Pixel.Contains('a') && format != "png") throw new NotSupportedException("Choose PNG to preserve the alpha channel.");
        comparePixels = !adjustable;
        Name = "FFmpeg " + format;
        if (comparePixels && height != image.H) throw new NotSupportedException("Lossless comparison requires original dimensions.");
        return await Search(work, target, r, progress, token, adjustable, async (file, q) =>
        {
            List<string> args = ["-nostdin", "-y", "-xerror", .. InputOptions(input), "-noautorotate", "-i", input,
                "-frames:v", "1", "-threads", Math.Min(r.Threads, 8).ToString()];
            if (height != image.H) args.AddRange(["-vf", $"scale={width}:{height}:flags=lanczos"]);
            if (format == "webp") args.AddRange(["-c:v", "libwebp", "-quality", q.ToString(), "-lossless", adjustable ? "0" : "1"]);
            else if (format == "avif") args.AddRange(["-c:v", "libaom-av1", "-still-picture", "1", "-cpu-used",
                r.Profile == ProcessingProfile.BestQuality ? "4" : "8", "-crf", (63 - q * 63 / 100).ToString(), "-pix_fmt", "yuv420p"]);
            else args.AddRange(["-c:v", "png", "-update", "1"]);
            args.Add(file);
            await ToolRunner.Run("ffmpeg", args, token);
        });
    }

    private async Task CheckExternal(string input, string output, CancellationToken token)
    {
        var result = await Probe(output, token);
        if (result.W != width || result.H != height) throw new InvalidDataException("Image dimensions changed.");
        Task<byte[]> Digest(string path) => ToolRunner.HashOutput("ffmpeg", ["-nostdin", "-xerror", .. InputOptions(path),
            "-noautorotate", "-i", path, "-pix_fmt", "rgba", "-f", "rawvideo", "-"], token);
        byte[] actual = await Digest(output);
        if (comparePixels && !Enumerable.SequenceEqual(actual, await Digest(input))) throw new InvalidDataException("Decoded pixels differ.");
    }
}
