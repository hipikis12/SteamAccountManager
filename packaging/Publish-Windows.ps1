param([switch]$SelfContained)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'SteamAccountManager.csproj'
$output = Join-Path $root 'artifacts/win-x64'
$mode = if ($SelfContained) { 'true' } else { 'false' }
if (Test-Path $output) { throw "Output already exists. Rename or remove $output before publishing." }
dotnet run --project (Join-Path $root 'Tests/VaultTests.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
dotnet publish $project -c Release -r win-x64 --self-contained $mode -o $output
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
Write-Host "Portable Windows build: $output"
Write-Host 'Microsoft Edge WebView2 Runtime is still required. Node.js and Atomic Mail CLI are optional for mail.'
