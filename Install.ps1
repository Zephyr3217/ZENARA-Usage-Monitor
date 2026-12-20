# Build from source and add the Windows UI to an existing Paper installation.
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
if (-not [Environment]::Is64BitOperatingSystem -or $env:OS -ne 'Windows_NT') {
    throw 'Use 64-bit Windows with Windows PowerShell and .NET Framework 4.8.'
}
$npm=(Get-Command npm.cmd -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$modules=(& $npm root --global | Select-Object -Last 1)
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($modules)) {throw 'Cannot find the global npm packages folder.'}
$package=Join-Path $modules 'paper-codex-switch'
$engine=Join-Path $package 'bin\paper-codex-switch.exe'
if (-not (Test-Path -LiteralPath $engine -PathType Leaf)) {
    throw 'Install Paper Codex Switcher first. See the prerequisites in README.md.'
}
$metadata=Get-Content -LiteralPath (Join-Path $package 'package.json') -Raw | ConvertFrom-Json
if ($metadata.name -ne 'paper-codex-switch') {throw 'Unexpected npm package.'}
if ($metadata.version -ne '1.0.27') {Write-Warning 'This release was tested with Paper 1.0.27. Check compatibility before use.'}
$destination=Join-Path $package 'manager'
if ((Test-Path -LiteralPath $destination) -and ((Get-Item -LiteralPath $destination).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'The manager directory is a link. Choose a standard npm installation.'
}
$target=Join-Path $destination 'ZenaraUsageMonitor.exe'
$source=Join-Path $PSScriptRoot 'manager'
Push-Location -LiteralPath $source
try { & (Join-Path $source 'build.ps1') }finally{ Pop-Location }
if ($CheckOnly) { Write-Host 'Build passed. No installation changes made.';return }
if (Get-Process -Name 'ZenaraUsageMonitor' -ErrorAction SilentlyContinue) {
    throw 'Right-click the ZENARA tray icon and choose Exit ZENARA, then run setup again. On older versions, close the manager.'
}
$null=[IO.Directory]::CreateDirectory($destination)
foreach ($file in 'Zenara.ico','ZenaraUsageMonitor.exe') {
    $dst=Join-Path $destination $file
    if ((Test-Path -LiteralPath $dst) -and ((Get-Item -LiteralPath $dst).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected link in the installation directory.'
    }
    Copy-Item -LiteralPath (Join-Path $source $file) -Destination $dst -Force
}
$shell=New-Object -ComObject WScript.Shell
foreach ($folder in [Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('Programs')) {
    if ([string]::IsNullOrWhiteSpace($folder)) {continue}
    $link=Join-Path $folder 'ZENARA Usage Monitor.lnk'
    $shortcut=$shell.CreateShortcut($link)
    if ((Test-Path -LiteralPath $link) -and $shortcut.TargetPath -ne $target) {
        Write-Warning "Existing shortcut kept at $link"
        continue
    }
    $shortcut.TargetPath=$target
    $shortcut.IconLocation="$(Join-Path $destination 'Zenara.ico'),0"
    $shortcut.WorkingDirectory=[Environment]::GetFolderPath('UserProfile')
    $shortcut.Description='ZENARA Usage Monitor'
    $shortcut.Save()
}
Write-Host 'Installation complete. Open ZENARA Usage Monitor from Start or the desktop.'
Start-Process -FilePath $target -WindowStyle Normal
