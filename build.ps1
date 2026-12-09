<#
  PittIT VBS Control – lokaler Build (l5510)
  Voraussetzungen: .NET SDK 10, wix 5.0.2 (dotnet tool install --global wix --version 5.0.2)
  Ergebnis: out\PittIT-VBS-Control-<Version>-x64.msi
#>
param([string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

[xml]$props = Get-Content .\Directory.Build.props
$version = $props.Project.PropertyGroup.Version
Write-Host "PittIT VBS Control $version" -ForegroundColor Cyan

# PittIT-Logo aus dem Branding-Ordner übernehmen, falls im Projekt noch nicht vorhanden
$logo = 'src\PittIT.VbsControl\Assets\pittit-logo.png'
$branding = Join-Path $PSScriptRoot '..\PittIT-Branding\pittit-logo.png'
if (-not (Test-Path $logo) -and (Test-Path $branding)) {
    Copy-Item $branding $logo
    Write-Host "PittIT-Logo übernommen (bitte mit committen)." -ForegroundColor Yellow
}

Remove-Item publish, out -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish src\PittIT.VbsControl\PittIT.VbsControl.csproj -c $Configuration -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o publish
if ($LASTEXITCODE) { throw "dotnet publish fehlgeschlagen" }

wix extension add -g WixToolset.UI.wixext/5.0.2   | Out-Null
wix extension add -g WixToolset.Util.wixext/5.0.2 | Out-Null

New-Item -ItemType Directory out -Force | Out-Null
Push-Location installer
try {
    wix build Package.wxs -arch x64 -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext `
        -culture de-DE -d Version=$version -d PublishDir="$PSScriptRoot\publish" `
        -o "$PSScriptRoot\out\PittIT-VBS-Control-$version-x64.msi"
    if ($LASTEXITCODE) { throw "wix build fehlgeschlagen" }
} finally { Pop-Location }

Get-ChildItem out\*.msi | ForEach-Object { Write-Host "MSI: $($_.FullName)  ($([math]::Round($_.Length/1MB,1)) MB)" -ForegroundColor Green }
