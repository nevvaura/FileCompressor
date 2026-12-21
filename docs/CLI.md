# Command line

Wait for the process to exit and check that the JSON report is complete. Use a fresh report path. The CLI refuses to overwrite an existing report. One input yields one JSON object. Multiple inputs yield an ordered array. A file error returns exit code 1. Inspect `Status`, `Output` and `TargetMet` separately. Quality, lossless and maximum modes have no numeric target.

```powershell
Start-Process ./FileCompressor.exe -Wait -ArgumentList '--cli --input photo.jpg --percent 50 --report photo.json'
Start-Process ./FileCompressor.exe -Wait -ArgumentList '--cli --input a.mp4 --input b.mp4 --target 10485760 --combined --profile Balanced --report batch.json'
Start-Process ./FileCompressor.exe -Wait -ArgumentList '--cli --input data.csv --format 7z --lossless --report archive.json'
```

Use one of `--percent N`, `--target BYTES`, `--quality N`, `--maximum` or `--lossless`. Profiles are Fast, Balanced and BestQuality. Device values are auto, software, h264_nvenc, h264_amf and h264_qsv. The selected device also applies to compatible HEVC work. Other options include `--output` for an existing directory, `--suffix`, `--format`, `--height`, `--fps`, `--video-codec`, `--audio-codec`, `--video-kbps`, `--audio-kbps`, `--sample-rate`, `--channels`, `--archive-level` and `--optimize-images` for PDF.
