#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('x64','arm64')][string]$Arch = 'x64',
    [string]$InnoCompiler = "$PSScriptRoot/../tools/InnoSetup/ISCC.exe",
    [string]$SevenZip = "$env:ProgramFiles/7-Zip/7z.exe",
    [switch]$SkipInstaller
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$Arch = $Arch.ToLowerInvariant()
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid application version' }

if (!$SkipInstaller) {
    # Keep the encoding unambiguous for both Inno and Windows editors.
    $source = [Text.UTF8Encoding]::new($false, $true).GetString([IO.File]::ReadAllBytes("$PWD/packaging/FileCompressor.iss"))
    if ($source[0] -ne [char]0xFEFF) { throw 'Save FileCompressor.iss as UTF-8 with BOM.' }
    # UTF-8 read as Windows-1251 produces repeated U+0420/U+0421 pairs
    # in Russian words and Cyrillic characters in English ellipses.
    if ($source -cmatch '(?m)(?:[\u0420\u0421][^\x00-\x7F]){3}|^english\..*\p{IsCyrillic}|\uFFFD') {
        throw 'Corrupt installer translations in FileCompressor.iss. Check the Russian and English messages.'
    }
}

# A fresh folder prevents stale tools and unrelated files entering the installer.
$stage = Join-Path $PWD ('artifacts/staging/' + [guid]::NewGuid().ToString('N'))
$release = Join-Path $PWD 'artifacts/installer'
New-Item $stage, $release -ItemType Directory -Force | Out-Null
Write-Host "Payload: $stage"
$build = Join-Path $PWD "artifacts/build/$Arch"
New-Item $build -ItemType Directory -Force | Out-Null
dotnet publish src/FileCompressor.App --artifacts-path $build -c Release -r "win-$Arch" "-p:PlatformTarget=$Arch" -p:PublishProfile=Installer -p:DebugType=None -p:DebugSymbols=false -o $stage
if ($LASTEXITCODE) { throw 'Application publish failed' }
if (@(Get-ChildItem $stage -Force).Count -ne 1 -or !(Test-Path "$stage/FileCompressor.exe" -PathType Leaf)) {
    throw 'The WPF publish output is expected to contain only FileCompressor.exe.'
}
& "$PSScriptRoot/build-shell.cmd" $Arch
if ($LASTEXITCODE) { throw 'Shell build failed' }
Copy-Item "artifacts/native/$Arch/FileCompressor.Shell.dll" $stage
& "$PSScriptRoot/prepare-tools.ps1" -Arch $Arch -Destination $stage -SevenZip $SevenZip

# Check the hashes of the actual NuGet runtime archives and take the upstream
# notices from the restored copies used for this build.
$assets = Get-Content "$build/obj/FileCompressor.App/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
$runtime = ([xml](Get-Content src/FileCompressor.App/Properties/PublishProfiles/Installer.pubxml -Raw)).Project.PropertyGroup.RuntimeFrameworkVersion
$runtimeHashes = @{
    x64 = @{
    'microsoft.netcore.app.host.win-x64' = 'D62E00BBC67DCF36519F938FC36CDA246DA8DB8C06AC9DF98F31BAC9B3206555'
    'microsoft.netcore.app.runtime.win-x64' = 'E5ECD16B22CC7E7268A7974845E343F893749E17D60A0C5AF3913401C534BCFC'
    'microsoft.windowsdesktop.app.runtime.win-x64' = '78F2004AA778CD044CDCB0250B4D389FF12C5263EB3BE856DD2DB9991BD4ECB2'
    }
    arm64 = @{
    'microsoft.netcore.app.host.win-arm64' = 'DA24CD8CB5C520621D65B97AA91EA2AC7CC25B36A39B88B0B3375C4E52CA9F51'
    'microsoft.netcore.app.runtime.win-arm64' = '22B55EC8111F30081720602990045F55504DA460C1447CFC905D34D1D65B0620'
    'microsoft.windowsdesktop.app.runtime.win-arm64' = '6772881263ADA4AA10E30E0E5C1495DCA579806B32D3BCD329419E1494895B38'
    }
}[$Arch]
foreach ($name in $runtimeHashes.Keys) {
    $folder = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ "$name/$runtime" } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$folder -or (Get-FileHash -LiteralPath "$folder/$name.$runtime.nupkg").Hash -ne $runtimeHashes[$name]) {
        throw "Unexpected runtime archive for $name $runtime. Review the package and its notices."
    }
    if ($name -eq "microsoft.netcore.app.runtime.win-$Arch") {
        Copy-Item "$folder/LICENSE.TXT" "$stage/licenses/dotnet-MIT.txt"
        Copy-Item "$folder/THIRD-PARTY-NOTICES.TXT" "$stage/licenses/dotnet-ThirdPartyNotices.txt"
    }
    if ($name -eq "microsoft.windowsdesktop.app.runtime.win-$Arch") {
        Copy-Item "$folder/LICENSE" "$stage/licenses/WPF-MIT.txt"
    }
}
Copy-Item THIRD_PARTY_NOTICES.md "$stage/licenses"
Copy-Item LICENSE "$stage/licenses/FileCompressor-LICENSE.txt"
if (!$SkipInstaller) {
    if (!(Test-Path -LiteralPath $InnoCompiler) -or (Get-FileHash -LiteralPath $InnoCompiler).Hash -ne
        '0A8757031B33777E4C9CBFFEE40F11A5062B36D25CBE144C1DB73B6102B80AD7') {
        throw 'Use the pinned Inno Setup 6.7.3 compiler from the vendor archive with -InnoCompiler.'
    }
    Copy-Item -LiteralPath (Join-Path (Split-Path $InnoCompiler) 'License.txt') -Destination "$stage/licenses/InnoSetup.txt"
}
New-Item "$stage/integration" -ItemType Directory | Out-Null
Copy-Item packaging/Register.ps1, packaging/Unregister.ps1 "$stage/integration"
$inventory = Get-ChildItem $stage -Recurse -File | Sort-Object FullName | ForEach-Object {
    [ordered]@{
        Path = [IO.Path]::GetRelativePath($stage, $_.FullName).Replace('\', '/')
        Bytes = $_.Length
        SHA256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    }
}
ConvertTo-Json -InputObject @($inventory) | Set-Content "$stage/licenses/payload.sha256.json" -Encoding utf8

if (!$SkipInstaller) {
    $buildOutput = "$stage-setup"
    # The compiler cannot measure external entries prepared at install time.
    $externalBytes = 0L
    foreach ($item in $inventory) {
        if ($item.Path -match '^tools/(ffmpeg|qpdf)/') { $externalBytes += $item.Bytes }
    }
    if (!$externalBytes) { throw 'Missing external tool sizes' }
    $options = @("/DPayloadDir=$stage", "/DExternalBytes=$externalBytes", "/DProductVersion=$version", "/DTargetArch=$Arch", "/O$buildOutput")
    & $InnoCompiler @options 'packaging/FileCompressor.iss'
    if ($LASTEXITCODE) { throw 'Inno Setup build failed' }
    $filename = "FileCompressor-$version-win-$Arch-setup.exe"
    $installer = Join-Path $buildOutput $filename
    $hash = (Get-FileHash -LiteralPath $installer).Hash.ToLowerInvariant()
    [IO.File]::Move($installer, (Join-Path $release $filename), $true)
    "$hash  $filename" | Set-Content "$release/$filename.sha256" -Encoding ascii
    Write-Host "$hash  $filename"
    Remove-Item -LiteralPath $buildOutput
}
Set-Content "artifacts/staging/last-stage-$Arch.txt" $stage -Encoding utf8
