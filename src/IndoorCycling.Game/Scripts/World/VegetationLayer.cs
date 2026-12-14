using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

/// <summary>Static OSM green-area meshes and compact MultiMesh tree batches.</summary>
public partial class VegetationLayer : Node3D
{
    private const double ChunkLengthMeters = WodraWorldStyle.VegetationChunkLengthMeters;
    private const double VisibleDistanceMeters = WodraWorldStyle.VegetationVisibleDistanceMeters;
    private const double AuthoredSceneBackdropChainageRadiusMeters = 110;
    private sealed record VisibleChunk(int Index, double CenterDistanceMeters, List<Node3D> Nodes);
    private readonly List<VisibleChunk> _chunks = [];
    private readonly List<MultiMeshInstance3D> _treeBatches = [];
    private double _routeLengthMeters;
    private double _visibleDistanceMeters = VisibleDistanceMeters;
    private float _treeDensityShare = 1;
    private bool _wrapsAtRouteEnd;

    public int VegetationAreaCount { get; private set; }
    public int TreesLoaded { get; private set; }
    public int ExplicitTrees { get; private set; }
    public int GeneratedTrees { get; private set; }
    public int TreeRows { get; private set; }
    public int TreesSuppressedForAuthoredScene { get; private set; }
    public int VisibleVegetationChunks { get; private set; }
    public int AreaTriangleCount { get; private set; }
    public int MultiMeshCount { get; private set; }
    public int AreaMeshInstanceCount { get; private set; }
    public int RoadOverlapSuppressedAreaCount { get; private set; }
    public int TreeTrunksRelocatedForRoadClearance { get; private set; }
    public int TreeTrunksUnresolvedForRoadClearance { get; private set; }
    public int GroundTrianglesClippedAgainstRoads { get; private set; }
    public IReadOnlyList<long> RoadOverlapSuppressedAreaIds => _roadOverlapSuppressedAreaIds;
    public int CreatedSceneNodeCount => _chunks.Sum(item => item.Nodes.Count) + 1;
    public double BuildMilliseconds { get; private set; }
    private readonly List<long> _roadOverlapSuppressedAreaIds = [];

    public void Configure(VisualRoute visualRoute, RouteDefinition route, RouteVegetationData data,
        IReadOnlyList<TerrainRoadCorridor>? backgroundRoads = null,
        IReadOnlyList<Vector3>? authoredSceneCenters = null,
        IReadOnlyList<double>? authoredSceneRouteDistances = null,
        RoadCorridorGeometry? sharedCorridor = null)
    {
        if (_chunks.Count > 0 || VegetationAreaCount > 0 || TreesLoaded > 0)
            throw new InvalidOperationException("Vegetation layer is already configured.");
        var timer = Stopwatch.StartNew();
        _routeLengthMeters = route.DistanceMeters;
        _wrapsAtRouteEnd = !visualRoute.IsPointToPoint;
        var riderMargin = (float)IndoorCycling.Core.Simulation.SteeringLateralController.RiderMarginMeters;
        var corridor = sharedCorridor ?? (route.Environment == RouteEnvironment.Road
            ? new RoadCorridorGeometry(visualRoute, ProceduralRoad.WidthMeters,
                route.Capabilities.MaximumLateralOffsetMeters ?? ProceduralRoad.WidthMeters / 2 - riderMargin, riderMargin)
            : null);
        var originElevation = route.Points?.FirstOrDefault()?.ElevationMeters ?? 0;
        var treePositionOverrides = new Dictionary<(string Source, long OsmId), Vector3>();
        var authoredCenters = authoredSceneCenters?.Select(center =>
            new System.Numerics.Vector3(center.X, center.Y, center.Z)).ToArray() ?? [];
        var authoredDistances = authoredSceneRouteDistances ?? [];
        var renderedTrees = data.Trees.Where(tree =>
        {
            if (authoredDistances.Any(distance =>
                    Math.Abs(tree.NearestRouteDistanceMeters - distance) <= AuthoredSceneBackdropChainageRadiusMeters))
                return false;
            var position = ToGodot(tree.LocalXMeters is { } x && tree.LocalZMeters is { } z
                ? visualRoute.GetPositionForLocalCoordinate(x, z, tree.ElevationMeters ?? originElevation)
                : visualRoute.GetPositionForCoordinate(tree.Latitude!.Value, tree.Longitude!.Value,
                    tree.ElevationMeters ?? originElevation));
            var point = new System.Numerics.Vector3(position.X, position.Y, position.Z);
            if (authoredCenters.Any(center => RouteSceneTransformMath.IsWithinHorizontalRadius(point,
                center, (float)RouteSceneLayer.AuthoredSceneReplacementRadiusMeters))) return false;
            var trunkRadius = .19f;
            if (corridor is null) return true;
            var clearance = corridor.MeasurePolygon(TreeFootprint(point, trunkRadius));
            if (!clearance.Intersects && clearance.ClearanceMeters >= RoadCorridorGeometry.RoadsideClearanceMeters) return true;
            var pose = visualRoute.GetPoseAtDistance(tree.NearestRouteDistanceMeters);
            var side = RiderLaneMath.LocalLeft(pose.Forward);
            var forwardAxis = System.Numerics.Vector3.Normalize(pose.Forward);
            var lateral = System.Numerics.Vector3.Dot(point - pose.Position, side);
            var forward = System.Numerics.Vector3.Dot(point - pose.Position, forwardAxis);
            var placement = corridor.FindSafeRoutePlacement(visualRoute, tree.NearestRouteDistanceMeters,
                lateral, forward, trunkRadius * 2, trunkRadius * 2, maximumShiftMeters: 16, searchStepMeters: .25f);
            if (placement.Resolved)
            {
                var candidate = pose.Position + side * placement.VisualLateralMeters
                    + forwardAxis * placement.VisualForwardMeters;
                treePositionOverrides[(tree.Source, tree.OsmId)] = ToGodot(candidate);
                TreeTrunksRelocatedForRoadClearance++;
                GD.Print($"[RoadCorridor] tree trunk relocated source={tree.Source} osm={tree.OsmId} route={route.Id} " +
                    $"chainage={tree.NearestRouteDistanceMeters:F1} source=({lateral:F2},{forward:F2})m " +
                    $"visual=({placement.VisualLateralMeters:F2},{placement.VisualForwardMeters:F2})m " +
                    $"clearance={placement.Clearance.ClearanceMeters:F2}m");
                return true;
            }
            TreeTrunksUnresolvedForRoadClearance++;
            GD.PrintErr($"[RoadCorridor] unresolved tree trunk intrusion source={tree.Source} osm={tree.OsmId} " +
                $"route={route.Id} chainage={tree.NearestRouteDistanceMeters:F1}");
            return true;
        }).ToArray();
        TreesSuppressedForAuthoredScene = data.Trees.Count - renderedTrees.Length;
        VegetationAreaCount = data.Areas.Count;
        TreesLoaded = renderedTrees.Length;
        ExplicitTrees = renderedTrees.Count(item => item.Source == "osm-tree");
        TreeRows = renderedTrees.Count(item => item.Source == "tree-row");
        GeneratedTrees = renderedTrees.Count(item => item.Source == "generated");
        var chunkNodes = new Dictionary<int, List<Node3D>>();
        var chunkCenters = new Dictionary<int, double>();
        var areaGroups = data.Areas.Where(item => item.RenderGround && item.BaseElevationMeters is not null)
            .GroupBy(item => Chunk(item.NearestRouteDistanceMeters)).OrderBy(group => group.Key);
        foreach (var group in areaGroups)
        {
            var centerDistance = CenterDistance(group.Key);
            var surface = new SurfaceTool(); surface.Begin(Mesh.PrimitiveType.Triangles);
            var triangles = 0;
            foreach (var area in group)
            {
                var ring = area.Polygon.Select(coordinate =>
                {
                    var local = visualRoute.GetPositionForCoordinate(coordinate[1], coordinate[0], area.BaseElevationMeters!.Value);
                    return new System.Numerics.Vector3(local.X, (float)(local.Y + .035), local.Z);
                }).ToArray();
                if (VegetationGroundGeometry.FindOverlappingRoadId(ring, backgroundRoads ?? []) is { } roadId)
                {
                    RoadOverlapSuppressedAreaCount++;
                    _roadOverlapSuppressedAreaIds.Add(area.OsmId);
#if DEBUG
                    GD.Print($"[SceneryInspect] vegetation ground overlay suppressed: area OSM {area.OsmType}/{area.OsmId} " +
                        $"route={area.NearestRouteDistanceMeters:F1}m elevation={area.BaseElevationMeters:F2}m " +
                        $"samples={area.ElevationSampleCount} overlaps background road OSM {roadId}");
#endif
                    continue;
                }
                System.Numerics.Vector3[] polygonTriangles;
                try { polygonTriangles = BuildingMeshGeometry.TriangulateSurface(ring); }
                catch (ArgumentException) { continue; }
                var color = AreaColor(area.Category);
                var retainedTriangles = 0;
                for (var triangleIndex = 0; triangleIndex < polygonTriangles.Length; triangleIndex += 3)
                {
                    var a = polygonTriangles[triangleIndex];
                    var b = polygonTriangles[triangleIndex + 1];
                    var c = polygonTriangles[triangleIndex + 2];
                    var roadOverlap = corridor?.MeasurePolygon([
                        new System.Numerics.Vector2(a.X, a.Z), new System.Numerics.Vector2(b.X, b.Z),
                        new System.Numerics.Vector2(c.X, c.Z)]);
                    if (roadOverlap is { } measured && (measured.Intersects
                        || measured.ClearanceMeters < RoadCorridorGeometry.RoadsideClearanceMeters))
                    {
                        GroundTrianglesClippedAgainstRoads++;
                        continue;
                    }
                    surface.SetColor(color);
                    surface.AddVertex(new Vector3(a.X, a.Y, a.Z));
                    surface.SetColor(color);
                    surface.AddVertex(new Vector3(b.X, b.Y, b.Z));
                    surface.SetColor(color);
                    surface.AddVertex(new Vector3(c.X, c.Y, c.Z));
                    retainedTriangles++;
                }
                triangles += retainedTriangles;
            }
            if (triangles == 0) continue;
            surface.GenerateNormals();
            var instance = new MeshInstance3D
            {
                Name = $"VegetationAreaChunk{group.Key:D2}", Mesh = surface.Commit(),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 0.96f }
            };
            AddChild(instance); AddNode(chunkNodes, group.Key, instance); chunkCenters[group.Key] = centerDistance;
            AreaTriangleCount += triangles; AreaMeshInstanceCount++;
        }

        var treeGroups = renderedTrees.GroupBy(item => Chunk(item.NearestRouteDistanceMeters)).OrderBy(group => group.Key);
        foreach (var group in treeGroups)
        {
            var transforms = group.Select(tree =>
            {
                var position = treePositionOverrides.TryGetValue((tree.Source, tree.OsmId), out var movedPosition)
                    ? movedPosition
                    : ToGodot(tree.LocalXMeters is { } x && tree.LocalZMeters is { } z
                        ? visualRoute.GetPositionForLocalCoordinate(x, z, tree.ElevationMeters ?? originElevation)
                        : visualRoute.GetPositionForCoordinate(tree.Latitude!.Value, tree.Longitude!.Value,
                            tree.ElevationMeters ?? originElevation));
                return (Tree: tree, Position: position);
            }).ToArray();
            var nodes = new List<Node3D>();
            var trunkTransforms = transforms.Select(item => ScaledTransform(item.Position + Vector3.Up * (float)(item.Tree.HeightMeters * .15),
                new Vector3(1, (float)(item.Tree.HeightMeters * .3), 1))).ToArray();
            nodes.Add(CreateMultiMesh("TreeTrunks", new CylinderMesh
            { TopRadius = .12f, BottomRadius = .19f, Height = 1, RadialSegments = 5 },
                new StandardMaterial3D { AlbedoColor = new Color(.36f, .23f, .13f), Roughness = 1 }, trunkTransforms));

            foreach (var type in new[] { "conifer", "broadleaf" })
            {
                // Explicit OSM points and tree rows carry the generic type. Give
                // them the broadleaf proxy rather than rendering bare trunks.
                var selected = transforms.Where(item => type == "broadleaf"
                    ? item.Tree.TreeType != "conifer"
                    : item.Tree.TreeType == type).ToArray();
                if (selected.Length == 0) continue;
                var canopy = type == "conifer"
                    ? (Mesh)new CylinderMesh { TopRadius = 0, BottomRadius = 1, Height = 1.6f, RadialSegments = 5 }
                    : new SphereMesh { Radius = 1, Height = 1.5f, RadialSegments = 5, Rings = 2 };
                var canopyTransforms = selected.Select(item =>
                {
                    var tree = item.Tree; var radius = (float)tree.CanopyRadiusMeters;
                    var canopyHeight = type == "conifer" ? (float)(tree.HeightMeters * .43) : (float)(tree.HeightMeters * .32);
                    var centerY = TreeCanopyPlacement.CenterY(tree.HeightMeters, canopyHeight,
                        type == "conifer" ? 1.6f : 1.5f);
                    return ScaledTransform(item.Position + Vector3.Up * centerY,
                        new Vector3(radius, canopyHeight, radius));
                }).ToArray();
                var canopyColors = selected.Select(item => CanopyColor(item.Tree.OsmId, type)).ToArray();
                nodes.Add(CreateMultiMesh(type == "conifer" ? "ConiferCanopies" : "BroadleafCanopies", canopy,
                    new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 1 },
                    canopyTransforms, canopyColors));
            }
            foreach (var node in nodes)
            {
                AddChild(node);
                if (node is MultiMeshInstance3D batch) _treeBatches.Add(batch);
            }
            MultiMeshCount += nodes.Count;
            chunkNodes[group.Key] = chunkNodes.GetValueOrDefault(group.Key, []);
            chunkNodes[group.Key].AddRange(nodes);
            chunkCenters[group.Key] = CenterDistance(group.Key);
        }
        foreach (var pair in chunkNodes.OrderBy(item => item.Key))
            _chunks.Add(new VisibleChunk(pair.Key, chunkCenters[pair.Key], pair.Value));
        timer.Stop(); BuildMilliseconds = timer.Elapsed.TotalMilliseconds;
    }

    public void UpdateForRideDistance(double rideDistanceMeters)
    {
        if (_routeLengthMeters <= 0) return;
        var wrapped = _wrapsAtRouteEnd
            ? ((rideDistanceMeters % _routeLengthMeters) + _routeLengthMeters) % _routeLengthMeters
            : Math.Clamp(rideDistanceMeters, 0, _routeLengthMeters);
        var visible = 0;
        foreach (var chunk in _chunks)
        {
            var difference = Math.Abs(chunk.CenterDistanceMeters - wrapped);
            var along = _wrapsAtRouteEnd ? Math.Min(difference, _routeLengthMeters - difference) : difference;
            var show = along <= _visibleDistanceMeters;
            foreach (var node in chunk.Nodes) node.Visible = show;
            if (show) visible++;
        }
        VisibleVegetationChunks = visible;
    }

    public void SetGraphicsQuality(string? quality, double rideDistanceMeters)
    {
        var profile = RouteSceneryLayer.NormalizeQuality(quality);
        (_treeDensityShare, _visibleDistanceMeters) = profile switch
        {
            "low" => (.40f, 320d),
            "high" => (1f, VisibleDistanceMeters),
            _ => (.68f, 560d)
        };
        foreach (var batch in _treeBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _treeDensityShare);
            batch.CastShadow = profile == "high"
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off;
        }
        UpdateForRideDistance(rideDistanceMeters);
    }

    private int Chunk(double routeDistance) => Math.Clamp((int)(routeDistance / ChunkLengthMeters), 0,
        Math.Max(0, (int)Math.Ceiling(_routeLengthMeters / ChunkLengthMeters) - 1));
    private double CenterDistance(int index) => Math.Min(_routeLengthMeters - .01, index * ChunkLengthMeters + ChunkLengthMeters / 2);
    private void AddNode(Dictionary<int, List<Node3D>> groups, int index, Node3D node)
    {
        groups[index] = groups.GetValueOrDefault(index, []); groups[index].Add(node);
    }
    private static Color AreaColor(string category) => category switch
    {
        "wood" or "forest" or "nature-reserve" => WodraWorldStyle.Forest,
        "grass" or "grassland" or "meadow" => WodraWorldStyle.Meadow,
        _ => WodraWorldStyle.Grass
    };
    private static Vector3 ToGodot(System.Numerics.Vector3 value) => new(value.X, value.Y, value.Z);
    private static System.Numerics.Vector2[] TreeFootprint(System.Numerics.Vector3 center, float radius) =>
    [
        new(center.X - radius, center.Z - radius), new(center.X - radius, center.Z + radius),
        new(center.X + radius, center.Z + radius), new(center.X + radius, center.Z - radius)
    ];
    private static Transform3D ScaledTransform(Vector3 position, Vector3 scale) =>
        new(new Basis(Vector3.Right * scale.X, Vector3.Up * scale.Y, Vector3.Back * scale.Z), position);
    private static Color CanopyColor(long osmId, string type)
    {
        var palette = type == "conifer"
            ? new[] { new Color(.14f,.27f,.18f), new Color(.18f,.33f,.21f), new Color(.22f,.37f,.23f), new Color(.16f,.30f,.24f) }
            : new[] { new Color(.28f,.39f,.22f), new Color(.34f,.45f,.25f), new Color(.39f,.45f,.25f), new Color(.25f,.37f,.25f), new Color(.42f,.46f,.29f) };
        unchecked
        {
            var hash = (ulong)osmId ^ ((ulong)osmId >> 32);
            hash ^= type == "conifer" ? 0x9E3779B97F4A7C15UL : 0xD6E8FEB86659FD93UL;
            hash ^= hash >> 30; hash *= 0xBF58476D1CE4E5B9UL;
            hash ^= hash >> 27; hash *= 0x94D049BB133111EBUL;
            hash ^= hash >> 31;
            return palette[(int)(hash % (uint)palette.Length)];
        }
    }
    private static MultiMeshInstance3D CreateMultiMesh(string name, Mesh mesh, Material material,
        IReadOnlyList<Transform3D> transforms, IReadOnlyList<Color>? colors = null)
    {
        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            UseColors = colors is not null,
            InstanceCount = transforms.Count
        };
        for (var i = 0; i < transforms.Count; i++)
        {
            multimesh.SetInstanceTransform(i, transforms[i]);
            if (colors is not null) multimesh.SetInstanceColor(i, colors[i]);
        }
        return new MultiMeshInstance3D { Name = name, Multimesh = multimesh, MaterialOverride = material };
    }
}
