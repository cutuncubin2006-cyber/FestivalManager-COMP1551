# Run in PowerShell on Windows with .NET 8 SDK and the desktop workload.
# This script only builds; it does not claim GUI or MySQL testing completed.
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'FestivalManager.WinForms.csproj'
dotnet restore $project
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet build $project --configuration Debug --no-restore
exit $LASTEXITCODE
