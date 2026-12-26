# Build only the saved expedition scene. Leave the project's scene list untouched.
param(
    [Parameter(Mandatory)][ValidatePattern('^Candidate-[a-zA-Z0-9-]{1,64}$')][string]$Folder,
    [switch]$Development
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'unity_project'
$guard = Join-Path $PSScriptRoot 'quality\release.py'
& python -B -X utf8 $guard reserve $Folder
if ($LASTEXITCODE -ne 0) { throw 'Choose a fresh candidate folder under Builds.' }
$outputRoot = $root
$player = Join-Path $outputRoot "Builds\$Folder\Expedition.exe"
$scene = 'Assets/Scenes/Expedition.unity'
$cli = (Get-Command unity.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (!$cli) { $cli = Join-Path $env:USERPROFILE '.local\bin\unity.exe' }
if (!(Test-Path -LiteralPath $cli)) { throw 'Unity CLI is required to rebuild the game.' }
if (!(Test-Path -LiteralPath (Join-Path $project $scene))) { throw "Scene missing: $scene" }
if (Get-Process -Name Expedition -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $player }) {
    throw 'Close the Expedition game window before rebuilding.'
}

function Invoke-ExpeditionUnityCommand {
    $result = & $cli command @args --project-path $project --format json
    if ($LASTEXITCODE -ne 0) { throw "Unity command failed: $args $result" }
    $result | ConvertFrom-Json
}

$ownedPid = $null
Push-Location -LiteralPath $project
try {
    & $cli --version
    $state = & $cli status --project-path $project --format json | ConvertFrom-Json
    if ($state.errors.code -contains 'STATUS_NO_INSTANCES') {
        $session = & $cli open $project --batchmode --until-ready --format json | ConvertFrom-Json
        if (!$session.success) { throw $session.errors[0].message }
        $ownedPid = $session.data.launchedPid
        $state = & $cli status --project-path $project --format json | ConvertFrom-Json
    }
    if ($state.data.instances[0].state -ne 'ready') { throw 'Wait for the Unity Editor to be ready.' }
    $before = Invoke-ExpeditionUnityCommand console status
    $refresh = Invoke-ExpeditionUnityCommand asset refresh
    if ($refresh.compiling) {
        & $cli status --until-ready --project-path $project --format json | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Unity not ready after refresh' }
        $limit = [DateTime]::UtcNow.AddMinutes(5)
        do {
            Start-Sleep -Seconds 2
            if ([DateTime]::UtcNow -gt $limit) { throw 'Compilation timed out' }
            $compile = & $cli command script recompile_status --project-path $project --format json | ConvertFrom-Json
        } until ($compile.status -in 'completed','failed')
        if ($compile.failed -or $compile.compilationFailed) { throw 'Compilation failed.' }
    }
    $settings = Join-Path $project 'ProjectSettings\ProjectSettings.asset'
    $originalSettings = [IO.File]::ReadAllBytes($settings)
    $editor = Invoke-ExpeditionUnityCommand editor status
    if ($editor.sceneDirty -or $editor.playMode -ne 'stopped') {
        throw 'Save your changes and exit Play Mode before building.'
    }
    # Windows PowerShell 5.1 removes unescaped quotes from native command arguments.
    $scenes = ConvertTo-Json -InputObject @($scene) -Compress
    $options = if ($Development) { '["Development","DetailedBuildReport"]' } else { '["DetailedBuildReport"]' }
    if ($PSVersionTable.PSVersion.Major -lt 7 -or $PSNativeCommandArgumentPassing -eq 'Legacy') {
        $options = $options.Replace('"', '\"')
        $scenes = $scenes.Replace('"', '\"')
    }
    try {
        $job = Invoke-ExpeditionUnityCommand build run --target StandaloneWindows64 --scenes $scenes --options $options --output-path $player --confirm true
        if (!$job.buildId) { throw 'Unity did not queue a build.' }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $report = $null
        do {
            Start-Sleep -Seconds 3
            if ($timer.Elapsed.TotalMinutes -gt 30) { throw 'Build timed out. Check the Unity Editor log.' }
            # A domain reload can briefly disconnect the CLI during a build.
            $result = & $cli command build status --id $job.buildId --project-path $project --format json
            if ($LASTEXITCODE -ne 0) { continue }
            $report = $result | ConvertFrom-Json
            Write-Host ("Expedition {0} ({1}s)" -f $report.status, [int]$timer.Elapsed.TotalSeconds)
        } until ($report.status -in 'completed','refused','failed')
        if ($report.status -ne 'completed' -or $report.result -ne 'Succeeded' -or !(Test-Path -LiteralPath $player)) {
            throw "Unexpected build result: $($report | ConvertTo-Json -Compress)"
        }
        $candidate = (Resolve-Path -LiteralPath (Split-Path -Parent $player)).Path
        $debug = Join-Path $candidate 'zoombie_fight_BurstDebugInformation_DoNotShip'
        if (Test-Path -LiteralPath $debug) {
            $item = Get-Item -LiteralPath $debug
            if ($item.Parent.FullName -ne (Join-Path $root "Builds\$Folder") -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid debug path' }
            $scratch = Join-Path $root ('tmp\build-symbols-' + [guid]::NewGuid().ToString('N'))
            New-Item -ItemType Directory -Path $scratch -ErrorAction Stop | Out-Null
            Move-Item -LiteralPath $item.FullName -Destination $scratch
            Write-Host "Local debug output: $scratch"
        }
        Write-Host "Built $scene -> $player"
    } finally {
        # Input System may unhook its temporary preloaded asset in memory only.
        # Restore exact bytes only for this one known delta and a clean editor list.
        $prior = [Text.Encoding]::UTF8.GetString($originalSettings)
        $post = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($settings))
        if ($prior -cne $post) {
            $expected = $prior.Replace('  preloadedAssets: []', "  preloadedAssets:`n  - {fileID: -944628639613478452, guid: 2bcd2660ca9b64942af0de543d8d7100, type: 3}")
            $count = Invoke-ExpeditionUnityCommand script eval 'return UnityEditor.PlayerSettings.GetPreloadedAssets().Length;'
            if ($post -cne $expected -or $null -eq $count -or $count -ne 0) {
                throw 'Unexpected PlayerSettings change. Preserve for review.'
            }
            [IO.File]::WriteAllBytes($settings, $originalSettings)
        }
        $after = Invoke-ExpeditionUnityCommand console status
        if ($after.counts.error -gt $before.counts.error) { throw 'New Unity console errors.' }
        Write-Host "Unity console errors: $($before.counts.error) -> $($after.counts.error)"
    }
} finally {
    if ($ownedPid) {
        $current = (& $cli status --project-path $project --format json | ConvertFrom-Json).data.instances[0]
        if ($current.pid -eq $ownedPid -and $current.batchmode -and $current.state -eq 'ready') {
            & $cli close $project --format json | Out-Null
        }
    }
    Pop-Location
}


