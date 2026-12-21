# <img src="packaging/Assets/Logo.png" width="38" height="38" alt=""> FileCompressor

FileCompressor by **nevvaura** compresses images, video, audio and documents on Windows 11. Choose a target size, reduce a batch by a percentage or run a preset from File Explorer. Files stay on your PC.

**Download for Windows 11** &nbsp; [x64 installer](https://github.com/nevvaura/FileCompressor/releases/download/v1.0.1/FileCompressor-1.0.1-win-x64-setup.exe) &nbsp; [ARM64 installer](https://github.com/nevvaura/FileCompressor/releases/download/v1.0.1/FileCompressor-1.0.1-win-arm64-setup.exe) &nbsp; [Release notes and checksums](https://github.com/nevvaura/FileCompressor/releases/tag/v1.0.1)

![FileCompressor in dark mode showing the original, target and actual sizes of six compressed files](docs/images/results-dark.jpeg)

## Installation

Choose **x64** for Intel or AMD PCs and **ARM64** for Windows on Arm. Check **Settings > System > About > System type** if you're unsure.

Run the installer and select a folder. Setup and FileCompressor follow the Windows display language and theme by default. Russian and English are supported, with English used for other languages. You can change the app language and appearance in **Settings**.

Setup includes .NET and automatically downloads and verifies FFmpeg and qpdf. FileCompressor works offline after installation. For PCs without internet access, see [offline setup](docs/REDISTRIBUTION.md).

The installers are unsigned. Windows may show a SmartScreen warning. Compare the SHA-256 hash of your installer with [SHA256SUMS.txt](https://github.com/nevvaura/FileCompressor/releases/download/v1.0.1/SHA256SUMS.txt). The classic Explorer menu works without Developer Mode.

## Compress files

1. Drop files or folders into FileCompressor. Choose **Reduce by** or **Target size**. A size can apply to each file or to the whole batch.
2. Select **Compress**. Compare the original, target and actual sizes. A file can end up smaller and still miss the target.
3. Select a result and choose **Show in folder**. By default, a file named `clip.mp4` becomes `clip.compressed.mp4` alongside the original. FileCompressor adds a number if that name is taken. It saves a result only when the file gets smaller.

In File Explorer, right-click one or more files and choose **Show more options > FileCompressor**. If the classic menu opens directly, choose **FileCompressor**. Presets start immediately. Choose **Custom size** to review the settings first. You can edit the presets in **Settings**.

<p>
  <a href="docs/images/target-light.jpeg"><img src="docs/images/target-light.jpeg" width="61%" alt="Five files sharing a combined 5 MB budget in light mode"></a>
  <a href="docs/images/explorer.jpeg"><img src="docs/images/explorer.jpeg" width="35%" alt="FileCompressor presets in the classic Explorer menu"></a>
</p>

## Supported formats

| Files | Formats |
| --- | --- |
| Still images | JPEG, PNG, BMP, TIFF, GIF, WebP, AVIF |
| Video | MP4, MOV, MKV, WebM, AVI |
| Audio | MP3, M4A, AAC, Ogg, Opus, FLAC, WAV |
| Documents and archives | PDF, DOCX, XLSX, PPTX, DOCM, XLSM, PPTM, ODT, ODS, ODP, ZIP |

Image and media compression can reduce quality or change metadata. PDF image recompression is optional. FileCompressor skips unsupported inputs, including animated images and recognized signed documents. To preserve a file byte for byte, select **7z archive**. Each file gets its own archive.

## Development

[Command line](docs/CLI.md) · [Build and test](docs/PACKAGING.md) · [Windows CI](https://github.com/nevvaura/FileCompressor/actions/workflows/windows.yml) · [Changelog](CHANGELOG.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

FileCompressor is released under the [MIT license](LICENSE).
