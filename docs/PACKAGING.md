# Build and test on Windows

Use PowerShell 7.2 or later, .NET SDK 10.0.302, Visual Studio with C++ desktop tools for the target, Windows SDK 10.0.26100.0 and 7-Zip. For an ARM64 cross-build, install the matching ARM64 C++ tools. With MSVC 14.52.37025 on x64, you can also run [prepare-msvc-arm64.ps1](../scripts/prepare-msvc-arm64.ps1) with the -Download option.

Run the following from the repository root.

```powershell
$arch = 'x64'  # or 'arm64'
./scripts/prepare-tools.ps1 -Arch $arch -Download
```

This downloads the [pinned dependencies](../packaging/dependencies.json) to the local tools directory and checks SHA-256 hashes. Install the verified Inno Setup 6.7.3 compiler from tools/inno-6.7.3.exe into tools/InnoSetup. To use other locations, pass -InnoCompiler and -SevenZip with full paths to ISCC.exe and 7z.exe.

```powershell
./scripts/build.ps1 -Arch $arch
./scripts/verify.ps1 -Arch $arch
```

The build creates a self-contained WPF application, a native Explorer command and an unsigned Inno Setup installer. The installer and its SHA-256 file appear in artifacts/installer. Only distribute the installer. The staging directory includes local copies of [separately acquired tools](REDISTRIBUTION.md).

Verification checks file hashes, PE architectures and the app manifest. On the target architecture it also runs native COM tests, compression tests and the packaged CLI. To check an ARM64 build on x64, run the verification script with -Arch arm64 -CrossCheck. This compiles the native tests without running ARM64 code.

The [Windows workflow](../.github/workflows/windows.yml) builds both targets. Windows Server is used only for headless x64 tests. Test the actual classic menu in Windows 11 Explorer separately.

## Installation and updates

The installer registers a per-user IExplorerCommand under the file class in HKCU. Windows 11 exposes it through Show more options. [External-location packages](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/grant-identity-to-nonpackaged-apps) require a signed identity for distribution. This build uses no package identity.

Close the app and finish command-line jobs before an update or removal. Run Setup again to update the installed folder. Uninstall through Windows Settings. Preferences, the latest report and compressed files are preserved.
