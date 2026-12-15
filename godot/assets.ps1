# Makes the Godot game's assets (godot/assets, which git does not hold) with the extractor as this checkout has it.
# Usage: pwsh -File godot/assets.ps1 [-IfStale]
#
# The extractor makes them from the ROM, as the game makes them on the player's machine: it is the program the game ships
# beside it (extractor/SuperMetroid.RebirthAssets), run as the game runs it. Every checkout reads the same ROM, the one
# beside the main checkout ("Super Metroid.smc"), which this never changes.
#
# Each time it makes the assets it records, in the checkout's own git folder, what the extractor's sources were
# (every file under extractor and core, committed or not). With -IfStale it makes them only when the checkout has no assets or
# those sources are no longer what was recorded: godot/movie.ps1 runs it so before every movie, so the assets follow
# the extractor however a change to it arrives, by a merge made here or elsewhere, by a commit or by hand.
# It says as it starts why it is making them, then each step as it begins: building the extractor, and each part the
# extractor writes with the seconds since it began. The extractor's own reports, a line of JSON each, are kept in
# godot/.godot/assets.log. It ends with 0 when the assets are made or were already as the extractor makes them, and with
# 2 on an error.
param(
    [switch]$IfStale
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# One hash standing for every file under extractor and core (the files are written with the shared core) as the checkout
# has it now, tracked or new, committed or not.
function Get-ExtractorSources([string] $Root) {
    $paths = @(& git -C $Root ls-files --cached --others --exclude-standard -- extractor core)
    if ($LASTEXITCODE -ne 0) { throw 'git could not list the extractor''s sources.' }
    $present = @($paths | Where-Object { Test-Path -LiteralPath (Join-Path $Root $_) })
    $hashes = @($present | & git -C $Root hash-object --stdin-paths)
    if ($LASTEXITCODE -ne 0 -or $hashes.Count -ne $present.Count) { throw 'git could not hash the extractor''s sources.' }
    $lines = for ($index = 0; $index -lt $present.Count; $index++) { "$($hashes[$index]) $($present[$index])" }
    $bytes = [System.Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))
    return [System.Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($bytes))
}

try {
    $root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
    . (Join-Path $root 'tools\project-executable.ps1')

    $gitFolder = (& git -C $root rev-parse --absolute-git-dir)
    if ($LASTEXITCODE -ne 0) { throw "No git folder for $root." }
    $record = Join-Path $gitFolder 'movie-assets-made-from'
    $sources = Get-ExtractorSources $root
    $assets = Join-Path $PSScriptRoot 'assets'
    if ($IfStale -and (Test-Path $assets) -and (Test-Path $record) -and ((Get-Content -Raw $record).Trim() -eq $sources)) {
        exit 0
    }
    $why = if (-not $IfStale) { 'asked for' }
        elseif (-not (Test-Path $assets)) { 'this checkout has none' }
        elseif (-not (Test-Path $record)) { 'nothing records what extractor made them' }
        else { 'the extractor''s sources, under extractor or core, changed since they were made' }
    $log = Join-Path $PSScriptRoot '.godot\assets.log'
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    Write-Output "Making the Godot game's assets: $why. The extractor's output is shown here and kept in $log."

    $shared = (& git -C $root rev-parse --path-format=absolute --git-common-dir)
    if ($LASTEXITCODE -ne 0 -or -not $shared) { throw "No git repository at $root." }
    $rom = Join-Path (Split-Path -Parent $shared) 'Super Metroid.smc'
    if (-not (Test-Path $rom)) {
        throw "No ROM at $rom. Put the supported ROM there, named so."
    }

    $project = Join-Path $root 'extractor\SuperMetroid.RebirthAssets\SuperMetroid.RebirthAssets.csproj'
    # Built in Release, as the game ships it (.github/workflows/release.yml): a Debug build writes the same files in
    # about four times as long, its sound rendering and encoding unoptimised (#4775).
    Write-Output 'Building the extractor...'
    & pwsh -NoProfile -NonInteractive -File (Join-Path $root 'tools\build.ps1') $project -c Release
    if ($LASTEXITCODE -ne 0) { throw 'The extractor did not build.' }
    $runner = Resolve-ProjectExecutable $project 'Release'
    if (-not (Test-Path $runner)) { throw "The build left no extractor at $runner." }

    New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null
    # The extractor makes them whole beside the assets and puts them in their place, so the folder holds what this
    # extractor writes and nothing an earlier one wrote that this one does not. It writes the .gdignore that has Godot
    # leave the folder alone: the game reads it as files, never as imported resources.
    Write-Output "Extracting from $rom into $assets..."
    # The extractor gives up when its input closes, as it does when the game that ran it goes away; this holds its input
    # open until it ends, as the game does.
    $start = [System.Diagnostics.ProcessStartInfo]::new($runner)
    $start.ArgumentList.Add($rom)
    $start.ArgumentList.Add($assets)
    # Where the extractor is worked on, a picture drawn twice fails the making; the game's own making is spared the check.
    $start.ArgumentList.Add('--refuse-copies')
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $extractor = [System.Diagnostics.Process]::Start($start)
    $errors = $extractor.StandardError.ReadToEndAsync()
    $doing = ''
    $reports = [System.Collections.Generic.List[string]]::new()
    while ($null -ne ($line = $extractor.StandardOutput.ReadLine())) {
        $reports.Add($line)
        $step = ($line | ConvertFrom-Json).doing
        if ($step -ne $doing) {
            Write-Output ("{0,7:0.0} s  {1}" -f $clock.Elapsed.TotalSeconds, $step)
            $doing = $step
        }
    }
    $extractor.WaitForExit()
    $failure = $errors.GetAwaiter().GetResult()
    if ($failure) { $reports.Add($failure) }
    Set-Content -Path $log -Value $reports
    if ($extractor.ExitCode -ne 0) {
        throw "The extractor failed (exit $($extractor.ExitCode)):`n$failure`nIts reports are in $log."
    }

    Set-Content -Path $record -Value $sources
    Write-Output ("Assets made in {0:0} s." -f $clock.Elapsed.TotalSeconds)
    exit 0
}
catch {
    [Console]::Error.WriteLine("$($_.Exception.ToString())`n$($_.ScriptStackTrace)")
    exit 2
}
