param([Parameter(Mandatory)][string]$InstallPath)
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

$com = $hkcu.CreateSubKey($comKey)
try {
    $com.SetValue('', $shell)
    $com.SetValue('ThreadingModel', 'Apartment')
} finally { $com.Dispose() }
if (!(Test-Path -LiteralPath $stateKey)) { New-Item $stateKey | Out-Null }
Set-ItemProperty $stateKey InstallPath $root

# A missing preferences file makes both the app and Explorer follow Windows.
$language = 'system'
if (Test-Path -LiteralPath $settingsPath -PathType Leaf) {
    try {
        $json = [IO.File]::ReadAllText($settingsPath)
        # Only 1.0.0 Setup wrote this exact single-field default. Preferences
        # saved in the app include the theme, presets and other user choices.
        if ($json -cin '{"Language":"ru"}', '{"Language":"en"}') {
            $temp = $settingsPath + '.' + [guid]::NewGuid().ToString('N')
            try {
                $json = '{"Language":"system","Theme":"system"}'
                [IO.File]::WriteAllText($temp, $json)
                [IO.File]::Replace($temp, $settingsPath, [NullString]::Value)
            } finally { [IO.File]::Delete($temp) }
        }
        $settings = $json | ConvertFrom-Json
        if ($settings.Language -cin 'ru', 'en', 'system') {
            $language = $settings.Language
        }
        if ($settings.Presets.Count -eq 5 -and !($settings.Presets | Where-Object { ($_ -isnot [int] -and $_ -isnot [long]) -or $_ -lt 1 -or $_ -gt 99 })) {
            Set-ItemProperty $stateKey Presets ($settings.Presets -join ',')
        }
        if ($settings.FixedSizes.Count -eq 3 -and !($settings.FixedSizes | Where-Object { ($_ -isnot [int] -and $_ -isnot [long]) -or $_ -lt 1 })) {
            Set-ItemProperty $stateKey FixedSizes ($settings.FixedSizes -join ',')
        }
    } catch { Write-Warning 'Could not read menu preferences from the previous settings file.' }
}
Set-ItemProperty $stateKey Language $language

# Literal * is the file class. Do not let PowerShell expand it as a wildcard.
$verb = $hkcu.CreateSubKey($verbPath)
try {
    $verb.SetValue('ExplorerCommandHandler', $clsid)
    $verb.SetValue('MultiSelectModel', 'Player')
    $verb.SetValue('MUIVerb', 'FileCompressor')
    $verb.SetValue('Icon', '"' + (Join-Path $root 'FileCompressor.exe') + '",0')
} finally { $verb.Dispose() }
