param([ValidateSet('win-x64', 'linux-x64')][string]$Runtime = 'win-x64')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet restore --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    dotnet publish --no-restore src/InfluxDBAvaloniaStudio.Desktop --configuration Release --runtime $Runtime --self-contained false --output "artifacts/publish/$Runtime" -warnaserror
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
} finally { Pop-Location }
