using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using FileCompressor.Core;

internal static class MediaTests
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        var engine = new CompressionEngine();
        string video = Path.Combine(root, "video.mp4"), wav = Path.Combine(root, "audio.wav");
        byte[] sourceHash = SHA256.HashData(File.ReadAllBytes(video));
        string brief = Path.Combine(root, "Клип 1.mp4");
        await ToolRunner.Run("ffmpeg", ["-nostdin", "-v", "error", "-i", video, "-t", "1.5", "-c", "copy", brief], default);
        async Task<JsonElement> Probe(string path) => JsonSerializer.Deserialize<JsonElement>(
            await ToolRunner.Run("ffprobe", ["-v", "error", "-show_streams", "-show_format", "-show_data_hash", "sha256", "-of", "json", path], default));
        async Task<string> Produce(CompressionRequest request)
        {
            var result = await engine.Compress(request);
            check(result.Output != null && result.ActualBytes < result.OriginalBytes,
                $"{Path.GetFileName(request.Input)} → {result.Format}, {result.Detail}, smaller output");
            return result.Output!;
        }

        var hevc = await Produce(new(brief, Format: "mkv", VideoCodec: "hevc", AudioCodec: "opus", Encoder: "software",
            Profile: ProcessingProfile.Fast, MaxHeight: 216, FrameRate: 15, VideoKbps: 160, AudioKbps: 48, Channels: 2));
        var tracks = (await Probe(hevc)).GetProperty("streams");
        check(tracks[0].GetProperty("codec_name").GetString() == "hevc" && tracks[0].GetProperty("height").GetInt32() == 216 &&
              tracks[0].GetProperty("avg_frame_rate").GetString() == "15/1" &&
              tracks[1].GetProperty("codec_name").GetString() == "opus" && tracks[1].GetProperty("channels").GetInt32() == 2,
              "HEVC/Opus codec, height, frame rate and channel controls");
        foreach (string format in new[] { "webm", "mov" })
        {
            var output = await Produce(new(brief, Format: format, Mode: CompressionMode.Quality, Quality: 55, MaxHeight: 144));
            string expected = format == "webm" ? "vp9" : "h264";
            check((await Probe(output)).GetProperty("streams")[0].GetProperty("codec_name").GetString() == expected,
                $"{format} quality mode uses {expected}");
        }
        foreach (string device in new[] { "h264_nvenc", "h264_amf", "h264_qsv" })
        {
            var r = await engine.Compress(new(brief, Reduction: 50, Encoder: device));
            check(r.Output != null && (r.Detail.Contains(device) || r.Detail.Contains("libx264")),
                $"Device request {device} validated via {r.Detail}");
        }
        foreach (string format in new[] { "aac", "m4a", "opus", "ogg" })
            await Produce(new(wav, Format: format, AudioKbps: 64));
        var sample = await Produce(new(wav, Format: "mp3", SampleRate: 32000, Channels: 2, AudioKbps: 64));
        var audio = (await Probe(sample)).GetProperty("streams")[0];
        check(audio.GetProperty("sample_rate").GetString() == "32000" && audio.GetProperty("channels").GetInt32() == 2 &&
              audio.GetProperty("bit_rate").GetString() == "64000", "MP3 rate, sample rate and channels");
        var flac = await Produce(new(wav, Format: "flac", Mode: CompressionMode.Lossless));
        Task<byte[]> Pcm(string path) => ToolRunner.HashOutput("ffmpeg",
            ["-nostdin", "-v", "error", "-i", path, "-f", "s32le", "pipe:1"], default);
        var originalPcm = await Pcm(wav);
        var actualPcm = await Pcm(flac);
        check(originalPcm.SequenceEqual(actualPcm), "24-bit PCM preserved in lossless FLAC");

        string subtitles = Path.Combine(root, "captions.srt"), multi = Path.Combine(root, "tracks.mkv");
        File.WriteAllText(subtitles, "1\n00:00:01,000 --> 00:00:04,500\nПривет, мир!\n");
        await ToolRunner.Run("ffmpeg", ["-nostdin", "-v", "error", "-i", video, "-i", subtitles, "-map", "0:v",
            "-map", "0:a", "-map", "0:a", "-map", "1:s", "-c", "copy", "-attach", subtitles, "-metadata:s:t:0",
            "mimetype=text/plain", "-metadata:s:a:1", "language=eng", "-metadata", "title=Проверка", multi], default);
        var outputMkv = await Produce(new(multi, Reduction: 50, Encoder: "software", MaxHeight: 240, FrameRate: 15));
        var before = (await Probe(multi)).GetProperty("streams");
        var after = await Probe(outputMkv);
        var streams = after.GetProperty("streams");
        check(streams.GetArrayLength() == 5 && streams[2].GetProperty("tags").GetProperty("language").GetString() == "eng" &&
              streams[3].GetProperty("codec_type").GetString() == "subtitle" &&
              streams[4].GetProperty("extradata_hash").GetString() == before[4].GetProperty("extradata_hash").GetString() &&
              after.GetProperty("format").GetProperty("tags").GetProperty("title").GetString() == "Проверка",
              "Secondary audio, subtitles, attachment hash and Unicode title retained");
        var remux = await engine.Compress(new(multi, Mode: CompressionMode.Lossless));
        check(remux.Detail.Contains("copy") && (remux.Status == "NoGain" ? remux.Output == null : remux.Status == "Lossless"),
            "Lossless remux checks packet hashes and withholds unchanged output");

        string corrupt = Path.Combine(root, "truncated.mp4");
        File.WriteAllBytes(corrupt, File.ReadAllBytes(video)[..1024]);
        var failures = await Batch.Run([new(corrupt), new(brief, Format: "mp4", VideoCodec: "vp9"),
            new(wav, Mode: CompressionMode.Lossless, SampleRate: 32000)]);
        check(failures.All(Batch.Failed) && !Directory.EnumerateFiles(root, "truncated.compressed*").Any(),
            "Corrupt media, invalid codec/container and lossless resampling fail without publication");
        check(sourceHash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(video))), "Media fixtures preserve original hash");
    }
}
