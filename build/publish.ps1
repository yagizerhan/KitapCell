<#
  Windows paketi: web arayüzünü derler, sunucuyu ve masaüstü kabuğunu kendi .NET'iyle (self-contained)
  aynı klasöre yayınlar. Çıktı: publish/win-x64  (Inno Setup bunu paketler: installer/KitapCell.iss)

  Kullanım:  ./build/publish.ps1 [-Version 1.2.0] [-SkipWeb]
#>
param(
  [string]$Version = "1.2.0",
  [switch]$SkipWeb
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "publish/win-x64"

if (-not $SkipWeb) {
  Push-Location (Join-Path $root "web")
  npm ci
  npm run build
  Pop-Location
}

if (Test-Path $out) { Remove-Item $out -Recurse -Force }

$common = @("-c", "Release", "-r", "win-x64", "--self-contained", "true", "-o", $out,
            "-p:Version=$Version", "-p:DebugType=none")
dotnet publish (Join-Path $root "server/src/KitapCell.Server") @common
if ($LASTEXITCODE -ne 0) { throw "Sunucu yayınlanamadı" }
dotnet publish (Join-Path $root "server/src/KitapCell.Desktop") @common
if ($LASTEXITCODE -ne 0) { throw "Masaüstü kabuğu yayınlanamadı" }

# Geliştirme ayar dosyası pakete girmesin.
Remove-Item (Join-Path $out "appsettings.Development.json") -ErrorAction SilentlyContinue
# Lisans ve üçüncü taraf bildirimleri paketle birlikte dağıtılır.
Copy-Item (Join-Path $root "LICENSE") (Join-Path $out "LICENSE.txt")
Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.md") (Join-Path $out "THIRD-PARTY-NOTICES.md")

$size = (Get-ChildItem $out -Recurse | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("Hazır: {0}  ({1:N0} MB)" -f $out, $size)
