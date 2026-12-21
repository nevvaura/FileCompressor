#Requires -Version 5.1
# Setup extracts this script, the manifests and standalone 7-Zip into its
# private temporary directory. Inno owns all writes to the install folder.
param(
    [Parameter(Mandatory)][string]$InstallPath,
    [Parameter(Mandatory)][string]$SourceDir,
    [Parameter(Mandatory)][ValidateSet('x64','arm64')][string]$Arch
)
$ErrorActionPreference = 'Stop'
# Use Windows PowerShell's inbox modules even when started from PowerShell 7.
$env:PSModulePath = Join-Path $PSHOME 'Modules'
$inputs = Get-Content -LiteralPath "$PSScriptRoot\dependencies.json" -Raw | ConvertFrom-Json
$payload = Get-Content -LiteralPath "$PSScriptRoot\payload.sha256.json" -Raw | ConvertFrom-Json
$sevenZip = Join-Path $PSScriptRoot '7z.exe'

function Test-ToolFiles([string]$Folder, $Files) {
    if (!$Files) { return $false }
    foreach ($file in $Files) {
        $path = Join-Path $Folder ([IO.Path]::GetFileName($file.Path))
        if (![IO.File]::Exists($path) -or (Get-Item -LiteralPath $path).Length -ne $file.Bytes -or
            (Get-FileHash -LiteralPath $path).Hash -ne $file.SHA256) { return $false }
    }
    return $true
}

if (!(Test-ToolFiles $PSScriptRoot ($payload | Where-Object Path -eq 'tools/7zip/7z.exe'))) {
    throw 'Unexpected 7-Zip executable.'
}

foreach ($tool in 'ffmpeg','qpdf') {
    $entry = @($inputs.PSObject.Properties | Where-Object {
        $_.Value.arch -eq $Arch -and $_.Name -like "$tool-*"
    })
    $files = @($payload | Where-Object Path -like "tools/$tool/*")
    if ($entry.Count -ne 1 -or !$files.Count) { throw "Missing setup inventory for $tool" }
    $folder = Join-Path $PSScriptRoot $tool
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    $installed = Join-Path $InstallPath "tools\$tool"
    if (Test-ToolFiles $installed $files) {
        # Same-version repairs and upgrades can proceed without the network.
        foreach ($file in $files) {
            $name = [IO.Path]::GetFileName($file.Path)
            [IO.File]::Copy("$installed\$name", "$folder\$name", $true)
        }
    } else {
        $spec = $entry[0].Value
        $archiveName = [IO.Path]::GetFileName(([uri]$spec.url).AbsolutePath)
        $archive = Join-Path $SourceDir $archiveName
        if (![IO.File]::Exists($archive)) { $archive = Join-Path $SourceDir $entry[0].Name }
        $download = ![IO.File]::Exists($archive)
        try {
            if ($download) {
                $archive = Join-Path $PSScriptRoot $archiveName
                Write-Output ('FETCH_' + $tool.ToUpperInvariant())
                # Windows inbox curl. Ignore user curlrc, require HTTPS for redirects too.
                & "$env:SystemRoot\System32\curl.exe" -q --fail --silent --show-error --location `
                    --proto '=https' --proto-redir '=https' --connect-timeout 20 --max-time 300 `
                    --retry 2 --retry-delay 2 --retry-max-time 300 --output $archive -- $spec.url
                if ($LASTEXITCODE) { throw "Download failed for $archiveName ($LASTEXITCODE)" }
            }
            # Hold a read lock across verification and extraction of a local archive.
            $stream = [IO.File]::OpenRead($archive)
            try {
                if ((Get-FileHash -InputStream $stream).Hash -ne $spec.sha256) {
                    throw "SHA-256 mismatch for $archiveName"
                }
                $base = [IO.Path]::GetFileNameWithoutExtension($archiveName)
                $paths = @($files | ForEach-Object { "$base\bin\$([IO.Path]::GetFileName($_.Path))" })
                & $sevenZip e -y "-o$folder" $archive @paths | Out-Null
                if ($LASTEXITCODE) { throw "Cannot extract $archiveName" }
            } finally {
                $stream.Dispose()
            }
        } finally {
            if ($download) { [IO.File]::Delete($archive) }
        }
    }
    if (@(Get-ChildItem -LiteralPath $folder -Force).Count -ne $files.Count -or
        !(Test-ToolFiles $folder $files)) {
        throw "Unexpected files or SHA-256 mismatch for $tool"
    }
}
