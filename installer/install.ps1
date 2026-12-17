# Ignite boot notifier - installs for the current user, no admin rights needed.
#  - copies Ignite to %LOCALAPPDATA%\Programs\Ignite Boot Notifier
#  - registers a sign-in task for this user ("Ignite Boot Notifier (<your SID>)", so every account on the PC gets its own)
#  - adds "Ignite" to the Start menu (shows the last boot) and an entry in Settings > Apps
param([switch]$Quiet)
$ErrorActionPreference = 'Stop'

$src   = $PSScriptRoot
$dest  = Join-Path $env:LOCALAPPDATA 'Programs\Ignite Boot Notifier'
$exe   = Join-Path $dest 'Ignite.exe'
$me    = [Security.Principal.WindowsIdentity]::GetCurrent()
$task  = "Ignite Boot Notifier ($($me.User.Value))"
$files = 'Ignite.exe', 'Ignite.exe.config', 'uninstall.ps1', 'README.txt'

if (-not $env:LOCALAPPDATA) { throw 'LOCALAPPDATA is not set.' }
if (-not (Test-Path -LiteralPath (Join-Path $src 'Ignite.exe'))) { throw "Ignite.exe is missing next to install.ps1 ($src)." }

Write-Host 'Installing Ignite...'
Get-Process -Name Ignite -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
New-Item -ItemType Directory -Force -Path $dest | Out-Null
foreach ($f in $files) {
    $from = Join-Path $src $f
    if (Test-Path -LiteralPath $from) {
        Copy-Item -LiteralPath $from -Destination $dest -Force
        Unblock-File -LiteralPath (Join-Path $dest $f)
    }
}
if (-not (Test-Path -LiteralPath $exe)) { throw "Copying Ignite.exe to $dest failed." }

$action    = New-ScheduledTaskAction -Execute $exe -Argument '--boot' -WorkingDirectory $dest
$trigger   = New-ScheduledTaskTrigger -AtLogOn -User $me.Name
# Default (below normal) priority: Ignite should never compete with the startup it is timing.
# The long limit is only a safety net: a card that waits for you to come back may stay up for hours.
$settings  = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                 -ExecutionTimeLimit (New-TimeSpan -Hours 24) -MultipleInstances IgnoreNew
$principal = New-ScheduledTaskPrincipal -UserId $me.Name -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName $task -Action $action -Trigger $trigger -Settings $settings -Principal $principal `
    -Description 'Ignite: shows how long the PC took to boot once Windows is ready to use.' -Force | Out-Null

$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'Ignite.lnk'
$sh = New-Object -ComObject WScript.Shell
$sc = $sh.CreateShortcut($lnk)
$sc.TargetPath = $exe
$sc.Arguments = '--last'
$sc.WorkingDirectory = $dest
$sc.IconLocation = "$exe,0"
$sc.Description = 'Show the last boot time'
$sc.Save()

$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\IgniteBootNotifier'
New-Item -Path $key -Force | Out-Null
$version = ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -replace '\+.*', '')
$ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$strings = @{
    DisplayName     = 'Ignite Boot Notifier'
    DisplayVersion  = $version
    Publisher       = 'Ignite'
    DisplayIcon     = "$exe,0"
    InstallLocation = $dest
    UninstallString = "`"$ps`" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$dest\uninstall.ps1`""
}
foreach ($k in $strings.Keys) { New-ItemProperty -Path $key -Name $k -Value $strings[$k] -PropertyType String -Force | Out-Null }
$sizeKb = [int]((Get-ChildItem -LiteralPath $dest -File | Measure-Object Length -Sum).Sum / 1KB)
foreach ($pair in @(@('NoModify', 1), @('NoRepair', 1), @('EstimatedSize', $sizeKb))) {
    New-ItemProperty -Path $key -Name $pair[0] -Value $pair[1] -PropertyType DWord -Force | Out-Null
}

Write-Host "Done. Ignite $version runs at every sign-in and pops up once Windows is ready to use."
Write-Host 'Start menu > Ignite shows the last boot again (and its settings).'
if (-not $Quiet) { Start-Process -FilePath $exe -ArgumentList '--last' }
