param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][ValidatePattern('^[\w.-]+/[\w.-]+$')][string]$Repository,
    [Parameter(Mandatory)][string]$Compiler
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot
$output = Join-Path $project "Релизы/$Version"
$publish = Join-Path $output 'Приложение'
New-Item -ItemType Directory -Force $output | Out-Null
dotnet publish (Join-Path $project 'src/Aura.csproj') -c Release -r win-x64 --self-contained true -o $publish "-p:Version=$Version" "-p:AuraReleaseRepository=$Repository"
if ($LASTEXITCODE) { throw 'Не удалось собрать приложение.' }
$env:AURA_PUBLISH_DIR = $publish
$env:AURA_RELEASE_DIR = $output
$env:AURA_RELEASE_VERSION = $Version
$env:AURA_VOICE_DIR = Join-Path $project '../Голос'
& $Compiler (Join-Path $PSScriptRoot 'Aura.iss')
if ($LASTEXITCODE) { throw 'Не удалось собрать установщик.' }
Get-FileHash (Join-Path $output 'Aura-Setup-x64.exe') -Algorithm SHA256
