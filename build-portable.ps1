# Hordozható csomag készítése: dist\EnekVetito-portable.zip
param(
    [ValidateSet("win-x64", "win-arm64")] [string] $Runtime = "win-x64"
)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error "A .NET SDK nincs telepítve. Telepítés: winget install Microsoft.DotNet.SDK.10"
}

$out = Join-Path $PSScriptRoot "dist\EnekVetito-portable"
if (Test-Path "dist") { Remove-Item "dist" -Recurse -Force }

dotnet publish -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $out
if ($LASTEXITCODE -ne 0) { Write-Error "A fordítás sikertelen." }

# Hordozható mód jelzője + rövid útmutató
"Ez a fájl jelzi, hogy a program a beállításait ebbe a mappába menti." |
    Set-Content (Join-Path $out "portable.txt") -Encoding UTF8
@"
Énekvetítő – hordozható változat
1. Bontsa ki a mappát tetszőleges helyre (akár pendrájvra).
2. Indítsa az EnekVetito.exe fájlt. Telepítés nem szükséges.
3. A sample\enekek.txt a minta énekfájl.
Ha a Windows SmartScreen figyelmeztet: További információ -> Futtatás mégis.
"@ | Set-Content (Join-Path $out "OLVASSEL.txt") -Encoding UTF8

Compress-Archive -Path "$out\*" -DestinationPath "dist\EnekVetito-portable.zip" -Force

Write-Host ""
Write-Host "Kész:" -ForegroundColor Green
Write-Host "  Mappa: $out"
Write-Host "  ZIP:   dist\EnekVetito-portable.zip"
