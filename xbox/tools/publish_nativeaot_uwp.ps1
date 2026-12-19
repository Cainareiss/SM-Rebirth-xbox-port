# Publish the Rebirth 1.5.9 Engine.dll for the Xbox UWP package.
# Run with Visual Studio 2026, UWP tools, the Windows 26100 SDK, and .NET SDK 10.0.405.
param(
    [Parameter(Mandatory=$true)][string] $SourceRoot,
    [Parameter(Mandatory=$true)][string] $OutputDirectory,
    [string] $DotNetPath
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $SourceRoot 'godot/Engine.csproj'
$coreProject = Join-Path $SourceRoot 'core/Rebirth.Core/Rebirth.Core.csproj'
if (-not (Test-Path -LiteralPath $project)) { throw "Missing Rebirth source project: $project" }

$uwpProps = Join-Path $PSScriptRoot 'nativeaot-uwp-overrides.props'
if (-not (Test-Path -LiteralPath $uwpProps)) { throw "Missing UWP project overrides: $uwpProps" }

if ([string]::IsNullOrWhiteSpace($DotNetPath)) {
    $dotnetCommand = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($dotnetCommand) {
        $DotNetPath = $dotnetCommand.Source
    } else {
        $localSdk = Join-Path $env:LOCALAPPDATA 'CodexTools/dotnet10.0.405/dotnet.exe'
        if (Test-Path -LiteralPath $localSdk) { $DotNetPath = $localSdk }
    }
}
if (-not (Test-Path -LiteralPath $DotNetPath)) {
    throw 'Install .NET SDK 10.0.405 or pass -DotNetPath.'
}

$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null

# The UWP TFM belongs to Engine.dll. The shared Core libraries and Roslyn
# generators keep their own net10.0/netstandard2.0 targets via the props file.
$commonProperties = @(
    '-p:GodotTargetPlatform=windows',
    '-p:TargetFramework=net10.0-windows10.0.26100.0',
    '-p:TargetPlatformMinVersion=10.0.19041.0',
    '-p:UseUwp=true',
    '-p:UseUwpTools=false',
    '-p:EnableMsixTooling=false',
    '-p:DisableUnsupportedError=true',
    '-p:Configuration=ExportRelease',
    "-p:CustomAfterMicrosoftCommonProps=$uwpProps",
    '-p:Version=1.5.9'
)

# Restore Engine.dll for UWP without applying its target framework to project references.
& $DotNetPath restore $project --runtime win-x64 -p:RestoreProjectReferences=false @commonProperties --nologo --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "NativeAOT UWP restore failed: $LASTEXITCODE" }

# Restore shared libraries and their analyzers under their own target frameworks.
if (Test-Path -LiteralPath $coreProject) {
    & $DotNetPath restore $coreProject --nologo --verbosity minimal
    if ($LASTEXITCODE -ne 0) { throw "Shared Rebirth.Core restore failed: $LASTEXITCODE" }
}

# ExportRelease in the upstream Engine.csproj enables PublishAot locally.
# Do not set it globally: the referenced netstandard Roslyn generators are IL-only.
& $DotNetPath publish $project --configuration ExportRelease --runtime win-x64 --self-contained true --no-restore `
    @commonProperties --output $OutputDirectory --nologo --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "NativeAOT UWP publish failed: $LASTEXITCODE" }

$dll = Join-Path $OutputDirectory 'Engine.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw 'The publish did not make Engine.dll' }

# NativeAOT DLLs must not carry a CLR header. This catches stale or managed IL
# output before it can be mistaken for the engine library required by UWP.
$peBytes = [IO.File]::ReadAllBytes($dll)
if ($peBytes.Length -lt 256 -or [BitConverter]::ToUInt16($peBytes, 0) -ne 0x5A4D) {
    throw 'Engine.dll is not a valid PE image'
}
$peOffset = [BitConverter]::ToInt32($peBytes, 0x3C)
if ($peOffset -lt 0 -or $peOffset + 24 -ge $peBytes.Length -or [BitConverter]::ToUInt32($peBytes, $peOffset) -ne 0x00004550) {
    throw 'Engine.dll has an invalid PE header'
}
$machine = [BitConverter]::ToUInt16($peBytes, $peOffset + 4)
if ($machine -ne 0x8664) { throw ('Expected an x64 Engine.dll, found machine 0x{0:X4}' -f $machine) }
$optionalHeader = $peOffset + 24
$optionalMagic = [BitConverter]::ToUInt16($peBytes, $optionalHeader)
$dataDirectoryOffset = switch ($optionalMagic) {
    0x10B { $optionalHeader + 96 }
    0x20B { $optionalHeader + 112 }
    default { throw ('Engine.dll has unsupported PE optional-header magic 0x{0:X4}' -f $optionalMagic) }
}
$clrHeaderRva = [BitConverter]::ToUInt32($peBytes, $dataDirectoryOffset + (14 * 8))
$clrHeaderSize = [BitConverter]::ToUInt32($peBytes, $dataDirectoryOffset + (14 * 8) + 4)
if ($clrHeaderRva -ne 0 -or $clrHeaderSize -ne 0) {
    throw 'Engine.dll still has a CLR header; NativeAOT did not produce a native library'
}

$dumpbin = (Get-Command dumpbin.exe -ErrorAction SilentlyContinue).Source
if (-not $dumpbin) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $dumpbin = & $vswhere -latest -prerelease -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find '**/Hostx64/x64/dumpbin.exe' | Select-Object -First 1
    }
}
if (-not $dumpbin -or -not (Test-Path -LiteralPath $dumpbin)) {
    throw 'dumpbin.exe was not found. Install the Visual Studio 2026 C++ x64 build tools.'
}

$exports = & $dumpbin /exports $dll
if ($LASTEXITCODE -ne 0 -or -not ($exports -match 'godotsharp_game_main_init')) {
    throw 'Engine.dll does not export godotsharp_game_main_init'
}
& $dumpbin /imports $dll | Out-File -Encoding utf8 (Join-Path $OutputDirectory 'Engine.imports.txt')
if ($LASTEXITCODE -ne 0) { throw 'Failed to audit Engine.dll imports' }
Write-Host "UWP library candidate: $dll"
Write-Host 'Next gate: stage the game and test it as an AppContainer on Xbox/Windows.'
