# FileCompressor 1.0.1 third-party notices

Copyright © 2026 nevvaura. The MIT license in `FileCompressor-LICENSE.txt` covers the original application code, documentation, `App.svg` and generated icons. Each third-party component retains its own license.

Setup includes 7-Zip, the Microsoft runtimes described below, the Inno Setup engine and license notices. It obtains FFmpeg, FFprobe and qpdf separately from the upstream publishers or from verified local files. The published installers contain none of the FFmpeg or qpdf executables or libraries. FileCompressor runs the tools as separate programs on the local computer.

See `licenses` in the installation folder for the files referenced below. The inventory `payload.sha256.json` lists expected installed files, sizes and SHA-256 hashes, excluding itself and files generated during installation. The source repository records download URLs and hashes in `packaging/dependencies.json` and `scripts/build.ps1`. For more details see `docs/REDISTRIBUTION.md`.

## Separately acquired FFmpeg 9.1 and FFprobe

Copyright © 2000-2026 the FFmpeg developers and contributors. Both shared builds enable GPL and version 3 features and include FFmpeg, FFprobe, avcodec 63, avdevice 63, avfilter 12, avformat 63, avutil 61, swresample 7 and swscale 10. See `FFmpeg-GPLv3.txt` and the architecture-specific `FFmpeg-build.txt`.

- x64 uses [Gyan Doshi’s full shared build](https://www.gyan.dev/ffmpeg/builds/).
- ARM64 uses [tordona’s full shared build](https://github.com/tordona/ffmpeg-win-arm64/releases/tag/9.1).

Both identify [FFmpeg source revision 74e4393595](https://github.com/FFmpeg/FFmpeg/commit/74e4393595cf2b5857f0da925c4e0dd74ea306e5). Their external libraries and build processes differ. The FFmpeg source tree covers only part of each binary. Before distributing these builds, supply the corresponding source, patches, build scripts and applicable third-party notices for each, including the linked codecs. See [GPLv3 sections 1, 5 and 6](https://opensource.org/license/gpl-3-0) and [FFmpeg’s licensing notes](https://ffmpeg.org/legal.html).

## 7-Zip Extra 26.06

Copyright © 1999-2026 Igor Pavlov. [www.7-zip.org](https://www.7-zip.org/). Obtain the source from `licenses/7zip-26.06-source.tar.xz` in the installation folder or [download the matching source archive](https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.tar.xz). The native standalone `7za.exe` is installed unchanged as `tools/7zip/7z.exe`. The main license is LGPL 2.1 or later. Portions use BSD 2-clause and BSD 3-clause terms. See `7-Zip.txt` for the Zstandard and XXH64 attributions, `lgpl-2.1.txt` and the included `7zip-26.06-source.tar.xz`. The full 7z.dll and unRAR module are excluded.

## Separately acquired qpdf 12.4.4 and companion libraries

Copyright © 2005-2021 Jay Berkenbilt and © 2022-2026 Jay Berkenbilt and Manfred Holger. The [upstream Windows builds](https://github.com/qpdf/qpdf/releases/tag/v12.4.4) provide `qpdf.exe` and `qpdf30.dll` under Apache-2.0. See `qpdf.txt` and `Apache-2.0.txt`.

This software is based in part on the work of the Independent JPEG Group.

- Both builds include [static dependencies](https://github.com/qpdf/qpdf/blob/v12.4.4/README-windows.md). See `zlib.txt` for zlib, `openssl.txt` for OpenSSL (Apache-2.0), and `jpeg-readme.txt` and `libjpeg-turbo.txt` for libjpeg-turbo (IJG and modified BSD).
- x64 includes MSYS2 GCC 16.2.0-7 runtime libraries `libgcc_s_seh-1.dll` and `libstdc++-6.dll`. See the GPLv3 text in `FFmpeg-GPLv3.txt` and the [GCC Runtime Library Exception 3.1](https://gcc.gnu.org/onlinedocs/libstdc++/manual/license.html) in `GCC-Runtime-Exception.txt`. The exception is conditional on eligible compilation. `libwinpthread-1.dll` uses the MIT and BSD terms in `winpthreads.txt`.
- ARM64 includes Microsoft’s app-local `msvcp140.dll` and `vcruntime140.dll` 14.52.37029.0 under [Visual Studio redistribution terms](https://learn.microsoft.com/en-us/visualstudio/releases/2026/redistribution).

## Microsoft runtimes and setup

The self-contained .NET and Windows Desktop 10.0.16 runtimes use the MIT license. See [source revision 70751fc](https://github.com/dotnet/dotnet/tree/70751fcf866e05a69b085a8d9e233b5da81aef80), `dotnet-MIT.txt`, `WPF-MIT.txt`, `dotnet-ThirdPartyNotices.txt` and `WPF-ThirdPartyNotices.txt`. The native shell links the release Microsoft Visual C++ runtime statically. Microsoft components remain subject to the [applicable Visual Studio terms](https://visualstudio.microsoft.com/license-terms/).

[Inno Setup 6.7.3](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_3) is copyright © 1997-2026 Jordan Russell and © 2000-2026 Martijn Laan. Setup includes its installer engine. Retain the original copyright notices, website references and About information. See `InnoSetup.txt` and the [Inno Setup website](https://jrsoftware.org/).

[File Converter](https://github.com/Tichau/FileConverter/tree/5dce6c0980635e3a6ae8d8acff235bcc9b1441a4) was a design reference. Its GPL code, artwork and SharpShell components are excluded from the installers.
