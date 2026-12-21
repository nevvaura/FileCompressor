#Requires -Version 7.2
param(
    [ValidateSet('x64','arm64')][string]$Arch = 'x64',
    [string]$Stage,
    [string]$WindowsSdkBin = "$([Environment]::GetFolderPath('ProgramFilesX86'))/Windows Kits/10/bin/10.0.26100.0/$([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant())",
    [switch]$CrossCheck
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
if (!$Stage) { $Stage = (Get-Content "artifacts/staging/last-stage-$Arch.txt" -Raw).Trim() }
$stage = (Resolve-Path -LiteralPath $Stage).Path
$files = Get-Content -LiteralPath "$stage/licenses/payload.sha256.json" -Raw | ConvertFrom-Json
$all = @(Get-ChildItem -LiteralPath $stage -Recurse -File)
if ($files.Count + 1 -ne $all.Count -or ($all.Extension -contains '.pdb')) { throw 'Unexpected staged payload' }
$machine = @{x64 = 0x8664; arm64 = 0xaa64}[$Arch]
foreach ($file in $files) {
    $path = Join-Path $stage $file.Path
    if ((Get-Item -LiteralPath $path).Length -ne $file.Bytes -or (Get-FileHash -LiteralPath $path).Hash -ne $file.SHA256) {
        throw "Payload verification failed for $path"
    }
    if ($path -match '\.(exe|dll)$') {
        $pe = [IO.BinaryReader]::new([IO.File]::OpenRead($path))
        try {
            $pe.BaseStream.Position = 0x3c
            $pe.BaseStream.Position = $pe.ReadUInt32()
            if ($pe.ReadUInt32() -ne 0x4550 -or $pe.ReadUInt16() -ne $machine) {
                throw "Expected $Arch PE file at $path"
            }
        } finally { $pe.Dispose() }
    }
}
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$setup = "artifacts/installer/FileCompressor-$version-win-$Arch-setup.exe"
if ("$((Get-FileHash -LiteralPath $setup).Hash)  $(Split-Path $setup -Leaf)" -ne
    (Get-Content -LiteralPath "$setup.sha256" -Raw).Trim()) {
    throw 'Setup SHA-256 mismatch'
}
foreach ($script in 'Register.ps1','Unregister.ps1') {
    if (!(Test-Path -LiteralPath "$stage/integration/$script" -PathType Leaf)) {
        throw "Missing Explorer integration script: $script"
    }
}
# Inspect the resource in the final bundled apphost, including cross-built binaries.
$tempManifest = [IO.Path]::GetTempFileName()
try {
    & "$WindowsSdkBin/mt.exe" -nologo "-inputresource:$stage/FileCompressor.exe;#1" "-out:$tempManifest"
    if ($LASTEXITCODE) { throw 'Could not read the apphost manifest' }
    $assembly = ([xml](Get-Content -LiteralPath $tempManifest -Raw)).assembly
    if ($assembly.msix -or $assembly.trustInfo.security.requestedPrivileges.requestedExecutionLevel.level -ne 'asInvoker') {
        throw 'Expected an unpackaged application running as the user'
    }
} finally { Remove-Item -LiteralPath $tempManifest }
Write-Host "Verified $($files.Count) staged files, $Arch PE headers, classic Explorer scripts, apphost and installer checksum"
if ($CrossCheck) {
    & "$PSScriptRoot/test-shell.cmd" "$stage/FileCompressor.Shell.dll" $Arch --build-only
    if ($LASTEXITCODE) { throw 'Cross-build of native COM tests failed' }
    Write-Warning 'Static cross-check only. Native execution remains unverified.'
    return
}
& "$PSScriptRoot/test-shell.cmd" "$stage/FileCompressor.Shell.dll" $Arch
if ($LASTEXITCODE) { throw 'Native COM regression failed' }

# Keep test executables and generated inputs separate from the installer payload.
$run = Join-Path $PWD ('artifacts/tests/' + [guid]::NewGuid().ToString('N'))
$runtime = ([xml](Get-Content src/FileCompressor.App/Properties/PublishProfiles/Installer.pubxml -Raw)).Project.PropertyGroup.RuntimeFrameworkVersion
dotnet publish tests/FileCompressor.Tests --artifacts-path "$run/build" -c Release -r "win-$Arch" --self-contained "-p:PlatformTarget=$Arch" "-p:RuntimeFrameworkVersion=$runtime" -o "$run/bin"
if ($LASTEXITCODE) { throw 'Test build failed' }
Copy-Item -LiteralPath "$stage/tools" -Destination "$run/bin/tools" -Recurse
& "$run/bin/FileCompressor.Tests.exe" "$run/fixtures"
if ($LASTEXITCODE) { throw "Regression failed in $run" }
Write-Host "Report: $run/fixtures/test-results.json"

# Run the actual single-file GUI executable through its headless entry point too.
$sample = "$run/roundtrip.txt"
[IO.File]::WriteAllText($sample, ('A sample for the packaged CLI. ' * 4096))
$before = (Get-FileHash -LiteralPath $sample).Hash
& "$stage/FileCompressor.exe" --cli --input $sample --format 7z --lossless --report "$run/cli.json" | Out-Null
if ($LASTEXITCODE) { throw 'Packaged CLI failed' }
$result = Get-Content "$run/cli.json" -Raw | ConvertFrom-Json
if (!$result.Output -or (Get-Item -LiteralPath $result.Output).Length -ne $result.ActualBytes -or
    $result.ActualBytes -ge $result.OriginalBytes -or (Get-FileHash -LiteralPath $sample).Hash -ne $before) {
    throw 'Invalid packaged CLI result'
}
Write-Host "PASS packaged CLI $Arch"
