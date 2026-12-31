using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

/// <summary>Real-time RideScreen frame and camera sampler for issue #93.</summary>
public partial class RideJitterRealtimeReviewTest : Node
{
    private readonly StringBuilder _csv = new("phase,elapsed_s,delta_ms,process_ms,physics_ms,distance_m,speed_kph,cadence_rpm,rider_x,rider_y,rider_z,camera_x,camera_y,camera_z,desired_x,desired_y,desired_z,look_x,look_y,look_z,camera_distance,bounds_x,bounds_y,bounds_z,bounds_w,bounds_h,bounds_d,safe_x,safe_y,safe_w,safe_h,stable_w,stable_h,stable_d,crank_phase,sampling_enabled,camera_view,clearance,draw_calls,render_objects,video_mem_bytes,render_cpu_ms,render_gpu_ms,render_primitives,wall_frame_ms,system_working_set_bytes,private_commit_bytes,scenery_update_ms,ambient_build_ms,ambient_update_ms,rider_presentation_ms,ambient_following_ms,ambient_clearance_ms\n");
    private Process? _memoryProcess;
    private ulong _lastMemorySampleUsec;
    private long _systemWorkingSetBytes;
    private long _privateCommitBytes;
    private long _lastAllocatedBytes;
    private int _lastGen0Collections;
    private int _lastGen1Collections;
    private int _lastGen2Collections;
    private double? _lastTotalCpuMs;
    private double? _processCpuPercent;
    private ulong _lastCpuSampleUsec;
    private ulong _lastSceneCountersUsec;
    private RideWorldDiagnostic? _sceneCounters;
    private RideFramePacingRecorder? _framePacingRecorder;
    private double? _lastSamplingOverheadMs;
    private RideSessionNode? _session;
    private RideWorldView? _world;
    private HudController? _hud;
    private Node? _rideScreen;
    private string _graphicsProfile = "baseline";
    private string _graphicsQuality = "medium";
    private string _routeId = "dunedin-one-way-oval-gardens";
    private string _cameraView = nameof(RiderCameraView.RearThreeQuarter);
    private double _routeLengthMeters;
    private double _requestedStartDistanceMeters;
    private double _captureDistanceMeters;
    private string _phase = "setup";
    private bool _recording;
    private bool _continuousValidation;
    private ulong _startedAt;
    private ulong _lastFrameAt;
    private double _sceneSetupMs;
    private double _routeLoadMs;
    private double _warmupMs;
    private int _warmupFrames;
    private (long? Mesh, long? Surface, long? Draw, long? Specialization) _pipelineAtProcessStart;
    private (long? Mesh, long? Surface, long? Draw, long? Specialization) _pipelineAfterRouteLoad;
    private (long? Mesh, long? Surface, long? Draw, long? Specialization) _pipelineAfterWarmup;

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        try
        {
            var sceneSetupStarted = Time.GetTicksUsec();
            _pipelineAtProcessStart = CapturePipelineCompilationCounts();
            var args = OS.GetCmdlineUserArgs();
            var studyArg = args.FirstOrDefault(arg => arg.StartsWith("--visual-study=", StringComparison.Ordinal));
            var study = studyArg?.Split('=', 2)[1];
            var vsyncArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-vsync=", StringComparison.Ordinal));
            var requestedVsync = vsyncArg?.Split('=', 2)[1].ToLowerInvariant() ?? "enabled";
            var vsyncMode = requestedVsync switch
            {
                "enabled" => DisplayServer.VSyncMode.Enabled,
                "disabled" => DisplayServer.VSyncMode.Disabled,
                _ => throw new ArgumentOutOfRangeException(nameof(vsyncArg), requestedVsync,
                    "Graphics review VSync must be enabled or disabled.")
            };
            var windowArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-window=", StringComparison.Ordinal));
            var reviewWindowSize = windowArg is null ? new Vector2I(1152, 648) : ParseWindowSize(windowArg.Split('=', 2)[1]);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(reviewWindowSize);
            DisplayServer.WindowSetVsyncMode(vsyncMode);
            // The game normally renders 3D at its 1152x648 design viewport and
            // stretches 2D UI. For the explicit high-resolution benchmark, move
            // the root window's scale base with the physical window so 3D really
            // renders at the requested pixel dimensions.
            var rootWindow = GetWindow();
            if (reviewWindowSize != new Vector2I(1152, 648)) rootWindow.ContentScaleSize = reviewWindowSize;
            var outputArg = args.FirstOrDefault(arg => arg.StartsWith("--review-output-dir=", StringComparison.Ordinal));
            var output = outputArg is null
                ? Path.Combine(ProjectSettings.GlobalizePath("res://../.."), "artifacts", "jitter-issue-93", "realtime-review-issue93-fix")
                : Path.GetFullPath(outputArg.Split('=', 2)[1]);
            var riderCountArg = args.FirstOrDefault(arg => arg.StartsWith("--bike-bench-visible-riders=", StringComparison.Ordinal));
            var requestedRiderCount = riderCountArg is null ? 12
                : int.Parse(riderCountArg.Split('=', 2)[1], CultureInfo.InvariantCulture);
            var powerArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-power-wkg=", StringComparison.Ordinal));
            var requestedPowerWkg = powerArg is null ? 1.3
                : double.Parse(powerArg.Split('=', 2)[1], CultureInfo.InvariantCulture);
            var profileArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-profile=", StringComparison.Ordinal));
            _graphicsProfile = profileArg?.Split('=', 2)[1] ?? "baseline";
            var routeArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-route=", StringComparison.Ordinal));
            _routeId = routeArg?.Split('=', 2)[1] ?? _routeId;
            var qualityArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-quality=", StringComparison.Ordinal));
            var graphicsQuality = RouteSceneryLayer.NormalizeQuality(qualityArg?.Split('=', 2)[1]
                ?? GameBootstrap.Settings.GraphicsQuality);
            _graphicsQuality = graphicsQuality;
            var validationRideArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-validation-meters=", StringComparison.Ordinal));
            var validationRideMeters = validationRideArg is null ? 0d
                : double.Parse(validationRideArg.Split('=', 2)[1], CultureInfo.InvariantCulture);
            var skipCheckpointCaptures = args.Contains("--graphics-v2-skip-checkpoint-captures", StringComparer.Ordinal);
            var cameraArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-camera=", StringComparison.Ordinal));
            _cameraView = cameraArg?.Split('=', 2)[1] ?? _cameraView;
            var startDistanceArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-start-distance=", StringComparison.Ordinal));
            var startDistanceMeters = startDistanceArg is null ? 280d
                : double.Parse(startDistanceArg.Split('=', 2)[1], CultureInfo.InvariantCulture);
            _requestedStartDistanceMeters = startDistanceMeters;
            var pilotCapturesArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-pilot-captures=", StringComparison.Ordinal));
            var pilotCaptures = pilotCapturesArg is null ? Array.Empty<(string Name, double DistanceMeters)>()
                : pilotCapturesArg.Split('=', 2)[1].Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(value =>
                    {
                        var fields = value.Split(':', 2);
                        if (fields.Length != 2 || string.IsNullOrWhiteSpace(fields[0]))
                            throw new ArgumentException($"Invalid pilot capture '{value}'. Expected name:distanceMeters.");
                        var distance = double.Parse(fields[1], CultureInfo.InvariantCulture);
                        if (!double.IsFinite(distance) || distance < 0)
                            throw new ArgumentOutOfRangeException(nameof(pilotCapturesArg), value,
                                "Pilot capture distance must be a finite non-negative route chainage.");
                        return (fields[0], distance);
                    }).ToArray();
            var landscapeStartArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-landscape-field-start=", StringComparison.Ordinal));
            var landscapeEndArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-landscape-field-end=", StringComparison.Ordinal));
            var studyBackdropArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-study-backdrop-json=", StringComparison.Ordinal));
            var studyBackdropPath = studyBackdropArg is null ? null
                : Path.GetFullPath(studyBackdropArg.Split('=', 2)[1]);
            if (studyBackdropPath is not null && !File.Exists(studyBackdropPath))
                throw new FileNotFoundException("Environmental study backdrop JSON was not found.", studyBackdropPath);
            if ((landscapeStartArg is null) != (landscapeEndArg is null))
                throw new ArgumentException("Landscape field pilot needs both a start and end distance.");
            var landscapeFieldStart = landscapeStartArg is null ? (double?)null
                : double.Parse(landscapeStartArg.Split('=', 2)[1], CultureInfo.InvariantCulture);
            var landscapeFieldEnd = landscapeEndArg is null ? (double?)null
                : double.Parse(landscapeEndArg.Split('=', 2)[1], CultureInfo.InvariantCulture);
            var environmentProbeArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-environment-probe=", StringComparison.Ordinal));
            var environmentProbe = environmentProbeArg?.Split('=', 2)[1];
            if (landscapeFieldStart is not null && pilotCaptures.Length == 0 && validationRideMeters <= 0)
                throw new ArgumentException("Landscape field pilots need either pilot captures or a measured production traversal.");
            if (pilotCaptures.Length > 0 && !args.Contains("--graphics-v2-pilot-capture-only", StringComparer.Ordinal))
                throw new ArgumentException("A pilot capture list requires --graphics-v2-pilot-capture-only.");
            var clipFramesArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-clip-frames=", StringComparison.Ordinal));
            var clipFrameCount = clipFramesArg is null ? 90
                : int.Parse(clipFramesArg.Split('=', 2)[1], CultureInfo.InvariantCulture);
            if (requestedRiderCount < 1 || requestedRiderCount > 32)
                throw new ArgumentOutOfRangeException(nameof(requestedRiderCount), "Specify between 1 and 32 total riders.");
            if (requestedPowerWkg is < 0.5 or > 20)
                throw new ArgumentOutOfRangeException(nameof(requestedPowerWkg), "Specify 0.5 to 20.0 W/kg for the isolated dummy trainer.");
            if (clipFrameCount < 0 || clipFrameCount > 300)
                throw new ArgumentOutOfRangeException(nameof(clipFrameCount), "Specify 0 to 300 motion frames.");
            Directory.CreateDirectory(output);
            var screen = GD.Load<PackedScene>("res://Scenes/RideScreen.tscn").Instantiate();
            _rideScreen = screen;
            AddChild(screen);
            ApplyGraphicsProfile(screen, _graphicsProfile);
            await Settle(30);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(reviewWindowSize);
            DisplayServer.WindowSetVsyncMode(vsyncMode);
            await Settle(30);
            var mainWindow = GetWindow();
            var viewportSize = screen.GetViewport().GetVisibleRect().Size;
            var actualWindowSize = DisplayServer.WindowGetSize();
            var expectedViewportSize = new Vector2(reviewWindowSize.X, reviewWindowSize.Y);
            if (actualWindowSize != reviewWindowSize || viewportSize != expectedViewportSize)
                throw new InvalidOperationException($"Benchmark needs a matched {reviewWindowSize} window and viewport; actual window={actualWindowSize}, viewport={viewportSize}, content scale={mainWindow.ContentScaleFactor}, final transform={screen.GetViewport().GetFinalTransform()}.");
            RenderingServer.ViewportSetMeasureRenderTime(screen.GetViewport().GetViewportRid(), true);

            GameBootstrap.Settings.DebugModeEnabled = true;
            GameBootstrap.Settings.GraphicsQuality = graphicsQuality;
            GameBootstrap.Settings.DummyTrainer.Mode = "W/kg";
            GameBootstrap.Settings.DummyTrainer.WattsPerKg = requestedPowerWkg;
            GameBootstrap.Settings.Recording.OutputFolder = Path.Combine(output, "fit");
            GameBootstrap.Settings.DummyTrainer.CadenceRpm = 85;
            GameBootstrap.ConfigureFakeTrainerMode();
            _session = screen.GetNode<RideSessionNode>("RideSessionNode");
            _world = screen.GetNode<RideWorldView>("RideWorldView");
            _world.AiRiderTargetCount = requestedRiderCount - 1;
            _world.AiRiderMaximumCount = requestedRiderCount - 1;
            var selectedRoute = RouteCatalog.GetById(_routeId)
                ?? throw new InvalidOperationException($"Unknown graphics review route: {_routeId}.");
            _routeLengthMeters = selectedRoute.DistanceMeters;
            _sceneSetupMs = (Time.GetTicksUsec() - sceneSetupStarted) / 1000d;
            var routeLoadStarted = Time.GetTicksUsec();
            if (!await _session.StartTrainerSessionAsync(selectedRoute))
                throw new InvalidOperationException($"Could not start production RideScreen on route {_routeId}.");
            _routeLoadMs = (Time.GetTicksUsec() - routeLoadStarted) / 1000d;
            _pipelineAfterRouteLoad = CapturePipelineCompilationCounts();
            var hud = screen.GetNode<HudController>("HudController");
            _hud = hud;
            hud.Show();
            hud.SetDebugDisplayEnabled(true);
            foreach (var window in screen.GetNode<StartPanelController>("StartPanel").GetChildren())
                if (window is Window popup) popup.Hide();
            screen.GetNode<StartPanelController>("StartPanel").Hide();
            if (!Enum.TryParse<RiderCameraView>(_cameraView, true, out var requestedCameraView))
                throw new ArgumentOutOfRangeException(nameof(_cameraView), _cameraView, "Unknown production RideScreen inspection camera.");
            _session.JumpToRouteDistance(startDistanceMeters.ToString("F0", CultureInfo.InvariantCulture));
            _session.ConfirmDebugDistanceJump();
            hud.HideDebugJumpConfirmation();
            hud.SetRecordingState(false, false);
            _world.SelectCameraInspectionView(requestedCameraView);
            hud.SetStatus(string.Empty);
            if (pilotCaptures.Length > 0)
            {
                if (landscapeFieldStart is { } fieldStart && landscapeFieldEnd is { } fieldEnd)
                {
                    if (fieldStart < 0 || fieldEnd <= fieldStart || fieldEnd > _routeLengthMeters)
                        throw new ArgumentOutOfRangeException(nameof(landscapeFieldStart),
                            $"Landscape field range must fit the selected route 0–{_routeLengthMeters:F0} m.");
                    var routeReadyFrames = 0;
                    while (routeReadyFrames < 600 && (_world.RouteGeometry is null
                           || _world.GetNodeOrNull<Node3D>("RouteGeometry") is null))
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        routeReadyFrames++;
                    }
                    if (_world.RouteGeometry is null || _world.GetNodeOrNull<Node3D>("RouteGeometry") is null)
                        throw new TimeoutException($"Route geometry did not become available for the landscape pilot after {routeReadyFrames} frames.");
                    ApplyLandscapeFieldPilot(selectedRoute, fieldStart, fieldEnd, studyBackdropPath);
                    ApplyEnvironmentProbe(_world, environmentProbe);
                }
                await CaptureVegetationPilotLocations(output, pilotCaptures, requestedCameraView);
                WriteMetadata(output, screen, mainWindow, requestedRiderCount, _graphicsProfile);
                GD.Print($"[VegetationPilotCapture] PASS route={_routeId} locations={pilotCaptures.Length} " +
                    $"quality={graphicsQuality} renderer={RenderingServer.GetCurrentRenderingMethod()} " +
                    $"driver={RenderingServer.GetCurrentRenderingDriverName()} output={output}");
                await ShutdownAndQuit(0);
                return;
            }
            if (landscapeFieldStart is { } performanceFieldStart && landscapeFieldEnd is { } performanceFieldEnd)
            {
                if (performanceFieldStart < 0 || performanceFieldEnd <= performanceFieldStart
                    || performanceFieldEnd > _routeLengthMeters)
                    throw new ArgumentOutOfRangeException(nameof(landscapeFieldStart),
                        $"Landscape field range must fit the selected route 0–{_routeLengthMeters:F0} m.");
                var routeReadyFrames = 0;
                while (routeReadyFrames < 600 && (_world.RouteGeometry is null
                       || _world.GetNodeOrNull<Node3D>("RouteGeometry") is null))
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    routeReadyFrames++;
                }
                if (_world.RouteGeometry is null || _world.GetNodeOrNull<Node3D>("RouteGeometry") is null)
                    throw new TimeoutException($"Route geometry did not become available for the landscape field traversal after {routeReadyFrames} frames.");
                ApplyLandscapeFieldPilot(selectedRoute, performanceFieldStart, performanceFieldEnd, studyBackdropPath);
            }
            ApplyEnvironmentProbe(_world, environmentProbe);
            var targetDistance = startDistanceMeters + 80;
            var warmupStarted = Time.GetTicksUsec();
            while (_warmupFrames < 3600 &&
                   (_session.CurrentRideState.DistanceMeters < targetDistance || (study is null && _session.CurrentRideState.VirtualSpeedKph < 18)))
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _warmupFrames++;
            }
            _warmupMs = (Time.GetTicksUsec() - warmupStarted) / 1000d;
            _pipelineAfterWarmup = CapturePipelineCompilationCounts();
            if (_session.CurrentRideState.DistanceMeters < targetDistance ||
                (study is null && _session.CurrentRideState.VirtualSpeedKph is (< 18 or > 23)))
            {
                if (study != "production" || _session.CurrentRideState.DistanceMeters <= startDistanceMeters)
                throw new InvalidOperationException($"Warmup missed route section/speed: route={_routeId}, distance={_session.CurrentRideState.DistanceMeters:F1}m target={targetDistance:F1}m, speed={_session.CurrentRideState.VirtualSpeedKph:F1}km/h.");
                GD.Print($"[ProductionSceneryRide] warmup continued from { _session.CurrentRideState.DistanceMeters:F1}m at {_session.CurrentRideState.VirtualSpeedKph:F1}km/h after the time-capped setup window.");
            }

            var riders = FindAll<CyclistVisual>(_world).ToArray();
            if (riders.Length < requestedRiderCount || riders.Any(rider => !rider.UsesImportedModel))
                throw new InvalidOperationException($"Expected at least {requestedRiderCount} imported production riders; found {riders.Length} riders, imported={riders.Count(r => r.UsesImportedModel)}.");
            // The production route can add pacers as well as local AI riders. Keep
            // the player first and hide extras so the requested render load is exact.
            foreach (var rider in riders.Skip(requestedRiderCount)) rider.Visible = false;
            var visibleRiders = riders.Where(rider => rider.Visible).ToArray();
            var screenIndex = DisplayServer.WindowGetCurrentScreen();
            _memoryProcess = Process.GetCurrentProcess();
            SampleProcessMemory(true);
            GD.Print($"[RideJitterReview] route={_session.CurrentRoute?.Id} profile={_graphicsProfile} camera={requestedCameraView} visibleRiderCount={visibleRiders.Length} totalRiderNodes={riders.Length} window={DisplayServer.WindowGetSize()} viewport={screen.GetViewport().GetVisibleRect().Size} contentScale={mainWindow.ContentScaleFactor} finalTransform={screen.GetViewport().GetFinalTransform()} windowMode={DisplayServer.WindowGetMode()} screen={screenIndex} refreshHz={DisplayServer.ScreenGetRefreshRate(screenIndex)} requestedVsync={requestedVsync} vsync={DisplayServer.WindowGetVsyncMode()} renderer={RenderingServer.GetCurrentRenderingMethod()} driver={RenderingServer.GetCurrentRenderingDriverName()} cpu={OS.GetName()} {OS.GetProcessorName()} gpu={RenderingServer.GetVideoAdapterName()} videoMemoryBytes={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed)}");

            // Save matched in-game review media outside the measured intervals.
            hud.SetDebugDisplayEnabled(false);
            hud.SetStatus(string.Empty);
            await Settle(12);
            _captureDistanceMeters = _session.CurrentRideState.DistanceMeters;
            if (study == "prototype" && landscapeFieldStart is null)
            {
                // Allow new camera transforms and vegetation instances to reach the render
                // server while keeping the simulation, animation and chase pose identical.
                var tree = GetTree();
                tree.Paused = true;
                try
                {
                    await CaptureStudyViews(output, "before");
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var activeRoute = _session.CurrentRoute
                        ?? throw new InvalidOperationException("The scenery study has no active route definition.");
                    var sectionStart = Math.Max(0, _session.CurrentRideState.DistanceMeters - 235);
                    var sectionEnd = Math.Min(_world.RouteGeometry!.LengthMeters, sectionStart + 450);
                    new RouteSceneryLayer(_world, activeRoute, _graphicsProfile, sectionStart, sectionEnd).Apply();
                    File.WriteAllText(Path.Combine(output, "art-setup-ms.txt"), timer.Elapsed.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture));
                    await CaptureStudyViews(output, "after");
                }
                finally { tree.Paused = false; }
            }
            else CaptureViewport(screen.GetViewport(), Path.Combine(output, $"ride-screen-{_graphicsProfile}.png"));
            hud.SetDebugDisplayEnabled(true);
            await Settle(12);

            if (validationRideMeters > 0)
            {
                if (validationRideMeters > 50000)
                    throw new ArgumentOutOfRangeException(nameof(validationRideMeters), "A production scenery validation ride is capped at 50 km.");
                var validationStart = _session.CurrentRideState.DistanceMeters;
                var validationEnd = validationStart + validationRideMeters;
                var sceneryCheckpoints = !skipCheckpointCaptures && _routeId == "signal-hill-big-easy-mtb"
                    ? new[] { 350d, 430d, 455d, 520d }
                    : Array.Empty<double>();
                var savedCheckpoints = new HashSet<int>();
                _phase = "continuous-production-ride";
                _startedAt = Time.GetTicksUsec();
                _lastFrameAt = _startedAt;
                _continuousValidation = true;
                _framePacingRecorder = new RideFramePacingRecorder();
                _lastAllocatedBytes = GC.GetTotalAllocatedBytes(precise: false);
                _lastGen0Collections = GC.CollectionCount(0);
                _lastGen1Collections = GC.CollectionCount(1);
                _lastGen2Collections = GC.CollectionCount(2);
                _sceneCounters = _world.GetDiagnosticState();
                _lastSceneCountersUsec = _startedAt;
                _lastCpuSampleUsec = _startedAt;
                _lastTotalCpuMs = _memoryProcess?.TotalProcessorTime.TotalMilliseconds;
                _recording = true;
                GD.Print($"[ProductionSceneryRide] start route={_routeId} quality={graphicsQuality} distance={validationStart:F1}m target={validationEnd:F1}m");
                var deadline = Time.GetTicksMsec() + 3_600_000UL;
                while (_session.CurrentRideState.DistanceMeters < validationEnd)
                {
                    if (!_session.IsRideActive) throw new InvalidOperationException("Ride ended before the scenery validation distance was completed.");
                    if (Time.GetTicksMsec() >= deadline) throw new TimeoutException("Production scenery validation ride exceeded one hour.");
                    var rideDistance = _session.CurrentRideState.DistanceMeters;
                    for (var i = 0; i < sceneryCheckpoints.Length; i++)
                    {
                        if (rideDistance >= sceneryCheckpoints[i] && savedCheckpoints.Add(i))
                            CaptureViewport(screen.GetViewport(), Path.Combine(output,
                                $"production-route-{sceneryCheckpoints[i]:000}m.png"));
                    }
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                _recording = false;
                var framePacingJson = Path.Combine(output, "production-scenery-frame-pacing.json");
                File.WriteAllText(framePacingJson, _framePacingRecorder!.ToJson(_routeId,
                    RenderingServer.GetCurrentRenderingMethod(), RenderingServer.GetCurrentRenderingDriverName(),
                    "warmed continuous production RideScreen traversal; screenshot capture outside interval"), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(output, "production-scenery-summary.txt"), _framePacingRecorder.ToTextSummary(), new UTF8Encoding(false));
                var appSessionId = GameLogger.SessionId
                    ?? throw new InvalidOperationException("The production diagnostic session was not initialized.");
                var diagnosticExport = await DiagnosticSessionExporter.ExportAsync(appSessionId, includeScreenshots: false, reduced: true);
                if (!diagnosticExport.Success || diagnosticExport.Path is null)
                    throw new InvalidOperationException($"Production diagnostic export failed: {diagnosticExport.Message}");
                using (var archive = ZipFile.OpenRead(diagnosticExport.Path))
                {
                    var entry = archive.GetEntry("frame-pacing.json")
                        ?? throw new InvalidDataException("Production diagnostic export omitted frame-pacing.json.");
                    using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                    var exportedPacing = await reader.ReadToEndAsync();
                    using var json = JsonDocument.Parse(exportedPacing);
                    if (json.RootElement.GetProperty("status").GetString() != "available")
                        throw new InvalidDataException("Production diagnostic export did not contain an available RideScreen pacing capture.");
                    File.WriteAllText(Path.Combine(output, "production-diagnostic-frame-pacing.json"), exportedPacing, new UTF8Encoding(false));
                }
                CaptureViewport(screen.GetViewport(), Path.Combine(output, "ride-screen-end.png"));
                WriteMetadata(output, screen, mainWindow, requestedRiderCount, _graphicsProfile);
                GD.Print($"[ProductionSceneryRide] PASS route={_routeId} quality={graphicsQuality} distance={_session.CurrentRideState.DistanceMeters:F1}m frames={_framePacingRecorder.SampleCount} framePacing={framePacingJson}");
                await ShutdownAndQuit(0);
                return;
            }

            // Alternating the same live ride makes cadence, steering, HUD and scenery
            // comparable while the baked animation update is isolated.
            await CapturePhase("animated-baseline", 12, output);
            if (study is null)
            {
                foreach (var rider in riders) rider.RiderAnimationSamplingEnabled = false;
                await CapturePhase("skeletal-sampling-disabled", 12, output);
                foreach (var rider in riders) rider.RiderAnimationSamplingEnabled = true;
                await CapturePhase("animated-restart-steer-coast", 12, output, motion: true);
            }

            var csvPath = Path.Combine(output, "ride-jitter-realtime.csv");
            File.WriteAllText(csvPath, _csv.ToString(), new UTF8Encoding(false));
            WriteSummary(csvPath, Path.Combine(output, "summary.txt"));
            WriteMetadata(output, screen, mainWindow, requestedRiderCount, _graphicsProfile);
            if (clipFrameCount > 0)
            {
                _recording = false;
                hud.SetDebugDisplayEnabled(false);
                hud.SetStatus(string.Empty);
                await Settle(6);
                if (study is null) await CaptureMotionFrames(screen.GetViewport(), output, clipFrameCount);
                else await CaptureStudyMotion(screen.GetViewport(), output, clipFrameCount);
            }
            GD.Print($"[RideJitterReview] PASS: captured live variable-frame RideScreen data at {csvPath}");
            if (study == "prototype" && args.Contains("--explore-visual-study"))
            {
                hud.SetDebugDisplayEnabled(false);
                GD.Print("[VisualStudy] Live ride ready. Close the review window to finish.");
                return;
            }
            await ShutdownAndQuit(0);
        }
        catch (Exception error)
        {
            GD.PushError($"[RideJitterReview] FAIL: {error}");
            await ShutdownAndQuit(1);
        }
    }

    public override void _Process(double delta)
    {
        if (!_recording || _session is null || _world is null) return;
        if (_continuousValidation)
        {
            RecordContinuousFrame();
            return;
        }
        var rider = _world.PlayerRider;
        var camera = _world.InspectionCamera;
        var state = _session.CurrentRideState;
        var bounds = rider.GetWorldVisualBounds();
        var stableBounds = rider.GetStableLocalVisualBounds();
        var safe = _hud?.GetCameraSafeViewportRect() ?? new Rect2(0, 0, 1, 1);
        var tick = Time.GetTicksUsec();
        var wallMs = (tick - _lastFrameAt) / 1000d;
        _lastFrameAt = tick;
        var now = (tick - _startedAt) / 1_000_000d;
        SampleProcessMemory();
        var processMs = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000d;
        var physicsMs = Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000d;
        _csv.Append(_phase).Append(',').Append(F(now)).Append(',').Append(F(delta * 1000d)).Append(',')
            .Append(F(processMs)).Append(',').Append(F(physicsMs)).Append(',').Append(F(state.DistanceMeters)).Append(',')
            .Append(F(state.VirtualSpeedKph)).Append(',').Append(state.CurrentCadenceRpm).Append(',')
            .Append(F(rider.GlobalPosition.X)).Append(',').Append(F(rider.GlobalPosition.Y)).Append(',').Append(F(rider.GlobalPosition.Z)).Append(',')
            .Append(F(camera.GlobalPosition.X)).Append(',').Append(F(camera.GlobalPosition.Y)).Append(',').Append(F(camera.GlobalPosition.Z)).Append(',')
            .Append(F(camera.DesiredPosition.X)).Append(',').Append(F(camera.DesiredPosition.Y)).Append(',').Append(F(camera.DesiredPosition.Z)).Append(',')
            .Append(F(camera.LookTargetPosition.X)).Append(',').Append(F(camera.LookTargetPosition.Y)).Append(',').Append(F(camera.LookTargetPosition.Z)).Append(',')
            .Append(F(camera.RiderToCameraDistance)).Append(',')
            .Append(F(bounds.Position.X)).Append(',').Append(F(bounds.Position.Y)).Append(',').Append(F(bounds.Position.Z)).Append(',')
            .Append(F(bounds.Size.X)).Append(',').Append(F(bounds.Size.Y)).Append(',').Append(F(bounds.Size.Z)).Append(',')
            .Append(F(safe.Position.X)).Append(',').Append(F(safe.Position.Y)).Append(',').Append(F(safe.Size.X)).Append(',').Append(F(safe.Size.Y)).Append(',')
            .Append(F(stableBounds.Size.X)).Append(',').Append(F(stableBounds.Size.Y)).Append(',').Append(F(stableBounds.Size.Z)).Append(',')
            .Append(F(rider.CrankAngleRadians / Math.Tau)).Append(',').Append(rider.RiderAnimationSamplingEnabled ? 1 : 0).Append(',')
            .Append(camera.View).Append(',').Append(camera.ClearanceResult).Append(',')
            .Append(Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)).Append(',')
            .Append(Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)).Append(',')
            .Append(Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed)).Append(',')
            .Append(F(RenderingServer.ViewportGetMeasuredRenderTimeCpu(GetViewport().GetViewportRid()))).Append(',')
            .Append(F(RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()))).Append(',')
            .Append(Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)).Append(',')
            .Append(F(wallMs)).Append(',').Append(_systemWorkingSetBytes).Append(',')
            .Append(_privateCommitBytes).Append(',')
            .Append(F(_world.LastSceneryUpdateMilliseconds)).Append(',')
            .Append(F(_world.LastAmbientBuildMilliseconds)).Append(',')
            .Append(F(_world.LastAmbientUpdateMilliseconds)).Append(',')
            .Append(F(_world.LastRiderPresentationMilliseconds)).Append(',')
            .Append(F(_world.LastAmbientFollowingMilliseconds)).Append(',')
            .Append(F(_world.LastAmbientClearanceMilliseconds)).AppendLine();
    }

    private void RecordContinuousFrame()
    {
        var recorder = _framePacingRecorder;
        if (recorder is null || _session is null || _world is null) return;
        var samplingStartedAt = Stopwatch.GetTimestamp();
        var tick = Time.GetTicksUsec();
        var wallMs = (tick - _lastFrameAt) / 1000d;
        _lastFrameAt = tick;
        var now = (tick - _startedAt) / 1_000_000d;
        SampleProcessMemory();
        if (_lastSceneCountersUsec == 0 || tick - _lastSceneCountersUsec >= 500_000)
        {
            _sceneCounters = _world.GetDiagnosticState();
            _lastSceneCountersUsec = tick;
        }
        var allocatedTotal = GC.GetTotalAllocatedBytes(precise: false);
        var allocatedBytes = Math.Max(0, allocatedTotal - _lastAllocatedBytes);
        _lastAllocatedBytes = allocatedTotal;
        var gen0 = GC.CollectionCount(0);
        var gen1 = GC.CollectionCount(1);
        var gen2 = GC.CollectionCount(2);
        var gen0Delta = Math.Max(0, gen0 - _lastGen0Collections);
        var gen1Delta = Math.Max(0, gen1 - _lastGen1Collections);
        var gen2Delta = Math.Max(0, gen2 - _lastGen2Collections);
        _lastGen0Collections = gen0;
        _lastGen1Collections = gen1;
        _lastGen2Collections = gen2;
        double? renderCpuMs = null;
        double? renderGpuMs = null;
        try
        {
            var viewportRid = GetViewport().GetViewportRid();
            var renderCpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewportRid);
            var renderGpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewportRid);
            if (double.IsFinite(renderCpu) && renderCpu > 0) renderCpuMs = renderCpu;
            if (double.IsFinite(renderGpu) && renderGpu > 0) renderGpuMs = renderGpu;
        }
        catch { }
        var world = _sceneCounters;
        var sceneAgeMs = world is null ? (double?)null : Math.Max(0, (tick - _lastSceneCountersUsec) / 1000d);
        var sample = new RideFramePacingSample(
            ElapsedSeconds: now,
            RouteDistanceMeters: _session.CurrentRideState.DistanceMeters,
            WallFrameMs: wallMs,
            ProcessMonitorSnapshotMs: Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000d,
            PhysicsProcessMonitorSnapshotMs: Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000d,
            RenderCpuMs: renderCpuMs,
            RenderGpuMs: renderGpuMs,
            SceneryUpdateMs: _world.LastSceneryUpdateMilliseconds,
            AmbientBuildMs: _world.LastAmbientBuildMilliseconds,
            AmbientUpdateMs: _world.LastAmbientUpdateMilliseconds,
            RiderPresentationMs: _world.LastRiderPresentationMilliseconds,
            DrawCalls: (long)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame),
            RenderObjects: (long)Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame),
            RenderPrimitives: (long)Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame),
            RenderVideoMemoryBytes: (long)Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed),
            ProcessWorkingSetBytes: _systemWorkingSetBytes,
            PrivateCommitBytes: _privateCommitBytes,
            AllocatedBytes: allocatedBytes,
            Gen0Collections: gen0Delta,
            Gen1Collections: gen1Delta,
            Gen2Collections: gen2Delta,
            VisibleTerrainChunks: world?.VisibleTerrainChunks,
            VisibleVegetationChunks: world?.VisibleVegetationChunks,
            TreesLoaded: world?.TreesLoaded,
            AmbientActors: world is { } actors ? actors.AmbientCars + actors.AmbientPedestrians : null,
            AiRiders: world?.AiRiders,
            SceneCountersAgeMs: sceneAgeMs,
            ProcessCpuPercent: _processCpuPercent is { } processCpu ? (long)Math.Round(processCpu) : null,
            SamplingOverheadMs: _lastSamplingOverheadMs,
            PipelineCompilationsMesh: ReadReviewCounter(Performance.Monitor.PipelineCompilationsMesh),
            PipelineCompilationsSurface: ReadReviewCounter(Performance.Monitor.PipelineCompilationsSurface),
            PipelineCompilationsDraw: ReadReviewCounter(Performance.Monitor.PipelineCompilationsDraw),
            PipelineCompilationsSpecialization: ReadReviewCounter(Performance.Monitor.PipelineCompilationsSpecialization),
            RenderedFps: ReadReviewCounter(Performance.Monitor.TimeFps));
        recorder.Record(sample);
        _lastSamplingOverheadMs = Stopwatch.GetElapsedTime(samplingStartedAt).TotalMilliseconds;
    }

    private async Task CapturePhase(string phase, int seconds, string output, bool motion = false)
    {
        _phase = phase;
        _lastFrameAt = _startedAt = Time.GetTicksUsec();
        _recording = true;
        var began = Time.GetTicksMsec();
        var steeringDown = false;
        var coastApplied = false;
        var restartApplied = false;
        var higherPowerApplied = false;
        var normalPowerRestored = false;
        GD.Print($"[RideJitterReview] sample start phase={phase}, duration={seconds}s, routeDistance={_session!.CurrentRideState.DistanceMeters:F1}m, speed={_session.CurrentRideState.VirtualSpeedKph:F1}km/h, cadence={_session.CurrentRideState.CurrentCadenceRpm}rpm");
        while ((Time.GetTicksMsec() - began) < (ulong)seconds * 1000UL)
        {
            if (motion)
            {
                var elapsed = (Time.GetTicksMsec() - began) / 1000d;
                if (elapsed >= 3 && !steeringDown) { SendSteering(Key.Right, true); steeringDown = true; }
                else if (elapsed >= 6 && steeringDown) { SendSteering(Key.Right, false); steeringDown = false; }
                if (elapsed >= 1 && !higherPowerApplied) { _session.AdjustDummyPower(1); higherPowerApplied = true; }
                if (elapsed >= 3 && higherPowerApplied && !normalPowerRestored) { _session.AdjustDummyPower(-1); normalPowerRestored = true; }
                if (elapsed >= 7 && !coastApplied) { _session.AdjustDummyCadence(-85); coastApplied = true; }
                if (elapsed >= 9 && coastApplied && !restartApplied) { _session.AdjustDummyCadence(85); restartApplied = true; }
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        _recording = false;
        GD.Print($"[RideJitterReview] sample end phase={phase}, routeDistance={_session.CurrentRideState.DistanceMeters:F1}m, speed={_session.CurrentRideState.VirtualSpeedKph:F1}km/h, cadence={_session.CurrentRideState.CurrentCadenceRpm}rpm");
    }

    private void WriteSummary(string csvPath, string summaryPath)
    {
        var lines = File.ReadAllLines(csvPath).Skip(1).ToArray();
        var output = new StringBuilder();
        foreach (var phase in lines.Select(line => line.Split(',')).GroupBy(fields => fields[0]))
        {
            var rows = phase.ToArray();
            var delta = rows.Select(fields => N(fields, 2)).Order().ToArray();
            var process = rows.Select(fields => N(fields, 3)).Order().ToArray();
            var physics = rows.Select(fields => N(fields, 4)).Order().ToArray();
            var drawCalls = rows.Select(fields => N(fields, 38)).Order().ToArray();
            var renderObjects = rows.Select(fields => N(fields, 39)).Order().ToArray();
            var videoMemory = rows.Select(fields => N(fields, 40)).Order().ToArray();
            var renderCpu = rows.Select(fields => N(fields, 41)).Where(value => value > 0).Order().ToArray();
            var renderGpu = rows.Select(fields => N(fields, 42)).Where(value => value > 0).Order().ToArray();
            var systemMemory = rows.Select(fields => N(fields, 45)).Order().ToArray();
            var privateMemory = rows.Select(fields => N(fields, 46)).Order().ToArray();
            var sceneryUpdate = rows.Select(fields => N(fields, 47)).Order().ToArray();
            var ambientBuild = rows.Select(fields => N(fields, 48)).Order().ToArray();
            var ambientUpdate = rows.Select(fields => N(fields, 49)).Order().ToArray();
            var riderPresentation = rows.Select(fields => N(fields, 50)).Order().ToArray();
            var ambientFollowing = rows.Select(fields => N(fields, 51)).Order().ToArray();
            var ambientClearance = rows.Select(fields => N(fields, 52)).Order().ToArray();
            var boundsWidth = Range(rows, 24);
            var boundsHeight = Range(rows, 25);
            var boundsDepth = Range(rows, 26);
            var safeRect = Math.Max(Range(rows, 27), Math.Max(Range(rows, 28), Math.Max(Range(rows, 29), Range(rows, 30))));
            var stableBoundsRange = Math.Max(Range(rows, 31), Math.Max(Range(rows, 32), Range(rows, 33)));
            var relativeCamera = new[] { RangeRelative(rows, 11, 8), RangeRelative(rows, 12, 9), RangeRelative(rows, 13, 10) };
            var relativeDesired = new[] { RangeRelative(rows, 14, 8), RangeRelative(rows, 15, 9), RangeRelative(rows, 16, 10) };
            var cameraDistanceRange = Range(rows, 20);
            var spikes = delta.Count(value => value >= 33.33);
            var slowFrames = delta.Count(value => value > 17.0);
            output.AppendLine($"{phase.Key}: frames={delta.Length}, dt p50/p95/p99/max={Pct(delta,.50):F2}/{Pct(delta,.95):F2}/{Pct(delta,.99):F2}/{delta[^1]:F2} ms, >17ms={slowFrames}, >=33.33ms={spikes}");
            output.AppendLine($"  median FPS={1000 / Pct(delta,.50):F2}; process p50/p95={Pct(process,.50):F2}/{Pct(process,.95):F2} ms; physics p50/p95={Pct(physics,.50):F2}/{Pct(physics,.95):F2} ms");
            output.AppendLine($"  draw calls p50/p95/max={Pct(drawCalls,.50):F0}/{Pct(drawCalls,.95):F0}/{drawCalls[^1]:F0}; render objects p50/p95={Pct(renderObjects,.50):F0}/{Pct(renderObjects,.95):F0}; renderer video memory p50/p95/max={Pct(videoMemory,.50) / 1048576:F1}/{Pct(videoMemory,.95) / 1048576:F1}/{videoMemory[^1] / 1048576:F1} MiB");
            output.AppendLine($"  measured render CPU p50/p95/p99={(renderCpu.Length == 0 ? "n/a" : $"{Pct(renderCpu,.50):F2}/{Pct(renderCpu,.95):F2}/{Pct(renderCpu,.99):F2} ms")}; measured render GPU p50/p95/p99={(renderGpu.Length == 0 ? "n/a" : $"{Pct(renderGpu,.50):F2}/{Pct(renderGpu,.95):F2}/{Pct(renderGpu,.99):F2} ms")}");
            output.AppendLine($"  RideWorldView stage p50/p95/p99 ms: scenery={Pct(sceneryUpdate,.50):F3}/{Pct(sceneryUpdate,.95):F3}/{Pct(sceneryUpdate,.99):F3}; ambient build={Pct(ambientBuild,.50):F3}/{Pct(ambientBuild,.95):F3}/{Pct(ambientBuild,.99):F3}; ambient update={Pct(ambientUpdate,.50):F3}/{Pct(ambientUpdate,.95):F3}/{Pct(ambientUpdate,.99):F3}; rider presentation={Pct(riderPresentation,.50):F3}/{Pct(riderPresentation,.95):F3}/{Pct(riderPresentation,.99):F3}");
            output.AppendLine($"  ambient substage p50/p95/p99 ms: predicted following={Pct(ambientFollowing,.50):F3}/{Pct(ambientFollowing,.95):F3}/{Pct(ambientFollowing,.99):F3}; swept clearance={Pct(ambientClearance,.50):F3}/{Pct(ambientClearance,.95):F3}/{Pct(ambientClearance,.99):F3}");
            output.AppendLine($"  process working set p50/p95/p99/max={Pct(systemMemory,.50)/1048576:F1}/{Pct(systemMemory,.95)/1048576:F1}/{Pct(systemMemory,.99)/1048576:F1}/{systemMemory[^1]/1048576:F1} MiB; private commit p50/p95/p99/max={Pct(privateMemory,.50)/1048576:F1}/{Pct(privateMemory,.95)/1048576:F1}/{Pct(privateMemory,.99)/1048576:F1}/{privateMemory[^1]/1048576:F1} MiB");
            output.AppendLine($"  actual world-bounds range m: width={boundsWidth:F4}, height={boundsHeight:F4}, depth={boundsDepth:F4}; cached root-local bounds range={stableBoundsRange:F6}; safe-rect component range={safeRect:F5}");
            output.AppendLine($"  desired camera-rider world-offset ranges m={relativeDesired[0]:F4}/{relativeDesired[1]:F4}/{relativeDesired[2]:F4}; camera-rider world-offset ranges m={relativeCamera[0]:F4}/{relativeCamera[1]:F4}/{relativeCamera[2]:F4}; camera-distance range={cameraDistanceRange:F4}m");
        }
        File.WriteAllText(summaryPath, output.ToString(), new UTF8Encoding(false));
    }

    private static double Pct(double[] sorted, double p) => sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Length) - 1, 0, sorted.Length - 1)];
    private static string F(double value) => value.ToString("F6", CultureInfo.InvariantCulture);
    private static double N(string[] fields, int index) => double.Parse(fields[index], CultureInfo.InvariantCulture);
    private static double Range(string[][] rows, int index) => rows.Max(row => N(row, index)) - rows.Min(row => N(row, index));
    private static double RangeRelative(string[][] rows, int camera, int rider) =>
        rows.Max(row => N(row, camera) - N(row, rider)) - rows.Min(row => N(row, camera) - N(row, rider));
    private static Vector2I ParseWindowSize(string value)
    {
        var parts = value.Split('x', 'X');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height) || width < 800 || height < 450)
            throw new ArgumentOutOfRangeException(nameof(value), value, "Use --graphics-v2-window=WIDTHxHEIGHT at 800×450 or larger.");
        return new Vector2I(width, height);
    }
    private static T[] FindAll<T>(Node node) where T : Node
    {
        var found = node is T match ? new[] { match } : Array.Empty<T>();
        return found.Concat(node.GetChildren().SelectMany(FindAll<T>)).ToArray();
    }
    private static void ApplyGraphicsProfile(Node screen, string profile)
    {
        if (profile == "baseline") return;
        var method = RenderingServer.GetCurrentRenderingMethod();
        var viewport = screen.GetViewport();
        var environmentNode = FindAll<WorldEnvironment>(screen).FirstOrDefault()
            ?? throw new InvalidOperationException("RideScreen did not create a WorldEnvironment.");
        var environment = environmentNode.Environment?.Duplicate(true) as Godot.Environment
            ?? throw new InvalidOperationException("RideScreen WorldEnvironment was missing its environment resource.");
        environmentNode.Environment = environment;

        switch (profile)
        {
            case "compatibility-ao-msaa":
                RequireRenderer(method, "gl_compatibility", profile);
                viewport.Msaa3D = Viewport.Msaa.Msaa4X;
                environment.SsaoEnabled = true;
                environment.SsaoRadius = 1.0f;
                environment.SsaoIntensity = 1.2f;
                environment.SsaoPower = 1.5f;
                break;
            case "mobile-msaa-ambient":
                RequireRenderer(method, "mobile", profile);
                viewport.Msaa3D = Viewport.Msaa.Msaa4X;
                environment.AmbientLightEnergy = 0.72f;
                environment.AmbientLightSkyContribution = 0.68f;
                break;
            case "forward-taa-ao":
                RequireRenderer(method, "forward_plus", profile);
                viewport.UseTaa = true;
                environment.SsaoEnabled = true;
                environment.SsaoRadius = 1.0f;
                environment.SsaoIntensity = 1.2f;
                environment.SsaoPower = 1.5f;
                break;
            case "forward-taa-ssil":
                RequireRenderer(method, "forward_plus", profile);
                viewport.UseTaa = true;
                environment.SsaoEnabled = true;
                environment.SsaoRadius = 1.0f;
                environment.SsaoIntensity = 1.2f;
                environment.SsaoPower = 1.5f;
                environment.SsilEnabled = true;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown reversible graphics profile.");
        }
        GD.Print($"[GraphicsV2] applied reversible profile={profile} renderer={method}");
    }

    private static void RequireRenderer(string actual, string expected, string profile)
    {
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new InvalidOperationException($"Graphics profile {profile} requires renderer {expected}, but Godot activated {actual}.");
    }

    private async Task CaptureStudyViews(string output, string label)
    {
        var world = _world!;
        var camera = world.InspectionCamera;
        await Settle(3);
        CaptureViewport(camera.GetViewport(), Path.Combine(output, label + "-chase.png"));
        var pose = world.RouteGeometry!.GetPoseAtDistance(_session!.CurrentRideState.DistanceMeters + 6);
        var ahead = ProceduralRoad.ToGodot(pose.Forward).Normalized();
        var right = ahead.Cross(Vector3.Up).Normalized();
        var center = ProceduralRoad.ToGodot(pose.Position);
        var detail = new Camera3D { Fov = 55, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
        world.AddChild(detail);
        detail.GlobalPosition = center + Vector3.Up * 1.6f;
        detail.LookAt(center + ahead*5 + right*3.5f, Vector3.Up);
        detail.MakeCurrent();
        _hud!.Hide();
        detail.ForceUpdateTransform();
        await Settle(3);
        CaptureViewport(detail.GetViewport(), Path.Combine(output, label + "-detail.png"));
        if (_routeId == "pine-hill-test")
        {
            var windows = world.GetNode<Node3D>("RouteGeometry/RouteBuildings").GetChildren().OfType<MeshInstance3D>();
            Vector3? nearest = null;
            float best = float.PositiveInfinity;
            foreach (var building in windows)
            for (int surface=0;surface<building.Mesh.GetSurfaceCount();surface++)
            {
                if (building.Mesh.SurfaceGetMaterial(surface).ResourceName != "Window") continue;
                var verts = building.Mesh.SurfaceGetArrays(surface)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                for (int i=0;i<verts.Length;i+=6)
                {
                    var pt=building.ToGlobal(verts[i]);
                    float distance = pt.DistanceSquaredTo(center);
                    if (distance < best) { best=distance; nearest=pt; }
                }
            }
            if (nearest is { } facade)
            {
                var towardRoad = center-facade;
                towardRoad.Y=0;
                detail.GlobalPosition=facade+towardRoad.Normalized()*9+Vector3.Up*1.4f;
                detail.LookAt(facade+Vector3.Up*.7f,Vector3.Up);
            }
        }
        else
        {
            detail.GlobalPosition = center+Vector3.Up*1.05f;
            detail.LookAt(center+ahead*3+right*5+Vector3.Up*1.35f,Vector3.Up);
        }
        detail.ForceUpdateTransform();
        await Settle(3);
        CaptureViewport(detail.GetViewport(),Path.Combine(output,label+"-assets.png"));
        camera.MakeCurrent();
        _hud.Show();
        detail.Free();
    }

    private static void CaptureViewport(Viewport viewport, string path)
    {
        RenderingServer.ForceDraw(false);
        using var image = viewport.GetTexture().GetImage();
        if (image.IsEmpty() || image.SavePng(path) != Error.Ok)
            throw new IOException($"Could not save review screenshot: {path}");
    }

    private async Task CaptureStudyMotion(Viewport viewport, string output, int count)
    {
        var dir = Path.Combine(output,"motion-frames");
        Directory.CreateDirectory(dir);
        var timing = new StringBuilder("frame,elapsed_seconds\n");
        var started = Time.GetTicksUsec();
        for (int i=0; i<count; i++)
        {
            // Sample rendered gameplay at up to 15 Hz. Keep actual capture times for encoding.
            do { await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame); }
            while (Time.GetTicksUsec()-started < i*1_000_000d/15);
            timing.Append(i).Append(',').Append(F((Time.GetTicksUsec()-started)/1_000_000d)).AppendLine();
            using var frame = viewport.GetTexture().GetImage();
            if (frame.SaveJpg(Path.Combine(dir,$"frame_{i:D5}.jpg"), .90f) != Error.Ok)
                throw new IOException("Could not write a gameplay frame");
        }
        File.WriteAllText(Path.Combine(dir,"timing.csv"),timing.ToString());
    }

    private async Task CaptureVegetationPilotLocations(string output,
        IReadOnlyList<(string Name, double DistanceMeters)> locations, RiderCameraView cameraView)
    {
        if (_session is null || _world is null || _hud is null)
            throw new InvalidOperationException("The pilot capture requires a loaded production RideScreen.");
        var viewport = _rideScreen!.GetViewport();
        var tree = GetTree();
        var manifest = new StringBuilder("route,location,requested_distance_m,capture_distance_m,camera,quality,renderer,driver,gpu,rider_lateral_m,rider_centerline_error_m,camera_distance_m,camera_clearance,camera_obstruction,camera_recovery,rider_x,rider_y,rider_z,route_x,route_y,route_z,rider_camera_image,hud_free_image,vegetation_detail_image\n");
        foreach (var (location, locationIndex) in locations.Select((location, index) => (location, index)))
        {
            if (location.DistanceMeters > _routeLengthMeters + .001)
                throw new ArgumentOutOfRangeException(nameof(locations), location,
                    $"Capture location exceeds route length {_routeLengthMeters:F2} m.");
            _hud.Hide();
            _hud.SetStatus(string.Empty);
            _session.JumpToRouteDistance(location.DistanceMeters.ToString("F2", CultureInfo.InvariantCulture));
            _session.ConfirmDebugDistanceJump();
            await Settle(12);
            _world.SelectCameraInspectionView(cameraView);
            await Settle(12);
            var captureDistance = _session.CurrentRideState.DistanceMeters;
            var routePose = _world.RouteGeometry?.GetPoseAtDistance(captureDistance)
                ?? throw new InvalidOperationException("The pilot capture lost the canonical route geometry.");
            var lateralOffset = _world.CurrentLateralOffsetMeters;
            var expectedRiderPosition = RiderVisualInputMath.Create(
                new IndoorCycling.Core.Models.RiderState("player", "Pilot", _routeId, captureDistance,
                    routePose.LoopDistanceMeters, 1, lateralOffset, 0, 0, 0, true, 0), routePose, 0).Position;
            var actualRiderPosition = _world.PlayerRider.GlobalPosition;
            var cameraDiagnostic = _world.GetDiagnosticState();
            var nearbyFieldInstances = 0;
            var visibleBatchCount = 0;
            var visibleInstanceCount = 0;
            var visibleBatchTreeCount = 0;
            var sceneryMultiMeshCount = 0;
            var instancesInCameraFrustum = 0;
            var instancesAheadWithin60m = 0;
            var instancesBehindWithin60m = 0;
            var nearestRockDistance = float.PositiveInfinity;
            var nearestRockKind = "none";
            Vector3? nearestDetailPlant = null;
            var nearestDetailDistance = float.PositiveInfinity;
            var nearestDetailHeight = 0f;
            var nearestDetailKind = "none";
            var nearestDetailRank = 0;
            var routeRoot = _world.GetNode<Node3D>("RouteGeometry");
            var routeCenter = ProceduralRoad.ToGodot(routePose.Position);
            var routeForward = ProceduralRoad.ToGodot(routePose.Forward);
            routeForward.Y = 0;
            routeForward = routeForward.Normalized();
            var activeCamera = viewport.GetCamera3D() ?? _world.InspectionCamera;
            var cameraBasis = activeCamera.GlobalTransform.Basis.Orthonormalized();
            var verticalHalfTan = MathF.Tan(Mathf.DegToRad(activeCamera.Fov) * .5f);
            var aspect = viewport.GetVisibleRect().Size.X / Math.Max(1f, viewport.GetVisibleRect().Size.Y);
            var horizontalHalfTan = verticalHalfTan * aspect;
            foreach (var batch in routeRoot.FindChildren("*", "MultiMeshInstance3D", recursive: true, owned: false)
                         .OfType<MultiMeshInstance3D>()
                         .Where(item => item.Name.ToString().StartsWith("Scenery_", StringComparison.Ordinal)))
            {
                sceneryMultiMeshCount++;
                // IsVisibleInTree also folds in renderer visibility-range state.
                // At the low/medium LOD boundary it can be false for a batch
                // whose instances still contribute through its configured
                // transition range. Count explicitly enabled pilot batches and
                // report tree visibility separately so the diagnostic matches
                // what the captured frame actually contains.
                if (!batch.Visible) continue;
                visibleBatchCount++;
                if (batch.IsVisibleInTree()) visibleBatchTreeCount++;
                visibleInstanceCount += batch.Multimesh.VisibleInstanceCount < 0
                    ? batch.Multimesh.InstanceCount
                    : Math.Min(batch.Multimesh.VisibleInstanceCount, batch.Multimesh.InstanceCount);
                for (var instanceIndex = 0; instanceIndex < batch.Multimesh.InstanceCount; instanceIndex++)
                {
                    var instanceTransform = batch.Multimesh.GetInstanceTransform(instanceIndex);
                    var position = batch.GlobalTransform * instanceTransform.Origin;
                    var routeDistance = position.DistanceTo(routeCenter);
                    if (routeDistance <= 35f) nearbyFieldInstances++;
                    var routeAhead = (position - routeCenter).Dot(routeForward);
                    if (routeDistance <= 60f && routeAhead >= 0) instancesAheadWithin60m++;
                    if (routeDistance <= 60f && routeAhead < 0) instancesBehindWithin60m++;
                    var cameraDelta = position - activeCamera.GlobalPosition;
                    var cameraDepth = cameraDelta.Dot(-cameraBasis.Z);
                    if (cameraDepth > 0
                        && Math.Abs(cameraDelta.Dot(cameraBasis.X)) <= cameraDepth * horizontalHalfTan
                        && Math.Abs(cameraDelta.Dot(cameraBasis.Y)) <= cameraDepth * verticalHalfTan)
                        instancesInCameraFrustum++;
                    var batchName = batch.Name.ToString();
                    if (batchName.Contains("rock", StringComparison.Ordinal)
                        && routeDistance < nearestRockDistance)
                    {
                        nearestRockDistance = routeDistance;
                        nearestRockKind = batchName;
                    }
                    if (routeDistance < 1.5f || routeDistance > 60f) continue;
                    var candidateIsRock = batchName.Contains("rock", StringComparison.Ordinal);
                    var candidateIsTree = batchName.Contains("broadleaf", StringComparison.Ordinal)
                        || batchName.Contains("conifer", StringComparison.Ordinal)
                        || batchName.Contains("poplar", StringComparison.Ordinal)
                        || batchName.Contains("cabbage", StringComparison.Ordinal);
                    var detailRank = candidateIsTree ? 4
                        : batchName.Contains("fern", StringComparison.Ordinal)
                            || batchName.Contains("shrub", StringComparison.Ordinal)
                            || batchName.Contains("field-bush", StringComparison.Ordinal)
                            || batchName.Contains("flax", StringComparison.Ordinal) ? 3
                        : batchName.Contains("tussock", StringComparison.Ordinal)
                            || batchName.Contains("dry-grass", StringComparison.Ordinal) ? 2
                        : candidateIsRock ? 1 : 0;
                    if (detailRank == 0) continue;
                    var closerThanCurrent = routeDistance < nearestDetailDistance - 2f;
                    var preferredWithinDistance = Math.Abs(routeDistance - nearestDetailDistance) <= 2f
                        && detailRank > nearestDetailRank;
                    if (nearestDetailPlant is not null && !closerThanCurrent && !preferredWithinDistance) continue;
                    nearestDetailRank = detailRank;
                    nearestDetailDistance = routeDistance;
                    nearestDetailPlant = position;
                    nearestDetailKind = batchName;
                    var meshHeight = batch.Multimesh.Mesh?.GetAabb().Size.Y ?? .8f;
                    nearestDetailHeight = Math.Clamp(meshHeight
                        * instanceTransform.Basis.Y.Length(), .35f, 14f);
                }
            }
            GD.Print($"[VegetationPilotVisibility] route={_routeId} location={location.Name} " +
                $"sceneryMultiMeshes={sceneryMultiMeshCount} visibleBatches={visibleBatchCount} " +
                $"visibleInTreeBatches={visibleBatchTreeCount} visibleInstances={visibleInstanceCount} " +
                $"visiblePlantInstancesWithin35m={nearbyFieldInstances} " +
                $"inCameraFrustum={instancesInCameraFrustum} aheadWithin60m={instancesAheadWithin60m} " +
                $"behindWithin60m={instancesBehindWithin60m} " +
                $"nearestRockDistance={(float.IsFinite(nearestRockDistance) ? nearestRockDistance : -1):F1}m " +
                $"nearestRockKind={nearestRockKind} " +
                $"detailPlantDistance={(nearestDetailPlant is null ? -1 : nearestDetailDistance):F1}m " +
                $"detailPlantHeight={nearestDetailHeight:F1}m detailPlantKind={nearestDetailKind} center={routeCenter}");
            GD.Print($"[VegetationPilotCamera] route={_routeId} location={location.Name} distance={captureDistance:F1}m " +
                $"cameraDistance={cameraDiagnostic.CameraRiderDistanceMeters:F2}m " +
                $"clearance={cameraDiagnostic.CameraClearanceResult ?? "none"} " +
                $"obstruction={cameraDiagnostic.CameraObstructionSource ?? "none"} " +
                $"recovery={cameraDiagnostic.CameraRecoveryReason ?? "none"} " +
                $"cameraPosition={cameraDiagnostic.CameraWorldPosition} desired={cameraDiagnostic.CameraDesiredPosition}");
            var centerlineError = Math.Sqrt(Math.Pow(actualRiderPosition.X - expectedRiderPosition.X, 2)
                + Math.Pow(actualRiderPosition.Z - expectedRiderPosition.Z, 2));
            if (centerlineError > .15)
                throw new InvalidOperationException($"Rider and rendered route pose diverged at {_routeId} {captureDistance:F1} m: error={centerlineError:F3} m, lateral={lateralOffset:F3} m, rider={actualRiderPosition}, expected={expectedRiderPosition}.");
            var safeLabel = string.Concat(location.Name.Select(character =>
                char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-')).Trim('-');
            var safeName = $"{safeLabel}-{location.DistanceMeters.ToString("F0", CultureInfo.InvariantCulture)}m";
            var riderPath = Path.Combine(output, $"{safeName}-rider-camera.png");
            var sceneryPath = Path.Combine(output, $"{safeName}-hud-free.png");
            var detailPath = Path.Combine(output, $"{safeName}-vegetation-detail.png");
            tree.Paused = true;
            try
            {
                _hud.Show();
                await Settle(2);
                CaptureViewport(viewport, riderPath);
                _hud.Hide();
                await Settle(2);
                CaptureViewport(viewport, sceneryPath);
                var previousCamera = viewport.GetCamera3D() ?? _world.InspectionCamera;
                var previousWorldProcessMode = _world.ProcessMode;
                var treeDetail = nearestDetailKind.Contains("broadleaf", StringComparison.Ordinal)
                    || nearestDetailKind.Contains("conifer", StringComparison.Ordinal)
                    || nearestDetailKind.Contains("poplar", StringComparison.Ordinal)
                    || nearestDetailKind.Contains("cabbage", StringComparison.Ordinal);
                var detailCamera = new Camera3D
                {
                    Name = "VegetationPilotDetailCamera",
                    Fov = treeDetail ? 38 : 52,
                    PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
                };
                _world.AddChild(detailCamera);
                try
                {
                    var forward = routeForward;
                    var side = forward.Cross(Vector3.Up).Normalized();
                    var sideSign = locationIndex % 2 == 0 ? 1f : -1f;
                    var center = ProceduralRoad.ToGodot(routePose.Position);
                    var detailGround = nearestDetailPlant
                        ?? center + side * (sideSign * 11.5f) + forward * 5.5f;
                    // Stand beside the selected specimen for a true asset
                    // close-up. The old outward-from-route offset increased
                    // the camera distance by the plant's lateral distance and
                    // routinely captured empty ground under a detail label.
                    var detailDistance = nearestDetailPlant is null ? 4f : treeDetail ? 7.5f : 3.0f;
                    var cameraGround = nearestDetailPlant is not null
                        ? treeDetail
                            ? detailGround + forward * detailDistance
                            : detailGround + (center - detailGround).Normalized() * detailDistance
                        : center + side * (sideSign * 4.8f);
                    var terrainSampler = _world.GetNodeOrNull<VegetationLayer>("RouteGeometry/RouteVegetation")?.TerrainSampler;
                    if (terrainSampler?.TrySample(cameraGround, out var sampledCameraGround, out _) == true)
                        cameraGround = sampledCameraGround;
                    var detailTargetHeight = nearestDetailPlant is not null
                        ? treeDetail ? Math.Clamp(nearestDetailHeight * .62f, 1.4f, 8.2f)
                            : Math.Clamp(nearestDetailHeight * .62f, .32f, .95f)
                        : .45f;
                    if (terrainSampler?.TrySample(detailGround, out var sampledDetailGround, out _) == true
                        && nearestDetailPlant is null)
                        detailGround = sampledDetailGround;
                    _world.ProcessMode = ProcessModeEnum.Disabled;
                    var detailTarget = detailGround + Vector3.Up * detailTargetHeight;
                    var cameraHeight = Math.Max(cameraGround.Y + (treeDetail ? 2.15f : 1.42f),
                        detailTarget.Y + (treeDetail ? 2.85f : .78f));
                    detailCamera.GlobalPosition = new Vector3(cameraGround.X, cameraHeight, cameraGround.Z);
                    detailCamera.LookAt(detailTarget, Vector3.Up);
                    detailCamera.MakeCurrent();
                    detailCamera.ForceUpdateTransform();
                    await Settle(3);
                    GD.Print($"[VegetationDetailCapture] location={location.Name} current={detailCamera.Current} " +
                        $"active={viewport.GetCamera3D()?.Name ?? "none"} position={detailCamera.GlobalPosition} " +
                        $"target={detailTarget} sampledGround={cameraGround} targetHeight={detailTargetHeight:F2}m");
                    CaptureViewport(viewport, detailPath);
                }
                finally
                {
                    previousCamera.MakeCurrent();
                    _world.ProcessMode = previousWorldProcessMode;
                    detailCamera.Free();
                }
            }
            finally
            {
                _hud.Show();
                tree.Paused = false;
            }
            manifest.Append(_routeId).Append(',').Append(safeName).Append(',')
                .Append(F(location.DistanceMeters)).Append(',').Append(F(captureDistance)).Append(',')
                .Append(cameraView).Append(',').Append(_graphicsQuality).Append(',')
                .Append(RenderingServer.GetCurrentRenderingMethod()).Append(',')
                .Append(RenderingServer.GetCurrentRenderingDriverName()).Append(',')
                .Append(Csv(RenderingServer.GetVideoAdapterName())).Append(',')
                .Append(F(lateralOffset)).Append(',').Append(F(centerlineError)).Append(',')
                .Append(F(cameraDiagnostic.CameraRiderDistanceMeters)).Append(',')
                .Append(Csv(cameraDiagnostic.CameraClearanceResult ?? string.Empty)).Append(',')
                .Append(Csv(cameraDiagnostic.CameraObstructionSource ?? string.Empty)).Append(',')
                .Append(Csv(cameraDiagnostic.CameraRecoveryReason ?? string.Empty)).Append(',')
                .Append(F(actualRiderPosition.X)).Append(',').Append(F(actualRiderPosition.Y)).Append(',').Append(F(actualRiderPosition.Z)).Append(',')
                .Append(F(routePose.Position.X)).Append(',').Append(F(routePose.Position.Y)).Append(',').Append(F(routePose.Position.Z)).Append(',')
                .Append(Csv(riderPath)).Append(',').Append(Csv(sceneryPath)).Append(',').Append(Csv(detailPath)).AppendLine();
        }
        File.WriteAllText(Path.Combine(output, "vegetation-pilot-captures.csv"), manifest.ToString(), new UTF8Encoding(false));
    }

    private void ApplyLandscapeFieldPilot(RouteDefinition route, double startMeters, double endMeters,
        string? backdropJsonPath)
    {
        if (_world is null) throw new InvalidOperationException("The landscape field pilot needs a loaded route world.");
        var biomeProfile = route.Environment == RouteEnvironment.MountainBike ? "woodland" : "dryland";
        if (!string.IsNullOrWhiteSpace(backdropJsonPath))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(backdropJsonPath));
            var root = document.RootElement;
            if (!string.Equals(root.GetProperty("id").GetString(), route.Id, StringComparison.Ordinal))
                throw new InvalidDataException($"Environmental pilot backdrop does not match route '{route.Id}'.");
            if (root.TryGetProperty("biomeProfile", out var profileElement)
                && profileElement.ValueKind == JsonValueKind.String
                && profileElement.GetString() is { Length: > 0 } declaredProfile)
                biomeProfile = declaredProfile.Trim().ToLowerInvariant();
        }
        var routeRoot = _world.GetNode<Node3D>("RouteGeometry");
        var sceneryBatches = routeRoot.GetChildren().OfType<MultiMeshInstance3D>()
            .Where(batch => batch.Name.ToString().StartsWith("Scenery_", StringComparison.Ordinal)).ToArray();
        if (sceneryBatches.Length == 0 || sceneryBatches.All(batch => !batch.Visible))
            throw new InvalidOperationException($"The production route did not create visible pilot vegetation for '{route.Id}'.");
        var environmentBackdrop = routeRoot.GetNodeOrNull<EnvironmentBackdropLayer>("EnvironmentBackdrop");
        if (environmentBackdrop is null || environmentBackdrop.BiomeProfile != biomeProfile)
            throw new InvalidOperationException($"The production route did not load its '{biomeProfile}' study backdrop for '{route.Id}'.");
        if (Math.Abs(environmentBackdrop.PilotStartMeters - startMeters) > .1
            || Math.Abs(environmentBackdrop.PilotEndMeters - endMeters) > .1)
            throw new InvalidOperationException($"The embedded '{biomeProfile}' pilot window for '{route.Id}' is " +
                $"{environmentBackdrop.PilotStartMeters:F0}-{environmentBackdrop.PilotEndMeters:F0} m, " +
                $"not the requested {startMeters:F0}-{endMeters:F0} m. Rebuild the route package from its current sidecar.");
        // Keep terrain visibility under the production distance-based LOD
        // controller during review captures. Hiding far terrain left a 200 m
        // high-resolution island surrounded by the low-resolution backdrop,
        // exposing a colour seam that riders do not see during normal traversal.
        // The route loader already created the deterministic field and backdrop;
        // rebuilding either here used duplicate scene names and hid production
        // instance batches from diagnostics.
        GD.Print($"[LandscapeFieldPilot] route={route.Id} section={startMeters:F0}-{endMeters:F0}m " +
            $"productionSceneryBatches={sceneryBatches.Length} visibleSceneryBatches={sceneryBatches.Count(batch => batch.Visible)} " +
            $"biome={environmentBackdrop.BiomeProfile} backdropTriangles={environmentBackdrop.TriangleCount}");
    }

    /// <summary>
    /// Adds an optional LINZ DEM backdrop for local Alpha.101 visual studies.
    /// It is built at the source grid spacing, fills NoData holes for the study,
    /// and leaves a narrow clearance around the pilot section of production terrain. No route
    /// sidecar or shipped route asset is changed.
    /// </summary>
    private static void AddEnvironmentalStudyBackdrop(Node3D routeRoot, VisualRoute route,
        string routeId, string jsonPath, double pilotStartMeters, double pilotEndMeters)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(jsonPath));
        var root = document.RootElement;
        var dataRoute = root.GetProperty("id").GetString();
        if (!string.Equals(dataRoute, routeId, StringComparison.Ordinal))
            throw new InvalidDataException($"Backdrop route {dataRoute} does not match pilot route {routeId}.");
        var farChunk = root.GetProperty("farChunks").EnumerateArray().FirstOrDefault();
        if (farChunk.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Environmental study DEM has no far terrain chunk.");
        var cellColumns = farChunk.GetProperty("columns").GetInt32();
        var cellRows = farChunk.GetProperty("rows").GetInt32();
        var columns = cellColumns + 1;
        var rows = cellRows + 1;
        var originX = farChunk.GetProperty("originX").GetSingle();
        var originZ = farChunk.GetProperty("originZ").GetSingle();
        var spacing = root.GetProperty("farSpacingMeters").GetSingle();
        var routeStartElevation = root.GetProperty("routeStartElevationMeters").GetSingle();
        var verticalBias = root.GetProperty("farVerticalBiasMeters").GetSingle();
        var sourceValues = farChunk.GetProperty("elevationsMeters").EnumerateArray().ToArray();
        var sourceCellMask = farChunk.GetProperty("cellMask").EnumerateArray()
            .Select(value => value.GetBoolean()).ToArray();
        if (cellColumns < 1 || cellRows < 1
            || sourceValues.Length != columns * rows
            || sourceCellMask.Length != cellColumns * cellRows
            || spacing <= 0)
            throw new InvalidDataException("Environmental study DEM grid dimensions are inconsistent.");

        var heights = new float?[sourceValues.Length];
        for (var i = 0; i < sourceValues.Length; i++)
            if (sourceValues[i].ValueKind == JsonValueKind.Number)
                heights[i] = sourceValues[i].GetSingle();

        // Sparse LINZ coverage left white slits across the distant ridge. The
        // source mask describes which route-side cells were originally emitted;
        // it is not an elevation mask. For this study-only backdrop, extend the
        // nearest valid DEM sample across NoData gaps, then smooth the 50 m grid
        // lightly so missing source coverage cannot open holes in the skyline.
        var missingVerticesFilled = 0;
        var nearestSource = new int[sourceValues.Length];
        Array.Fill(nearestSource, -1);
        var fillQueue = new Queue<int>(sourceValues.Length);
        var fillOffsets = new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1) };
        for (var index = 0; index < heights.Length; index++)
        {
            if (heights[index] is null) continue;
            nearestSource[index] = index;
            fillQueue.Enqueue(index);
        }
        while (fillQueue.TryDequeue(out var index))
        {
            var x = index % columns;
            var z = index / columns;
            foreach (var (dx, dz) in fillOffsets)
            {
                var nx = x + dx;
                var nz = z + dz;
                if (nx < 0 || nx >= columns || nz < 0 || nz >= rows) continue;
                var neighbour = nz * columns + nx;
                if (nearestSource[neighbour] >= 0) continue;
                nearestSource[neighbour] = nearestSource[index];
                fillQueue.Enqueue(neighbour);
            }
        }
        for (var index = 0; index < heights.Length; index++)
        {
            if (heights[index] is not null) continue;
            var nearest = nearestSource[index];
            if (nearest < 0 || heights[nearest] is not { } elevation) continue;
            heights[index] = elevation;
            missingVerticesFilled++;
        }
        // The 50 m source DEM is far-horizon context, not near riding terrain.
        // A single weak pass left sharp triangular teeth in the skyline, so use
        // two restrained passes to remove grid-scale spikes while retaining the
        // broad Central Otago ridge profile.
        for (var smoothingPass = 0; smoothingPass < 2; smoothingPass++)
        {
            var sourceHeights = heights.ToArray();
            var smoothedHeights = sourceHeights.ToArray();
            for (var z = 1; z < rows - 1; z++)
            for (var x = 1; x < columns - 1; x++)
            {
                var index = z * columns + x;
                if (sourceHeights[index] is not { } current) continue;
                double total = 0;
                var count = 0;
                for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    if (sourceHeights[(z + dz) * columns + x + dx] is not { } neighbour) continue;
                    total += neighbour;
                    count++;
                }
                if (count >= 6) smoothedHeights[index] = Mathf.Lerp(current, (float)(total / count), .30f);
            }
            heights = smoothedHeights;
        }

        // The DEM backdrop is a short-lived study aid around a bounded section.
        // Clipping against every point of a production route removes hundreds
        // of kilometres of background terrain from the shared grid and leaves
        // ragged skyline cuts. Keep the terrain clearance local to this pilot.
        var routePoints = route.Samples
            .Where(sample => sample.DistanceMeters >= pilotStartMeters - 150
                && sample.DistanceMeters <= pilotEndMeters + 150)
            .Select(sample => new Vector2(sample.Position.X, sample.Position.Z)).ToArray();
        if (routePoints.Length == 0) throw new InvalidDataException("Pilot section has no terrain-distance samples.");
        float RouteClearance(Vector3 point)
        {
            var horizontal = new Vector2(point.X, point.Z);
            var nearestSquared = float.PositiveInfinity;
            foreach (var routePoint in routePoints)
                nearestSquared = Math.Min(nearestSquared, horizontal.DistanceSquaredTo(routePoint));
            return MathF.Sqrt(nearestSquared);
        }

        var vertices = new Vector3[sourceValues.Length];
        var colors = new Color[sourceValues.Length];
        var routeClearances = new float[sourceValues.Length];
        var validVertices = 0;
        for (var z = 0; z < rows; z++)
        for (var x = 0; x < columns; x++)
        {
            var index = z * columns + x;
            if (heights[index] is not { } elevation) continue;
            validVertices++;
            var worldHeight = elevation - routeStartElevation + verticalBias;
            vertices[index] = new Vector3(originX + x * spacing, worldHeight, originZ + z * spacing);
            routeClearances[index] = RouteClearance(vertices[index]);
            var altitude = Mathf.Clamp((elevation - 150f) / 1050f, 0f, 1f);
            var palette = new Color(.30f, .34f, .28f).Lerp(new Color(.43f, .46f, .42f),
                MathF.Pow(altitude, .78f));
            var minimumNeighbour = elevation;
            var maximumNeighbour = elevation;
            foreach (var (dx, dz) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            {
                var nx = x + dx;
                var nz = z + dz;
                if (nx < 0 || nx >= columns || nz < 0 || nz >= rows
                    || heights[nz * columns + nx] is not { } neighbour) continue;
                minimumNeighbour = Math.Min(minimumNeighbour, neighbour);
                maximumNeighbour = Math.Max(maximumNeighbour, neighbour);
            }
            var exposedRock = Mathf.Clamp((maximumNeighbour - minimumNeighbour) / (spacing * .62f), 0f, .34f);
            palette = palette.Lerp(new Color(.43f, .44f, .41f), exposedRock);
            var variation = .955f + (((uint)index * 37u + 11u) % 23u) / 255f;
            colors[index] = palette * variation;
        }

        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var triangles = 0;
        var noDataCells = 0;
        var sourceMaskedCellsFilled = 0;
        var routeClippedCells = 0;
        void AddTriangle(int a, int b, int c)
        {
            if (heights[a] is null || heights[b] is null || heights[c] is null)
            {
                noDataCells++;
                return;
            }
            if (routeClearances[a] < 260f || routeClearances[b] < 260f || routeClearances[c] < 260f)
            {
                routeClippedCells++;
                return;
            }
            surface.SetColor(colors[a]); surface.AddVertex(vertices[a]);
            surface.SetColor(colors[b]); surface.AddVertex(vertices[b]);
            surface.SetColor(colors[c]); surface.AddVertex(vertices[c]);
            triangles++;
        }
        for (var z = 0; z < cellRows; z++)
        for (var x = 0; x < cellColumns; x++)
        {
            var cellIndex = z * cellColumns + x;
            var northWest = z * columns + x;
            var northEast = northWest + 1;
            var southWest = northWest + columns;
            var southEast = southWest + 1;
            var validCount = (heights[northWest] is null ? 0 : 1)
                + (heights[northEast] is null ? 0 : 1)
                + (heights[southWest] is null ? 0 : 1)
                + (heights[southEast] is null ? 0 : 1);
            if (validCount < 3)
            {
                noDataCells++;
                continue;
            }
            if (validCount == 4 && !sourceCellMask[cellIndex])
            {
                sourceMaskedCellsFilled++;
            }
            var ring = new[] { northWest, southWest, southEast, northEast };
            var validRing = ring.Where(index => heights[index] is not null).ToArray();
            AddTriangle(validRing[0], validRing[1], validRing[2]);
            if (validCount == 4) AddTriangle(validRing[0], validRing[2], validRing[3]);
        }
        if (triangles == 0) throw new InvalidDataException("Environmental study DEM produced no usable distant terrain.");
        surface.Index();
        surface.GenerateNormals();
        var mesh = surface.Commit();
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Roughness = .96f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        });
        routeRoot.AddChild(new MeshInstance3D
        {
            Name = "EnvironmentalStudyLinzBackdrop",
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityRangeBegin = 220,
            VisibilityRangeBeginMargin = 60,
            VisibilityRangeEnd = 12_000,
            VisibilityRangeEndMargin = 700
        });
        GD.Print($"[EnvironmentalStudyBackdrop] source=LINZ-CC-BY-4.0 grid={columns}x{rows} " +
            $"spacing={spacing:F0}m validVertices={validVertices} triangles={triangles} " +
            $"noDataSkipped={noDataCells} missingVerticesFilled={missingVerticesFilled} " +
            $"sourceMaskedCellsFilled={sourceMaskedCellsFilled} nearTerrainClearanceSkipped={routeClippedCells} " +
            $"nearClearance=260m clippedPilotChainage={pilotStartMeters:F0}-{pilotEndMeters:F0}m " +
            "routeAssetsChanged=false");
    }

    private static void ApplyEnvironmentalStudyLighting(RideWorldView world, RouteDefinition route)
    {
        WodraWorldStyle.ApplyEnvironmentalProfile(world,
            route.Environment == RouteEnvironment.MountainBike ? "woodland" : "dryland");
    }

    private static void ApplyEnvironmentProbe(RideWorldView world, string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return;
        if (mode.Equals("magenta-background", StringComparison.OrdinalIgnoreCase))
        {
            var environment = world.GetChildren().OfType<WorldEnvironment>().Single().Environment;
            environment.BackgroundMode = Godot.Environment.BGMode.Color;
            environment.BackgroundColor = new Color(1, 0, 1);
            environment.FogEnabled = false;
            GD.Print("[EnvironmentProbe] mode=magenta-background");
            return;
        }
        if (mode.Equals("hide-terrain", StringComparison.OrdinalIgnoreCase))
        {
            var terrain = world.GetNodeOrNull<Node3D>("RouteGeometry/LINZTerrain");
            if (terrain is null) throw new InvalidOperationException("Environment probe could not find RouteGeometry/LINZTerrain.");
            terrain.Visible = false;
            GD.Print("[EnvironmentProbe] mode=hide-terrain");
            return;
        }
        if (mode.Equals("terrain-report", StringComparison.OrdinalIgnoreCase)
            || mode.Equals("hide-far-terrain", StringComparison.OrdinalIgnoreCase)
            || mode.Equals("hide-near-terrain", StringComparison.OrdinalIgnoreCase)
            || mode.Equals("show-only-near-terrain", StringComparison.OrdinalIgnoreCase)
            || mode.Equals("show-only-far-terrain", StringComparison.OrdinalIgnoreCase))
        {
            var terrain = world.GetNodeOrNull<Node3D>("RouteGeometry/LINZTerrain")
                ?? throw new InvalidOperationException("Environment probe could not find RouteGeometry/LINZTerrain.");
            if (terrain is TerrainLayer terrainLayer) terrainLayer.HoldVisibilityForVisualProbe = true;
            foreach (var mesh in terrain.GetChildren().OfType<MeshInstance3D>())
            {
                var name = mesh.Name.ToString();
                var local = mesh.GetAabb();
                var minY = double.PositiveInfinity;
                var maxY = double.NegativeInfinity;
                for (var corner = 0; corner < 8; corner++)
                {
                    var point = mesh.GlobalTransform * new Vector3(
                        (corner & 1) == 0 ? local.Position.X : local.End.X,
                        (corner & 2) == 0 ? local.Position.Y : local.End.Y,
                        (corner & 4) == 0 ? local.Position.Z : local.End.Z);
                    minY = Math.Min(minY, point.Y);
                    maxY = Math.Max(maxY, point.Y);
                }
                GD.Print($"[EnvironmentProbeTerrain] name={name} visible={mesh.Visible} " +
                    $"material={mesh.MaterialOverride?.GetType().Name ?? "none"} " +
                    $"minY={minY:F1} maxY={maxY:F1} local={local}");
                var hide = mode.ToLowerInvariant() switch
                {
                    "show-only-near-terrain" => !name.StartsWith("far-", StringComparison.Ordinal),
                    "show-only-far-terrain" => name.StartsWith("far-", StringComparison.Ordinal),
                    "hide-far-terrain" => name.StartsWith("far-", StringComparison.Ordinal),
                    "hide-near-terrain" => !name.StartsWith("far-", StringComparison.Ordinal),
                    _ => false
                };
                if (mode.StartsWith("show-only-", StringComparison.OrdinalIgnoreCase))
                    mesh.Visible = hide;
                else if (hide) mesh.Visible = false;
            }
            GD.Print($"[EnvironmentProbe] mode={mode}");
            return;
        }
        if (mode.Equals("hide-backdrop", StringComparison.OrdinalIgnoreCase))
        {
            var backdrop = world.GetNodeOrNull<Node3D>("RouteGeometry/EnvironmentBackdrop")
                ?? throw new InvalidOperationException("Environment probe could not find RouteGeometry/EnvironmentBackdrop.");
            backdrop.Visible = false;
            GD.Print("[EnvironmentProbe] mode=hide-backdrop");
            return;
        }
        if (mode.Equals("hide-backdrop-mid", StringComparison.OrdinalIgnoreCase)
            || mode.Equals("hide-backdrop-far", StringComparison.OrdinalIgnoreCase))
        {
            var backdrop = world.GetNodeOrNull<Node3D>("RouteGeometry/EnvironmentBackdrop")
                ?? throw new InvalidOperationException("Environment probe could not find RouteGeometry/EnvironmentBackdrop.");
            var targetName = mode.EndsWith("-mid", StringComparison.OrdinalIgnoreCase)
                ? "MidBackdrop" : "FarBackdrop";
            var target = backdrop.GetNodeOrNull<MeshInstance3D>(targetName)
                ?? throw new InvalidOperationException($"Environment probe could not find {targetName}.");
            target.Visible = false;
            GD.Print($"[EnvironmentProbe] mode={mode} hidden={targetName}");
            return;
        }
        if (mode.Equals("disable-shadows", StringComparison.OrdinalIgnoreCase))
        {
            var sun = world.GetNodeOrNull<DirectionalLight3D>("Sun")
                ?? throw new InvalidOperationException("Environment probe could not find the Sun light.");
            sun.ShadowEnabled = false;
            GD.Print("[EnvironmentProbe] mode=disable-shadows");
            return;
        }
        if (mode.Equals("canopy-contact-off", StringComparison.OrdinalIgnoreCase))
        {
            var terrain = world.GetNodeOrNull<Node3D>("RouteGeometry/LINZTerrain")
                ?? throw new InvalidOperationException("Environment probe could not find RouteGeometry/LINZTerrain.");
            var updated = 0;
            foreach (var mesh in terrain.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            {
                if (mesh.MaterialOverride is not ShaderMaterial material
                    || material.Shader?.Code.Contains("canopy_contact_strength", StringComparison.Ordinal) != true)
                    continue;
                material.SetShaderParameter("canopy_contact_strength", 0f);
                updated++;
            }
            if (updated == 0)
                throw new InvalidOperationException("Environment probe found no terrain canopy-contact materials.");
            GD.Print($"[EnvironmentProbe] mode=canopy-contact-off materials={updated}");
            return;
        }
        throw new ArgumentException($"Unsupported environment probe '{mode}'.");
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    private async Task CaptureMotionFrames(Viewport viewport, string output, int frameCount)
    {
        var directory = Path.Combine(output, "motion-frames");
        Directory.CreateDirectory(directory);
        var steeringDown = false;
        for (var frame = 0; frame < frameCount; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var shouldSteer = frame >= 20 && frame < 60;
            if (shouldSteer != steeringDown)
            {
                SendSteering(Key.Right, shouldSteer);
                steeringDown = shouldSteer;
            }
            CaptureViewport(viewport, Path.Combine(directory, $"frame_{frame:D5}.png"));
        }
        if (steeringDown) SendSteering(Key.Right, false);
        GD.Print($"[GraphicsV2] captured {frameCount} RideScreen motion frames at {directory}");
    }

    private void WriteMetadata(string output, Node screen, Window window, int riders, string profile)
    {
        var viewport = screen.GetViewport();
        var index = DisplayServer.WindowGetCurrentScreen();
        var lines = new[]
        {
            "engine=" + Engine.GetVersionInfo()["string"].AsString(),
            "graphics_profile=" + profile,
            "quality=" + _graphicsQuality,
            "renderer=" + RenderingServer.GetCurrentRenderingMethod(),
            "driver=" + RenderingServer.GetCurrentRenderingDriverName(),
            "gpu=" + RenderingServer.GetVideoAdapterName(),
            "cpu=" + OS.GetProcessorName(),
            "route_id=" + _routeId,
            "packaged_routes_dir=" + (System.Environment.GetEnvironmentVariable("WODRA_PACKAGED_ROUTES_DIR") ?? "default"),
            "camera_view=" + _cameraView,
            "requested_start_distance_m=" + _requestedStartDistanceMeters.ToString("F2", CultureInfo.InvariantCulture),
            "capture_distance_m=" + _captureDistanceMeters.ToString("F2", CultureInfo.InvariantCulture),
            "actual_window=" + DisplayServer.WindowGetSize(),
            "actual_viewport=" + viewport.GetVisibleRect().Size,
            "content_scale=" + window.ContentScaleFactor.ToString(CultureInfo.InvariantCulture),
            "final_transform=" + viewport.GetFinalTransform(),
            "refresh_hz=" + DisplayServer.ScreenGetRefreshRate(index).ToString("F3", CultureInfo.InvariantCulture),
            "vsync=" + DisplayServer.WindowGetVsyncMode(),
            "visible_riders=" + riders.ToString(CultureInfo.InvariantCulture),
            "test_power_wkg=" + GameBootstrap.Settings.DummyTrainer.WattsPerKg.ToString("F2", CultureInfo.InvariantCulture),
            "scene_setup_ms=" + _sceneSetupMs.ToString("F1", CultureInfo.InvariantCulture),
            "route_load_ms=" + _routeLoadMs.ToString("F1", CultureInfo.InvariantCulture),
            "warmup_ms=" + _warmupMs.ToString("F1", CultureInfo.InvariantCulture),
            "warmup_frames=" + _warmupFrames.ToString(CultureInfo.InvariantCulture),
            "pipeline_compilations_process_start=" + FormatPipelineCompilationCounts(_pipelineAtProcessStart),
            "pipeline_compilations_after_route_load=" + FormatPipelineCompilationCounts(_pipelineAfterRouteLoad),
            "pipeline_compilations_after_warmup=" + FormatPipelineCompilationCounts(_pipelineAfterWarmup),
            "system_working_set_bytes=" + _systemWorkingSetBytes.ToString(CultureInfo.InvariantCulture),
            "private_commit_bytes=" + _privateCommitBytes.ToString(CultureInfo.InvariantCulture)
        };
        File.WriteAllLines(Path.Combine(output, "metadata.txt"), lines, new UTF8Encoding(false));
    }

    private static (long? Mesh, long? Surface, long? Draw, long? Specialization) CapturePipelineCompilationCounts() =>
        (ReadReviewCounter(Performance.Monitor.PipelineCompilationsMesh),
            ReadReviewCounter(Performance.Monitor.PipelineCompilationsSurface),
            ReadReviewCounter(Performance.Monitor.PipelineCompilationsDraw),
            ReadReviewCounter(Performance.Monitor.PipelineCompilationsSpecialization));

    private static string FormatPipelineCompilationCounts((long? Mesh, long? Surface, long? Draw, long? Specialization) counts) =>
        $"mesh={FormatCount(counts.Mesh)};surface={FormatCount(counts.Surface)};draw={FormatCount(counts.Draw)};specialization={FormatCount(counts.Specialization)}";

    private static string FormatCount(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "unavailable";

    private async Task ShutdownAndQuit(int exitCode)
    {
        _recording = false;
        _memoryProcess?.Dispose();
        _memoryProcess = null;
        if (_rideScreen is not null && GodotObject.IsInstanceValid(_rideScreen)) _rideScreen.QueueFree();
        _session = null;
        _world = null;
        _hud = null;
        _rideScreen = null;
        await Settle(3);
        RenderingServer.ForceSync();
        GetTree().Quit(exitCode);
    }

    private static void SendSteering(Key key, bool pressed) => Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });
    private static long? ReadReviewCounter(Performance.Monitor monitor)
    {
        try
        {
            var value = Performance.GetMonitor(monitor);
            return double.IsFinite(value) && value >= 0 ? (long)Math.Round(value) : null;
        }
        catch { return null; }
    }

    private void SampleProcessMemory(bool force = false)
    {
        var now = Time.GetTicksUsec();
        if (!force && _memoryProcess is null) return;
        if (!force && now - _lastMemorySampleUsec < 1_000_000) return;
        _memoryProcess ??= Process.GetCurrentProcess();
        _memoryProcess.Refresh();
        _systemWorkingSetBytes = _memoryProcess.WorkingSet64;
        _privateCommitBytes = _memoryProcess.PrivateMemorySize64;
        var totalCpuMs = _memoryProcess.TotalProcessorTime.TotalMilliseconds;
        if (_lastTotalCpuMs is { } previousCpu && _lastCpuSampleUsec > 0 && now > _lastCpuSampleUsec)
        {
            var intervalMs = (now - _lastCpuSampleUsec) / 1000d;
            var cpuDeltaMs = Math.Max(0, totalCpuMs - previousCpu);
            _processCpuPercent = Math.Clamp(100 * cpuDeltaMs / (intervalMs * Math.Max(1, System.Environment.ProcessorCount)), 0, 100);
        }
        _lastTotalCpuMs = totalCpuMs;
        _lastCpuSampleUsec = now;
        _lastMemorySampleUsec = now;
    }
    private async Task Settle(int frames) { for (var i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}
