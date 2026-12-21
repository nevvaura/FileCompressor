param([Parameter(Mandatory)][string]$InstallPath)
$ErrorActionPreference = 'Stop'
$env:PSModulePath = Join-Path $PSHOME 'Modules'
$root = [IO.Path]::GetFullPath($InstallPath)
$files = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'LegacyPayload.sha256.json') -Raw | ConvertFrom-Json
$payload = Get-Content -LiteralPath (Join-Path $root 'licenses/payload.sha256.json') -Raw | ConvertFrom-Json
$installedPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in $payload) { [void]$installedPaths.Add($item.Path) }
$folders = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

foreach ($item in $files) {
    if ($installedPaths.Contains($item.Path)) { continue }
    $file = [IO.Path]::GetFullPath((Join-Path $root $item.Path))
    if (!$file.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Invalid legacy inventory path'
    }
    $folder = Split-Path $file
    $safe = $true
    for ($parent = $folder; $parent -ne $root; $parent = Split-Path $parent) {
        $entry = Get-Item -LiteralPath $parent -ErrorAction SilentlyContinue
        if (!$entry -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            $safe = $false
            break
        }
    }
    if (!$safe) { continue }
    $entry = Get-Item -LiteralPath $file -ErrorAction SilentlyContinue
    if (!$entry -or $entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -eq $item.SHA256) {
        try {
            Remove-Item -LiteralPath $file -ErrorAction Stop
            if ($folder -ne $root) { [void]$folders.Add($folder) }
        } catch {
            Write-Warning "Could not remove legacy file: $($item.Path)"
        }
    }
}
foreach ($folder in ($folders | Sort-Object Length -Descending)) {
    if (!(Get-ChildItem -LiteralPath $folder -Force | Select-Object -First 1)) {
        Remove-Item -LiteralPath $folder
    }
}
$oldIdentity = Join-Path $root 'identity'
$oldMetadata = Join-Path $oldIdentity 'microsoft.system.package.metadata'
foreach ($dir in $oldMetadata, $oldIdentity) {
    $item = Get-Item -LiteralPath $dir -ErrorAction SilentlyContinue
    if ($item -and $item.PSIsContainer -and !($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        !(Get-ChildItem -LiteralPath $dir -Force | Select-Object -First 1)) {
        Remove-Item -LiteralPath $dir -Force -ErrorAction Continue
    }
}
