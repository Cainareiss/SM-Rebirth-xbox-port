# Run on Windows with Visual Studio 2026, UWP workload, SDK 26100 and .NET SDK 10.0.405.
# Rebirth GodotSharp packages are local (godot/packages); restore still needs NuGet.
param(
    [Parameter(Mandatory=$true)][string] $SourceRoot,
    [Parameter(Mandatory=$true)][string] $OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $SourceRoot 'godot/Engine.csproj'
if (-not (Test-Path $project)) { throw "Missing Rebirth source project: $project" }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null

# Build the actual Godot NativeAOT library, retaining the project's export source generators.
# UseUwp requests modern .NET 10 UWP NativeAOT support, not the regular desktop RID alone.
& dotnet publish $project --configuration ExportRelease --runtime win-x64 --self-contained true `
    -p:GodotTargetPlatform=windows `
    -p:TargetFramework=net10.0-windows10.0.26100.0 `
    -p:TargetPlatformMinVersion=10.0.19041.0 `
    -p:UseUwp=true `
    -p:UseUwpTools=false `
    -p:PublishAot=true `
    -p:EnableMsixTooling=false `
    -p:DisableUnsupportedError=true `
    -p:Version=1.5.9 `
    --output $OutputDirectory --nologo
if ($LASTEXITCODE -ne 0) { throw "NativeAOT UWP publish failed: $LASTEXITCODE" }
$dll = Join-Path $OutputDirectory 'Engine.dll'
if (-not (Test-Path $dll)) { throw 'The publish did not make Engine.dll' }
$dumpbin = Get-Command dumpbin.exe -ErrorAction Stop
$exports = & $dumpbin.Source /exports $dll
if ($LASTEXITCODE -ne 0 -or -not ($exports -match 'godotsharp_game_main_init')) {
    throw 'Engine.dll does not export godotsharp_game_main_init'
}
& $dumpbin.Source /imports $dll | Out-File -Encoding utf8 (Join-Path $OutputDirectory 'Engine.imports.txt')
if ($LASTEXITCODE -ne 0) { throw 'Failed to audit Engine.dll imports' }
Write-Host "UWP library candidate: $dll"
Write-Host 'Next gate: stage the game and test it as an AppContainer on Xbox/Windows.'
