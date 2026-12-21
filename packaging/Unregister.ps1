param([Parameter(Mandatory)][string]$InstallPath)
$ErrorActionPreference = 'Stop'
$env:PSModulePath = Join-Path $PSHOME 'Modules'
$state = 'HKCU:\Software\FileCompressor'
$metadata = Get-ItemProperty -LiteralPath $state -ErrorAction SilentlyContinue
$root = [IO.Path]::GetFullPath($InstallPath)
$owner = $metadata.InstallPath
if ($owner -and $owner -ne $root) {
    throw 'A different FileCompressor installation owns the Explorer integration.'
}

$com = 'HKCU:\Software\Classes\CLSID\{637B0E2E-927C-488A-AAA7-CC1EC0905583}'
$server = Get-Item -LiteralPath "$com\InprocServer32" -ErrorAction SilentlyContinue
if ($owner) {
    $verbPath = 'Software\Classes\*\shell\FileCompressor'
    $verb = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($verbPath)
    if ($verb) {
        try { $ours = $verb.GetValue('ExplorerCommandHandler') -eq '{637B0E2E-927C-488A-AAA7-CC1EC0905583}' }
        finally { $verb.Dispose() }
        if ($ours) { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($verbPath, $false) }
    }
    Remove-ItemProperty -LiteralPath $state -Name InstallPath
}
if ($server -and $server.GetValue('') -eq (Join-Path $root 'FileCompressor.Shell.dll')) {
    Remove-Item -LiteralPath "$com\InprocServer32" -Force
    $key = Get-Item -LiteralPath $com
    if (!$key.SubKeyCount -and !$key.ValueCount) { Remove-Item -LiteralPath $com -Force }
}

$metadata = Join-Path $InstallPath 'integration/identity/microsoft.system.package.metadata'
if ((Test-Path -LiteralPath $metadata -PathType Container) -and
    !(Get-ChildItem -LiteralPath $metadata -Force | Select-Object -First 1)) {
    Remove-Item -LiteralPath $metadata -Force -ErrorAction Continue
}
