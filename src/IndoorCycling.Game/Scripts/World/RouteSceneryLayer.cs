using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

/// <summary>Production RideScreen scenery for validated route integrations. All instances are decorative children of the loaded route.</summary>
public sealed class RouteSceneryLayer
{
    private enum SceneryProfile { Road, GravelTrail, MountainBike }
    private enum GroundSurfaceProfile { Default, Asphalt, Trail }
    private sealed record LandCoverMask(VegetationCoverType Cover, NVector2[] Ring, NVector2 Min, NVector2 Max,
        double AreaSquareMeters, long OsmId, float EdgeFeatherMeters);
    private sealed record LandscapeBiomeMapRequest(int Resolution, float MinX, float MaxX, float MinZ, float MaxZ,
        IReadOnlyList<LandCoverMask> Masks, bool UseWoodlandDefault, bool UseDrylandDefault,
        ulong DefaultSeed, string BiomeProfile, SceneryProfile Profile,
        BackgroundStreetGeometry.RouteSegmentSpatialIndex RouteIndex, float RideableHalfWidth,
        string RouteId, double SectionStart, double SectionEnd);
    private sealed record LandscapeBiomeMapPixels(byte[] Data, int ForestPixels, int DrylandPixels,
        int ProceduralWoodlandPixels, int DrylandLowMaskPixels, int DrylandMidMaskPixels,
        int DrylandHighMaskPixels);
    private readonly record struct LandCoverSample(VegetationCoverType Cover,
        float WoodlandInfluence, float DrylandInfluence);

    private const string Assets = "res://Assets/World/VisualStudy/";
    // LOD visibility is evaluated once per MultiMesh origin, not per instance.
    // Bound the distance error so plants close to the rider do not all switch
    // to their far silhouette when the rest of a large spatial tile is distant.
    // The Compatibility renderer keeps the three shared LOD meshes instanced
    // within each cell; the medium cell is deliberately smaller after visual
    // review exposed a sparse near field at 128 m.
    private float LandscapeBatchTileSizeMeters => _quality switch
    {
        "high" => 32f,
        "low" => 96f,
        _ => 64f
    };
    private const double ChunkLengthMeters = 200;
    private static readonly Dictionary<string, ShaderMaterial> GroundMaterials = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, ShaderMaterial> TerrainGroundMaterials = new(StringComparer.Ordinal);
    private readonly Random _random;
    private readonly Dictionary<(string Kind, int Chunk), List<Transform3D>> _instances = new();
    private readonly Dictionary<(int X, int Z), int> _landscapeBatchIds = new();
    private readonly RideWorldView _world;
    private readonly string _routeId;
    private readonly RouteDefinition _routeDefinition;
    private readonly VisualRoute _route;
    private readonly BackgroundStreetGeometry.RouteSegmentSpatialIndex _index;
    private readonly Node3D _root;
    private readonly RouteVegetationData? _vegetationData;
    private readonly RouteBackgroundStreetData? _backgroundStreetData;
    private readonly IReadOnlyList<RouteBuildingData>? _buildingData;
    private readonly RoadCorridorGeometry? _rideableCorridor;
    private readonly bool _useLandscapeField;
    private readonly string _biomeProfile;
    private VegetationTerrainSampler? _terrainSampler;
    private readonly SceneryProfile _profile;
    private readonly double _start;
    private readonly double _end;
    private string _quality = "medium";
    private float _nearDensityShare = .625f;
    private float _mediumDensityShare = .625f;
    private float _farDensityShare = .625f;
    private float _nearDistance = 72f;
    private float _mediumDistance = 144f;
    private float _farDistance = 224f;
    private float _shadowDistance = 68f;
    private readonly List<MultiMeshInstance3D> _nearBatches = [];
    private readonly List<MultiMeshInstance3D> _mediumBatches = [];
    private readonly List<MultiMeshInstance3D> _distantBatches = [];
    private ImageTexture? _landscapeBiomeMap;
    private Vector4 _landscapeBiomeBounds;
    private bool _sceneApplyCompleted;

    public RouteSceneryLayer(RideWorldView world, RouteDefinition route, string quality,
        double? sectionStartMeters = null, double? sectionEndMeters = null, RouteVegetationData? vegetationData = null,
        bool useLandscapeField = false, string? biomeProfile = null,
        RouteBackgroundStreetData? backgroundStreetData = null,
        IReadOnlyList<RouteBuildingData>? buildingData = null)
    {
        _profile = (route.Environment, route.Discipline) switch
        {
            (RouteEnvironment.Road, RouteDiscipline.Road) => SceneryProfile.Road,
            (RouteEnvironment.Trail, RouteDiscipline.Gravel) => SceneryProfile.GravelTrail,
            (RouteEnvironment.MountainBike, RouteDiscipline.MountainBike) => SceneryProfile.MountainBike,
            _ => throw new ArgumentException($"No route scenery profile for {route.Environment}/{route.Discipline}.", nameof(route))
        };
        _routeId = route.Id;
        _routeDefinition = route;
        _world = world;
        _route = world.RouteGeometry!;
        _vegetationData = vegetationData;
        _backgroundStreetData = backgroundStreetData;
        _buildingData = buildingData;
        _useLandscapeField = useLandscapeField;
        _biomeProfile = biomeProfile?.Trim().ToLowerInvariant() ?? "";
        _rideableCorridor = VegetationEnvironmentClassifier.CreateRideableCorridor(_route, route);
        _random = new Random(unchecked(187 + StableHash(route.Id)));
        _start = Math.Clamp(sectionStartMeters ?? 0, 0, _route.LengthMeters);
        _end = Math.Clamp(sectionEndMeters ?? _route.LengthMeters, _start, _route.LengthMeters);
        if (_end <= _start) throw new ArgumentOutOfRangeException(nameof(sectionEndMeters), "Scenery section must have positive length.");
        _index = new(_route.Samples);
        _root = world.GetNode<Node3D>("RouteGeometry");
        SetQuality(quality);
    }

    public static bool Supports(RouteDefinition route) => (route.Environment, route.Discipline) switch
    {
        (RouteEnvironment.Road, RouteDiscipline.Road) => true,
        (RouteEnvironment.Trail, RouteDiscipline.Gravel) => true,
        (RouteEnvironment.MountainBike, RouteDiscipline.MountainBike) => true,
        _ => false
    };

    public static string NormalizeQuality(string? quality) => quality?.Trim().ToLowerInvariant() switch
    {
        "low" => "low", "high" => "high", _ => "medium"
    };

    public void SetQuality(string? quality)
    {
        _quality = NormalizeQuality(quality);
        (_nearDensityShare, _mediumDensityShare, _farDensityShare,
            _nearDistance, _mediumDistance, _farDistance, _shadowDistance) = _quality switch
        {
            // Keep a broad field footprint at every quality. Medium woodland
            // changes to the opaque far tier sooner so the canopy remains full
            // without submitting thousands of detailed fern and leaf triangles.
            // Non-pilot scenery retains its existing budget.
            // Keep close ground cover at Low, but reduce the medium/far field
            // footprint enough for integrated GPUs to sustain the 30 FPS path.
            "low" when _useLandscapeField => (.30f, .18f, .08f, 8f, 22f, 130f, 4f),
            "low" => (.46f, .46f, .46f, 42f, 90f, 180f, 38f),
            "high" when _useLandscapeField => (1f, 1f, 1f, 128f, 320f,
                _biomeProfile == "woodland" ? 760f : 640f, 176f),
            "high" => (1f, 1f, 1f, 128f, 320f, 520f, 176f),
            // The field uses distance-tiered meshes and short spatial batches.
            // Keep the highest density close to the rider, then shed instances
            // and switch to the opaque far silhouettes sooner so the P620 can
            // hold 60 FPS while the terrain relief carries the horizon.
            // High adds the vegetation shadow pass where the GPU budget allows.
            "medium" when _useLandscapeField && _biomeProfile == "dryland" =>
                (.94f, .70f, .52f, 14f, 42f, 320f, 24f),
            "medium" when _useLandscapeField => (.90f, .68f, .50f, 16f, 44f, 280f, 20f),
            _ => (.88f, .88f, .88f, 58f, 150f, 300f, 64f)
        };
        foreach (var batch in _nearBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _nearDensityShare);
            batch.VisibilityRangeEnd = _nearDistance;
            var batchName = batch.Name.ToString();
            var castsTreeShadow = batchName.Contains("_pine_", StringComparison.Ordinal) ||
                batchName.Contains("_conifer", StringComparison.Ordinal) ||
                batchName.Contains("_cabbage_", StringComparison.Ordinal) ||
                batchName.Contains("_canopy_", StringComparison.Ordinal) ||
                batchName.Contains("_broadleaf_", StringComparison.Ordinal) ||
                batchName.Contains("_poplar_", StringComparison.Ordinal);
            var castsNearUnderstoryShadow = _useLandscapeField && _quality == "high"
                && ((_biomeProfile == "woodland"
                        && (batchName.Contains("_fern", StringComparison.Ordinal)
                            || batchName.Contains("_shrub", StringComparison.Ordinal)))
                    || (_biomeProfile == "dryland"
                        && batchName.Contains("_field-bush", StringComparison.Ordinal)));
            // The Compatibility renderer's medium tree-shadow pass causes
            // severe GPU spikes on the P620 even with a short cascade. Keep it
            // on High only; the baked canopy contact map supplies Low/Medium.
            batch.CastShadow = (castsTreeShadow || castsNearUnderstoryShadow)
                && _quality != "low"
                && (!_useLandscapeField || _quality == "high")
                ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        }
        foreach (var batch in _mediumBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _mediumDensityShare);
            batch.VisibilityRangeBegin = Math.Max(0, _nearDistance - 12);
            batch.VisibilityRangeEnd = _mediumDistance;
        }
        foreach (var batch in _distantBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _farDensityShare);
            batch.VisibilityRangeBegin = Math.Max(0, _mediumDistance - 16);
            batch.VisibilityRangeEnd = _farDistance;
        }
        if (_world.IsInsideTree() && _world.GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun)
        {
            if (_useLandscapeField)
                sun.DirectionalShadowMode = _quality == "high"
                    ? DirectionalLight3D.ShadowMode.Parallel2Splits
                    : DirectionalLight3D.ShadowMode.Orthogonal;
            sun.DirectionalShadowMaxDistance = _shadowDistance;
        }
        if (_sceneApplyCompleted && _root.IsInsideTree()) ApplySharedSurfaceMaterials(_root, _quality, _routeDefinition,
            _landscapeBiomeMap, _landscapeBiomeBounds);
    }

    private static int StableHash(string value)
    {
        unchecked
        {
            int hash = 23;
            foreach (var character in value) hash = hash * 31 + character;
            return hash;
        }
    }

    public static void ApplySharedSurfaceMaterials(Node3D root, string? quality, RouteDefinition? route = null,
        ImageTexture? biomeMap = null, Vector4 biomeBounds = default)
    {
        var normalized = NormalizeQuality(quality);
        var preservePilotTrailShader = root.GetNodeOrNull<EnvironmentBackdropLayer>("EnvironmentBackdrop")
            is { BiomeProfile: "woodland" or "dryland" };
        float texelMetres = normalized == "high" ? 3f : normalized == "low" ? 5f : 4f;
        foreach (var item in root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            var name = item.Name.ToString();
            if (name is "RoadRibbon" or "SharpJoinRoadFill" || item.GetParent() is BackgroundStreetLayer)
                item.MaterialOverride = SharedGround("asphalt_04", texelMetres, "727982", .87f,
                    GroundSurfaceProfile.Asphalt, normalized);
            else if (name is "GravelTrailSurface" or "MountainBikeSingletrackSurface" or "TrailShoulderBed")
            {
                // Pilot ribbons keep their feathered, textured shader. Replacing
                // it with the shared opaque material erased the actual fade and
                // left a crisp strip on the otherwise continuous ground.
                if (preservePilotTrailShader
                    && item.MaterialOverride is ShaderMaterial trailMaterial
                    && trailMaterial.Shader?.ResourcePath
                        == "res://Assets/World/VisualStudy/trail_surface.gdshader")
                {
                    trailMaterial.SetShaderParameter("edge_feather", normalized == "low" ? .42f : .52f);
                    continue;
                }
                var dryland = route is { Environment: RouteEnvironment.Trail, Discipline: RouteDiscipline.Gravel };
                var forest = route is { Environment: RouteEnvironment.MountainBike };
                var shoulderBed = name == "TrailShoulderBed";
                var trailTile = dryland && biomeMap is not null ? "aerial_grass_rock" : "forest_ground_04";
                item.MaterialOverride = SharedGround(trailTile, texelMetres,
                    shoulderBed ? "a99a78" : dryland
                        ? biomeMap is not null ? "a18d6c" : "b4a27c"
                        : forest ? biomeMap is not null ? "8e8166" : "aa9b7d" : "c9bda2",
                    shoulderBed ? .55f : dryland ? biomeMap is not null ? .54f : .61f
                        : forest ? biomeMap is not null ? .60f : .72f : .74f,
                    GroundSurfaceProfile.Trail, normalized, dryland, forest, biomeMap is not null);
            }
            else if (item.GetParent() is TerrainLayer)
                item.MaterialOverride = TerrainGround(normalized, route, biomeMap, biomeBounds);
        }
    }

    private static ShaderMaterial SharedGround(string tile, float scale, string tint, float strength,
        GroundSurfaceProfile profile, string quality, bool dryland = false, bool forest = false,
        bool environmentalStudy = false)
    {
        var key = $"{tile}:{scale:F1}:{tint}:{strength:F2}:{profile}:{quality}:{dryland}:{forest}:{environmentalStudy}";
        if (!GroundMaterials.TryGetValue(key, out var material))
        {
            GroundMaterials[key] = material = Ground(tile, scale, tint, strength);
            material.SetShaderParameter("surface_profile", (int)profile);
            material.SetShaderParameter("use_surface_detail_maps", quality != "low");
            if (profile == GroundSurfaceProfile.Trail)
            {
                material.SetShaderParameter("terrain_edge_map", GD.Load<Texture2D>(Assets + "aerial_grass_rock-color.jpg"));
                material.SetShaderParameter("terrain_edge_metres", quality == "high" ? 14f : quality == "low" ? 22f : 18f);
                material.SetShaderParameter("terrain_edge_tint", dryland
                    ? environmentalStudy ? new Color(.58f, .55f, .44f) : new Color(.86f, .82f, .68f)
                    : forest ? environmentalStudy ? new Color(.55f, .58f, .48f) : new Color(.80f, .83f, .73f)
                    : environmentalStudy ? new Color(.74f, .75f, .67f) : new Color(.84f, .85f, .77f));
                material.SetShaderParameter("terrain_edge_base", environmentalStudy
                    ? dryland ? new Color(.52f, .47f, .35f) : forest ? new Color(.43f, .40f, .31f) : new Color(.44f, .42f, .33f)
                    : dryland ? new Color(.32f, .27f, .15f) : forest ? new Color(.32f, .30f, .23f) : new Color(.35f, .33f, .25f));
                material.SetShaderParameter("terrain_edge_texture_mix", environmentalStudy
                    ? .12f
                    : dryland ? .08f : forest ? .10f : .12f);
                material.SetShaderParameter("edge_blend_strength", environmentalStudy
                    // The pilot uses a warmer, broader transition but keeps the
                    // local terrain palette dominant, avoiding a pale border.
                    ? quality == "low" ? .54f : .70f
                    : quality == "low" ? .66f : .78f);
                // ground.gdshader measures this in normalized U distance across
                // the ribbon, not metres. Keep the study fade local to the edge.
                material.SetShaderParameter("edge_transition_width", environmentalStudy ? .96f : .72f);
            }
        }
        return material;
    }

    public void Apply() => ApplyAsync().GetAwaiter().GetResult();

    /// <summary>Builds expensive data-only landscape fields away from the main thread, then applies Godot resources on it.</summary>
    public async Task ApplyAsync(Func<Task>? yieldBetweenBatches = null,
        CancellationToken cancellationToken = default)
    {
        if (_useLandscapeField)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (yieldBetweenBatches is null)
                _landscapeBiomeMap = BuildLandscapeBiomeMap(out _landscapeBiomeBounds);
            else
            {
                var builtMap = await BuildLandscapeBiomeMapAsync(cancellationToken);
                _landscapeBiomeMap = builtMap.Texture;
                _landscapeBiomeBounds = builtMap.Bounds;
            }
        }
        if (_useLandscapeField)
            WodraWorldStyle.ApplyEnvironmentalProfile(_world, _biomeProfile);
        // ApplyEnvironmentalProfile defines the common sun and shadow shape;
        // reapply this profile's short shadow distance afterwards so Medium
        // near-tree shadows cannot expand to the global fallback range.
        if (_useLandscapeField && _world.GetNodeOrNull<DirectionalLight3D>("Sun") is { } pilotSun)
            pilotSun.DirectionalShadowMaxDistance = _shadowDistance;
        _terrainSampler = _root.GetNodeOrNull<VegetationLayer>("RouteVegetation")?.TerrainSampler;
        if (_terrainSampler is null)
        {
            _terrainSampler = new VegetationTerrainSampler(_root, initialize: false);
            await _terrainSampler.InitializeAsync(yieldBetweenBatches, cancellationToken);
        }
        ApplySharedSurfaceMaterials(_root, _quality, _routeDefinition,
            _landscapeBiomeMap, _landscapeBiomeBounds);
        var asphalt = Ground("asphalt_04", 4f, "727982", .87f);
        var isMountainBike = _profile == SceneryProfile.MountainBike;
        var verge = Ground("aerial_grass_rock", 3.8f, isMountainBike ? "b3b995" : "bfcc9a", .87f);
        var concrete = Ground("asphalt_04", 1.8f, "e8e6d9", .38f);
        var windowGlass = new ShaderMaterial { Shader = GD.Load<Shader>(Assets + "joinery.gdshader") };
        windowGlass.SetShaderParameter("part", 2);
        var processedMeshes = 0;
        foreach (var item in _root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parent = item.GetParent();
            if (parent is TerrainLayer)
                item.MaterialOverride = TerrainGround(_quality, _routeDefinition,
                    _landscapeBiomeMap, _landscapeBiomeBounds);
            else if (parent is VegetationLayer)
                item.MaterialOverride = verge;
            else if (parent is BackgroundStreetLayer || item.Name == "RoadRibbon" || item.Name == "SharpJoinRoadFill")
                item.MaterialOverride = asphalt;
            else if (parent.Name == "KerbsAndFootpaths")
            {
                if (item.MaterialOverride is StandardMaterial3D original && Mathf.IsEqualApprox(original.AlbedoColor.R, .47f))
                    DressFootpath(item, concrete, verge);
                else item.MaterialOverride = concrete;
            }
            else if (item.Name == "TrailShoulderBed")
            {
                // The terrain corridor already supplies the surrounding ground. Drawing the
                // ribbon laid above it makes a narrow painted strip beside every trail profile.
                item.Visible = false;
            }
            else if (parent is BuildingLayer)
                DressBuilding(item, windowGlass);
            if (yieldBetweenBatches is not null && (++processedMeshes & 31) == 0)
                await yieldBetweenBatches();
        }
        if (_profile is SceneryProfile.GravelTrail or SceneryProfile.MountainBike)
        {
            if (_useLandscapeField)
            {
                await PlantLandscapeFieldAsync(yieldBetweenBatches, cancellationToken);
                _root.GetNodeOrNull<VegetationLayer>("RouteVegetation")?
                    .UseLandscapeFieldForPilotSection(_start, _end);
            }
            else PlantTrail();
        }
        else
        {
            var streets = _backgroundStreetData;
            if (streets is null && yieldBetweenBatches is not null)
                streets = await Task.Run(() => RouteBackgroundStreetDataLoader.TryLoadEmbedded(
                    typeof(RouteCatalog).Assembly, $"Wodra.GameData.Routes.{_routeId}.streets.json", _routeId),
                    cancellationToken);
            else if (streets is null)
                streets = RouteBackgroundStreetDataLoader.TryLoadEmbedded(typeof(RouteCatalog).Assembly,
                    $"Wodra.GameData.Routes.{_routeId}.streets.json", _routeId);
            var corridor = new RoadCorridorGeometry(_route, ProceduralRoad.WidthMeters, 3, .5f);
            if (streets is not null)
                corridor.AddBackgroundRoads(BackgroundStreetGeometry.BuildTerrainCorridors(_route, streets, _index));
            await DressGardenFeaturesAsync(verge, corridor, yieldBetweenBatches, cancellationToken);
            var buildings = _buildingData;
            var buildingResource = $"Wodra.GameData.Routes.{_routeId}.buildings.json";
            if (buildings is null && RoutePackageFiles.Exists(typeof(RouteCatalog).Assembly, buildingResource, _routeId))
                buildings = yieldBetweenBatches is null
                    ? RouteBuildingDataLoader.LoadEmbedded(typeof(RouteCatalog).Assembly, buildingResource, _routeId)
                    : await Task.Run(() => RouteBuildingDataLoader.LoadEmbedded(
                        typeof(RouteCatalog).Assembly, buildingResource, _routeId), cancellationToken);
            if (buildings is { Count: > 0 })
                await PlantStreetFrontagesAsync(corridor, buildings, yieldBetweenBatches, cancellationToken);
        }
        var sceneryBatchesBeforeApply = _root.GetChildren().OfType<MultiMeshInstance3D>()
            .Count(item => item.Name.ToString().StartsWith("Scenery_", StringComparison.Ordinal));
        if (_useLandscapeField)
        {
            var kindCounts = string.Join(",", _instances
                .GroupBy(pair => pair.Key.Kind.Split('#', 2)[0], StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => $"{group.Key}:{group.Sum(pair => pair.Value.Count)}"));
            GD.Print($"[LandscapeFieldKinds] route={_routeId} batchesByKind={kindCounts}");
        }
        GD.Print($"[RouteSceneryApply] route={_routeId} field={_useLandscapeField} " +
            $"typedBatches={_instances.Count} queuedInstances={_instances.Values.Sum(items => items.Count)} " +
            $"existingSceneryBatches={sceneryBatchesBeforeApply}");
        foreach (var ((kind, chunk), transforms) in _instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Visibility ranges are evaluated at the MultiMesh origin, so a
            // route-chainage bucket makes plants hundreds of metres across a
            // hillside share one incorrect LOD. Pilot field batches use world
            // tiles and their root centroid; legacy scenery stays route-chunked.
            Vector3 chunkOrigin;
            if (_useLandscapeField && IsFoliage(kind)
                && transforms.Count > 0)
                chunkOrigin = transforms.Aggregate(Vector3.Zero,
                    static (sum, transform) => sum + transform.Origin) / transforms.Count;
            else
            {
                var chunkDistance = Math.Min(_route.LengthMeters,
                    chunk * ChunkLengthMeters + ChunkLengthMeters * .5);
                chunkOrigin = ProceduralRoad.ToGodot(_route.GetPoseAtDistance(chunkDistance).Position);
            }
            var orderedTransforms = transforms.Select((transform, ordinal) =>
                (transform, ordinal, seed: VegetationAreaTreeGenerator.StableSeed(_routeId, kind,
                    chunk * 100_000L + ordinal, "route-layout")))
                .OrderBy(item => item.seed).ToArray();
            var localTransforms = orderedTransforms.Select(item => item.transform).Select(transform =>
            {
                transform.Origin -= chunkOrigin;
                return transform;
            }).ToArray();
            var variantMarker = kind.LastIndexOf('#');
            var plantVariant = variantMarker > 0 && int.TryParse(kind[(variantMarker + 1)..], out var parsedVariant)
                ? parsedVariant : 0;
            var studyRock = _useLandscapeField && kind.StartsWith("rock", StringComparison.Ordinal);
            var mesh = studyRock
                ? VegetationMeshLibrary.GetEnvironmentalStudyRock(VegetationDetailTier.Near, plantVariant)
                : kind switch
                {
                    "rock" => VegetationMeshLibrary.Get("rock", VegetationDetailTier.Near),
                    "paling" => new BoxMesh { Material = Roadside(new Color("a99b83"), true) },
                    "post" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("605b55") } },
                    "letterbox" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("546464"), Roughness = .55f } },
                    "trim" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("d1d1be") } },
                    "awning" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("5e6b66") } },
                    _ => FoliageMesh(kind, VegetationDetailTier.Near)
                };
            var foliage = IsFoliage(kind);
            // Field placement appends a deterministic plant-variant suffix
            // (for example "broadleaf#3"). Classify the base species before
            // choosing the tiered tree path; checking the full key silently
            // sent study broadleaf/conifer instances through the legacy
            // imported near mesh and generic medium/far LODs.
            var baseKind = kind.Split('#', 2)[0];
            var nearTreeKind = baseKind switch
            {
                "pine" or "conifer" => "conifer",
                "broadleaf" or "canopy" => "broadleaf",
                "cabbage" => "cabbage",
                _ => null
            };
            if (nearTreeKind is not null)
            {
                // All pilot tree species use the same opaque WODRA mesh family
                // and distance tiers. This keeps the canopy style consistent and
                // avoids alpha cutout overdraw on the Compatibility renderer.
                foreach (var variant in Enumerable.Range(0, localTransforms.Length)
                             .GroupBy(index => TreeVariantIndex(nearTreeKind,
                                 orderedTransforms[index].seed)).OrderBy(group => group.Key))
                {
                    var nearMesh = TreeMesh(nearTreeKind, VegetationDetailTier.Near, variant.Key);
                    var sourceSize = nearMesh.GetAabb().Size;
                    var treeBatch = new MultiMesh
                    {
                        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                        Mesh = nearMesh,
                        UseColors = true,
                        InstanceCount = variant.Count()
                    };
                    var variantTransforms = variant.Select(index => localTransforms[index]).ToArray();
                    var instance = 0;
                    foreach (var index in variant)
                    {
                        var transform = localTransforms[index];
                        var targetScale = new Vector3(transform.Basis.X.Length(),
                            transform.Basis.Y.Length(), transform.Basis.Z.Length());
                        var normalizedScale = new Vector3(
                            targetScale.X / Math.Max(.01f, sourceSize.X),
                            targetScale.Y / Math.Max(.01f, sourceSize.Y),
                            targetScale.Z / Math.Max(.01f, sourceSize.Z));
                        treeBatch.SetInstanceTransform(instance, new Transform3D(
                            transform.Basis.Orthonormalized().ScaledLocal(normalizedScale), transform.Origin));
                        treeBatch.SetInstanceColor(instance, WodraWorldStyle.CompatibilityVertexColor(
                            TreeInstanceColor(nearTreeKind, orderedTransforms[index].seed)));
                        instance++;
                        if (yieldBetweenBatches is not null && (instance & 255) == 0)
                            await yieldBetweenBatches();
                    }
                    treeBatch.CustomAabb = CalculateInstanceBounds(nearMesh, variantTransforms);
                    var near = new MultiMeshInstance3D
                    {
                        Name = $"Scenery_{chunk:D3}_{kind}_Near{variant.Key + 1}",
                        Position = chunkOrigin,
                        Multimesh = treeBatch,
                        VisibilityRangeEnd = _nearDistance,
                        VisibilityRangeEndMargin = 10,
                        VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                    CastShadow = _quality != "low"
                            ? GeometryInstance3D.ShadowCastingSetting.On
                            : GeometryInstance3D.ShadowCastingSetting.Off
                    };
                    _root.AddChild(near);
                    _nearBatches.Add(near);
                }
            }
            else
            {
                var batch = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh,
                    UseColors = foliage && !VegetationMeshLibrary.UsesImportedNearAsset(kind),
                    InstanceCount = localTransforms.Length
                };
                for (int i = 0; i < localTransforms.Length; i++)
                {
                    batch.SetInstanceTransform(i, localTransforms[i]);
                    if (foliage && !VegetationMeshLibrary.UsesImportedNearAsset(kind))
                        batch.SetInstanceColor(i, WodraWorldStyle.CompatibilityVertexColor(
                            FoliageInstanceColor(kind, orderedTransforms[i].seed)));
                }
                batch.CustomAabb = CalculateInstanceBounds(mesh, localTransforms);
                var near = new MultiMeshInstance3D
                {
                    Name = $"Scenery_{chunk:D3}_{kind}_Near", Position = chunkOrigin, Multimesh = batch,
                    VisibilityRangeEnd = _nearDistance, VisibilityRangeEndMargin = 10,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                        CastShadow = (kind is "pine" or "conifer" or "canopy" or "broadleaf" or "cabbage")
                        && _quality != "low"
                        ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
                };
                _root.AddChild(near);
                _nearBatches.Add(near);
            }
            if (nearTreeKind is not null)
            {
                foreach (var variant in Enumerable.Range(0, localTransforms.Length)
                             .GroupBy(index => TreeVariantIndex(nearTreeKind,
                                 orderedTransforms[index].seed)).OrderBy(group => group.Key))
                {
                    var meshForVariant = TreeMesh(nearTreeKind, VegetationDetailTier.Medium, variant.Key);
                    var variantTransforms = variant.Select(index => localTransforms[index]).ToArray();
                    var variantColors = variant.Select(index => TreeInstanceColor(
                        nearTreeKind, orderedTransforms[index].seed)).ToArray();
                    AddTreeTierBatch(chunk, kind, variant.Key, "Medium", chunkOrigin,
                        meshForVariant, variantTransforms, variantColors);
                }
                foreach (var variant in Enumerable.Range(0, localTransforms.Length)
                             .GroupBy(index => TreeVariantIndex(nearTreeKind,
                                 orderedTransforms[index].seed)).OrderBy(group => group.Key))
                {
                    var indexes = variant.ToArray();
                    var farMesh = TreeMesh(nearTreeKind, VegetationDetailTier.Far, variant.Key);
                    var sourceSize = farMesh.GetAabb().Size;
                    var farBatch = new MultiMesh
                    {
                        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                        Mesh = farMesh,
                        UseColors = true,
                        InstanceCount = indexes.Length
                    };
                    for (var i = 0; i < indexes.Length; i++)
                    {
                        var index = indexes[i];
                        var transform = localTransforms[index];
                        var targetScale = new Vector3(transform.Basis.X.Length(),
                            transform.Basis.Y.Length(), transform.Basis.Z.Length());
                        var normalizedScale = new Vector3(
                            targetScale.X / Math.Max(.01f, sourceSize.X),
                            targetScale.Y / Math.Max(.01f, sourceSize.Y),
                            targetScale.Z / Math.Max(.01f, sourceSize.Z));
                        farBatch.SetInstanceTransform(i, new Transform3D(
                            transform.Basis.Orthonormalized().ScaledLocal(normalizedScale), transform.Origin));
                        farBatch.SetInstanceColor(i, WodraWorldStyle.CompatibilityVertexColor(
                            TreeInstanceColor(nearTreeKind, orderedTransforms[index].seed)));
                    }
                    farBatch.CustomAabb = CalculateInstanceBounds(farMesh,
                        indexes.Select(index => localTransforms[index]).ToArray());
                    var distant = new MultiMeshInstance3D
                    {
                        Name = $"Scenery_{chunk:D3}_{kind}_Distant{variant.Key + 1}", Position = chunkOrigin,
                        Multimesh = farBatch,
                        VisibilityRangeBegin = Math.Max(0, _mediumDistance - 16), VisibilityRangeBeginMargin = 16,
                        VisibilityRangeEnd = _farDistance, VisibilityRangeEndMargin = 24,
                        VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    };
                    _root.AddChild(distant);
                    _distantBatches.Add(distant);
                }
            }
            else if (IsFoliage(kind))
            {
                var mediumMesh = studyRock
                    ? VegetationMeshLibrary.GetEnvironmentalStudyRock(VegetationDetailTier.Medium, plantVariant)
                    : FoliageMesh(kind, VegetationDetailTier.Medium);
                var mediumBatch = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mediumMesh,
                    UseColors = true,
                    InstanceCount = localTransforms.Length
                };
                for (int i = 0; i < localTransforms.Length; i++)
                {
                    mediumBatch.SetInstanceTransform(i, localTransforms[i]);
                    mediumBatch.SetInstanceColor(i, WodraWorldStyle.CompatibilityVertexColor(
                        FoliageInstanceColor(kind,
                            VegetationAreaTreeGenerator.StableSeed(_routeId, kind, chunk * 100_000L + i, "route-scenery"))));
                    if (yieldBetweenBatches is not null && (i & 255) == 255)
                        await yieldBetweenBatches();
                }
                mediumBatch.CustomAabb = CalculateInstanceBounds(mediumMesh, localTransforms);
                var medium = new MultiMeshInstance3D
                {
                    Name = $"Scenery_{chunk:D3}_{kind}_Medium", Position = chunkOrigin, Multimesh = mediumBatch,
                    VisibilityRangeBegin = Math.Max(0, _nearDistance - 12),
                    VisibilityRangeBeginMargin = 12,
                    VisibilityRangeEnd = _mediumDistance,
                    VisibilityRangeEndMargin = 16,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _root.AddChild(medium);
                _mediumBatches.Add(medium);

                var distantMesh = studyRock
                    ? VegetationMeshLibrary.GetEnvironmentalStudyRock(VegetationDetailTier.Far, plantVariant)
                    : FoliageMesh(FarFoliageKind(kind), VegetationDetailTier.Far);
                var distantBatch = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = distantMesh,
                    UseColors = true,
                    InstanceCount = localTransforms.Length
                };
                for (int i = 0; i < localTransforms.Length; i++)
                {
                    distantBatch.SetInstanceTransform(i, localTransforms[i]);
                    distantBatch.SetInstanceColor(i, WodraWorldStyle.CompatibilityVertexColor(
                        FoliageInstanceColor(kind,
                            VegetationAreaTreeGenerator.StableSeed(_routeId, kind, chunk * 100_000L + i, "route-scenery"))));
                    if (yieldBetweenBatches is not null && (i & 255) == 255)
                        await yieldBetweenBatches();
                }
                distantBatch.CustomAabb = CalculateInstanceBounds(distantMesh, localTransforms);
                var distant = new MultiMeshInstance3D
                {
                    Name = $"Scenery_{chunk:D3}_{kind}_Distant", Position = chunkOrigin, Multimesh = distantBatch,
                    VisibilityRangeBegin = Math.Max(0, _mediumDistance - 16), VisibilityRangeBeginMargin = 16,
                    VisibilityRangeEnd = _farDistance, VisibilityRangeEndMargin = 24,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _root.AddChild(distant);
                _distantBatches.Add(distant);
            }
            GD.Print($"[RouteScenery] route={_routeId} chunk={chunk} kind={kind} instances={transforms.Count} trianglesPerMesh={mesh.GetFaces().Length / 3}");
            if (yieldBetweenBatches is not null) await yieldBetweenBatches();
        }
        if (_profile == SceneryProfile.Road)
        {
            var sun = _world.GetNode<DirectionalLight3D>("Sun");
            sun.RotationDegrees = new Vector3(-40, -55, 0);
            sun.LightColor = new Color("fff1d6");
            sun.ShadowOpacity = .68f;
            sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
            sun.DirectionalShadowMaxDistance = _shadowDistance;
            var env = _world.GetChildren().OfType<WorldEnvironment>().Single().Environment;
            env.Sky = new Sky
            {
                SkyMaterial = new PanoramaSkyMaterial
                { Panorama = GD.Load<Texture2D>(Assets + "kloppenheim_06.hdr"), EnergyMultiplier = .72f }
            };
            env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            env.AmbientLightColor = new Color("d2e1ef");
            env.AmbientLightEnergy = .65f;
            env.FogLightColor = new Color("aabac0");
            env.FogDensity = .0018f;
        }
        SetQuality(_quality);
        var resultingSceneryBatches = _root.GetChildren().OfType<MultiMeshInstance3D>()
            .Where(item => item.Name.ToString().StartsWith("Scenery_", StringComparison.Ordinal)).ToArray();
        GD.Print($"[RouteSceneryApplyResult] route={_routeId} field={_useLandscapeField} " +
            $"sceneryBatches={resultingSceneryBatches.Length} enabled={resultingSceneryBatches.Count(item => item.Visible)} " +
            $"near={_nearBatches.Count} medium={_mediumBatches.Count} far={_distantBatches.Count} " +
            $"instanceCount={resultingSceneryBatches.Sum(item => item.Multimesh.InstanceCount)} " +
            $"visibleInstanceCount={resultingSceneryBatches.Sum(item => item.Multimesh.VisibleInstanceCount < 0
                ? item.Multimesh.InstanceCount : Math.Max(0, item.Multimesh.VisibleInstanceCount))}");
        _sceneApplyCompleted = true;
    }

    private static ShaderMaterial Ground(string tile, float scale, string tint, float strength)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(Assets + "ground.gdshader") };
        foreach (var (uniform, suffix) in new[] { ("base_map", "color"), ("normal_map", "normal"), ("arm_map", "arm") })
            mat.SetShaderParameter(uniform, GD.Load<Texture2D>(Assets + tile + "-" + suffix + ".jpg"));
        mat.SetShaderParameter("metres", scale);
        mat.SetShaderParameter("tint", new Color(tint));
        mat.SetShaderParameter("detail_strength", strength);
        mat.SetShaderParameter("use_surface_detail_maps", true);
        return mat;
    }

    private static ShaderMaterial TerrainGround(string? quality, RouteDefinition? route,
        ImageTexture? biomeMap = null, Vector4 biomeBounds = default)
    {
        var normalized = NormalizeQuality(quality);
        var dryland = route is { Environment: RouteEnvironment.Trail, Discipline: RouteDiscipline.Gravel };
        var woodland = route is { Environment: RouteEnvironment.MountainBike };
        var palette = dryland ? "dryland" : woodland ? "woodland" : "general";
        var key = $"{normalized}:{palette}";
        if (biomeMap is null && TerrainGroundMaterials.TryGetValue(key, out var cached)) return cached;

        var (grassRockMetres, soilGravelMetres, normalStrength) = normalized switch
        {
            "low" => (20f, 7f, 0f),
            "high" => (12f, 4.3f, .20f),
            _ => (14f, 5.0f, .18f)
        };
        var studyDryland = dryland && biomeMap is not null;
        var studyWoodland = woodland && biomeMap is not null;
        if (studyDryland)
        {
            // Keep broad landform variation on Low and use the already sampled
            // schist/soil map at a slightly larger scale on Medium/High. The
            // extra visible mineral texture does not add a shader texture fetch.
            grassRockMetres = normalized switch { "low" => 52f, "high" => 27f, _ => 34f };
            soilGravelMetres = normalized switch { "low" => 14f, "high" => 8.5f, _ => 10f };
            normalStrength = normalized == "low" ? 0f : .22f;
        }
        if (studyWoodland)
            soilGravelMetres = normalized switch { "low" => 5.5f, "high" => 3.7f, _ => 4.4f };
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(Assets + "terrain.gdshader") };
        var grassRockMap = "aerial_grass_rock-color.jpg";
        var grassRockNormal = "aerial_grass_rock-normal.jpg";
        var grassRockArm = "aerial_grass_rock-arm.jpg";
        // Give actual woodland a leaf-litter and moss source. The general gravel
        // tile made the Signal Hill forest floor read as bare, stony soil; its
        // quieter fallback remains in use outside the classified pilot.
        var soilGravelMap = studyDryland ? "rocky_terrain_02-diff.jpg"
            : studyWoodland ? "forrest_ground_01-diff.jpg" : "forest_ground_04-color.jpg";
        material.SetShaderParameter("grass_rock_map", GD.Load<Texture2D>(Assets + grassRockMap));
        material.SetShaderParameter("grass_rock_normal", GD.Load<Texture2D>(Assets + grassRockNormal));
        material.SetShaderParameter("grass_rock_arm", GD.Load<Texture2D>(Assets + grassRockArm));
        material.SetShaderParameter("soil_gravel_map", GD.Load<Texture2D>(Assets + soilGravelMap));
        material.SetShaderParameter("dryland_grass_map",
            GD.Load<Texture2D>(Assets + "withered_grass-diff.jpg"));
        material.SetShaderParameter("grass_rock_metres", grassRockMetres);
        material.SetShaderParameter("soil_gravel_metres", soilGravelMetres);
        material.SetShaderParameter("normal_strength", normalStrength);
        var landscapeTint = biomeMap is not null
            ? dryland ? new Vector3(1.04f, 1.02f, .98f)
                : woodland ? new Vector3(1.03f, 1.02f, .98f) : new Vector3(1.02f, 1.02f, .98f)
            : dryland ? new Vector3(1.08f, 1.04f, .94f)
                : woodland ? new Vector3(1.04f, 1.02f, .95f) : new Vector3(1.06f, 1.05f, .99f);
        material.SetShaderParameter("landscape_tint", landscapeTint);
        // OSM woodland polygons are incomplete on the steep, sparsely mapped
        // Signal Hill slopes. Keep a restrained forest-floor base under the
        // mapped canopy mask instead of switching abruptly back to green tile.
        material.SetShaderParameter("forest_floor_weight", woodland
            ? biomeMap is null ? .96f : .48f
            : 0f);
        // Meadow tags do not cover the full Central Otago pilot terrain. Apply
        // the shared dryland palette across the classified study area, while
        // terrain maps and world-space variation keep the surface irregular.
        material.SetShaderParameter("dryland_weight", dryland && biomeMap is null ? 1f : 0f);
        material.SetShaderParameter("use_biome_map", biomeMap is not null);
        material.SetShaderParameter("study_palette", biomeMap is not null);
        material.SetShaderParameter("canopy_contact_strength", biomeMap is null ? 1f : .92f);
        if (biomeMap is not null)
        {
            material.SetShaderParameter("biome_map", biomeMap);
            material.SetShaderParameter("biome_bounds", biomeBounds);
        }
        material.SetShaderParameter("use_surface_detail_maps", normalized != "low");
        material.SetShaderParameter("use_dryland_texture", studyDryland);
        material.SetShaderParameter("dryland_grass_metres", normalized switch
        {
            "low" => 20f,
            "high" => 12f,
            _ => 16f
        });
        material.SetShaderParameter("dryland_grass_blend", normalized switch
        {
            "high" => .40f,
            "low" => .26f,
            _ => .30f
        });
        // One broad CC0 straw-grass sample keeps Low recognizably dryland. It
        // replaces the Medium/High detail layers rather than adding to them.
        material.SetShaderParameter("use_dryland_grass", studyDryland);
        if (biomeMap is null) TerrainGroundMaterials.Add(key, material);
        return material;
    }

    private static ShaderMaterial Roadside(Color color, bool timber)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(Assets + "roadside.gdshader") };
        material.SetShaderParameter("base_color", color);
        material.SetShaderParameter("timber", timber);
        material.SetShaderParameter("grain", GD.Load<Texture2D>(Assets + "asphalt_04-color.jpg"));
        return material;
    }

    private void DressBuilding(MeshInstance3D building, ShaderMaterial windowGlass)
    {
        for (int s = 0; s < building.Mesh.GetSurfaceCount(); s++)
        {
            var role = building.Mesh.SurfaceGetMaterial(s).ResourceName;
            if (role == "Window") building.SetSurfaceOverrideMaterial(s, windowGlass);
            if (role is not ("Window" or "Door")) continue;
            var vertices = building.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int i = 0; i + 5 < vertices.Length; i += 6)
            {
                var lower = building.ToGlobal(vertices[i]);
                var high = building.ToGlobal(vertices[i + 1]);
                var upperRight = building.ToGlobal(vertices[i + 2]);
                // Window quads wind up and across. Door triangles start bottom-left, top-left, bottom-right.
                var along = upperRight - high;
                along.Y = 0;
                float width = along.Length();
                if (width < .1f || high.Y <= lower.Y) continue;
                var bottom = lower + along * .5f;
                var nearest = _index.Nearest(new(bottom.X, bottom.Y, bottom.Z));
                if (nearest.DistanceMeters < _start || nearest.DistanceMeters > _end || nearest.DistanceSquared > 52 * 52) continue;
                var yaw = -Mathf.Atan2(along.Z, along.X);
                if (role == "Door")
                {
                    Add("awning", bottom + Vector3.Up * (high.Y - lower.Y + .08f), new(width + 1.05f, .12f, 1.55f), yaw);
                    Add("trim", bottom + Vector3.Up * .06f, new(width + 0.30f, .15f, .85f), yaw);
                    var plant = bottom + along.Normalized() * 2.1f;
                    var plantWidth = Range(2.8f, 6);
                    if (nearest.DistanceSquared > 110 && GroundPoint(plant) is { } ground
                        && ClearOfRideable(ground, plantWidth * .5f))
                        Plant("broadleaf", ground, plantWidth, Range(3, 7));
                }
                else
                {
                    Add("trim", bottom, new(width + .18f, .085f, .20f), yaw);
                    Add("trim", bottom + Vector3.Up * ((high.Y - lower.Y) * .5f), new(.045f, high.Y - lower.Y, .085f), yaw);
                }
            }
        }
    }

    private async Task DressGardenFeaturesAsync(Material verge, RoadCorridorGeometry corridor,
        Func<Task>? yieldBetweenBatches, CancellationToken cancellationToken)
    {
        var layer = _root.GetNodeOrNull<RouteSceneLayer>("VideoAuthoredScene");
        if (layer is null) return;
        var types = layer.Features.ToDictionary(f => f.Id.Replace(' ', '_').Replace('/', '_'), f => f.ObjectType);
        var paint = new Dictionary<Color, ShaderMaterial>();
        var processedFeatures = 0;
        foreach (var feature in layer.GetChildren().OfType<Node3D>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (yieldBetweenBatches is not null && (++processedFeatures & 15) == 0)
                await yieldBetweenBatches();
            var p = feature.Position;
            var nearest = _index.Nearest(new(p.X, p.Y, p.Z));
            if (nearest.DistanceMeters < _start || nearest.DistanceMeters > _end) continue;
            var pieces = feature.GetChildren().OfType<MeshInstance3D>().ToArray();
            if (pieces.Length == 0) continue;
            if (!types.TryGetValue(feature.Name.ToString(), out var type)) continue;
            bool hedge = type is "hedge" or "shrub";
            bool broadleaf = type == "broadleaf-tree";
            bool conifer = type == "conifer-tree";
            bool cabbage = type is "cabbage-tree" or "cabbage";
            bool flax = type is "flax" or "phormium";
            if (type is "white-lane-dash" or "yield-triangle" or "give-way-line" or "yellow-kerb-stripe")
            {
                foreach (var piece in pieces)
                {
                    if (piece.MaterialOverride is not StandardMaterial3D original) continue;
                    var color = original.AlbedoColor;
                    if (!paint.TryGetValue(color, out var material)) paint[color] = material = Roadside(color, false);
                    piece.MaterialOverride = material;
                }
            }
            if (pieces.Any(m => m.Mesh is ArrayMesh) && !broadleaf && !hedge && pieces.Length == 1)
            {
                if (feature.Name.ToString().Contains("verge", StringComparison.OrdinalIgnoreCase))
                    pieces[0].MaterialOverride = verge;
            }
            if (!(broadleaf || conifer || hedge || cabbage || flax)) continue;
            var bounds = pieces.Select(m => m.Transform * m.GetAabb()).Aggregate((a, b) => a.Merge(b));
            foreach (var piece in pieces) piece.Layers = 0;
            if (hedge)
            {
                for (float x = bounds.Position.X; x < bounds.End.X; x += Math.Max(.6f, bounds.Size.Y * .60f))
                {
                    var plant = feature.ToGlobal(new(x, 0, 0));
                    float width = Math.Min(bounds.Size.Z * 1.2f, bounds.Size.Y * 1.6f);
                    if (Clear(corridor, plant, width*.5f) && GroundPoint(plant) is { } foot)
                        Plant("hedge", foot, width, bounds.Size.Y * Range(.87f, 1.02f));
                }
            }
            else
            {
                var width = bounds.Size.X * 1.45f;
                if (Clear(corridor, p, width * .5f) && GroundPoint(p) is { } foot)
                    Plant(cabbage ? "cabbage" : flax ? "flax" : conifer ? "pine" : "broadleaf",
                        foot, width, bounds.Size.Y);
            }
        }
    }

    private static void DressFootpath(MeshInstance3D item, Material concrete, Material grass)
    {
        // Reuse the junction-clipped quads. Split the 2.27 m strip into a grass berm and walk.
        var mesh = new ArrayMesh();
        var vertices = item.Mesh.GetFaces();
        foreach (bool berm in new[] { true, false })
        {
            var surface = new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            surface.SetMaterial(berm ? grass : concrete);
            for (int i = 0; i + 5 < vertices.Length; i += 6)
            {
                var innerA = vertices[i]; var innerB = vertices[i + 1];
                var outerA = vertices[i + 2]; var outerB = vertices[i + 5];
                var seamA = innerA.Lerp(outerA, .43f); var seamB = innerB.Lerp(outerB, .43f);
                var a = berm ? innerA : seamA; var b = berm ? innerB : seamB;
                var c = berm ? seamA : outerA; var d = berm ? seamB : outerB;
                foreach (var pt in new[] { a, b, c, c, b, d })
                {
                    surface.SetNormal(Vector3.Up);
                    surface.AddVertex(pt);
                }
            }
            surface.Commit(mesh);
        }
        item.Mesh = mesh;
        item.MaterialOverride = null;
    }

    private async Task PlantStreetFrontagesAsync(RoadCorridorGeometry corridor,
        IReadOnlyList<RouteBuildingData> buildings, Func<Task>? yieldBetweenBatches,
        CancellationToken cancellationToken)
    {
        var used = new List<Vector3>();
        var processedBuildings = 0;
        foreach (var building in buildings.OrderBy(b => b.DistanceFromRouteMeters))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (building.NearestRouteDistanceMeters < _start || building.NearestRouteDistanceMeters > _end ||
                building.DistanceFromRouteMeters > 48 || building.Footprint.Count < 4)
            {
                if (yieldBetweenBatches is not null && (++processedBuildings & 7) == 0)
                    await yieldBetweenBatches();
                continue;
            }
            var ring = building.Footprint.Select(p => ProceduralRoad.ToGodot(_route.GetPositionForCoordinate(
                p.Latitude, p.Longitude, building.BaseElevationMeters ?? 0))).ToArray();
            var centroid = ring.Aggregate(Vector3.Zero, (sum, v) => sum + v) / ring.Length;
            var nearest = _index.Nearest(new(centroid.X, centroid.Y, centroid.Z));
            var pose = _route.GetPoseAtDistance(nearest.DistanceMeters);
            var center = ProceduralRoad.ToGodot(pose.Position);
            var forward = ProceduralRoad.ToGodot(pose.Forward);
            forward.Y = 0;
            forward = forward.Normalized();
            var right = forward.Cross(Vector3.Up);
            var laterals = ring.Select(p => (p - center).Dot(right)).ToArray();
            if (laterals.Min() < 0 && laterals.Max() > 0 || laterals.Min(x => Math.Abs(x)) < 9.5f) continue;
            var side = Math.Sign(laterals[0]) * right;
            float setback = 7.4f;
            while (setback < laterals.Min(x => Math.Abs(x)) - 1 && !Clear(corridor,center + side * setback, 1.6f)) setback += 1.25f;
            var gate = center + side * setback;
            if (used.Any(p => p.DistanceSquaredTo(gate) < 81)) continue;
            used.Add(gate);
            var yaw = -Mathf.Atan2(forward.Z, forward.X);
            bool fence = building.OsmId % 3 != 0;
            var processedOffsets = 0;
            for (float offset = -6.4f; offset < 6.5f; offset += fence ? .18f : .85f)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (yieldBetweenBatches is not null && (++processedOffsets & 31) == 0)
                    await yieldBetweenBatches();
                if (Math.Abs(offset) < 1.0f) continue;
                var p = gate + forward * offset;
                if (!Clear(corridor,p, fence ? .28f : 1.35f) || GroundPoint(p) is not { } foot) continue;
                if (fence)
                    Add("paling", foot + Vector3.Up * .50f, new(.157f, Range(.96f, 1.04f), .058f), yaw);
                else Plant("hedge", foot, 2.7f, Range(1.25f, 1.5f));
            }
            var mailbox = gate + forward * .98f;
            if (Clear(corridor,mailbox, .4f) && GroundPoint(mailbox) is { } basePoint)
            {
                Add("post", basePoint + Vector3.Up * .5f, new(.09f, 1, .09f), yaw);
                Add("letterbox", basePoint + Vector3.Up * 1.06f, new(.37f, .24f, .28f), yaw);
            }
            var garden = gate - forward * 4 + side * 2.2f;
            if (Clear(corridor,garden, 1.5f) && GroundPoint(garden) is { } soil)
                Plant(building.OsmId % 3 == 0 ? "cabbage" : "broadleaf", soil, Range(4.5f, 7), Range(4.5f, 7.5f));
            if (yieldBetweenBatches is not null && (++processedBuildings & 7) == 0)
                await yieldBetweenBatches();
        }
    }

    private static bool Clear(RoadCorridorGeometry corridor, Vector3 p, float radius)
    {
        var clearance = corridor.MeasurePolygon([
            new(p.X-radius,p.Z-radius),new(p.X+radius,p.Z-radius),
            new(p.X+radius,p.Z+radius),new(p.X-radius,p.Z+radius)]);
        return !clearance.Intersects && clearance.ClearanceMeters >= RoadCorridorGeometry.RoadsideClearanceMeters;
    }

    /// <summary>
    /// Deterministic terrain-space undergrowth for bounded environment studies. The grid is
    /// anchored to route-world coordinates, while low-frequency noise and mapped land-cover
    /// masks create irregular patches rather than another route-parallel ribbon.
    /// </summary>
    private async Task PlantLandscapeFieldAsync(Func<Task>? yieldBetweenBatches,
        CancellationToken cancellationToken)
    {
        if (_terrainSampler is null) return;
        cancellationToken.ThrowIfCancellationRequested();
        var masks = BuildLandCoverMasks();
        var section = _route.Samples.Where(sample => sample.DistanceMeters >= _start - 12
                && sample.DistanceMeters <= _end + 12).ToArray();
        if (section.Length == 0) return;

        // Use the mapped terrain footprint to distribute plants across the
        // surrounding landscape instead of stopping at a narrow 300 m ribbon.
        var fieldReachMeters = LandscapeFieldReachMeters();
        // Bridson blue-noise candidates remove the visible route-parallel
        // lattice that survived cell jitter. Biome masks and world-space noise
        // still decide which candidates become canopy and understory patches.
        var candidateSpacingMeters = _biomeProfile switch
        {
            // Give canopy candidates enough room to form variable-size grove
            // groups. Tight tree-by-tree candidate spacing made the accepted
            // stems read as parallel planting bands despite blue-noise input.
            "woodland" => 4.6f,
            // Wider spacing gives low-frequency biome noise room to form open
            // pasture between tussock and scrub groups. A 10 m sampler kept
            // placing similarly sized centres throughout every dry meadow.
            "dryland" => 5.8f,
            _ => 10.0f
        };
        var referenceCellSize = _biomeProfile == "dryland" ? 17.0f : 15.0f;
        var qualityDensityScale = _quality switch
        {
            "low" => .68f,
            "high" => 1.10f,
            _ => .92f
        };
        // Blue-noise spacing defines the candidate footprint. Earlier low
        // clamps spread a small number of complete clusters over the full field,
        // so woodland and dryland still read sparsely at rider height. A broad
        // quality-scaled floor preserves usable scenery on Low while Medium
        // receives enough candidates to close the obvious gaps.
        var candidateDensityScale = Math.Clamp(2.1f * candidateSpacingMeters * candidateSpacingMeters
            / (referenceCellSize * referenceCellSize), .42f, .96f) * qualityDensityScale;
        var routeSeed = LandscapeFieldSeed();
        var fieldAngle = HashUnit(routeSeed, 0xA2UL) * Mathf.Tau;
        var fieldCos = MathF.Cos(fieldAngle);
        var fieldSin = MathF.Sin(fieldAngle);
        var fieldCoordinates = section.Select(sample => new Vector2(
            sample.Position.X * fieldCos + sample.Position.Z * fieldSin,
            -sample.Position.X * fieldSin + sample.Position.Z * fieldCos)).ToArray();
        var minX = fieldCoordinates.Min(point => point.X) - fieldReachMeters * 1.42f;
        var maxX = fieldCoordinates.Max(point => point.X) + fieldReachMeters * 1.42f;
        var minZ = fieldCoordinates.Min(point => point.Y) - fieldReachMeters * 1.42f;
        var maxZ = fieldCoordinates.Max(point => point.Y) + fieldReachMeters * 1.42f;
        var conservativeCover = LandscapeDefaultCover();
        var plants = 0;
        var plantsWithin20m = 0;
        var plantsWithin50m = 0;
        var rocks = 0;
        var rocksWithin20m = 0;
        var rocksWithin50m = 0;
        var rocksWithin100m = 0;
        var fieldRockPositions = new List<Vector3>();
        var canopyTrees = 0;
        var canopyCandidates = 0;
        var canopyTerrainRejected = 0;
        var canopySlopeRejected = 0;
        var canopySpacingRejected = 0;
        var canopyCorridorRejected = 0;
        var canopyNear20 = 0;
        var canopyNear50 = 0;
        var canopyNear100 = 0;
        var canopyLeft50 = 0;
        var canopyRight50 = 0;
        var fieldCanopyPositions = new List<Vector3>();
        var undergrowthPatchCentres = new List<Vector2>();

        // The reference field replaces route-scoped scenery batches. Preserve
        // valid OSM tree points here, with terrain alignment and corridor checks,
        // instead of losing them when the legacy tree batches are hidden.
        var mappedTreeCandidates = 0;
        var mappedTreesPlaced = 0;
        var mappedTreesRejected = 0;
        var duplicateGeneratedTreesSkipped = 0;
        var schematicTreeRowsSkipped = 0;
        if (_vegetationData is not null)
        {
            var originElevation = _routeDefinition.Points?.FirstOrDefault()?.ElevationMeters ?? 0;
            var processedMappedTrees = 0;
            foreach (var tree in _vegetationData.Trees.OrderBy(item => item.NearestRouteDistanceMeters)
                         .ThenBy(item => item.OsmId))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (yieldBetweenBatches is not null && (++processedMappedTrees & 15) == 0)
                    await yieldBetweenBatches();
                // Area-generated sidecar trees were created from these same OSM
                // polygons. The bounded pilot field below samples those polygons
                // over the surrounding terrain, so placing both sets duplicated
                // the legacy route corridor in woodland environments.
                if (string.Equals(tree.Source, "generated", StringComparison.OrdinalIgnoreCase))
                {
                    duplicateGeneratedTreesSkipped++;
                    continue;
                }
                // The sidecar represents tree rows as closely spaced points on
                // a schematic centreline. Picking and offsetting a fraction of
                // those points still leaves a visible string of trees. Use the
                // shared field's species and land-cover rules for shelter groups
                // instead of inheriting that line-shaped source geometry.
                if (string.Equals(tree.Source, "tree-row", StringComparison.OrdinalIgnoreCase))
                {
                    schematicTreeRowsSkipped++;
                    continue;
                }
                var kind = string.Equals(tree.TreeType, "conifer", StringComparison.OrdinalIgnoreCase)
                    ? "conifer" : "broadleaf";
                var sourcePosition = ProceduralRoad.ToGodot(tree.LocalXMeters is { } localX && tree.LocalZMeters is { } localZ
                    ? _route.GetPositionForLocalCoordinate(localX, localZ, tree.ElevationMeters ?? originElevation)
                    : _route.GetPositionForCoordinate(tree.Latitude!.Value, tree.Longitude!.Value,
                        tree.ElevationMeters ?? originElevation));
                var deterministicSeed = VegetationAreaTreeGenerator.StableSampleSeed(_routeId,
                    tree.Source, tree.OsmId, kind, sourcePosition);
                var nearest = _index.Nearest(new System.Numerics.Vector3(
                    sourcePosition.X, sourcePosition.Y, sourcePosition.Z));
                if (nearest.DistanceMeters < _start - 12 || nearest.DistanceMeters > _end + 12
                    || nearest.DistanceSquared > fieldReachMeters * fieldReachMeters) continue;

                mappedTreeCandidates++;
                if (!_terrainSampler.TrySample(sourcePosition, out var ground, out var normal)
                    || !VegetationTerrainSampler.IsWithinSlope(normal, 48))
                {
                    mappedTreesRejected++;
                    continue;
                }
                var canopyRadius = Math.Clamp((float)tree.CanopyRadiusMeters, .9f, 3.0f);
                // Keep trunks outside the rideable corridor while allowing mature
                // crowns to bridge overhead and create broken canopy.
                if (!ClearOfRideable(ground, .82f)
                    || fieldCanopyPositions.Any(existing => existing.DistanceTo(ground) < 2.4f))
                {
                    mappedTreesRejected++;
                    continue;
                }

                var sizeVariation = .91f + HashUnit(deterministicSeed, 0xE1UL) * .18f;
                Plant(kind, ground, canopyRadius * 2.0f * sizeVariation,
                    (float)Math.Clamp(tree.HeightMeters, 5.5, 16) * sizeVariation, normal,
                    nearest.DistanceMeters);
                fieldCanopyPositions.Add(ground);
                mappedTreesPlaced++;
            }
        }

        var fieldCandidates = yieldBetweenBatches is null
            ? GeneratePoissonFieldCandidates(minX, maxX, minZ, maxZ, candidateSpacingMeters, routeSeed)
            : await Task.Run(() => GeneratePoissonFieldCandidates(minX, maxX, minZ, maxZ,
                candidateSpacingMeters, routeSeed, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // Stable hash priority keeps cover rejection and cluster spacing
        // independent of Bridson's active-list traversal order.
        fieldCandidates.Sort(static (left, right) => left.Priority.CompareTo(right.Priority));
        var processedCandidates = 0;
        foreach (var fieldCandidate in fieldCandidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (yieldBetweenBatches is not null && (++processedCandidates & 31) == 0)
                await yieldBetweenBatches();
            var cellSeed = fieldCandidate.Seed;
            var fieldX = fieldCandidate.X;
            var fieldZ = fieldCandidate.Z;
            // A broad two-axis domain warp lets stands bend around landforms
            // while blue-noise spacing prevents compressed points forming bands.
            fieldX += (FieldNoise(fieldX + 173.4f, fieldZ - 82.7f, 137f,
                routeSeed ^ 0xA24BAED4963EE407UL) - .5f) * 30f;
            fieldZ += (FieldNoise(fieldX - 61.8f, fieldZ + 241.2f, 151f,
                routeSeed ^ 0x9FB21C651E98DF25UL) - .5f) * 27f;
            var point = new Vector3(fieldX * fieldCos - fieldZ * fieldSin, 0,
                fieldX * fieldSin + fieldZ * fieldCos);
            var nearest = _index.Nearest(new System.Numerics.Vector3(point.X, 0, point.Z));
            if (nearest.DistanceMeters < _start - 12 || nearest.DistanceMeters > _end + 12
                || nearest.DistanceSquared > fieldReachMeters * fieldReachMeters) continue;

            var mappedCover = CoverAt(point, masks);
            var cover = mappedCover?.Cover ?? conservativeCover;
            var openDryland = _biomeProfile == "dryland" && cover == VegetationCoverType.Meadow;
            var woodlandInfluence = mappedCover?.WoodlandInfluence
                ?? (_biomeProfile == "woodland" ? .64f : 0f);
            var lateralDistance = MathF.Sqrt((float)nearest.DistanceSquared);
            // Preserve a broad, open silhouette band in the far terrain while
            // avoiding a hard vegetation wall at the edge of the field.
            var landscapeFade = 1f - SmoothStep(fieldReachMeters * .72f, fieldReachMeters, lateralDistance);
            if (cover is VegetationCoverType.None) continue;
            // Let land cover and world-space noise choose vegetation density.
            // Distance-based boosts made the central 40–225 m of each field
            // much denser than the surrounding terrain and formed parallel
            // route-side bands. Tile visibility already keeps distant GPU
            // work bounded, so placement has no route-distance multiplier.
            const float plantProximityScale = 1f;
            const float canopyProximityScale = 1f;
            var patchSignal = LandscapePatchValue(point.X, point.Z, routeSeed);
            var clustering = _biomeProfile == "dryland"
                ? SmoothStep(.48f, .76f, patchSignal)
                : SmoothStep(.38f, .71f, patchSignal);
            var smoothCanopyPatch = SmoothStep(.31f, .67f, patchSignal);
            var woodlandPatch = WoodlandPatchInfluence(point.X, point.Z, routeSeed);
            var canopyPatch = _biomeProfile == "woodland" ? woodlandPatch : smoothCanopyPatch;
            if (_biomeProfile == "woodland" && cover == VegetationCoverType.Woodland)
            {
                woodlandInfluence *= woodlandPatch;
                // Low-noise pockets become small, rideable clearings with a
                // little grass and scrub instead of the edge of a mapped polygon
                // turning into a uniform tree wall.
                if (woodlandPatch < .20f) cover = VegetationCoverType.ManagedGrass;
            }
            // Give each scale its own deterministic orientation. Reusing one
            // angle made accepted plants follow the same long ridges in hilly
            // terrain, which appeared as parallel rows from the rider camera.
            var macroAngle = HashUnit(routeSeed, 0x4F1BBCDCBFA54001UL) * Mathf.Tau;
            var patchAngle = HashUnit(routeSeed, 0xD1B54A32D192ED03UL) * Mathf.Tau;
            var microAngle = HashUnit(routeSeed, 0x94D049BB133111EBUL) * Mathf.Tau;
            var macro = RotatedFieldNoise(point.X, point.Z, 154f, macroAngle,
                routeSeed ^ 0x9E3779B97F4A7C15UL);
            var patch = RotatedFieldNoise(point.X, point.Z, 61f, patchAngle,
                routeSeed ^ 0xD1B54A32D192ED03UL);
            var micro = RotatedFieldNoise(point.X, point.Z, 19f, microAngle,
                routeSeed ^ 0x94D049BB133111EBUL);
            // A mapped meadow can be a generalized or stale OSM boundary inside
            // an otherwise wooded MTB landscape. Use the same world-space patch
            // field as the terrain mask to grow irregular woodland edges through
            // those gaps while retaining open clearings where the signal is low.
            if (_biomeProfile == "woodland" && cover == VegetationCoverType.Meadow)
            {
                // Expand the mapped woodland signal across adjoining, unclassified
                // ground. The coarse OSM polygons describe only part of the canopy
                // edge; the shared world-space stand mask supplies a conservative
                // continuation through the Signal Hill woodland environment.
                var proceduralWoodland = .88f * canopyPatch;
                woodlandInfluence = Math.Max(woodlandInfluence, proceduralWoodland);
                if (proceduralWoodland > .20f) cover = VegetationCoverType.Woodland;
            }
            var densityBase = cover switch
            {
                VegetationCoverType.Woodland => Mathf.Lerp(.88f, 1f, woodlandInfluence),
                VegetationCoverType.Parkland => .52f,
                VegetationCoverType.Garden => .40f,
                // Central Otago is open country, but the current low grass
                // silhouettes disappeared at the riding camera. A modestly
                // stronger patch density keeps tussock readable while broad
                // noise and the open landscape remain in charge of clearings.
                VegetationCoverType.Meadow => _biomeProfile == "dryland" ? .84f : .62f,
                VegetationCoverType.ManagedGrass => .20f,
                VegetationCoverType.ConservativeScrub => _biomeProfile == "woodland" ? .70f : .60f,
                _ => 0f
            };
            // Species and patch noise control density in world space. A previous
            // route-distance multiplier made the strongest plants follow the
            // trail as parallel ribbons even though candidates came from a field.
            var groundCoverAffinity = cover switch
            {
                VegetationCoverType.Woodland => Mathf.Lerp(1.00f, 1.18f, clustering),
                VegetationCoverType.Meadow => _biomeProfile == "dryland"
                    ? Mathf.Lerp(.88f, 1.18f, clustering) : Mathf.Lerp(.90f, 1.12f, clustering),
                VegetationCoverType.ConservativeScrub => Mathf.Lerp(.88f, 1.12f, clustering),
                _ => 1f
            };
            var minimumPatchDensity = cover switch
            {
                // Woodland and dry tussock need enough secondary plants to
                // read from the bicycle camera between the larger clusters.
                // The stronger broad noise still leaves irregular clearings.
                VegetationCoverType.Woodland => .14f,
                VegetationCoverType.Meadow => _biomeProfile == "dryland" ? .06f : .22f,
                VegetationCoverType.ConservativeScrub => .10f,
                VegetationCoverType.ManagedGrass => .025f,
                _ => .06f
            };
            // Density is governed by terrain-space land cover and noise only.
            // A weak, broad terrain-space edge mask keeps the next 30–90 m from
            // reading as a bare moat. Its patch noise breaks the silhouette into
            // uneven coves rather than continuous ribbons.
                var patchFill = _biomeProfile == "dryland" && cover == VegetationCoverType.Meadow
                // Stronger macro masks gather grass into irregular tussock mats.
                // A low floor preserves scattered dry plants in clearings while
                // steep patch growth keeps the broad distribution out of rows.
                ? Mathf.Lerp(.004f, 2.02f, MathF.Pow(clustering, 1.28f))
                : Mathf.Lerp(minimumPatchDensity, 1.04f, clustering);
            var density = Math.Clamp(densityBase * patchFill
                * groundCoverAffinity * landscapeFade * candidateDensityScale,
                0f, .99f);
            var plantShare = cover switch
            {
                // Retain canopy while leaving clearings and avoiding a costly
                // carpet of overlapping fern clusters.
                VegetationCoverType.Woodland => .80f,
                VegetationCoverType.Parkland => .18f,
                VegetationCoverType.Garden => .14f,
                VegetationCoverType.Meadow => .76f,
                VegetationCoverType.ManagedGrass => .055f,
                VegetationCoverType.ConservativeScrub => _profile == SceneryProfile.MountainBike ? .52f : .48f,
                _ => 0f
            };
            var plantSelected = HashUnit(cellSeed, 3) <= Math.Min(.98f,
                density * plantShare * plantProximityScale);
            if (plantSelected)
            {
                // Plant clusters also came from one accepted point per small
                // lattice cell. Give patch centres a variable blue-noise gap so
                // ferns and tussock form broken mats instead of parallel rows.
                var patchGap = cover == VegetationCoverType.Woodland
                    ? Mathf.Lerp(9f, 15f, 1f - clustering)
                    : _biomeProfile == "dryland" && cover == VegetationCoverType.Meadow
                    ? Mathf.Lerp(9f, 15f, 1f - clustering)
                    : Mathf.Lerp(16f, 27f, 1f - clustering);
                var centre = new Vector2(point.X, point.Z);
                if (undergrowthPatchCentres.Any(existing => existing.DistanceTo(centre) < patchGap))
                    plantSelected = false;
                else
                    undergrowthPatchCentres.Add(centre);
            }
            var drylandWoodlot = _biomeProfile == "dryland" && cover == VegetationCoverType.Woodland;
            var canopyBaseChance = drylandWoodlot ? Mathf.Lerp(.20f, .30f, woodlandInfluence) : cover switch
            {
                // Dense mapped woodland used to make almost every cell a tree
                // candidate. The spacing test then regularized the survivors
                // into parallel plantation-like bands. Let larger patch noise
                // select the canopy islands and leave clearings between them.
                // Mapped woodland should close around the rider. The multi-
                // scale patch and stand filters below keep this high regional
                // prior from becoming a uniform carpet of evenly spaced trees.
                VegetationCoverType.Woodland => Mathf.Lerp(.62f, .82f, woodlandInfluence),
                VegetationCoverType.Parkland or VegetationCoverType.Garden => .08f,
                // Open country still needs occasional landmark trees and small
                // shelterbelt groups. A low selection rate preserves long views.
                VegetationCoverType.Meadow => _profile == SceneryProfile.MountainBike ? .14f
                    // Open dry country should have isolated tree groups and
                    // occasional shelterbelts, with tussock and scrub carrying
                    // the landscape between them. A high meadow prior formed
                    // long repeated tree ribbons beside the route.
                    : _biomeProfile == "dryland" ? .12f : .13f,
                // Conservative MTB cover allows woodland structure, but the
                // larger noise fields now determine where canopy groups form.
                VegetationCoverType.ConservativeScrub => _profile == SceneryProfile.MountainBike ? .72f : .055f,
                _ => 0f
            };
            // Canopy candidates use land-cover and patch noise only. The former
            // tree-by-tree chance was too high on woodland cells, so most field
            // points survived and the result resembled planted rows. Stronger
            // patch weighting reserves trees for stand interiors and edges.
            var canopyAreaScale = candidateDensityScale
                * (_biomeProfile == "woodland" ? 1.12f : 1f);
            // Bias trees toward the high portions of the broad patch signal.
            // The former linear floor kept half-density trees through low-noise
            // areas and filled gaps between groups into contour-like bands.
            // A small floor retains scattered saplings and isolated edge trees.
                var canopyPatchWeight = _biomeProfile == "woodland"
                ? .12f + .88f * MathF.Pow(canopyPatch, 1.10f)
                : .045f + .955f * MathF.Pow(canopyPatch, 1.22f);
            var canopyChance = Math.Clamp(canopyBaseChance * canopyPatchWeight
                * landscapeFade * canopyAreaScale * canopyProximityScale
                * (_biomeProfile == "woodland" ? 1.10f : 1f), 0f, .92f);
            // Map influence selects woodland interiors and edges. It does not
            // pull canopy back toward the route: that interaction made a pair
            // of long, trail-parallel tree bands in the previous pilot.
            if (woodlandInfluence > 0f)
                canopyChance = Math.Min(.92f, canopyChance * (1f + .48f * woodlandInfluence));
            // Use patch noise as a probability weight rather than a hard edge.
            // Thresholded noise kept trees on repeated contour bands.
            var plantCanopy = canopyChance > .01f && HashUnit(cellSeed, 6) < canopyChance;
            if (plantCanopy) canopyCandidates++;
            var rockCandidate = ((cover is VegetationCoverType.Meadow or VegetationCoverType.ConservativeScrub)
                    && micro > .48f && macro > .42f)
                || cover == VegetationCoverType.Woodland && micro > .58f && macro > .47f;
            if (!plantSelected && !plantCanopy && !rockCandidate) continue;
            if (!_terrainSampler.TrySample(point, out var ground, out var normal))
            {
                if (plantCanopy) canopyTerrainRejected++;
                continue;
            }
            if (!VegetationTerrainSampler.IsWithinSlope(normal, cover == VegetationCoverType.Woodland ? 48 : 56))
            {
                if (plantCanopy) canopySlopeRejected++;
                continue;
            }

            var random = new Random(unchecked((int)(cellSeed ^ (cellSeed >> 32))));
            var mountainBikeScrub = cover == VegetationCoverType.ConservativeScrub
                && _profile == SceneryProfile.MountainBike;
            if (cover == VegetationCoverType.Woodland && HashUnit(cellSeed, 0x73A5UL) < .03f)
            {
                var logAngle = random.NextSingle() * Mathf.Tau;
                var logOffset = new Vector3(MathF.Cos(logAngle), 0, MathF.Sin(logAngle))
                    * Range(random, 3.0f, 10.0f);
                var logCandidate = point + logOffset;
                if (_terrainSampler.TrySample(logCandidate, out var logGround, out var logNormal)
                    && VegetationTerrainSampler.IsWithinSlope(logNormal, 34)
                    && ClearOfRideable(logGround, 1.1f))
                    Add("fallen-log", logGround + logNormal * .025f,
                        new Vector3(.24f, .20f, Range(random, 1.8f, 3.2f)),
                        Range(random, 0, Mathf.Tau), logNormal, nearest.DistanceMeters);
            }
            if (plantSelected)
            {
                var choice = random.NextSingle();
                string kind;
                var speciesPatch = openDryland
                    ? patch * .25f + micro * .15f + choice * .60f
                    : patch * .72f + micro * .20f + choice * .08f;
                // Clearings within a forest stand must not fall through into
                // dry pasture species, which made pale stripes in Signal Hill.
                var forestPlant = cover == VegetationCoverType.Woodland && !drylandWoodlot;
                if (forestPlant || mountainBikeScrub)
                    kind = speciesPatch < .58f ? "fern" : "shrub";
                else if (openDryland)
                    kind = speciesPatch < .08f ? "field-bush"
                        : speciesPatch < .34f ? "dry-grass"
                        : speciesPatch < .84f ? "tussock" : "shrub";
                else if (cover is VegetationCoverType.Meadow or VegetationCoverType.ConservativeScrub or VegetationCoverType.Woodland)
                    // Tussock is the stronger mid-distance silhouette in open
                    // dry country. Keep short straw grass in the mix, but do
                    // not let it dominate as pale pinpricks beside the track.
                    kind = speciesPatch < .14f ? "field-bush"
                        : speciesPatch < .42f ? "dry-grass"
                        : speciesPatch < .80f ? "tussock" : "shrub";
                else
                    kind = choice < .64f ? "shrub" : choice < .91f ? "fern" : "dry-grass";

                var (width, height) = kind switch
                {
                    "fern" => cover == VegetationCoverType.Woodland && !drylandWoodlot
                        ? (Range(random, 1.14f, 1.62f), Range(random, .88f, 1.34f))
                        : (Range(random, 1.06f, 1.52f), Range(random, .76f, 1.14f)),
                    "shrub" => cover == VegetationCoverType.Woodland && !drylandWoodlot
                        ? (Range(random, 1.36f, 1.92f), Range(random, 1.00f, 1.46f))
                        : openDryland
                            ? (Range(random, .96f, 1.52f), Range(random, .68f, 1.02f))
                            : (Range(random, .88f, 1.40f), Range(random, .64f, 1.02f)),
                    "field-bush" => openDryland
                        ? (Range(random, .70f, 1.10f), Range(random, .54f, .86f))
                        : (Range(random, .82f, 1.28f), Range(random, .58f, .92f)),
                    "flax" => (Range(random, 1.00f, 1.45f), Range(random, .82f, 1.32f)),
                    "tussock" => openDryland
                    ? (Range(random, 1.00f, 1.62f), Range(random, .72f, 1.10f))
                        : (Range(random, 1.06f, 1.48f), Range(random, .72f, 1.04f)),
                    "dry-grass" => openDryland
                        ? (Range(random, .58f, .98f), Range(random, .38f, .68f))
                        : (Range(random, .84f, 1.26f), Range(random, .50f, .82f)),
                    _ => openDryland
                        ? (Range(random, 1.12f, 1.66f), Range(random, .90f, 1.34f))
                        : (Range(random, 1.06f, 1.52f), Range(random, .76f, 1.14f))
                };
                // Keep the patch centres sparse and irregular, but use enough
                // small members inside each patch to read at riding distance.
                // The first landscape render was statistically populated yet
                // looked bare because 20-30 silhouettes were scattered across
                // each 50-100 m² patch footprint.
                // One selected patch used to fan out into 90–170 separate grass
                // MultiMesh instances. That inflated a 500 m dryland pilot to
                // 64k undergrowth instances while still reading as repeated
                // pinpricks. Use compact, irregular groups; the terrain palette
                // and patch scale carry the broad vegetation mass between them.
                var clusterCount = cover == VegetationCoverType.Woodland && !drylandWoodlot && kind == "fern" ? random.Next(38, 53)
                    : cover == VegetationCoverType.Woodland && !drylandWoodlot && kind == "shrub" ? random.Next(28, 40)
                    : mountainBikeScrub && kind == "fern" ? random.Next(12, 20)
                    : mountainBikeScrub && kind == "shrub" ? random.Next(10, 16)
                    : kind == "dry-grass" ? random.Next(openDryland ? 38 : 8, openDryland ? 58 : 15)
                    : kind == "tussock" ? random.Next(openDryland ? 44 : 9, openDryland ? 64 : 17)
                    : kind == "flax" ? random.Next(6, 12)
                    : kind == "fern" ? random.Next(5, 10)
                    : kind == "shrub" && openDryland ? random.Next(8, 14)
                    : kind == "shrub" ? random.Next(5, 10)
                    : kind == "field-bush" && openDryland ? random.Next(6, 11)
                    : kind == "field-bush" ? random.Next(2, 5) : random.Next(1, 3);
                var clusterFill = kind is "dry-grass" or "tussock"
                    ? Mathf.Lerp(.82f, 1.18f, clustering)
                    : Mathf.Lerp(.70f, 1.48f, clustering);
                clusterCount = Math.Max(1, (int)MathF.Round(clusterCount * clusterFill));
                var clusterRadius = cover == VegetationCoverType.Woodland && !drylandWoodlot && kind == "fern" ? Range(random, 4.6f, 7.2f)
                    : cover == VegetationCoverType.Woodland && !drylandWoodlot && kind == "shrub" ? Range(random, 4.8f, 7.3f)
                    : mountainBikeScrub && kind == "fern" ? Range(random, 4.5f, 8.0f)
                    : mountainBikeScrub && kind == "shrub" ? Range(random, 4.0f, 7.0f)
                    : kind == "dry-grass" ? Range(random, openDryland ? 8.0f : 7.2f, openDryland ? 15.0f : 11.0f)
                    : kind == "tussock" ? Range(random, openDryland ? 8.0f : 4.2f,
                        openDryland ? 16.0f : 7.0f)
                    : kind == "flax" ? Range(random, 5.0f, 8.0f)
                    : kind == "field-bush" && openDryland ? Range(random, 5.5f, 9.0f)
                    : kind == "shrub" && openDryland ? Range(random, 6.0f, 10.0f)
                    : kind == "field-bush" ? Range(random, 3.2f, 6.0f)
                    : kind == "fern" ? Range(random, 4.3f, 7.2f)
                    : Range(random, 5.0f, 9.5f);
                var clusterAxis = random.NextSingle() * Mathf.Tau;
                // Similar-size elongated patches lined up along neighboring
                // hill contours in the first dryland render. Let the random
                // orientation and radius carry the patch shape instead.
                var clusterStretch = Range(random, .86f, openDryland ? 1.18f : 1.32f);
                var clusterAxisX = MathF.Cos(clusterAxis);
                var clusterAxisZ = MathF.Sin(clusterAxis);
                for (var clusterIndex = 0; clusterIndex < clusterCount; clusterIndex++)
                {
                    if (yieldBetweenBatches is not null && (clusterIndex & 3) == 3)
                        await yieldBetweenBatches();
                    var angle = random.NextSingle() * Mathf.Tau;
                    var distance = MathF.Sqrt(random.NextSingle()) * clusterRadius;
                    var localX = MathF.Cos(angle) * distance * clusterStretch;
                    var localZ = MathF.Sin(angle) * distance / clusterStretch;
                    var candidate = point + new Vector3(
                        clusterAxisX * localX - clusterAxisZ * localZ, 0,
                        clusterAxisZ * localX + clusterAxisX * localZ);
                    if (!_terrainSampler.TrySample(candidate, out var clusterGround, out var clusterNormal)
                        || !VegetationTerrainSampler.IsWithinSlope(clusterNormal,
                            cover == VegetationCoverType.Woodland ? 48 : 56)) continue;
                    var memberKind = kind;
                    if (cover == VegetationCoverType.Woodland && !drylandWoodlot
                        && (kind is "fern" or "shrub") && random.NextSingle() < .26f)
                        memberKind = kind == "fern" ? "shrub" : "fern";
                    else if (openDryland && (kind is "tussock" or "dry-grass")
                        && random.NextSingle() < .32f)
                        memberKind = kind == "tussock" ? "dry-grass" : "tussock";
                    var speciesScale = memberKind == kind ? 1f
                        : memberKind == "shrub" ? 1.12f
                        : memberKind == "tussock" ? 1.08f : .92f;
                    var memberWidth = width * Range(random, .72f, 1.18f) * speciesScale;
                    var memberHeight = height * Range(random, .74f, 1.16f) * speciesScale;
                    // Keep individual tussock crowns below shrub scale. Earlier
                    // landscape multipliers made their radial blades read as
                    // oversized leaves; blue-noise field density carries the
                    // wider ground-cover impression instead.
                    if (openDryland && memberKind == "shrub") memberWidth *= .84f;
                    if (!ClearOfRideable(clusterGround, memberWidth * .55f)) continue;
                    Plant(memberKind, clusterGround, memberWidth, memberHeight, clusterNormal,
                        nearest.DistanceMeters);
                    if (plants < 4)
                    {
                        var sampleNearest = _index.Nearest(new System.Numerics.Vector3(
                            clusterGround.X, clusterGround.Y, clusterGround.Z));
                        GD.Print($"[LandscapePlantSample] route={_routeId} kind={kind} " +
                            $"position=({clusterGround.X:F1},{clusterGround.Y:F1},{clusterGround.Z:F1}) " +
                            $"nearest=({sampleNearest.Position.X:F1},{sampleNearest.Position.Y:F1},{sampleNearest.Position.Z:F1}) " +
                            $"routeDistance={sampleNearest.DistanceMeters:F1}m lateral={Math.Sqrt(sampleNearest.DistanceSquared):F1}m " +
                            $"size=({memberWidth:F1},{memberHeight:F1})");
                    }
                    plants++;
                    var plantRouteDistance = Math.Sqrt(_index.Nearest(new System.Numerics.Vector3(
                        clusterGround.X, clusterGround.Y, clusterGround.Z)).DistanceSquared);
                    if (plantRouteDistance < 20) plantsWithin20m++;
                    if (plantRouteDistance < 50) plantsWithin50m++;
                }
            }

            // Mapped woodland controls the denser canopy fill. Outside mapped cover,
            // the mountain-bike default permits only occasional native-looking trees.
            if (plantCanopy)
            {
                // Keep trunks and root bases clear of the rideable surface while
                // allowing the outer crown to form broken overhead canopy.
                var minimumCanopySpacing = drylandWoodlot ? Range(random, 6.2f, 9.2f)
                    : cover == VegetationCoverType.Woodland ? Range(random, 3.1f, 4.4f)
                    : openDryland ? Range(random, 8.0f, 12.0f)
                    : mountainBikeScrub ? Range(random, 3.8f, 5.2f)
                    : _profile == SceneryProfile.MountainBike
                    ? Mathf.Lerp(6.4f, 4.9f, canopyPatch)
                    : cover == VegetationCoverType.Meadow ? Range(random, 14f, 20f) : 16.0f;
                // A selected blue-noise point is a grove centre. Strong patches
                // emit larger groups, while low-signal areas keep occasional
                // solitary trees and clearings. Member spacing, rotation, height,
                // species and group radius vary from the deterministic cell seed.
                var groupCount = drylandWoodlot ? random.Next(2, 5)
                    : cover == VegetationCoverType.Woodland && canopyPatch > .80f ? random.Next(12, 19)
                    : cover == VegetationCoverType.Woodland && canopyPatch > .56f ? random.Next(7, 12)
                    : cover == VegetationCoverType.Woodland ? random.Next(2, 5)
                    : mountainBikeScrub ? random.Next(2, 4)
                    : openDryland && canopyPatch > .76f ? random.Next(3, 6)
                    : openDryland ? random.Next(1, 3)
                    : cover == VegetationCoverType.Meadow ? random.Next(1, 3)
                    : cover == VegetationCoverType.ConservativeScrub && _profile == SceneryProfile.GravelTrail
                        ? random.Next(2, 4) : 1;
                var groupRadius = drylandWoodlot ? Range(random, 5f, 10f)
                    : cover == VegetationCoverType.Woodland && canopyPatch > .80f ? Range(random, 14.0f, 24.0f)
                    : cover == VegetationCoverType.Woodland && groupCount > 1 ? Range(random, 7.5f, 13.0f)
                    : cover == VegetationCoverType.Woodland ? 0f
                    : mountainBikeScrub ? Range(random, 6.0f, 11.0f)
                    : openDryland ? Range(random, 5f, 10f)
                    : cover == VegetationCoverType.Meadow ? Range(random, 10f, 19f)
                    : cover == VegetationCoverType.ConservativeScrub && _profile == SceneryProfile.GravelTrail
                        ? Range(random, 12f, 24f) : 0f;
                var forestEnvironment = cover == VegetationCoverType.Woodland && !drylandWoodlot || mountainBikeScrub;
                var groupTreeChoice = random.NextSingle();
                var groupTreeKind = drylandWoodlot
                    ? groupTreeChoice < .72f ? "poplar" : "broadleaf"
                    : openDryland && groupTreeChoice < .22f ? "poplar"
                    : forestEnvironment && groupTreeChoice < .12f ? "conifer"
                    : forestEnvironment && groupTreeChoice < .17f ? "cabbage" : "broadleaf";
                var treeGroupAxis = random.NextSingle() * Mathf.Tau;
                var treeGroupStretch = cover == VegetationCoverType.Woodland ? Range(random, .82f, 1.24f)
                    : openDryland ? Range(random, .92f, 1.16f) : Range(random, 1.0f, 1.22f);
                var treeGroupAxisX = MathF.Cos(treeGroupAxis);
                var treeGroupAxisZ = MathF.Sin(treeGroupAxis);
                for (var treeIndex = 0; treeIndex < groupCount; treeIndex++)
                {
                    if (yieldBetweenBatches is not null && (treeIndex & 15) == 15)
                        await yieldBetweenBatches();
                    var angle = random.NextSingle() * Mathf.Tau;
                    // Grove members favour the interior of irregular stands.
                    // Uniform disk sampling put too many trees at each patch
                    // edge, where neighbouring patches joined into parallel
                    // looking belts on broad slopes.
                    var radiusPower = openDryland ? 1.35f : forestEnvironment ? 1.18f : .50f;
                    var radius = MathF.Pow(random.NextSingle(), radiusPower) * groupRadius;
                    var localX = MathF.Cos(angle) * radius * treeGroupStretch;
                    var localZ = MathF.Sin(angle) * radius / treeGroupStretch;
                    var treePosition = ground + new Vector3(
                        treeGroupAxisX * localX - treeGroupAxisZ * localZ, 0,
                        treeGroupAxisZ * localX + treeGroupAxisX * localZ);
                    if (!_terrainSampler.TrySample(treePosition, out var treeGround, out var treeNormal)
                        || !VegetationTerrainSampler.IsWithinSlope(treeNormal,
                            cover == VegetationCoverType.Woodland ? 48 : 56)) continue;
                    if (fieldCanopyPositions.Any(existing => existing.DistanceTo(treeGround) < minimumCanopySpacing))
                    {
                        canopySpacingRejected++;
                        continue;
                    }
                    // Allow mature crowns to shape the trail edge and bridge part
                    // of the view while leaving a clear escape envelope around the
                    // full rideable surface.
                    var treeCorridorClearance = cover == VegetationCoverType.Meadow ? Range(random, 3.8f, 5.2f)
                        : _profile == SceneryProfile.MountainBike ? Range(random, 1.9f, 2.7f) : 4.2f;
                    if (!ClearOfRideable(treeGround, treeCorridorClearance))
                    {
                        canopyCorridorRejected++;
                        continue;
                    }
                    // Select species per patch rather than per trunk. This makes
                    // pines, mixed native canopies, and dryland shelter groups read
                    // as distinct stands without route-name-specific placement.
                    var treeKind = groupTreeKind;
                    if (forestEnvironment && random.NextSingle() < .38f)
                    {
                        // Preserve broad stands, with enough neighbouring
                        // species to keep repeated crowns from lining up as one
                        // imported model family.
                        var secondary = random.NextSingle();
                        treeKind = groupTreeKind == "conifer"
                            ? secondary < .78f ? "broadleaf" : "cabbage"
                            : secondary < .83f ? "broadleaf"
                            : secondary < .94f ? "conifer" : "cabbage";
                    }
                    var matureTreeHeight = cover == VegetationCoverType.Woodland && !drylandWoodlot
                        ? Range(random, 8.0f, 14.0f)
                        : cover == VegetationCoverType.Meadow || drylandWoodlot
                            ? Range(random, 6.0f, 9.5f) : Range(random, 7.4f, 11.5f);
                    // Keep crown size tied to the regional tree height while the
                    // new opaque WODRA silhouettes add natural branch breakup.
                    var crownRatio = treeKind switch
                    {
                    "conifer" => cover == VegetationCoverType.Woodland
                        ? Range(random, .53f, .68f) : Range(random, .44f, .56f),
                        "cabbage" => Range(random, .30f, .39f),
                    _ => cover == VegetationCoverType.Woodland && !drylandWoodlot
                        ? Range(random, .78f, .92f) : Range(random, .42f, .54f)
                    };
                    var width = matureTreeHeight * crownRatio;
                    if (treeKind == "cabbage")
                    {
                        matureTreeHeight = Range(random, 8.5f, 13.5f);
                        width = matureTreeHeight * crownRatio;
                    }
                    if (treeKind == "poplar" && cover == VegetationCoverType.Meadow)
                    {
                        matureTreeHeight = Range(random, 12.0f, 18.0f);
                        width = matureTreeHeight * Range(random, .32f, .43f);
                    }
                    // Per-tree scale variation breaks identical crowns within a cluster
                    // while preserving the deterministic cell-seeded distribution.
                    var individualWidthScale = Range(random, .72f, 1.26f);
                    var individualHeightScale = Range(random, .74f, 1.25f);
                    Plant(treeKind, treeGround, width * individualWidthScale,
                        matureTreeHeight * individualHeightScale, treeNormal, nearest.DistanceMeters);
                    fieldCanopyPositions.Add(treeGround);
                    canopyTrees++;
                    var routeLeft = new Vector2(-nearest.Direction.Y, nearest.Direction.X).Normalized();
                    var delta = new Vector2(treeGround.X - nearest.Position.X, treeGround.Z - nearest.Position.Z);
                    var signedLateral = delta.Dot(routeLeft);
                    var treeRouteDistance = delta.Length();
                    if (treeRouteDistance < 20) canopyNear20++;
                    if (treeRouteDistance < 50)
                    {
                        canopyNear50++;
                        if (signedLateral > 0) canopyLeft50++;
                        else canopyRight50++;
                    }
                    if (treeRouteDistance < 100) canopyNear100++;
                }
            }

            // Schist outcrops belong on exposed, locally rough ground. Sampling
            // noise alone created the conspicuous continuous rock band at the
            // pasture horizon, so flat meadow cells now receive almost no rocks.
            var rockPatch = SmoothStep(.40f, .68f, macro * .52f + patch * .48f);
                var rockExposure = (cover == VegetationCoverType.Woodland
                ? Math.Clamp((.14f + Math.Max(0f, .985f - normal.Y) * .56f) * rockPatch, 0f, .34f)
                    : cover is VegetationCoverType.Meadow or VegetationCoverType.ConservativeScrub
                    ? Math.Clamp(((_biomeProfile == "dryland" ? .78f : .50f)
                        + Math.Max(0f, .985f - normal.Y) * .82f) * rockPatch,
                        0f, _biomeProfile == "dryland" ? .92f : .82f)
                    : 0f) * candidateDensityScale
                    * (_biomeProfile == "dryland" ? 1.18f : 1f);
            if (rockExposure > 0 && HashUnit(cellSeed, 4) < rockExposure
                && ClearOfRideable(ground, .72f))
            {
                var outcropCount = cover == VegetationCoverType.Woodland ? random.Next(2, 4)
                    : _biomeProfile == "dryland" ? random.Next(3, 6) : random.Next(3, 6);
                var outcropRadius = _biomeProfile == "dryland" ? Range(random, 7.0f, 16.0f)
                    : Range(random, 4.2f, 10.0f);
                for (var outcropIndex = 0; outcropIndex < outcropCount; outcropIndex++)
                {
                    if (yieldBetweenBatches is not null && (outcropIndex & 3) == 3)
                        await yieldBetweenBatches();
                    var angle = random.NextSingle() * Mathf.Tau;
                    var distance = outcropIndex == 0 ? 0f : MathF.Sqrt(random.NextSingle()) * outcropRadius;
                    var candidate = ground + new Vector3(Mathf.Cos(angle) * distance, 0,
                        Mathf.Sin(angle) * distance);
                    if (!_terrainSampler.TrySample(candidate, out var rockGround, out var rockNormal)
                        || !VegetationTerrainSampler.IsWithinSlope(rockNormal, 52)
                        || !ClearOfRideable(rockGround, .82f)) continue;
                    var widthRock = cover == VegetationCoverType.Woodland
                        ? Range(random, .85f, 2.25f)
                        : _biomeProfile == "dryland" ? Range(random, 1.8f, 3.5f)
                        : Range(random, 1.8f, 4.3f);
                    // Keep the measured footprint proportional to the actual
                    // instance scale; the earlier fixed .82 m check let the
                    // largest rocks crowd the edge of the riding corridor.
                    if (!ClearOfRideable(rockGround, widthRock * .74f)) continue;
                    var rockHeightScale = _biomeProfile == "dryland"
                        ? Range(random, .36f, .58f) : Range(random, .44f, .70f);
                    Add("rock", rockGround + rockNormal * .035f,
                        new Vector3(widthRock, widthRock * rockHeightScale,
                            widthRock * Range(random, .82f, 1.25f)),
                        Range(random, 0, Mathf.Tau), rockNormal, nearest.DistanceMeters);
                    fieldRockPositions.Add(rockGround);
                    rocks++;
                    var rockLateralDistance = Math.Sqrt(_index.Nearest(new System.Numerics.Vector3(
                        rockGround.X, rockGround.Y, rockGround.Z)).DistanceSquared);
                    if (rockLateralDistance < 20) rocksWithin20m++;
                    if (rockLateralDistance < 50) rocksWithin50m++;
                    if (rockLateralDistance < 100) rocksWithin100m++;
                }
            }
        }

        BakeVegetationContactMap(fieldCanopyPositions, undergrowthPatchCentres, fieldRockPositions);
        GD.Print($"[LandscapeField] route={_routeId} section={_start:F0}-{_end:F0}m reach={fieldReachMeters:F0}m " +
            $"coverMasks={masks.Count} undergrowth={plants} undergrowthWithin20m={plantsWithin20m} " +
            $"undergrowthWithin50m={plantsWithin50m} mappedTrees={mappedTreesPlaced}/" +
            $"{mappedTreeCandidates} mappedRejected={mappedTreesRejected} " +
            $"duplicateGeneratedTreesSkipped={duplicateGeneratedTreesSkipped} " +
            $"schematicTreeRowsSkipped={schematicTreeRowsSkipped} canopyTrees={canopyTrees} " +
            $"canopyNear20m={canopyNear20} canopyNear50m={canopyNear50} " +
            $"canopyLeft50m={canopyLeft50} canopyRight50m={canopyRight50} canopyNear100m={canopyNear100} " +
            $"canopyCandidates={canopyCandidates} terrainRejected={canopyTerrainRejected} " +
            $"slopeRejected={canopySlopeRejected} spacingRejected={canopySpacingRejected} " +
            $"corridorRejected={canopyCorridorRejected} rocks={rocks} " +
            $"rocksWithin20m={rocksWithin20m} rocksWithin50m={rocksWithin50m} " +
            $"rocksWithin100m={rocksWithin100m} seed={routeSeed:X16}");
        GD.Print($"[LandscapeBatching] route={_routeId} tileSize={LandscapeBatchTileSizeMeters:F0}m " +
            $"spatialTiles={_landscapeBatchIds.Count} typedBatches={_instances.Count} lodOrigin=batch-centroid");
        GD.Print($"[LandscapeCanopyDistribution] route={_routeId} candidates={canopyCandidates} " +
            $"placed={canopyTrees} terrainRejected={canopyTerrainRejected} slopeRejected={canopySlopeRejected} " +
            $"treeSpacingRejected={canopySpacingRejected} " +
            $"corridorRejected={canopyCorridorRejected} " +
            $"within20m={canopyNear20} within50m={canopyNear50} left50m={canopyLeft50} " +
            $"right50m={canopyRight50} within100m={canopyNear100}");
        foreach (var mask in masks)
        {
            var centre = mask.Ring.Aggregate(NVector2.Zero, (sum, point) => sum + point) / mask.Ring.Length;
            var nearest = _index.Nearest(new System.Numerics.Vector3(centre.X, 0, centre.Y));
            GD.Print($"[LandscapeCover] route={_routeId} osm={mask.OsmId} cover={mask.Cover} " +
                $"area={mask.AreaSquareMeters:F0}m2 nearestRoute={nearest.DistanceMeters:F0}m " +
                $"lateral={Math.Sqrt(nearest.DistanceSquared):F1}m edgeFeather={mask.EdgeFeatherMeters:F0}m");
        }
    }

    private void BakeVegetationContactMap(IReadOnlyList<Vector3> treePositions,
        IReadOnlyList<Vector2> understoryPatchCentres, IReadOnlyList<Vector3> rockPositions)
    {
        if (_landscapeBiomeMap is null
            || (treePositions.Count == 0 && understoryPatchCentres.Count == 0 && rockPositions.Count == 0)) return;
        var image = _landscapeBiomeMap.GetImage();
        var width = image.GetWidth();
        var height = image.GetHeight();
        // Bake soft, low-amplitude contact into the already sampled biome map.
        // This gives Low/Medium a grounded look without adding a per-instance
        // shadow pass on integrated and modest GPUs.
        void Stamp(float xWorld, float zWorld, float radiusMeters, float maximumOcclusion)
        {
            var u = (xWorld - _landscapeBiomeBounds.X) / _landscapeBiomeBounds.Z;
            var v = (zWorld - _landscapeBiomeBounds.Y) / _landscapeBiomeBounds.W;
            if (u is < 0 or > 1 || v is < 0 or > 1) return;
            var centreX = (int)MathF.Round(u * (width - 1));
            var centreY = (int)MathF.Round(v * (height - 1));
            var radiusX = Math.Max(1f, radiusMeters / _landscapeBiomeBounds.Z * (width - 1));
            var radiusY = Math.Max(1f, radiusMeters / _landscapeBiomeBounds.W * (height - 1));
            var minX = Math.Max(0, centreX - (int)MathF.Ceiling(radiusX));
            var maxX = Math.Min(width - 1, centreX + (int)MathF.Ceiling(radiusX));
            var minY = Math.Max(0, centreY - (int)MathF.Ceiling(radiusY));
            var maxY = Math.Min(height - 1, centreY + (int)MathF.Ceiling(radiusY));
            for (var y = minY; y <= maxY; y++)
            for (var x = minX; x <= maxX; x++)
            {
                var dx = (x - centreX) / radiusX;
                var dy = (y - centreY) / radiusY;
                var distance = MathF.Sqrt(dx * dx + dy * dy);
                if (distance >= 1f) continue;
                var fade = 1f - distance;
                var strength = maximumOcclusion * fade * fade;
                var pixel = image.GetPixel(x, y);
                image.SetPixel(x, y, new Color(pixel.R, pixel.G, Math.Max(pixel.B, strength), pixel.A));
            }
        }
        foreach (var tree in treePositions) Stamp(tree.X, tree.Z, 4.8f, .74f);
        foreach (var patch in understoryPatchCentres) Stamp(patch.X, patch.Y,
            _biomeProfile == "woodland" ? 3.2f : 2.7f, .36f);
        foreach (var rock in rockPositions) Stamp(rock.X, rock.Z, 2.2f, .25f);
        _landscapeBiomeMap.Update(image);
        GD.Print($"[LandscapeContactMap] route={_routeId} trees={treePositions.Count} " +
            $"understoryPatches={understoryPatchCentres.Count} rocks={rockPositions.Count} map={width}x{height} " +
            "treeRadius=3.6m understoryRadius=" + (_biomeProfile == "woodland" ? "2.8m" : "2.3m") +
            " treeOcclusion=.68 maxOcclusion=.68");
    }

    private List<LandCoverMask> BuildLandCoverMasks()
    {
        var masks = new List<LandCoverMask>();
        if (_vegetationData is null) return masks;
        foreach (var area in _vegetationData.Areas.OrderByDescending(item => item.AreaSquareMeters).ThenBy(item => item.OsmId))
        {
            var cover = VegetationEnvironmentClassifier.ClassifyArea(area.Category);
            if (cover is VegetationCoverType.None || area.Polygon.Length < 4 || area.BaseElevationMeters is null) continue;
            var ring = area.Polygon.Select(coordinate => _route.GetPositionForCoordinate(
                coordinate[1], coordinate[0], area.BaseElevationMeters.Value))
                .Select(position => new NVector2(position.X, position.Z)).ToArray();
            masks.Add(new LandCoverMask(cover, ring,
                new NVector2(ring.Min(point => point.X), ring.Min(point => point.Y)),
                new NVector2(ring.Max(point => point.X), ring.Max(point => point.Y)),
                area.AreaSquareMeters, area.OsmId,
                cover == VegetationCoverType.Woodland
                    ? _profile == SceneryProfile.MountainBike ? 144f : 10f
                    : cover == VegetationCoverType.Meadow ? 36f : 0f));
        }
        return masks;
    }

    private static LandCoverSample? CoverAt(Vector3 point, IReadOnlyList<LandCoverMask> masks)
        => CoverAt(new NVector2(point.X, point.Z), masks);

    private static LandCoverSample? CoverAt(NVector2 p, IReadOnlyList<LandCoverMask> masks)
    {
        var woodlandInfluence = 0f;
        var drylandInfluence = 0f;
        foreach (var mask in masks)
        {
            // OSM woodland outlines are generalized, but a large buffer around
            // a narrow shelterbelt turns open gravel country into tree rows.
            // MTB woodland gets a wider shared edge; other environments retain
            // the mapped core with a modest, terrain-aware transition.
            var edgeFeather = mask.EdgeFeatherMeters;
            if (p.X < mask.Min.X - edgeFeather || p.X > mask.Max.X + edgeFeather
                || p.Y < mask.Min.Y - edgeFeather || p.Y > mask.Max.Y + edgeFeather) continue;
            var inside = false;
            var distanceToEdge = float.PositiveInfinity;
            for (var i = 0; i < mask.Ring.Length; i++)
            {
                var a = mask.Ring[i];
                var b = mask.Ring[(i + 1) % mask.Ring.Length];
                if ((a.Y > p.Y) != (b.Y > p.Y)
                    && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
                var segment = b - a;
                var lengthSquared = segment.LengthSquared();
                var t = lengthSquared > 1e-5f
                    ? Math.Clamp(NVector2.Dot(p - a, segment) / lengthSquared, 0f, 1f) : 0f;
                distanceToEdge = Math.Min(distanceToEdge, NVector2.Distance(p, a + segment * t));
            }
            if (inside) return new LandCoverSample(mask.Cover,
                mask.Cover == VegetationCoverType.Woodland ? 1f : 0f,
                mask.Cover == VegetationCoverType.Meadow ? 1f : 0f);
            if (mask.Cover == VegetationCoverType.Woodland && distanceToEdge < edgeFeather)
            {
                var influence = 1f - SmoothStep(0f, edgeFeather, distanceToEdge);
                woodlandInfluence = Math.Max(woodlandInfluence, influence);
            }
            else if (mask.Cover == VegetationCoverType.Meadow && distanceToEdge < edgeFeather)
            {
                var influence = 1f - SmoothStep(0f, edgeFeather, distanceToEdge);
                drylandInfluence = Math.Max(drylandInfluence, influence);
            }
        }
        if (woodlandInfluence <= 0f && drylandInfluence <= 0f) return null;
        return new LandCoverSample(woodlandInfluence >= drylandInfluence
            ? VegetationCoverType.Woodland : VegetationCoverType.Meadow,
            woodlandInfluence, drylandInfluence);
    }

    private VegetationCoverType LandscapeDefaultCover() => _biomeProfile switch
    {
        "woodland" => VegetationCoverType.Woodland,
        "dryland" => VegetationCoverType.Meadow,
        _ => VegetationEnvironmentClassifier.ConservativeRouteDefault(_routeDefinition)
    };

    private LandscapeBiomeMapRequest BuildLandscapeBiomeMapRequest()
    {
        var section = _route.Samples.Where(sample => sample.DistanceMeters >= _start - 12
                && sample.DistanceMeters <= _end + 12).ToArray();
        if (section.Length == 0) throw new InvalidOperationException("Landscape biome map needs route samples.");
        var reach = LandscapeFieldReachMeters();
        var minX = section.Min(sample => sample.Position.X) - reach;
        var maxX = section.Max(sample => sample.Position.X) + reach;
        var minZ = section.Min(sample => sample.Position.Z) - reach;
        var maxZ = section.Max(sample => sample.Position.Z) + reach;
        var defaultCover = LandscapeDefaultCover();
        return new LandscapeBiomeMapRequest(1024, minX, maxX, minZ, maxZ, BuildLandCoverMasks(),
            defaultCover is VegetationCoverType.ConservativeScrub or VegetationCoverType.Woodland,
            defaultCover == VegetationCoverType.Meadow, LandscapeFieldSeed(), _biomeProfile, _profile,
            _index, _profile == SceneryProfile.MountainBike
                ? TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters * .5f
                : TrailEnvironmentBuilder.RideableTrailWidthMeters * .5f,
            _routeId, _start, _end);
    }

    private async Task<(ImageTexture Texture, Vector4 Bounds)> BuildLandscapeBiomeMapAsync(
        CancellationToken cancellationToken)
    {
        var request = BuildLandscapeBiomeMapRequest();
        var pixels = await Task.Run(() => BuildLandscapeBiomeMapPixels(request, cancellationToken),
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var texture = CreateLandscapeBiomeMapTexture(request, pixels, out var bounds);
        return (texture, bounds);
    }

    private static LandscapeBiomeMapPixels BuildLandscapeBiomeMapPixels(
        LandscapeBiomeMapRequest request, CancellationToken cancellationToken)
    {
        var resolution = request.Resolution;
        var pixels = new byte[resolution * resolution * 4];
        var forestPixels = 0;
        var drylandPixels = 0;
        var proceduralWoodlandPixels = 0;
        var drylandLowMaskPixels = 0;
        var drylandMidMaskPixels = 0;
        var drylandHighMaskPixels = 0;
        var nearestScratch = request.RouteIndex.CreateNearestQueryScratch();
        for (var y = 0; y < resolution; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var z = Lerp(request.MinZ, request.MaxZ, y / (resolution - 1f));
            for (var x = 0; x < resolution; x++)
            {
                var point = new NVector2(Lerp(request.MinX, request.MaxX, x / (resolution - 1f)), z);
                var cover = CoverAt(point, request.Masks);
                var forest = cover?.WoodlandInfluence ?? 0f;
                var dryland = cover?.DrylandInfluence ?? 0f;
                if (request.UseWoodlandDefault && cover is null)
                {
                    var patchSignal = LandscapePatchValue(point.X, point.Y, request.DefaultSeed);
                    forest = request.BiomeProfile == "woodland"
                        ? .86f * WoodlandPatchInfluence(point.X, point.Y, request.DefaultSeed)
                        : .64f * SmoothStep(.31f, .67f, patchSignal);
                    if (forest > .05f) proceduralWoodlandPixels++;
                }
                else if (request.BiomeProfile == "woodland" && cover?.Cover == VegetationCoverType.Woodland)
                    forest *= WoodlandPatchInfluence(point.X, point.Y, request.DefaultSeed);
                else if (request.BiomeProfile == "woodland" && cover?.Cover == VegetationCoverType.Meadow)
                {
                    var proceduralWoodland = .76f * WoodlandPatchInfluence(point.X, point.Y, request.DefaultSeed);
                    forest = Math.Max(forest, proceduralWoodland);
                    dryland *= 1f - proceduralWoodland;
                    if (proceduralWoodland > .05f) proceduralWoodlandPixels++;
                }
                else if (request.BiomeProfile == "dryland" && cover?.Cover == VegetationCoverType.Meadow)
                {
                    var patchSignal = LandscapePatchValue(point.X, point.Y, request.DefaultSeed);
                    dryland = cover.Value.DrylandInfluence * Lerp(.28f, 1f,
                        SmoothStep(.22f, .80f, patchSignal));
                }
                else if (request.UseDrylandDefault && cover is null)
                    dryland = .18f + .82f * SmoothStep(.48f, .75f,
                        LandscapePatchValue(point.X, point.Y, request.DefaultSeed));

                if (forest > .05f) forestPixels++;
                if (dryland > .05f) drylandPixels++;
                if (dryland < .35f) drylandLowMaskPixels++;
                else if (dryland < .65f) drylandMidMaskPixels++;
                else drylandHighMaskPixels++;
                var nearest = request.RouteIndex.Nearest(new NVector3(point.X, 0, point.Y), nearestScratch);
                var trailEdge = 1f - SmoothStep(request.RideableHalfWidth + .15f,
                    request.RideableHalfWidth + 9.0f, (float)Math.Sqrt(nearest.DistanceSquared));
                var offset = (y * resolution + x) * 4;
                pixels[offset] = ToRgba8(forest);
                pixels[offset + 1] = ToRgba8(dryland);
                pixels[offset + 2] = 0;
                pixels[offset + 3] = ToRgba8(trailEdge);
            }
        }
        return new LandscapeBiomeMapPixels(pixels, forestPixels, drylandPixels,
            proceduralWoodlandPixels, drylandLowMaskPixels, drylandMidMaskPixels, drylandHighMaskPixels);
    }

    private ImageTexture CreateLandscapeBiomeMapTexture(LandscapeBiomeMapRequest request,
        LandscapeBiomeMapPixels pixels, out Vector4 bounds)
    {
        bounds = new Vector4(request.MinX, request.MinZ,
            Math.Max(1f, request.MaxX - request.MinX), Math.Max(1f, request.MaxZ - request.MinZ));
        var image = Image.CreateFromData(request.Resolution, request.Resolution, false,
            Image.Format.Rgba8, pixels.Data);
        var texture = ImageTexture.CreateFromImage(image);
        GD.Print($"[LandscapeBiomeMap] route={request.RouteId} section={request.SectionStart:F0}-{request.SectionEnd:F0}m " +
            $"size={request.Resolution}x{request.Resolution} woodlandPixels={pixels.ForestPixels} " +
            $"proceduralWoodlandPixels={pixels.ProceduralWoodlandPixels} drylandPixels={pixels.DrylandPixels} " +
            $"drylandMaskBins=<.35:{pixels.DrylandLowMaskPixels},.35-.65:{pixels.DrylandMidMaskPixels},>=.65:{pixels.DrylandHighMaskPixels}> " +
            $"defaultDryland={request.UseDrylandDefault} trailEdgeBand=9.0m " +
            $"bounds=({request.MinX:F0},{request.MinZ:F0},{request.MaxX:F0},{request.MaxZ:F0})");
        return texture;
    }

    private static byte ToRgba8(float value) => (byte)Math.Clamp(
        (int)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f), 0, 255);

    private static float Lerp(float from, float to, float amount) => from + (to - from) * amount;

    private ImageTexture BuildLandscapeBiomeMap(out Vector4 bounds)
    {
        var section = _route.Samples.Where(sample => sample.DistanceMeters >= _start - 12
                && sample.DistanceMeters <= _end + 12).ToArray();
        if (section.Length == 0) throw new InvalidOperationException("Landscape biome map needs route samples.");
        var reach = LandscapeFieldReachMeters();
        var minX = section.Min(sample => sample.Position.X) - reach;
        var maxX = section.Max(sample => sample.Position.X) + reach;
        var minZ = section.Min(sample => sample.Position.Z) - reach;
        var maxZ = section.Max(sample => sample.Position.Z) + reach;
        // The map drives both contact shading and the metre-scale trail verge.
        // At 512 px the 1.3 km pilot field quantised a six metre transition into
        // only a couple of texels, so the ground still met the ribbon abruptly.
        const int resolution = 1024;
        var image = Image.CreateEmpty(resolution, resolution, false, Image.Format.Rgba8);
        var masks = BuildLandCoverMasks();
        var defaultCover = LandscapeDefaultCover();
        var useWoodlandDefault = defaultCover is VegetationCoverType.ConservativeScrub or VegetationCoverType.Woodland;
        var useDrylandDefault = defaultCover == VegetationCoverType.Meadow;
        var defaultSeed = LandscapeFieldSeed();
        var forestPixels = 0;
        var drylandPixels = 0;
        var proceduralWoodlandPixels = 0;
        var drylandLowMaskPixels = 0;
        var drylandMidMaskPixels = 0;
        var drylandHighMaskPixels = 0;
        for (var y = 0; y < resolution; y++)
        for (var x = 0; x < resolution; x++)
        {
            var point = new Vector3(
                Mathf.Lerp(minX, maxX, x / (float)(resolution - 1)), 0,
                Mathf.Lerp(minZ, maxZ, y / (float)(resolution - 1)));
            var cover = CoverAt(point, masks);
            var forest = cover?.WoodlandInfluence ?? 0f;
            var dryland = cover?.DrylandInfluence ?? 0f;
            if (useWoodlandDefault && cover is null)
            {
                // Use the same world-space patch field as vegetation placement
                // so forest-floor material and canopy clusters agree. Earlier
                // independent noise seeds put green ground below open patches.
                var patchSignal = LandscapePatchValue(point.X, point.Z, defaultSeed);
                forest = _biomeProfile == "woodland"
                    ? .86f * WoodlandPatchInfluence(point.X, point.Z, defaultSeed)
                    : .64f * SmoothStep(.31f, .67f, patchSignal);
                if (forest > .05f) proceduralWoodlandPixels++;
            }
            else if (_biomeProfile == "woodland" && cover?.Cover == VegetationCoverType.Woodland)
            {
                // Keep the mapped woodland's ecological signal while allowing
                // the same deterministic field to break its generalized OSM
                // outline into canopy interiors and small natural gaps.
                forest *= WoodlandPatchInfluence(point.X, point.Z, defaultSeed);
            }
            else if (_biomeProfile == "woodland" && cover?.Cover == VegetationCoverType.Meadow)
            {
                var proceduralWoodland = .76f * WoodlandPatchInfluence(point.X, point.Z, defaultSeed);
                forest = Math.Max(forest, proceduralWoodland);
                dryland *= 1f - proceduralWoodland;
                if (proceduralWoodland > .05f) proceduralWoodlandPixels++;
            }
            else if (_biomeProfile == "dryland" && cover?.Cover == VegetationCoverType.Meadow)
            {
                // Mapped pasture is a useful regional prior, not a uniform
                // material mask. Vary its straw cover in broad deterministic
                // patches so exposed soil and rocky ground can read between it.
                var patchSignal = LandscapePatchValue(point.X, point.Z, defaultSeed);
                dryland = cover.Value.DrylandInfluence
                    * Mathf.Lerp(.28f, 1f, SmoothStep(.22f, .80f, patchSignal));
            }
            else if (useDrylandDefault && cover is null)
            {
                // Gravel routes often have little mapped land-use data beyond
                // the trail itself. Use a restrained, noisy dryland prior so
                // Central Otago's soil palette follows the shared environment
                // classification instead of falling back to generic grass.
                // Reuse the placement field's independently rotated scales so
                // ground colour does not expose the same long grid bands as
                // the vegetation mask.
                var variation = LandscapePatchValue(point.X, point.Z, defaultSeed);
                // Let the dryland prior describe a patch of straw cover rather
                // than tinting every landscape pixel the same ochre. Low-mask
                // areas stay available for exposed soil and schist in the shader.
                dryland = .18f + .82f * SmoothStep(.48f, .75f, variation);
            }
            if (forest > .05f) forestPixels++;
            if (dryland > .05f) drylandPixels++;
            if (dryland < .35f) drylandLowMaskPixels++;
            else if (dryland < .65f) drylandMidMaskPixels++;
            else drylandHighMaskPixels++;
            var nearest = _index.Nearest(new System.Numerics.Vector3(point.X, 0, point.Z));
            var rideableHalfWidth = _profile == SceneryProfile.MountainBike
                ? TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters * .5f
                : TrailEnvironmentBuilder.RideableTrailWidthMeters * .5f;
            var trailEdge = 1f - SmoothStep(rideableHalfWidth + .15f, rideableHalfWidth + 9.0f,
                (float)Math.Sqrt(nearest.DistanceSquared));
            // Pilot field placement stamps deterministic vegetation contacts
            // into the blue channel after the land-cover map is sampled.
            image.SetPixel(x, y, new Color(forest, dryland, 0, trailEdge));
        }
        bounds = new Vector4(minX, minZ, Math.Max(1f, maxX - minX), Math.Max(1f, maxZ - minZ));
        var texture = ImageTexture.CreateFromImage(image);
        GD.Print($"[LandscapeBiomeMap] route={_routeId} section={_start:F0}-{_end:F0}m " +
            $"size={resolution}x{resolution} woodlandPixels={forestPixels} proceduralWoodlandPixels={proceduralWoodlandPixels} " +
            $"drylandPixels={drylandPixels} drylandMaskBins=<.35:{drylandLowMaskPixels},.35-.65:{drylandMidMaskPixels},>=.65:{drylandHighMaskPixels}> " +
            $"defaultDryland={useDrylandDefault} trailEdgeBand=9.0m " +
            $"bounds=({minX:F0},{minZ:F0},{maxX:F0},{maxZ:F0})");
        return texture;
    }

    private float LandscapeFieldReachMeters()
    {
        var qualityReach = _quality switch
        {
            "low" => 280f,
            "high" => 520f,
            _ => 380f
        };
        return Math.Clamp(Math.Min(qualityReach,
            Math.Min((float)_world.TerrainCoverageRadiusMeters - 36f, _farDistance * 1.08f)), 180f, 520f);
    }

    private ulong LandscapeFieldSeed() => VegetationAreaTreeGenerator.StableSeed(_routeId, "terrain-field",
        (long)Math.Round(_start), _profile.ToString());

    private static List<(float X, float Z, ulong Seed, ulong Priority)> GeneratePoissonFieldCandidates(
        float minX, float maxX, float minZ, float maxZ, float minimumSpacing, ulong routeSeed,
        CancellationToken cancellationToken = default)
    {
        var random = new Random(unchecked((int)(routeSeed ^ (routeSeed >> 32))));
        var cellSize = minimumSpacing * .70710678f;
        var minimumSpacingSquared = minimumSpacing * minimumSpacing;
        var points = new List<(float X, float Z, ulong Seed, ulong Priority)>();
        var active = new List<int>();
        var grid = new Dictionary<(int X, int Z), int>();

        int GridX(float x) => (int)MathF.Floor((x - minX) / cellSize);
        int GridZ(float z) => (int)MathF.Floor((z - minZ) / cellSize);
        ulong NewSeed() => unchecked((ulong)random.NextInt64());
        void AddPoint(float x, float z)
        {
            var seed = NewSeed();
            var index = points.Count;
            points.Add((x, z, seed, FieldCellSeed(seed ^ routeSeed, 1, 7)));
            active.Add(index);
            grid[(GridX(x), GridZ(z))] = index;
        }
        bool IsFarEnough(float x, float z)
        {
            var gx = GridX(x);
            var gz = GridZ(z);
            for (var zCell = gz - 2; zCell <= gz + 2; zCell++)
            for (var xCell = gx - 2; xCell <= gx + 2; xCell++)
            {
                if (!grid.TryGetValue((xCell, zCell), out var index)) continue;
                var dx = points[index].X - x;
                var dz = points[index].Z - z;
                if (dx * dx + dz * dz < minimumSpacingSquared) return false;
            }
            return true;
        }

        AddPoint(Lerp(minX, maxX, random.NextSingle()),
            Lerp(minZ, maxZ, random.NextSingle()));
        const int attemptsPerActivePoint = 24;
        const int maximumCandidateCount = 50000;
        while (active.Count > 0 && points.Count < maximumCandidateCount)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var activeSlot = random.Next(active.Count);
            var source = points[active[activeSlot]];
            var added = false;
            for (var attempt = 0; attempt < attemptsPerActivePoint; attempt++)
            {
                var angle = random.NextSingle() * MathF.Tau;
                var distance = minimumSpacing * (1f + random.NextSingle());
                var x = source.X + MathF.Cos(angle) * distance;
                var z = source.Z + MathF.Sin(angle) * distance;
                if (x < minX || x > maxX || z < minZ || z > maxZ || !IsFarEnough(x, z)) continue;
                AddPoint(x, z);
                added = true;
                // Bridson's active-list sampler accepts one neighbour per
                // visit. Adding every successful attempt in the same pass
                // created small radial batches that survived the later
                // density masks as conspicuous repeated stands.
                break;
            }
            if (!added) active.RemoveAt(activeSlot);
        }

        return points;
    }

    private static float FieldNoise(float x, float z, float scale, ulong salt)
    {
        var gx = x / scale;
        var gz = z / scale;
        var ix = (long)MathF.Floor(gx);
        var iz = (long)MathF.Floor(gz);
        var tx = gx - MathF.Floor(gx);
        var tz = gz - MathF.Floor(gz);
        tx = tx * tx * (3f - 2f * tx);
        tz = tz * tz * (3f - 2f * tz);
        var a = Lerp(HashUnit(FieldCellSeed(salt, ix, iz), 5), HashUnit(FieldCellSeed(salt, ix + 1, iz), 5), tx);
        var b = Lerp(HashUnit(FieldCellSeed(salt, ix, iz + 1), 5), HashUnit(FieldCellSeed(salt, ix + 1, iz + 1), 5), tx);
        return Lerp(a, b, tz);
    }

    private static float RotatedFieldNoise(float x, float z, float scale, float angle, ulong salt)
    {
        var cosine = MathF.Cos(angle);
        var sine = MathF.Sin(angle);
        return FieldNoise(x * cosine + z * sine, -x * sine + z * cosine, scale, salt);
    }

    private static float LandscapePatchValue(float x, float z, ulong routeSeed)
    {
        // Give each scale its own deterministic orientation before blending.
        // A common axis across octaves made thresholded pasture masks trace
        // long, contour-like strips, even when the accepted points were blue-noise.
        var warpXAngle = HashUnit(routeSeed, 0xA24BAED4963EE407UL) * MathF.Tau;
        var warpZAngle = HashUnit(routeSeed, 0x9FB21C651E98DF25UL) * MathF.Tau;
        var macroAngle = HashUnit(routeSeed, 0x9E3779B97F4A7C15UL) * MathF.Tau;
        var patchAngle = HashUnit(routeSeed, 0xD1B54A32D192ED03UL) * MathF.Tau;
        var microAngle = HashUnit(routeSeed, 0x94D049BB133111EBUL) * MathF.Tau;
        var detailAngle = HashUnit(routeSeed, 0xDB4F0B9175AE2165UL) * MathF.Tau;
        var warpX = RotatedFieldNoise(x + 281.7f, z - 193.4f, 103f,
            warpXAngle, routeSeed ^ 0xA24BAED4963EE407UL);
        var warpZ = RotatedFieldNoise(x - 317.2f, z + 229.6f, 117f,
            warpZAngle, routeSeed ^ 0x9FB21C651E98DF25UL);
        var warpedX = x + (warpX - .5f) * 72f;
        var warpedZ = z + (warpZ - .5f) * 66f;
        var macro = RotatedFieldNoise(warpedX, warpedZ, 112f, macroAngle,
            routeSeed ^ 0x9E3779B97F4A7C15UL);
        var patch = RotatedFieldNoise(warpedX, warpedZ, 43f, patchAngle,
            routeSeed ^ 0xD1B54A32D192ED03UL);
        var micro = RotatedFieldNoise(warpedX, warpedZ, 19f, microAngle,
            routeSeed ^ 0x94D049BB133111EBUL);
        var detail = RotatedFieldNoise(warpedX - 74.3f, warpedZ + 118.6f, 8.5f,
            detailAngle, routeSeed ^ 0xDB4F0B9175AE2165UL);
        return macro * .42f + patch * .34f + micro * .18f + detail * .06f;
    }

    private static float WoodlandPatchInfluence(float x, float z, ulong routeSeed)
    {
        // Canopy stands use a separate broad ecological mask. The previous
        // 8-112 m blend made each blue-noise candidate nearly as likely to
        // produce trees, and the global trunk-spacing check turned those
        // survivors into evenly spaced contour rows. Two warped scales create
        // wide irregular woodland interiors with open edges and clearings.
        var warpXAngle = HashUnit(routeSeed, 0xA24BAED4963EE407UL) * MathF.Tau;
        var warpZAngle = HashUnit(routeSeed, 0x9FB21C651E98DF25UL) * MathF.Tau;
        var macroAngle = HashUnit(routeSeed, 0x9E3779B97F4A7C15UL) * MathF.Tau;
        var standAngle = HashUnit(routeSeed, 0xD1B54A32D192ED03UL) * MathF.Tau;
        var warpX = RotatedFieldNoise(x + 281.7f, z - 193.4f, 113f,
            warpXAngle, routeSeed ^ 0xA24BAED4963EE407UL);
        var warpZ = RotatedFieldNoise(x - 317.2f, z + 229.6f, 127f,
            warpZAngle, routeSeed ^ 0x9FB21C651E98DF25UL);
        var warpedX = x + (warpX - .5f) * 52f;
        var warpedZ = z + (warpZ - .5f) * 47f;
        var macro = RotatedFieldNoise(warpedX, warpedZ, 172f, macroAngle,
            routeSeed ^ 0x9E3779B97F4A7C15UL);
        var stand = RotatedFieldNoise(warpedX - 74.3f, warpedZ + 118.6f, 69f, standAngle,
            routeSeed ^ 0xD1B54A32D192ED03UL);
        return .14f + .86f * SmoothStep(.32f, .69f, macro * .57f + stand * .43f);
    }

    private static ulong FieldCellSeed(ulong seed, long x, long z)
    {
        static ulong Mix(ulong value)
        {
            value ^= value >> 30;
            value *= 0xBF58476D1CE4E5B9UL;
            value ^= value >> 27;
            value *= 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
        return Mix(seed ^ Mix(unchecked((ulong)x) + 0x9E3779B97F4A7C15UL)
            ^ Mix(unchecked((ulong)z) + 0xD1B54A32D192ED03UL));
    }

    private static float HashUnit(ulong seed, ulong salt) => (FieldCellSeed(seed, 0, unchecked((long)salt)) >> 40) / 16777216f;

    private static float SmoothStep(float low, float high, float value)
    {
        var t = Math.Clamp((value - low) / (high - low), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private void PlantTrail()
    {
        bool mountainBike = _profile == SceneryProfile.MountainBike;
        var routeWidth = mountainBike
            ? TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters
            : TrailEnvironmentBuilder.RideableTrailWidthMeters;
        const double landscapeCellMeters = 64;
        for (var cellStart = _start; cellStart < _end; cellStart += landscapeCellMeters)
        {
            var seed = VegetationAreaTreeGenerator.StableSeed(_routeId, "trail-landscape",
                (long)Math.Round(cellStart / landscapeCellMeters), _profile.ToString());
            var random = new Random(unchecked((int)(seed ^ (seed >> 32))));
            var cellEnd = Math.Min(_end, cellStart + landscapeCellMeters);
            var category = NearestAreaCategory((cellStart + cellEnd) * .5);
            var cover = VegetationEnvironmentClassifier.ClassifyArea(category);
            var (patchCount, minPlants, maxPlants, alongRadius, lateralReach) = cover switch
            {
                VegetationCoverType.Woodland => (5, 25, 42, 18f, mountainBike ? 28f : 32f),
                VegetationCoverType.Parkland or VegetationCoverType.Garden => (4, 18, 31, 6.5f, 11f),
                VegetationCoverType.Meadow => mountainBike ? (4, 20, 34, 16f, 34f) : (6, 22, 38, 20f, 58f),
                VegetationCoverType.ManagedGrass => (2, 8, 16, 8f, 16f),
                _ when mountainBike => (5, 21, 36, 7.5f, 13f),
                _ => (5, 20, 34, 10f, 21f)
            };
            var baseOffset = routeWidth * .5f + (mountainBike ? 1.1f : 1.5f);
            for (var patch = 0; patch < random.Next(patchCount, patchCount + 3); patch++)
            {
                var chainage = cellStart + random.NextSingle() * (cellEnd - cellStart);
                var pose = _route.GetPoseAtDistance(chainage);
                var center = ProceduralRoad.ToGodot(pose.Position);
                var forward = ProceduralRoad.ToGodot(pose.Forward);
                forward.Y = 0;
                if (forward.LengthSquared() < .001f) continue;
                forward = forward.Normalized();
                var side = forward.Cross(Vector3.Up).Normalized();
                var plantsInPatch = random.Next(minPlants, maxPlants + 1);
                for (var plantIndex = 0; plantIndex < plantsInPatch; plantIndex++)
                {
                    // Place groups around a whole terrain-space neighbourhood,
                    // not in one narrow strip on a randomly chosen trail side.
                    // A disk sample plus independent longitudinal jitter keeps
                    // the shared trail treatment from forming parallel rows.
                    var angle = random.NextSingle() * Mathf.Tau;
                    var radius = MathF.Sqrt(random.NextSingle()) * lateralReach;
                    var along = MathF.Cos(angle) * radius
                        + Range(random, -alongRadius, alongRadius) * .28f;
                    var lateral = MathF.Sin(angle) * radius;
                    var point = center + forward * along + side * lateral;
                    if (_terrainSampler?.TrySample(point, out var ground, out var normal) != true) continue;
                    var kind = UnderstoryKind(random, cover, mountainBike);
                    var maximumSlope = kind == "fern" ? 48f : 56f;
                    if (!VegetationTerrainSampler.IsWithinSlope(normal, maximumSlope)) continue;
                    var (width, height) = kind switch
                    {
                        "shrub" => (Range(random, 1.45f, 2.55f), Range(random, 1.05f, 1.75f)),
                        "flax" => (Range(random, 1.02f, 1.72f), Range(random, 1.35f, 2.05f)),
                        "dry-grass" => (Range(random, .85f, 1.45f), Range(random, .42f, .78f)),
                        "tussock" => (Range(random, 1.18f, 2.05f), Range(random, .72f, 1.34f)),
                        _ => (Range(random, 1.15f, 1.90f), Range(random, .92f, 1.52f))
                    };
                    if (!ClearOfRideable(ground, width * .5f)) continue;
                    Plant(kind, ground, width, height, normal, chainage);
                }
            }

            var rockCount = mountainBike ? random.Next(1, 4) : random.Next(0, 3);
            for (var rock = 0; rock < rockCount; rock++)
            {
                var chainage = cellStart + random.NextSingle() * (cellEnd - cellStart);
                var pose = _route.GetPoseAtDistance(chainage);
                var center = ProceduralRoad.ToGodot(pose.Position);
                var forward = ProceduralRoad.ToGodot(pose.Forward);
                forward.Y = 0;
                if (forward.LengthSquared() < .001f) continue;
                forward = forward.Normalized();
                var side = forward.Cross(Vector3.Up).Normalized();
                var angle = random.NextSingle() * Mathf.Tau;
                var radius = baseOffset + MathF.Sqrt(random.NextSingle()) * lateralReach;
                var point = center + forward * (MathF.Cos(angle) * radius)
                    + side * (MathF.Sin(angle) * radius);
                if (_terrainSampler?.TrySample(point, out var ground, out var normal) != true
                    || !ClearOfRideable(ground, .55f)) continue;
                var rockWidth = Range(random, mountainBike ? .9f : 1.0f,
                    mountainBike ? 1.8f : 2.35f);
                Add("rock", ground + normal * .04f,
                    new Vector3(rockWidth, rockWidth * Range(random, .42f, .78f), rockWidth),
                    Range(random, 0, Mathf.Tau), normal, chainage);
            }
        }
    }

    private static string UnderstoryKind(Random random, VegetationCoverType cover, bool mountainBike) => cover switch
    {
        VegetationCoverType.Woodland => random.NextDouble() < .60 ? "fern" : "shrub",
        VegetationCoverType.Parkland or VegetationCoverType.Garden => random.NextDouble() < .62 ? "shrub" : "fern",
        VegetationCoverType.Meadow => random.NextDouble() < .60 ? "tussock" : "dry-grass",
        VegetationCoverType.ManagedGrass => "dry-grass",
        _ when mountainBike => random.NextDouble() switch
        {
            < .46 => "fern",
            < .72 => "shrub",
            < .90 => "flax",
            _ => "tussock"
        },
        _ => random.NextDouble() switch
        {
            < .57 => "tussock",
            < .92 => "dry-grass",
            _ => "shrub"
        }
    };

    private string? NearestAreaCategory(double chainage)
    {
        if (_vegetationData is null) return null;
        var nearby = _vegetationData.Areas
            .Where(area => area.DistanceFromRouteMeters <= 140
                && Math.Abs(area.NearestRouteDistanceMeters - chainage) <= 280)
            .OrderBy(area => Math.Abs(area.NearestRouteDistanceMeters - chainage))
            .FirstOrDefault();
        return nearby?.Category;
    }

    private bool ClearOfRideable(Vector3 point, float radius)
    {
        if (_rideableCorridor is null) return true;
        var footprint = new[]
        {
            new System.Numerics.Vector2(point.X - radius, point.Z - radius),
            new System.Numerics.Vector2(point.X - radius, point.Z + radius),
            new System.Numerics.Vector2(point.X + radius, point.Z + radius),
            new System.Numerics.Vector2(point.X + radius, point.Z - radius)
        };
        var clearance = _rideableCorridor.MeasurePolygon(footprint);
        return !clearance.Intersects && clearance.ClearanceMeters >= RoadCorridorGeometry.RoadsideClearanceMeters;
    }

    private Vector3? GroundPoint(Vector3 p)
    {
        return _terrainSampler?.TrySample(p, out var ground, out _) == true ? ground : null;
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, _random.NextSingle());
    private static float Range(Random random, float min, float max) => Mathf.Lerp(min, max, random.NextSingle());

    private void Plant(string kind, Vector3 foot, float width, float height,
        Vector3? groundNormal = null, double? routeDistanceHint = null)
    {
        var alignToGround = kind is "fern" or "flax" or "tussock" or "dry-grass" or "field-bush" or "shrub" or "hedge";
        var depth = width * Range(.82f, 1f);
        Add(kind, foot - Vector3.Up * (height * .014f), new(width, height, depth),
            Range(0, Mathf.Pi), alignToGround ? groundNormal : null, routeDistanceHint);
    }

    private void Add(string kind, Vector3 origin, Vector3 scale, float yaw,
        Vector3? groundNormal = null, double? routeDistanceHint = null)
    {
        var variantCount = _useLandscapeField
            ? VegetationMeshLibrary.EnvironmentalStudyPlantVariantCount(kind)
            : VegetationMeshLibrary.PlantVariantCount(kind);
        // Medium keeps the full authored silhouette set so scale and tint do
        // not have to carry all of the visual variation. Low uses two compact
        // variants to keep its draw and material budgets small.
        if (_useLandscapeField)
        {
            var budgetedVariantCount = _quality switch
            {
                "high" => variantCount,
                "medium" => 6,
                _ => 2
            };
            variantCount = Math.Min(variantCount, budgetedVariantCount);
        }
        if (!kind.Contains('#') && variantCount > 1)
            kind = $"{kind}#{_random.Next(variantCount)}";
        var nearest = _index.Nearest(new(origin.X, origin.Y, origin.Z));
        int chunk;
        if (_useLandscapeField && IsFoliage(kind))
        {
            var tileX = (int)MathF.Floor(origin.X / LandscapeBatchTileSizeMeters);
            var tileZ = (int)MathF.Floor(origin.Z / LandscapeBatchTileSizeMeters);
            var tileKey = (tileX, tileZ);
            if (!_landscapeBatchIds.TryGetValue(tileKey, out chunk))
            {
                chunk = _landscapeBatchIds.Count;
                _landscapeBatchIds.Add(tileKey, chunk);
            }
        }
        else
        {
            chunk = Math.Clamp((int)((routeDistanceHint ?? nearest.DistanceMeters) / ChunkLengthMeters), 0,
                Math.Max(0, (int)(_route.LengthMeters / ChunkLengthMeters)));
        }
        if (!_instances.TryGetValue((kind, chunk), out var batch)) _instances[(kind, chunk)] = batch = [];
        var baseKind = kind.Split('#', 2)[0];
        var up = groundNormal is { } normal && normal.LengthSquared() > .001f
            && normal.Y > .38f && baseKind is "rock" or "fallen-log" or "fern" or "flax" or "tussock" or "dry-grass" or "field-bush" or "shrub" or "hedge"
                ? normal.Normalized() : Vector3.Up;
        var forward = Vector3.Forward.Rotated(up, yaw);
        forward = (forward - up * forward.Dot(up)).Normalized();
        if (forward.LengthSquared() < .001f) forward = Vector3.Forward;
        var right = forward.Cross(up).Normalized();
        var basis = new Basis(right, up, -forward).ScaledLocal(scale);
        batch.Add(new Transform3D(basis, origin));
    }

    private static bool IsFoliage(string kind)
    {
        kind = kind.Split('#', 2)[0];
        return kind is "pine" or "conifer" or "canopy" or "broadleaf" or "cabbage"
        or "fern" or "flax" or "tussock" or "dry-grass" or "field-bush" or "shrub" or "hedge" or "rock" or "fallen-log";
    }
    private static string FarFoliageKind(string kind) => kind switch
    {
        "pine" or "conifer" or "canopy" => "pine",
        "cabbage" => "broadleaf",
        "field-bush" => "shrub",
        _ => kind
    };

    private Mesh FoliageMesh(string kind, VegetationDetailTier tier) => _useLandscapeField
        ? VegetationMeshLibrary.GetEnvironmentalStudyPlant(kind,
            _quality switch
            {
                "low" => VegetationDetailTier.Far,
                "medium" => tier == VegetationDetailTier.Near
                    ? VegetationDetailTier.Medium : VegetationDetailTier.Far,
                _ => tier
            }, _biomeProfile == "dryland")
        : VegetationMeshLibrary.Get(kind, tier);

    private Mesh TreeMesh(string kind, VegetationDetailTier tier, int variant)
    {
        if (!_useLandscapeField) return VegetationMeshLibrary.GetNearTree(kind, variant);
        // High uses detailed near silhouettes. Medium uses the simplified
        // medium mesh near the rider and the far mesh beyond that range; Low
        // keeps the compact far silhouette throughout.
        var effectiveTier = _quality switch
        {
            "high" => tier,
            "low" => tier == VegetationDetailTier.Near
                ? VegetationDetailTier.Medium : VegetationDetailTier.Far,
            // Medium uses the creator's near, middle, and far tiers at their
            // matching visibility ranges. Sending the 32% middle mesh all the
            // way to 300 m kept thousands of avoidable triangles in view.
            "medium" => tier,
            _ => VegetationDetailTier.Far
        };
        return VegetationMeshLibrary.GetEnvironmentalStudyTree(kind, effectiveTier, variant);
    }

    private int TreeVariantIndex(string kind, ulong seed)
    {
        if (!_useLandscapeField) return VegetationMeshLibrary.NearTreeVariantIndex(kind, seed);
        var variantCount = VegetationMeshLibrary.EnvironmentalStudyTreeVariantCount(kind);
        variantCount = _quality switch
        {
            "high" => variantCount,
            "medium" => variantCount,
            _ => Math.Min(variantCount, 2)
        };
        return (int)(VegetationAreaTreeGenerator.StableSeed(_routeId, kind,
            unchecked((long)seed), "tree-shape") % (uint)Math.Max(1, variantCount));
    }

    private Color TreeInstanceColor(string kind, ulong seed) => _useLandscapeField
        ? VegetationMeshLibrary.EnvironmentalStudyTreeColor(kind, seed, _biomeProfile == "dryland")
        : VegetationMeshLibrary.InstanceColor(kind, seed);

    private Color FoliageInstanceColor(string kind, ulong seed) => _useLandscapeField
        ? VegetationMeshLibrary.EnvironmentalStudyFoliageColor(kind, seed, _biomeProfile == "dryland")
        : VegetationMeshLibrary.InstanceColor(kind, seed);

    private void AddTreeTierBatch(int chunk, string kind, int variant, string tier,
        Vector3 chunkOrigin, Mesh mesh, IReadOnlyList<Transform3D> transforms,
        IReadOnlyList<Color>? colors = null)
    {
        var sourceSize = mesh.GetAabb().Size;
        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            UseColors = colors is not null,
            InstanceCount = transforms.Count
        };
        for (var i = 0; i < transforms.Count; i++)
        {
            var transform = transforms[i];
            var targetScale = new Vector3(transform.Basis.X.Length(),
                transform.Basis.Y.Length(), transform.Basis.Z.Length());
            var normalizedScale = new Vector3(
                targetScale.X / Math.Max(.01f, sourceSize.X),
                targetScale.Y / Math.Max(.01f, sourceSize.Y),
                targetScale.Z / Math.Max(.01f, sourceSize.Z));
            multimesh.SetInstanceTransform(i, new Transform3D(
                transform.Basis.Orthonormalized().ScaledLocal(normalizedScale), transform.Origin));
            if (colors is not null)
                multimesh.SetInstanceColor(i, WodraWorldStyle.CompatibilityVertexColor(colors[i]));
        }
        multimesh.CustomAabb = CalculateInstanceBounds(mesh, transforms);

        var isMedium = tier == "Medium";
        var instance = new MultiMeshInstance3D
        {
            Name = $"Scenery_{chunk:D3}_{kind}_{tier}{variant + 1}",
            Position = chunkOrigin,
            Multimesh = multimesh,
            VisibilityRangeBegin = isMedium ? Math.Max(0, _nearDistance - 12) : Math.Max(0, _mediumDistance - 16),
            VisibilityRangeBeginMargin = isMedium ? 12 : 16,
            VisibilityRangeEnd = isMedium ? _mediumDistance : _farDistance,
            VisibilityRangeEndMargin = isMedium ? 16 : 24,
            VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
            // Near and medium canopies make the closest foliage feel grounded.
            // Keep the shadow budget disabled on Low and on far silhouettes.
            CastShadow = (tier == "Near" || (!_useLandscapeField && tier == "Medium")
                || (_useLandscapeField && _quality == "high" && tier == "Medium"))
                && _quality != "low"
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off
        };
        _root.AddChild(instance);
        if (isMedium) _mediumBatches.Add(instance);
        else _distantBatches.Add(instance);
    }

    private static Aabb CalculateInstanceBounds(Mesh mesh, IReadOnlyList<Transform3D> transforms)
    {
        var meshBounds = mesh.GetAabb();
        var sourceSize = meshBounds.Size;
        var sourceCenter = meshBounds.GetCenter();
        var initialized = false;
        var boundsMin = Vector3.Zero;
        var boundsMax = Vector3.Zero;
        foreach (var transform in transforms)
        {
            var targetScale = new Vector3(transform.Basis.X.Length(),
                transform.Basis.Y.Length(), transform.Basis.Z.Length());
            var normalizedScale = new Vector3(
                targetScale.X / Math.Max(.01f, sourceSize.X),
                targetScale.Y / Math.Max(.01f, sourceSize.Y),
                targetScale.Z / Math.Max(.01f, sourceSize.Z));
            var basis = transform.Basis.Orthonormalized().ScaledLocal(normalizedScale);
            var center = transform.Origin + basis * sourceCenter;
            var halfExtent = new Vector3(
                (Math.Abs(basis.X.X) * sourceSize.X + Math.Abs(basis.Y.X) * sourceSize.Y
                    + Math.Abs(basis.Z.X) * sourceSize.Z) * .5f,
                (Math.Abs(basis.X.Y) * sourceSize.X + Math.Abs(basis.Y.Y) * sourceSize.Y
                    + Math.Abs(basis.Z.Y) * sourceSize.Z) * .5f,
                (Math.Abs(basis.X.Z) * sourceSize.X + Math.Abs(basis.Y.Z) * sourceSize.Y
                    + Math.Abs(basis.Z.Z) * sourceSize.Z) * .5f);
            var instanceMin = center - halfExtent - Vector3.One * .2f;
            var instanceMax = center + halfExtent + Vector3.One * .2f;
            if (!initialized)
            {
                boundsMin = instanceMin;
                boundsMax = instanceMax;
                initialized = true;
            }
            else
            {
                boundsMin = new Vector3(Math.Min(boundsMin.X, instanceMin.X),
                    Math.Min(boundsMin.Y, instanceMin.Y), Math.Min(boundsMin.Z, instanceMin.Z));
                boundsMax = new Vector3(Math.Max(boundsMax.X, instanceMax.X),
                    Math.Max(boundsMax.Y, instanceMax.Y), Math.Max(boundsMax.Z, instanceMax.Z));
            }
        }
        return initialized ? new Aabb(boundsMin, boundsMax - boundsMin) : meshBounds;
    }
}
