# Builds Ignite.exe and the installer package dist\Ignite-<version>.zip
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

dotnet build "$root\Ignite.csproj" -c Release -o "$root\bin\Release" --nologo
if ($LASTEXITCODE) { throw 'build failed' }

$exe = "$root\bin\Release\Ignite.exe"
$version = ((Get-Item $exe).VersionInfo.ProductVersion -replace '\+.*', '')
$pkg = Join-Path $root "dist\Ignite-$version"
if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
New-Item -ItemType Directory -Path $pkg -Force | Out-Null

Copy-Item $exe $pkg
if (Test-Path "$exe.config") { Copy-Item "$exe.config" $pkg }
Copy-Item "$root\installer\*" $pkg

$zip = "$pkg.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $pkg -DestinationPath $zip
Write-Host "Package: $zip"
