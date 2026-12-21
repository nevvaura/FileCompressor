param(
    [Parameter(Mandatory)][string]$InstallPath,
    [ValidateSet('en','ru')][string]$InitialLanguage
)
$ErrorActionPreference = 'Stop'
$env:PSModulePath = Join-Path $PSHOME 'Modules'

$root = [IO.Path]::GetFullPath($InstallPath)
$clsid = '{637B0E2E-927C-488A-AAA7-CC1EC0905583}'
$comKey = "Software\Classes\CLSID\$clsid\InprocServer32"
$verbPath = 'Software\Classes\*\shell\FileCompressor'
$stateKey = 'HKCU:\Software\FileCompressor'
$state = Get-ItemProperty -LiteralPath $stateKey -ErrorAction SilentlyContinue
if ($state.InstallPath -and $state.InstallPath -ne $root) { throw 'A different installation owns the Explorer integration.' }
$shell = Join-Path $root 'FileCompressor.Shell.dll'
if (!(Test-Path -LiteralPath $shell -PathType Leaf)) { throw 'Missing Explorer command DLL.' }
$os = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
if ([int]$os.CurrentBuildNumber -lt 22000 -or $os.InstallationType -ne 'Client') {
    throw 'Explorer integration requires Windows 11.'
}
$hkcu = [Microsoft.Win32.Registry]::CurrentUser
$existingCom = $hkcu.OpenSubKey($comKey)
if ($existingCom) {
    try {
        if ($existingCom.GetValue('') -ne $shell) { throw 'Another application owns the Explorer COM class.' }
    } finally { $existingCom.Dispose() }
}
$verb = $hkcu.OpenSubKey($verbPath)
if ($verb) {
    try {
        if ($verb.GetValue('ExplorerCommandHandler') -ne $clsid -or $state.InstallPath -ne $root) {
            throw 'Another application owns the FileCompressor menu command.'
        }
    } finally { $verb.Dispose() }
}

# Older developer builds used a loose package. A fresh install never needs AppX.
$userData = Join-Path $env:LOCALAPPDATA 'FileCompressor'
$legacyPaths = (Join-Path $root 'integration\identity'), (Join-Path $root 'identity')
if ($state.InstallPath -eq $root -and ($state.PackageFamilyName -or $state.IdentityHash -or
    ($legacyPaths | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'AppxManifest.xml') }))) {
    $packages = @(Get-AppxPackage -Name '*.FileCompressor' | Where-Object {
        $_.IsDevelopmentMode -and $_.InstallLocation -in $legacyPaths -and
        $_.Publisher -in 'CN=nevvaura', 'CN=FileCompressor'
    })
    if ($packages.Count -gt 1 -or ($packages.Count -and $state.PackageFamilyName -and
        $packages[0].PackageFamilyName -ne $state.PackageFamilyName)) {
        throw 'Cannot confirm ownership of the previous FileCompressor package.'
    }
    if ($packages.Count) {
        $family = $packages[0].PackageFamilyName
        $cache = Join-Path $env:LOCALAPPDATA "Packages\$family\LocalCache\Local\FileCompressor"
        foreach ($name in 'settings.json', 'last-results.json') {
            $old = Join-Path $cache $name
            $new = Join-Path $userData $name
            if ((Test-Path -LiteralPath $old -PathType Leaf) -and !(Test-Path -LiteralPath $new)) {
                [void][IO.Directory]::CreateDirectory($userData)
                [IO.File]::Copy($old, $new, $false)
            }
        }
        Remove-AppxPackage -Package $packages[0].PackageFullName
    }
    Remove-ItemProperty -LiteralPath $stateKey -Name IdentityHash, PackageFamilyName -ErrorAction SilentlyContinue
}

$settingsPath = Join-Path $userData 'settings.json'
if ($InitialLanguage -and !$state.InstallPath -and !(Test-Path -LiteralPath $settingsPath)) {
    [void][IO.Directory]::CreateDirectory($userData)
    $json = @{ Language = $InitialLanguage.ToLowerInvariant() } | ConvertTo-Json -Compress
    $data = [Text.Encoding]::UTF8.GetBytes($json)
    try {
        $stream = [IO.File]::Open($settingsPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try { $stream.Write($data, 0, $data.Length) } finally { $stream.Dispose() }
    } catch [IO.IOException] {
        # Another process may have saved preferences (ERROR_FILE_EXISTS or ERROR_ALREADY_EXISTS).
        if (($_.Exception.HResult -band 0xffff) -notin 80, 183) { throw }
    }
}

$com = $hkcu.CreateSubKey($comKey)
try {
    $com.SetValue('', $shell)
    $com.SetValue('ThreadingModel', 'Apartment')
} finally { $com.Dispose() }
if (!(Test-Path -LiteralPath $stateKey)) { New-Item $stateKey | Out-Null }
Set-ItemProperty $stateKey InstallPath $root

# Restore the user's menu language and targets on upgrades and reinstalls.
if (Test-Path -LiteralPath $settingsPath -PathType Leaf) {
    try {
        $settings = Get-Content -LiteralPath $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($settings.Language -cin 'ru', 'en', 'system') {
            Set-ItemProperty $stateKey Language $settings.Language
        }
        if ($settings.Presets.Count -eq 5 -and !($settings.Presets | Where-Object { ($_ -isnot [int] -and $_ -isnot [long]) -or $_ -lt 1 -or $_ -gt 99 })) {
            Set-ItemProperty $stateKey Presets ($settings.Presets -join ',')
        }
        if ($settings.FixedSizes.Count -eq 3 -and !($settings.FixedSizes | Where-Object { ($_ -isnot [int] -and $_ -isnot [long]) -or $_ -lt 1 })) {
            Set-ItemProperty $stateKey FixedSizes ($settings.FixedSizes -join ',')
        }
    } catch { Write-Warning 'Could not read menu preferences from the previous settings file.' }
}

# Literal * is the file class. Do not let PowerShell expand it as a wildcard.
$verb = $hkcu.CreateSubKey($verbPath)
try {
    $verb.SetValue('ExplorerCommandHandler', $clsid)
    $verb.SetValue('MultiSelectModel', 'Player')
    $verb.SetValue('MUIVerb', 'FileCompressor')
    $verb.SetValue('Icon', '"' + (Join-Path $root 'FileCompressor.exe') + '",0')
} finally { $verb.Dispose() }
