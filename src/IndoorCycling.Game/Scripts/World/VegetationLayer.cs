using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    private readonly List<MultiMeshInstance3D> _mediumTreeBatches = [];
    private readonly List<MultiMeshInstance3D> _distantTreeBatches = [];
    private double _routeLengthMeters;
    private double _visibleDistanceMeters = VisibleDistanceMeters;
    private float _treeDensityShare = 1;
    private float _nearTreeDistanceMeters = 64;
    private float _mediumTreeDistanceMeters = 128;
    private float _farTreeDistanceMeters = 210;
    private bool _wrapsAtRouteEnd;
    private double _lastDebugReportedDistanceMeters = double.NegativeInfinity;
    private double _lastRideDistanceMeters;
    private (double StartMeters, double EndMeters)? _landscapeFieldPilotRange;
    private int _currentVisibleTreeInstances;
    private int _currentVisibleTreeTriangles;

    public int VegetationAreaCount { get; private set; }
    public int TreesLoaded { get; private set; }
    public int MappedTreesLoaded { get; private set; }
    public int GeneratedAreaTrees { get; private set; }
    public int GeneratedTreeClusters { get; private set; }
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
    public VegetationTerrainSampler? TerrainSampler { get; private set; }
    public int CreatedSceneNodeCount => _chunks.Sum(item => item.Nodes.Count) + 1;
    public int VisibleTreeInstanceCount => _currentVisibleTreeInstances;
    public IReadOnlyList<VegetationTreePlacement> TreePlacements { get; private set; } = [];
    public int VisibleTreeTriangleEstimate => _currentVisibleTreeTriangles;
    public double BuildMilliseconds { get; private set; }
    private readonly List<long> _roadOverlapSuppressedAreaIds = [];

    public void Configure(VisualRoute visualRoute, RouteDefinition route, RouteVegetationData data,
        IReadOnlyList<TerrainRoadCorridor>? backgroundRoads = null,
        IReadOnlyList<Vector3>? authoredSceneCenters = null,
        IReadOnlyList<double>? authoredSceneRouteDistances = null,
        RoadCorridorGeometry? sharedCorridor = null)
        => ConfigureAsync(visualRoute, route, data, backgroundRoads, authoredSceneCenters,
            authoredSceneRouteDistances, sharedCorridor).GetAwaiter().GetResult();

    public async Task ConfigureAsync(VisualRoute visualRoute, RouteDefinition route, RouteVegetationData data,
        IReadOnlyList<TerrainRoadCorridor>? backgroundRoads = null,
        IReadOnlyList<Vector3>? authoredSceneCenters = null,
        IReadOnlyList<double>? authoredSceneRouteDistances = null,
        RoadCorridorGeometry? sharedCorridor = null,
        Func<Task>? yieldBetweenBatches = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_chunks.Count > 0 || VegetationAreaCount > 0 || TreesLoaded > 0)
            throw new InvalidOperationException("Vegetation layer is already configured.");
        var timer = Stopwatch.StartNew();
        var routeRoot = GetParent() as Node3D
            ?? throw new InvalidOperationException("Vegetation needs to be attached to its route root before configuration.");
        var terrain = TerrainSampler = new VegetationTerrainSampler(routeRoot, initialize: false);
        await terrain.InitializeAsync(yieldBetweenBatches, cancellationToken);
        _routeLengthMeters = route.DistanceMeters;
        _wrapsAtRouteEnd = !visualRoute.IsPointToPoint;
        var corridor = sharedCorridor ?? VegetationEnvironmentClassifier.CreateRideableCorridor(visualRoute, route);
        var originElevation = route.Points?.FirstOrDefault()?.ElevationMeters ?? 0;
        var routeIndex = new BackgroundStreetGeometry.RouteSegmentSpatialIndex(visualRoute.Samples);
        var authoredCenters = authoredSceneCenters?.Select(center =>
            new System.Numerics.Vector3(center.X, center.Y, center.Z)).ToArray() ?? [];
        var authoredDistances = authoredSceneRouteDistances ?? [];
        var sceneFilteredTrees = data.Trees.Where(tree =>
        {
            if (authoredDistances.Any(distance =>
                    Math.Abs(tree.NearestRouteDistanceMeters - distance) <= AuthoredSceneBackdropChainageRadiusMeters))
                return false;
            var position = ToGodot(tree.LocalXMeters is { } x && tree.LocalZMeters is { } z
                ? visualRoute.GetPositionForLocalCoordinate(x, z, tree.ElevationMeters ?? originElevation)
                : visualRoute.GetPositionForCoordinate(tree.Latitude!.Value, tree.Longitude!.Value,
                    tree.ElevationMeters ?? originElevation));
            var point = new System.Numerics.Vector3(position.X, position.Y, position.Z);
            return !authoredCenters.Any(center => RouteSceneTransformMath.IsWithinHorizontalRadius(point,
                center, (float)RouteSceneLayer.AuthoredSceneReplacementRadiusMeters));
        }).ToArray();
        TreesSuppressedForAuthoredScene = data.Trees.Count - sceneFilteredTrees.Length;
        VegetationAreaCount = data.Areas.Count;
        ExplicitTrees = sceneFilteredTrees.Count(item => item.Source == "osm-tree");
        TreeRows = sceneFilteredTrees.Count(item => item.Source == "tree-row");
        var mappedTrees = new List<VegetationTreePlacement>(sceneFilteredTrees.Length);
        var processedTrees = 0;
        foreach (var tree in sceneFilteredTrees)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (yieldBetweenBatches is not null && ++processedTrees % 16 == 0)
                await yieldBetweenBatches();
            var source = ToGodot(tree.LocalXMeters is { } x && tree.LocalZMeters is { } z
                ? visualRoute.GetPositionForLocalCoordinate(x, z, tree.ElevationMeters ?? originElevation)
                : visualRoute.GetPositionForCoordinate(tree.Latitude!.Value, tree.Longitude!.Value,
                    tree.ElevationMeters ?? originElevation));
            var point = new System.Numerics.Vector3(source.X, source.Y, source.Z);
            var canopyRadius = (float)Math.Clamp(tree.CanopyRadiusMeters, .45, 4.5);
            if (corridor is not null)
            {
                var clearance = corridor.MeasurePolygon(TreeFootprint(point, canopyRadius));
                if (clearance.Intersects || clearance.ClearanceMeters < RoadCorridorGeometry.RoadsideClearanceMeters)
                {
                    var pose = visualRoute.GetPoseAtDistance(tree.NearestRouteDistanceMeters);
                    var side = RiderLaneMath.LocalLeft(pose.Forward);
                    var forwardAxis = System.Numerics.Vector3.Normalize(pose.Forward);
                    var lateral = System.Numerics.Vector3.Dot(point - pose.Position, side);
                    var forward = System.Numerics.Vector3.Dot(point - pose.Position, forwardAxis);
                    var placement = corridor.FindSafeRoutePlacement(visualRoute, tree.NearestRouteDistanceMeters,
                        lateral, forward, canopyRadius * 2, canopyRadius * 2,
                        maximumShiftMeters: 16, searchStepMeters: .25f);
                    if (!placement.Resolved)
                    {
                        TreeTrunksUnresolvedForRoadClearance++;
                        GD.PrintErr($"[RoadCorridor] mapped tree suppressed source={tree.Source} osm={tree.OsmId} " +
                            $"route={route.Id} chainage={tree.NearestRouteDistanceMeters:F1}");
                        continue;
                    }
                    point = pose.Position + side * placement.VisualLateralMeters
                        + forwardAxis * placement.VisualForwardMeters;
                    TreeTrunksRelocatedForRoadClearance++;
                }
            }
            var position = new Vector3(point.X, point.Y, point.Z);
            if (terrain.TrySample(position, out var ground, out _)) position.Y = ground.Y;
            if (corridor is not null)
            {
                var finalClearance = corridor.MeasurePolygon(TreeFootprint(
                    new System.Numerics.Vector3(position.X, position.Y, position.Z), canopyRadius));
                if (finalClearance.Intersects || finalClearance.ClearanceMeters < RoadCorridorGeometry.RoadsideClearanceMeters)
                {
                    TreeTrunksUnresolvedForRoadClearance++;
                    GD.PrintErr($"[RoadCorridor] mapped tree suppressed after final canopy check source={tree.Source} " +
                        $"osm={tree.OsmId} route={route.Id} chainage={tree.NearestRouteDistanceMeters:F1} " +
                        $"clearance={finalClearance.ClearanceMeters:F2}m");
                    continue;
                }
            }
            var nearest = routeIndex.Nearest(new System.Numerics.Vector3(position.X, position.Y, position.Z));
            var kind = tree.Source.Equals("tree-row", StringComparison.OrdinalIgnoreCase) ? "poplar"
                : tree.TreeType.Equals("conifer", StringComparison.OrdinalIgnoreCase) ? "conifer" : "broadleaf";
            var seed = VegetationAreaTreeGenerator.StableSampleSeed(route.Id, tree.Source,
                tree.OsmId, kind, position);
            mappedTrees.Add(new VegetationTreePlacement(kind, position, (float)tree.HeightMeters,
                canopyRadius, nearest.DistanceMeters, seed, seed, false));
        }
        MappedTreesLoaded = mappedTrees.Count;
        var occupiedTreePositions = mappedTrees.Select(tree => tree.Position).ToArray();
        var areaGeneration = yieldBetweenBatches is null
            ? VegetationAreaTreeGenerator.Generate(visualRoute, route, data.Areas,
                occupiedTreePositions, corridor, terrain, cancellationToken)
            : await Task.Run(() => VegetationAreaTreeGenerator.Generate(visualRoute, route, data.Areas,
                occupiedTreePositions, corridor, terrain, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var areaTrees = areaGeneration.Trees;
        GeneratedAreaTrees = areaTrees.Count;
        GeneratedTreeClusters = areaGeneration.ClusterCount;
        GeneratedTrees = sceneFilteredTrees.Count(item => item.Source == "generated") + GeneratedAreaTrees;
        var renderedTrees = mappedTrees.Concat(areaTrees).ToArray();
        TreePlacements = renderedTrees;
        TreesLoaded = renderedTrees.Length;
        var chunkNodes = new Dictionary<int, List<Node3D>>();
        var chunkCenters = new Dictionary<int, double>();
        var areaGroups = data.Areas.Where(item => item.RenderGround && item.BaseElevationMeters is not null)
            .GroupBy(item => Chunk(item.NearestRouteDistanceMeters)).OrderBy(group => group.Key);
        var processedAreas = 0;
        foreach (var group in areaGroups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var centerDistance = CenterDistance(group.Key);
            var surface = new SurfaceTool(); surface.Begin(Mesh.PrimitiveType.Triangles);
            var triangles = 0;
            foreach (var area in group)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (yieldBetweenBatches is not null && ++processedAreas % 4 == 0)
                    await yieldBetweenBatches();
                var ring = area.Polygon.Select(coordinate =>
                {
                    var local = visualRoute.GetPositionForCoordinate(coordinate[1], coordinate[0], area.BaseElevationMeters!.Value);
                    var samplePoint = new Vector3(local.X, local.Y, local.Z);
                    if (terrain.TrySample(samplePoint, out var ground, out _)) samplePoint.Y = ground.Y;
                    return new System.Numerics.Vector3(samplePoint.X, (float)(samplePoint.Y + .035), samplePoint.Z);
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
                    surface.SetColor(WodraWorldStyle.CompatibilityVertexColor(color));
                    surface.AddVertex(new Vector3(a.X, a.Y, a.Z));
                    surface.SetColor(WodraWorldStyle.CompatibilityVertexColor(color));
                    surface.AddVertex(new Vector3(b.X, b.Y, b.Z));
                    surface.SetColor(WodraWorldStyle.CompatibilityVertexColor(color));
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
            if (yieldBetweenBatches is not null) await yieldBetweenBatches();
        }

        var treeGroups = renderedTrees.GroupBy(item => Chunk(item.RouteDistanceMeters)).OrderBy(group => group.Key);
        foreach (var group in treeGroups)
        foreach (var type in new[] { "conifer", "broadleaf", "poplar" })
        {
            cancellationToken.ThrowIfCancellationRequested();
            var selected = group.Where(item => item.Kind == type).OrderBy(item => item.Seed).ToArray();
            if (selected.Length == 0) continue;
            var chunkPose = visualRoute.GetPoseAtDistance(CenterDistance(group.Key));
            var chunkOrigin = ToGodot(chunkPose.Position);
            var baseName = type switch
            {
                "conifer" => "ConiferTrees",
                "poplar" => "PoplarTrees",
                _ => "BroadleafTrees"
            };
            foreach (var variantGroup in selected.GroupBy(item =>
                VegetationMeshLibrary.NearTreeVariantIndex(type, item.Seed)).OrderBy(item => item.Key))
            {
                var variantTrees = variantGroup.ToArray();
                var nearMesh = VegetationMeshLibrary.GetNearTree(type, variantGroup.Key);
                var sourceSize = nearMesh.GetAabb().Size;
                var nearTransforms = variantTrees.Select(item =>
                {
                    var width = item.CanopyRadiusMeters * 2;
                    var depth = width * (.86f + ((item.Seed >> 24) & 0xFF) / 255f * .14f);
                    var yaw = (float)((item.Seed & 0xFFFFFFUL) / 16777216d * Mathf.Tau);
                    var scale = new Vector3(width / Math.Max(.01f, sourceSize.X),
                        item.HeightMeters / Math.Max(.01f, sourceSize.Y), depth / Math.Max(.01f, sourceSize.Z));
                    return new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale), item.Position - chunkOrigin);
                }).ToArray();
                var nearUsesInstanceColor = !VegetationMeshLibrary.UsesImportedNearAsset(type);
                var treeColors = nearUsesInstanceColor
                    ? variantTrees.Select(item => VegetationMeshLibrary.InstanceColor(type, item.Seed)).ToArray()
                    : null;
                var node = CreateMultiMesh($"{baseName}Near{variantGroup.Key + 1}", nearMesh, null,
                    nearTransforms, treeColors);
                node.Position = chunkOrigin;
                node.VisibilityRangeEnd = _nearTreeDistanceMeters;
                node.VisibilityRangeEndMargin = 10;
                node.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                AddChild(node);
                _treeBatches.Add(node);
                MultiMeshCount++;
                AddNode(chunkNodes, group.Key, node);
                // Keep the tree's scale, orientation and colour stable while
                // dropping to a shared simplified mesh beyond the near band.
                var mediumMesh = VegetationMeshLibrary.Get($"{type}#{variantGroup.Key}",
                    VegetationDetailTier.Medium);
                var mediumSize = mediumMesh.GetAabb().Size;
                var mediumTransforms = variantTrees.Select(item =>
                {
                    var width = item.CanopyRadiusMeters * 2;
                    var depth = width * (.86f + ((item.Seed >> 24) & 0xFF) / 255f * .14f);
                    var yaw = (float)((item.Seed & 0xFFFFFFUL) / 16777216d * Mathf.Tau);
                    var scale = new Vector3(width / Math.Max(.01f, mediumSize.X),
                        item.HeightMeters / Math.Max(.01f, mediumSize.Y), depth / Math.Max(.01f, mediumSize.Z));
                    return new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale), item.Position - chunkOrigin);
                }).ToArray();
                var medium = CreateMultiMesh($"{baseName}Medium{variantGroup.Key + 1}",
                    mediumMesh, null, mediumTransforms, treeColors);
                medium.Position = chunkOrigin;
                medium.VisibilityRangeBegin = Math.Max(0, _nearTreeDistanceMeters - 12);
                medium.VisibilityRangeBeginMargin = 12;
                medium.VisibilityRangeEnd = _mediumTreeDistanceMeters;
                medium.VisibilityRangeEndMargin = 16;
                medium.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                medium.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                AddChild(medium);
                _mediumTreeBatches.Add(medium);
                AddNode(chunkNodes, group.Key, medium);

            }
            foreach (var variantGroup in selected.GroupBy(item =>
                         VegetationMeshLibrary.NearTreeVariantIndex(type, item.Seed)).OrderBy(item => item.Key))
            {
                var variantTrees = variantGroup.ToArray();
                var farMesh = VegetationMeshLibrary.Get($"{type}#{variantGroup.Key}",
                    VegetationDetailTier.Far);
                var sourceSize = farMesh.GetAabb().Size;
                var farTransforms = variantTrees.Select(item =>
                {
                    var width = item.CanopyRadiusMeters * 2;
                    var depth = width * (.86f + ((item.Seed >> 24) & 0xFF) / 255f * .14f);
                    var yaw = (float)((item.Seed & 0xFFFFFFUL) / 16777216d * Mathf.Tau);
                    var scale = new Vector3(width / Math.Max(.01f, sourceSize.X),
                        item.HeightMeters / Math.Max(.01f, sourceSize.Y), depth / Math.Max(.01f, sourceSize.Z));
                    return new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale), item.Position - chunkOrigin);
                }).ToArray();
                var farColors = variantTrees.Select(item => VegetationMeshLibrary.InstanceColor(type, item.Seed)).ToArray();
                var distant = CreateMultiMesh($"{baseName}Far{variantGroup.Key + 1}", farMesh, null,
                    farTransforms, farColors);
                distant.Position = chunkOrigin;
                distant.VisibilityRangeBegin = Math.Max(0, _mediumTreeDistanceMeters - 16);
                distant.VisibilityRangeBeginMargin = 16;
                distant.VisibilityRangeEnd = _farTreeDistanceMeters;
                distant.VisibilityRangeEndMargin = 24;
                distant.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                distant.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                AddChild(distant);
                _distantTreeBatches.Add(distant);
                AddNode(chunkNodes, group.Key, distant);
            }
            chunkCenters[group.Key] = CenterDistance(group.Key);
        }
        foreach (var pair in chunkNodes.OrderBy(item => item.Key))
            _chunks.Add(new VisibleChunk(pair.Key, chunkCenters[pair.Key], pair.Value));
#if DEBUG
        GD.Print($"[VegetationInspect] route={route.Id} sourceTrees={data.Trees.Count} " +
            $"mapped={MappedTreesLoaded} sceneSuppressed={TreesSuppressedForAuthoredScene} " +
            $"roadUnresolved={TreeTrunksUnresolvedForRoadClearance} areaGenerated={GeneratedAreaTrees} " +
            $"clusters={GeneratedTreeClusters} treeBatches={MultiMeshCount} areas={VegetationAreaCount} " +
            $"areaTriangles={AreaTriangleCount}");
        foreach (var group in renderedTrees.GroupBy(item => Chunk(item.RouteDistanceMeters)).OrderBy(item => item.Key))
        {
            var lateralDistances = group.Select(item => Math.Sqrt(routeIndex.Nearest(
                new System.Numerics.Vector3(item.Position.X, item.Position.Y, item.Position.Z)).DistanceSquared))
                .OrderBy(distance => distance).ToArray();
            var lateralMedian = lateralDistances[lateralDistances.Length / 2];
            var lateralP95 = lateralDistances[(int)Math.Ceiling(lateralDistances.Length * .95) - 1];
            GD.Print($"[VegetationInspect] route={route.Id} chunk={group.Key} trees={group.Count()} " +
                $"broadleaf={group.Count(item => item.Kind == "broadleaf")} " +
                $"conifer={group.Count(item => item.Kind == "conifer")} " +
                $"lateralP50={lateralMedian:F1}m lateralP95={lateralP95:F1}m " +
                $"first={group.First().Position}");
        }
#endif
        timer.Stop(); BuildMilliseconds = timer.Elapsed.TotalMilliseconds;
    }

    public void UpdateForRideDistance(double rideDistanceMeters)
    {
        if (_routeLengthMeters <= 0) return;
        _lastRideDistanceMeters = rideDistanceMeters;
        var wrapped = _wrapsAtRouteEnd
            ? ((rideDistanceMeters % _routeLengthMeters) + _routeLengthMeters) % _routeLengthMeters
            : Math.Clamp(rideDistanceMeters, 0, _routeLengthMeters);
        var pilotRange = _landscapeFieldPilotRange;
        var suppressLegacyLayer = pilotRange is { } activeRange
            && wrapped >= activeRange.StartMeters - _farTreeDistanceMeters
            && wrapped <= activeRange.EndMeters + _farTreeDistanceMeters;
        // The field replaces all legacy vegetation in its visible pilot window.
        // Some source trees are authored as geometry outside the tree MultiMesh
        // batches, so hiding only named tree batches leaves duplicate crowns.
        Visible = !suppressLegacyLayer;
        var visible = 0;
        _currentVisibleTreeInstances = _currentVisibleTreeTriangles = 0;
        foreach (var chunk in _chunks)
        {
            var difference = Math.Abs(chunk.CenterDistanceMeters - wrapped);
            var along = _wrapsAtRouteEnd ? Math.Min(difference, _routeLengthMeters - difference) : difference;
            var show = along <= _visibleDistanceMeters;
            var suppressLegacyTrees = pilotRange is { } range
                && chunk.CenterDistanceMeters >= range.StartMeters - _farTreeDistanceMeters - ChunkLengthMeters * .5
                && chunk.CenterDistanceMeters <= range.EndMeters + _farTreeDistanceMeters + ChunkLengthMeters * .5;
            foreach (var node in chunk.Nodes)
                node.Visible = show && !(suppressLegacyTrees && IsTreeBatch(node));
            if (show) visible++;
            if (!show) continue;
            var tier = along <= _nearTreeDistanceMeters ? "Near"
                : along <= _mediumTreeDistanceMeters ? "Medium"
                : along <= _farTreeDistanceMeters ? "Far" : null;
            if (tier is null || suppressLegacyTrees) continue;
            foreach (var batch in chunk.Nodes.OfType<MultiMeshInstance3D>()
                         .Where(item => tier switch
                         {
                             "Near" => item.Name.ToString().Contains("TreesNear", StringComparison.Ordinal),
                             "Medium" => item.Name.ToString().Contains("TreesMedium", StringComparison.Ordinal),
                            "Far" => item.Name.ToString().Contains("TreesFar", StringComparison.Ordinal),
                             _ => false
                         }))
            {
                var instances = CountVisibleInstances(batch);
                _currentVisibleTreeInstances += instances;
                _currentVisibleTreeTriangles += instances * (batch.Multimesh.Mesh?.GetFaces().Length / 3 ?? 0);
            }
        }
        VisibleVegetationChunks = visible;
#if DEBUG
        if (!double.IsFinite(_lastDebugReportedDistanceMeters)
            || Math.Abs(wrapped - _lastDebugReportedDistanceMeters) >= 200)
        {
            _lastDebugReportedDistanceMeters = wrapped;
            GD.Print($"[VegetationInspect] rideDistance={wrapped:F1} visibleChunks={VisibleVegetationChunks} " +
                $"visibleTreeInstances={VisibleTreeInstanceCount} visibleTreeTriangles={VisibleTreeTriangleEstimate}");
        }
#endif
    }

    /// <summary>
    /// Hides the older route-scattered tree batches within the visual reach of
    /// a terrain-space pilot field. The field owns trees only for its bounded
    /// pilot section; legacy scenery remains active elsewhere on the route.
    /// </summary>
    public void UseLandscapeFieldForPilotSection(double startMeters, double endMeters)
    {
        if (!double.IsFinite(startMeters) || !double.IsFinite(endMeters) || startMeters < 0
            || endMeters <= startMeters || endMeters > _routeLengthMeters)
            throw new ArgumentOutOfRangeException(nameof(startMeters), "Landscape field section must fit the loaded route.");
        _landscapeFieldPilotRange = (startMeters, endMeters);
        UpdateForRideDistance(_lastRideDistanceMeters);
        var suppressedTrees = _chunks
            .Where(chunk => chunk.CenterDistanceMeters >= startMeters - _farTreeDistanceMeters - ChunkLengthMeters * .5
                && chunk.CenterDistanceMeters <= endMeters + _farTreeDistanceMeters + ChunkLengthMeters * .5)
            .SelectMany(chunk => chunk.Nodes)
            .Where(IsTreeBatch)
            .ToArray();
        foreach (var treeBatch in suppressedTrees) treeBatch.Visible = false;
        // The generated field is the complete vegetation source in this
        // bounded study. Hide this legacy layer now so non-MultiMesh source
        // crowns cannot leak into the pilot before the next ride update applies
        // the normal route-distance visibility policy.
        Visible = false;
        GD.Print($"[VegetationLayer] legacy tree batches suppressed within rendered pilot field " +
            $"section={startMeters:F0}-{endMeters:F0}m reach={_farTreeDistanceMeters:F0}m " +
            $"batches={suppressedTrees.Length} stillVisible={suppressedTrees.Count(batch => batch.Visible)}");
    }

    private static bool IsTreeBatch(Node3D node) => node is MultiMeshInstance3D
        && (node.Name.ToString().Contains("TreesNear", StringComparison.Ordinal)
            || node.Name.ToString().Contains("TreesMedium", StringComparison.Ordinal)
            || node.Name.ToString().Contains("TreesFar", StringComparison.Ordinal));

    public void SetGraphicsQuality(string? quality, double rideDistanceMeters)
    {
        var profile = RouteSceneryLayer.NormalizeQuality(quality);
        (_treeDensityShare, _nearTreeDistanceMeters, _mediumTreeDistanceMeters, _farTreeDistanceMeters) = profile switch
        {
            "low" => (.46f, 40f, 78f, 128f),
            "high" => (1f, 128f, 244f, 420f),
            // Match the route scenery's medium tier so imported foliage changes
            // to solid simplified silhouettes before the P620's shadow-heavy
            // near range becomes fill-rate bound.
            _ => (.78f, 56f, 132f, 260f)
        };
        _visibleDistanceMeters = _farTreeDistanceMeters + ChunkLengthMeters * .5;
        foreach (var batch in _treeBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _treeDensityShare);
            batch.VisibilityRangeEnd = _nearTreeDistanceMeters;
            batch.CastShadow = profile != "low"
                ? GeometryInstance3D.ShadowCastingSetting.On
                : GeometryInstance3D.ShadowCastingSetting.Off;
        }
        foreach (var batch in _mediumTreeBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _treeDensityShare);
            batch.VisibilityRangeBegin = Math.Max(0, _nearTreeDistanceMeters - 12);
            batch.VisibilityRangeEnd = _mediumTreeDistanceMeters;
        }
        foreach (var batch in _distantTreeBatches)
        {
            batch.Multimesh.VisibleInstanceCount = (int)MathF.Ceiling(batch.Multimesh.InstanceCount * _treeDensityShare);
            batch.VisibilityRangeBegin = Math.Max(0, _mediumTreeDistanceMeters - 16);
            batch.VisibilityRangeEnd = _farTreeDistanceMeters;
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
    private static int CountVisibleInstances(MultiMeshInstance3D batch)
    {
        var multimesh = batch.Multimesh;
        return multimesh.VisibleInstanceCount < 0
            ? multimesh.InstanceCount
            : Math.Clamp(multimesh.VisibleInstanceCount, 0, multimesh.InstanceCount);
    }
    private static Color AreaColor(string category) => category switch
    {
        "wood" or "forest" or "nature-reserve" => WodraWorldStyle.Forest,
        "park" => WodraWorldStyle.Meadow.Lerp(WodraWorldStyle.Forest, .28f),
        "garden" => WodraWorldStyle.Meadow.Lerp(WodraWorldStyle.Grass, .22f),
        "grass" or "grassland" or "meadow" => new Color(.43f, .49f, .29f),
        "recreation" => new Color(.39f, .48f, .32f),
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
    private static MultiMeshInstance3D CreateMultiMesh(string name, Mesh mesh, Material? material,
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
            if (colors is not null)
                multimesh.SetInstanceColor(i, WodraWorldStyle.CompatibilityVertexColor(colors[i]));
        }
        return new MultiMeshInstance3D { Name = name, Multimesh = multimesh, MaterialOverride = material };
    }
}
