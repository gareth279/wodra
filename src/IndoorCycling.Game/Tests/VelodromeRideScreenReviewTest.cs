using Godot;
using IndoorCycling.Core.Models;
using IndoorCycling.Core.Simulation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

/// <summary>Production RideScreen route-transition and rendered track review with isolated dummy data.</summary>
public partial class VelodromeRideScreenReviewTest : Node
{
    private readonly string _output = Path.Combine(Path.GetTempPath(), "WodraVelodromeRideScreenReview");
    private int _assertions;

    public override async void _Ready()
    {
        try
        {
            Directory.CreateDirectory(_output);
            var ride = GD.Load<PackedScene>("res://Scenes/RideScreen.tscn").Instantiate<Control>();
            AddChild(ride);
            await Settle(.5);
            GameBootstrap.Settings.DummyTrainer.Mode = "Watts";
            GameBootstrap.Settings.DummyTrainer.TargetWatts = 1500;
            GameBootstrap.Settings.DummyTrainer.CadenceRpm = 95;
            GameBootstrap.ConfigureFakeTrainerMode();
            GameBootstrap.Settings.DebugModeEnabled = false;
            GameBootstrap.Settings.PacerPresetId = "moderate";
            GameBootstrap.Settings.Recording.OutputFolder = Path.Combine(_output, "fit");
            var testProfile = new RiderProfileRecord(Guid.NewGuid(), "Velodrome Review Test",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 74, 9, true, 50);
            await GameBootstrap.SaveProfileAsync(testProfile);
            await GameBootstrap.SetActiveProfileAsync(testProfile.Id);
            var session = ride.GetNode<RideSessionNode>("RideSessionNode");
            var world = ride.GetNode<RideWorldView>("RideWorldView");
            var hud = ride.GetNode<HudController>("HudController");
            var road = RouteCatalog.GetById("dunedin-one-way-oval-gardens")!;
            var track = RouteCatalog.GetById("wodra-velodrome-250")
                ?? throw new InvalidOperationException("Built-in velodrome route is missing.");

            var ghostTrace = new GhostRideTrace(Enumerable.Range(0, (int)Math.Ceiling(road.DistanceMeters / 8) + 1)
                .Select(index =>
                {
                    var distance = Math.Min(road.DistanceMeters, index * 8d);
                    return new GhostRideSample(distance / 8, distance, 8, 120, 90);
                }));
            session.SetPendingGhost(new GhostRiderStateSource(ghostTrace, road.Id, "Best lap",
                timeComparisonAvailable: true, repeatRouteLap: true,
                segmentTimes: new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    ["segment.dunedin.cumberland-northbound.v1"] = 115.8
                }), Guid.NewGuid());
            if (!await session.StartTrainerSessionAsync(road)) throw new InvalidOperationException("Could not start the production road dummy ride.");
            ShowRide(ride, hud);
            await Settle(1.5);
            Assert(world.RouteGeometry is not null && session.CurrentRoute?.Id == road.Id, "production road route starts from its existing definition");
            var ghostIndicator = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/GhostIndicator");
            Assert(session.GhostRider?.Sample is not null && ghostIndicator.Visible && ghostIndicator.Text.Contains("s ahead", StringComparison.Ordinal),
                "production ghost playback displays an equal-progress signed time comparison");
            Capture("road-before-track.png");
            hud.SetRouteEffortStatus("Cumberland Street northbound · 2:31.0 · 0.8s behind PB · 3.2s vs ghost", true);
            if (!IsHeadless)
            {
                foreach (var (size, debug) in new[]
                {
                    (new Vector2I(1280, 720), false), (new Vector2I(1920, 1080), true),
                    (new Vector2I(1920, 1080), false), (new Vector2I(2560, 1440), true)
                })
                {
                    DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                    DisplayServer.WindowSetSize(size);
                    hud.SetDebugDisplayEnabled(debug);
                    await Settle(.4);
                    AssertHudContentWithinWindow(ride, hud, $"{size.X}x{size.Y} ghost and segment status");
                    Capture($"road-segment-ghost-{size.X}x{size.Y}-debug-{debug}.png");
                }
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);
                hud.SetDebugDisplayEnabled(false);
                await Settle(.5);
                AssertHudContentWithinWindow(ride, hud, "maximized road ghost and segment status");
                Capture("road-segment-ghost-maximized.png");
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                hud.SetDebugDisplayEnabled(false);
                await Settle(.5);
                AssertHudContentWithinWindow(ride, hud, "fullscreen ghost and segment status");
                Capture("road-segment-ghost-fullscreen.png");
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                DisplayServer.WindowSetSize(new Vector2I(1152, 648));
            }
            hud.SetRouteEffortStatus(null, false);
            hud.SetGhostIndicator(null);
            await session.ExitToRouteSelectionAsync();

            if (!await session.StartTrainerSessionAsync(track, RideActivityMode.Flying200))
                throw new InvalidOperationException("Could not start the production velodrome dummy ride.");
            ShowRide(ride, hud);
            if (!IsHeadless)
            {
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                DisplayServer.WindowSetSize(new Vector2I(1152, 648));
                await Settle(.5);
                AssertHudContentWithinWindow(ride, hud, "windowed velodrome");
                Capture("velodrome-windowed.png");
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);
                await Settle(.5);
                AssertHudContentWithinWindow(ride, hud, "maximized velodrome");
                Capture("velodrome-maximized.png");
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                await Settle(.5);
                AssertHudContentWithinWindow(ride, hud, "fullscreen velodrome");
                Capture("velodrome-fullscreen.png");
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                DisplayServer.WindowSetSize(new Vector2I(1152, 648));
                await Settle(.3);
            }
            GameFeaturesPreference.Set(false);
            var achievementToast = hud.GetNode<Control>("AchievementNotification");
            hud.ShowAchievementNotification("Must respect the disabled preference");
            Assert(!achievementToast.IsVisibleInTree(), "achievement tracking display remains hidden when Game features are disabled");
            GameFeaturesPreference.Set(true);
            hud.ShowAchievementNotification("First 100 km");
            Assert(achievementToast.IsVisibleInTree(), "achievement notification can appear with track HUD when Game features are enabled");
            await Settle(2);
            var geometry = world.RouteGeometry ?? throw new InvalidOperationException("Velodrome route did not load.");
            Assert(session.CurrentActivityMode == RideActivityMode.Flying200, "selected route activity mode reaches the production ride");
            Assert(Math.Abs(geometry.CenterlineLengthMeters - 250) < .001 && track.RouteDataVersion == 4,
                "production track uses the measured 250 m version 4 reference line");
            Assert(Math.Abs(geometry.GetPoseAtDistance(22.5).BankSlope - VelodromeRouteGeometry.BankSlopeAt(22.5)) < .001f,
                "straight banking matches the authored 13.5 degree crossfall");
            Assert(Math.Abs(geometry.GetPoseAtDistance(85).BankSlope - VelodromeRouteGeometry.BankSlopeAt(85)) < .001f &&
                Math.Abs(geometry.GetPoseAtDistance(85).BankSlope + (float)Math.Tan(43.6 * Math.PI / 180)) < .001f,
                "left-turn banking rises toward the outside on the rider's right");
            var joins = new[] { 45d, 125d, 170d, 250d };
            foreach (var join in joins)
            foreach (var lateral in new[] { -3.05f, 0f, 3.05f })
            {
                var maximumStep = 0d;
                var maximumBankStep = 0d;
                var previousHeight = lateral * geometry.GetPoseAtDistance(join - 1).BankSlope;
                var previousBank = VelodromeRouteGeometry.BankAngleDegreesAt(join - 1);
                for (var offset = -.9; offset <= .90001; offset += .1)
                {
                    var pose = geometry.GetPoseAtDistance(join + offset);
                    var height = lateral * pose.BankSlope;
                    maximumStep = Math.Max(maximumStep, Math.Abs(height - previousHeight));
                    var bank = VelodromeRouteGeometry.BankAngleDegreesAt(join + offset);
                    maximumBankStep = Math.Max(maximumBankStep, Math.Abs(bank - previousBank));
                    previousHeight = height;
                    previousBank = bank;
                }
                Assert(maximumStep < .045 && maximumBankStep < .3,
                    $"banked surface is continuous at join {join:F0} m for lateral line {lateral:F2} m (height step={maximumStep:F3} m, bank step={maximumBankStep:F3}°)");
            }
            for (var lap = 0; lap < 10; lap++)
            foreach (var join in joins)
            {
                var before = VelodromeRouteGeometry.BankAngleDegreesAt(lap * 250 + join - .1);
                var after = VelodromeRouteGeometry.BankAngleDegreesAt(lap * 250 + join + .1);
                Assert(Math.Abs(after - before) < .5,
                    $"bank transition remains continuous through lap {lap + 1} join {join:F0} m");
            }
            Assert(track.GetGradientAt(85) == 0 && track.TotalAscentMeters == 0, "visual banking does not affect route grade or ascent");
            Assert(world.GetNodeOrNull<Node3D>("RouteGeometry/VelodromeEnvironment") is not null,
                "track geometry is built by its environment renderer");
            var trackEnvironment = world.GetNode<Node3D>("RouteGeometry/VelodromeEnvironment");
            var racingMeshes = GetTree().GetNodesInGroup("VelodromeTrackSurfaces").OfType<MeshInstance3D>()
                .Where(mesh => mesh.GetParent() == trackEnvironment).ToArray();
            Assert(racingMeshes.Length >= 6 && racingMeshes.All(mesh =>
                {
                    var faces = mesh.Mesh?.GetFaces() ?? Array.Empty<Vector3>();
                    return faces.Length > 0 && faces.Length % 3 == 0 &&
                        Enumerable.Range(0, faces.Length / 3).All(index =>
                        {
                            var a = faces[index * 3]; var b = faces[index * 3 + 1]; var c = faces[index * 3 + 2];
                            return a.IsFinite() && b.IsFinite() && c.IsFinite() && (b - a).Cross(c - a).LengthSquared() > 1e-8f;
                        });
                }), $"production racing surface meshes have finite, non-degenerate triangles (meshes={racingMeshes.Length}, faces={string.Join(',', racingMeshes.Select(mesh => mesh.Mesh?.GetFaces().Length ?? 0))})");
            Assert(world.GetNodeOrNull<Node3D>("RouteGeometry/AmbientActors") is null &&
                world.GetNodeOrNull<Node3D>("RouteGeometry/BackgroundStreets") is null,
                "road traffic and scenery are absent on the velodrome");
            Assert(world.GetNodeOrNull<Node3D>("RouteGeometry/CollectibleCats") is null && world.PacerRiderState is null &&
                session.GhostRider is null, "unsupported track pacers, ghosts and collectibles remain absent");
            Assert(world.LocalAiRiderCount == 0,
                "road AI rider traffic is absent on the velodrome");
            var effortStatus = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/TrackEffortStatus");
            Assert(effortStatus.IsVisibleInTree() &&
                (effortStatus.Text.Contains("50 m", StringComparison.Ordinal) || effortStatus.Text.Contains("Flying 200 m", StringComparison.Ordinal)),
				$"track HUD displays run-up or live flying-effort status ({effortStatus.Text})");
            var player = world.PlayerRider ?? throw new InvalidOperationException("Production rider visual is missing.");
            Assert(player.GlobalPosition.IsFinite(), "track rider has a finite rendered transform");
            Assert(track.Capabilities.MaximumLateralOffsetMeters >= 3.05f &&
                track.Capabilities.DefaultLateralOffsetMeters == 0,
                "production track keeps the rider on the 7 m racing surface by default");
            Assert(Math.Abs(world.GetDiagnosticState().RiderLateralOffsetMeters - world.CurrentLateralOffsetMeters) < .001,
                "world diagnostics report the current steering-controlled rider lateral offset");

            if (!IsHeadless)
            {
                // Sweep the rendered production track at named route chainages.
                // This test-only camera/rider placement does not alter RideState.
                var environment = world.GetNode<Node3D>("RouteGeometry/VelodromeEnvironment");
                var overheadHiddenMeshes = environment.GetChildren().OfType<MeshInstance3D>()
                    .Where(mesh => !mesh.IsInGroup("VelodromeTrackSurfaces") && mesh.Name != "StartFinishLine" && mesh.Visible)
                    .ToArray();
                foreach (var mesh in overheadHiddenMeshes) mesh.Visible = false;
                hud.Hide();
                achievementToast.Hide();
                world.SetProcess(false);
                world.SetPhysicsProcess(false);
                var camera = world.InspectionCamera;
                camera.SetProcess(false);
                camera.Projection = Camera3D.ProjectionType.Orthogonal;
                camera.Size = 125;
                var trackCenter = ProceduralRoad.ToGodot(geometry.BoundsCenter);
                camera.GlobalPosition = trackCenter + Vector3.Up * 100;
                camera.LookAt(trackCenter, Vector3.Forward);
                camera.MakeCurrent();
                await Settle(.2);
                Capture("velodrome-overhead.png");

                camera.Projection = Camera3D.ProjectionType.Perspective;
                camera.SetView(RiderCameraView.GameplayRefined);
                foreach (var (distance, name) in new[]
                {
                    (25d, "first-corner-bank-transition-before"),
                    (35d, "first-corner-bank-transition-during"),
                    (45d, "first-corner-bank-transition-at-join"),
                    (55d, "first-corner-bank-transition-after"),
                    (65d, "first-corner-bank-transition-end"),
                    (20d, "start-finish-straight"),
                    (45.5d, "first-corner-entry"),
                    (85d, "first-corner-middle"),
                    (125d, "first-corner-exit-at-join"),
                    (135d, "first-corner-exit-transition-during"),
                    (145d, "first-corner-exit-transition-end"),
                    (125.5d, "back-straight-exit"),
                    (150d, "second-corner-bank-transition-before"),
                    (160d, "second-corner-bank-transition-during"),
                    (170d, "second-corner-bank-transition-at-join"),
                    (180d, "second-corner-bank-transition-after"),
                    (190d, "second-corner-bank-transition-end"),
                    (170.5d, "second-corner-entry"),
                    (210d, "second-corner-middle"),
                    (230d, "second-corner-exit-transition-before"),
                    (240d, "second-corner-exit-transition-during"),
                    (250d, "second-corner-exit-at-lap-seam"),
                    (260d, "second-corner-exit-transition-after"),
                    (270d, "second-corner-exit-transition-end"),
                    (245d, "finish-straight-exit"),
                    (250.5d, "lap-two-crossing"),
                    (10 * 250d + 85, "later-lap-first-corner")
                })
                {
                    var wrapped = geometry.WrapDistance(distance);
                    var pose = geometry.GetPoseAtDistance(wrapped);
                    var state = new RiderState("player", "You", track.Id, distance, wrapped,
                        (int)Math.Floor(distance / track.DistanceMeters) + 1, 0, 10, 1500, 95, false, 0);
                    player.UpdateFromRiderState(state, pose, track.GetGradientAt(wrapped), .016);
                    camera.ResetFollow();
                    camera.Follow(player.GlobalPosition, ProceduralRoad.ToGodot(pose.Forward), .016,
                        player.GetStableLocalVisualBounds(), player.GlobalTransform, hud.GetCameraSafeViewportRect());
                    var visualInput = RiderVisualInputMath.Create(state, pose, track.GetGradientAt(wrapped));
                    Assert((player.GlobalPosition -
                            new Vector3(visualInput.Position.X, visualInput.Position.Y, visualInput.Position.Z)).Length() < .001f,
                        $"rendered rider follows the banked surface and camera at {name}");
                    var inside = new Vector3(trackCenter.X - pose.Position.X, 0,
                        trackCenter.Z - pose.Position.Z).Normalized();
                    var left = RiderLaneMath.LocalLeft(pose.Forward);
                    var surfaceUp = (Vector3.Up - new Vector3(left.X, 0, left.Z) * pose.BankSlope).Normalized();
                    Assert(player.GlobalBasis.Y.Dot(inside) > .15f,
                        $"rider's upper body leans toward the oval interior at {name} (up={player.GlobalBasis.Y}, inside={inside}, dot={player.GlobalBasis.Y.Dot(inside):F3})");
                    Assert(player.GlobalBasis.Y.Dot(surfaceUp) > .94f,
                        $"bicycle orientation follows the banked riding surface at {name}");
                    var frontWheel = player.FindChildren("FrontWheelSpin", "Node3D", recursive: true, owned: false)
                        .OfType<Node3D>().Single();
                    var rearWheel = player.FindChildren("RearWheelSpin", "Node3D", recursive: true, owned: false)
                        .OfType<Node3D>().Single();
                    foreach (var (wheel, offsetMeters, wheelName) in new[]
                    {
                        (frontWheel, .51f, "front"), (rearWheel, -.51f, "rear")
                    })
                    {
                        var wheelPose = geometry.GetPoseAtDistance(geometry.WrapDistance(wrapped + offsetMeters));
                        var wheelLeft = RiderLaneMath.LocalLeft(wheelPose.Forward);
                        var wheelSurfaceUp = (Vector3.Up - new Vector3(wheelLeft.X, 0, wheelLeft.Z) * wheelPose.BankSlope).Normalized();
                        var hubHeight = (wheel.GlobalPosition - ProceduralRoad.ToGodot(wheelPose.Position)).Dot(wheelSurfaceUp);
                        var expectedHubHeight = .35f + .04f * wheelSurfaceUp.Y;
                        Assert(MathF.Abs(hubHeight - expectedHubHeight) < .08f,
                            $"{wheelName} wheel stays seated on the racing surface at {name} (height={hubHeight:F3}, expected={expectedHubHeight:F3})");
                    }
                    Assert(camera.GlobalPosition.IsFinite() && camera.GlobalPosition.DistanceTo(player.GlobalPosition) > 1,
                        $"chase camera remains usable at {name}");
                    await Settle(.1);
                    Capture($"velodrome-{name}.png");
                }
                world.SetProcess(true);
                world.SetPhysicsProcess(true);
                camera.SetProcess(true);
                foreach (var mesh in overheadHiddenMeshes) mesh.Visible = true;
                hud.Show();
                achievementToast.Show();

                // Confirm the requested window sizes render from the production ride.
                foreach (var (size, filename) in new[]
                {
                    (new Vector2I(1280, 720), "velodrome-1280x720.png"),
                    (new Vector2I(1920, 1080), "velodrome-1920x1080.png"),
                    (new Vector2I(2560, 1440), "velodrome-2560x1440.png")
                })
                {
                    DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                    DisplayServer.WindowSetSize(size);
                    await Settle(.5);
                    Capture(filename);
                }
            }

            if (!IsHeadless)
            {
                foreach (var (size, debug) in new[]
                {
                    (new Vector2I(960, 540), false), (new Vector2I(1152, 648), true),
                    (new Vector2I(1152, 648), false), (new Vector2I(1920, 1080), true)
                })
                {
                    DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                    DisplayServer.WindowSetSize(size);
                    hud.SetDebugDisplayEnabled(debug);
                    await Settle(.4);
                    Capture($"velodrome-{size.X}x{size.Y}-debug-{debug}-start.png");
                    if (size.X == 1152 && !debug) Capture("velodrome-achievement-notification.png");
                }
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                hud.SetDebugDisplayEnabled(false);
                await Settle(.5);
                Capture("velodrome-fullscreen.png");
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                DisplayServer.WindowSetSize(new Vector2I(1152, 648));
            }
            // Advance the actual RideScreen through multiple corners and the lap
            // seam in both rendered review and CI's headless production scene.
            for (var i = 0; i < 18; i++)
            {
                await Settle(1);
                if (!IsHeadless)
                {
                    Capture($"velodrome-motion-{i + 1:00}.png");
					File.AppendAllText(Path.Combine(_output, "motion.csv"),
						$"{session.CurrentRideState.ElapsedSeconds:F3},{session.CurrentRideState.DistanceMeters:F3},{player.GlobalPosition.X:F3},{player.GlobalPosition.Y:F3},{player.GlobalPosition.Z:F3},{world.InspectionCamera.GlobalPosition.X:F3},{world.InspectionCamera.GlobalPosition.Y:F3},{world.InspectionCamera.GlobalPosition.Z:F3}{System.Environment.NewLine}");
                }
            }

            var retry = hud.GetNode<Button>("TopHudPanel/MarginContainer/VBoxContainer/RetryTrackEffort");
            Assert(session.TrackEffortResult?.Completed == true && retry.IsVisibleInTree(),
                "a completed dummy flying effort presents its result and retry action");
            Assert(session.TrackEffortResult is { DistanceMeters: 200 } completed && completed.Splits.Count == 1 &&
                hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/TrackEffortStatus").Text.Contains("100 m", StringComparison.Ordinal) &&
                hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/TrackEffortStatus").Text.Contains("Finish", StringComparison.Ordinal),
                "the production flying result reports exact timed distance and its interpolated split");
            var pbProfileId = Guid.NewGuid();
            var pbKey = VelodromePersonalBestPolicy.Key(pbProfileId, track, RideActivityMode.Standing500);
            GameBootstrap.Settings.TrackPersonalBests[pbKey] = 41.23;
            GameBootstrap.Settings.Save();
            var reloadedSettings = AppSettings.LoadOrCreate();
            Assert(reloadedSettings.TrackPersonalBests.TryGetValue(pbKey, out var restoredTime) && Math.Abs(restoredTime - 41.23) < 1e-9,
                "track best settings survive a settings reload and remain keyed by profile");
            await session.RetryTrackEffortAsync();
            ShowRide(ride, hud);
            await Settle(.5);
            Assert(session.CurrentRoute?.Id == track.Id && session.CurrentActivityMode == RideActivityMode.Flying200 &&
                session.TrackEffortResult is null && session.CurrentRideState.DistanceMeters < 5,
                "retry restarts the same effort from its line with cleared result state");

            await session.ExitToRouteSelectionAsync();
            Assert(!effortStatus.IsVisibleInTree(), "track mode-specific HUD disappears when the ride ends");
            if (!await session.StartTrainerSessionAsync(road)) throw new InvalidOperationException("Could not restart the production road dummy ride after track.");
            ShowRide(ride, hud);
            await Settle(1.5);
            Assert(session.CurrentActivityMode == RideActivityMode.FreeRide && session.CurrentRoute?.Environment == RouteEnvironment.Road,
                "track to road transition resets activity mode and environment");
            Assert(!effortStatus.IsVisibleInTree(), "velodrome timing HUD is absent on the road");
            Assert(world.GetNodeOrNull<Node3D>("RouteGeometry/VelodromeEnvironment") is null &&
                world.GetNodeOrNull<Node3D>("RouteGeometry/AmbientActors") is not null,
                "road environment rebuild restores its traffic layer after track riding");
            Capture("road-after-track.png");
            await session.ExitToRouteSelectionAsync();

            GD.Print($"[VelodromeRideScreenReview] PASS: {_assertions} production assertions; screenshots and motion samples={_output}");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PushError($"[VelodromeRideScreenReview] FAIL: {error}");
            GetTree().Quit(1);
        }
    }

    private static bool IsHeadless => RenderingServer.GetCurrentRenderingDriverName().Contains("headless", StringComparison.OrdinalIgnoreCase)
        || RenderingServer.GetCurrentRenderingDriverName().Contains("dummy", StringComparison.OrdinalIgnoreCase)
        || DisplayServer.GetName().Contains("headless", StringComparison.OrdinalIgnoreCase);
    private static void ShowRide(Control screen, HudController hud)
    {
        var start = screen.GetNode<StartPanelController>("StartPanel");
        foreach (var child in start.GetChildren().OfType<Window>()) child.Hide();
        start.Hide();
        screen.GetNode<DeviceConnectionPanelController>("DeviceConnectionPanel").Hide();
        screen.GetNode<RouteSelectionPanelController>("RouteSelectionPanel").Hide();
        hud.Show();
    }
    private void Assert(bool condition, string message)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(message);
        GD.Print($"[VelodromeRideScreenReview] PASS: {message}");
    }
    private void AssertHudContentWithinWindow(Control screen, HudController hud, string context)
    {
        var viewport = screen.GetViewportRect();
        var topHud = hud.GetNode<Control>("TopHudPanel");
        var panel = topHud.GetGlobalRect();
        var route = hud.GetNode<Control>("RouteGradientInset").GetGlobalRect();
		var ghostControl = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/GhostIndicator");
		var ghost = ghostControl.GetGlobalRect();
		var window = screen.GetWindow();
		GD.Print($"[VelodromeRideScreenReview] geometry {context}: window={window.Size} mode={window.Mode} screen={window.CurrentScreen} display={DisplayServer.ScreenGetSize(window.CurrentScreen)} usable={DisplayServer.ScreenGetUsableRect(window.CurrentScreen)} viewport={viewport} windowViewport={window.GetVisibleRect()} contentScale={window.ContentScaleFactor} screenScale={DisplayServer.ScreenGetScale(window.CurrentScreen)} canvas={screen.GetCanvasTransform()} final={screen.GetViewport().GetFinalTransform()} panelLocal={topHud.Position}/{topHud.Size} panelScale={topHud.Scale} panelAnchors=({topHud.AnchorLeft},{topHud.AnchorTop},{topHud.AnchorRight},{topHud.AnchorBottom}) panelOffsets=({topHud.OffsetLeft},{topHud.OffsetTop},{topHud.OffsetRight},{topHud.OffsetBottom}) panelGlobal={panel} panelMinimum={topHud.GetCombinedMinimumSize()}");
		Assert(panel.Position.Y >= viewport.Position.Y && panel.End.Y <= viewport.End.Y + 1,
			$"top HUD panel fits the window at {context}: panel={panel}, viewport={viewport}");
        Assert(!panel.Intersects(route), $"top HUD and route inset do not overlap at {context}");
		Assert(!ghostControl.Visible || (ghost.Position.Y >= panel.Position.Y && ghost.End.Y <= panel.End.Y + 1),
            $"combined ghost and segment feedback stays inside the top HUD at {context}");
    }
    private async Task Settle(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    private void Capture(string name)
    {
        if (IsHeadless) return;
        RenderingServer.ForceDraw(false);
        var image = GetViewport().GetTexture().GetImage();
        if (image.IsEmpty()) throw new IOException($"Screenshot {name} was empty.");
        var path = Path.Combine(_output, name);
        if (image.SavePng(path) != Error.Ok) throw new IOException($"Screenshot {name} could not be saved.");
    }
}
