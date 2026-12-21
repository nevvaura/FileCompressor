#Requires -Version 7.2
# Optional x64-hosted compiler for a matching Visual Studio 18 build-tools install.
# The three payload hashes and URLs come from the Visual Studio 14.52.37029 catalog.
param([switch]$Download)
$ErrorActionPreference = 'Stop'
$installed = & "$([Environment]::GetFolderPath('ProgramFilesX86'))/Microsoft Visual Studio/Installer/vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$version = '14.52.37025'
if (!$installed -or !(Test-Path -LiteralPath "$installed/VC/Tools/MSVC/$version/include/vector")) {
    throw "The optional workspace cross compiler requires MSVC $version headers. On other versions install the matching ARM64 C++ tools in Visual Studio."
}
$destination = (New-Item "$PSScriptRoot/../tools/msvc-arm64" -ItemType Directory -Force).FullName
$pins = [ordered]@{
'Microsoft.VC.14.52.Tools.HostX64.TargetARM64.base.vsix'='d5e3a8e72d0498fe4c8cad6f6abf815ecb4d194a7f776af395ecef8c4781db00'
'Microsoft.VC.14.52.Tools.HostX64.TargetARM64.Res.base.enu.vsix'='36ad75c9b43a27021e17231eea586958aa79907d72c36819d467404499779b08'
'Microsoft.VC.14.52.CRT.ARM64.Desktop.base.vsix'='54c0cfbe40939e96b7c82d0671608e04b431e3cc5e9d0bd778b8640f598ade0c'
}
foreach ($name in $pins.Keys) {
  $path = Join-Path $destination $name
  $hash = $pins[$name]
  $url = "https://download.visualstudio.microsoft.com/download/pr/aad09a18-fd5d-45d3-91e5-9fc87e932d9f/$hash/$name"
  if (!(Test-Path -LiteralPath $path)) {
      if (!$Download) { throw "Missing $name. Pass -Download to fetch it from Microsoft." }
      $temp = $path + '.' + [guid]::NewGuid().ToString('N')
      try {
          Invoke-WebRequest -Uri $url -OutFile $temp -TimeoutSec 240
          if ((Get-FileHash -LiteralPath $temp).Hash -ne $hash) { throw "Invalid download $name" }
          [IO.File]::Move($temp, $path)
      } finally {
          if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
      }
  }
  if ((Get-FileHash -LiteralPath $path).Hash -ne $hash) {throw "MSVC SHA-256 mismatch on $name"}
  Write-Output "Verified $name"
}
$prefix = "Contents/VC/Tools/MSVC/$version/"
foreach ($name in $pins.Keys) {
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $destination $name))
    try {
        foreach ($entry in $zip.Entries) {
            if (!$entry.FullName.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { continue }
            $relative = $entry.FullName.Substring($prefix.Length)
            if ($relative -notmatch '^(bin/Hostx64/arm64/(1033/)?[^/\\:]+\.(exe|dll)|lib/arm64/[^/\\:]+\.lib)$') { continue }
            $out = Join-Path "$destination/$version" $relative
            [IO.Directory]::CreateDirectory((Split-Path $out)) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $out, $true)
        }
    } finally { $zip.Dispose() }
}
Write-Host "ARM64 cross tools prepared in $destination/$version"
