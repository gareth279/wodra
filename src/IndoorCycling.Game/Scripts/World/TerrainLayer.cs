using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Offline LINZ terrain chunks, culled by physical distance from the rider.</summary>
public partial class TerrainLayer : Node3D
{
    private const double NearTerrainVisibleRadiusMeters = 1200;
    private const double FarTerrainVisibleRadiusMeters = 3200;
    private const double TerrainCollisionRadiusMeters = 1200;
    private double _farTerrainVisibleRadiusMeters = 1200;
    private VisualRoute? _route;
    private readonly System.Collections.Generic.List<(Vector2 Center, bool Far, MeshInstance3D Mesh,
        StaticBody3D? CollisionBody)> _chunks = [];
    private double _routeLength;
    public int TerrainChunksLoaded => _chunks.Count;
    public int VisibleTerrainChunks { get; private set; }
    public double TerrainSpacingMeters { get; private set; }
    public double FarTerrainSpacingMeters { get; private set; }
    public double CoverageRadiusMeters { get; private set; }
    public int NearTerrainChunks => _chunks.Count(c => !c.Far);
    public int FarTerrainChunks => _chunks.Count(c => c.Far);
    public int VisibleNearTerrainChunks { get; private set; }
    public int VisibleFarTerrainChunks { get; private set; }
    public int TerrainTriangleCount { get; private set; }
    public int RoadRefinedCellCount { get; private set; }
    public int RoadClearanceAdjustedVertices { get; private set; }
    public double BuildMilliseconds { get; private set; }
    public bool HoldVisibilityForVisualProbe { get; set; }

    public bool Configure(VisualRoute route, string resourceName, string routeId,
        IReadOnlyList<TerrainRoadCorridor>? backgroundRoads = null,
        RouteDiscipline discipline = RouteDiscipline.Road)
        => ConfigureAsync(route, resourceName, routeId, backgroundRoads, discipline).GetAwaiter().GetResult();

    public async Task<bool> ConfigureAsync(VisualRoute route, string resourceName, string routeId,
        IReadOnlyList<TerrainRoadCorridor>? backgroundRoads = null,
        RouteDiscipline discipline = RouteDiscipline.Road,
        Func<Task>? yieldBetweenBatches = null)
    {
        var assembly = typeof(RouteCatalog).Assembly;
        var data = yieldBetweenBatches is null
            ? RouteTerrainDataLoader.TryLoadEmbedded(assembly, resourceName, routeId)
            : await Task.Run(() => RouteTerrainDataLoader.TryLoadEmbedded(assembly, resourceName, routeId));
        return await ConfigureAsync(route, data, backgroundRoads, discipline, yieldBetweenBatches);
    }

    public async Task<bool> ConfigureAsync(VisualRoute route, RouteTerrainData? data,
        IReadOnlyList<TerrainRoadCorridor>? backgroundRoads = null,
        RouteDiscipline discipline = RouteDiscipline.Road,
        Func<Task>? yieldBetweenBatches = null)
    {
        if (data is null) return false;
        var timer = Stopwatch.StartNew();
        _routeLength = route.LengthMeters;
        _route = route;
        TerrainSpacingMeters = data.SpacingMeters;
        FarTerrainSpacingMeters = data.FarSpacingMeters;
        CoverageRadiusMeters = Math.Max(data.NearRadiusMeters, data.FarRadiusMeters);
        _farTerrainVisibleRadiusMeters = Math.Min(FarTerrainVisibleRadiusMeters,
            Math.Max(data.NearRadiusMeters, data.FarRadiusMeters));
        var trailIntegration = discipline == RouteDiscipline.MountainBike
            ? TrailTerrainIntegrationProfile.MountainBike(TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters)
            : (TrailTerrainIntegrationProfile?)null;
        TerrainMeshBuildResult built;
        if (yieldBetweenBatches is null)
            built = TerrainMeshGeometry.Build(data, route.Samples, backgroundRoads ?? [], trailIntegration);
        else
            built = await Task.Run(() => TerrainMeshGeometry.Build(data, route.Samples,
                backgroundRoads ?? [], trailIntegration));
        RoadClearanceAdjustedVertices = built.AdjustedForRoadClearanceVertices;
        TerrainTriangleCount = built.TriangleCount;
        RoadRefinedCellCount = built.RoadRefinedCellCount;
        // RouteSceneryLayer installs the shared terrain material after its
        // deterministic biome and vegetation-contact maps have been built.
        // Start with the generic vertex palette so there is no pilot-only
        // material that gets immediately overwritten later in route setup.
        Material material = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Roughness = 1,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var processedIndices = 0;
        foreach (var chunk in built.Chunks)
        {
            if (chunk.Indices.Length == 0) continue;
            var surface = new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var index in chunk.Indices)
            {
                if (yieldBetweenBatches is not null && (++processedIndices & 4095) == 0)
                    await yieldBetweenBatches();
                // TerrainMeshGeometry accumulates normals across shared grid
                // vertices. Keep that smooth shading instead of recomputing a
                // flat normal per triangle, which made coarse terrain cells
                // read as disconnected square plates in RideScreen.
                var vertex = ToGodot(chunk.Vertices[index]);
                var normal = ToGodot(chunk.Normals[index]).Normalized();
                if (normal.Y < 0) normal = -normal;
                var variation = StableVariation(vertex);
                surface.SetNormal(normal);
                surface.SetColor(WodraWorldStyle.TerrainFaceColor(vertex.Y, normal.Y, variation));
                surface.AddVertex(vertex);
            }
            surface.Index();
            var instance = new MeshInstance3D
            {
                Name = chunk.Id, Mesh = surface.Commit(), MaterialOverride = material
            };
            AddChild(instance);
            var collisionBody = AddObstructionCollider(instance.Name, instance.Mesh!);
            var far = chunk.Id.StartsWith("far-", StringComparison.Ordinal);
            var center = new Vector2(chunk.Vertices.Average(v => v.X), chunk.Vertices.Average(v => v.Z));
            _chunks.Add((center, far, instance, collisionBody));
            if (yieldBetweenBatches is not null) await yieldBetweenBatches();
        }
        timer.Stop();
        BuildMilliseconds = timer.Elapsed.TotalMilliseconds;
        return _chunks.Count > 0;
    }

#if DEBUG
    public void LogNearbyChunkBounds(Godot.Vector3 rider, Godot.Vector3 camera)
    {
        foreach (var chunk in _chunks.Select(item => (Chunk: item, Distance: Math.Min(
                     new Godot.Vector3(item.Center.X, 0, item.Center.Y).DistanceTo(rider),
                     new Godot.Vector3(item.Center.X, 0, item.Center.Y).DistanceTo(camera))))
                 .Where(item => item.Distance <= 100).OrderBy(item => item.Distance).Take(12))
        {
            var mesh = chunk.Chunk.Mesh;
            var local = mesh.GetAabb();
            GD.Print($"[SceneryInspect] terrain mesh={mesh.Name} localBounds={local} " +
                $"transform={mesh.GlobalTransform} " +
                $"riderCameraDistance={chunk.Distance:F1}m");
        }
    }
#endif

    public void UpdateForRideDistance(double distance)
    {
        if (HoldVisibilityForVisualProbe) return;
        if (_routeLength <= 0 || _route is null) return;
        var rider = _route.GetPoseAtDistance(distance).Position;
        VisibleTerrainChunks = 0;
        VisibleNearTerrainChunks = VisibleFarTerrainChunks = 0;
        foreach (var chunk in _chunks)
        {
            var dx = chunk.Center.X - rider.X;
            var dz = chunk.Center.Y - rider.Z;
            var distanceSquared = dx * dx + dz * dz;
            var visibleRadius = chunk.Far ? _farTerrainVisibleRadiusMeters : NearTerrainVisibleRadiusMeters;
            var visible = distanceSquared <= visibleRadius * visibleRadius;
            chunk.Mesh.Visible = visible;
            if (chunk.CollisionBody is { } collisionBody)
                collisionBody.CollisionLayer = distanceSquared <= TerrainCollisionRadiusMeters * TerrainCollisionRadiusMeters
                    ? 1u << 1 : 0;
            if (visible) { VisibleTerrainChunks++; if (chunk.Far) VisibleFarTerrainChunks++; else VisibleNearTerrainChunks++; }
        }
    }

    private static Vector3 ToGodot(System.Numerics.Vector3 value) => new(value.X, value.Y, value.Z);

    private StaticBody3D AddObstructionCollider(string name, Mesh mesh)
    {
        var shape = mesh.CreateTrimeshShape();
        if (shape is null) throw new InvalidOperationException($"Terrain chunk '{name}' did not produce a collision mesh.");
        var body = new StaticBody3D
        {
            Name = $"{name}CameraCollision", CollisionLayer = 1u << 1, CollisionMask = 0
        };
        body.AddChild(new CollisionShape3D { Shape = shape });
        AddChild(body);
        return body;
    }
    private static float StableVariation(Vector3 position)
    {
        var hash = Math.Sin(position.X * 0.071 + position.Z * 0.113) * 43758.5453;
        return (float)(hash - Math.Floor(hash));
    }
}
