using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using IndoorCycling.Core.Models;
using IndoorCycling.Core.Simulation;

public sealed record AiRiderDebugState(string Name, double RelativeDistanceMeters,
    double RouteDistanceMeters, double SpeedKph, int PowerWatts, int CadenceRpm);

public sealed record RemoteHumanRiderDebugState(string RiderId, string Name, bool HasState,
	double? RelativeDistanceMeters, double? StateAgeSeconds, bool VisualExists, bool VisualVisible,
	bool WithinVisualRange, bool? BehindCamera, bool? InsideCameraFrustum);

public readonly record struct RiderCollisionReviewSample(string RiderId, double RouteDistanceMeters,
    double LateralOffsetMeters, Godot.Vector3 WorldPosition, Godot.Vector3 WorldForward,
    float ModelLengthMeters, float ModelWidthMeters, Godot.Aabb WorldBounds, bool IsRemote);

public readonly record struct RideWorldDiagnostic(
    VisualRoutePose Pose, Godot.Vector3 RiderWorldPosition,
    Godot.Vector3 RiderForward, Godot.Vector3 RiderRotation,
    Godot.Vector3 CameraWorldPosition, int NearbyLandmarkCount = 0,
    string? NearestLandmarkName = null, double? NearestLandmarkRouteDistanceMeters = null,
    Godot.Vector3? NearestLandmarkWorldPosition = null, double? NearestLandmarkDistanceMeters = null,
    int BuildingsLoaded = 0, int VisibleBuildingChunks = 0,
      int VegetationAreas = 0, int TreesLoaded = 0, int VisibleVegetationChunks = 0,
      int StreetFurnitureLoaded = 0, int NearbyStreetFurniture = 0,
      int BackgroundStreetsLoaded = 0, int VisibleStreetChunks = 0,
      int StreetFurnitureInsideRideRoad = 0, int StreetFurnitureProxiesSuppressed = 0,
      int StreetFurnitureProxiesRelocated = 0, int StreetFurnitureIntentionallyRetainedInRoad = 0,
      float RiderLateralOffsetMeters = RiderLaneMath.RiderLateralOffsetMeters,
      StreetFurnitureLayer.NearestFurnitureDebug? NearestStreetFurniture = null,
      int TerrainChunksLoaded = 0, int VisibleTerrainChunks = 0, double TerrainSpacingMeters = 0,
      int NearTerrainChunks = 0, int FarTerrainChunks = 0, int VisibleNearTerrainChunks = 0,
      int VisibleFarTerrainChunks = 0, double FarTerrainSpacingMeters = 0,
      int RoadMarkingsLoaded = 0, int NearbyCrossings = 0,
      int AmbientCars = 0, int AmbientPedestrians = 0,
      int EligibleCarPaths = 0, int EligiblePedestrianPaths = 0,
      long CarSpawnAttempts = 0, long PedestrianSpawnAttempts = 0,
      long CarOutsideSpawnRadius = 0, long PedestrianOutsideSpawnRadius = 0,
      long CarTooCloseToRider = 0, long PedestrianTooCloseToRider = 0,
      long CarNoEligiblePath = 0, long PedestrianNoValidPath = 0,
      long CarInvalidTransform = 0, long PedestrianInvalidTransform = 0,
      long CarIllegalOnewayDirections = 0,
      int TotalStreetPolylines = 0, int EligibleStreetPolylines = 0,
      int InvalidOrShortCarPaths = 0, int InvalidOrShortPedestrianPaths = 0,
      int PedestrianSeamOrEndSamplesExcluded = 0,
      Godot.Vector3? FirstCarPosition = null, double? FirstCarDistance = null,
      string? FirstCarRoadName = null, string? FirstCarRoadClass = null,
      double? FirstCarSpeedMps = null, bool? FirstCarVisible = null,
      Godot.Vector3? FirstPedestrianPosition = null, double? FirstPedestrianDistance = null,
      double? FirstPedestrianSpeedMps = null, bool? FirstPedestrianVisible = null,
      int AiRiders = 0, string? NearestAiName = null,
      double? NearestAiRelativeDistanceMeters = null, double? NearestAiSpeedKph = null,
      IReadOnlyList<AiRiderDebugState>? NearestAiRiders = null,
      IReadOnlyList<RemoteHumanRiderDebugState>? RemoteHumanRiders = null,
      Godot.Vector3? CameraDesiredPosition = null,
      string? CameraObstructionSource = null,
      string? CameraClearanceResult = null,
      string? CameraView = null,
      float CameraRiderDistanceMeters = 0,
      int CameraRepeatedBlockedMovement = 0,
      string? CameraRecoveryReason = null);

/// <summary>Read-only view of the session: no speed integration or trainer access.</summary>
public partial class RideWorldView : Node3D
{
    [Export] public bool DebugPoseLogging { get; set; }
    [Export] public bool UseOriginalGameplayCamera { get; set; }
    [Export] public int AiRiderTargetCount { get; set; } = AiRiderPopulation.DefaultTargetCount;
    [Export] public int AiRiderMaximumCount { get; set; } = AiRiderPopulation.DefaultMaximumCount;
    [Export] public int AiRiderRandomSeed { get; set; } = AiRiderPopulation.DefaultSeed;
    private RideSessionNode _session = default!;
    private RouteLoadingScreenController? _routeLoadingScreen;
    private RouteDefinition? _loadedRoute;
    private CyclistVisualStyle _activeRiderVisualStyle = CyclistVisualStyle.Road;
    private VisualRoute? _geometry;
    private Node3D? _routeRoot;
    private CyclistVisual _rider = default!;
    private Node3D? _aiVisualRoot;
    private Node3D? _remoteVisualRoot;
    private readonly Dictionary<string, CyclistVisual> _remoteVisuals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Label3D> _remoteNameLabels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _remotePresentationLateralOffsets = new(StringComparer.Ordinal);
    private const double RemoteVisualRadiusMeters = 300;
    private LocalRiderStateSource? _riderStateSource;
    private AiRiderPopulation? _aiPopulation;
    private PacerRiderController? _pacerController;
    private CyclistVisual? _pacerVisual;
    private MeshInstance3D? _pacerMarker;
    private readonly Dictionary<string, PacerRiderController> _pacers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CyclistVisual> _pacerVisuals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MeshInstance3D> _pacerMarkers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CyclistVisual> _riderVisuals = new(StringComparer.Ordinal);
    private ChaseCamera _camera = default!;
    private RideMenuPanelController? _rideMenuPanel;
    private HudController? _hudController;
    private DeviceConnectionPanelController? _deviceConnectionPanel;
    private readonly SteeringLateralController _steering = new();
    private bool _steerLeftHeld;
    private bool _steerRightHeld;
    private DateTimeOffset _lastSteeringSampleAt = DateTimeOffset.MinValue;
    private DateTimeOffset _keyboardControllerSampleBaseline = DateTimeOffset.MinValue;
    private LandmarkLayer? _landmarkLayer;
    private BuildingLayer? _buildingLayer;
    private VegetationLayer? _vegetationLayer;
    private StreetFurnitureLayer? _streetFurnitureLayer;
    private RoadMarkingLayer? _roadMarkingLayer;
    private BackgroundStreetLayer? _backgroundStreetLayer;
    private RouteSceneLayer? _routeSceneLayer;
    private AmbientActorManager? _ambientActorManager;
    private TerrainLayer? _terrainLayer;
    private EnvironmentBackdropLayer? _environmentBackdropLayer;
    public double TerrainCoverageRadiusMeters => _terrainLayer?.CoverageRadiusMeters ?? 0;
    private CollectibleCatLayer? _collectibleLayer;
    private TrailCourseLayer? _trailCourseLayer;
    private RouteSceneryLayer? _productionSceneryLayer;
    private Godot.Environment? _baseEnvironment;
    private bool _gameFeatureToggledDuringAttempt;
    private bool _automaticTrailCompletionRequested;
    private double _lastChallengeDistance;
    private double _lastChallengeElapsed;
    private double _steeringDiagnosticElapsed;
    public string? LastChallengeSummary { get; private set; }
    public double LastSceneryUpdateMilliseconds { get; private set; }
    public double LastAmbientBuildMilliseconds { get; private set; }
    public double LastAmbientUpdateMilliseconds { get; private set; }
    public double LastAmbientFollowingMilliseconds { get; private set; }
    public double LastAmbientClearanceMilliseconds { get; private set; }
    public double LastRiderPresentationMilliseconds { get; private set; }
    public double PlayerLateralOffsetMeters => _steering.LateralOffsetMeters;
    public RiderState? PacerRiderState => _pacerController?.IsInitialized == true ? _pacerController.State : null;
    public IReadOnlyList<RiderState> PacerRiderStates => _pacers.Values
        .Where(pacer => pacer.IsInitialized).Select(pacer => pacer.State).ToArray();
    public PacerEffortPreset? SelectedPacerPreset => _pacerController?.Preset;
    public bool PacerVisualVisible => _pacerVisual?.Visible == true;
    private double _debugElapsed;
    private bool _wasActive;
    private VisualRoutePose _lastPose;
    private readonly RouteWorldLoadAttempt<RouteDefinition> _routeLoadAttempt = new();
#if DEBUG
    private IReadOnlyList<RouteBuildingData> _debugBuildings = [];
    private RouteVegetationData? _debugVegetation;
    private int _debugSceneryIsolation;
#endif

    public string CameraInspectionLabel => _camera is null ? "Gameplay (refined)" : FormatCameraView(_camera.View);
    public double CurrentLateralOffsetMeters => _steering.LateralOffsetMeters;
    public int CollectiblesCollected => _collectibleLayer?.Collected ?? 0;
    public int CollectiblesAvailable => _collectibleLayer?.Available ?? 0;
    public int CollectiblesCollectedOnLap(int lapNumber) => _collectibleLayer?.CollectedOnLap(lapNumber) ?? 0;
    public IReadOnlyList<IndoorCycling.Core.Simulation.CollectiblePlacement> CollectiblePlacements =>
        _collectibleLayer?.Placements ?? Array.Empty<IndoorCycling.Core.Simulation.CollectiblePlacement>();
    public int CollectibleScore => _collectibleLayer?.Score ?? 0;
    public int TrailFeaturesCompleted => _trailCourseLayer?.CompletedLines ?? 0;
    public int TrailFeatureTraversals => _trailCourseLayer?.CompletedTraversals ?? 0;
    public int LocalAiRiderCount => _riderStateSource?.GetRiders().Count(rider => rider.RiderId != "player") ?? 0;

    public IReadOnlyList<RiderState> GetCompanionLocalRiders() => (_riderStateSource?.GetRiders()
        ?? Array.Empty<RiderState>()).Where(rider => rider.RiderId != "player")
        .Concat(PacerRiderStates).Where(rider => rider.RiderId != "player").ToArray();

    private static double SteeringWidthForRoute(RouteCapabilities? capabilities) =>
        capabilities?.MaximumLateralOffsetMeters is { } maximumOffset
            ? 2 * (maximumOffset + SteeringLateralController.RiderMarginMeters)
            : ProceduralRoad.WidthMeters;

    private double SteeringWidthForRoute(RouteCapabilities? capabilities, double distanceMeters)
    {
        if (capabilities?.SupportsTrailFeatures == true && _trailCourseLayer is { } trailCourse)
            return 2 * (trailCourse.LateralCorridorHalfWidth(distanceMeters)
                + SteeringLateralController.RiderMarginMeters);
        return SteeringWidthForRoute(capabilities);
    }

    public override void _Ready()
    {
		if (GameBootstrap.UserDataIsolationRejected || GameBootstrap.PackagedXcAssetsSmokeMode) return;
        _session = GetNode<RideSessionNode>("../RideSessionNode");
        _routeLoadingScreen = GetNodeOrNull<RouteLoadingScreenController>("../RouteLoadingScreen");
        _rideMenuPanel = GetNodeOrNull<RideMenuPanelController>("../RideMenuPanel");
        _hudController = GetNodeOrNull<HudController>("../HudController");
        _deviceConnectionPanel = GetNodeOrNull<DeviceConnectionPanelController>("../DeviceConnectionPanel");
        SetProcessInput(true);
        _camera = new ChaseCamera { Name = "ChaseCamera" };
        if (UseOriginalGameplayCamera) _camera.SetView(RiderCameraView.GameplayOriginal);
        AddChild(_camera);
        _rider = new CyclistVisual { Name = "CyclistVisual" };
        _rider.Build();
        _rider.SetCustomization(GameBootstrap.RiderProfile.JerseyColor, GameBootstrap.RiderProfile.HelmetColor);
        AddChild(_rider);
        _riderVisuals["player"] = _rider;
        AddChild(new DirectionalLight3D
        {
            Name = "Sun",
            // Fixed golden-hour light keeps route geometry legible and repeatable.
            RotationDegrees = new Vector3(-31, -42, 0),
            LightColor = WodraWorldStyle.Sunlight,
            LightEnergy = WodraWorldStyle.SunEnergy,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = WodraWorldStyle.ShadowDistanceMeters,
              ShadowOpacity = 0.70f,
              ShadowBlur = 0.45f
        });
        var sky = new Sky
        {
            SkyMaterial = new ProceduralSkyMaterial
            {
                SkyTopColor = WodraWorldStyle.SkyTop,
                SkyHorizonColor = WodraWorldStyle.SkyHorizon,
                GroundBottomColor = WodraWorldStyle.GroundHorizon.Darkened(0.22f),
                GroundHorizonColor = WodraWorldStyle.GroundHorizon,
                SkyCurve = 0.24f,
                GroundCurve = 0.18f,
                SunAngleMax = 12,
                SunCurve = 0.12f
            }
        };
        var worldEnvironment = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = sky,
                // The Compatibility renderer's sky contribution is not a reliable
                // substitute for broad outdoor fill. Use an explicit neutral colour
                // so shaded terrain and leaf undersides stay readable on every tier.
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(.80f, .81f, .78f),
                AmbientLightSkyContribution = 0.58f,
                AmbientLightEnergy = WodraWorldStyle.AmbientEnergy,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                FogEnabled = true,
                FogLightColor = WodraWorldStyle.SkyHorizon,
                FogLightEnergy = 0.55f,
                FogSunScatter = 0.10f,
                FogDensity = WodraWorldStyle.FogDensity,
                FogAerialPerspective = WodraWorldStyle.FogAerialPerspective,
                FogSkyAffect = WodraWorldStyle.FogSkyAffect,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                TonemapExposure = 1.0f
            }
        };
        AddChild(worldEnvironment);
        _baseEnvironment = worldEnvironment.Environment.Duplicate(true) as Godot.Environment;
        Hide();
#if DEBUG
        var assembly = typeof(RideWorldView).Assembly;
        var debugAssemblyPath = ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/IndoorCycling.Game.dll");
        var debugAssemblyTime = System.IO.File.Exists(debugAssemblyPath)
            ? System.IO.File.GetLastWriteTimeUtc(debugAssemblyPath).ToString("O") : "missing";
        GD.Print($"[CameraInspect] RideWorldView ready node={GetPath()} visible={IsVisibleInTree()} " +
            $"inputProcessing={IsProcessingInput()} debugBuild=true assembly={assembly.GetName().Version} " +
            $"mvid={assembly.ManifestModule.ModuleVersionId} loadedPath='{assembly.Location}' " +
            $"debugDll={debugAssemblyPath} debugDllModifiedUtc={debugAssemblyTime} " +
            $"camera={_camera.GetPath()} initial={_camera.View} current={_camera.GlobalPosition}");
#endif
    }

    public RiderCameraView CurrentCameraView => _camera.View;
    public VisualRoute? RouteGeometry => _geometry;
    public ChaseCamera InspectionCamera => _camera;
    public CyclistVisual PlayerRider => _rider;

    private void ConfigurePlayerRider(RouteDefinition route)
    {
        _activeRiderVisualStyle = CyclistVisualStylePolicy.ForRoute(route.Discipline);
        if (!_rider.IsBuilt)
        {
            _rider.Build(visualStyle: _activeRiderVisualStyle);
            _rider.SetCustomization(GameBootstrap.RiderProfile.JerseyColor, GameBootstrap.RiderProfile.HelmetColor);
            return;
        }
        if (_rider.VisualStyle == _activeRiderVisualStyle) return;

        var previous = _rider;
        var parent = previous.GetParent() ?? this;
        var childIndex = previous.GetIndex();
        var replacement = new CyclistVisual
        {
            Name = previous.Name,
            Transform = previous.Transform,
            Visible = previous.Visible
        };
        replacement.Build(visualStyle: _activeRiderVisualStyle);
        replacement.SetCustomization(GameBootstrap.RiderProfile.JerseyColor, GameBootstrap.RiderProfile.HelmetColor);
        parent.RemoveChild(previous);
        parent.AddChild(replacement);
        parent.MoveChild(replacement, childIndex);
        previous.QueueFree();
        _rider = replacement;
    }

    public string CycleCameraInspectionView()
    {
        var before = _camera.View;
        var positionBefore = _camera.GlobalPosition;
        var view = _camera.CycleView();
        SnapCameraToSelectedView();
        var label = FormatCameraView(view);
        GameLogger.Log("camera_inspection_view", new { view = label });
#if DEBUG
        GD.Print($"[CameraInspect] cycle accepted source=F6 before={before} after={view} " +
            $"positionBefore={positionBefore} positionAfter={_camera.GlobalPosition} " +
            $"transform={_camera.GlobalTransform} current={_camera.Current}");
#endif
        return label;
    }

    public void SelectCameraInspectionView(RiderCameraView view)
    {
        if (_session?.IsRideActive != true) return;
        var before = _camera.View;
        var positionBefore = _camera.GlobalPosition;
        _camera.SetView(view);
        SnapCameraToSelectedView();
        var label = FormatCameraView(_camera.View);
        _hudController?.ShowCameraInspectionView(label);
#if DEBUG
        GD.Print($"[CameraInspect] selector accepted before={before} after={_camera.View} " +
            $"positionBefore={positionBefore} positionAfter={_camera.GlobalPosition} " +
            $"transform={_camera.GlobalTransform} current={_camera.Current}");
#endif
    }

    private void SnapCameraToSelectedView()
    {
        if (_session?.IsRideActive != true) return;
        _camera.Current = true;
        UpdateSceneryCollisionForDistance(_session.CurrentRideState.DistanceMeters);
        _camera.Follow(_rider.GlobalPosition, ProceduralRoad.ToGodot(_lastPose.Forward), 0,
            _rider.GetStableLocalVisualBounds(), _rider.GetStableLocalVisualBoundsPoints(), _rider.GlobalTransform,
            _hudController?.GetCameraSafeViewportRect() ?? new Rect2(0, 0, 1, 1));
    }

    // This shared gameplay input path runs before Control focus/unhandled-input
    // routing and is available in both Debug and Release builds.
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey key) return;
        var keyCode = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
        if (keyCode is Key.Left or Key.Right)
        {
            if (!key.Pressed)
            {
                if (keyCode == Key.Left) _steerLeftHeld = false;
                else _steerRightHeld = false;
                _keyboardControllerSampleBaseline = _deviceConnectionPanel?.LatestSteeringInputAt ?? _lastSteeringSampleAt;
            }
            else if (!key.Echo && _session?.IsRideActive == true && _rideMenuPanel?.IsMenuVisible != true && !IsTypingIntoControl())
            {
                if (keyCode == Key.Left) _steerLeftHeld = true;
                else _steerRightHeld = true;
                _keyboardControllerSampleBaseline = _deviceConnectionPanel?.LatestSteeringInputAt ?? _lastSteeringSampleAt;
                GetViewport().SetInputAsHandled();
            }
            return;
        }
#if DEBUG
        if ((key.Keycode == Key.F7 || key.PhysicalKeycode == Key.F7) && key.Pressed && !key.Echo
            && _session?.IsRideActive == true && _rideMenuPanel?.IsMenuVisible != true)
        {
            CycleDebugSceneryIsolation();
            GetViewport().SetInputAsHandled();
            return;
        }
#endif
        if (key.Keycode != Key.F6 && key.PhysicalKeycode != Key.F6) return;

        var rideActive = _session?.IsRideActive == true;
        var menuVisible = _rideMenuPanel?.IsMenuVisible == true;
        var accepted = CameraInspectionInputPolicy.CanCycle(rideActive, menuVisible, key.Pressed, key.Echo);
#if DEBUG
        GD.Print($"[CameraInspect] F6 received pressed={key.Pressed} echo={key.Echo} " +
            $"rideActive={rideActive} menuVisible={menuVisible} accepted={accepted} " +
            $"mode={_camera?.View.ToString() ?? "uninitialised"}");
#endif
        if (!accepted)
        {
#if DEBUG
            if (!rideActive) GD.Print("[CameraInspect] F6 rejected: no active ride.");
            else if (menuVisible) GD.Print("[CameraInspect] F6 rejected: in-ride menu/modal is open.");
            else GD.Print("[CameraInspect] F6 rejected: key release or echo event.");
#endif
            return;
        }

        var view = CycleCameraInspectionView();
        _hudController?.ShowCameraInspectionView(view);
        GetViewport().SetInputAsHandled();
    }

    private bool IsTypingIntoControl()
    {
        var focus = GetViewport().GuiGetFocusOwner();
        return focus is LineEdit or TextEdit or SpinBox;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut)
        {
            _steerLeftHeld = false;
            _steerRightHeld = false;
            _steering.Update(0, false, false, null, false, paused: true);
        }
    }

#if DEBUG
    private void CycleDebugSceneryIsolation()
    {
        // F7 steps through whole-scene and per-layer views without changing the
        // visibility or processing of the active ride and trainer simulation.
        _debugSceneryIsolation = (_debugSceneryIsolation + 1) % 6;
        var buildings = _debugSceneryIsolation is not (1 or 5);
        var vegetation = _debugSceneryIsolation is not (2 or 5);
        var terrain = _debugSceneryIsolation is not (3 or 5);
        var streets = _debugSceneryIsolation is not (4 or 5);
        if (_buildingLayer is not null) _buildingLayer.Visible = buildings;
        if (_vegetationLayer is not null) _vegetationLayer.Visible = vegetation;
        if (_terrainLayer is not null) _terrainLayer.Visible = terrain;
        if (_backgroundStreetLayer is not null) _backgroundStreetLayer.Visible = streets;
        var label = _debugSceneryIsolation switch
        {
            0 => "all layers",
            1 => "buildings hidden",
            2 => "vegetation hidden",
            3 => "terrain hidden",
            4 => "background streets hidden",
            _ => "road and rider only"
        };
        GD.Print($"[SceneryInspect] F7 view: {label}; press F7 to cycle. " +
            $"rider={_rider.GlobalPosition} camera={_camera.GlobalPosition}");
        LogNearbyScenery();
    }

    private void LogNearbyScenery()
    {
        if (_geometry is null) return;
        var rider = _rider.GlobalPosition;
        var camera = _camera.GlobalPosition;
        const double chunkLength = 350;
        foreach (var building in _debugBuildings.Select(item =>
        {
            var sampledElevations = item.FootprintElevationMeters.Where(value => value.HasValue)
                .Select(value => value!.Value).ToArray();
            var points = item.Footprint.Select((point, index) => _geometry.GetPositionForCoordinate(
                point.Latitude, point.Longitude, item.FootprintElevationMeters.Count == item.Footprint.Count
                    ? item.FootprintElevationMeters[index] ?? item.BaseElevationMeters ?? 0
                    : item.BaseElevationMeters ?? 0)).ToArray();
            var center = points.Aggregate(Vector3.Zero, (sum, point) => sum + new Vector3(point.X, point.Y, point.Z)) / points.Length;
            var min = new Vector3(points.Min(point => point.X), points.Min(point => point.Y), points.Min(point => point.Z));
            var max = new Vector3(points.Max(point => point.X), points.Max(point => point.Y), points.Max(point => point.Z));
            var bounds = new Aabb(min, max - min);
            var distance = Math.Min(center.DistanceTo(rider), center.DistanceTo(camera));
            return (Item: item, Center: center, Bounds: bounds, Distance: distance,
                MinGround: sampledElevations.Length > 0 ? sampledElevations.Min() : item.BaseElevationMeters ?? 0,
                MaxGround: sampledElevations.Length > 0 ? sampledElevations.Max() : item.BaseElevationMeters ?? 0);
        }).Where(item => item.Distance <= 45).OrderBy(item => item.Distance).Take(12))
        {
            GD.Print($"[SceneryInspect] building OSM {building.Item.OsmType}/{building.Item.OsmId} " +
                $"route={building.Item.NearestRouteDistanceMeters:F1}m source=LINZ-footprint:{building.MinGround:F2}..{building.MaxGround:F2}m " +
                $"height={building.Item.HeightMeters:F1}m chunk={Math.Floor(building.Item.NearestRouteDistanceMeters / chunkLength):F0} " +
                $"center={building.Center} bounds={building.Bounds} " +
                $"{_buildingLayer?.DebugChunkBounds((int)Math.Floor(building.Item.NearestRouteDistanceMeters / chunkLength))} " +
                $"riderCameraDistance={building.Distance:F1}m");
        }
        if (_debugVegetation is { } vegetation)
        {
            foreach (var area in vegetation.Areas.Select(item =>
            {
                var points = item.Polygon.Select(point => _geometry.GetPositionForCoordinate(
                    point[1], point[0], item.BaseElevationMeters ?? 0)).ToArray();
                var center = points.Aggregate(Vector3.Zero, (sum, point) => sum + new Vector3(point.X, point.Y, point.Z)) / points.Length;
                var distance = Math.Min(center.DistanceTo(rider), center.DistanceTo(camera));
                var size = new Vector3(points.Max(point => point.X) - points.Min(point => point.X),
                    points.Max(point => point.Y) - points.Min(point => point.Y),
                    points.Max(point => point.Z) - points.Min(point => point.Z));
                return (Item: item, Center: center, Size: size, Distance: distance);
            }).Where(item => item.Distance <= 60).OrderBy(item => item.Distance).Take(12))
                GD.Print($"[SceneryInspect] vegetation area OSM {area.Item.OsmType}/{area.Item.OsmId} " +
                    $"route={area.Item.NearestRouteDistanceMeters:F1}m category={area.Item.Category} " +
                    $"source=LINZ-area-samples:{area.Item.ElevationSampleCount} elevation={area.Item.BaseElevationMeters:F2}m " +
                    $"variation={area.Item.ElevationVariationMeters:F1}m renderGround={area.Item.RenderGround} " +
                    $"center={area.Center} boundsSize={area.Size} riderCameraDistance={area.Distance:F1}m");

        foreach (var tree in vegetation.Trees.Select(item =>
        {
            var point = item.LocalXMeters is { } localX && item.LocalZMeters is { } localZ
                ? _geometry.GetPositionForLocalCoordinate(localX, localZ, item.ElevationMeters ?? 0)
                : _geometry.GetPositionForCoordinate(item.Latitude!.Value, item.Longitude!.Value, item.ElevationMeters ?? 0);
            var distance = Math.Min(new Vector3(point.X, point.Y, point.Z).DistanceTo(rider),
                new Vector3(point.X, point.Y, point.Z).DistanceTo(camera));
            return (Item: item, Position: point, Distance: distance);
        }).Where(item => item.Distance <= 60).OrderBy(item => item.Distance).Take(16))
            GD.Print($"[SceneryInspect] tree OSM {tree.Item.OsmId} route={tree.Item.NearestRouteDistanceMeters:F1}m " +
                $"source=LINZ:{tree.Item.ElevationMeters:F2}m world={tree.Position} " +
                $"bounds=({tree.Item.CanopyRadiusMeters * 2:F1},{tree.Item.HeightMeters:F1},{tree.Item.CanopyRadiusMeters * 2:F1}) " +
                $"riderCameraDistance={tree.Distance:F1}m");
        }
        _terrainLayer?.LogNearbyChunkBounds(rider, camera);
    }
#endif

    public static string FormatCameraView(RiderCameraView view) => view switch
    {
        RiderCameraView.GameplayOriginal => "Gameplay (original)",
        RiderCameraView.GameplayRefined => "Gameplay (refined)",
        RiderCameraView.CloseRear => "Close rear",
        RiderCameraView.RearThreeQuarter => "Rear three-quarter",
        RiderCameraView.Side => "Side",
        _ => "Front three-quarter"
    };

    public override void _Process(double delta)
    {
        if (!_session.IsRideActive || _session.CurrentRoute is null)
        {
            Hide();
            _camera.Current = false;
            if (_wasActive)
            {
                SaveChallengeAttempt();
                // A new route can begin loading before this idle frame runs
                // after the previous ride exits. Keep that attempt intact;
                // PrepareRouteAsync owns its completion and cancellation cleanup.
                if (_routeLoadAttempt.State != RouteWorldLoadState.Loading)
                    _routeLoadAttempt.Reset();
                _steering.Reset();
                _steerLeftHeld = _steerRightHeld = false;
                ClearPacer();
            }
            _hudController?.SetPacerStatus(null);
            _wasActive = false;
            return;
        }
        var rideJustActivated = !_wasActive;
        if (_routeLoadAttempt.State == RouteWorldLoadState.NotStarted ||
            (_routeLoadAttempt.State == RouteWorldLoadState.Loaded && !ReferenceEquals(_loadedRoute, _session.CurrentRoute)))
        {
            LoadActiveRideWorldAsync(_session.CurrentRoute);
            return;
        }
        if (_routeLoadAttempt.State == RouteWorldLoadState.Loading) return;
        if (_routeLoadAttempt.State == RouteWorldLoadState.Failed)
        {
            Hide();
            _camera.Current = false;
            return;
        }
        if (_routeLoadAttempt.State != RouteWorldLoadState.Loaded) return;
        _wasActive = true;
        Show();
        _camera.Current = true;
        if (rideJustActivated)
        {
            _gameFeatureToggledDuringAttempt = false;
            _lastChallengeDistance = 0;
            _lastChallengeElapsed = 0;
        }
#if DEBUG
        if (rideJustActivated)
            GD.Print($"[CameraInspect] ride active route={_session.CurrentRoute.Id} node={GetPath()} " +
                $"visible={IsVisibleInTree()} inputProcessing={IsProcessingInput()} mode={_camera.View} camera={_camera.GetPath()}");
#endif
        var distance = _session.CurrentRideState.DistanceMeters;
        _lastChallengeDistance = distance;
        _lastChallengeElapsed = _session.CurrentRideState.ElapsedSeconds;
        var pose = _geometry!.GetPoseAtDistance(distance);
        _lastPose = pose;
        var rideState = _session.CurrentRideState;
        if (_session.IsRidePaused || _rideMenuPanel?.IsMenuVisible == true)
        {
            _steerLeftHeld = false;
            _steerRightHeld = false;
            _keyboardControllerSampleBaseline = _deviceConnectionPanel?.LatestSteeringInputAt ?? _lastSteeringSampleAt;
        }
        var sterzoAngle = 0f;
        var sterzoTimestamp = DateTimeOffset.MinValue;
        var hasFreshSterzo = _deviceConnectionPanel is not null && _deviceConnectionPanel.TryGetFreshSteeringAngle(out sterzoAngle, out sterzoTimestamp);
        var freshSterzoSample = hasFreshSterzo && sterzoTimestamp > _lastSteeringSampleAt;
        if (freshSterzoSample) _lastSteeringSampleAt = sterzoTimestamp;
        var lateralOffset = _steering.Update(delta, _steerLeftHeld, _steerRightHeld,
            hasFreshSterzo ? sterzoAngle : null, hasFreshSterzo, _session.IsRidePaused,
            IsTypingIntoControl(), GameBootstrap.Settings.Steering.Sensitivity,
            GameBootstrap.Settings.Steering.DeadZoneDegrees,
            SteeringWidthForRoute(_loadedRoute?.Capabilities, _session.CurrentRideState.DistanceMeters),
            freshSterzoSample && sterzoTimestamp > _keyboardControllerSampleBaseline,
            _loadedRoute?.ResolvedDefaultLateralOffsetMeters ?? SteeringLateralController.NormalLineMeters);
        _steeringDiagnosticElapsed += delta;
        if (_steeringDiagnosticElapsed >= 1)
        {
            _steeringDiagnosticElapsed = 0;
            GameLogger.Log("steering_sample", new { routeId = _loadedRoute?.Id, lateralOffsetMeters = lateralOffset,
                keyboardLeft = _steerLeftHeld, keyboardRight = _steerRightHeld, sterzoConnected = _deviceConnectionPanel?.HasSteeringController == true,
                sterzoFresh = hasFreshSterzo, paused = _session.IsRidePaused });
        }
        var gameEnabled = GameFeaturesPreference.Enabled && _loadedRoute?.Capabilities.SupportsCollectibles == true;
        if (gameEnabled || _loadedRoute?.Capabilities.SupportsTrailFeatures == true) EnsureCollectibleLayer();
        _collectibleLayer?.Attempt.MarkPractice(toggled: _gameFeatureToggledDuringAttempt);
        var trailFeatureFrame = _trailCourseLayer?.UpdateRide(distance, lateralOffset,
            Math.Max(0, rideState.VirtualSpeedKph), _session.IsRidePaused, gameEnabled);
        if (trailFeatureFrame?.Award is { } trailAward && _collectibleLayer?.AwardFeatureLine(
                trailAward.FeatureId, trailAward.Lap, trailAward.Points) == true)
        {
            _hudController?.ShowTrailFeatureFeedback(trailAward.Name, trailAward.Points, _collectibleLayer.Score);
            GameLogger.Log("trail_feature_awarded", new { trailAward.FeatureId, trailAward.Lap, trailAward.Points,
                score = _collectibleLayer.Score });
        }
        if (gameEnabled && trailFeatureFrame?.CompletedLap is { } lapSummary)
            _hudController?.ShowTrailLapSummary(lapSummary.Lap, lapSummary.CompletedLines, lapSummary.Score);
        _collectibleLayer?.UpdateRide(distance, lateralOffset, gameEnabled,
            _loadedRoute?.RouteType == "Loop");
        _hudController?.SetGameScore(gameEnabled, _collectibleLayer?.Score ?? 0,
            _collectibleLayer?.Collected ?? 0, _collectibleLayer?.Available ?? 0,
            _collectibleLayer?.Attempt.FeatureLinesCompleted ?? 0,
            _loadedRoute?.Capabilities.SupportsTrailFeatures == true,
            (int)Math.Floor(distance / Math.Max(1, _geometry.LengthMeters)) + 1,
            _collectibleLayer?.CollectedOnLap((int)Math.Floor(distance / Math.Max(1, _geometry.LengthMeters)) + 1) ?? 0);
        _hudController?.SetGameSteeringHint(gameEnabled && _deviceConnectionPanel?.HasSteeringController != true);
        var routeLength = _geometry.LengthMeters;
        var wrappedDistance = _geometry.WrapDistance(distance);
        var playerState = new RiderState("player", "You", _loadedRoute!.Id, distance, wrappedDistance,
            _loadedRoute.RouteType == "Point-to-Point" ? 1 : (int)Math.Floor(distance / routeLength) + 1, lateralOffset,
            Math.Max(0, rideState.VirtualSpeedKph) / 3.6, rideState.CurrentPowerWatts,
            _session.CurrentAnimationCadenceRpm, _session.IsRidePaused, rideState.ElapsedSeconds);
        _session.GhostRider?.Update(rideState.ElapsedSeconds, routeLength, _session.IsRidePaused, rideState.DistanceMeters);
        if (_pacers.Count > 0)
        {
            var index = 0;
            foreach (var pacer in _pacers.Values)
            {
                if (!pacer.IsInitialized)
                {
                    var initialGap = pacer.RiderId == _pacerController?.RiderId ? 25 : 50 + index * 30;
                    var laneSlot = pacer.Preset.Id switch { "easy" => -2, "strong" => 2, _ => 0 };
                    var initialLane = Math.Clamp(playerState.LateralOffsetMeters
                        + laneSlot * RiderTrafficSeparation.MinimumLaneCentreSeparationMeters,
                        -RiderTrafficSeparation.MaximumRoadCentreOffsetMeters,
                        RiderTrafficSeparation.MaximumRoadCentreOffsetMeters);
                    pacer.Start(playerState, routeLength, initialGap, initialLane);
                }
                else pacer.Update(routeLength, _loadedRoute.GetGradientAt, delta, _session.IsRidePaused);
                index++;
            }
            var laneSnapshot = _riderStateSource!.GetRiders().Where(rider => rider.RiderId != "player")
                .Concat(BuildExternalRiderStates(routeLength)).Append(playerState).ToArray();
            var pacerLaneTargets = RiderTrafficSeparation.ResolveAiLaneTargets(laneSnapshot, routeLength);
            foreach (var pacer in _pacers.Values)
                if (pacerLaneTargets.TryGetValue(pacer.RiderId, out var targetOffset))
                    pacer.SetLateralOffset(targetOffset);
            if (_pacerController is { IsInitialized: true } selectedPacer)
                SetPacerHudStatus(playerState, selectedPacer.State, selectedPacer.Preset);
        }
        else
        {
            _hudController?.SetPacerStatus(null);
            _hudController?.SetPacerPanel(null, "Choose a pacer", SelectPacerPreset,
                BringSelectedPacerToPlayer, StopFollowingPacer);
        }
        var riderPresentationStarted = Stopwatch.GetTimestamp();
        _riderStateSource!.Update(playerState, routeLength, _loadedRoute.GetGradientAt, delta,
            BuildExternalRiderStates(routeLength));
        _session.UpdateGhostIndicator(distance);
        var localRiders = _riderStateSource.GetRiders()
            .Concat(PacerRiderStates)
            .Concat(_session.GhostRider?.GetRiders() ?? Array.Empty<RiderState>());
        foreach (var riderState in localRiders)
        {
            if (!_riderVisuals.TryGetValue(riderState.RiderId, out var visual))
            {
                if (riderState.RiderId != "ghost") continue;
                visual = new CyclistVisual { Name = "GhostCyclist" };
                visual.Build(5, CyclistVisualStyle.Legacy);
                (_aiVisualRoot ?? this).AddChild(visual);
                _riderVisuals["ghost"] = visual;
            }
            var riderPose = _geometry.GetPoseAtDistance(riderState.WrappedRouteDistanceMeters);
            visual.UpdateFromRiderState(riderState, riderPose, _loadedRoute.GetGradientAt(riderState.WrappedRouteDistanceMeters), delta);
            if (riderState.RiderId == "player" && trailFeatureFrame is { } featureFrame)
                visual.ApplyTrailFeaturePresentation(featureFrame.SurfaceLiftMeters + featureFrame.AirHeightMeters,
                    featureFrame.PitchRadians);
        }
        UpdateRemoteRiders(delta, routeLength);
        LastRiderPresentationMilliseconds = Stopwatch.GetElapsedTime(riderPresentationStarted).TotalMilliseconds;
        var position = _rider.GlobalPosition;
        var forward = ProceduralRoad.ToGodot(pose.Forward);
        UpdateSceneryCollisionForDistance(distance);
        var inspectionBounds = _camera.FitsVisualBounds ? _rider.GetStableLocalVisualBounds() : default;
        var cameraSafeRect = _camera.FitsVisualBounds
            ? _hudController?.GetCameraSafeViewportRect() ?? new Rect2(0, 0, 1, 1)
            : new Rect2(0, 0, 1, 1);
        _camera.Follow(position, forward, delta, inspectionBounds,
            _rider.GetStableLocalVisualBoundsPoints(), _rider.GlobalTransform, cameraSafeRect);
        if (!_automaticTrailCompletionRequested && _loadedRoute is { RouteType: "Point-to-Point" } openRoute
            && distance >= openRoute.DistanceMeters && !_session.IsRidePaused)
        {
            _automaticTrailCompletionRequested = true;
            _hudController?.SetStatus("Trail end reached · saving your ride.");
            if (_rideMenuPanel is not null) _ = _rideMenuPanel.EndRideAndShowSummaryAsync();
        }
        if (_loadedRoute is { } activeRoute
            && RouteEnvironmentPolicy.For(activeRoute.Environment).SupportsAmbientActors)
        {
            var ambientBuildStarted = Stopwatch.GetTimestamp();
            var trafficRiders = BuildAmbientTrafficRiders(position);
            LastAmbientBuildMilliseconds = Stopwatch.GetElapsedTime(ambientBuildStarted).TotalMilliseconds;
            var ambientUpdateStarted = Stopwatch.GetTimestamp();
            _ambientActorManager?.UpdateForCyclists(trafficRiders, delta, _session.IsRidePaused);
            LastAmbientUpdateMilliseconds = Stopwatch.GetElapsedTime(ambientUpdateStarted).TotalMilliseconds;
            LastAmbientFollowingMilliseconds = _ambientActorManager?.LastTargetSpeedMilliseconds ?? 0;
            LastAmbientClearanceMilliseconds = _ambientActorManager?.LastClearanceMilliseconds ?? 0;
        }
        else
        {
            LastAmbientBuildMilliseconds = 0;
            LastAmbientUpdateMilliseconds = 0;
            LastAmbientFollowingMilliseconds = 0;
            LastAmbientClearanceMilliseconds = 0;
        }
        _debugElapsed += delta;
        if (DebugPoseLogging && _debugElapsed >= 1)
        {
            _debugElapsed = 0;
            GD.Print($"Ride view: total={distance:F1}m loop={pose.LoopDistanceMeters:F1}/{_geometry.LengthMeters:F1}m " +
                $"samples={pose.SampleIndexBefore}->{pose.SampleIndexAfter}@{pose.Interpolation:F3} " +
                $"position={position} segment={_loadedRoute!.GetSampleAt(distance).SegmentLabel} " +
                $"elevation={_loadedRoute.GetSampleAt(distance).ElevationMeters:F1}m " +
                $"raw={_loadedRoute.GetSampleAt(distance).RawElevationMeters:F1}m " +
                $"visualY={pose.Position.Y:F2}m grade={_loadedRoute.GetGradientAt(distance):F2}% " +
                $"riderLaneOffset={RiderLaneMath.RiderLateralOffsetMeters:F2}m-left");
            if (_terrainLayer is { } terrainLayer)
                GD.Print($"Terrain chunks loaded: {terrainLayer.TerrainChunksLoaded}; " +
                    $"visible terrain chunks: {terrainLayer.VisibleTerrainChunks}; " +
                    $"terrain spacing: {terrainLayer.TerrainSpacingMeters:F0} m");
            if(_streetFurnitureLayer is { } furnitureLayer)
            {
                GD.Print($"Street furniture intrusion: sourceInside={furnitureLayer.SourceItemsInsideRideRoad} " +
                    $"suppressed={furnitureLayer.PhysicalProxiesSuppressed} relocated={furnitureLayer.ProxiesRelocatedRoadside} " +
                    $"retainedInRoad={furnitureLayer.IntentionallyRetainedInRoad}");
                if(furnitureLayer.GetNearestDebugState(distance) is { } nearestFurniture)
                    GD.Print($"Nearest street furniture: OSM {nearestFurniture.OsmId} {nearestFurniture.Category} " +
                        $"source={nearestFurniture.SourcePosition} visual={nearestFurniture.VisualPosition} " +
                        $"relocated={(nearestFurniture.Relocated ? "yes" : "no")} suppressed={(nearestFurniture.ProxySuppressed ? "yes" : "no")}");
            }
            if (_roadMarkingLayer is { } markingLayer)
                GD.Print($"Road markings loaded: {markingLayer.LoadedMarkingCount}; nearby crossings: {markingLayer.NearbyCrossingCount}");
        }
    }

    private void EnsureCollectibleLayer()
    {
        if (_collectibleLayer is not null || _routeRoot is null || _loadedRoute is null || _geometry is null ||
            !_loadedRoute.Capabilities.SupportsCollectibles) return;
        _collectibleLayer = new CollectibleCatLayer { Name = "CollectibleCats" };
        _routeRoot.AddChild(_collectibleLayer);
        _collectibleLayer.Configure(_loadedRoute.Id, _geometry);
        GameLogger.Log("collectible_layout_created", new { routeId = _loadedRoute.Id,
            challengeVersion = IndoorCycling.Core.Simulation.CollectibleChallenge.CurrentVersion,
            placementCount = _collectibleLayer.Available, routeFingerprint = _loadedRoute.GeometryFingerprint,
            placements = _collectibleLayer.Placements.Select(pickup => new { pickup.Id,
                pickup.RouteDistanceMeters, pickup.LateralMeters, pickup.Kind, pickup.Points }).ToArray() });
        _collectibleLayer.CollectedPickup += pickup =>
        {
            var kind = pickup.Kind == IndoorCycling.Core.Simulation.CollectibleKind.GoldenCat ? "Golden" : "Blue";
            _hudController?.ShowCatCollection(kind, pickup.Points, _collectibleLayer.Score);
            GameLogger.Log("collectible_collected", new { pickup.Id, pickup.Kind, pickup.Points, score = _collectibleLayer.Score });
        };
    }

    public void OnGameFeaturesChanged(bool enabled)
    {
        if (_session?.IsRideActive == true)
        {
            _gameFeatureToggledDuringAttempt = true;
            _collectibleLayer?.Attempt.MarkPractice(toggled: true);
            GameLogger.Log("game_features_changed_during_ride", new { enabled, ineligible = true });
        }
        if (!enabled)
        {
            _collectibleLayer?.Hide();
            _hudController?.SetGameScore(false, 0, 0, 0);
        }
    }

    public void SetGraphicsQuality(string quality)
    {
        GameBootstrap.Settings.GraphicsQuality = RouteSceneryLayer.NormalizeQuality(quality);
        GameBootstrap.Settings.Save();
        _productionSceneryLayer?.SetQuality(GameBootstrap.Settings.GraphicsQuality);
        if (_routeRoot is not null)
            RouteSceneryLayer.ApplySharedSurfaceMaterials(_routeRoot, GameBootstrap.Settings.GraphicsQuality, _loadedRoute);
        _vegetationLayer?.SetGraphicsQuality(GameBootstrap.Settings.GraphicsQuality,
            _session?.CurrentRideState.DistanceMeters ?? 0);
        if (GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun)
            sun.DirectionalShadowMaxDistance = GameBootstrap.Settings.GraphicsQuality switch
            {
                "low" => 42, "high" => 176, _ => 112
            };
    }

    public void MarkChallengePractice(bool debugJump = false, bool catchUp = false)
    {
        _collectibleLayer?.Attempt.MarkPractice(debugJump: debugJump, catchUp: catchUp);
        _collectibleLayer?.SuppressNextSweep();
    }

    private void SaveChallengeAttempt()
    {
        LastChallengeSummary = null;
        if (_collectibleLayer is null || _loadedRoute is null) return;
        var length = _loadedRoute.DistanceMeters;
        var completed = length > 0 && _lastChallengeDistance >= length && !_gameFeatureToggledDuringAttempt;
        _collectibleLayer.Attempt.MarkPractice(
            dummy: GameBootstrap.TrainerClient is IndoorCycling.Trainer.Implementations.FakeTrainerClient,
            toggled: _gameFeatureToggledDuringAttempt);
        var lap = Math.Max(1, (int)Math.Floor(_lastChallengeDistance / Math.Max(1, length)));
        var result = _collectibleLayer.Attempt.CreateResult(_loadedRoute.Id, _loadedRoute.GeometryFingerprint,
            IndoorCycling.Core.Simulation.CollectibleChallenge.CurrentVersion, lap,
            _collectibleLayer.Available * lap, completed, _lastChallengeElapsed);
        if (GameBootstrap.Settings.ActiveProfileId is { } profileId)
        {
            try
            {
                var isBest = CollectibleResultStore.Save(profileId, result);
                if (GameFeaturesPreference.Enabled)
                    LastChallengeSummary = CollectibleUiText.ResultSummary(result.Score, result.PickupsCollected,
                        result.PickupsAvailable, (result.Completed ? "completed" : "partial") + (isBest ? " · personal best" : "") +
                        (result.EligibleForPersonalBest ? "" : " · practice attempt"), result.FeatureLinesCompleted);
                GameLogger.Log("collectible_attempt_saved", new { result.RouteId, result.Score, result.PickupsCollected,
                    result.PickupsAvailable, result.Completed, result.EligibleForPersonalBest, personalBest = isBest });
            }
            catch (Exception ex) { GameLogger.Log("collectible_attempt_save_failed", new { message = ex.Message }); }
        }
    }

    private void UpdateRemoteRiders(double delta, double routeLength)
    {
        if (_geometry is null || _loadedRoute is null || routeLength <= 0) return;
        var activeIds = new HashSet<string>(StringComparer.Ordinal);
        var localDistance = _session.CurrentRideState.DistanceMeters;
        var remoteSamples = _session.GetInterpolatedRemoteRiders().ToArray();
        var otherRiders = _riderStateSource?.GetRiders()
            .Concat(_session.GhostRider?.GetRiders() ?? Array.Empty<RiderState>())
            .Concat(BuildRemoteRiderStates(remoteSamples, routeLength)).ToArray() ?? Array.Empty<RiderState>();
        foreach (var remote in remoteSamples)
        {
            if (remote.DistanceMeters is not { } absoluteDistance) continue;
            activeIds.Add(remote.RiderId);
            var wrapped = ((absoluteDistance % routeLength) + routeLength) % routeLength;
            var relativeDistance = MultiplayerRoutePosition.SignedWrappedSeparation(absoluteDistance, localDistance, routeLength);
            var nearbyDistance = Math.Abs(relativeDistance);
            if (nearbyDistance > RemoteVisualRadiusMeters)
            {
                if (_remoteVisuals.TryGetValue(remote.RiderId, out var hiddenVisual) && hiddenVisual.Visible)
                {
                    hiddenVisual.Visible = false;
                    LogRemoteRiderDiagnostic("multiplayer_remote_visual_left_range", new
                    {
                        riderIdentityHash = EosIdentityDiagnostics.HashProductUserId(remote.RiderId),
                        relativeDistanceMeters = relativeDistance,
                        visualRangeMeters = RemoteVisualRadiusMeters
                    });
                }
                continue;
            }
            if (!_remoteVisuals.TryGetValue(remote.RiderId, out var visual))
            {
                visual = new CyclistVisual { Name = "RemoteCyclist_" + remote.RiderId };
                visual.Build(StringComparer.Ordinal.GetHashCode(remote.RiderId) & int.MaxValue, CyclistVisualStyle.Legacy);
                visual.Visible = false;
                var name = new Label3D
                {
                    Name = "RiderName",
                    Text = remote.DisplayName,
                    FontSize = 36,
                    PixelSize = .0055f,
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    NoDepthTest = true,
                    Modulate = new Color(.95f, .87f, .70f, .95f),
                    OutlineSize = 6,
                    OutlineModulate = new Color(.08f, .07f, .06f, .9f),
                    Position = new Vector3(0, 2.05f, 0)
                };
                visual.AddChild(name);
                (_remoteVisualRoot ?? this).AddChild(visual);
                _remoteVisuals.Add(remote.RiderId, visual);
                _remoteNameLabels.Add(remote.RiderId, name);
                LogRemoteRiderDiagnostic("multiplayer_remote_visual_created", new { riderIdentityHash = EosIdentityDiagnostics.HashProductUserId(remote.RiderId), name = remote.DisplayName });
            }
            if (!visual.Visible)
                LogRemoteRiderDiagnostic("multiplayer_remote_visual_entered_range", new { riderIdentityHash = EosIdentityDiagnostics.HashProductUserId(remote.RiderId), relativeDistanceMeters = relativeDistance });
            visual.Visible = true;
            if (_remoteNameLabels.TryGetValue(remote.RiderId, out var label))
            {
                label.Text = remote.DisplayName;
                var alpha = (float)Math.Clamp(1.0 - Math.Max(0, nearbyDistance - 90) / 260.0, .18, .94);
                label.Modulate = new Color(.95f, .87f, .70f, alpha);
            }
            var pose = _geometry.GetPoseAtDistance(wrapped);
            var rider = new RiderState(remote.RiderId, remote.DisplayName, _loadedRoute.Id, absoluteDistance, wrapped,
                (int)Math.Floor(absoluteDistance / routeLength) + 1, remote.LateralOffsetMeters ?? RiderLaneMath.RiderLateralOffsetMeters,
                (remote.Paused ? 0 : remote.SpeedKph ?? 0) / 3.6, remote.PowerWatts ?? 0,
                remote.CadenceRpm, remote.Paused, 0);
            var laneTarget = RiderTrafficSeparation.RemotePresentationLaneTarget(rider, otherRiders, routeLength);
            if (!_remotePresentationLateralOffsets.TryGetValue(remote.RiderId, out var presentationOffset))
                presentationOffset = laneTarget;
            else
                presentationOffset += Math.Clamp(laneTarget - presentationOffset,
                    -RiderTrafficSeparation.MaximumLateralSpeedMetersPerSecond * Math.Clamp(delta, 0, 0.1),
                    RiderTrafficSeparation.MaximumLateralSpeedMetersPerSecond * Math.Clamp(delta, 0, 0.1));
            _remotePresentationLateralOffsets[remote.RiderId] = presentationOffset;
            visual.UpdateFromRiderState(rider with { LateralOffsetMeters = presentationOffset },
                pose, _loadedRoute.GetGradientAt(wrapped), delta);
        }
        foreach (var id in _remoteVisuals.Keys.Where(id => !activeIds.Contains(id)).ToArray())
        {
            var visual = _remoteVisuals[id];
            _remoteVisuals.Remove(id);
            _remoteNameLabels.Remove(id);
            _remotePresentationLateralOffsets.Remove(id);
            visual.QueueFree();
            LogRemoteRiderDiagnostic("multiplayer_remote_visual_removed", new
            {
                riderIdentityHash = EosIdentityDiagnostics.HashProductUserId(id),
                reason = _session.MultiplayerRiders.Any(rider => rider.RiderId == id) ? "stale_or_no_render_sample" : "left_or_disconnected"
            });
        }
    }

    private IReadOnlyList<RiderState> BuildExternalRiderStates(double routeLength)
    {
        var result = new List<RiderState>();
        result.AddRange(PacerRiderStates);
        result.AddRange(_session.GhostRider?.GetRiders() ?? Array.Empty<RiderState>());
        result.AddRange(BuildRemoteRiderStates(_session.GetInterpolatedRemoteRiders(), routeLength));
        return result;
    }

    private void SetPacerHudStatus(RiderState player, RiderState pacer, PacerEffortPreset preset)
    {
        var gap = PacerRiderController.SignedGapMeters(pacer, player);
        var direction = gap >= 0 ? "ahead" : "behind";
        var lapDifference = pacer.LapNumber - player.LapNumber;
        var lapText = lapDifference == 0 ? "" :
            $" · {Math.Abs(lapDifference)} lap{(Math.Abs(lapDifference) == 1 ? "" : "s")} {direction}";
        var together = Math.Abs(gap) <= 8 ? "Riding together" : $"{Math.Abs(gap):0} m {direction}{lapText}";
        _hudController?.SetPacerPanel(preset, together, SelectPacerPreset, BringSelectedPacerToPlayer,
            StopFollowingPacer);
    }

    public void SelectPacerPreset(string presetId)
    {
        var selected = PacerEffortPresets.Find(presetId);
        GameBootstrap.Settings.PacerPresetId = selected?.Id ?? PacerEffortPreset.DisabledId;
        GameBootstrap.Settings.Save();
        if (selected is null)
        {
            ClearPacer();
            return;
        }
        if (!_pacers.ContainsKey(selected.Id)) CreatePacers(selected);
        else
        {
            _pacerController = _pacers[selected.Id];
            _pacerVisual = _pacerVisuals[selected.Id];
            _pacerMarker = _pacerMarkers[selected.Id];
            RefreshPacerMarkerEmphasis();
        }
    }

    public void BringSelectedPacerToPlayer()
    {
        if (_pacerController is null || !_pacerController.IsInitialized
            || _geometry is null || _session.CurrentRideState is not { } ride) return;
        _pacerController.BringTo(ride.DistanceMeters, CurrentLateralOffsetMeters);
    }

    public void StopFollowingPacer() => SelectPacerPreset(PacerEffortPreset.DisabledId);

    private static Color PacerMarkerColor(string id) => id switch
    {
        "easy" => new Color(.38f, .77f, 1f),
        "moderate" => new Color(1f, .82f, .27f),
        "strong" => new Color(1f, .43f, .39f),
        _ => Colors.White
    };

    /// <summary>Actual production CyclistVisual bounds for deterministic RideScreen collision review scenes.</summary>
    public IReadOnlyList<RiderCollisionReviewSample> GetRiderCollisionReviewSamples()
    {
        if (_geometry is null || _loadedRoute is null) return Array.Empty<RiderCollisionReviewSample>();
        var samples = new List<RiderCollisionReviewSample>();
        foreach (var rider in _riderStateSource?.GetRiders() ?? Array.Empty<RiderState>())
        {
            if (!_riderVisuals.TryGetValue(rider.RiderId, out var visual) || !visual.Visible) continue;
            var localBounds = visual.GetStableLocalVisualBounds();
            var modelCenter = visual.GlobalTransform * (localBounds.Position + localBounds.Size * .5f);
            var modelBase = modelCenter - Godot.Vector3.Up * (localBounds.Size.Y * .5f);
            samples.Add(new RiderCollisionReviewSample(rider.RiderId, rider.RouteDistanceMeters,
                rider.LateralOffsetMeters, modelBase, visual.GlobalBasis.Z * -1,
                localBounds.Size.Z, localBounds.Size.X, visual.GetWorldVisualBounds(), false));
        }
        foreach (var pacer in PacerRiderStates)
        {
            if (!_pacerVisuals.TryGetValue(pacer.RiderId.Replace("ai-pacer-", "", StringComparison.Ordinal), out var pacerVisual)
                || !pacerVisual.Visible) continue;
            var localBounds = pacerVisual.GetStableLocalVisualBounds();
            var modelCenter = pacerVisual.GlobalTransform * (localBounds.Position + localBounds.Size * .5f);
            var modelBase = modelCenter - Godot.Vector3.Up * (localBounds.Size.Y * .5f);
            samples.Add(new RiderCollisionReviewSample(pacer.RiderId, pacer.RouteDistanceMeters,
                pacer.LateralOffsetMeters, modelBase, pacerVisual.GlobalBasis.Z * -1,
                localBounds.Size.Z, localBounds.Size.X, pacerVisual.GetWorldVisualBounds(), false));
        }
        var remoteSamples = _session.GetInterpolatedRemoteRiders().ToArray();
        foreach (var remote in BuildRemoteRiderStates(remoteSamples, _geometry.LengthMeters))
        {
            if (!_remoteVisuals.TryGetValue(remote.RiderId, out var visual) || !visual.Visible) continue;
            var lateral = _remotePresentationLateralOffsets.GetValueOrDefault(remote.RiderId, remote.LateralOffsetMeters);
            var localBounds = visual.GetStableLocalVisualBounds();
            var modelCenter = visual.GlobalTransform * (localBounds.Position + localBounds.Size * .5f);
            var modelBase = modelCenter - Godot.Vector3.Up * (localBounds.Size.Y * .5f);
            samples.Add(new RiderCollisionReviewSample(remote.RiderId, remote.RouteDistanceMeters,
                lateral, modelBase, visual.GlobalBasis.Z * -1,
                localBounds.Size.Z, localBounds.Size.X, visual.GetWorldVisualBounds(), true));
        }
        return samples;
    }

    public IReadOnlyList<AmbientTrafficRider> GetAmbientTrafficCollisionReviewSamples() =>
        _ambientActorManager?.GetTrafficReviewSamples() ?? Array.Empty<AmbientTrafficRider>();

    // Deterministic test fixture for the production RideScreen rider/traffic invariance regression.
    // Outside this internal test seam, route traffic is configured and updated exactly as before.
    internal void ConfigureAmbientTrafficInvariantReviewFixture(bool includeCar, double carAheadMeters,
        float carSpeedMetersPerSecond, double roadWidthMeters)
    {
        if (_ambientActorManager is { } existing)
        {
            _ambientActorManager = null;
            existing.QueueFree();
        }
        if (!includeCar) return;
        if (_geometry is null || _routeRoot is null || _loadedRoute is null)
            throw new InvalidOperationException("The production route must be loaded before installing the ambient-car review fixture.");

        var points = _geometry.Samples.Select(sample =>
        {
            var global = ToGlobal(ProceduralRoad.ToGodot(sample.Position));
            var forward = GlobalBasis * ProceduralRoad.ToGodot(sample.Forward);
            var left = forward.Cross(Vector3.Up).Normalized();
            global += left * 1.7f;
            return new System.Numerics.Vector3(global.X, global.Y, global.Z);
        }).ToArray();
        var path = new AmbientActorPath(AmbientActorKind.Car, 10701, 1, points,
            new AmbientSpeedRange(carSpeedMetersPerSecond, carSpeedMetersPerSecond),
            "architecture invariant RideScreen fixture", "residential",
            roadWidthMeters: roadWidthMeters, baseLaneOffsetMeters: 1.7f);
        if (!path.IsUsable)
            throw new InvalidOperationException("Could not derive the deterministic review car path from the production route.");

        _ambientActorManager = new AmbientActorManager { Name = "ArchitectureInvariantReviewTraffic", RandomSeed = 10701 };
        _routeRoot.AddChild(_ambientActorManager);
        var startDistance = Math.Clamp(_session.CurrentRideState.DistanceMeters + carAheadMeters,
            0, Math.Max(0, path.LengthMeters - 5));
        _ambientActorManager.ConfigureTrafficTestFixture(path, startDistance, carSpeedMetersPerSecond);
    }

    internal void SetDeterministicSteeringInputForReview(bool left, bool right)
    {
        _steerLeftHeld = left;
        _steerRightHeld = right;
    }

    internal void DispatchKeyboardSteeringForReview(bool left, bool right)
    {
        if (left != _steerLeftHeld)
            _Input(new InputEventKey { Keycode = Key.Left, PhysicalKeycode = Key.Left, Pressed = left });
        if (right != _steerRightHeld)
            _Input(new InputEventKey { Keycode = Key.Right, PhysicalKeycode = Key.Right, Pressed = right });
    }

    private IReadOnlyList<RiderState> BuildRemoteRiderStates(
        IEnumerable<MultiplayerRemoteRider> remotes, double routeLength)
    {
        if (_geometry is null || _loadedRoute is null || routeLength <= 0) return Array.Empty<RiderState>();
        var result = new List<RiderState>();
        foreach (var remote in remotes)
        {
            if (!remote.HasState || remote.DistanceMeters is not { } distance) continue;
            var wrapped = _geometry.WrapDistance(distance);
            result.Add(new RiderState(remote.RiderId, remote.DisplayName, _loadedRoute.Id, distance, wrapped,
                (int)Math.Floor(distance / routeLength) + 1,
                remote.LateralOffsetMeters ?? RiderLaneMath.RiderLateralOffsetMeters,
                (remote.Paused ? 0 : remote.SpeedKph ?? 0) / 3.6,
                remote.PowerWatts ?? 0, remote.CadenceRpm, remote.Paused, 0));
        }
        return result;
    }

    private IReadOnlyList<AmbientTrafficRider> BuildAmbientTrafficRiders(Vector3 playerPosition)
    {
        if (_geometry is null || _loadedRoute is null) return Array.Empty<AmbientTrafficRider>();
        var result = new List<AmbientTrafficRider>();
        foreach (var rider in _riderStateSource?.GetRiders()
                     .Concat(PacerRiderStates)
                     .Concat(_session.GhostRider?.GetRiders() ?? Array.Empty<RiderState>()) ?? Array.Empty<RiderState>())
        {
            if (rider.RiderId == "ghost") continue;
            var pose = _geometry.GetPoseAtDistance(rider.WrappedRouteDistanceMeters);
            var input = RiderVisualInputMath.Create(rider, pose, _loadedRoute.GetGradientAt(rider.WrappedRouteDistanceMeters));
            var position = rider.RiderId == "player"
                ? new System.Numerics.Vector3(playerPosition.X, playerPosition.Y, playerPosition.Z)
                : input.Position;
            result.Add(CreateAmbientTrafficRider(rider, position));
        }
        foreach (var remote in _session.GetInterpolatedRemoteRiders())
        {
            var state = BuildRemoteRiderStates([remote], _geometry.LengthMeters).FirstOrDefault();
            if (state is null) continue;
            var pose = _geometry.GetPoseAtDistance(state.WrappedRouteDistanceMeters);
            result.Add(CreateAmbientTrafficRider(state,
                RiderVisualInputMath.Create(state, pose, _loadedRoute.GetGradientAt(state.WrappedRouteDistanceMeters)).Position));
        }
        return result;
    }

    private AmbientTrafficRider CreateAmbientTrafficRider(RiderState rider, System.Numerics.Vector3 currentPosition)
    {
        if (_geometry is null || _loadedRoute is null) return new AmbientTrafficRider(rider.RiderId,
            currentPosition, System.Numerics.Vector3.UnitX, (float)Math.Max(0, rider.VirtualSpeedMps));
        var speed = rider.Paused ? 0 : (float)Math.Max(0, rider.VirtualSpeedMps);
        var predictionSamples = (int)Math.Ceiling(AmbientTrafficFollowingMath.PredictionHorizonSeconds
            / AmbientTrafficFollowingMath.PredictionSampleSeconds);
        var prediction = new List<AmbientTrafficPose>(predictionSamples + 1);
        for (var sample = 0; sample <= predictionSamples; sample++)
        {
            var seconds = sample * AmbientTrafficFollowingMath.PredictionSampleSeconds;
            var wrapped = _geometry.WrapDistance(rider.WrappedRouteDistanceMeters + speed * seconds);
            var routePose = _geometry.GetPoseAtDistance(wrapped);
            var input = RiderVisualInputMath.Create(rider with { Paused = speed <= 0 }, routePose,
                _loadedRoute.GetGradientAt(wrapped));
            var point = sample == 0 ? currentPosition : input.Position;
            prediction.Add(new AmbientTrafficPose(seconds, point, input.Forward));
        }
        return new AmbientTrafficRider(rider.RiderId, currentPosition, prediction[0].Forward, speed,
            (float)RiderTrafficSeparation.RiderLengthMeters,
            (float)(RiderTrafficSeparation.RiderHalfWidthMeters * 2), 1.8f, prediction,
            AmbientTrafficFollowingMath.PredictionSampleSeconds);
    }

    private static void LogRemoteRiderDiagnostic(string eventName, object details)
    {
#if DEBUG
        if (GameBootstrap.DebugModeEnabled) GameLogger.Log(eventName, details);
#endif
    }

    public void ResetAfterReposition()
    {
        _rider?.ResetVisualInterpolation();
        _camera?.ResetFollow();
        if (_geometry is null || _loadedRoute is null) return;
        var distance = _session.CurrentRideState.DistanceMeters;
        var wrapped = _geometry.WrapDistance(distance);
        var pose = _geometry.GetPoseAtDistance(distance);
        _lastPose = pose;
        _trailCourseLayer?.SuppressNextSweep(distance, _steering.LateralOffsetMeters);
        var state = _session.CurrentRideState;
        var rider = new RiderState("player", "You", _loadedRoute.Id, distance, wrapped,
            (int)Math.Floor(distance / _geometry.LengthMeters) + 1, _steering.LateralOffsetMeters,
            0, state.CurrentPowerWatts, _session.CurrentAnimationCadenceRpm, _session.IsRidePaused, state.ElapsedSeconds);
        _rider!.UpdateFromRiderState(rider, pose, _loadedRoute.GetGradientAt(wrapped), 0);
        if (_trailCourseLayer is { } course) _rider.ApplyTrailFeaturePresentation(
            course.LastFrame.SurfaceLiftMeters + course.LastFrame.AirHeightMeters, course.LastFrame.PitchRadians);
        UpdateSceneryCollisionForDistance(distance);
        _camera!.Follow(_rider.GlobalPosition, ProceduralRoad.ToGodot(pose.Forward), 1);
    }

    public RideWorldDiagnostic GetDiagnosticState()
    {
        var forward = ProceduralRoad.ToGodot(_lastPose.Forward);
        var distance = _session.CurrentRideState.DistanceMeters;
        var landmarks = _landmarkLayer?.GetDebugState(distance, _rider.GlobalPosition) ?? default;
        var nearestAi = GetNearestAiDebugStates();
        var nearestAiRider = nearestAi.FirstOrDefault();
        return new RideWorldDiagnostic(_lastPose, _rider.GlobalPosition, forward,
            _rider.GlobalRotation, _camera.GlobalPosition, landmarks.NearbyCount, landmarks.Name,
            landmarks.RouteDistanceMeters, landmarks.WorldPosition, landmarks.RiderDistanceMeters,
            _buildingLayer?.BuildingsLoaded ?? 0, _buildingLayer?.VisibleChunkCount ?? 0,
            _vegetationLayer?.VegetationAreaCount ?? 0, _vegetationLayer?.TreesLoaded ?? 0,
            _vegetationLayer?.VisibleVegetationChunks ?? 0,
            _streetFurnitureLayer?.LoadedCount ?? 0, _streetFurnitureLayer?.NearbyCount ?? 0,
            _backgroundStreetLayer?.LoadedStreetCount ?? 0, _backgroundStreetLayer?.VisibleChunkCount ?? 0,
            _streetFurnitureLayer?.SourceItemsInsideRideRoad ?? 0,
            _streetFurnitureLayer?.PhysicalProxiesSuppressed ?? 0,
            _streetFurnitureLayer?.ProxiesRelocatedRoadside ?? 0,
            _streetFurnitureLayer?.IntentionallyRetainedInRoad ?? 0,
            (float)_steering.LateralOffsetMeters,
            _streetFurnitureLayer?.GetNearestDebugState(distance),
            _terrainLayer?.TerrainChunksLoaded ?? 0,
            _terrainLayer?.VisibleTerrainChunks ?? 0,
            _terrainLayer?.TerrainSpacingMeters ?? 0,
            _terrainLayer?.NearTerrainChunks ?? 0, _terrainLayer?.FarTerrainChunks ?? 0,
            _terrainLayer?.VisibleNearTerrainChunks ?? 0, _terrainLayer?.VisibleFarTerrainChunks ?? 0,
            _terrainLayer?.FarTerrainSpacingMeters ?? 0,
            _roadMarkingLayer?.LoadedMarkingCount ?? 0,
            _roadMarkingLayer?.NearbyCrossingCount ?? 0,
            _ambientActorManager?.ActiveCarCount ?? 0,
            _ambientActorManager?.ActivePedestrianCount ?? 0,
            _ambientActorManager?.CarPathCount ?? 0, _ambientActorManager?.PedestrianPathCount ?? 0,
            _ambientActorManager?.CarSpawnAttempts ?? 0, _ambientActorManager?.PedestrianSpawnAttempts ?? 0,
            _ambientActorManager?.CarOutsideSpawnRadius ?? 0, _ambientActorManager?.PedestrianOutsideSpawnRadius ?? 0,
            _ambientActorManager?.CarTooCloseToRider ?? 0, _ambientActorManager?.PedestrianTooCloseToRider ?? 0,
            _ambientActorManager?.CarNoEligiblePath ?? 0, _ambientActorManager?.PedestrianNoValidPath ?? 0,
            _ambientActorManager?.CarInvalidTransform ?? 0, _ambientActorManager?.PedestrianInvalidTransform ?? 0,
            _ambientActorManager?.CarIllegalOnewayDirections ?? 0,
            _ambientActorManager?.TotalStreetPolylines ?? 0, _ambientActorManager?.EligibleStreetPolylines ?? 0,
            _ambientActorManager?.InvalidOrShortCarPaths ?? 0, _ambientActorManager?.InvalidOrShortPedestrianPaths ?? 0,
            _ambientActorManager?.PedestrianSeamOrEndSamplesExcluded ?? 0,
            AmbientPosition(_ambientActorManager?.FirstCarState), AmbientDistance(_ambientActorManager?.FirstCarState),
            _ambientActorManager?.FirstCarRoadName, _ambientActorManager?.FirstCarRoadClass,
            _ambientActorManager?.FirstCarState?.SpeedMetersPerSecond, _ambientActorManager?.FirstCarVisible,
            AmbientPosition(_ambientActorManager?.FirstPedestrianState), AmbientDistance(_ambientActorManager?.FirstPedestrianState),
            _ambientActorManager?.FirstPedestrianState?.SpeedMetersPerSecond, _ambientActorManager?.FirstPedestrianVisible,
            Math.Max(0, ( _riderStateSource?.GetRiders().Count ?? 1) - 1),
            nearestAiRider?.Name, nearestAiRider?.RelativeDistanceMeters, nearestAiRider?.SpeedKph, nearestAi,
            GetRemoteHumanRiderDiagnostics(distance, routeLength: _geometry?.LengthMeters ?? 0),
            _camera.DesiredPosition, _camera.ObstructionSource, _camera.ClearanceResult,
            _camera.View.ToString(), _camera.RiderToCameraDistance, _camera.RepeatedBlockedMovement,
            _camera.RecoveryReason);
    }

    private void UpdateSceneryCollisionForDistance(double distance)
    {
        var started = Stopwatch.GetTimestamp();
        // Collision chunks must be active for the destination route position
        // before camera queries, especially after debug and lap jumps.
        _landmarkLayer?.UpdateForRideDistance(distance);
        _buildingLayer?.UpdateForRideDistance(distance);
        _vegetationLayer?.UpdateForRideDistance(distance);
        _streetFurnitureLayer?.UpdateForRideDistance(distance);
        _roadMarkingLayer?.UpdateForRideDistance(distance);
        _backgroundStreetLayer?.UpdateForRideDistance(distance);
        _routeSceneLayer?.UpdateForRideDistance(distance);
        _terrainLayer?.UpdateForRideDistance(distance);
        _environmentBackdropLayer?.UpdateForRideDistance(distance);
        LastSceneryUpdateMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private IReadOnlyList<RemoteHumanRiderDebugState> GetRemoteHumanRiderDiagnostics(double localDistance, double routeLength)
    {
        var geometry = _geometry;
        if (geometry is null || _loadedRoute is null || routeLength <= 0)
            return Array.Empty<RemoteHumanRiderDebugState>();
        var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        return _session.MultiplayerRiders.Select(remote =>
        {
            var routeDistance = remote.DistanceMeters;
            var hasState = remote.HasState && routeDistance.HasValue;
            var relative = hasState
                ? MultiplayerRoutePosition.SignedWrappedSeparation(routeDistance!.Value, localDistance, routeLength)
                : (double?)null;
            var hasVisual = _remoteVisuals.TryGetValue(remote.RiderId, out var visual);
            var visualValid = hasVisual && visual is not null && GodotObject.IsInstanceValid(visual);
            var visible = visualValid && visual!.Visible;
            var age = hasState ? Math.Max(0, now - remote.ReceivedAtSeconds) : (double?)null;
            bool? behind = null;
            bool? inFrustum = null;
            if (hasState && relative is { } signed)
            {
                var wrapped = ((routeDistance!.Value % routeLength) + routeLength) % routeLength;
                var position = visualValid
                    ? visual!.GlobalPosition
                    : ProceduralRoad.ToGodot(geometry.GetPoseAtDistance(wrapped).Position);
                behind = _camera.IsPositionBehind(position);
                inFrustum = _camera.IsPositionInFrustum(position);
            }
            return new RemoteHumanRiderDebugState(remote.RiderId, remote.DisplayName, hasState,
                relative, age, hasVisual, visible, relative is { } distance && Math.Abs(distance) <= RemoteVisualRadiusMeters,
                behind, inFrustum);
        }).OrderBy(rider => rider.RelativeDistanceMeters is { } relative ? Math.Abs(relative) : double.PositiveInfinity)
            .Take(5).ToArray();
    }

    private IReadOnlyList<AiRiderDebugState> GetNearestAiDebugStates()
    {
        if (_riderStateSource is null || _geometry is null) return Array.Empty<AiRiderDebugState>();
        var riders = _riderStateSource.GetRiders()
            .Concat(PacerRiderStates).ToArray();
        var player = riders.FirstOrDefault(rider => rider.RiderId == "player");
        if (player is null) return Array.Empty<AiRiderDebugState>();
        return riders.Where(rider => rider.RiderId != "player")
            .Select(rider => new AiRiderDebugState(rider.DisplayName,
                AiRiderPopulation.RelativeDistance(rider.WrappedRouteDistanceMeters,
                    player.WrappedRouteDistanceMeters, _geometry.LengthMeters),
                rider.RouteDistanceMeters, rider.VirtualSpeedMps * 3.6,
                rider.PowerWatts, rider.CadenceRpm))
            .OrderBy(rider => Math.Abs(rider.RelativeDistanceMeters)).Take(3).ToArray();
    }

    private Godot.Vector3? AmbientPosition(AmbientActorState? state) => state is { } value
        ? new Godot.Vector3(value.WorldPosition.X, value.WorldPosition.Y, value.WorldPosition.Z) : null;
    private double? AmbientDistance(AmbientActorState? state) => state is { } value
        ? System.Numerics.Vector3.Distance(value.WorldPosition,
            new System.Numerics.Vector3(_rider.GlobalPosition.X, _rider.GlobalPosition.Y, _rider.GlobalPosition.Z)) : null;

    public async Task PrepareRouteAsync(RouteDefinition route, RouteLoadingScreenController? loading,
        CancellationToken cancellationToken)
    {
        if (_routeLoadAttempt.State == RouteWorldLoadState.Loaded && ReferenceEquals(_loadedRoute, route)) return;
        if (_routeLoadAttempt.State == RouteWorldLoadState.Failed) _routeLoadAttempt.Reset();
        if (!_routeLoadAttempt.TryBegin(route))
            throw new InvalidOperationException($"A route world load is already {_routeLoadAttempt.State.ToString().ToLowerInvariant()}.");
        var timer = Stopwatch.StartNew();
        try
        {
            await LoadRouteAsync(route, loading, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _routeLoadAttempt.MarkLoaded(route);
            _camera.ResetFollow();
            timer.Stop();
            GameLogger.Log("visual_route_load_timing", new
            {
                routeId = route.Id,
                state = _routeLoadAttempt.State.ToString(),
                totalMilliseconds = timer.Elapsed.TotalMilliseconds,
                buildings = _buildingLayer?.BuildingsLoaded ?? 0,
                buildingTriangles = _buildingLayer?.TriangleCount ?? 0,
                backgroundStreets = _backgroundStreetLayer?.LoadedStreetCount ?? 0,
                backgroundStreetTriangles = _backgroundStreetLayer?.TriangleCount ?? 0,
                terrainTriangles = _terrainLayer?.TerrainTriangleCount ?? 0
            });
            GameLogger.Log("route_scene_ready", new { routeId = route.Id, routeName = route.Name,
                readyAtUtc = DateTimeOffset.UtcNow, totalMilliseconds = timer.Elapsed.TotalMilliseconds });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            timer.Stop();
            CleanupFailedRouteLoad();
            _routeLoadAttempt.Reset();
            throw;
        }
        catch (Exception ex)
        {
            timer.Stop();
            if (_routeLoadAttempt.State == RouteWorldLoadState.Loading) _routeLoadAttempt.MarkFailed(route, ex.Message);
            CleanupFailedRouteLoad();
            var message = $"Could not load the world for {route.Name} ({route.Id}): {ex.Message}";
            GD.PushError($"[WorldLoad] {message}\n{ex}");
            GameLogger.Log("visual_route_load_failed", new
            {
                routeId = route.Id,
                exception = ex.ToString(),
                totalMilliseconds = timer.Elapsed.TotalMilliseconds
            });
            throw;
        }
    }

    public void CancelPreparedRouteLoad(RouteDefinition? route)
    {
        if (route is null) return;
        if (_routeLoadAttempt.State is RouteWorldLoadState.Loading or RouteWorldLoadState.Loaded)
        {
            CleanupFailedRouteLoad();
            _routeLoadAttempt.Reset();
        }
    }

    private async void LoadActiveRideWorldAsync(RouteDefinition route)
    {
        try
        {
            await PrepareRouteAsync(route, _routeLoadingScreen, _routeLoadingScreen?.CancellationToken ?? CancellationToken.None);
        }
        catch (Exception ex)
        {
            var message = $"Could not load the world for {route.Name} ({route.Id}): {ex.Message}";
            Hide();
            _camera.Current = false;
            await _session.StopRideAfterWorldLoadFailureAsync(message);
        }
    }

    private async Task YieldForLoadingFrameAsync(RouteLoadingScreenController? loading, string stage,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        loading?.SetStage(stage);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private async Task LoadRouteAsync(RouteDefinition route, RouteLoadingScreenController? loading,
        CancellationToken cancellationToken)
    {
        await YieldForLoadingFrameAsync(loading, "Preparing the rider model", cancellationToken);
        ConfigurePlayerRider(route);
        await YieldForLoadingFrameAsync(loading, "Preparing route rider actors", cancellationToken);
        ResetWorldPresentation();
        _automaticTrailCompletionRequested = false;
        _steering.Reset(route.ResolvedDefaultLateralOffsetMeters);
        _trailCourseLayer = null;
        _productionSceneryLayer = null;
        if (_collectibleLayer is not null)
        {
            _routeRoot?.RemoveChild(_collectibleLayer);
            _collectibleLayer.QueueFree();
            _collectibleLayer = null;
        }
        ClearPacer();
        if (_remoteVisualRoot is not null)
        {
            RemoveChild(_remoteVisualRoot);
            _remoteVisualRoot.QueueFree();
            _remoteVisualRoot = null;
        }
        _remoteVisuals.Clear();
        _remoteNameLabels.Clear();
        _remotePresentationLateralOffsets.Clear();
        if (_aiVisualRoot is not null)
        {
            RemoveChild(_aiVisualRoot);
            _aiVisualRoot.QueueFree();
            _aiVisualRoot = null;
        }
        _riderVisuals.Clear();
        _riderVisuals["player"] = _rider;
        var localAiCount = route.Capabilities.SupportsTraffic ? AiRiderTargetCount : 0;
        _aiPopulation = new AiRiderPopulation(localAiCount, AiRiderMaximumCount, AiRiderRandomSeed);
        _riderStateSource = new LocalRiderStateSource(_aiPopulation);
        _aiVisualRoot = new Node3D { Name = "AiRiderVisuals" };
        AddChild(_aiVisualRoot);
        _remoteVisualRoot = new Node3D { Name = "RemoteRiderVisuals" };
        AddChild(_remoteVisualRoot);
        for (var i = 0; i < _aiPopulation.Controllers.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var controller = _aiPopulation.Controllers[i];
            var aiVisual = new CyclistVisual { Name = $"AiCyclist{i + 1:D2}_{controller.Profile.DisplayName}" };
            aiVisual.Build(i + 1, CyclistVisualStyle.Legacy);
            _aiVisualRoot.AddChild(aiVisual);
            _riderVisuals[controller.RiderId] = aiVisual;
            await YieldForLoadingFrameAsync(loading, "Adding AI riders", cancellationToken);
        }
        if (route.Capabilities.SupportsPacer &&
            PacerEffortPresets.Find(GameBootstrap.Settings.PacerPresetId) is { } selectedPacer)
            await CreatePacersDuringRouteLoadAsync(selectedPacer, loading, cancellationToken);
        if (_routeRoot is not null)
        {
            RemoveChild(_routeRoot);
            _routeRoot.QueueFree();
        }
        _geometry = new VisualRoute(route);
        RoadCorridorGeometry? roadCorridor = route.Environment == RouteEnvironment.Road
            ? new RoadCorridorGeometry(_geometry, ProceduralRoad.WidthMeters,
                ProceduralRoad.WidthMeters / 2 - (float)SteeringLateralController.RiderMarginMeters,
                (float)SteeringLateralController.RiderMarginMeters)
            : null;
        var groundPlaneY = _geometry.GroundPlaneY;
        _routeRoot = new Node3D { Name = "RouteGeometry" };
        AddChild(_routeRoot);
        await YieldForLoadingFrameAsync(loading, "Building the road and terrain", cancellationToken);
        if (route.Environment == RouteEnvironment.Raceway)
        {
            // Workout-only mapped local geometry: flat, non-geographic scenery with no route features or traffic.
            _routeRoot.AddChild(LevelsRacewayBuilder.Build(_geometry));
            _collectibleLayer = null; _landmarkLayer = null; _buildingLayer = null; _vegetationLayer = null;
            _streetFurnitureLayer = null; _roadMarkingLayer = null; _backgroundStreetLayer = null;
            _ambientActorManager = null; _terrainLayer = null;
            _environmentBackdropLayer = null;
            _routeSceneLayer = null;
            _loadedRoute = route;
            GameLogger.Log("visual_route_loaded", new { route.Id, route.DistanceMeters, environment = route.Environment.ToString(),
                geographicCoordinates = false, traffic = false, collectibles = false, workoutGradePercent = 0 });
            return;
        }
        if (route.Environment == RouteEnvironment.Velodrome)
        {
            // Track environments own their markings, banking and surrounds. They do not
            // load road traffic, terrain, street scenery, collectibles, pacers or ghosts.
            _routeRoot.AddChild(VelodromeTrackBuilder.Build(_geometry));
            _collectibleLayer = null;
            _landmarkLayer = null;
            _buildingLayer = null;
            _vegetationLayer = null;
            _streetFurnitureLayer = null;
            _roadMarkingLayer = null;
            _backgroundStreetLayer = null;
            _ambientActorManager = null;
            _terrainLayer = null;
            _environmentBackdropLayer = null;
            _routeSceneLayer = null;
            _loadedRoute = route;
            GameLogger.Log("visual_route_loaded", new { route.Id, route.DistanceMeters,
                environment = route.Environment.ToString(), referenceLine = "250 m",
                straightBankDegrees = VelodromeRouteGeometry.StraightBankDegrees,
                cornerBankDegrees = VelodromeRouteGeometry.CornerBankDegrees,
                bankingTransitionMeters = VelodromeRouteGeometry.BankingTransitionMeters,
                traffic = false, collectibles = false });
            return;
        }
        var environmentPolicy = RouteEnvironmentPolicy.For(route.Environment);
        var isTrail = route.Environment is RouteEnvironment.Trail or RouteEnvironment.MountainBike;
        if (isTrail)
        {
            var drylandTrail = route.Environment == RouteEnvironment.Trail
                && route.Discipline == RouteDiscipline.Gravel;
            foreach (var surface in TrailEnvironmentBuilder.Build(_geometry, route.Discipline,
                         route.TrailRollers, drylandTrail)) _routeRoot.AddChild(surface);
            if (route.Capabilities.SupportsTrailFeatures)
            {
                _trailCourseLayer = new TrailCourseLayer { Name = "TrailCourseFeatures" };
                _routeRoot.AddChild(_trailCourseLayer);
                _trailCourseLayer.Configure(_geometry, route);
            }
        }
        else
        {
            var asphalt = WodraWorldStyle.Asphalt;
            _routeRoot.AddChild(ProceduralRoad.BuildRibbon(_geometry, ProceduralRoad.WidthMeters, 0, asphalt));
            var junctionFill = ProceduralRoad.BuildSharpJoinFills(_geometry, ProceduralRoad.WidthMeters, asphalt);
            if (junctionFill is not null) _routeRoot.AddChild(junctionFill);
            if (route.RenderRouteReferenceMarkings)
            {
                _routeRoot.AddChild(ProceduralRoad.BuildRibbon(_geometry, 0.12f, 0.015f, new Color(0.9f, 0.82f, 0.35f)));
                foreach (float offset in new[] { -3.25f, 3.25f })
                    _routeRoot.AddChild(ProceduralRoad.BuildRibbon(_geometry, 0.12f, 0.02f, Colors.White, offset));
            }
        }
        await YieldForLoadingFrameAsync(loading, "Loading route scenery data", cancellationToken);
        var assembly = typeof(RouteCatalog).Assembly;
        var resourcePrefix = $"Wodra.GameData.Routes.{route.Id}.";
        RouteBackgroundStreetData? backgroundStreetData = null;
        try
        {
            if (environmentPolicy.SupportsUrbanStreetScenery)
                backgroundStreetData = await Task.Run(() => RouteBackgroundStreetDataLoader.TryLoadEmbedded(assembly,
                    resourcePrefix + "streets.json", route.Id));
        }
        catch (Exception ex)
        {
            ReportOptionalLayerFailure(route, "background street sidecar", ex);
        }
        var routeSpatialIndex = new BackgroundStreetGeometry.RouteSegmentSpatialIndex(_geometry.Samples);
        IReadOnlyList<RoadJunctionOpening> junctionOpenings = [];
        if (backgroundStreetData is not null)
        {
            try
            {
                junctionOpenings = BackgroundStreetGeometry.BuildJunctionOpenings(_geometry, backgroundStreetData, routeSpatialIndex);
            }
            catch (Exception ex)
            {
                backgroundStreetData = null;
                ReportOptionalLayerFailure(route, "background street junction connections", ex);
            }
        }
        if (environmentPolicy.SupportsUrbanStreetScenery)
            _routeRoot.AddChild(ProceduralRoad.BuildKerbsAndFootpaths(_geometry,true,true,junctionOpenings));
        // Route data has no road-class evidence for continuous delineators.
        // Render only explicit OSM furniture from StreetFurnitureLayer below.
        _landmarkLayer = null;
        _buildingLayer = null;
        _vegetationLayer = null;
        _streetFurnitureLayer = null;
        _roadMarkingLayer = null;
        _backgroundStreetLayer = null;
        _ambientActorManager = null;
        _terrainLayer = null;
        _environmentBackdropLayer = null;
        _routeSceneLayer = null;
        RouteVegetationData? vegetationData = null;
        IReadOnlyList<RouteBuildingData> buildings = [];
        var environmentProfile = await Task.Run(() => RouteTerrainDataLoader.TryLoadEmbedded(assembly,
            resourcePrefix + "environment-backdrop.json", route.Id));
        var hasRegionalLandscapeProfile = environmentProfile?.BiomeProfile is ("woodland" or "dryland")
            && environmentProfile.PilotSectionStartMeters is not null
            && environmentProfile.PilotSectionEndMeters is not null;
        // Apply the shared deterministic landscape field to every supported
        // outdoor route. Only data-backed regional profiles keep their authored
        // section bounds; routes without that evidence use the conservative
        // environment/discipline default across the route. RouteSceneryLayer
        // excludes Velodrome and any environment without an outdoor policy.
        var useLandscapeField = RouteSceneryLayer.Supports(route);
        {
            var streets=backgroundStreetData;
            TerrainRoadCorridor[] terrainRoads = [];
            if (streets is not null)
            {
                try { terrainRoads = BackgroundStreetGeometry.BuildTerrainCorridors(_geometry, streets, routeSpatialIndex); }
                catch (Exception ex)
                {
                    streets = null;
                    ReportOptionalLayerFailure(route, "background street terrain cutouts", ex);
                }
            }
            if (roadCorridor is not null && terrainRoads.Length > 0)
                roadCorridor.AddBackgroundRoads(terrainRoads);
            var terrainData = await Task.Run(() => RouteTerrainDataLoader.TryLoadEmbedded(assembly,
                resourcePrefix + "terrain.json", route.Id));
            var terrain = new TerrainLayer { Name = "LINZTerrain" };
            if (await terrain.ConfigureAsync(_geometry, terrainData, terrainRoads,
                    route.Discipline, () => YieldForLoadingFrameAsync(loading, "Building terrain chunks", cancellationToken)))
            {
                _terrainLayer = terrain;
                _routeRoot.AddChild(terrain);
                _terrainLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
            }
            await YieldForLoadingFrameAsync(loading, "Building route landmarks and buildings", cancellationToken);
            var environmentBackdrop = new EnvironmentBackdropLayer { Name = "EnvironmentBackdrop" };
            if (environmentBackdrop.Configure(_geometry, resourcePrefix + "environment-backdrop.json", route.Id,
                    _terrainLayer?.CoverageRadiusMeters ?? 0))
            {
                _environmentBackdropLayer = environmentBackdrop;
                _routeRoot.AddChild(environmentBackdrop);
                environmentBackdrop.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
            }
            // Keep the old-route fallback only when a sampled terrain sidecar is
            // unavailable. A 60 m ribbon at route elevation is a false ground
            // surface on routes that already have real DEM terrain: it can cut
            // across hills, mapped streets, cars, and roadside object bases.
            if (RouteGroundFallbackPolicy.ShouldAddLegacyApron(_terrainLayer is not null))
                _routeRoot.AddChild(ProceduralRoad.BuildRibbon(_geometry, 60, -0.08f,
                    WodraWorldStyle.Grass.Darkened(0.08f)));
            var originElevation = route.Points?.FirstOrDefault()?.ElevationMeters ?? 0;
            RouteSceneData? authoredScene = null;
            var sceneResource = resourcePrefix + "observations.json";
            if (RoutePackageFiles.Exists(assembly, sceneResource, route.Id))
                authoredScene = await Task.Run(() => RouteSceneDataLoader.Load(assembly, sceneResource, route.Id, route.DistanceMeters));
            var buildingResource = resourcePrefix + "buildings.json";
            if (environmentPolicy.SupportsUrbanStreetScenery
                && RoutePackageFiles.Exists(assembly, buildingResource, route.Id))
            {
                buildings = await Task.Run(() => RouteBuildingDataLoader.LoadEmbedded(assembly, buildingResource, route.Id));
#if DEBUG
                _debugBuildings = buildings;
#endif
                if (buildings.Count > 0)
                    groundPlaneY = Math.Min(groundPlaneY,
                        (float)(buildings.Min(item => item.BaseElevationMeters!.Value - originElevation) - VisualRoute.GroundClearanceMeters));
                _buildingLayer = new BuildingLayer { Name = "RouteBuildings" };
                _routeRoot.AddChild(_buildingLayer);
                await _buildingLayer.ConfigureAsync(_geometry, route, buildings, authoredScene?.BuildingStyles,
                    roadCorridor, () => YieldForLoadingFrameAsync(loading, "Building route buildings", cancellationToken));
                _buildingLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
            }
            var landmarkResource = resourcePrefix + "landmarks.json";
            if (environmentPolicy.SupportsUrbanStreetScenery
                && RoutePackageFiles.Exists(assembly, landmarkResource, route.Id))
            {
                var landmarks = await Task.Run(() => RouteLandmarkDataLoader.LoadEmbedded(assembly, landmarkResource, route.Id));
                _landmarkLayer = new LandmarkLayer { Name = "RouteLandmarks" };
                _routeRoot.AddChild(_landmarkLayer);
                _landmarkLayer.Configure(_geometry, route, landmarks, buildings);
                _landmarkLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
            }
            await YieldForLoadingFrameAsync(loading, "Building route vegetation", cancellationToken);
            var vegetationResource = resourcePrefix + "vegetation.json";
            if (RoutePackageFiles.Exists(assembly, vegetationResource, route.Id))
            {
                vegetationData = await Task.Run(() => RouteVegetationDataLoader.LoadEmbedded(assembly, vegetationResource, route.Id));
#if DEBUG
                _debugVegetation = vegetationData;
#endif
                var renderableAreas = vegetationData.Areas.Where(item => item.RenderGround && item.BaseElevationMeters is not null).ToArray();
                if (renderableAreas.Length > 0)
                    groundPlaneY = Math.Min(groundPlaneY,
                        (float)(renderableAreas.Min(item => item.BaseElevationMeters!.Value - originElevation) - VisualRoute.GroundClearanceMeters));
                _vegetationLayer = new VegetationLayer { Name = "RouteVegetation" };
                _routeRoot.AddChild(_vegetationLayer);
                var authoredSceneAssets = authoredScene?.Features
                    .Where(feature => feature.ObjectType == "authored-scene-asset").ToArray() ?? [];
                var authoredSceneCenters = authoredSceneAssets
                    .Select(feature =>
                    {
                        var pose = _geometry.GetPoseAtDistance(feature.RouteChainageMeters);
                        var forward = RouteSceneTransformMath.HorizontalForward(pose.Forward);
                        var position = RouteSceneTransformMath.Position(pose.Position, forward,
                            (float)feature.LateralPositionMeters, (float)feature.ForwardOffsetMeters);
                        return ProceduralRoad.ToGodot(position);
                    }).ToArray() ?? [];
                var authoredSceneDistances = authoredSceneAssets.Select(feature => feature.RouteChainageMeters).ToArray();
                await _vegetationLayer.ConfigureAsync(_geometry, route, vegetationData, terrainRoads,
                    authoredSceneCenters, authoredSceneDistances, roadCorridor,
                    () => YieldForLoadingFrameAsync(loading, "Placing trees and ground cover", cancellationToken),
                    cancellationToken);
                _vegetationLayer.SetGraphicsQuality(GameBootstrap.Settings.GraphicsQuality,
                    _session.CurrentRideState.DistanceMeters);
                _vegetationLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
            }
            var furnitureResource = resourcePrefix + "street-furniture.json";
            if (environmentPolicy.SupportsUrbanStreetScenery
                && RoutePackageFiles.Exists(assembly, furnitureResource, route.Id))
            {
                var furniture = await Task.Run(() => RouteStreetFurnitureDataLoader.LoadEmbedded(assembly, furnitureResource, route.Id));
                _streetFurnitureLayer = new StreetFurnitureLayer { Name = "RouteStreetFurniture" };
                _routeRoot.AddChild(_streetFurnitureLayer);
                _streetFurnitureLayer.Configure(_geometry, route, furniture, roadCorridor);
                _streetFurnitureLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
                _roadMarkingLayer = new RoadMarkingLayer { Name = "RoadMarkings" };
                _routeRoot.AddChild(_roadMarkingLayer);
                _roadMarkingLayer.Configure(_geometry, furniture);
                _roadMarkingLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
            }
            if(environmentPolicy.SupportsAmbientActors && streets is not null)
            {
                try
                {
                    await YieldForLoadingFrameAsync(loading, "Building mapped streets and traffic", cancellationToken);
                    _backgroundStreetLayer=new BackgroundStreetLayer{Name="BackgroundStreets"};
                    _routeRoot.AddChild(_backgroundStreetLayer);
                    await _backgroundStreetLayer.ConfigureAsync(_geometry, streets, routeSpatialIndex,
                        () => YieldForLoadingFrameAsync(loading, "Building mapped street sections", cancellationToken));
                    _backgroundStreetLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
                    _ambientActorManager = new AmbientActorManager { Name = "AmbientActors", RandomSeed = AmbientActorTuning.DefaultSeed };
                    _routeRoot.AddChild(_ambientActorManager);
                    _ambientActorManager.Configure(_geometry, streets, route.Environment);
                }
                catch (Exception ex)
                {
                    if (_backgroundStreetLayer is not null)
                    {
                        _routeRoot.RemoveChild(_backgroundStreetLayer);
                        _backgroundStreetLayer.QueueFree();
                        _backgroundStreetLayer = null;
                    }
                    if (_ambientActorManager is not null)
                    {
                        _routeRoot.RemoveChild(_ambientActorManager);
                        _ambientActorManager.QueueFree();
                        _ambientActorManager = null;
                    }
                    ReportOptionalLayerFailure(route, "background streets and ambient actors", ex);
                }
            }
            if (authoredScene is { Features.Count: > 0 })
            {
                await YieldForLoadingFrameAsync(loading, "Applying authored route scenery", cancellationToken);
                _routeSceneLayer = new RouteSceneLayer { Name = "VideoAuthoredScene" };
                _routeRoot.AddChild(_routeSceneLayer);
                _routeSceneLayer.Configure(_geometry, authoredScene, roadCorridor, terrainData);
                _routeSceneLayer.UpdateForRideDistance(_session.CurrentRideState.DistanceMeters);
                GD.Print($"Video-authored route scene: route={route.Id} observations={_routeSceneLayer.FeaturesRendered} " +
                    $"visible={_routeSceneLayer.VisibleFeatureCount} " +
                    $"assets={_routeSceneLayer.AuthoredAssetFeatures}/{_routeSceneLayer.AuthoredAssetMeshInstances} meshInstances " +
                    $"fences={_routeSceneLayer.TimberFenceFeatures} roadMarkings={_routeSceneLayer.RoadMarkingFeatures} " +
                    $"mappedTreesSuppressed={_vegetationLayer?.TreesSuppressedForAuthoredScene ?? 0}");
            }
        }
        var positions = _geometry.Samples.Select(v => v.Position).ToArray();
        float minX = positions.Min(p => p.X), maxX = positions.Max(p => p.X);
        float minZ = positions.Min(p => p.Z), maxZ = positions.Max(p => p.Z);
        if (_terrainLayer is null)
            _routeRoot.AddChild(new MeshInstance3D
            {
                Name = "Ground",
                Position = new Vector3((minX + maxX) / 2, groundPlaneY, (minZ + maxZ) / 2),
                Mesh = new PlaneMesh { Size = new Vector2(maxX - minX + 400, maxZ - minZ + 400) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.36f, 0.18f), Roughness = 1 }
            });
        await YieldForLoadingFrameAsync(loading, "Applying shared route scenery", cancellationToken);
        if (RouteSceneryLayer.Supports(route))
        {
            _productionSceneryLayer = new RouteSceneryLayer(this, route,
                GameBootstrap.Settings.GraphicsQuality,
                sectionStartMeters: hasRegionalLandscapeProfile ? environmentProfile!.PilotSectionStartMeters : null,
                sectionEndMeters: hasRegionalLandscapeProfile ? environmentProfile!.PilotSectionEndMeters : null,
                vegetationData: vegetationData, useLandscapeField: useLandscapeField,
                biomeProfile: hasRegionalLandscapeProfile ? environmentProfile!.BiomeProfile : null,
                backgroundStreetData: backgroundStreetData, buildingData: buildings);
            await _productionSceneryLayer.ApplyAsync(
                () => YieldForLoadingFrameAsync(loading, "Applying shared route scenery", cancellationToken),
                cancellationToken);
        }
        else RouteSceneryLayer.ApplySharedSurfaceMaterials(_routeRoot,
            GameBootstrap.Settings.GraphicsQuality, route);
        GameLogger.Log("visual_route_loaded", new
        {
            route.Id, route.DistanceMeters, samples = _geometry.Samples.Count,
            closureCorrectionMeters = _geometry.ClosureCorrection.ToString(),
            landmarkCount = _landmarkLayer?.CreatedLandmarkCount ?? 0,
            landmarkSceneNodes = _landmarkLayer?.CreatedNodeCount ?? 0,
            buildingsLoaded = _buildingLayer?.BuildingsLoaded ?? 0,
            buildingTriangles = _buildingLayer?.TriangleCount ?? 0,
            buildingFootprintVertices = _buildingLayer?.FootprintVertexCount ?? 0,
            buildingChunks = _buildingLayer?.ChunkCount ?? 0,
            buildingMeshInstances = _buildingLayer?.MeshInstanceCount ?? 0,
            buildingMeshBuildMilliseconds = _buildingLayer?.BuildMilliseconds ?? 0,
            vegetationAreas = _vegetationLayer?.VegetationAreaCount ?? 0,
            vegetationTrees = _vegetationLayer?.TreesLoaded ?? 0,
            vegetationTreeMultiMeshes = _vegetationLayer?.MultiMeshCount ?? 0,
            vegetationAreaMeshInstances = _vegetationLayer?.AreaMeshInstanceCount ?? 0,
            vegetationAreaTriangles = _vegetationLayer?.AreaTriangleCount ?? 0,
            vegetationSceneNodes = _vegetationLayer?.CreatedSceneNodeCount ?? 0,
             vegetationBuildMilliseconds = _vegetationLayer?.BuildMilliseconds ?? 0,
             streetFurnitureLoaded = _streetFurnitureLayer?.LoadedCount ?? 0,
             streetFurnitureInsideRideRoad = _streetFurnitureLayer?.SourceItemsInsideRideRoad ?? 0,
             streetFurnitureProxiesSuppressed = _streetFurnitureLayer?.PhysicalProxiesSuppressed ?? 0,
             streetFurnitureProxiesRelocatedRoadside = _streetFurnitureLayer?.ProxiesRelocatedRoadside ?? 0,
             streetFurnitureIntentionallyRetainedInRoad = _streetFurnitureLayer?.IntentionallyRetainedInRoad ?? 0,
             streetFurnitureMultiMeshes = _streetFurnitureLayer?.MultiMeshCount ?? 0,
             streetFurnitureSceneNodes = _streetFurnitureLayer?.SceneNodeCount ?? 0,
             streetFurnitureBuildMilliseconds = _streetFurnitureLayer?.BuildMilliseconds ?? 0,
             roadMarkingsLoaded = _roadMarkingLayer?.LoadedMarkingCount ?? 0,
             roadMarkingTriangles = _roadMarkingLayer?.MarkingTriangleCount ?? 0,
             roadMarkingMeshInstances = _roadMarkingLayer?.MeshInstanceCount ?? 0,
             nearbyCrossings = _roadMarkingLayer?.NearbyCrossingCount ?? 0,
             backgroundStreetsLoaded = _backgroundStreetLayer?.LoadedStreetCount ?? 0,
             visibleStreetChunks = _backgroundStreetLayer?.VisibleChunkCount ?? 0,
             backgroundStreetMeshes = _backgroundStreetLayer?.MeshChunkCount ?? 0,
             backgroundStreetTriangles = _backgroundStreetLayer?.TriangleCount ?? 0,
             backgroundStreetRouteConnections = junctionOpenings.Count,
             backgroundStreetBuildMilliseconds = _backgroundStreetLayer?.BuildMilliseconds ?? 0,
             terrainChunksLoaded = _terrainLayer?.TerrainChunksLoaded ?? 0,
             visibleTerrainChunks = _terrainLayer?.VisibleTerrainChunks ?? 0,
             terrainSpacingMeters = _terrainLayer?.TerrainSpacingMeters ?? 0,
             nearTerrainChunks = _terrainLayer?.NearTerrainChunks ?? 0,
             farTerrainChunks = _terrainLayer?.FarTerrainChunks ?? 0,
             visibleNearTerrainChunks = _terrainLayer?.VisibleNearTerrainChunks ?? 0,
             visibleFarTerrainChunks = _terrainLayer?.VisibleFarTerrainChunks ?? 0,
             farTerrainSpacingMeters = _terrainLayer?.FarTerrainSpacingMeters ?? 0,
             terrainTriangles = _terrainLayer?.TerrainTriangleCount ?? 0,
            terrainRoadClearanceAdjustedVertices = _terrainLayer?.RoadClearanceAdjustedVertices ?? 0,
            terrainBuildMilliseconds = _terrainLayer?.BuildMilliseconds ?? 0,
            cyclistNodes = _rider.ApproximateNodeCount,
            cyclistApproximateTriangles = _rider.ApproximateTriangleCount,
            aiRiders = _riderVisuals.Count - 1,
            aiCyclistNodesPerRider = _riderVisuals.Values.FirstOrDefault(visual => !ReferenceEquals(visual, _rider))?.ApproximateNodeCount ?? 0,
            aiCyclistTotalNodes = _riderVisuals.Where(pair => pair.Key != "player").Sum(pair => pair.Value.ApproximateNodeCount),
            aiCyclistApproximateTriangles = _riderVisuals.Where(pair => pair.Key != "player").Sum(pair => pair.Value.ApproximateTriangleCount)
        });
        _loadedRoute = route;
        if (GameFeaturesPreference.Enabled) EnsureCollectibleLayer();
    }

    private void CleanupFailedRouteLoad()
    {
        if (_collectibleLayer is not null) { _collectibleLayer.QueueFree(); _collectibleLayer = null; }
        if (_remoteVisualRoot is not null)
        {
            RemoveChild(_remoteVisualRoot);
            _remoteVisualRoot.QueueFree();
            _remoteVisualRoot = null;
        }
        _remoteVisuals.Clear();
        _remoteNameLabels.Clear();
        _remotePresentationLateralOffsets.Clear();
        if (_routeRoot is not null)
        {
            RemoveChild(_routeRoot);
            _routeRoot.QueueFree();
            _routeRoot = null;
        }
        if (_aiVisualRoot is not null)
        {
            RemoveChild(_aiVisualRoot);
            _aiVisualRoot.QueueFree();
            _aiVisualRoot = null;
        }
        _geometry = null;
        _loadedRoute = null;
        _riderStateSource = null;
        _aiPopulation = null;
        ClearPacer();
        _riderVisuals.Clear();
        _landmarkLayer = null;
        _buildingLayer = null;
        _vegetationLayer = null;
        _streetFurnitureLayer = null;
        _roadMarkingLayer = null;
        _backgroundStreetLayer = null;
        _ambientActorManager = null;
        _terrainLayer = null;
        _environmentBackdropLayer = null;
        _routeSceneLayer = null;
    }

    private void ResetWorldPresentation()
    {
        if (_baseEnvironment is not null && GetChildren().OfType<WorldEnvironment>().FirstOrDefault() is { } environment)
            environment.Environment = _baseEnvironment.Duplicate(true) as Godot.Environment;
        if (GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun)
        {
            sun.RotationDegrees = new Vector3(-31, -42, 0);
            sun.LightColor = WodraWorldStyle.Sunlight;
            sun.LightEnergy = WodraWorldStyle.SunEnergy;
            sun.ShadowEnabled = true;
            sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal;
            sun.DirectionalShadowMaxDistance = GameBootstrap.Settings.GraphicsQuality switch
            {
                "low" => 42, "high" => 176, _ => 112
            };
            // The Compatibility renderer cannot recover contact detail with SSAO;
            // keep directional shadows readable without crushing forest floors.
            sun.ShadowOpacity = 0.52f;
            sun.ShadowBlur = 1.0f;
        }
    }

    private void ClearPacer()
    {
        foreach (var item in _pacerVisuals)
        {
            _riderVisuals.Remove($"ai-pacer-{item.Key}");
            item.Value.QueueFree();
        }
        _pacers.Clear();
        _pacerVisuals.Clear();
        _pacerMarkers.Clear();
        _pacerController = null;
        _pacerVisual = null;
        _pacerMarker = null;
        _hudController?.SetPacerStatus(null);
    }

    private void CreatePacers(PacerEffortPreset selected)
    {
        if (_aiVisualRoot is null) return;
        foreach (var preset in PacerEffortPresets.All)
            AddPacer(preset);
        SelectPacer(selected);
    }

    private async Task CreatePacersDuringRouteLoadAsync(PacerEffortPreset selected,
        RouteLoadingScreenController? loading, CancellationToken cancellationToken)
    {
        if (_aiVisualRoot is null) return;
        foreach (var preset in PacerEffortPresets.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddPacer(preset);
            await YieldForLoadingFrameAsync(loading, "Adding pacer riders", cancellationToken);
        }
        SelectPacer(selected);
    }

    private void AddPacer(PacerEffortPreset preset)
    {
        if (_aiVisualRoot is null) return;
        var controller = new PacerRiderController(preset);
        var visual = new CyclistVisual { Name = $"OfflinePacer_{preset.Id}" };
        visual.Build(4 + _pacers.Count, CyclistVisualStyle.Legacy);
        var material = new StandardMaterial3D
        {
            AlbedoTexture = GD.Load<Texture2D>(PacerEffortPreset.CatTexturePath(preset.Id)),
            AlbedoColor = PacerMarkerColor(preset.Id),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var marker = new MeshInstance3D
        {
            Name = "PacerCatMarker", Mesh = new QuadMesh { Size = new Vector2(.6f, .6f) },
            MaterialOverride = material, Position = new Vector3(0, 2.25f, 0),
            VisibilityRangeEnd = 150, VisibilityRangeEndMargin = 20
        };
        visual.AddChild(marker);
        _aiVisualRoot.AddChild(visual);
        _pacers.Add(preset.Id, controller);
        _pacerVisuals.Add(preset.Id, visual);
        _pacerMarkers.Add(preset.Id, marker);
        _riderVisuals[controller.RiderId] = visual;
    }

    private void SelectPacer(PacerEffortPreset selected)
    {
        _pacerController = _pacers[selected.Id];
        _pacerVisual = _pacerVisuals[selected.Id];
        _pacerMarker = _pacerMarkers[selected.Id];
        RefreshPacerMarkerEmphasis();
    }

    private void RefreshPacerMarkerEmphasis()
    {
        foreach (var item in _pacerMarkers)
        {
            var selected = item.Key == _pacerController?.Preset.Id;
            if (item.Value.Mesh is QuadMesh quad)
                quad.Size = selected ? new Vector2(.78f, .78f) : new Vector2(.6f, .6f);
            if (item.Value.MaterialOverride is StandardMaterial3D material)
            {
                material.EmissionEnabled = selected;
                material.Emission = selected ? PacerMarkerColor(item.Key) * .35f : Colors.Black;
            }
        }
    }

    private void ReportOptionalLayerFailure(RouteDefinition route, string layer, Exception exception)
    {
        var message = $"Optional {layer} could not be built for {route.Name} ({route.Id}); the route road and rider remain available. Details: {exception.Message}";
        GD.PushWarning($"[WorldLoad] {message}");
        GameLogger.Log("visual_route_optional_layer_failed", new
        {
            routeId = route.Id,
            layer,
            exception = exception.ToString()
        });
        _hudController?.SetStatus(message);
    }
}

