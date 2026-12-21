#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    $env:RUNNER_ARCH -ne 'ARM64' -or !$env:RUNNER_TEMP -or !$IsWindows -or
    [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'Arm64' -or
    [Environment]::OSVersion.Version.Build -lt 22000 -or
    (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').InstallationType -ne 'Client') {
    throw 'Requires a disposable GitHub-hosted Windows 11 ARM64 runner.'
}
Set-Location (Split-Path $PSScriptRoot -Parent)
$state = 'HKCU:\Software\FileCompressor'
$clsid = '{637B0E2E-927C-488A-AAA7-CC1EC0905583}'
$com = "HKCU:\Software\Classes\CLSID\$clsid"
$verb = 'HKCU:\Software\Classes\*\shell\FileCompressor'
$uninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
$entry = "$uninstall\nevvaura.FileCompressor_is1"
$data = Join-Path $env:LOCALAPPDATA 'FileCompressor'
$settings = Join-Path $data 'settings.json'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'FileCompressor.lnk'
$app = Join-Path $env:RUNNER_TEMP 'FileCompressor test'
foreach ($path in $app, $data, $state, $com, $verb, $shortcut, "$env:LOCALAPPDATA\Programs\FileCompressor") {
    if (Test-Path -LiteralPath $path) { throw "Refusing to touch existing state at $path" }
}
if ((Test-Path -LiteralPath $uninstall) -and
    (Get-ChildItem -LiteralPath $uninstall | Where-Object PSChildName -Match '(^|\.)FileCompressor(_is1)?$')) {
    throw 'FileCompressor already has an uninstall entry.'
}

$stage = (Get-Content artifacts/staging/last-stage-arm64.txt -Raw).Trim()
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$setup = Join-Path $PWD "artifacts/installer/FileCompressor-$version-win-arm64-setup.exe"
$manifest = Get-Content packaging/dependencies.json -Raw | ConvertFrom-Json -AsHashtable
foreach ($tool in 'ffmpeg', 'qpdf') {
    $names = @($manifest.Keys | Where-Object { $_ -like "$tool-*" -and $manifest[$_].arch -eq 'arm64' })
    if ($names.Count -ne 1) { throw "Expected one ARM64 archive for $tool" }
    $source = Join-Path 'tools' $names[0]
    if ((Get-FileHash -LiteralPath $source).Hash -ne $manifest[$names[0]].sha256) { throw "Unexpected $source" }
    Copy-Item -LiteralPath $source -Destination (Split-Path $setup)
}

function Invoke-SetupStep([string]$File, [string]$Step, [string]$Options = '') {
    $log = Join-Path $env:RUNNER_TEMP "$Step.log"
    $arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /LOG="' + $log + '" ' + $Options
    $process = Start-Process -FilePath $File -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -or (Select-String -LiteralPath $log -Pattern 'FETCH_FFMPEG|FETCH_QPDF' -Quiet)) {
        Get-Content -LiteralPath $log -Tail 25
        throw "$Step failed or attempted a download. Exit code $($process.ExitCode)"
    }
}

$inventory = 'licenses/payload.sha256.json'
$files = Get-Content -LiteralPath "$stage/$inventory" -Raw | ConvertFrom-Json
foreach ($step in 'install', 'upgrade') {
    $options = if ($step -eq 'install') { '/LANG=russian /DIR="' + $app + '"' } else { '/LANG=english' }
    Invoke-SetupStep $setup $step $options
    $registered = Get-ItemProperty -LiteralPath $state
    if ($registered.InstallPath -ne $app -or $registered.Language -cne 'ru' -or
        (Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json).Language -cne 'ru' -or
        (Get-Item -LiteralPath "$com\InprocServer32").GetValue('') -ne "$app\FileCompressor.Shell.dll" -or
        (Get-ItemProperty -LiteralPath $verb).ExplorerCommandHandler -ne $clsid -or
        !(Test-Path -LiteralPath $entry) -or !(Test-Path -LiteralPath $shortcut)) {
        throw "Registration or language mismatch after $step"
    }
    if ((Get-FileHash -LiteralPath "$stage/$inventory").Hash -ne (Get-FileHash -LiteralPath "$app/$inventory").Hash) {
        throw 'Installed inventory differs from staging.'
    }
    $installed = @(Get-ChildItem -LiteralPath $app -File -Recurse -Force | Where-Object {
        $_.DirectoryName -ne $app -or $_.Name -notin 'unins000.exe', 'unins000.dat'
    })
    if ($installed.Count -ne $files.Count + 1) { throw 'Unexpected files in the installed payload.' }
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath (Join-Path $app $file.Path)).Hash -ne $file.SHA256) {
            throw "Installed hash mismatch for $($file.Path)"
        }
    }
    Write-Host "PASS $step, $($files.Count) installed files, HKCU registration and Russian preferences"
}
Invoke-SetupStep "$app\unins000.exe" 'uninstall'
foreach ($path in $app, $com, $verb, $entry, $shortcut) {
    if (Test-Path -LiteralPath $path) { throw "Uninstall left $path" }
}
if ((Get-ItemProperty -LiteralPath $state).InstallPath -or
    (Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json).Language -cne 'ru') {
    throw 'Uninstall left the installation path or lost the user language.'
}
Write-Host 'PASS uninstall and preference retention'
