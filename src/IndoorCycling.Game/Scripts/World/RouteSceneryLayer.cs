using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>Production RideScreen scenery for validated route integrations. All instances are decorative children of the loaded route.</summary>
public sealed class RouteSceneryLayer
{
    private enum SceneryProfile { Road, GravelTrail, MountainBike }
    private enum GroundSurfaceProfile { Default, Asphalt, Trail }

    private const string Assets = "res://Assets/World/VisualStudy/";
    private const double ChunkLengthMeters = 200;
    private static readonly Dictionary<string, ShaderMaterial> GroundMaterials = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, ShaderMaterial> TerrainGroundMaterials = new(StringComparer.Ordinal);
    private readonly Random _random;
    private readonly Dictionary<(string Kind, int Chunk), List<Transform3D>> _instances = new();
    private readonly RideWorldView _world;
    private readonly string _routeId;
    private readonly RouteDefinition _routeDefinition;
    private readonly VisualRoute _route;
    private readonly BackgroundStreetGeometry.RouteSegmentSpatialIndex _index;
    private readonly Node3D _root;
    private readonly RouteVegetationData? _vegetationData;
    private readonly RoadCorridorGeometry? _rideableCorridor;
    private VegetationTerrainSampler? _terrainSampler;
    private readonly SceneryProfile _profile;
    private readonly double _start;
    private readonly double _end;
    private string _quality = "medium";
    private float _densityShare = .625f;
    private float _nearDistance = 104f;
    private float _farDistance = 208f;
    private float _shadowDistance = 68f;
    private readonly List<MultiMeshInstance3D> _nearBatches = [];
    private readonly List<MultiMeshInstance3D> _distantBatches = [];

    public RouteSceneryLayer(RideWorldView world, RouteDefinition route, string quality,
        double? sectionStartMeters = null, double? sectionEndMeters = null, RouteVegetationData? vegetationData = null)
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
        (_densityShare, _nearDistance, _farDistance, _shadowDistance) = _quality switch
        {
            "low" => (.35f, 52f, 112f, 42f),
            "high" => (1f, 144f, 280f, 144f),
            _ => (.625f, 104f, 208f, 92f)
        };
        foreach (var batch in _nearBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _densityShare);
            batch.VisibilityRangeEnd = _nearDistance;
            var batchName = batch.Name.ToString();
            var castsTreeShadow = batchName.Contains("_pine_", StringComparison.Ordinal) ||
                batchName.Contains("_cabbage_", StringComparison.Ordinal) ||
                batchName.Contains("_canopy_", StringComparison.Ordinal) ||
                batchName.Contains("_broadleaf_", StringComparison.Ordinal);
            batch.CastShadow = castsTreeShadow && _quality != "low"
                ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        }
        foreach (var batch in _distantBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _densityShare);
            batch.VisibilityRangeBegin = Math.Max(0, _nearDistance - 10);
            batch.VisibilityRangeEnd = _farDistance;
        }
        if (_world.IsInsideTree() && _world.GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun)
            sun.DirectionalShadowMaxDistance = _shadowDistance;
        if (_root.IsInsideTree()) ApplySharedSurfaceMaterials(_root, _quality);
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

    public static void ApplySharedSurfaceMaterials(Node3D root, string? quality)
    {
        var normalized = NormalizeQuality(quality);
        float texelMetres = normalized == "high" ? 3f : normalized == "low" ? 5f : 4f;
        foreach (var item in root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            var name = item.Name.ToString();
            if (name is "RoadRibbon" or "SharpJoinRoadFill" || item.GetParent() is BackgroundStreetLayer)
                item.MaterialOverride = SharedGround("asphalt_04", texelMetres, "727982", .87f,
                    GroundSurfaceProfile.Asphalt, normalized);
            else if (name is "GravelTrailSurface" or "MountainBikeSingletrackSurface")
                item.MaterialOverride = SharedGround("forest_ground_04", texelMetres, "e3d2b8", .80f,
                    GroundSurfaceProfile.Trail, normalized);
        }
    }

    private static ShaderMaterial SharedGround(string tile, float scale, string tint, float strength,
        GroundSurfaceProfile profile, string quality)
    {
        var key = $"{tile}:{scale:F1}:{tint}:{strength:F2}:{profile}:{quality}";
        if (!GroundMaterials.TryGetValue(key, out var material))
        {
            GroundMaterials[key] = material = Ground(tile, scale, tint, strength);
            material.SetShaderParameter("surface_profile", (int)profile);
            material.SetShaderParameter("use_surface_detail_maps", quality != "low");
        }
        return material;
    }

    public void Apply()
    {
        _terrainSampler = _root.GetNodeOrNull<VegetationLayer>("RouteVegetation")?.TerrainSampler
            ?? new VegetationTerrainSampler(_root);
        ApplySharedSurfaceMaterials(_root, _quality);
        var asphalt = Ground("asphalt_04", 4f, "727982", .87f);
        var soil = Ground("forest_ground_04", 3.2f, "e3d2b8", .90f);
        var isMountainBike = _profile == SceneryProfile.MountainBike;
        var verge = Ground("aerial_grass_rock", 3.8f, isMountainBike ? "b3b995" : "bfcc9a", .87f);
        var concrete = Ground("asphalt_04", 1.8f, "e8e6d9", .38f);
        var windowGlass = new ShaderMaterial { Shader = GD.Load<Shader>(Assets + "joinery.gdshader") };
        windowGlass.SetShaderParameter("part", 2);
        foreach (var item in _root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            var parent = item.GetParent();
            if (parent is TerrainLayer)
                item.MaterialOverride = TerrainGround(_quality);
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
        }
        if (_profile is SceneryProfile.GravelTrail or SceneryProfile.MountainBike)
            PlantTrail();
        else
        {
            var streets = RouteBackgroundStreetDataLoader.TryLoadEmbedded(typeof(RouteCatalog).Assembly,
                $"Wodra.GameData.Routes.{_routeId}.streets.json", _routeId);
            var corridor = new RoadCorridorGeometry(_route, ProceduralRoad.WidthMeters, 3, .5f);
            if (streets is not null)
                corridor.AddBackgroundRoads(BackgroundStreetGeometry.BuildTerrainCorridors(_route, streets, _index));
            DressGardenFeatures(verge, corridor);
            var buildingResource = $"Wodra.GameData.Routes.{_routeId}.buildings.json";
            if (RoutePackageFiles.Exists(typeof(RouteCatalog).Assembly, buildingResource, _routeId))
                PlantStreetFrontages(corridor);
        }
        foreach (var ((kind, chunk), transforms) in _instances)
        {
            // A chunk's visibility range is measured from its node origin. Keep
            // the MultiMesh origin near its route section instead of leaving all
            // batches at world zero, otherwise long routes disappear at distance.
            var chunkDistance = Math.Min(_route.LengthMeters, chunk * ChunkLengthMeters + ChunkLengthMeters * .5);
            var chunkPose = _route.GetPoseAtDistance(chunkDistance);
            var chunkOrigin = ProceduralRoad.ToGodot(chunkPose.Position);
            var orderedTransforms = transforms.Select((transform, ordinal) => (transform, ordinal))
                .OrderBy(item => VegetationAreaTreeGenerator.StableSeed(_routeId, kind,
                    chunk * 100_000L + item.ordinal, "route-layout"))
                .Select(item => item.transform).ToArray();
            var localTransforms = orderedTransforms.Select(transform =>
            {
                transform.Origin -= chunkOrigin;
                return transform;
            }).ToArray();
            var mesh = kind switch
            {
                "cabbage" => CabbageTree(),
                "rock" => (Mesh)new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 7, Rings = 3, Material = soil },
                "paling" => new BoxMesh { Material = Roadside(new Color("a99b83"), true) },
                "post" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("605b55") } },
                "letterbox" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("546464"), Roughness = .55f } },
                "trim" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("d1d1be") } },
                "awning" => new BoxMesh { Material = new StandardMaterial3D { AlbedoColor = new Color("5e6b66") } },
                _ => FoliageMesh(kind)
            };
            var foliage = IsFoliage(kind);
            var batch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = mesh,
                UseColors = foliage,
                InstanceCount = localTransforms.Length
            };
            for (int i = 0; i < localTransforms.Length; i++)
            {
                batch.SetInstanceTransform(i, localTransforms[i]);
                if (foliage)
                    batch.SetInstanceColor(i, VegetationMeshLibrary.InstanceColor(kind,
                        VegetationAreaTreeGenerator.StableSeed(_routeId, kind, chunk * 100_000L + i, "route-scenery")));
            }
            var near = new MultiMeshInstance3D
            {
                Name = $"Scenery_{chunk:D3}_{kind}_Near", Position = chunkOrigin, Multimesh = batch,
                VisibilityRangeEnd = _nearDistance, VisibilityRangeEndMargin = 10,
                VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                CastShadow = kind is "pine" or "canopy" or "broadleaf" or "cabbage"
                    ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
            };
            _root.AddChild(near);
            _nearBatches.Add(near);
            if (IsFoliage(kind))
            {
                var distantMesh = FoliageMesh(FarFoliageKind(kind), distant: true);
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
                    distantBatch.SetInstanceColor(i, VegetationMeshLibrary.InstanceColor(kind,
                        VegetationAreaTreeGenerator.StableSeed(_routeId, kind, chunk * 100_000L + i, "route-scenery")));
                }
                var distant = new MultiMeshInstance3D
                {
                    Name = $"Scenery_{chunk:D3}_{kind}_Distant", Position = chunkOrigin, Multimesh = distantBatch,
                    VisibilityRangeBegin = Math.Max(0, _nearDistance - 10), VisibilityRangeBeginMargin = 10,
                    VisibilityRangeEnd = _farDistance, VisibilityRangeEndMargin = 24,
                    VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _root.AddChild(distant);
                _distantBatches.Add(distant);
            }
            GD.Print($"[RouteScenery] route={_routeId} chunk={chunk} kind={kind} instances={transforms.Count} trianglesPerMesh={mesh.GetFaces().Length / 3}");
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

    private static ShaderMaterial TerrainGround(string? quality)
    {
        var normalized = NormalizeQuality(quality);
        if (TerrainGroundMaterials.TryGetValue(normalized, out var material)) return material;

        var (grassRockMetres, soilGravelMetres, normalStrength) = normalized switch
        {
            "low" => (20f, 7f, 0f),
            "high" => (13f, 4.5f, .20f),
            _ => (16f, 5.6f, .18f)
        };
        material = new ShaderMaterial { Shader = GD.Load<Shader>(Assets + "terrain.gdshader") };
        material.SetShaderParameter("grass_rock_map", GD.Load<Texture2D>(Assets + "aerial_grass_rock-color.jpg"));
        material.SetShaderParameter("grass_rock_normal", GD.Load<Texture2D>(Assets + "aerial_grass_rock-normal.jpg"));
        material.SetShaderParameter("grass_rock_arm", GD.Load<Texture2D>(Assets + "aerial_grass_rock-arm.jpg"));
        material.SetShaderParameter("soil_gravel_map", GD.Load<Texture2D>(Assets + "forest_ground_04-color.jpg"));
        material.SetShaderParameter("grass_rock_metres", grassRockMetres);
        material.SetShaderParameter("soil_gravel_metres", soilGravelMetres);
        material.SetShaderParameter("normal_strength", normalStrength);
        material.SetShaderParameter("use_surface_detail_maps", normalized != "low");
        TerrainGroundMaterials.Add(normalized, material);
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

    private void DressGardenFeatures(Material verge, RoadCorridorGeometry corridor)
    {
        var layer = _root.GetNodeOrNull<RouteSceneLayer>("VideoAuthoredScene");
        if (layer is null) return;
        var observations = RouteSceneDataLoader.Load(typeof(RouteCatalog).Assembly,
             $"Wodra.GameData.Routes.{_routeId}.observations.json", _routeId, _route.LengthMeters);
        var types = observations.Features.ToDictionary(f => f.Id.Replace(' ', '_').Replace('/', '_'), f => f.ObjectType);
        var paint = new Dictionary<Color, ShaderMaterial>();
        foreach (var feature in layer.GetChildren().OfType<Node3D>())
        {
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

    private void PlantStreetFrontages(RoadCorridorGeometry corridor)
    {
        var id = _routeId;
        var assembly = typeof(RouteCatalog).Assembly;
        var buildings = RouteBuildingDataLoader.LoadEmbedded(assembly, $"Wodra.GameData.Routes.{id}.buildings.json", id);
        var used = new List<Vector3>();
        foreach (var building in buildings.OrderBy(b => b.DistanceFromRouteMeters))
        {
            if (building.NearestRouteDistanceMeters < _start || building.NearestRouteDistanceMeters > _end ||
                building.DistanceFromRouteMeters > 48 || building.Footprint.Count < 4) continue;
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
            for (float offset = -6.4f; offset < 6.5f; offset += fence ? .18f : .85f)
            {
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
        }
    }

    private static bool Clear(RoadCorridorGeometry corridor, Vector3 p, float radius)
    {
        var clearance = corridor.MeasurePolygon([
            new(p.X-radius,p.Z-radius),new(p.X+radius,p.Z-radius),
            new(p.X+radius,p.Z+radius),new(p.X-radius,p.Z+radius)]);
        return !clearance.Intersects && clearance.ClearanceMeters >= RoadCorridorGeometry.RoadsideClearanceMeters;
    }

    private void BlendTrailEdges(Material soil)
    {
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetMaterial(soil);
        foreach (int sign in new[] { -1, 1 })
        {
            Vector3? lastInner = null, lastOuter = null;
            for (double distance = _start; distance <= _end; distance += 1.5)
            {
                var pose = _route.GetPoseAtDistance(distance);
                var center = ProceduralRoad.ToGodot(pose.Position);
                var side = ProceduralRoad.ToGodot(pose.Forward).Cross(Vector3.Up).Normalized() * sign;
                var trailWidth = _profile == SceneryProfile.MountainBike
                    ? TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters
                    : TrailEnvironmentBuilder.RideableTrailWidthMeters;
                var inner = center + side * (trailWidth * .5f)
                    + Vector3.Up * .012f;
                var outer = GroundPoint(center + side * Range(1.04f, 1.225f));
                if (outer is { } edge)
                {
                    edge.Y += .004f;
                    if (lastInner is { } a && lastOuter is { } b)
                        foreach (var point in new[] { a, b, inner, inner, b, edge })
                        {
                            surface.SetNormal(Vector3.Up);
                            surface.AddVertex(point);
                        }
                    lastOuter = edge;
                }
                else lastOuter = null;
                lastInner = inner;
            }
        }
        _root.AddChild(new MeshInstance3D { Name = "TrailSoilMargin", Mesh = surface.Commit() });
    }

    private void PlantTrail()
    {
        bool mountainBike = _profile == SceneryProfile.MountainBike;
        var clusterSpacing = mountainBike ? 12f : 20f;
        var routeWidth = mountainBike
            ? TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters
            : TrailEnvironmentBuilder.RideableTrailWidthMeters;
        var patchCount = Math.Max(1, (int)Math.Ceiling((_end - _start) / clusterSpacing));
        var sideSign = _random.Next(2) == 0 ? -1 : 1;
        var sidePatchesRemaining = _random.Next(2, 5);
        for (var patchIndex = 0; patchIndex < patchCount; patchIndex++)
        {
            if (sidePatchesRemaining-- <= 0)
            {
                sideSign *= -1;
                sidePatchesRemaining = _random.Next(2, 5);
            }
            var chainage = Math.Min(_end, _start + (patchIndex + _random.NextSingle()) * clusterSpacing);
            var pose = _route.GetPoseAtDistance(chainage);
            var center = ProceduralRoad.ToGodot(pose.Position);
            var side = ProceduralRoad.ToGodot(pose.Forward).Cross(Vector3.Up).Normalized();
            var sign = sideSign;
            var baseOffset = routeWidth * .5f + Range(1.8f, mountainBike ? 4.2f : 3.4f);
            var category = NearestAreaCategory(chainage);
            var cover = VegetationEnvironmentClassifier.ClassifyArea(category);
            var plantsInPatch = cover switch
            {
                VegetationCoverType.Woodland => _random.Next(22, 35),
                VegetationCoverType.Parkland or VegetationCoverType.Garden => _random.Next(16, 27),
                VegetationCoverType.Meadow or VegetationCoverType.ManagedGrass => _random.Next(9, 18),
                _ when mountainBike => _random.Next(21, 34),
                _ => _random.Next(10, 19)
            };
            for (var plantIndex = 0; plantIndex < plantsInPatch; plantIndex++)
            {
                var along = Range(-2.2f, 2.2f);
                var lateral = baseOffset + Range(-.25f, 2.55f);
                var point = center + ProceduralRoad.ToGodot(pose.Forward).Normalized() * along + side * (sign * lateral);
                if (_terrainSampler?.TrySample(point, out var ground, out var normal) != true) continue;
                var kind = UnderstoryKind(cover, mountainBike);
                if ((kind is "fern" or "shrub") && !VegetationTerrainSampler.IsWithinSlope(normal, 48)) continue;
                var (width, height) = kind switch
                {
                    "shrub" => (Range(1f, 1.8f), Range(.8f, 1.5f)),
                    "flax" => (Range(.8f, 1.35f), Range(1f, 1.65f)),
                    "dry-grass" => (Range(.65f, 1.2f), Range(.24f, .52f)),
                    "tussock" => (Range(.75f, 1.4f), Range(.4f, .85f)),
                    _ => (Range(.85f, 1.5f), Range(.6f, 1.1f))
                };
                if (!ClearOfRideable(ground, width * .5f)) continue;
                Plant(kind, ground, width, height);
            }
        }
    }

    private string UnderstoryKind(VegetationCoverType cover, bool mountainBike) => cover switch
    {
        VegetationCoverType.Woodland => _random.NextDouble() < .68 ? "fern" : "shrub",
        VegetationCoverType.Parkland or VegetationCoverType.Garden => _random.NextDouble() < .64 ? "shrub" : "fern",
        VegetationCoverType.Meadow => _random.NextDouble() < .68 ? "tussock" : "dry-grass",
        VegetationCoverType.ManagedGrass => "dry-grass",
        _ when mountainBike => _random.NextDouble() switch
        {
            < .58 => "fern",
            < .82 => "shrub",
            _ => "flax"
        },
        _ => _random.NextDouble() < .58 ? "tussock" : "dry-grass"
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
    private void Plant(string kind, Vector3 foot, float width, float height) =>
        Add(kind, foot - Vector3.Up * (height * .014f), new(width, height, width), Range(0, Mathf.Pi));

    private void Add(string kind, Vector3 origin, Vector3 scale, float yaw)
    {
        var nearest = _index.Nearest(new(origin.X, origin.Y, origin.Z));
        int chunk = Math.Clamp((int)(nearest.DistanceMeters / ChunkLengthMeters), 0,
            Math.Max(0, (int)(_route.LengthMeters / ChunkLengthMeters)));
        if (!_instances.TryGetValue((kind, chunk), out var batch)) _instances[(kind, chunk)] = batch = [];
        batch.Add(new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale), origin));
    }

    private static bool IsFoliage(string kind) => kind is "pine" or "conifer" or "canopy" or "broadleaf" or "cabbage"
        or "fern" or "flax" or "tussock" or "dry-grass" or "shrub" or "hedge";
    private static string FarFoliageKind(string kind) => kind switch
    {
        "pine" or "conifer" or "canopy" => "pine",
        "cabbage" => "broadleaf",
        "dry-grass" => "tussock",
        _ => kind
    };

    private static Mesh? _cabbageTreeMesh;
    private static Mesh CabbageTree()
    {
        if (_cabbageTreeMesh is not null) return _cabbageTreeMesh;
        var source = GD.Load<PackedScene>(Assets + "cabbage-tree.glb").Instantiate<Node3D>();
        var instance = source as MeshInstance3D ??
            source.FindChildren("*","MeshInstance3D",true,false).OfType<MeshInstance3D>().Single();
        var mesh = instance.Mesh ?? throw new InvalidOperationException("The shared cabbage-tree asset has no mesh.");
        source.Free();
        _cabbageTreeMesh = mesh;
        return _cabbageTreeMesh;
    }

    private static Mesh FoliageMesh(string kind, bool distant = false) =>
        kind == "cabbage" && !distant ? CabbageTree() : VegetationMeshLibrary.Get(kind, distant);
}
