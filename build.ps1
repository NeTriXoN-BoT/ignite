# Builds bin\Release\Ignite.exe, then the installer dist\Ignite-Setup.exe with Inno Setup 6.7 or newer
# (winget install JRSoftware.InnoSetup). Needs a .NET SDK for the build; the app itself runs on .NET Framework 4.7.2.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

dotnet build "$root\Ignite.csproj" -c Release -o "$root\bin\Release" --nologo
if ($LASTEXITCODE) { throw 'build failed' }

$exe = "$root\bin\Release\Ignite.exe"
$version = ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -replace '\+.*', '')

$iscc = @((Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
          (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
          (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6.7 or newer is needed for the installer: winget install JRSoftware.InnoSetup' }
& $iscc /Q "/DAppVersion=$version" "$root\installer\Ignite.iss"
if ($LASTEXITCODE) { throw "Inno Setup failed ($LASTEXITCODE)" }

$setup = Join-Path $root 'dist\Ignite-Setup.exe'
Write-Host "Installer: $setup (Ignite $version)"
Write-Host "SHA-256:   $((Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant())"
