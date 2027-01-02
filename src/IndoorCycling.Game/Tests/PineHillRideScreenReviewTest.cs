using Godot;
using IndoorCycling.Core.Models;
using IndoorCycling.Core.Simulation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Diagnostics;

/// <summary>Loads the production Pine Hill loop through the default catalogue and reviews its RideScreen scenery.</summary>
public partial class PineHillRideScreenReviewTest : Node
{
    private readonly string _output = System.Environment.GetEnvironmentVariable("WODRA_REVIEW_OUTPUT")
        ?? Path.Combine(Path.GetTempPath(), "WodraPineHillReview");
    private int _assertions;
    public bool UseExistingRideScreen { get; set; }

    public override async void _Ready()
    {
        try
        {
            Directory.CreateDirectory(_output);
            var screen = UseExistingRideScreen
                ? GetParent()?.GetParent() as Control
                    ?? throw new InvalidOperationException("Packaged route review could not find the current RideScreen.")
                : GD.Load<PackedScene>("res://Scenes/RideScreen.tscn").Instantiate<Control>();
            if (!UseExistingRideScreen) AddChild(screen);
            await Frames(10);

            var profile = new RiderProfileRecord(Guid.NewGuid(), "Pine Hill Review", DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow, 74, 9, true, 50);
            var startPanel = screen.GetNode<StartPanelController>("StartPanel");
            var profileWindowWait = Stopwatch.StartNew();
            Window? profileWindow = null;
            while (profileWindow is null && profileWindowWait.Elapsed < TimeSpan.FromSeconds(10))
            {
                profileWindow = startPanel.FindChildren("", "Window", true, false)
                    .OfType<Window>().SingleOrDefault(window => window.Visible);
                if (profileWindow is null) await Frames(1);
            }
            if (profileWindow is not null)
            {
                var nameField = profileWindow.FindChildren("", "LineEdit", true, false)
                    .OfType<LineEdit>().Single(field => field.PlaceholderText == "Name");
                nameField.Text = profile.Name;
                var saveProfile = profileWindow.FindChildren("", "Button", true, false)
                    .OfType<Button>().Single(button => button.Text == "Save");
                saveProfile.EmitSignal(BaseButton.SignalName.Pressed);
                var profileSaveWait = Stopwatch.StartNew();
                while ((profileWindow.Visible || GameBootstrap.Settings.ActiveProfileId is null)
                    && profileSaveWait.Elapsed < TimeSpan.FromSeconds(10)) await Frames(1);
                Assert(!profileWindow.Visible && GameBootstrap.Settings.ActiveProfileId is not null,
                    "fresh packaged startup completes the normal new-rider profile dialog before route selection");
            }
            else
            {
                await GameBootstrap.SaveProfileAsync(profile);
                await GameBootstrap.SetActiveProfileAsync(profile.Id);
            }
            GameBootstrap.Settings.DummyTrainer.Mode = "Watts";
            GameBootstrap.Settings.DummyTrainer.TargetWatts = 1500;
            GameBootstrap.Settings.DummyTrainer.CadenceRpm = 95;
            var developerModeDisabled = string.Equals(
                System.Environment.GetEnvironmentVariable("WODRA_REVIEW_DEVELOPER_MODE"), "off",
                StringComparison.OrdinalIgnoreCase);
            GameBootstrap.Settings.DebugModeEnabled = !developerModeDisabled;
            GameBootstrap.Settings.PacerPresetId = PacerEffortPresets.All[0].Id;
            var requestedQuality = System.Environment.GetEnvironmentVariable("WODRA_REVIEW_GRAPHICS_QUALITY")?.Trim().ToLowerInvariant();
            if (requestedQuality is "low" or "medium" or "high")
                GameBootstrap.Settings.GraphicsQuality = requestedQuality;
            GameBootstrap.Settings.Recording.OutputFolder = Path.Combine(_output, "fit");
            GameBootstrap.Settings.Save();
            GameBootstrap.ConfigureFakeTrainerMode();
            if (developerModeDisabled)
                Assert(!GameBootstrap.Settings.DebugModeEnabled,
                    "packaged route review starts with developer mode disabled");

            var reviewRouteId = System.Environment.GetEnvironmentVariable("WODRA_REVIEW_ROUTE_ID")?.Trim();
            if (string.IsNullOrWhiteSpace(reviewRouteId)) reviewRouteId = "pine-hill-test";
            var route = RouteCatalog.GetById(reviewRouteId)
                ?? throw new InvalidOperationException($"Review route '{reviewRouteId}' did not load from the normal route catalogue.");
            var routeSelection = screen.GetNode<RouteSelectionPanelController>("RouteSelectionPanel");
            var chooseRoute = startPanel.FindChildren("ChooseRouteButton", "Button", true, false)
                .OfType<Button>().SingleOrDefault()
                ?? throw new InvalidOperationException("The normal pre-ride home has no Ride a route action.");
            chooseRoute.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(4);
            Assert(routeSelection.IsVisibleInTree() && !startPanel.IsVisibleInTree(),
                "normal pre-ride home opens route selection after profile setup");
            var choice = routeSelection.FindChildren("RouteChoice", "Button", true, false)
                .OfType<Button>().SingleOrDefault(button => button.Text.StartsWith(route.Name + "\n", StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"{route.Name} is missing from the default production route-selection catalogue.");
            choice.EmitSignal(BaseButton.SignalName.Pressed);
            var preview = routeSelection.GetNode<RouteElevationPreview>(
                "PanelContainer/RouteBrowserMargin/RouteBrowserLayout/Content/Preview/RouteOverview");
            var elevation = routeSelection.GetNode<RouteElevationPreview>(
                "PanelContainer/RouteBrowserMargin/RouteBrowserLayout/Content/Preview/ElevationProfile");
            if (route.Id == "pine-hill-test")
                Assert(route.Name == "Pine Hill, Dunedin" && route.RouteType == "Loop"
                    && route.DistanceMeters is > 1310 and < 1340 && route.TotalAscentMeters is > 15 and < 50,
                    $"production Pine Hill metadata retains its canonical loop geometry ({route.DistanceMeters:F1} m, {route.TotalAscentMeters:F1} m ascent)");
            else
                Assert(route.RouteType is "Loop" or "Point-to-Point"
                    && route.DistanceMeters > 0 && route.TotalAscentMeters >= 0,
                    $"production route metadata retains its canonical geometry ({route.Name}, {route.DistanceMeters:F1} m, {route.TotalAscentMeters:F1} m ascent)");
            Assert(routeSelection.SelectedRouteId == route.Id && ReferenceEquals(preview.Route, route)
                && ReferenceEquals(elevation.Route, route), "catalogue, route preview and elevation profile select the same package");
            var startRide = routeSelection.FindChildren("StartRide", "Button", true, false).OfType<Button>().Single();
            Assert(!startRide.Disabled, "production catalogue exposes an enabled Start Ride action");
            if (!IsHeadless) Capture("pine-route-selection.png");

            var loading = screen.GetNode<RouteLoadingScreenController>("RouteLoadingScreen");
            var session = screen.GetNode<RideSessionNode>("RideSessionNode");
            var world = screen.GetNode<RideWorldView>("RideWorldView");
            if (string.Equals(System.Environment.GetEnvironmentVariable("WODRA_REVIEW_CAPTURE_PERFORMANCE"), "1",
                    StringComparison.Ordinal) && route.Capabilities.SupportsTraffic)
            {
                world.AiRiderTargetCount = 11;
                GD.Print($"[PackagedRouteContinuityPerformance] requestedAiRiders={world.AiRiderTargetCount}");
            }
            var hud = screen.GetNode<HudController>("HudController");
            hud.SetDebugMode(GameBootstrap.Settings.DebugModeEnabled);
			var invalidRoute = route with { Id = "pine-hill-invalid-review", Name = "Invalid Pine Hill Review",
				Environment = (RouteEnvironment)999 };
			var invalidStart = await session.StartTrainerSessionAsync(invalidRoute);
			Assert(!invalidStart && session.LastStartFailureWasWorldLoad && loading.HasFailed
				&& !session.IsRideActive && !session.HasRideRecording && session.CurrentRideState.ElapsedSeconds == 0,
				"a route construction failure leaves simulation and FIT stopped and exposes a recovery action");
			var loadingBack = loading.FindChildren("CancelRouteLoad", "Button", true, false).OfType<Button>().Single();
			loadingBack.EmitSignal(BaseButton.SignalName.Pressed);
			await Frames(2);
			Assert(!loading.Visible && routeSelection.IsVisibleInTree(),
				"route loading failure returns cleanly to the route selector");
			var cancelBeginCount = loading.BeginCount;
			startRide.EmitSignal(BaseButton.SignalName.Pressed);
			await Frames(2);
			Assert(loading.Visible && loading.CurrentRouteId == route.Id
				&& loading.BeginCount == cancelBeginCount + 1,
				"route selection presents the loading screen before a cancellable startup");
			var loadingRouteName = loading.FindChildren("RouteName", "Label", true, false).OfType<Label>().Single();
			var loadingRouteMetadata = loading.FindChildren("RouteMetadata", "Label", true, false).OfType<Label>().Single();
			var loadingStage = loading.FindChildren("LoadingStage", "Label", true, false).OfType<Label>().Single();
			var loadingTrainerStatus = loading.FindChildren("TrainerStatus", "Label", true, false).OfType<Label>().Single();
			Assert(loadingRouteName.Text == route.Name
				&& loadingRouteMetadata.Text.Contains($"{route.DistanceMeters / 1000d:F2} km", StringComparison.Ordinal)
				&& !string.IsNullOrWhiteSpace(loadingStage.Text),
				$"loading screen shows {route.Name} metadata and a meaningful current construction stage");
			var telemetryWait = Stopwatch.StartNew();
			while (!loadingTrainerStatus.Text.Contains("Trainer connected", StringComparison.Ordinal)
				&& telemetryWait.Elapsed < TimeSpan.FromSeconds(5)) await Frames(1);
			Assert(loadingTrainerStatus.Text.Contains("Trainer connected", StringComparison.Ordinal),
				"loading screen shows the simulated trainer connection and live telemetry");
			var cancelButton = loading.FindChildren("CancelRouteLoad", "Button", true, false).OfType<Button>().Single();
			cancelButton.EmitSignal(BaseButton.SignalName.Pressed);
			var cancelWait = Stopwatch.StartNew();
			while ((!session.LastStartWasCancelled || loading.Visible || !routeSelection.IsVisibleInTree())
				&& cancelWait.Elapsed < TimeSpan.FromSeconds(20)) await Frames(1);
			Assert(session.LastStartWasCancelled && !session.IsRideActive && !session.HasRideRecording
				&& session.CurrentRideState.ElapsedSeconds == 0 && !loading.Visible && routeSelection.IsVisibleInTree(),
				"cancelling route construction returns to selection without starting the timer or FIT recording");
			var loadingBeginCount = loading.BeginCount;
            var firstStartClickedAt = DateTimeOffset.UtcNow;
            var firstDebugSnapshot = new TaskCompletionSource<DateTimeOffset>(TaskCreationOptions.RunContinuationsAsynchronously);
            void ObserveDebugSnapshot(DateTimeOffset timestamp) => firstDebugSnapshot.TrySetResult(timestamp);
            var debugSnapshotExpected = GameBootstrap.DebugModeEnabled;
            if (debugSnapshotExpected) session.DebugRideSnapshotObservedForReview += ObserveDebugSnapshot;
            startRide.EmitSignal(BaseButton.SignalName.Pressed);
            startRide.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            Assert(loading.Visible && loading.CurrentRouteId == route.Id && loading.WasPresented
                && loading.BeginCount == loadingBeginCount + 1, "Start Ride immediately presents one responsive loading screen and ignores duplicate clicks");
            Assert(!session.IsRideActive && !session.HasRideRecording && session.CurrentRideState.ElapsedSeconds == 0,
                "ride simulation, elapsed time and FIT recording remain stopped while the world is loading");
            if (!IsHeadless) Capture("pine-route-loading.png");
            var startupWait = Stopwatch.StartNew();
            while ((!session.IsRideActive || world.RouteGeometry is null || !world.IsVisibleInTree() || loading.Visible)
                && startupWait.Elapsed < TimeSpan.FromMinutes(3))
            {
                if (loading.HasFailed) throw new InvalidOperationException($"Pine Hill route loading failed: {loading.LastError}");
                await Frames(1);
            }
            if (!session.IsRideActive || world.RouteGeometry is null || !world.IsVisibleInTree() || loading.Visible)
                throw new InvalidOperationException("Pine Hill did not enter a playable ride within three minutes.");
            Assert(session.CurrentRoute?.Id == route.Id && world.RouteGeometry is { IsPointToPoint: false },
                $"production RideScreen starts the selected closed loop from the normal route catalogue ({route.Name})");
            var topHud = hud.GetNode<Control>("TopHudPanel");
            var bottomHud = hud.FindChildren("BottomBar", "PanelContainer", true, false).OfType<Control>().Single();
            var pauseButton = hud.FindChildren("PauseRideButton", "Button", true, false).OfType<Button>().Single();
            var menuButton = hud.FindChildren("MenuButton", "Button", true, false).OfType<Button>().Single();
            var speedValue = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/PrimaryMetrics/SpeedMetric/Value");
            var powerValue = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/PrimaryMetrics/PowerMetric/Value");
            var cadenceValue = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/PrimaryMetrics/CadenceMetric/Value");
            var distanceValue = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/SecondaryMetrics/DistanceMetric/Value");
            var elapsedValue = hud.GetNode<Label>("TopHudPanel/MarginContainer/VBoxContainer/SecondaryMetrics/ElapsedMetric/Value");
            var distanceAtFirstPlayableFrame = distanceValue.Text;
            var elapsedAtFirstPlayableFrame = elapsedValue.Text;
            Assert(hud.IsVisibleInTree() && topHud.IsVisibleInTree() && bottomHud.IsVisibleInTree()
                && pauseButton.IsVisibleInTree() && menuButton.IsVisibleInTree()
                && new[] { speedValue, powerValue, cadenceValue, distanceValue, elapsedValue }.All(label => label.IsVisibleInTree()),
                "first playable frame has the effective visible ride HUD, metrics, and Pause/Menu controls");
            Assert(hud.DebugOverlayCaptureVisible == GameBootstrap.Settings.DebugModeEnabled,
                "debug overlay follows the selected developer mode without hiding normal ride controls");
            if (!IsHeadless) Capture($"{route.Id}-first-playable-hud.png");
            Assert(loading.WasPresented && loading.LastRouteId == route.Id && loading.LastTotalMilliseconds > 0,
                $"loading lifecycle is measured through the first playable frame ({loading.LastTotalMilliseconds:F0} ms)");
            DateTimeOffset? firstDebugSnapshotAt = null;
            if (debugSnapshotExpected)
            {
                var snapshotWait = Stopwatch.StartNew();
                while (firstDebugSnapshotAt is null && snapshotWait.Elapsed < TimeSpan.FromSeconds(8))
                {
                    if (firstDebugSnapshot.Task.IsCompletedSuccessfully)
                        firstDebugSnapshotAt = firstDebugSnapshot.Task.Result;
                    if (firstDebugSnapshotAt is null) await Frames(1);
                }
            }
            if (debugSnapshotExpected) session.DebugRideSnapshotObservedForReview -= ObserveDebugSnapshot;
            if (debugSnapshotExpected && firstDebugSnapshotAt is null)
                throw new InvalidOperationException("No debug ride snapshot was recorded within eight seconds of simulation start.");
            var lifecycleEvents = ReadLifecycleEvents(firstStartClickedAt, route.Id, debugSnapshotExpected);
            var startClickedAt = RequiredEventTime(lifecycleEvents, "ride_start_clicked");
            var loadingStartedAt = RequiredEventTime(lifecycleEvents, "route_loading_started");
            var loadingPresentedAt = RequiredEventTime(lifecycleEvents, "route_loading_screen_presented");
            var sceneReadyAt = RequiredEventTime(lifecycleEvents, "route_scene_ready");
            var firstPlayableAt = RequiredEventTime(lifecycleEvents, "ride_first_playable_frame_presented");
            var simulationStartedAt = RequiredEventTime(lifecycleEvents, "ride_simulation_started");
            var fitStartedAt = RequiredEventTime(lifecycleEvents, "ride_fit_recording_started");
            var firstSnapshotLoggedAt = debugSnapshotExpected
                ? RequiredEventTime(lifecycleEvents, "debug_ride_snapshot")
                : (DateTimeOffset?)null;
            Assert(lifecycleEvents.ContainsKey("trainer_telemetry_during_route_loading"),
                "trainer remains connected and supplies live telemetry while route resources and scenery load");
            Assert(startClickedAt >= firstStartClickedAt && loadingStartedAt >= startClickedAt
                && loadingPresentedAt >= loadingStartedAt
                && sceneReadyAt >= loadingPresentedAt && firstPlayableAt >= sceneReadyAt
                && simulationStartedAt >= firstPlayableAt && fitStartedAt >= simulationStartedAt
                && (firstSnapshotLoggedAt is null || firstSnapshotLoggedAt >= simulationStartedAt),
                "click, loading presentation, scene readiness, first playable frame, simulation and FIT are logged in lifecycle order");
            var snapshotGap = firstDebugSnapshotAt is { } observedSnapshot
                ? (observedSnapshot - firstPlayableAt).TotalMilliseconds : double.NaN;
            if (debugSnapshotExpected)
                Assert(snapshotGap is >= -100 and < 5000,
                    $"first debug snapshot follows the first playable frame promptly ({snapshotGap:F0} ms)");
            GD.Print($"[RouteLoadingPerformance] route={route.Id} totalMs={loading.LastTotalMilliseconds:F0} " +
                $"peakWorkingSetMiB={loading.LastPeakWorkingSetBytes / 1048576d:F1} " +
                $"worstLoadingFrameMs={loading.LastWorstFrameMilliseconds:F1} " +
                $"worstLoadingStage={loading.LastWorstFrameStage} " +
                $"clickToPlayableMs={(firstPlayableAt - firstStartClickedAt).TotalMilliseconds:F0} " +
                $"firstSnapshotAfterPlayableMs={(double.IsFinite(snapshotGap) ? snapshotGap.ToString("F1", CultureInfo.InvariantCulture) : "not-available-in-developer-disabled-mode")}");
            if (route.Id != "pine-hill-test"
                && string.Equals(System.Environment.GetEnvironmentVariable("WODRA_COLD_ONLY"), "1", StringComparison.Ordinal))
            {
                await CaptureRequestedRouteSceneryChainagesAsync(world, route);
                Assert(session.IsRideActive && session.HasRideRecording,
                    "simulation and FIT recording start after the route becomes playable");
                await Settle(1.1);
                Assert(session.CurrentRideState.ElapsedSeconds > 0 && session.HasRideRecording,
                    "ride timer and FIT recorder both advance after the first playable frame");
                await AssertVisibleHudValuesUpdateAsync(speedValue, powerValue, cadenceValue, distanceValue, elapsedValue,
                    distanceAtFirstPlayableFrame, elapsedAtFirstPlayableFrame);
                if (string.Equals(System.Environment.GetEnvironmentVariable("WODRA_REVIEW_CAPTURE_PERFORMANCE"), "1",
                        StringComparison.Ordinal))
                {
                    var rideDiagnostics = world.GetDiagnosticState();
                    await CaptureRenderPerformance("route-terrain-continuity-performance.csv", TimeSpan.FromSeconds(5));
                    var visibleBackdropMeshes = world
                        .GetNodeOrNull<EnvironmentBackdropLayer>("RouteGeometry/EnvironmentBackdrop")?
                        .GetChildren().OfType<MeshInstance3D>().Count(mesh => mesh.Visible) ?? 0;
                    GD.Print($"[PackagedRouteContinuityPerformance] route={route.Id} " +
                        $"quality={GameBootstrap.Settings.GraphicsQuality} aiRiders={rideDiagnostics.AiRiders} " +
                        $"visibleBackdropMeshes={visibleBackdropMeshes}");
                }
                hud.SetHudDisplayEnabled(false);
                Assert(!topHud.IsVisibleInTree() && bottomHud.IsVisibleInTree()
                    && pauseButton.IsVisibleInTree() && menuButton.IsVisibleInTree(),
                    "manual HUD hide keeps its recovery control and normal ride menu available");
                hud.SetHudDisplayEnabled(true);
                Assert(topHud.IsVisibleInTree(), "manual HUD show restores the ride metrics");
                pauseButton.EmitSignal(BaseButton.SignalName.Pressed);
                Assert(session.IsRidePaused && pauseButton.Text == "Resume", "Pause control pauses the ride and updates to Resume");
                pauseButton.EmitSignal(BaseButton.SignalName.Pressed);
                Assert(!session.IsRidePaused && pauseButton.Text == "Pause", "Resume control resumes the ride");
                await session.ExitToRouteSelectionAsync();
                GD.Print($"[PackagedRideHudReview] COLD-ONLY PASS {_assertions} assertions; route={route.Id} " +
                    $"quality={GameBootstrap.Settings.GraphicsQuality}; first-playable HUD screenshot={Path.Combine(_output, $"{route.Id}-first-playable-hud.png")}");
                GetTree().Quit(0);
                return;
            }
            var diagnostic = world.GetDiagnosticState();
            Assert(diagnostic.BuildingsLoaded > 0 && diagnostic.TreesLoaded > 0
                && diagnostic.TerrainChunksLoaded > 0 && diagnostic.BackgroundStreetsLoaded > 0,
                "OSM buildings, mapped trees, LINZ terrain and surrounding streets load in RideScreen");
            Assert(diagnostic.AiRiders > 0 && world.PacerRiderStates.Count > 0
                && route.Capabilities.SupportsPacer && route.Capabilities.SupportsMultiplayer,
                $"production Pine Hill creates AI traffic and pacer riders and keeps multiplayer capability ({diagnostic.AiRiders} AI, {world.PacerRiderStates.Count} pacers)");
            Assert(world.GetCompanionLocalRiders().Count >= diagnostic.AiRiders,
                "companion local-rider snapshot includes the production route AI population");
            var authoredScene = world.GetNode<RouteSceneLayer>("RouteGeometry/VideoAuthoredScene");
            Assert(authoredScene.FeaturesRendered >= 40
                && authoredScene.AuthoredAssetFeatures == 3 && authoredScene.AuthoredAssetMeshInstances is > 0 and <= 32
                && authoredScene.RoadMarkingFeatures == 6,
                $"observations load three Blender assets ({authoredScene.AuthoredAssetFeatures}; {authoredScene.AuthoredAssetMeshInstances} mesh instances) and six route markings");
            var focalAssetTriangles = CountTriangles(authoredScene.GetNode<Node3D>("authored-give-way-intersection-scene"))
                + CountTriangles(authoredScene.GetNode<Node3D>("mature-broadleaf-left"))
                + CountTriangles(authoredScene.GetNode<Node3D>("mature-broadleaf-right"));
            Assert(focalAssetTriangles <= 330_000,
                $"photo-textured boarded fence, hipped house and two mature trees stay within 330k focal-scene triangles ({focalAssetTriangles:N0})");
            var markingLayer = world.GetNode<RoadMarkingLayer>("RouteGeometry/RoadMarkings");
            Assert(markingLayer.CrossingSourcesConsidered == 9 && markingLayer.ZebraCrossingsGenerated == 0,
                $"all nine explicitly unmarked Pine Hill crossings produce zero zebra crossings " +
                $"(considered={markingLayer.CrossingSourcesConsidered}, zebra={markingLayer.ZebraCrossingsGenerated})");
            Assert(markingLayer.CrossingDuplicatesSuppressed == 0 && !route.RenderRouteReferenceMarkings,
                "Pine Hill has no duplicate crossing paint and generic continuous reference paint is disabled");
            Assert(authoredScene.RoadIntrusionsUnresolved == 0 && authoredScene.ClearanceCorrections.All(item =>
                    item.ClearanceMeters >= RoadCorridorGeometry.RoadsideClearanceMeters),
                $"all authored physical Pine Hill corrections clear the shared rider envelope " +
                $"(corrections={authoredScene.ClearanceCorrections.Count}, unresolved={authoredScene.RoadIntrusionsUnresolved})");
            Assert(session.IsRideActive && session.HasRideRecording,
                "simulation and FIT recording start after the route becomes playable");
            await Settle(1.1);
            Assert(session.CurrentRideState.ElapsedSeconds > 0 && session.HasRideRecording,
                "ride timer and FIT recorder both advance after the first playable frame");
            await AssertVisibleHudValuesUpdateAsync(speedValue, powerValue, cadenceValue, distanceValue, elapsedValue,
                distanceAtFirstPlayableFrame, elapsedAtFirstPlayableFrame);
            hud.SetHudDisplayEnabled(false);
            Assert(!topHud.IsVisibleInTree() && bottomHud.IsVisibleInTree()
                && pauseButton.IsVisibleInTree() && menuButton.IsVisibleInTree(),
                "manual HUD hide keeps its recovery control and normal ride menu available");
            hud.SetHudDisplayEnabled(true);
            Assert(topHud.IsVisibleInTree(), "manual HUD show restores the ride metrics");
            pauseButton.EmitSignal(BaseButton.SignalName.Pressed);
            Assert(session.IsRidePaused && pauseButton.Text == "Resume", "Pause control pauses the ride and updates to Resume");
            pauseButton.EmitSignal(BaseButton.SignalName.Pressed);
            Assert(!session.IsRidePaused && pauseButton.Text == "Pause", "Resume control resumes the ride");
            if (string.Equals(System.Environment.GetEnvironmentVariable("WODRA_COLD_ONLY"), "1", StringComparison.Ordinal))
            {
                await session.ExitToRouteSelectionAsync();
                GD.Print($"[PineHillRideScreenReview] COLD-ONLY PASS {_assertions} assertions; route={route.Id} " +
                    $"quality={GameBootstrap.Settings.GraphicsQuality}");
                GetTree().Quit(0);
                return;
            }
            if (string.Equals(System.Environment.GetEnvironmentVariable("WODRA_LOADING_ONLY"), "1", StringComparison.Ordinal))
            {
                await RunRouteSwitchReviewAsync(routeSelection, loading, session, world, route);
                GD.Print($"[PineHillRideScreenReview] LOADING-ONLY PASS {_assertions} assertions; route={route.Id}");
                GetTree().Quit(0);
                return;
            }

            var checkpoints = new[] { 0d, 117.771178, 200d, 253.974022, 298.462154, 306.629136,
                390.649046, 600d, 645.429035, 668.751667, 739.845927, 772.006605,
                886.475760, 907.435907, 917d, 1100d, 1268.226435, 1277.146893 };
            var worldWasProcessing = world.IsProcessing();
            world.SetProcess(false);
            foreach (var checkpoint in checkpoints)
                if (!IsHeadless)
                    await CaptureSourceStyleView(world, $"pine-route-camera-{checkpoint:F0}m.png", checkpoint, 0);
            world.SetProcess(worldWasProcessing);
            UpdateSceneryForReview(world, session.CurrentRideState.DistanceMeters);
            if (string.Equals(System.Environment.GetEnvironmentVariable("WODRA_VISUAL_ONLY"), "1", StringComparison.Ordinal))
            {
                await CaptureRenderPerformance("pine-render-performance-visual-review.csv", TimeSpan.FromSeconds(5));
                GD.Print($"[PineHillRideScreenReview] VISUAL-ONLY PASS; aligned route screenshots={_output}");
                GetTree().Quit(0);
                return;
            }

            var sceneLayer = world.GetNode<RouteSceneLayer>("RouteGeometry/VideoAuthoredScene");
            Assert(sceneLayer.FeaturesRendered >= 40 && sceneLayer.VisibleFeatureCount > 0,
                $"remapped route observations remain visible in the production world ({sceneLayer.VisibleFeatureCount}/{sceneLayer.FeaturesRendered})");
            var length = route.DistanceMeters;
            var totalTarget = length * 3 + 6;
            // Static camera review takes several seconds while the simulated trainer
            // remains active. Anchor continuity after those captures so its first
            // measured step compares matching rider and authoritative-route states.
            world.ResetAfterReposition();
            await Frames(3);
            var previousDistance = session.CurrentRideState.DistanceMeters;
            var continuityAnchor = world.GetDiagnosticState();
            var previousRider = continuityAnchor.RiderWorldPosition;
            var previousForward = continuityAnchor.RiderForward;
            var completedLaps = 0;
            var capturedBefore = new bool[3];
            var capturedAfter = new bool[3];
            var visualCheckpoints = new[] { 117.771178, 151.05, 200d, 253.974022, 265.44, 298.462154,
                306.629136, 315.209283, 390.649046, 485.08, 496.71, 645.429035, 668.751667, 678.39,
                719.58, 739.845927, 772.006605, 875.47, 880.06, 886.475760, 907.435907, 917d,
                1132.35, 1268.226435, 1277.146893, 1308.12, 1310.76 };
            var capturedVisualCheckpoints = new bool[visualCheckpoints.Length];
            var minimumLateral = double.PositiveInfinity;
            var maximumLateral = double.NegativeInfinity;
            var telemetry = new System.Text.StringBuilder(
                "elapsed_seconds,total_distance_meters,lap_number,lap_distance_meters,gradient_percent,speed_kph,heading_x,heading_y,heading_z,rider_x,rider_y,rider_z,camera_x,camera_y,camera_z\\r\\n");
            var rideTimer = Stopwatch.StartNew();
            while (session.CurrentRideState.DistanceMeters < totalTarget && rideTimer.Elapsed < TimeSpan.FromMinutes(8))
            {
                var steeringPhase = (int)(session.CurrentRideState.DistanceMeters / 18) % 2;
                world.SetDeterministicSteeringInputForReview(steeringPhase == 0, steeringPhase != 0);
                await Settle(.25);
                var state = session.CurrentRideState;
                if (!session.IsRideActive)
                    throw new InvalidOperationException($"RideScreen ended automatically at {state.DistanceMeters:F1} m.");
                if (!session.HasRideRecording)
                    throw new InvalidOperationException("FIT recording stopped while crossing a Pine Hill lap.");
                if (state.DistanceMeters < previousDistance || (state.ElapsedSeconds >= 10
                    && state.DistanceMeters <= previousDistance && state.VirtualSpeedKph < 1))
                    throw new InvalidOperationException($"The simulated trainer stopped advancing ride distance at {state.DistanceMeters:F1} m.");
                diagnostic = world.GetDiagnosticState();
                minimumLateral = Math.Min(minimumLateral, diagnostic.RiderLateralOffsetMeters);
                maximumLateral = Math.Max(maximumLateral, diagnostic.RiderLateralOffsetMeters);
                var lapDistance = world.RouteGeometry!.WrapDistance(state.DistanceMeters);
                var lapNumber = (int)Math.Floor(state.DistanceMeters / length) + 1;
                var cameraDistance = (diagnostic.RiderWorldPosition - diagnostic.CameraWorldPosition).Length();
                var riderStep = diagnostic.RiderWorldPosition.DistanceTo(previousRider);
                var routeStep = state.DistanceMeters - previousDistance;
                var headingDot = diagnostic.RiderForward.Normalized().Dot(previousForward.Normalized());
                if (!diagnostic.RiderWorldPosition.IsFinite() || !diagnostic.CameraWorldPosition.IsFinite()
                    || cameraDistance is < .5f or > 30 || routeStep < 0
                    || riderStep > Math.Max(20, routeStep * 1.35 + 8) || headingDot < -.85f
                    || !double.IsFinite(state.CurrentGradientPercent + lapDistance))
                    throw new InvalidOperationException($"Rider/camera continuity failed at {state.DistanceMeters:F1} m " +
                        $"(lap={lapNumber}, riderStep={riderStep:F2} m, routeStep={routeStep:F2} m, " +
                        $"headingDot={headingDot:F3}, camera={cameraDistance:F2} m).");

                for (var boundaryLap = 1; boundaryLap <= 3; boundaryLap++)
                {
                    var boundary = boundaryLap * length;
                    if (!capturedBefore[boundaryLap - 1] && state.DistanceMeters >= boundary - 5)
                    {
                        capturedBefore[boundaryLap - 1] = true;
                        if (!IsHeadless) Capture($"pine-loop-lap{boundaryLap}-before-seam.png");
                    }
                    if (!capturedAfter[boundaryLap - 1] && state.DistanceMeters >= boundary + 5)
                    {
                        capturedAfter[boundaryLap - 1] = true;
                        Assert(lapNumber == boundaryLap + 1 && lapDistance < 15,
                            $"lap {boundaryLap} wraps into lap {boundaryLap + 1} at the closed seam " +
                            $"(total={state.DistanceMeters:F1} m, wrapped={lapDistance:F1} m)");
                        Assert(session.IsRideActive && session.HasRideRecording,
                            $"ride and FIT recording remain active after lap {boundaryLap}");
                        var lapHeader = RouteGradientInset.FormatRouteHeader(route, state.DistanceMeters, lapNumber);
                        Assert(lapHeader.Contains($"LAP {boundaryLap + 1}", StringComparison.Ordinal),
                            $"route HUD lap indicator advances to lap {boundaryLap + 1}");
                        if (!IsHeadless) Capture($"pine-loop-lap{boundaryLap + 1}-after-seam.png");
                        completedLaps = boundaryLap;
                    }
                }

                if (lapNumber == 1)
                    for (var checkpointIndex = 0; checkpointIndex < visualCheckpoints.Length; checkpointIndex++)
                    {
                        var checkpoint = visualCheckpoints[checkpointIndex];
                        if (capturedVisualCheckpoints[checkpointIndex] || lapDistance < checkpoint) continue;
                        if (lapDistance - checkpoint > 6)
                            throw new InvalidOperationException($"Missed first-lap visual checkpoint {checkpoint:F1}m; " +
                                $"current chainage={lapDistance:F1}m.");
                        capturedVisualCheckpoints[checkpointIndex] = true;
                        if (!IsHeadless) Capture($"pine-ride-{checkpoint:F0}m.png");
                    }

                telemetry.AppendLine($"{state.ElapsedSeconds:F3},{state.DistanceMeters:F3},{lapNumber},{lapDistance:F3}," +
                    $"{state.CurrentGradientPercent:F3},{state.VirtualSpeedKph:F3},{diagnostic.RiderForward.X:F5}," +
                    $"{diagnostic.RiderForward.Y:F5},{diagnostic.RiderForward.Z:F5},{diagnostic.RiderWorldPosition.X:F3}," +
                    $"{diagnostic.RiderWorldPosition.Y:F3},{diagnostic.RiderWorldPosition.Z:F3},{diagnostic.CameraWorldPosition.X:F3}," +
                    $"{diagnostic.CameraWorldPosition.Y:F3},{diagnostic.CameraWorldPosition.Z:F3}");
                previousDistance = state.DistanceMeters;
                previousRider = diagnostic.RiderWorldPosition;
                previousForward = diagnostic.RiderForward;
                if (!IsHeadless && !File.Exists(Path.Combine(_output, "pine-render-performance-final.csv"))
                    && state.DistanceMeters > 30)
                    await CaptureRenderPerformance("pine-render-performance-final.csv", TimeSpan.FromSeconds(3));
            }
            File.WriteAllText(Path.Combine(_output, "pine-three-lap-ride.csv"), telemetry.ToString());
            Assert(completedLaps == 3 && session.CurrentRideState.DistanceMeters >= totalTarget,
                $"simulated trainer completes three continuous laps (distance={session.CurrentRideState.DistanceMeters:F1} m)");
            Assert(capturedVisualCheckpoints.All(value => value),
                $"actual chase-camera RideScreen captured every first-lap corrected intrusion/intersection checkpoint " +
                $"({capturedVisualCheckpoints.Count(value => value)}/{capturedVisualCheckpoints.Length})");
            var lateralLimit = route.Capabilities.MaximumLateralOffsetMeters ?? ProceduralRoad.WidthMeters / 2;
            Assert(maximumLateral - minimumLateral >= .3 && Math.Max(Math.Abs(minimumLateral), Math.Abs(maximumLateral))
                    <= lateralLimit + .05,
                $"normal left/right steering traverses the permitted rider envelope " +
                $"(min={minimumLateral:F2}m max={maximumLateral:F2}m limit={lateralLimit:F2}m)");
            Assert(session.IsRideActive && session.HasRideRecording
                && session.CurrentRideState.ElapsedSeconds > 60,
                "third lap remains an active ride with accumulating elapsed time and FIT recording");

            if (!IsHeadless) Capture("pine-loop-three-laps-complete.png");
            var rideMenu = screen.GetNode<RideMenuPanelController>("RideMenuPanel");
            rideMenu.ShowInRideMenu();
            await Frames(2);
            rideMenu.ShowEndRideConfirmation();
            await Frames(2);
            var confirmStop = rideMenu.FindChildren("", "Button", true, false).OfType<Button>()
                .Single(button => button.Text == "End Ride");
            confirmStop.EmitSignal(BaseButton.SignalName.Pressed);
            var stopWait = Stopwatch.StartNew();
            while (session.IsRideActive && stopWait.Elapsed < TimeSpan.FromSeconds(30)) await Frames(1);
            Assert(!session.IsRideActive && session.LastRecordingError is null
                && session.LastStoppedRecordingPath is { } fitPath && File.Exists(fitPath),
                "normal Ride Menu end action stops the ride and finalizes its FIT file");
            var fitFrames = new IndoorCycling.Core.Simulation.FitRideLoader().Load(session.LastStoppedRecordingPath!);
            Assert(fitFrames.Count > 30 && fitFrames[^1].DistanceMeters is { } fitDistance
                && fitDistance >= totalTarget - 20 && fitFrames[^1].Elapsed.TotalSeconds > 60,
                $"FIT records all three laps and continuing elapsed time ({fitFrames.Count} samples, " +
                $"{fitFrames.LastOrDefault()?.DistanceMeters:F1} m)");
            await Frames(8);
            Assert(screen.GetNode<RouteSelectionPanelController>("RouteSelectionPanel").Visible
                || screen.GetNode<RideHistoryPanelController>("RideHistoryPanel").Visible
                || screen.GetNode<StartPanelController>("StartPanel").Visible,
                "normal end-ride UI returns to the route, summary, or home screen");
            var routeSelector = screen.GetNode<RouteSelectionPanelController>("RouteSelectionPanel");
            await RunRouteSwitchReviewAsync(routeSelector, loading, session, world, route);
            GD.Print($"[PineHillRideScreenReview] PASS {_assertions} production assertions; " +
                $"route={route.DistanceMeters:F1} m; laps=3; FIT={session.LastStoppedRecordingPath}; screenshots={_output}");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PushError($"[PineHillRideScreenReview] FAIL: {error}");
            GetTree().Quit(1);
        }
    }

    private async Task RunRouteSwitchReviewAsync(RouteSelectionPanelController routeSelector,
        RouteLoadingScreenController loading, RideSessionNode session, RideWorldView world, RouteDefinition route)
    {
            var switchRoutes = new[]
            {
                (route, "warm Pine Hill restart"),
                (RouteCatalog.GetById("dunedin-one-way-oval-gardens")
                    ?? throw new InvalidOperationException("Dunedin One-way: Oval to Gardens Loop is missing."),
                    "route switch to Dunedin One-way"),
                (RouteCatalog.GetById("otago-central-rail-trail-clyde-alexandra")
                    ?? throw new InvalidOperationException("Otago Central Rail Trail is missing."),
                    "route switch to contrasting gravel route")
            };
            foreach (var (nextRoute, scenario) in switchRoutes)
            {
                await session.ExitToRouteSelectionAsync();
                routeSelector.ShowRouteSelection();
                await Frames(3);
                var timing = await StartRouteThroughSelectorAsync(routeSelector, nextRoute, loading, session, world);
                GD.Print($"[RouteLoadingPerformance] scenario={scenario} route={nextRoute.Id} " +
                    $"totalMs={timing.TotalMilliseconds:F0} peakWorkingSetMiB={timing.PeakWorkingSetBytes / 1048576d:F1} " +
                    $"worstLoadingFrameMs={timing.WorstFrameMilliseconds:F1} worstLoadingStage={timing.WorstFrameStage}");
                await session.ExitToRouteSelectionAsync();
                Assert(!session.IsRideActive && !session.HasRideRecording && session.CurrentRideState.ElapsedSeconds == 0,
                    $"{scenario} exits with ride timer and FIT recording stopped");
                Assert(session.LastStoppedRecordingPath is { } fitPath && File.Exists(fitPath),
                    $"{scenario} finalizes its FIT recording on route exit");
                Assert(GameBootstrap.TrainerClient?.IsReady == true,
                    $"trainer stays connected across {scenario}");
            }
    }

    private static bool IsHeadless => RenderingServer.GetCurrentRenderingDriverName().Contains("headless", StringComparison.OrdinalIgnoreCase)
        || RenderingServer.GetCurrentRenderingDriverName().Contains("dummy", StringComparison.OrdinalIgnoreCase)
        || DisplayServer.GetName().Contains("headless", StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, DateTimeOffset> ReadLifecycleEvents(DateTimeOffset after, string routeId,
        bool requireDebugSnapshot)
    {
        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            "trainer_telemetry_during_route_loading", "ride_start_clicked", "route_loading_started",
            "route_loading_screen_presented", "route_scene_ready",
            "ride_first_playable_frame_presented", "ride_simulation_started", "ride_fit_recording_started"
        };
        if (requireDebugSnapshot) required.Add("debug_ride_snapshot");
        var found = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        if (GameLogger.LogPath is not { } path || !File.Exists(path)) return found;
        foreach (var line in File.ReadLines(path))
        {
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(line);
                var root = document.RootElement;
                var eventType = root.GetProperty("type").GetString();
                if (eventType is null || !required.Contains(eventType) || found.ContainsKey(eventType)) continue;
                if (!root.TryGetProperty("payload", out var payload) || !payload.TryGetProperty("routeId", out var id)
                    || !string.Equals(id.GetString(), routeId, StringComparison.Ordinal)) continue;
                var timestamp = DateTimeOffset.Parse(root.GetProperty("ts").GetString()!, CultureInfo.InvariantCulture);
                if (timestamp < after) continue;
                found[eventType] = timestamp;
                if (found.Count == required.Count) break;
            }
            catch (System.Text.Json.JsonException) { }
        }
        return found;
    }

    private static DateTimeOffset RequiredEventTime(Dictionary<string, DateTimeOffset> events, string eventType) =>
        events.TryGetValue(eventType, out var timestamp)
            ? timestamp : throw new InvalidOperationException($"Required route lifecycle event was not logged: {eventType}.");

    private async Task CaptureSourceStyleView(RideWorldView world, string filename,
        double routeChainageMeters, float yawOffsetDegrees)
    {
        UpdateSceneryForReview(world, routeChainageMeters);
        var viewportSize = GetViewport().GetVisibleRect().Size;
        var viewport = new SubViewport { Name = "SourceStyleCaptureViewport",
            Size = new Vector2I((int)viewportSize.X,(int)viewportSize.Y),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(viewport);
        viewport.World3D = world.GetWorld3D();
        var camera = new Camera3D { Name = "CaptureSourceStyleCamera", Fov = 70 };
        viewport.AddChild(camera);
        var pose = world.RouteGeometry!.GetPoseAtDistance(routeChainageMeters);
        var position = world.ToGlobal(ProceduralRoad.ToGodot(pose.Position) + Vector3.Up * 1.45f);
        var forward = world.GlobalBasis * ProceduralRoad.ToGodot(pose.Forward);
        forward = forward.Rotated(Vector3.Up, Mathf.DegToRad(yawOffsetDegrees));
        camera.GlobalPosition = position;
        // The dash camera is near level with only a slight roadward pitch. Keeping the
        // horizon visible is essential for comparing Dunedin's hillside streetscape.
        camera.LookAt(position + forward * 30 + Vector3.Down * 5.5f, Vector3.Up);
        camera.Current = true;
        world.PlayerRider.Hide();
        await Frames(4);
        GD.Print($"[PineHillStaticView] chainage={routeChainageMeters:F1}m yaw={yawOffsetDegrees:F0}° " +
            $"camera={camera.GlobalPosition} forward={-camera.GlobalBasis.Z}");
        RenderingServer.ForceDraw(false);
        var image = viewport.GetTexture().GetImage();
        if (image.IsEmpty() || image.SavePng(Path.Combine(_output,filename)) != Error.Ok)
            throw new IOException($"Static comparison screenshot {filename} could not be saved.");
        world.PlayerRider.Show();
        viewport.QueueFree();
        world.GetNode<ChaseCamera>("ChaseCamera").MakeCurrent();
        await Frames(2);
    }

    private async Task CaptureRequestedRouteSceneryChainagesAsync(RideWorldView world, RouteDefinition route)
    {
        var requested = System.Environment.GetEnvironmentVariable("WODRA_REVIEW_CAPTURE_CHAINAGES")?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var distance)
                ? distance : throw new InvalidOperationException($"Invalid scenery review chainage '{value}'."))
            .ToArray() ?? [];
        if (requested.Length == 0) return;
        if (requested.Any(distance => !double.IsFinite(distance) || distance < 0 || distance > route.DistanceMeters))
            throw new ArgumentOutOfRangeException(nameof(requested), "Scenery review chainages must fit the selected route.");

        var backdropData = RouteTerrainDataLoader.TryLoadEmbedded(typeof(RouteCatalog).Assembly,
            $"Wodra.GameData.Routes.{route.Id}.environment-backdrop.json", route.Id);
        var authoredMidCoverageRadius = backdropData is { MidChunks.Length: > 0, MidRadiusMeters: > 0 }
            ? Math.Max(0, backdropData.MidRadiusMeters + backdropData.TransitionOverlapMeters * .5)
            : 0;
        var authoredFarCoverageRadius = Math.Max(0, backdropData?.FarRadiusMeters ?? 0);
        var hasBackdropCoveragePolicy = backdropData is not null
            && ((backdropData.FarChunks.Length > 0 && authoredFarCoverageRadius > 0)
                || (backdropData.MidChunks.Length > 0 && authoredMidCoverageRadius > 0))
            && backdropData.BiomeProfile is "woodland" or "dryland"
            && backdropData.PilotSectionStartMeters is not null
            && backdropData.PilotSectionEndMeters is not null;
        if (route.Id == "otago-central-rail-trail-clyde-alexandra")
            Assert(backdropData is { MidChunks.Length: > 0, FarChunks.Length: > 0 }
                && authoredMidCoverageRadius <= 0 && authoredFarCoverageRadius <= 0,
                "Rail Trail keeps both finite regional DEM tiers disabled because their masks leave gaps below the rendered horizon");

        var wasProcessing = world.IsProcessing();
        var observations = new List<object>(requested.Length);
        world.SetProcess(false);
        try
        {
            foreach (var chainage in requested)
            {
                UpdateSceneryForReview(world, chainage);
                if (!IsHeadless)
                    await CaptureSourceStyleView(world, $"{route.Id}-{chainage:F0}m.png", chainage, 0);
                var terrain = world.GetNode<TerrainLayer>("RouteGeometry/LINZTerrain");
                var backdrop = world.GetNodeOrNull<EnvironmentBackdropLayer>("RouteGeometry/EnvironmentBackdrop");
                Assert((backdrop is not null) == hasBackdropCoveragePolicy,
                    $"{route.Name} instantiates a regional backdrop only when its authored horizon coverage is enabled");
                if (terrain.VisibleTerrainChunks <= 0)
                    throw new InvalidOperationException($"No local terrain is visible at {chainage:F1} m.");
                var visibleBackdropMeshes = backdrop?.GetChildren().OfType<MeshInstance3D>()
                    .Count(mesh => mesh.Visible) ?? 0;
                var expectedMidVisible = backdrop is not null && backdrop.MidCoverageRadiusMeters > 0
                    && backdrop.LastDistanceToPilotMeters <= backdrop.MidCoverageRadiusMeters;
                var expectedFarVisible = backdrop is not null
                    && backdrop.LastDistanceToPilotMeters <= backdrop.FarCoverageRadiusMeters;
                var expectedBackdropMeshes = (expectedMidVisible ? 1 : 0) + (expectedFarVisible ? 1 : 0);
                Assert(visibleBackdropMeshes == expectedBackdropMeshes,
                    $"regional terrain tiers follow spatial DEM coverage at {chainage:F1} m " +
                    $"(pilotDistance={backdrop?.LastDistanceToPilotMeters:F0} m, " +
                    $"mid={backdrop?.MidCoverageRadiusMeters ?? authoredMidCoverageRadius:F0} m, " +
                    $"far={backdrop?.FarCoverageRadiusMeters ?? authoredFarCoverageRadius:F0} m, " +
                    $"meshes={visibleBackdropMeshes})");
                observations.Add(new
                {
                    routeId = route.Id,
                    routeName = route.Name,
                    chainageMeters = chainage,
                    visibleTerrainChunks = terrain.VisibleTerrainChunks,
                    visibleNearTerrainChunks = terrain.VisibleNearTerrainChunks,
                    visibleFarTerrainChunks = terrain.VisibleFarTerrainChunks,
                    backdropPilotStartMeters = backdrop?.PilotStartMeters,
                    backdropPilotEndMeters = backdrop?.PilotEndMeters,
                    backdropDistanceToPilotMeters = backdrop?.LastDistanceToPilotMeters,
                    backdropMidCoverageRadiusMeters = backdrop?.MidCoverageRadiusMeters ?? authoredMidCoverageRadius,
                    backdropFarCoverageRadiusMeters = backdrop?.FarCoverageRadiusMeters ?? authoredFarCoverageRadius,
                    visibleBackdropMeshes,
                    aiRiders = world.GetDiagnosticState().AiRiders,
                    screenshot = IsHeadless ? null : $"{route.Id}-{chainage:F0}m.png"
                });
            }
        }
        finally
        {
            world.SetProcess(wasProcessing);
        }
        File.WriteAllText(Path.Combine(_output, $"{route.Id}-scenery-checkpoints.json"),
            System.Text.Json.JsonSerializer.Serialize(observations,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[PackagedRouteSceneryReview] route={route.Id} chainages=" +
            string.Join(',', requested.Select(value => value.ToString("F1", CultureInfo.InvariantCulture))) +
            $" output={_output}");
    }

    private static void UpdateSceneryForReview(RideWorldView world, double routeDistanceMeters)
    {
        world.GetNodeOrNull<LandmarkLayer>("RouteGeometry/RouteLandmarks")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<BuildingLayer>("RouteGeometry/RouteBuildings")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<VegetationLayer>("RouteGeometry/RouteVegetation")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<StreetFurnitureLayer>("RouteGeometry/RouteStreetFurniture")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<RoadMarkingLayer>("RouteGeometry/RoadMarkings")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<BackgroundStreetLayer>("RouteGeometry/BackgroundStreets")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<RouteSceneLayer>("RouteGeometry/VideoAuthoredScene")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<TerrainLayer>("RouteGeometry/LINZTerrain")?.UpdateForRideDistance(routeDistanceMeters);
        world.GetNodeOrNull<EnvironmentBackdropLayer>("RouteGeometry/EnvironmentBackdrop")?
            .UpdateForRideDistance(routeDistanceMeters);
    }

    private void Assert(bool condition, string message)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(message);
        GD.Print($"[PineHillRideScreenReview] PASS: {message}");
    }

    private async Task AssertVisibleHudValuesUpdateAsync(Label speedValue, Label powerValue, Label cadenceValue,
        Label distanceValue, Label elapsedValue, string distanceAtFirstPlayableFrame, string elapsedAtFirstPlayableFrame)
    {
        var updateWait = Stopwatch.StartNew();
        var updated = false;
        double speed = 0;
        var power = 0;
        var cadence = 0;
        while (updateWait.Elapsed < TimeSpan.FromSeconds(10))
        {
            updated = double.TryParse(speedValue.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out speed) && speed > 0
                && int.TryParse(powerValue.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out power) && power > 0
                && int.TryParse(cadenceValue.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out cadence) && cadence > 0
                && double.TryParse(distanceValue.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                && distanceValue.Text != distanceAtFirstPlayableFrame
                && elapsedValue.Text != elapsedAtFirstPlayableFrame;
            if (updated) break;
            await Frames(1);
        }
        Assert(updated,
            $"visible HUD speed, power, cadence, distance, and elapsed values update during the ride " +
            $"(speed={speedValue.Text}, power={powerValue.Text}, cadence={cadenceValue.Text}, " +
            $"distance={distanceAtFirstPlayableFrame}→{distanceValue.Text}, " +
            $"elapsed={elapsedAtFirstPlayableFrame}→{elapsedValue.Text})");
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Settle(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private void Capture(string name)
    {
        RenderingServer.ForceDraw(false);
        var image = GetViewport().GetTexture().GetImage();
        if (image.IsEmpty()) throw new IOException($"Screenshot {name} was empty.");
        if (image.SavePng(Path.Combine(_output, name)) != Error.Ok)
            throw new IOException($"Could not save RideScreen screenshot {name}.");
    }

    private static int CountTriangles(Node root) => root.FindChildren("", "MeshInstance3D", true, false)
        .OfType<MeshInstance3D>()
        .Where(instance => instance.Mesh is not null)
        .Sum(instance => instance.Mesh!.GetFaces().Length / 3);

    private async Task<(double TotalMilliseconds, long PeakWorkingSetBytes, double WorstFrameMilliseconds,
        string WorstFrameStage)>
        StartRouteThroughSelectorAsync(RouteSelectionPanelController selector, RouteDefinition route,
            RouteLoadingScreenController loading, RideSessionNode session, RideWorldView world)
    {
        var choice = selector.FindChildren("RouteChoice", "Button", true, false).OfType<Button>()
            .SingleOrDefault(button => button.Text.StartsWith(route.Name + "\n", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{route.Name} is absent from the default route selector.");
        choice.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        var beginCount = loading.BeginCount;
        var startButton = selector.FindChildren("StartRide", "Button", true, false).OfType<Button>().Single();
        startButton.EmitSignal(BaseButton.SignalName.Pressed);
        startButton.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        Assert(loading.Visible && loading.CurrentRouteId == route.Id && loading.BeginCount == beginCount + 1,
            $"{route.Name} shows exactly one loading request when Start Ride is pressed twice");
        Assert(!session.IsRideActive && !session.HasRideRecording && session.CurrentRideState.ElapsedSeconds == 0,
            $"{route.Name} does not start simulation, timer or FIT before scene readiness");
        var wait = Stopwatch.StartNew();
        while ((!session.IsRideActive || session.CurrentRoute?.Id != route.Id || world.RouteGeometry is null || loading.Visible)
            && wait.Elapsed < TimeSpan.FromMinutes(3))
        {
            if (loading.HasFailed) throw new InvalidOperationException($"{route.Name} loading failed: {loading.LastError}");
            await Frames(1);
        }
        if (!session.IsRideActive || session.CurrentRoute?.Id != route.Id || world.RouteGeometry is null || loading.Visible)
            throw new InvalidOperationException($"{route.Name} did not become playable within three minutes.");
        Assert(loading.WasPresented && loading.LastRouteId == route.Id && loading.LastTotalMilliseconds > 0,
            $"{route.Name} reports a presented loading screen and completed startup lifecycle");
        await Settle(1.1);
        Assert(session.CurrentRideState.ElapsedSeconds > 0 && session.HasRideRecording,
            $"{route.Name} starts the ride timer and FIT recorder after its first playable frame");
        return (loading.LastTotalMilliseconds, loading.LastPeakWorkingSetBytes,
            loading.LastWorstFrameMilliseconds, loading.LastWorstFrameStage);
    }

    private async Task CaptureRenderPerformance(string filename, TimeSpan duration)
    {
        var samples = new System.Collections.Generic.List<(double FrameMs, ulong Primitives, ulong DrawCalls,
            ulong VideoBytes, ulong TextureBytes, ulong BufferBytes)>();
        var timer = Stopwatch.StartNew();
        var previous = Stopwatch.GetTimestamp();
        while (timer.Elapsed < duration)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var now = Stopwatch.GetTimestamp();
            var frameMs = (now - previous) * 1000d / Stopwatch.Frequency;
            previous = now;
            samples.Add((frameMs,
                RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame),
                RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame),
                RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed),
                RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed),
                RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed)));
        }
        if (samples.Count == 0) throw new InvalidOperationException("No RideScreen performance samples were captured.");
        var output = new System.Text.StringBuilder("frame_ms,fps,primitives,draw_calls,video_mem_bytes,texture_mem_bytes,buffer_mem_bytes\r\n");
        foreach (var sample in samples)
            output.AppendLine($"{sample.FrameMs:F3},{1000d / Math.Max(.001,sample.FrameMs):F2},{sample.Primitives},{sample.DrawCalls},{sample.VideoBytes},{sample.TextureBytes},{sample.BufferBytes}");
        File.WriteAllText(Path.Combine(_output, filename), output.ToString());
        var orderedFrameTimes = samples.Select(sample => sample.FrameMs).Order().ToArray();
        double Percentile(double p) => orderedFrameTimes[Math.Clamp((int)Math.Ceiling(p * orderedFrameTimes.Length) - 1, 0, orderedFrameTimes.Length - 1)];
        GD.Print($"[PineHillPerformance] driver={RenderingServer.GetCurrentRenderingDriverName()} samples={samples.Count} " +
            $"fpsMedian={1000d/Percentile(.5):F1} fpsP95Frame={Percentile(.95):F2}ms " +
            $"maxPrimitives={samples.Max(sample=>sample.Primitives)} maxDrawCalls={samples.Max(sample=>sample.DrawCalls)} " +
            $"videoMemMaxMiB={samples.Max(sample=>sample.VideoBytes)/1048576d:F1} " +
            $"textureMemMaxMiB={samples.Max(sample=>sample.TextureBytes)/1048576d:F1} " +
            $"bufferMemMaxMiB={samples.Max(sample=>sample.BufferBytes)/1048576d:F1}");
    }
}
