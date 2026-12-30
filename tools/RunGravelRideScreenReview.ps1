param(
    [Parameter(Mandatory = $true)]
    [string] $GodotExe,
    [string] $ScenePath = 'res://Tests/GravelRideScreenReviewTest.tscn',
    [switch] $FullLap,
    [switch] $Headless,
    [switch] $ForceWindowsDisplay,
    [switch] $VisualCheckpoints
)

$ErrorActionPreference = 'Stop'
$godot = (Resolve-Path -LiteralPath $GodotExe).Path
$project = (Resolve-Path -LiteralPath 'src/IndoorCycling.Game').Path
$reviewRoot = Join-Path $env:TEMP ('WodraGravelReview-' + [guid]::NewGuid().ToString('N'))
$appData = Join-Path $reviewRoot 'appdata'
$localAppData = Join-Path $reviewRoot 'localappdata'
$tempRoot = Join-Path $reviewRoot 'temp'
New-Item -ItemType Directory -Path $appData, $localAppData, $tempRoot | Out-Null

$old = @{
    APPDATA = $env:APPDATA
    LOCALAPPDATA = $env:LOCALAPPDATA
    TEMP = $env:TEMP
    TMP = $env:TMP
    WODRA_REVIEW_ROOT = $env:WODRA_REVIEW_ROOT
    WODRA_REVIEW_OUTPUT = $env:WODRA_REVIEW_OUTPUT
    WODRA_GRAVEL_FULL_LAP = $env:WODRA_GRAVEL_FULL_LAP
    WODRA_GRAVEL_VISUAL_CHECKPOINTS = $env:WODRA_GRAVEL_VISUAL_CHECKPOINTS
}

function Invoke-GodotProcess {
    param(
        [Parameter(Mandatory = $true)] [string[]] $Arguments,
        [Parameter(Mandatory = $true)] [string] $StdoutPath,
        [Parameter(Mandatory = $true)] [string] $StderrPath,
        [int] $TimeoutMilliseconds = 120000
    )

    $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $godot
    $startInfo.WorkingDirectory = $project
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $startInfo.ArgumentList.Add($argument) }
    $process = [System.Diagnostics.Process]::new()
    $process.StartInfo = $startInfo
    if (-not $process.Start()) { throw "Could not start Godot process: $($Arguments -join ' ')" }
    $stdoutRead = $process.StandardOutput.ReadToEndAsync()
    $stderrRead = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit($TimeoutMilliseconds)
    if ($timedOut) {
        $process.Kill($true)
        $process.WaitForExit()
    }
    $stdoutRead.GetAwaiter().GetResult() | Set-Content -LiteralPath $StdoutPath -Encoding utf8 -NoNewline
    $stderrRead.GetAwaiter().GetResult() | Set-Content -LiteralPath $StderrPath -Encoding utf8 -NoNewline
    $process.WaitForExit()
    return [pscustomobject]@{ ExitCode = $process.ExitCode; TimedOut = $timedOut }
}

try {
    $env:APPDATA = $appData
    $env:LOCALAPPDATA = $localAppData
    $env:TEMP = $tempRoot
    $env:TMP = $tempRoot
    $env:WODRA_REVIEW_ROOT = $reviewRoot
    $env:WODRA_REVIEW_OUTPUT = Join-Path $reviewRoot 'artifacts'
    $env:WODRA_GRAVEL_FULL_LAP = if ($FullLap) { '1' } else { '0' }
    $env:WODRA_GRAVEL_VISUAL_CHECKPOINTS = if ($VisualCheckpoints) { '1' } else { '0' }
    New-Item -ItemType Directory -Path $env:WODRA_REVIEW_OUTPUT | Out-Null

    $preflight = @('--headless', '--path', $project, '--script', 'res://Tests/VerifyReviewUserData.gd')
    $preflightResult = Invoke-GodotProcess -Arguments $preflight `
        -StdoutPath (Join-Path $reviewRoot 'preflight.stdout.log') `
        -StderrPath (Join-Path $reviewRoot 'preflight.stderr.log')
    if ($preflightResult.TimedOut -or $preflightResult.ExitCode -ne 0) {
        throw "Isolated user-data preflight failed (exit $($preflightResult.ExitCode), timedOut=$($preflightResult.TimedOut)); production scene was not started. Logs: $reviewRoot"
    }

    # Standard Godot imports (models, textures, fonts) are project cache files;
    # generate them only after the disposable app-data environment is active.
    $importResult = Invoke-GodotProcess -Arguments @('--headless', '--editor', '--path', $project, '--import', '--quit') `
        -StdoutPath (Join-Path $reviewRoot 'import.stdout.log') `
        -StderrPath (Join-Path $reviewRoot 'import.stderr.log') -TimeoutMilliseconds 300000
    if ($importResult.TimedOut -or $importResult.ExitCode -ne 0) {
        throw "Godot project import failed (exit $($importResult.ExitCode), timedOut=$($importResult.TimedOut)); production scene was not started. Logs: $reviewRoot"
    }

    $reviewLog = Join-Path $reviewRoot 'gravel-review.log'
    $stdoutLog = Join-Path $reviewRoot 'gravel-review.stdout.log'
    $stderrLog = Join-Path $reviewRoot 'gravel-review.stderr.log'
    $processInfoPath = Join-Path $reviewRoot 'gravel-review.process.json'
    $sceneArgs = @('--path', $project, '--scene', $ScenePath, '--log-file', $reviewLog)
    if ($Headless) { $sceneArgs = @('--headless') + $sceneArgs }
    if ($ForceWindowsDisplay) { $sceneArgs = @('--display-driver', 'windows', '--rendering-driver', 'opengl3') + $sceneArgs }
    # The production review sequentially loads road, gravel, and velodrome environments.
    # Keep the process bound generous enough for cold or busy Windows runners, while
    # still terminating a genuinely stuck scene and preserving its diagnostics.
    $sceneTimeoutMilliseconds = 240000
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $godot
    $startInfo.WorkingDirectory = $project
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($argument in $sceneArgs) { $startInfo.ArgumentList.Add($argument) }
    $startInfo.Environment['APPDATA'] = $appData
    $startInfo.Environment['LOCALAPPDATA'] = $localAppData
    $startInfo.Environment['TEMP'] = $tempRoot
    $startInfo.Environment['TMP'] = $tempRoot
    $processStartedUtc = [DateTimeOffset]::UtcNow
    $sceneProcess = [System.Diagnostics.Process]::new()
    $sceneProcess.StartInfo = $startInfo
    $processMetadata = [ordered]@{
        executable = $godot
        arguments = @($sceneArgs)
        workingDirectory = $project
        appData = $appData
        localAppData = $localAppData
        temp = $tempRoot
        timeoutMilliseconds = $sceneTimeoutMilliseconds
        startedUtc = $processStartedUtc.ToString('O')
    }
    $processMetadata | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $processInfoPath -Encoding utf8
    if (-not $sceneProcess.Start()) { throw "Could not start Godot production-scene review; process metadata: $processInfoPath" }
    $processMetadata.processId = $sceneProcess.Id
    $stdoutRead = $sceneProcess.StandardOutput.ReadToEndAsync()
    $stderrRead = $sceneProcess.StandardError.ReadToEndAsync()
    $sceneTimedOut = -not $sceneProcess.WaitForExit($sceneTimeoutMilliseconds)
    if ($sceneTimedOut) {
        # A missing or unloadable Godot C# scene script used to leave the editor
        # running until the hosted job timed out. Stop only the process tree
        # started above and preserve its captured output for diagnosis.
        $sceneProcess.Kill($true)
        $sceneProcess.WaitForExit()
    }
    $stdoutText = $stdoutRead.GetAwaiter().GetResult()
    $stderrText = $stderrRead.GetAwaiter().GetResult()
    $stdoutText | Set-Content -LiteralPath $stdoutLog -Encoding utf8 -NoNewline
    $stderrText | Set-Content -LiteralPath $stderrLog -Encoding utf8 -NoNewline
    $sceneProcess.WaitForExit()
    $processMetadata.exitCode = $sceneProcess.ExitCode
    $processMetadata.timedOut = $sceneTimedOut
    $processMetadata.elapsedMilliseconds = [int64]([DateTimeOffset]::UtcNow - $processStartedUtc).TotalMilliseconds
    $processMetadata.stdoutBytes = [System.Text.Encoding]::UTF8.GetByteCount($stdoutText)
    $processMetadata.stderrBytes = [System.Text.Encoding]::UTF8.GetByteCount($stderrText)
    $processMetadata.reviewLogBytes = if (Test-Path -LiteralPath $reviewLog) {
        (Get-Item -LiteralPath $reviewLog).Length
    } else { 0 }
    $processMetadata | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $processInfoPath -Encoding utf8
    if ($sceneTimedOut -or $sceneProcess.ExitCode -ne 0) {
        foreach ($path in @($processInfoPath, $reviewLog, $stdoutLog, $stderrLog)) {
            if (Test-Path -LiteralPath $path) {
                Write-Output "--- $path ---"
                if ($path -eq $processInfoPath) { Get-Content -LiteralPath $path | Write-Output }
                else { Get-Content -LiteralPath $path -Tail 180 | Write-Output }
            }
        }
        if ($sceneTimedOut) {
            throw "Gravel production-scene review timed out after $($sceneTimeoutMilliseconds / 1000) seconds; logs: $reviewLog, $stdoutLog, $stderrLog; artifacts: $env:WODRA_REVIEW_OUTPUT"
        }
        throw "Gravel production-scene review failed (exit $($sceneProcess.ExitCode)); logs: $reviewLog, $stdoutLog, $stderrLog; artifacts: $env:WODRA_REVIEW_OUTPUT"
    }

    # The workflow contract consumes the wrapper's output, while Godot's full
    # process output is retained in a separate file for reliable diagnostics.
    # Surface the actual passing assertions here and fail if the process exited
    # cleanly without reporting either the assertion count or route transition.
    $passSummary = @($stdoutText -split '\r?\n' |
        Where-Object { $_ -match '^\[GravelRideScreenReview\] PASS \d+ production assertions;' })
    $routeTransition = @($stdoutText -split '\r?\n' |
        Where-Object { $_ -match '\[GravelRideScreenReview\] PASS: road.*gravel.*velodrome.*road' })
    if ($passSummary.Count -eq 0 -or $routeTransition.Count -eq 0 -or $stdoutText -match 'SCRIPT ERROR:|\[GravelRideScreenReview\] FAIL:') {
        foreach ($path in @($processInfoPath, $reviewLog, $stdoutLog, $stderrLog)) {
            if (Test-Path -LiteralPath $path) {
                Write-Output "--- $path ---"
                if ($path -eq $processInfoPath) { Get-Content -LiteralPath $path | Write-Output }
                else { Get-Content -LiteralPath $path -Tail 180 | Write-Output }
            }
        }
        throw "Gravel production-scene review exited with code 0 but did not report required assertions and route transition; logs: $reviewLog, $stdoutLog, $stderrLog; artifacts: $env:WODRA_REVIEW_OUTPUT"
    }
    Write-Output $passSummary[-1]
    Write-Output $routeTransition[-1]
    Write-Host "Gravel review artifacts: $env:WODRA_REVIEW_OUTPUT"
    Write-Host "Disposable user data: $reviewRoot"
}
finally {
    foreach ($name in $old.Keys) {
        if ($null -eq $old[$name]) { Remove-Item "Env:$name" -ErrorAction SilentlyContinue }
        else { Set-Item "Env:$name" $old[$name] }
    }
}
