param(
    [Parameter(Mandatory = $true)] [string] $GodotExe,
    [Parameter(Mandatory = $true)] [ValidateSet('gl_compatibility', 'mobile', 'forward_plus')] [string] $Method,
    [Parameter(Mandatory = $true)] [ValidateSet('opengl3', 'vulkan', 'd3d12')] [string] $Driver,
    [ValidateSet('baseline', 'compatibility-ao-msaa', 'mobile-msaa-ambient', 'forward-taa-ao', 'forward-taa-ssil')] [string] $Profile = 'baseline',
    [ValidateSet('low','medium','high')] [string] $Quality = 'medium',
    [ValidateSet('enabled','disabled')] [string] $VSyncMode = 'enabled',
    [int] $GpuIndex = -1,
    [ValidateSet('production','prototype')] [string] $VisualStudy,
    [switch] $Explore,
    [int] $Repeats = 1,
    [string] $Route = 'dunedin-one-way-oval-gardens',
    [string] $Camera = 'RearThreeQuarter',
    [double] $StartDistance = 280,
    [double] $PowerWkg = 1.3,
    [double] $RideMeters = 0,
    [string] $Window = '1152x648',
    [int] $ClipFrames = 45,
    [int] $VisibleRiders = 12,
    [string] $PilotCaptureList = '',
    [ValidateSet('magenta-background','hide-terrain','terrain-report','hide-far-terrain','hide-near-terrain','show-only-near-terrain','show-only-far-terrain','hide-backdrop','hide-backdrop-mid','hide-backdrop-far','disable-shadows','canopy-contact-off')] [string] $EnvironmentProbe = '',
    [string] $UserDataRoot = '',
    [double] $LandscapeFieldStart = -1,
    [double] $LandscapeFieldEnd = -1,
    [string] $StudyBackdropJson = '',
    [switch] $SkipCheckpointCaptures,
    [string] $OutputRoot = 'artifacts/graphics-architecture-v2',
    [string] $PackagedRoutesDirectory = ''
)

$ErrorActionPreference = 'Stop'
if ($Explore -and ($VisualStudy -ne 'prototype' -or $Repeats -ne 1)) { throw 'Explore needs one prototype run.' }
if (-not [string]::IsNullOrWhiteSpace($PilotCaptureList) -and $Repeats -ne 1) { throw 'Pilot capture runs require one repeat.' }
if (($LandscapeFieldStart -ge 0) -ne ($LandscapeFieldEnd -ge 0)) { throw 'LandscapeFieldStart and LandscapeFieldEnd must be supplied together.' }
if ($LandscapeFieldStart -ge 0 -and $LandscapeFieldEnd -le $LandscapeFieldStart) { throw 'LandscapeFieldEnd must be greater than LandscapeFieldStart.' }
if ($LandscapeFieldStart -ge 0 -and [string]::IsNullOrWhiteSpace($PilotCaptureList) -and $RideMeters -le 0) { throw 'Landscape field pilots require PilotCaptureList or a measured RideMeters traversal.' }
if (-not [string]::IsNullOrWhiteSpace($StudyBackdropJson)) {
    $StudyBackdropJson = (Resolve-Path -LiteralPath $StudyBackdropJson -ErrorAction Stop).Path
}
$godot = (Resolve-Path -LiteralPath $GodotExe).Path
$project = (Resolve-Path -LiteralPath 'src/IndoorCycling.Game').Path
$godotWorkingDirectory = (Get-Location).Path

function Invoke-GodotProcess {
    param(
        [Parameter(Mandatory = $true)] [string] $ExecutablePath,
        [Parameter(Mandatory = $true)] [string[]] $Arguments,
        [Parameter(Mandatory = $true)] [string] $LogPath,
        [Parameter(Mandatory = $true)] [string] $WorkingDirectory
    )
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $ExecutablePath
    $startInfo.WorkingDirectory = $WorkingDirectory
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $startInfo.ArgumentList.Add($argument) }
    $process = [System.Diagnostics.Process]::Start($startInfo)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    $log = "process_exit_code=$($process.ExitCode)`n--- stdout ---`n$stdout`n--- stderr ---`n$stderr"
    [System.IO.File]::WriteAllText($LogPath, $log)
    return $process.ExitCode
}

$userDataRootPath = ''
if (-not [string]::IsNullOrWhiteSpace($UserDataRoot)) {
    New-Item -ItemType Directory -Force -Path $UserDataRoot | Out-Null
    $userDataRootPath = (Resolve-Path -LiteralPath $UserDataRoot).Path
}
$gpuLabel = if ($GpuIndex -ge 0) { "gpu$GpuIndex" } else { 'gpu-auto' }
$powerLabel = $PowerWkg.ToString('F1',[Globalization.CultureInfo]::InvariantCulture).Replace('.','p') + 'wkg'
if ($PowerWkg -lt 0.5 -or $PowerWkg -gt 20) { throw 'PowerWkg must be between 0.5 and 20.' }
$root = Join-Path (Resolve-Path -LiteralPath $OutputRoot).Path ("{0}-{1}-{2}-{3}-{4}-{5}-{6}-{7}-{8}" -f $Method, $Driver, $Profile, $Quality, $gpuLabel, $Route, $Camera, $Window, $powerLabel)
if ($VisualStudy) { $root = Join-Path $root "$VisualStudy-$VisibleRiders-riders" }
New-Item -ItemType Directory -Force -Path $root | Out-Null
if (-not [string]::IsNullOrWhiteSpace($PackagedRoutesDirectory)) {
    $PackagedRoutesDirectory = (Resolve-Path -LiteralPath $PackagedRoutesDirectory).Path
}

if ($Method -eq 'gl_compatibility' -and $Driver -ne 'opengl3') { throw 'Compatibility requires opengl3.' }
if ($Method -ne 'gl_compatibility' -and $Driver -notin @('vulkan', 'd3d12')) { throw "$Method requires vulkan or d3d12." }
if ($Method -eq 'gl_compatibility' -and $Profile -notin @('baseline','compatibility-ao-msaa')) { throw "$Profile is only valid with its matching renderer." }
if ($Method -eq 'mobile' -and $Profile -notin @('baseline','mobile-msaa-ambient')) { throw "$Profile is only valid with its matching renderer." }
if ($Method -eq 'forward_plus' -and $Profile -notin @('baseline','forward-taa-ao','forward-taa-ssil')) { throw "$Profile is only valid with Forward+." }

for ($repeat = 1; $repeat -le $Repeats; $repeat++) {
    $name = "run-{0:D2}" -f $repeat
    $out = Join-Path $root $name
    $sandbox = if ([string]::IsNullOrWhiteSpace($userDataRootPath)) {
        Join-Path $out 'isolated-user-data'
    } else {
        Join-Path $userDataRootPath ("wodra-graphics-v2-{0}-{1}" -f $repeat, [Guid]::NewGuid().ToString('N'))
    }
    $appData = Join-Path $sandbox 'appdata'
    $localAppData = Join-Path $sandbox 'localappdata'
    $tempRoot = Join-Path $sandbox 'temp'
    New-Item -ItemType Directory -Force -Path $appData,$localAppData,$tempRoot,$out | Out-Null
    $godotUserData = Join-Path $appData 'Godot\app_userdata\Wodra'
    New-Item -ItemType Directory -Force -Path $godotUserData,(Join-Path $godotUserData 'shader_cache'),(Join-Path $godotUserData 'data') | Out-Null
    $old = @{ APPDATA=$env:APPDATA; LOCALAPPDATA=$env:LOCALAPPDATA; TEMP=$env:TEMP; TMP=$env:TMP; WODRA_REVIEW_ROOT=$env:WODRA_REVIEW_ROOT; WODRA_PACKAGED_ROUTES_DIR=$env:WODRA_PACKAGED_ROUTES_DIR }
    try {
        $env:APPDATA=$appData; $env:LOCALAPPDATA=$localAppData; $env:TEMP=$tempRoot; $env:TMP=$tempRoot
        $env:WODRA_REVIEW_ROOT=$sandbox
        if (-not [string]::IsNullOrWhiteSpace($PackagedRoutesDirectory)) { $env:WODRA_PACKAGED_ROUTES_DIR=$PackagedRoutesDirectory }
        $preflightArgs = @('--headless', '--path', $project, '--script', 'res://Tests/VerifyReviewUserData.gd')
        $preflightLog = Join-Path $out 'isolation-preflight.log'
        $preflightExitCode = Invoke-GodotProcess -ExecutablePath $godot -Arguments $preflightArgs -LogPath $preflightLog -WorkingDirectory $godotWorkingDirectory
        if ($preflightExitCode -ne 0) {
            throw "Isolated user-data preflight failed (exit $preflightExitCode); production scene was not started."
        }
        $preflightEngineLog = Join-Path $godotUserData 'logs\godot.log'
        $preflightReportedPass = (Test-Path -LiteralPath $preflightEngineLog) -and
            (Select-String -LiteralPath $preflightEngineLog -SimpleMatch 'ISOLATION PREFLIGHT PASS' -Quiet)
        if (-not $preflightReportedPass) {
            throw "Isolated user-data preflight did not report success (exit $preflightExitCode); production scene was not started. See $preflightLog and $preflightEngineLog."
        }
        $args = @('--path', $project, '--scene', 'res://Tests/RideJitterRealtimeReviewTest.tscn', '--rendering-method', $Method, '--rendering-driver', $Driver)
        if ($GpuIndex -ge 0) { $args += @('--gpu-index', "$GpuIndex") }
        $args += @('--', '--require-userdata-under', $sandbox, "--graphics-v2-profile=$Profile", "--graphics-v2-quality=$Quality", "--graphics-v2-vsync=$VSyncMode", "--graphics-v2-route=$Route", "--graphics-v2-camera=$Camera", "--graphics-v2-start-distance=$($StartDistance.ToString([Globalization.CultureInfo]::InvariantCulture))", "--graphics-v2-power-wkg=$($PowerWkg.ToString([Globalization.CultureInfo]::InvariantCulture))", "--graphics-v2-window=$Window", "--graphics-v2-clip-frames=$ClipFrames", "--bike-bench-visible-riders=$VisibleRiders", "--review-output-dir=$out")
        if ($RideMeters -gt 0) { $args += "--graphics-v2-validation-meters=$($RideMeters.ToString([Globalization.CultureInfo]::InvariantCulture))" }
        if ($VisualStudy) { $args += "--visual-study=$VisualStudy" }
        if (-not [string]::IsNullOrWhiteSpace($PilotCaptureList)) {
            $args += '--graphics-v2-pilot-capture-only'
            $args += "--graphics-v2-pilot-captures=$PilotCaptureList"
        }
        if (-not [string]::IsNullOrWhiteSpace($EnvironmentProbe)) { $args += "--graphics-v2-environment-probe=$EnvironmentProbe" }
        if ($LandscapeFieldStart -ge 0) {
            $args += "--graphics-v2-landscape-field-start=$($LandscapeFieldStart.ToString([Globalization.CultureInfo]::InvariantCulture))"
            $args += "--graphics-v2-landscape-field-end=$($LandscapeFieldEnd.ToString([Globalization.CultureInfo]::InvariantCulture))"
        }
        if (-not [string]::IsNullOrWhiteSpace($StudyBackdropJson)) {
            $args += "--graphics-v2-study-backdrop-json=$StudyBackdropJson"
        }
        if ($SkipCheckpointCaptures) { $args += '--graphics-v2-skip-checkpoint-captures' }
        if ($Explore) { $args += "--explore-visual-study" }
        Write-Host "[$Method/$Driver/$Profile/$Quality/vsync=$VSyncMode] repeat $repeat/$Repeats -> $out"
        $processTimer = [System.Diagnostics.Stopwatch]::StartNew()
        $launcherLog = Join-Path $out 'launcher.log'
        $exitCode = Invoke-GodotProcess -ExecutablePath $godot -Arguments $args -LogPath $launcherLog -WorkingDirectory $godotWorkingDirectory
        $processTimer.Stop()
        if ($exitCode -ne 0) { throw "Godot exited $exitCode; see $launcherLog." }
        $metadataPath = Join-Path $out 'metadata.txt'
        if (!(Test-Path $metadataPath) -or !(Select-String -Path $metadataPath -SimpleMatch 'renderer=')) { throw "Missing renderer metadata; see $(Join-Path $out 'launcher.log')." }
        $metadata = Get-Content $metadataPath -Raw
        $expected = switch ($Method) { 'gl_compatibility' {'gl_compatibility'} 'mobile' {'mobile'} 'forward_plus' {'forward_plus'} }
        if ($metadata -notmatch "(?m)^renderer=$([regex]::Escape($expected))\r?$") { throw "Renderer fallback/mismatch. Expected $expected; metadata: $metadataPath" }
        if ($metadata -notmatch "(?m)^driver=$([regex]::Escape($Driver))\r?$") { throw "Backend mismatch. Expected $Driver; metadata: $metadataPath" }
        $engineLog = Join-Path $godotUserData 'logs\godot.log'
        $passMarkers = @('[RideJitterReview] PASS', '[ProductionSceneryRide] PASS', '[VegetationPilotCapture] PASS')
        $reviewPassed = $false
        for ($attempt = 0; $attempt -lt 10 -and -not $reviewPassed; $attempt++) {
            foreach ($marker in $passMarkers) {
                if ((Test-Path -LiteralPath $launcherLog) -and
                    (Select-String -LiteralPath $launcherLog -SimpleMatch $marker -Quiet)) {
                    $reviewPassed = $true
                    break
                }
                if ((Test-Path -LiteralPath $engineLog) -and
                    (Select-String -LiteralPath $engineLog -SimpleMatch $marker -Quiet)) {
                    $reviewPassed = $true
                    break
                }
            }
            if (-not $reviewPassed) { Start-Sleep -Milliseconds 200 }
        }
        if (-not $reviewPassed) {
            throw "RideScreen did not report PASS; see $launcherLog."
        }
        "benchmark_process_seconds=$($processTimer.Elapsed.TotalSeconds.ToString('F2',[Globalization.CultureInfo]::InvariantCulture))" | Set-Content -Encoding utf8 (Join-Path $out 'launcher-timing.txt')
        Write-Host "PASS $Method/$Driver/$Profile/$Quality/vsync=$VSyncMode $($metadata -split "`r?`n" | Where-Object { $_ -match '^(gpu|actual_window|actual_viewport|vsync)=' } | Join-String -Separator '; ')"
    }
    finally {
        foreach ($key in $old.Keys) { if ($null -eq $old[$key]) { Remove-Item "Env:$key" -ErrorAction SilentlyContinue } else { Set-Item "Env:$key" $old[$key] } }
    }
}
