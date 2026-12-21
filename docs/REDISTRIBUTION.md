# Redistribution and dependency sources for FileCompressor 1.0.0

Copyright © 2026 nevvaura. The [MIT license](../LICENSE) covers the original FileCompressor code, documentation, [App.svg](../packaging/Assets/App.svg) and generated application icons. Upstream terms apply separately to all third-party components. FileCompressor invokes external tools as independent local programs through command-line and file interfaces.

## What each installer contains

Both architectures include the application, native shell extension, self-contained .NET and WPF runtime, 7-Zip standalone with source, the Inno Setup engine and notices. The [Inno script](../packaging/FileCompressor.iss) uses external file entries for the FFmpeg and qpdf tools. Their archives, executables and DLLs are excluded from the published installers and repository.

[Setup](../packaging/InstallTools.ps1) reuses matching installed tools when available. Otherwise it reads an archive beside the installer or downloads it from its publisher over HTTPS. It verifies the archive SHA-256 before extraction and verifies every selected file against the inventory before installation. A mismatched local archive fails verification. Setup does not silently substitute a different release. File processing after installation works offline.

For offline installation, place both unmodified downloads from the appropriate row next to the installer. The checksums are in [dependencies.json](../packaging/dependencies.json).

| Windows 11 | FFmpeg and FFprobe | qpdf |
| --- | --- | --- |
| x64 | [ffmpeg-9.1-full_build-shared.7z](https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-full_build-shared.7z) | [qpdf-12.4.4-mingw64.zip](https://github.com/qpdf/qpdf/releases/download/v12.4.4/qpdf-12.4.4-mingw64.zip) |
| ARM64 | [ffmpeg-9.1-full-shared-win-arm64.7z](https://github.com/tordona/ffmpeg-win-arm64/releases/download/9.1/ffmpeg-9.1-full-shared-win-arm64.7z) | [qpdf-12.4.4-msvc-arm64.zip](https://github.com/qpdf/qpdf/releases/download/v12.4.4/qpdf-12.4.4-msvc-arm64.zip) |

The following notes distinguish the files included in setup from the files acquired separately. Copying the installed folder or mirroring upstream archives involves additional redistribution obligations.

## Components included in setup

- **7-Zip Extra 26.06.** Each setup carries the matching [official source tarball](https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.tar.xz) as `licenses/7zip-26.06-source.tar.xz`, the [7-Zip website](https://www.7-zip.org/) reference in the notices, LGPL 2.1 text and the standalone executable’s original LGPL and BSD notices, including Zstandard and XXH64. Update the source and notices together when changing the executable.
- **.NET and WPF 10.0.16.** The six restored runtime, desktop and app-host NuGet archives matched the pinned hashes. All six package manifests name [revision 70751fc](https://github.com/dotnet/dotnet/tree/70751fcf866e05a69b085a8d9e233b5da81aef80). The two MIT texts and both third-party notice files are included.
- **Visual C++ runtime.** The [shell build](../scripts/build-shell.cmd) uses `/MT` to link the release CRT into the shell DLL. Compiler files, standalone MSVC libraries and debug runtimes are excluded. Use a licensed Visual Studio toolchain. [Visual Studio Community 2026](https://visualstudio.microsoft.com/license-terms/vs2026-ga-community/) covers individual developers working on their own applications and provides for organizational development of applications released under OSI-approved licenses such as [MIT](https://opensource.org/license/mit). [Build Tools](https://visualstudio.microsoft.com/license-terms/vs2026-ga-diagnostic-buildtools/) supplements a qualifying Visual Studio license. Its separate open-source dependency exception is limited to qualifying third-party dependencies. For distribution, follow the applicable edition's Distributable Code terms and [Microsoft's list](https://learn.microsoft.com/en-us/visualstudio/releases/2026/redistribution).
- **Inno Setup 6.7.3.** The [license](https://jrsoftware.org/files/is/license.txt) permits binary redistribution with the original copyright and website references. The compiler stays on the build machine. Keep the installer’s original About information and installed license text.
