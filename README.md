# <img src="packaging/Assets/Logo.png" width="38" height="38" alt=""> FileCompressor

FileCompressor by **nevvaura** compresses images, video, audio and documents on Windows 11. Choose a target size, reduce a batch by a percentage or run a preset from File Explorer. Files stay on your PC.

**[GitHub Releases](https://github.com/nevvaura/FileCompressor/releases)**

## Installation

Choose **x64** for Intel or AMD PCs and **ARM64** for Windows on Arm. Check **Settings > System > About > System type** if you're unsure.

Run the installer and choose English or Russian. Setup installs for your Windows account and includes .NET. It downloads FFmpeg and qpdf from their publishers and verifies both downloads. For [offline installation](docs/REDISTRIBUTION.md), put the two matching archives beside the installer. Once installed, FileCompressor works offline.

The installers are unsigned. Windows may show a SmartScreen warning. You can check the SHA-256 hashes on the release page. Developer Mode is unnecessary.

## Compress files

1. Drop files or folders into FileCompressor. Choose **Reduce by** or **Target size**. A size can apply to each file or to the whole batch.
2. Select **Compress**. Compare the original, target and actual sizes. A file can end up smaller and still miss the target.
3. Select a result and choose **Show in folder**. By default, a file named <code>clip.mp4</code> becomes <code>clip.compressed.mp4</code> alongside the original. FileCompressor adds a number if that name is taken. It saves a result only when the file gets smaller.

In File Explorer, right-click one or more files and choose **Show more options > FileCompressor**. Presets start immediately. Choose **Custom size** to review the settings first. You can edit the presets and change the language in **Settings**.

## Supported formats

| Files | Formats |
| --- | --- |
| Still images | JPEG, PNG, BMP, TIFF, GIF, WebP, AVIF |
| Video | MP4, MOV, MKV, WebM, AVI |
| Audio | MP3, M4A, AAC, Ogg, Opus, FLAC, WAV |
| Documents and archives | PDF, Word, Excel, PowerPoint, OpenDocument, ZIP |

Image and media compression can reduce quality or change metadata. PDF image recompression is optional. FileCompressor skips unsupported inputs, including animated images and recognized signed documents. To preserve a file byte for byte, select **7z archive**. Each file gets its own archive.

## More information

[Command line](docs/CLI.md) · [Build and test](docs/PACKAGING.md) · [Changelog](CHANGELOG.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

FileCompressor is released under the [MIT license](LICENSE).
