using System.Globalization;
using System.Text.Json;

namespace FileCompressor.Core;

// The input probe lives for one job. The source handle stays locked until publication.
internal sealed class MediaProbe
{
    public JsonElement[] Streams { get; }
    private JsonElement Format { get; }
    private JsonElement[] Chapters { get; }
    public double Duration { get; }
    public double FileRate => Number(Format, "size") * 8 / Duration;
    public int Video { get; }
    public int Audio { get; }
    public double Fps { get; }
    public string Container { get; }

    public static bool IsVideo(string ext) => ext is "mp4" or "mov" or "mkv" or "webm" or "avi";
    public static bool IsAudio(string ext) => ext is "mp3" or "m4a" or "aac" or "ogg" or "opus" or "flac" or "wav";

    // Refuse playlists, image sequences, concat scripts and other files with indirect
    // inputs even under misleading extensions. MOV external tracks default to disabled.
    public static string[] InputOptions(string container)
    {
        string demuxers = container switch
        {
            "mp4" or "mov" or "m4a" => "mov,mp4,m4a,3gp,3g2,mj2",
            "mkv" or "webm" => "matroska,webm",
            "opus" or "ogg" => "ogg",
            "mp3" or "aac" or "flac" or "wav" or "avi" => container,
            _ => throw new NotSupportedException("Unsupported media container.")
        };
        return ["-protocol_whitelist", "file", "-format_whitelist", demuxers, "-max_streams", "32",
                "-max_alloc", "268435456", "-max_pixels", "36000000"];
    }

    public static async Task<MediaProbe> Read(string file, CancellationToken token)
    {
        string ext = Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
        try
        {
            string json = await ToolRunner.Run("ffprobe", ["-v", "error", ..InputOptions(ext),
                "-show_format", "-show_streams", "-show_chapters", "-show_data_hash", "sha256",
                "-of", "json=compact=1", file], token, TimeSpan.FromMinutes(2));
            return new MediaProbe(JsonSerializer.Deserialize<JsonElement>(json), ext);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("Invalid or oversized media metadata.", e);
        }
    }

    private MediaProbe(JsonElement data, string ext)
    {
        Container = ext;
        Format = data.GetProperty("format");
        Streams = data.GetProperty("streams").EnumerateArray().ToArray();
        Chapters = data.GetProperty("chapters").EnumerateArray().ToArray();
        Duration = Number(Format, "duration");
        static bool Picture(JsonElement s) => Text(s, "codec_type") == "video" && Number(s.GetProperty("disposition"), "attached_pic") == 0;
        Video = Array.FindIndex(Streams, Picture);
        Audio = Array.FindIndex(Streams, s => Text(s, "codec_type") == "audio");
        if (Duration <= 0 || (IsVideo(ext) ? Video < 0 : Video >= 0 || Audio < 0) || Streams.Count(Picture) > 1 ||
            Streams.Any(s => Text(s, "codec_type") is not ("video" or "audio" or "subtitle" or "attachment" or "data")))
            throw new NotSupportedException("Unexpected or unsupported media streams. Use lossless archiving.");
        if (Video < 0) return;
        var rate = Text(Streams[Video], "avg_frame_rate").Split('/');
        if (rate.Length == 2 && int.TryParse(rate[0], out int n) && int.TryParse(rate[1], out int d) && n > 0 && d > 0)
            Fps = (double)n / d;
    }

    public static string Text(JsonElement json, string key) => json.TryGetProperty(key, out var value) ? value.ToString() : "";
    public static double Number(JsonElement json, string key) =>
        double.TryParse(Text(json, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : 0;

    public void Verify(MediaProbe output, MediaPlan plan)
    {
        if (Streams.Length != output.Streams.Length || Video != output.Video || Audio != output.Audio ||
            Chapters.Length != output.Chapters.Length)
            throw new IOException("Stream or chapter count/order changed.");
        // ADTS has no reliable declared duration. The full decode also checks endpoint times.
        if (Container != "aac" && output.Container != "aac" && Math.Abs(Duration - output.Duration) > Math.Max(.25, Duration * .01))
            throw new IOException("Media duration changed.");
        VerifyTags(Format, output.Format);
        for (int i = 0; i < Chapters.Length; ++i)
        {
            VerifyTags(Chapters[i], output.Chapters[i]);
            foreach (string key in new[] { "start_time", "end_time" })
                if (Math.Abs(Number(Chapters[i], key) - Number(output.Chapters[i], key)) > .05)
                    throw new IOException("Chapter timing changed.");
        }
        for (int i = 0; i < Streams.Length; ++i)
        {
            var a = Streams[i]; var b = output.Streams[i];
            VerifyTags(a, b);
            void Require(string key, string? expected = null)
            {
                if (Text(b, key) != (expected ?? Text(a, key))) throw new IOException("Media characteristic changed: " + key);
            }
            Require("codec_type");
            if (plan.Copies(i))
            {
                Require("codec_name");
                Require("extradata_hash");
            }
            if (i == Video)
            {
                Require("width", plan.Width.ToString(CultureInfo.InvariantCulture));
                Require("height", plan.Height.ToString(CultureInfo.InvariantCulture));
                if (!plan.Copies(i)) Require("codec_name", plan.VideoCodec);
                if (plan.FpsCap > 0 && output.Fps > plan.FpsCap + .1) throw new IOException("Frame rate exceeds the selected limit.");
                // AVI counts empty timing slots in nb_frames. FFmpeg's decoded
                // frame counts are compared independently for every container.
                if (Container != "avi" && output.Container != "avi" && plan.FpsCap == 0 &&
                    Number(a, "nb_frames") > 0 && Number(b, "nb_frames") > 0) Require("nb_frames");
                foreach (string key in new[] { "color_transfer", "color_primaries", "color_space", "side_data_list" })
                    if (a.TryGetProperty(key, out _)) Require(key);
            }
            if (i == Audio)
            {
                Require("sample_rate", plan.SampleRate.ToString(CultureInfo.InvariantCulture));
                Require("channels", plan.Channels.ToString(CultureInfo.InvariantCulture));
                if (!plan.Copies(i)) Require("codec_name", plan.AudioCodec);
            }
            var from = a.GetProperty("disposition"); var to = b.GetProperty("disposition");
            foreach (var item in from.EnumerateObject())
                if (item.Value.GetInt32() == 1 && Number(to, item.Name) != 1 && item.Name != "default")
                    throw new IOException("Stream disposition changed: " + item.Name);
        }
    }

    private static void VerifyTags(JsonElement original, JsonElement result)
    {
        if (!original.TryGetProperty("tags", out var tags)) return;
        foreach (var item in tags.EnumerateObject())
        {
            // Generated by the muxer or encoder. These describe the old representation.
            if (item.Name.ToLowerInvariant() is "encoder" or "duration" or "major_brand" or "minor_version" or
                "compatible_brands" or "vendor_id" or "handler_name" or "bps" or "number_of_frames" or "number_of_bytes" ||
                item.Name == "language" && item.Value.ToString() == "und") continue;
            if (!result.TryGetProperty("tags", out var updated) ||
                !updated.EnumerateObject().Any(p => p.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase) && p.Value.ToString() == item.Value.ToString()))
                throw new NotSupportedException("Cannot retain metadata in the chosen format: " + item.Name);
        }
    }
}
