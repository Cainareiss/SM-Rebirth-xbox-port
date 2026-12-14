# Plays one recorded movie on an Android device and checks the game against the cartridge on every update, as
# godot/movie.ps1 does on the computer (#4815): on the device's own GPU and runtime, as the game's Android package runs.
# It builds the movie's own package from the "Android Movie" preset, the "Android" preset but for its name, its package
# and a feature that starts it in the movie (game/tests/movies/AndroidMovie.cs), and carries the movie's code
# (Engine.csproj, RebirthMovieBuild). The package installs beside the game, never over it. Nothing of it is the game's
# own package or the release's.
# Usage: pwsh -File godot/android-movie.ps1 <movie> -Device <adb serial> [-Until N] [-NoBuild]
#   <movie> is a folder under csharp/test-fixtures/replay-traces (full-100-percent, ...).
#   -Device is the device's serial, as `adb devices` lists it.
#   -Until N stops, as agreeing, once the movie's update N has been played and found to agree.
#   -NoBuild installs the package as it was last built: for another movie when no code has changed.
# The device is given the ROM (the one godot/assets.ps1 reads), which the package makes its assets from as the game
# does; the movie's trace and its movie file, by the paths the repository gives them; and the arguments. The device's
# log is followed until the movie ends. On a crash the crash report is kept, its frames in the game's code named from
# the build's symbols. Everything is kept in godot/.godot/android-movie.
# It ends as movie.ps1 does: 0 when the movie agrees as far as it was played, 1 at the first update that differs, 3
# when every update agrees but kinds of enemy the movie met are not compared yet, and 2 on an error or a crash.
param(
    [Parameter(Mandatory)][string]$Movie,
    [Parameter(Mandatory)][string]$Device,
    [int]$Until = 0,
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$Preset = 'Android Movie'
$GamePreset = 'Android'
# What the movie's preset may set otherwise than the game's: everything else is the game's, so the movie runs as the
# game's package runs. Its symbols are always kept, to name a crash's frames.
$OwnKeys = @('name', 'custom_features', 'package/unique_name', 'package/name', 'dotnet/include_debug_symbols')

function Get-Setting([string]$Name) {
    foreach ($scope in 'Process', 'User', 'Machine') {
        $value = [Environment]::GetEnvironmentVariable($Name, $scope)
        if ($value) { return $value.TrimEnd('\') }
    }
    throw "$Name is not set. Set it, at user scope, as the Android build needs it."
}

# A preset of export_presets.cfg, its keys and the keys of its options, by name.
function Get-Preset([string]$Name) {
    $lines = Get-Content (Join-Path $PSScriptRoot 'export_presets.cfg')
    $sections = @{}
    $current = $null
    foreach ($line in $lines) {
        if ($line -match '^\[(preset\.\d+(?:\.options)?)\]$') { $current = @{}; $sections[$Matches[1]] = $current; continue }
        if ($null -ne $current -and $line -match '^([^=]+)=(.*)$') { $current[$Matches[1]] = $Matches[2] }
    }
    foreach ($key in $sections.Keys) {
        if ($key -notmatch '\.options$' -and $sections[$key]['name'] -eq "`"$Name`"") {
            $merged = @{}
            foreach ($entry in $sections[$key].GetEnumerator()) { $merged[$entry.Key] = $entry.Value }
            foreach ($entry in $sections["$key.options"].GetEnumerator()) { $merged[$entry.Key] = $entry.Value }
            return $merged
        }
    }
    throw "export_presets.cfg has no preset named $Name."
}

# Runs a program, waits for it alone (an export leaves adb's server running), and throws with its whole output when
# it fails.
function Invoke-Step([string]$Name, [string]$Program, [string[]]$Arguments, [string]$Logs) {
    $out = Join-Path $Logs "$Name.out.log"
    $err = Join-Path $Logs "$Name.err.log"
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $Program -ArgumentList $Arguments -PassThru -NoNewWindow `
        -RedirectStandardOutput $out -RedirectStandardError $err
    $process.WaitForExit()
    Write-Output "$Name ended with $($process.ExitCode) after $([int]$clock.Elapsed.TotalSeconds) s."
    if ($process.ExitCode -ne 0) {
        Get-Content $out | Write-Output
        Get-Content $err | ForEach-Object { [Console]::Error.WriteLine($_) }
        throw "$Name failed with $($process.ExitCode)."
    }
}

function Invoke-Adb([string[]]$Arguments) {
    $output = & $script:adb -s $Device @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "adb $($Arguments -join ' ') failed with ${LASTEXITCODE}: $($output -join "`n")" }
    return $output
}

# Where a file's bytes begin in the APK: the offset of its stored (uncompressed) data, read from the zip's directory.
function Get-StoredOffset([string]$Apk, [string]$Entry) {
    $bytes = [IO.File]::ReadAllBytes($Apk)
    $end = -1
    for ($i = $bytes.Length - 22; $i -ge [Math]::Max(0, $bytes.Length - 65557); $i--) {
        if ([BitConverter]::ToUInt32($bytes, $i) -eq 0x06054b50) { $end = $i; break }
    }
    if ($end -lt 0) { throw "$Apk has no zip directory." }
    $at = [BitConverter]::ToUInt32($bytes, $end + 16)
    $count = [BitConverter]::ToUInt16($bytes, $end + 10)
    for ($n = 0; $n -lt $count; $n++) {
        if ([BitConverter]::ToUInt32($bytes, $at) -ne 0x02014b50) { throw "$Apk's zip directory is not as a zip's is." }
        $method = [BitConverter]::ToUInt16($bytes, $at + 10)
        $nameLength = [BitConverter]::ToUInt16($bytes, $at + 28)
        $extraLength = [BitConverter]::ToUInt16($bytes, $at + 30)
        $commentLength = [BitConverter]::ToUInt16($bytes, $at + 32)
        $local = [BitConverter]::ToUInt32($bytes, $at + 42)
        $name = [Text.Encoding]::UTF8.GetString($bytes, $at + 46, $nameLength)
        if ($name -eq $Entry) {
            if ($method -ne 0) { throw "$Entry is compressed in $Apk; a library the device runs from the APK is stored." }
            return [long]$local + 30 + [BitConverter]::ToUInt16($bytes, $local + 26) + [BitConverter]::ToUInt16($bytes, $local + 28)
        }
        $at += 46 + $nameLength + $extraLength + $commentLength
    }
    throw "$Apk holds no $Entry."
}

# Names the frames of a crash report that are in the game's code (libEngine.so, run from inside the APK).
function Write-NamedFrames([string[]]$Report, [string]$Build, [string]$NdkBin) {
    $apk = Join-Path $Build 'movie.apk'
    $symbols = Join-Path $Build 'Engine.so.dbg'
    $start = Get-StoredOffset $apk 'lib/arm64-v8a/libEngine.so'
    # The segments are the library's as the device loads it: the symbol file keeps their addresses, not their places.
    $library = Join-Path $Build 'libEngine.so'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($apk)
    try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('lib/arm64-v8a/libEngine.so'), $library, $true) }
    finally { $zip.Dispose() }
    $loads = @(& (Join-Path $NdkBin 'llvm-readelf.exe') -lW $library | Where-Object { $_ -match '^\s*LOAD\s' } | ForEach-Object {
            $f = -split $_
            [pscustomobject]@{ Offset = [Convert]::ToInt64($f[1], 16); Address = [Convert]::ToInt64($f[2], 16); Size = [Convert]::ToInt64($f[4], 16) }
        })
    if ($LASTEXITCODE -ne 0 -or $loads.Count -eq 0) { throw "llvm-readelf could not read the segments of $library." }
    foreach ($line in $Report) {
        if ($line -notmatch '#(\d+) pc ([0-9a-f]+)\s+\S*base\.apk \(offset 0x([0-9a-f]+)\)') { continue }
        $inElf = [Convert]::ToInt64($Matches[3], 16) + [Convert]::ToInt64($Matches[2], 16) - $start
        $load = $loads | Where-Object { $inElf -ge $_.Offset -and $inElf -lt $_.Offset + $_.Size } | Select-Object -First 1
        if ($null -eq $load) { continue }
        $address = '0x{0:x}' -f ($inElf - $load.Offset + $load.Address)
        $named = & (Join-Path $NdkBin 'llvm-symbolizer.exe') "--obj=$symbols" --functions=linkage --demangle --inlining $address
        if ($LASTEXITCODE -ne 0) { throw "llvm-symbolizer could not read $symbols." }
        Write-Output "  #$($Matches[1]) libEngine.so $address"
        $named | Where-Object { $_ } | ForEach-Object { Write-Output "      $_" }
    }
}

try {
    $root = Split-Path -Parent $PSScriptRoot
    $godot = Get-Setting 'GODOT4_BIN'
    $sdk = Get-Setting 'ANDROID_HOME'
    $ndkBin = Join-Path (Get-Setting 'ANDROID_NDK_ROOT') 'toolchains\llvm\prebuilt\windows-x86_64\bin'
    $java = Get-Setting 'JAVA_HOME'
    $script:adb = Join-Path $sdk 'platform-tools\adb.exe'
    $buildTools = Get-ChildItem (Join-Path $sdk 'build-tools') -Directory | Sort-Object { [version]$_.Name } | Select-Object -Last 1
    if ($null -eq $buildTools) { throw "No build-tools in $sdk." }
    foreach ($tool in @($godot, $script:adb, (Join-Path $ndkBin 'clang.exe'), (Join-Path $java 'bin\keytool.exe'))) {
        if (-not (Test-Path $tool)) { throw "There is no $tool." }
    }

    $trace = Join-Path $root "csharp\test-fixtures\replay-traces\$Movie"
    if (-not (Test-Path (Join-Path $trace 'compact-manifest.json'))) { throw "No movie trace named $Movie under csharp/test-fixtures/replay-traces." }
    # The movie's file is the one of the repository's movies with the hash its trace was made from.
    $hash = (Get-Content -Raw (Join-Path $trace 'compact-manifest.json') | ConvertFrom-Json).movieSha256
    # The owner's own recordings (glitch-demos) are in a checkout only where they have been fetched.
    $movieRoots = @((Join-Path $root 'csharp\test-fixtures'), (Join-Path $root 'glitch-demos')) | Where-Object { Test-Path $_ }
    $movieFile = Get-ChildItem $movieRoots -Recurse -File -Include '*.smv', '*.lsmv' |
        Where-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash -eq $hash } | Select-Object -First 1
    if ($null -eq $movieFile) { throw "No movie file in the repository has the SHA-256 $hash that $Movie's trace was made from." }
    $shared = (& git -C $root rev-parse --path-format=absolute --git-common-dir)
    if ($LASTEXITCODE -ne 0 -or -not $shared) { throw "No git repository at $root." }
    $rom = Join-Path (Split-Path -Parent $shared) 'Super Metroid.smc'
    if (-not (Test-Path $rom)) { throw "No ROM at $rom. Put the supported ROM there, named so." }

    $work = Join-Path $PSScriptRoot '.godot\android-movie'
    $build = Join-Path $work 'build'
    $run = Join-Path $work $Movie
    New-Item -ItemType Directory -Force $build, $run | Out-Null
    $movieApk = Join-Path $build 'movie.apk'
    $package = (Get-Preset $Preset)['package/unique_name'].Trim('"')

    if (-not $NoBuild) {
        # The movie's preset is the game's but for its own keys: the movie checks the package players run.
        $game = Get-Preset $GamePreset
        $own = Get-Preset $Preset
        $differ = @(($game.Keys + $own.Keys) | Sort-Object -Unique | Where-Object { $_ -notin $OwnKeys -and $game[$_] -ne $own[$_] })
        if ($differ.Count -gt 0) { throw "The `"$Preset`" preset differs from the `"$GamePreset`" preset in $($differ -join ', '): make them the same." }
        if ($own['dotnet/include_debug_symbols'] -ne 'true') { throw "The `"$Preset`" preset must keep its debug symbols, to name a crash's frames." }

        # Godot's editor settings of its own, giving the Android SDK and Java: the user's are not touched.
        $version = [regex]::Match((Get-Content -Raw (Join-Path $PSScriptRoot 'project.godot')), 'config/features=PackedStringArray\("(\d+\.\d+)"').Groups[1].Value
        if (-not $version) { throw 'project.godot names no Godot version among its features.' }
        $appdata = Join-Path $work 'appdata'
        $editor = Join-Path $appdata 'Godot'
        New-Item -ItemType Directory -Force $editor | Out-Null
        # The Android build template the presets name (.rebirth-engine/android_source.zip), made from the installed one
        # with the game's own engine swapped in as the release makes it (tools/release.py prepare-android-template,
        # #4818): the movie runs on the engine players get.
        $templates = Join-Path $editor 'export_templates'
        $installed = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'Godot\export_templates'
        $versions = @(Get-ChildItem $installed -Directory -Filter "$version.*.mono" -ErrorAction Stop)
        if ($versions.Count -ne 1) { throw "Expected one installed set of Godot $version's .NET export templates in $installed, found $($versions.Count)." }
        if ((Test-Path $templates) -and (Get-Item $templates).LinkType) { [IO.Directory]::Delete($templates) }
        $ownTemplate = Join-Path $templates $versions[0].Name
        New-Item -ItemType Directory -Force $ownTemplate | Out-Null
        Copy-Item (Join-Path $versions[0].FullName 'version.txt') $ownTemplate -Force
        & python (Join-Path $root 'tools\release.py') prepare-android-template (Join-Path $versions[0].FullName 'android_source.zip') (Join-Path $build 'engine') (Join-Path $PSScriptRoot '.rebirth-engine\android_source.zip')
        if ($LASTEXITCODE -ne 0) { throw "The game's Android engine could not be put in the build template ($LASTEXITCODE)." }
        Set-Content -Encoding utf8 (Join-Path $editor "editor_settings-$version.tres") @"
[gd_resource type="EditorSettings" format=3]

[resource]
export/android/java_sdk_path = "$($java -replace '\\', '/')"
export/android/android_sdk_path = "$($sdk -replace '\\', '/')"
"@

        # Godot and the .NET build it starts read these: the settings above, the movie's code, the NDK's linker.
        $env:APPDATA = $appdata
        $env:RebirthMovieBuild = 'true'
        $env:JAVA_HOME = $java
        $env:PATH = "$ndkBin;$env:PATH"
        $unsigned = Join-Path $build 'unsigned.apk'
        if (Test-Path $unsigned) { Remove-Item $unsigned }
        Invoke-Step 'import' $godot @('--headless', '--path', "`"$PSScriptRoot`"", '--import') $build
        Invoke-Step 'export' $godot @('--headless', '--path', "`"$PSScriptRoot`"", '--install-android-build-template', '--export-release', "`"$Preset`"", "`"$unsigned`"") $build
        if (-not (Test-Path $unsigned)) { throw "The export made no APK at $unsigned." }
        # Godot ends an export well even when the game's .NET build failed, with an APK that holds no game: refused here,
        # pointing at the build's own log.
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $exported = [IO.Compression.ZipFile]::OpenRead($unsigned)
        try { $hasGame = $null -ne $exported.GetEntry('lib/arm64-v8a/libEngine.so') } finally { $exported.Dispose() }
        if (-not $hasGame) {
            $buildLog = Get-ChildItem (Join-Path $appdata 'Godot\mono\build_logs') -Recurse -Filter msbuild_log.txt | Sort-Object LastWriteTime | Select-Object -Last 1
            throw "The export holds no game (lib/arm64-v8a/libEngine.so): its .NET build failed. Its log is $($buildLog.FullName)."
        }
        $symbols = Join-Path $PSScriptRoot '.godot\mono\temp\bin\ExportRelease\linux-bionic-arm64\native\Engine.so.dbg'
        if (-not (Test-Path $symbols)) { throw "The export left no symbols at $symbols." }
        Copy-Item $symbols (Join-Path $build 'Engine.so.dbg') -Force

        # Signed with the Android SDK's own debug key, made as the SDK makes it when there is none.
        $keystore = Join-Path $env:USERPROFILE '.android\debug.keystore'
        if (-not (Test-Path $keystore)) {
            New-Item -ItemType Directory -Force (Split-Path $keystore) | Out-Null
            & (Join-Path $java 'bin\keytool.exe') -genkeypair -v -keystore $keystore -storepass android -alias androiddebugkey -keypass android `
                -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=Android Debug,O=Android,C=US'
            if ($LASTEXITCODE -ne 0) { throw "keytool could not make $keystore." }
        }
        $aligned = Join-Path $build 'aligned.apk'
        & (Join-Path $buildTools.FullName 'zipalign.exe') -f -p 4 $unsigned $aligned
        if ($LASTEXITCODE -ne 0) { throw "zipalign failed with $LASTEXITCODE." }
        & (Join-Path $buildTools.FullName 'apksigner.bat') sign --ks $keystore --ks-key-alias androiddebugkey --ks-pass pass:android --key-pass pass:android --out $movieApk $aligned
        if ($LASTEXITCODE -ne 0) { throw "apksigner failed with $LASTEXITCODE." }
        Remove-Item $aligned, $unsigned
        Write-Output "Built $movieApk ($((Get-Item $movieApk).Length) bytes)."
    }
    if (-not (Test-Path $movieApk)) { throw "No movie package has been built at ${movieApk}: run without -NoBuild." }

    $state = (Invoke-Adb @('get-state')) -join ''
    if ($state.Trim() -ne 'device') { throw "The device $Device is $state, not ready." }
    Invoke-Adb @('install', '-r', $movieApk) | Out-Null
    Invoke-Adb @('shell', 'am', 'force-stop', $package) | Out-Null

    # The game's own folder of the device's storage (Engine.Content.ContentLibrary.InstalledFolder): the ROM kept
    # beside its assets, as the game keeps it, and the movie's files.
    $documents = "/sdcard/Android/data/$package/files/Documents"
    $repository = "$documents/movie/repository"
    $traceRelative = [IO.Path]::GetRelativePath($root, $trace) -replace '\\', '/'
    $movieRelative = [IO.Path]::GetRelativePath($root, $movieFile.FullName) -replace '\\', '/'
    $movieFolder = $movieRelative.Substring(0, $movieRelative.LastIndexOf('/'))
    Invoke-Adb @('shell', "rm -rf '$documents/movie' && mkdir -p '$repository/$traceRelative' '$repository/$movieFolder'") | Out-Null
    Invoke-Adb @('push', $rom, "$documents/assets.source") | Out-Null
    foreach ($file in Get-ChildItem $trace -File) { Invoke-Adb @('push', $file.FullName, "$repository/$traceRelative/$($file.Name)") | Out-Null }
    Invoke-Adb @('push', $movieFile.FullName, "$repository/$movieRelative") | Out-Null
    $arguments = Join-Path $run 'arguments'
    $argumentLines = @($traceRelative) + $(if ($Until -gt 0) { @('--until', "$Until") } else { @() })
    [IO.File]::WriteAllLines($arguments, [string[]]$argumentLines)
    Invoke-Adb @('push', $arguments, "$documents/movie/arguments") | Out-Null
    Write-Output "Gave $Device the ROM, $traceRelative and $movieRelative."

    # The device's log from now on, followed until the movie ends or its process does.
    $since = ((Invoke-Adb @('shell', 'date', "'+%m-%d %H:%M:%S.000'")) -join '').Trim()
    $logcat = [Diagnostics.Process]::new()
    $logcat.StartInfo = [Diagnostics.ProcessStartInfo]::new($script:adb, "-s $Device logcat -v threadtime -T `"$since`"")
    $logcat.StartInfo.RedirectStandardOutput = $true
    $logcat.StartInfo.UseShellExecute = $false
    $lines = [Collections.Concurrent.ConcurrentQueue[string]]::new()
    $handler = Register-ObjectEvent $logcat OutputDataReceived -MessageData $lines -Action { if ($null -ne $EventArgs.Data) { $Event.MessageData.Enqueue($EventArgs.Data) } }
    [void]$logcat.Start()
    $logcat.BeginOutputReadLine()

    $activity = ((Invoke-Adb @('shell', 'cmd', 'package', 'resolve-activity', '--brief', $package)) | Select-Object -Last 1).Trim()
    Invoke-Adb @('shell', 'am', 'start', '-n', $activity) | Out-Null
    Write-Output "Started $activity."

    $log = Join-Path $run 'device.log'
    Set-Content $log '' -Encoding utf8
    $processId = $null
    $movieCode = $null
    # What the device has logged since the last look: the movie's process's lines kept, Godot's printed, the movie's
    # last line read for its code.
    $drain = {
        $line = $null
        while ($lines.TryDequeue([ref]$line)) {
            if ($null -eq $script:processId -and $line -match "Start proc (\d+):$([regex]::Escape($package))/") { $script:processId = $Matches[1] }
            if ($null -eq $script:processId -or $line -notmatch '^\S+ \S+\s+(\d+)\s+\d+ \w (\S+)\s*: (.*)$' -or $Matches[1] -ne $script:processId) { continue }
            Add-Content $log $line -Encoding utf8
            if ($Matches[2] -eq 'godot') {
                Write-Output $Matches[3]
                if ($Matches[3] -match '^MOVIE EXIT (\d+)$') { $script:movieCode = [int]$Matches[1] }
            }
        }
    }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    # Followed until the process is gone, not only to the movie's last line: a crash as the game quits is a crash.
    while ($true) {
        . $drain
        Start-Sleep -Seconds 1
        if ($null -ne $processId -and -not ((Invoke-Adb @('shell', "pidof $package || true")) -join '').Trim()) {
            Start-Sleep -Seconds 2
            . $drain
            break
        }
    }
    $logcat.Kill()
    Unregister-Event -SourceIdentifier $handler.Name

    # Everything the game prints is in the device's log, which is kept whole: the game's own log file is written
    # where the game's package keeps it (project.godot, file_logging), which the movie's package cannot write.
    Write-Output "Played for $([int]$clock.Elapsed.TotalSeconds) s; the device's log of the movie's process is $log."
    $report = @(Invoke-Adb @('logcat', '-d', '-b', 'crash', '-v', 'threadtime', '-T', $since) |
            Where-Object { ($_ -match '^\S+ \S+\s+(\d+)\s' -and $Matches[1] -eq $processId) -or $_ -match ' DEBUG ' })
    $crashed = @($report | Where-Object { $_ -match "Fatal signal .* pid $processId " }).Count -gt 0
    if ($crashed) {
        $crash = Join-Path $run 'crash.txt'
        Set-Content $crash $report -Encoding utf8
        $when = if ($null -eq $movieCode) { 'before the movie ended' } else { "as it quit, after the movie ended with $movieCode" }
        Write-Output "CRASHED: the movie's process ($processId) crashed $when. Its crash report is $crash."
        $report | Where-Object { $_ -match 'Fatal signal|Abort message|Cause:' } | Write-Output
        Write-NamedFrames $report $build $ndkBin
        exit 2
    }
    if ($null -eq $movieCode) { throw "The movie's process ($processId) ended without a crash and without the movie's last line." }
    exit $movieCode
}
catch {
    [Console]::Error.WriteLine("$($_.Exception.ToString())`n$($_.ScriptStackTrace)")
    exit 2
}
