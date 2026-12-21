using System.Globalization;

namespace FileCompressor.Core;

internal sealed class MediaModule : ICompressionModule
{
    private static readonly SemaphoreSlim DeviceSlot = new(1);
    private static readonly Dictionary<string, bool> DeviceSupport = []; // protected by DeviceSlot
    private MediaPlan plan = null!;
    private IProgress<EngineProgress>? progress;
    private Pass? best;
    private sealed record Pass(string Encoder, long Bytes, double EndTime, int Frames, List<string> Hashes);

    public string Name => best == null ? "FFmpeg" : $"FFmpeg ({best.Encoder})";
    public bool Accepts(byte[] header, string extension)
        => MediaProbe.IsVideo(extension.TrimStart('.')) || MediaProbe.IsAudio(extension.TrimStart('.'));

    public async Task<string> Encode(string input, string work, long target, CompressionRequest request,
        IProgress<EngineProgress>? progress, CancellationToken token)
    {
        this.progress = progress;
        plan = new MediaPlan(await MediaProbe.Read(input, token), request);
        var (video, audio) = plan.Rates(target);
        string candidate = Path.Combine(work, "candidate." + plan.Container);
        string result = Path.Combine(work, "best." + plan.Container);
        string[] devices = plan.Devices(video);

        // A missed target may justify a correction. Never spend a second full pass
        // filling an undershoot, or repeat identical discrete audio/codec settings.
        int attempts = plan.CanAdjust ? request.Profile == ProcessingProfile.BestQuality ? 3 : 2 : 1;
        for (int i = 0; i < attempts; ++i)
        {
            token.ThrowIfCancellationRequested();
            var pass = await EncodeOnce(input, candidate, devices, video, audio, i, token);
            if (best == null || pass.Bytes < best.Bytes)
            {
                File.Move(candidate, result, true);
                best = pass;
            }
            if (pass.Bytes <= target || i + 1 == attempts) break;
            long corrected = (long)(target * Math.Clamp(target / (double)pass.Bytes * .955, .001, .955));
            var next = plan.Rates(corrected);
            if (plan.Source.Video >= 0 ? video == next.Video : audio == next.Audio) break;
            (video, audio) = next;
        }
        return result;
    }

    private async Task<Pass> EncodeOnce(string input, string file, string[] devices, int video, int audio, int attempt, CancellationToken token)
    {
        async Task<Pass> EncodeWith(string encoder)
        {
            string name = plan.Source.Video >= 0 ? encoder : plan.AudioEncoder;
            string stage = $"Encode {attempt + 1} ({name})";
            double start = attempt == 0 ? 0 : .78 + .08 * (attempt - 1);
            progress?.Report(new(stage, start));
            token.ThrowIfCancellationRequested();
            bool cuda = encoder.EndsWith("_nvenc", StringComparison.Ordinal) && plan.FpsCap == 0 &&
                plan.Height == MediaProbe.Number(plan.Source.Streams[plan.Source.Video], "height") &&
                MediaProbe.Text(plan.Source.Streams[plan.Source.Video], "codec_name") is "h264" or "hevc" or "av1";
            var args = CommonArgs(input, plan.Source.Container, cuda);
            plan.OutputOptions(args, encoder, video, audio);
            args.Add(file);
            return await Run(args, name, file, stage, start, attempt == 0 ? .78 : .08, token);
        }

        if (devices.Length > 0)
        {
            await DeviceSlot.WaitAsync(token);
            try
            {
                foreach (string device in devices)
                {
                    token.ThrowIfCancellationRequested();
                    if (!await Available(device, token)) continue;
                    try { return await EncodeWith(device); }
                    catch (IOException) when (!token.IsCancellationRequested)
                    {
                        // A working encoder can still reject this stream, resolution,
                        // driver combination or filter chain. Restart from the original.
                        break;
                    }
                }
            }
            finally { DeviceSlot.Release(); }
        }
        return await EncodeWith(plan.CpuEncoder);
    }

    private static async Task<bool> Available(string encoder, CancellationToken token)
    {
        if (DeviceSupport.TryGetValue(encoder, out bool available)) return available;
        // -encoders lists compiled backends even on PCs without the corresponding GPU.
        try
        {
            await ToolRunner.Run("ffmpeg", ["-nostdin", "-v", "error", "-f", "lavfi", "-i", "color=s=320x240",
                "-frames:v", "1", "-c:v", encoder, "-f", "null", "-"], token, TimeSpan.FromSeconds(10));
            return DeviceSupport[encoder] = true;
        }
        catch (Exception e) when (e is IOException or TimeoutException) { return DeviceSupport[encoder] = false; }
    }

    private List<string> CommonArgs(string path, string container, bool cuda = false)
    {
        string threads = plan.Threads.ToString(CultureInfo.InvariantCulture);
        List<string> args = ["-nostdin", "-hide_banner", "-v", "error", "-xerror", "-y", "-progress", "pipe:1",
            "-filter_threads", threads, ..MediaProbe.InputOptions(container), "-threads", threads, "-noautorotate"];
        if (cuda) args.AddRange(["-hwaccel", "cuda", "-hwaccel_output_format", "cuda"]);
        args.AddRange(["-i", path]);
        return args;
    }

    // Hash additional tracks in the same pass as encoding/decoding. FLAC is
    // compared using normalized, decoded signed PCM instead of packet bytes.
    private async Task<Pass> Run(List<string> args, string encoder, string output, string stage, double start, double span, CancellationToken token)
    {
        int count = 0;
        for (int i = 0; i < plan.Source.Streams.Length; ++i)
        {
            if (!plan.Copies(i) && !(i == plan.Source.Audio && plan.CheckPcm)) continue;
            args.AddRange(["-map", "0:" + i.ToString(CultureInfo.InvariantCulture)]);
            args.AddRange(["-c:" + count.ToString(CultureInfo.InvariantCulture), i == plan.Source.Audio && plan.CheckPcm ? "pcm_s32le" : "copy"]);
            ++count;
        }
        if (count > 0) args.AddRange(["-f", "streamhash", "-format_version", "1", "-hash", "sha256", "pipe:1"]);
        double end = 0;
        int frames = 0;
        List<string> hashes = [];
        await ToolRunner.Run("ffmpeg", args, token, onLine: line =>
        {
            if (line.Contains(",SHA256=", StringComparison.Ordinal) && hashes.Count <= count) hashes.Add(line);
            if (line.StartsWith("frame=", StringComparison.Ordinal)) int.TryParse(line.AsSpan(6), out frames);
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
                long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out long time))
            {
                end = time / 1_000_000.0;
                progress?.Report(new(stage, start + span * Math.Clamp(end / plan.Source.Duration, 0, 1)));
            }
        });
        if (hashes.Count != count || end <= 0 || plan.Source.Video >= 0 && frames <= 0)
            throw new IOException("Incomplete media pass.");
        return new Pass(encoder, new FileInfo(output).Length, end, frames, hashes);
    }

    public async Task Validate(string input, string output, CancellationToken token)
    {
        if (best == null) throw new InvalidOperationException("No media candidate.");
        plan.Source.Verify(await MediaProbe.Read(output, token), plan);
        var args = CommonArgs(output, plan.Container);
        args.AddRange(["-map", "0:V?", "-map", "0:a?", "-threads", "1", "-f", "null", "-"]);
        var decoded = await Run(args, best.Encoder, output, "Verify", .98, .015, token);
        if (plan.Source.Video >= 0 && decoded.Frames != best.Frames) throw new IOException("Decoded frame count mismatch.");
        if (!best.Hashes.SequenceEqual(decoded.Hashes)) throw new IOException("Lossless stream checksum mismatch.");
        if (Math.Abs(decoded.EndTime - best.EndTime) > Math.Max(.25, best.EndTime * .001))
            throw new IOException("Decoded duration mismatch.");
    }
}
