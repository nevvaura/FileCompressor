using System.Globalization;
using static FileCompressor.Core.MediaProbe;

namespace FileCompressor.Core;

// Only the primary audio and video tracks are eligible for transcoding. Secondary
// tracks (including subtitles and artwork) are always copied and checked.
internal sealed class MediaPlan
{
    public MediaProbe Source { get; }
    public CompressionRequest Request { get; }
    public string Container { get; }
    public int Width { get; }
    public int Height { get; }
    public int FpsCap { get; }
    public int SampleRate { get; }
    public int Channels { get; }
    public string VideoCodec { get; } = "copy";
    public string AudioCodec { get; } = "copy";
    public bool CheckPcm { get; }
    public int Threads { get; }
    public bool Copies(int index) => index == Source.Video ? VideoCodec == "copy" : index != Source.Audio || AudioCodec == "copy";
    public string CpuEncoder => VideoCodec switch { "h264" => "libx264", "hevc" => "libx265", "vp9" => "libvpx-vp9", _ => VideoCodec };
    public string AudioEncoder => AudioCodec switch { "mp3" => "libmp3lame", "opus" => "libopus", "vorbis" => "libvorbis", _ => AudioCodec };
    private bool ByQuality => Request.Mode == CompressionMode.Quality;
    private bool Maximum => Request.Maximum || Request.Mode == CompressionMode.Maximum;
    private bool HasTarget => !Maximum && Request.Mode is CompressionMode.Percent or CompressionMode.Size;
    private bool AdjustableAudio => AudioCodec is "aac" or "mp3" or "opus" or "vorbis";
    public bool CanAdjust => HasTarget && (Source.Video >= 0 ? Request.VideoKbps == 0 : AdjustableAudio && Request.AudioKbps == 0);

    public MediaPlan(MediaProbe source, CompressionRequest request)
    {
        Source = source; Request = request;
        Threads = Math.Clamp(request.Threads, 1, 32);
        Container = request.Format == "original" ? source.Container : request.Format;
        if (request.MaxHeight == 1 || request.FrameRate is < 0 or > 480 || request.VideoKbps is < 0 or > 500000 ||
            request.AudioKbps is < 0 or > 512 || request.Channels is < 0 or > 8 || request.SampleRate is < 0 or > 384000)
            throw new ArgumentException("Media parameters out of range.");
        bool lossless = request.Mode == CompressionMode.Lossless;
        if (!(source.Video >= 0 ? IsVideo(Container) : IsAudio(Container)))
            throw new NotSupportedException("Choose a compatible media format.");
        if (lossless && (request.VideoCodec != "auto" || request.AudioCodec != "auto" && request.AudioCodec != "flac" ||
            request.FrameRate != 0 || request.MaxHeight != 0 || request.AudioKbps != 0 || request.VideoKbps != 0 ||
            request.Channels != 0 || request.SampleRate != 0))
            throw new NotSupportedException("Lossless mode cannot change quality, resolution, channels or sample rate.");
        if (source.Video >= 0)
        {
            var video = source.Streams[source.Video];
            Width = (int)Number(video, "width"); Height = (int)Number(video, "height");
            if (Width < 1 || Height < 1 || (long)Width * Height > 36_000_000)
                throw new NotSupportedException("Unsupported video dimensions.");
            if (!lossless)
            {
                if (Text(video, "pix_fmt") != "yuv420p" || Text(video, "color_transfer") is "smpte2084" or "arib-std-b67" ||
                    Text(video, "field_order") is not ("" or "progressive" or "unknown") ||
                    video.TryGetProperty("tags", out var tags) && tags.EnumerateObject().Any(t => t.Name.Equals("alpha_mode", StringComparison.OrdinalIgnoreCase)))
                    throw new NotSupportedException("HDR, interlaced video, alpha or unsupported color format. Use lossless mode.");
                VideoCodec = request.VideoCodec == "auto" ? Container switch
                {
                    "webm" => "vp9", "avi" => "mpeg4",
                    _ => Text(video, "codec_name") == "hevc" ? "hevc" : "h264"
                } : request.VideoCodec;
                if (VideoCodec switch
                {
                    "h264" or "hevc" => Container is not ("mp4" or "mov" or "mkv"),
                    "vp9" => Container is not ("mkv" or "webm"), "mpeg4" => Container != "avi", _ => true
                }) throw new NotSupportedException("Incompatible video codec and container.");
                if (request.MaxHeight > 0 && request.MaxHeight < Height)
                {
                    int h = request.MaxHeight & ~1;
                    Width = Math.Max(2, 2 * (int)Math.Round(Width * (double)h / Height / 2));
                    Height = h;
                }
                if (request.FrameRate > 0 && source.Fps > request.FrameRate) FpsCap = request.FrameRate;
            }
        }
        if (source.Audio < 0) return;
        if (ByQuality && Container is "flac" or "wav")
            throw new NotSupportedException("Choose a lossy codec to control audio quality.");
        var audio = source.Streams[source.Audio];
        int hz = (int)Number(audio, "sample_rate"), channels = (int)Number(audio, "channels");
        Channels = request.Channels == 0 ? channels : request.Channels;
        SampleRate = request.SampleRate == 0 ? hz : request.SampleRate;
        if (Channels is < 1 or > 8 || SampleRate is < 8000 or > 384000)
            throw new NotSupportedException("Unsupported audio channels or sample rate.");
        if (lossless && Container != "flac")
        {
            if (request.AudioCodec != "auto") throw new NotSupportedException("Select FLAC as the output format.");
            return;
        }
        var codec = request.AudioCodec == "auto" ? Container switch
        {
            "mp3" or "avi" => "mp3", "opus" or "webm" => "opus", "ogg" => "vorbis",
            "flac" => "flac", "wav" => "pcm", _ => "aac"
        } : request.AudioCodec;
        if (codec switch
        {
            "aac" => Container is not ("mp4" or "mov" or "mkv" or "aac" or "m4a"),
            "mp3" => Container is not ("mp3" or "mkv" or "avi") || Channels > 2,
            "flac" => Container is not ("flac" or "mkv"),
            "vorbis" => Container is not ("ogg" or "mkv" or "webm"),
            "opus" => Container is not ("opus" or "ogg" or "mkv" or "webm"),
            "pcm" => Container != "wav", _ => true
        }) throw new NotSupportedException("Incompatible audio codec and container.");
        if (codec == "opus")
        {
            if (request.SampleRate is not (0 or 48000)) throw new NotSupportedException("Opus output uses 48 kHz.");
            SampleRate = 48000;
        }
        AudioCodec = codec == "pcm" ? "pcm_s16le" : codec;
        if (!AdjustableAudio && request.AudioKbps != 0)
            throw new NotSupportedException("PCM and FLAC do not use a bitrate target.");
        CheckPcm = codec == "flac" && SampleRate == hz && Channels == channels &&
                   Text(audio, "codec_name") is "flac" or "pcm_s16le" or "pcm_s24le" or "pcm_s32le" or "pcm_u8";
        if (lossless && !CheckPcm) throw new NotSupportedException("Lossless FLAC requires integer PCM or FLAC input.");
    }

    public (int Video, int Audio) Rates(long target)
    {
        // Budget for packet tables, muxing and rate-control drift. Preserve the bitrate
        // of additional tracks if known. Corrections use measured size, never padding.
        double reserve = 0;
        double primary = 0;
        bool known = true, additional = false;
        for (int i = 0; i < Source.Streams.Length; ++i)
        {
            var stream = Source.Streams[i];
            double rate = Number(stream, "bit_rate");
            if (!Copies(i)) { primary += rate; known &= rate > 0; continue; }
            additional = true;
            if (rate == 0 && Text(stream, "codec_type") == "audio") rate = 192000;
            reserve += rate + 8 * Number(stream, "extradata_size") / Source.Duration;
        }
        if (known && additional) reserve = Math.Max(reserve, Source.FileRate - primary);
        double allowance = Source.Video >= 0 ? .96 : AudioCodec == "mp3" ? .999 : .965;
        double total = Maximum ? 0 : (target - (Source.Video >= 0 ? 2048 : 1024)) * 8.0 * allowance / Source.Duration - reserve;
        double audio = Request.AudioKbps > 0 ? Request.AudioKbps * 1000.0 : ByQuality ? 24000 + 2600 * Request.Quality
            : Source.Video >= 0 ? Math.Min(160000, total * .12) : total;
        int a = !AdjustableAudio ? 0 : (int)Math.Clamp(audio, 16000,
            AudioCodec switch { "opus" or "aac" => Math.Min(512000, Channels * 256000), "mp3" => 320000, _ => 256000 });
        if (AudioCodec == "mp3")
        {
            int[] choices = SampleRate >= 32000 ? [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320]
                : [8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
            a = 1000 * choices.LastOrDefault(k => k * 1000 <= a, choices[0]);
        }
        if (AudioCodec == "vorbis")
        {
            // libvorbis rejects rates outside the selected mode's bitrate table.
            var (min, max) = SampleRate switch
            {
                < 16000 => (12000, 24000), < 32000 => (24000, 64000),
                < 40000 => (48000, 128000), _ => (48000, 192000)
            };
            a = Math.Clamp(a, min * Channels, max * Channels);
        }
        return (Request.VideoKbps > 0 ? checked(Request.VideoKbps * 1000) : (int)Math.Clamp(total - a, 32000, 500000000), a);
    }

    public string[] Devices(int videoRate)
    {
        if (VideoCodec is not ("h264" or "hevc") || Request.Encoder == "software") return [];
        if (Request.Encoder != "auto") return [VideoCodec + Request.Encoder[4..]];
        // Initialization dominates tiny jobs. Prefer software when quality or a very
        // constrained bit budget matters more than throughput.
        double pixels = (double)Width * Height, fps = FpsCap > 0 ? FpsCap : Source.Fps;
        if (Request.Profile == ProcessingProfile.BestQuality || Source.Duration < 3 ||
            Request.Profile == ProcessingProfile.Balanced && (pixels < 921600 || Maximum || !ByQuality && videoRate < .009 * pixels * fps))
            return [];
        return [VideoCodec + "_nvenc", VideoCodec + "_qsv", VideoCodec + "_amf"];
    }

    private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    public void OutputOptions(List<string> args, string encoder, int videoRate, int audioRate)
    {
        args.AddRange(["-map", "0", "-map_metadata", "0", "-map_chapters", "0", "-c", "copy"]);
        bool fast = Request.Profile == ProcessingProfile.Fast, best = Request.Profile == ProcessingProfile.BestQuality;
        if (VideoCodec != "copy")
        {
            string id = N(Source.Video);
            var filters = new List<string>();
            if (FpsCap != 0) filters.Add("fps=" + N(FpsCap));
            if (Height != Number(Source.Streams[Source.Video], "height"))
                filters.Add($"scale={N(Width)}:{N(Height)}:flags=" + (fast ? "bilinear" : "lanczos"));
            if (filters.Count > 0) args.AddRange(["-filter:" + id, string.Join(',', filters)]);
            args.AddRange(["-c:" + id, encoder, "-threads:" + id, N(Threads), "-fps_mode:" + id, "passthrough"]);
            bool quality = ByQuality && Request.VideoKbps == 0;
            string q = N(43 - Request.Quality * 28 / 100);
            if (!quality) args.AddRange(["-b:" + id, N(videoRate)]);
            if (encoder is "libx264" or "libx265")
            {
                args.AddRange(["-preset", fast ? "veryfast" : best ? "slow" : "faster"]);
                if (encoder == "libx265") args.AddRange(["-x265-params", "pools=" + N(Threads) + ":log-level=error"]);
                if (quality) args.AddRange(["-crf", q]);
            }
            else if (encoder.EndsWith("_nvenc", StringComparison.Ordinal))
            {
                args.AddRange(["-preset", fast ? "p3" : best ? "p7" : "p4", "-rc", "vbr", "-g:" + id, "240"]);
                if (!fast) args.AddRange(["-multipass", best ? "fullres" : "qres", "-rc-lookahead", "16"]);
                if (quality) args.AddRange(["-cq", q, "-b:" + id, "0"]);
                else args.AddRange(["-maxrate:" + id, N(videoRate), "-bufsize:" + id, N(videoRate)]);
            }
            else if (encoder.EndsWith("_qsv", StringComparison.Ordinal))
            {
                args.AddRange(["-preset", fast ? "veryfast" : best ? "slow" : "medium"]);
                if (quality) args.AddRange(["-global_quality", q]);
            }
            else if (encoder.EndsWith("_amf", StringComparison.Ordinal))
            {
                args.AddRange(["-quality", fast ? "speed" : best ? "quality" : "balanced"]);
                if (quality) args.AddRange(["-rc", "qvbr", "-qvbr_quality_level", q]);
            }
            else if (encoder == "libvpx-vp9")
            {
                args.AddRange(["-row-mt", "1", "-cpu-used", fast ? "6" : best ? "1" : "4"]);
                if (quality) args.AddRange(["-crf", q, "-b:" + id, "0"]);
            }
            else if (quality) args.AddRange(["-q:" + id, N(30 - Request.Quality * 28 / 100)]);
        }
        if (AudioCodec != "copy")
        {
            string id = N(Source.Audio);
            args.AddRange(["-c:" + id, AudioEncoder, "-ar:" + id, N(SampleRate), "-ac:" + id, N(Channels)]);
            if (AdjustableAudio) args.AddRange(["-b:" + id, N(audioRate)]);
            if (AudioCodec == "flac") args.AddRange(["-compression_level:" + id, fast ? "3" : best || Maximum ? "12" : "8"]);
            if (AudioCodec == "opus" && HasTarget) args.AddRange(["-vbr", "constrained"]);
        }
    }
}
