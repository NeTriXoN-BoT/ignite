# Removes Ignite for the current user: the sign-in task, the Start menu entry, the Apps entry and Ignite's own files.
# Only files Ignite created are deleted; a folder is removed only when it is empty afterwards.
# Boot history and settings are removed too, unless -KeepData is given.
param([switch]$KeepData)
$ErrorActionPreference = 'SilentlyContinue'
if (-not $env:LOCALAPPDATA) { Write-Host 'LOCALAPPDATA is not set; nothing removed.'; exit 1 }

$dest = Join-Path $env:LOCALAPPDATA 'Programs\Ignite Boot Notifier'
$data = Join-Path $env:LOCALAPPDATA 'Ignite Boot Notifier'
$me   = [Security.Principal.WindowsIdentity]::GetCurrent()
[Environment]::CurrentDirectory = $env:TEMP
Set-Location -LiteralPath $env:TEMP

function Remove-Own([string]$dir, [string[]]$names) {
    foreach ($n in $names) { Remove-Item -LiteralPath (Join-Path $dir $n) -Force }
    Get-ChildItem -LiteralPath $dir -Filter '*.tmp' -File | Where-Object { $_.Name -like 'history.csv*.tmp' -or $_.Name -like 'settings.ini*.tmp' } | Remove-Item -Force
    if ((Test-Path -LiteralPath $dir) -and -not (Get-ChildItem -LiteralPath $dir -Force)) { Remove-Item -LiteralPath $dir -Force }
}

Unregister-ScheduledTask -TaskName "Ignite Boot Notifier ($($me.User.Value))" -Confirm:$false
Get-Process -Name Ignite | Where-Object { $_.Path -like "$dest\*" } | Stop-Process -Force
Start-Sleep -Milliseconds 300
Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('Programs')) 'Ignite.lnk') -Force
Remove-Item -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\IgniteBootNotifier' -Recurse -Force
Remove-Own $dest @('Ignite.exe', 'Ignite.exe.config', 'uninstall.ps1', 'README.txt')
if (-not $KeepData) { Remove-Own $data @('history.csv', 'settings.ini', 'crash.txt') }
Write-Host 'Ignite was removed.'
