# Publica o Viewer do Windows (um .exe só) e gera o MSI por usuário em out\installer\OpenWigiDashViewer.msi.
# Uso: pwsh scripts/Build-Installer.ps1 -Version 0.2.0   (aceita 0.2.0-beta.1; o MSI leva só 0.2.0)
param([string]$Version = '0.1.0')

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if ($Version -notmatch '^(\d+\.\d+\.\d+)(-[0-9A-Za-z.-]+)?$') { throw "Versão inválida: $Version" }
$msiVersion = $Matches[1]

$publish = Join-Path $root 'out\windows'
dotnet publish (Join-Path $root 'src\OpenWigi.Viewer.Desktop') -c Release -r win-x64 --self-contained `
  -p:Version=$Version -o $publish
if ($LASTEXITCODE) { throw 'dotnet publish falhou.' }

$installer = Join-Path $root 'out\installer'
dotnet build (Join-Path $root 'installer\Viewer.wixproj') -c Release -p:Version=$msiVersion "-p:PublishDir=$publish\" `
  -o $installer
if ($LASTEXITCODE) { throw 'O build do MSI falhou.' }

$msi = Join-Path $installer 'OpenWigiDashViewer.msi'
if (-not (Test-Path $msi)) { throw "O MSI não saiu em $msi." }
Write-Host "MSI: $msi"
