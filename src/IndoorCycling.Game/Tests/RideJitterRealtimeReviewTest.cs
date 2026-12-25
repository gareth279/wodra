using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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
    private ulong _startedAt;
    private ulong _lastFrameAt;
    private double _sceneSetupMs;
    private double _routeLoadMs;
    private double _warmupMs;
    private int _warmupFrames;

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        try
        {
            var sceneSetupStarted = Time.GetTicksUsec();
            var args = OS.GetCmdlineUserArgs();
            var studyArg = args.FirstOrDefault(arg => arg.StartsWith("--visual-study=", StringComparison.Ordinal));
            var study = studyArg?.Split('=', 2)[1];
            var windowArg = args.FirstOrDefault(arg => arg.StartsWith("--graphics-v2-window=", StringComparison.Ordinal));
            var reviewWindowSize = windowArg is null ? new Vector2I(1152, 648) : ParseWindowSize(windowArg.Split('=', 2)[1]);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(reviewWindowSize);
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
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
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Enabled);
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
                await CaptureVegetationPilotLocations(output, pilotCaptures, requestedCameraView);
                WriteMetadata(output, screen, mainWindow, requestedRiderCount, _graphicsProfile);
                GD.Print($"[VegetationPilotCapture] PASS route={_routeId} locations={pilotCaptures.Length} " +
                    $"quality={graphicsQuality} renderer={RenderingServer.GetCurrentRenderingMethod()} " +
                    $"driver={RenderingServer.GetCurrentRenderingDriverName()} output={output}");
                await ShutdownAndQuit(0);
                return;
            }
            var targetDistance = startDistanceMeters + 80;
            var warmupStarted = Time.GetTicksUsec();
            while (_warmupFrames < 3600 &&
                   (_session.CurrentRideState.DistanceMeters < targetDistance || (study is null && _session.CurrentRideState.VirtualSpeedKph < 18)))
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _warmupFrames++;
            }
            _warmupMs = (Time.GetTicksUsec() - warmupStarted) / 1000d;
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
            GD.Print($"[RideJitterReview] route={_session.CurrentRoute?.Id} profile={_graphicsProfile} camera={requestedCameraView} visibleRiderCount={visibleRiders.Length} totalRiderNodes={riders.Length} window={DisplayServer.WindowGetSize()} viewport={screen.GetViewport().GetVisibleRect().Size} contentScale={mainWindow.ContentScaleFactor} finalTransform={screen.GetViewport().GetFinalTransform()} windowMode={DisplayServer.WindowGetMode()} screen={screenIndex} refreshHz={DisplayServer.ScreenGetRefreshRate(screenIndex)} vsync={DisplayServer.WindowGetVsyncMode()} renderer={RenderingServer.GetCurrentRenderingMethod()} driver={RenderingServer.GetCurrentRenderingDriverName()} cpu={OS.GetName()} {OS.GetProcessorName()} gpu={RenderingServer.GetVideoAdapterName()} videoMemoryBytes={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed)}");

            // Save matched in-game review media outside the measured intervals.
            hud.SetDebugDisplayEnabled(false);
            hud.SetStatus(string.Empty);
            await Settle(12);
            _captureDistanceMeters = _session.CurrentRideState.DistanceMeters;
            if (study == "prototype")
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
                var validationCsv = Path.Combine(output, "production-scenery-ride.csv");
                File.WriteAllText(validationCsv, _csv.ToString(), new UTF8Encoding(false));
                WriteSummary(validationCsv, Path.Combine(output, "production-scenery-summary.txt"));
                CaptureViewport(screen.GetViewport(), Path.Combine(output, "ride-screen-end.png"));
                WriteMetadata(output, screen, mainWindow, requestedRiderCount, _graphicsProfile);
                GD.Print($"[ProductionSceneryRide] PASS route={_routeId} quality={graphicsQuality} distance={_session.CurrentRideState.DistanceMeters:F1}m frames={_csv.ToString().Count(c => c == '\n') - 1} csv={validationCsv}");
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
        var manifest = new StringBuilder("route,location,requested_distance_m,capture_distance_m,camera,quality,renderer,driver,gpu,rider_camera_image,hud_free_image\n");
        foreach (var location in locations)
        {
            if (location.DistanceMeters > _routeLengthMeters + .001)
                throw new ArgumentOutOfRangeException(nameof(locations), location,
                    $"Capture location exceeds route length {_routeLengthMeters:F2} m.");
            _hud.Hide();
            _hud.SetStatus(string.Empty);
            _session.JumpToRouteDistance(location.DistanceMeters.ToString("F2", CultureInfo.InvariantCulture));
            _session.ConfirmDebugDistanceJump();
            await Settle(3);
            _world.SelectCameraInspectionView(cameraView);
            await Settle(3);
            var captureDistance = _session.CurrentRideState.DistanceMeters;
            var safeName = string.Concat(location.Name.Select(character =>
                char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-')).Trim('-');
            var riderPath = Path.Combine(output, $"{safeName}-rider-camera.png");
            var sceneryPath = Path.Combine(output, $"{safeName}-hud-free.png");
            tree.Paused = true;
            try
            {
                _hud.Show();
                await Settle(2);
                CaptureViewport(viewport, riderPath);
                _hud.Hide();
                await Settle(2);
                CaptureViewport(viewport, sceneryPath);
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
                .Append(Csv(riderPath)).Append(',').Append(Csv(sceneryPath)).AppendLine();
        }
        File.WriteAllText(Path.Combine(output, "vegetation-pilot-captures.csv"), manifest.ToString(), new UTF8Encoding(false));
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
            "system_working_set_bytes=" + _systemWorkingSetBytes.ToString(CultureInfo.InvariantCulture),
            "private_commit_bytes=" + _privateCommitBytes.ToString(CultureInfo.InvariantCulture)
        };
        File.WriteAllLines(Path.Combine(output, "metadata.txt"), lines, new UTF8Encoding(false));
    }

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
    private void SampleProcessMemory(bool force = false)
    {
        var now = Time.GetTicksUsec();
        if (!force && _memoryProcess is null) return;
        if (!force && now - _lastMemorySampleUsec < 100_000) return;
        _memoryProcess ??= Process.GetCurrentProcess();
        _memoryProcess.Refresh();
        _systemWorkingSetBytes = _memoryProcess.WorkingSet64;
        _privateCommitBytes = _memoryProcess.PrivateMemorySize64;
        _lastMemorySampleUsec = now;
    }
    private async Task Settle(int frames) { for (var i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}
