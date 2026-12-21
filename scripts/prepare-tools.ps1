#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('x64','arm64')][string]$Arch = 'x64',
    [switch]$Download,
    [string]$Destination,
    [string]$SevenZip = "$env:ProgramFiles/7-Zip/7z.exe"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$cache = Join-Path $root 'tools'
$inputs = Get-Content -LiteralPath "$root/packaging/dependencies.json" -Raw | ConvertFrom-Json -AsHashtable
foreach ($key in @($inputs.Keys)) {
    if ($inputs[$key].arch -and $inputs[$key].arch -ne $Arch) { $inputs.Remove($key) }
}
New-Item "$cache/release-notices" -ItemType Directory -Force | Out-Null

# Only build preparation goes online, and only when explicitly requested.
foreach ($path in $inputs.Keys) {
    $inputFile = Join-Path $cache $path
    $spec = $inputs[$path]
    if (!(Test-Path -LiteralPath $inputFile -PathType Leaf)) {
        if (!$Download) { throw "Missing $path. Run scripts/prepare-tools.ps1 -Download." }
        $temp = $inputFile + '.' + [guid]::NewGuid().ToString('N')
        try {
            Write-Host "Fetching $path"
            Invoke-WebRequest $spec.url -OutFile $temp -TimeoutSec 300 -MaximumRetryCount 2 -RetryIntervalSec 2
            if ((Get-FileHash -LiteralPath $temp).Hash -ne $spec.sha256) { throw "Unexpected download hash for $path" }
            [IO.File]::Move($temp, $inputFile)
        } finally {
            if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
        }
    } elseif ((Get-FileHash -LiteralPath $inputFile).Hash -ne $spec.sha256) {
        throw "Unexpected SHA-256 for $path. Review the cached file before replacing it."
    }
}
Write-Host "Verified $($inputs.Count) pinned downloads"
if (!$Destination) { return }
if (!(Test-Path -LiteralPath $SevenZip -PathType Leaf)) { throw 'Install 7-Zip or specify -SevenZip.' }
$licenses = New-Item -Path "$Destination/licenses" -ItemType Directory
foreach ($tool in 'ffmpeg','qpdf','7zip') {
    New-Item -Path "$Destination/tools/$tool" -ItemType Directory | Out-Null
}

function Expand-VerifiedFiles([string]$Archive, [string]$Folder, [string[]]$Files) {
    $Paths = @($Files.Replace('/', '\'))
    & $SevenZip e -y "-o$Folder" "$cache/$Archive" @Paths | Out-Null
    if ($LASTEXITCODE) { throw "Failed to extract $Archive" }
    foreach ($file in $Paths) {
        if (!(Test-Path -LiteralPath (Join-Path $Folder (Split-Path $file -Leaf)) -PathType Leaf)) {
            throw "Missing file in $Archive - $file"
        }
    }
}

$ffmpegArchive = @($inputs.Keys | Where-Object { $_ -like 'ffmpeg-*' })[0]
$qpdfArchive = @($inputs.Keys | Where-Object { $_ -like 'qpdf-*' })[0]
$ffmpeg = [IO.Path]::GetFileNameWithoutExtension($inputs[$ffmpegArchive].url)
$qpdf = [IO.Path]::GetFileNameWithoutExtension($qpdfArchive)
$ffmpegFiles = @('ffmpeg.exe', 'ffprobe.exe', 'avcodec-63.dll', 'avdevice-63.dll', 'avfilter-12.dll',
    'avformat-63.dll', 'avutil-61.dll', 'swresample-7.dll', 'swscale-10.dll')
Expand-VerifiedFiles $ffmpegArchive "$Destination/tools/ffmpeg" ($ffmpegFiles | ForEach-Object { "$ffmpeg/bin/$_" })
Expand-VerifiedFiles $ffmpegArchive $licenses.FullName @("$ffmpeg/LICENSE", "$ffmpeg/README.txt")
Rename-Item -LiteralPath "$licenses/LICENSE" -NewName 'FFmpeg-GPLv3.txt'
Rename-Item -LiteralPath "$licenses/README.txt" -NewName 'FFmpeg-build.txt'

$qpdfFiles = @('qpdf.exe', 'qpdf30.dll')
if ($Arch -eq 'arm64') {
    $qpdfFiles += @('msvcp140.dll', 'vcruntime140.dll')
} else {
    $qpdfFiles += @('libstdc++-6.dll', 'libwinpthread-1.dll', 'libgcc_s_seh-1.dll')
}
Expand-VerifiedFiles $qpdfArchive "$Destination/tools/qpdf" ($qpdfFiles | ForEach-Object { "$qpdf/bin/$_" })
Expand-VerifiedFiles $qpdfArchive $licenses.FullName @("$qpdf/share/doc/qpdf/manual-html/_sources/license.rst.txt")
Rename-Item -LiteralPath "$licenses/license.rst.txt" -NewName 'qpdf.txt'

Expand-VerifiedFiles '7zip-extra.7z' "$Destination/tools/7zip" @("$Arch/7za.exe")
Rename-Item -LiteralPath "$Destination/tools/7zip/7za.exe" -NewName '7z.exe'
Expand-VerifiedFiles '7zip-extra.7z' $licenses.FullName @('License.txt')
Rename-Item -LiteralPath "$licenses/License.txt" -NewName '7-Zip.txt'
Copy-Item -LiteralPath "$cache/7zip-source.tar.xz" -Destination "$licenses/7zip-26.06-source.tar.xz"
foreach ($path in $inputs.Keys) {
    if ($path.StartsWith('release-notices/')) { Copy-Item -LiteralPath "$cache/$path" -Destination $licenses.FullName }
}
Rename-Item -LiteralPath "$licenses/qpdf-copyright.txt" -NewName 'Apache-2.0.txt'
