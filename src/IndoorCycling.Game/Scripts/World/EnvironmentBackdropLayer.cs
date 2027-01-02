using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

/// <summary>Low-detail, scenery-only LINZ relief used by data-classified environment pilots.</summary>
public partial class EnvironmentBackdropLayer : Node3D
{
    private VisualRoute? _route;
    private readonly List<MeshInstance3D> _meshes = [];
    private System.Numerics.Vector2[] _pilotRoutePoints = [];
    private double _pilotStartMeters;
    private double _pilotEndMeters;
    private double _midCoverageRadiusMeters;
    private double _farCoverageRadiusMeters;

    public string BiomeProfile { get; private set; } = "";
    public double PilotStartMeters => _pilotStartMeters;
    public double PilotEndMeters => _pilotEndMeters;
    public double MidCoverageRadiusMeters => _midCoverageRadiusMeters;
    public double FarCoverageRadiusMeters => _farCoverageRadiusMeters;
    public double LastDistanceToPilotMeters { get; private set; }
    public int TriangleCount { get; private set; }
    public int OverlapTrianglesRemoved { get; private set; }
    public double BuildMilliseconds { get; private set; }

    public bool Configure(VisualRoute route, string resourceName, string routeId,
        double localTerrainCoverageRadiusMeters = 0)
    {
        var data = RouteTerrainDataLoader.TryLoadEmbedded(typeof(RouteCatalog).Assembly, resourceName, routeId);
        if (data is null || (data.FarChunks.Length == 0 && data.MidChunks.Length == 0)
            || data.BiomeProfile is not ("woodland" or "dryland")
            || data.PilotSectionStartMeters is not { } start || data.PilotSectionEndMeters is not { } end)
            return false;
        var pilotRoutePoints = route.Samples
            .Where(sample => sample.DistanceMeters >= start - 12 && sample.DistanceMeters <= end + 12)
            .Select(sample => new System.Numerics.Vector2(sample.Position.X, sample.Position.Z))
            .ToArray();
        if (pilotRoutePoints.Length < 2) return false;

        var timer = Stopwatch.StartNew();
        var midCoverageRadius = data.MidChunks.Length > 0 && data.MidRadiusMeters > 0
            ? Math.Max(0, data.MidRadiusMeters + data.TransitionOverlapMeters * .5)
            : 0;
        var farCoverageRadius = data.FarChunks.Length > 0 ? Math.Max(0, data.FarRadiusMeters) : 0;
        // A sidecar may disable a tier when its finite mask cannot form a convincing horizon.
        // Avoid building a hidden mesh for a tier that has no supported visibility radius.
        if (midCoverageRadius <= 0 && farCoverageRadius <= 0) return false;

        TerrainMeshBuildResult? farBuild = null;
        Dictionary<string, RouteTerrainChunkData>? farChunks = null;
        Dictionary<string, float[]>? edgeFadeWeights = null;
        var farOverlapTrianglesRemoved = 0;
        if (farCoverageRadius > 0 && data.FarChunks.Length > 0)
        {
            farChunks = data.FarChunks.ToDictionary(chunk => chunk.Id, StringComparer.Ordinal);
            edgeFadeWeights = data.FarChunks.ToDictionary(chunk => chunk.Id,
                chunk => BuildEdgeFadeWeights(chunk), StringComparer.Ordinal);
            var farZones = data.FarChunks.Select(chunk => new TerrainZoneChunk(chunk,
                data.FarSpacingMeters, data.FarVerticalBiasMeters, ApplyRoadClearance: false)).ToArray();
            farBuild = TerrainMeshGeometry.Build(data, route.Samples, farZones);
            farBuild = ExcludeLocalTerrainOverlap(farBuild, data.FarChunks, data.FarSpacingMeters,
                route.Samples, localTerrainCoverageRadiusMeters, out farOverlapTrianglesRemoved);
        }
        TerrainMeshBuildResult? midBuild = null;
        Dictionary<string, RouteTerrainChunkData>? midChunks = null;
        Dictionary<string, float[]>? midEdgeFadeWeights = null;
        var midOverlapTrianglesRemoved = 0;
        if (midCoverageRadius > 0 && data.MidChunks.Length > 0)
        {
            midChunks = data.MidChunks.ToDictionary(chunk => chunk.Id, StringComparer.Ordinal);
            midEdgeFadeWeights = data.MidChunks.ToDictionary(chunk => chunk.Id,
                chunk => BuildEdgeFadeWeights(chunk), StringComparer.Ordinal);
            var midZones = data.MidChunks.Select(chunk => new TerrainZoneChunk(chunk,
                data.MidSpacingMeters, data.FarVerticalBiasMeters, ApplyRoadClearance: false)).ToArray();
            midBuild = TerrainMeshGeometry.Build(data, route.Samples, midZones);
            midBuild = ExcludeLocalTerrainOverlap(midBuild, data.MidChunks, data.MidSpacingMeters,
                route.Samples, localTerrainCoverageRadiusMeters, out midOverlapTrianglesRemoved);
        }
        OverlapTrianglesRemoved = farOverlapTrianglesRemoved + midOverlapTrianglesRemoved;
        var material = new StandardMaterial3D
        {
            // Prevent the per-vertex key and ambient fill from clipping the
            // low-resolution horizon palette toward cream.
            AlbedoColor = new Color(.86f, .87f, .88f),
            VertexColorUseAsAlbedo = true,
            Roughness = 1f,
            // The previous unshaded backdrop had a single flat colour on each
            // broad ridge and no directional depth. Per-vertex lighting keeps
            // kilometre-scale relief readable at a small Compatibility cost.
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var horizonFadeVertices = 0;
        // Fade the finite DEM rim toward the procedural sky's ground horizon,
        // not its bright sky horizon. Lighting the old pale blue tint as a
        // terrain vertex left a conspicuous white stripe at the backdrop edge.
        var horizonTint = data.BiomeProfile == "dryland"
            ? new Color(.46f, .47f, .42f) : new Color(.38f, .43f, .41f);
        var midRoot = new ArrayMesh();
        if (midBuild is not null && midChunks is not null && midEdgeFadeWeights is not null)
            AddTerrainBuild(midRoot, material, midBuild, midChunks, midEdgeFadeWeights,
                data.MidSpacingMeters, data, horizonTint, ref horizonFadeVertices);
        var farRoot = new ArrayMesh();
        if (farBuild is not null && farChunks is not null && edgeFadeWeights is not null)
            AddTerrainBuild(farRoot, material, farBuild, farChunks, edgeFadeWeights,
                data.FarSpacingMeters, data, horizonTint, ref horizonFadeVertices);
        if (midRoot.GetSurfaceCount() == 0 && farRoot.GetSurfaceCount() == 0) return false;

        _route = route;
        _pilotStartMeters = Math.Clamp(start, 0, route.LengthMeters);
        _pilotEndMeters = Math.Clamp(end, _pilotStartMeters, route.LengthMeters);
        _pilotRoutePoints = pilotRoutePoints;
        _midCoverageRadiusMeters = midCoverageRadius;
        _farCoverageRadiusMeters = farCoverageRadius;
        BiomeProfile = data.BiomeProfile;
        if (midRoot.GetSurfaceCount() > 0)
        {
            var midMesh = new MeshInstance3D
            {
                Name = "MidBackdrop",
                Mesh = midRoot,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled
            };
            _meshes.Add(midMesh);
            AddChild(midMesh);
        }
        if (farRoot.GetSurfaceCount() > 0)
        {
            var farMesh = new MeshInstance3D
            {
                Name = "FarBackdrop",
                Mesh = farRoot,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled
            };
            _meshes.Add(farMesh);
            AddChild(farMesh);
        }
        timer.Stop();
        BuildMilliseconds = timer.Elapsed.TotalMilliseconds;
        GD.Print($"[EnvironmentBackdrop] route={routeId} biome={BiomeProfile} " +
            $"pilotSection={_pilotStartMeters:F0}-{_pilotEndMeters:F0}m " +
            $"spatialCoverageMid={_midCoverageRadiusMeters:F0}m spatialCoverageFar={_farCoverageRadiusMeters:F0}m " +
            $"midChunks={data.MidChunks.Length} midSpacing={data.MidSpacingMeters:F0}m " +
            $"farChunks={data.FarChunks.Length} farSpacing={data.FarSpacingMeters:F0}m triangles={TriangleCount} " +
            $"overlapTrianglesRemoved={OverlapTrianglesRemoved} horizonFadeVertices={horizonFadeVertices} " +
            $"horizonFadeDistance=420m buildMs={BuildMilliseconds:F1}");
        return true;
    }

    private void AddTerrainBuild(ArrayMesh root, StandardMaterial3D material,
        TerrainMeshBuildResult build, IReadOnlyDictionary<string, RouteTerrainChunkData> sourceChunks,
        IReadOnlyDictionary<string, float[]> edgeFadeWeights, double spacing, RouteTerrainData data,
        Color horizonTint, ref int horizonFadeVertices)
    {
        foreach (var chunk in build.Chunks)
        {
            if (chunk.Indices.Length == 0) continue;
            var source = sourceChunks[chunk.Id];
            var fadeWeights = edgeFadeWeights[chunk.Id];
            var surface = new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            surface.SetMaterial(material);
            foreach (var index in chunk.Indices)
            {
                var vertex = new Vector3(chunk.Vertices[index].X, chunk.Vertices[index].Y,
                    chunk.Vertices[index].Z);
                var normal = new Vector3(chunk.Normals[index].X, chunk.Normals[index].Y,
                    chunk.Normals[index].Z).Normalized();
                if (normal.Y < 0) normal = -normal;
                surface.SetNormal(normal);
                var colour = WodraWorldStyle.BackdropTerrainFaceColor(data.BiomeProfile,
                    (float)(vertex.Y + data.RouteStartElevationMeters), normal.Y,
                    StableVariation(vertex.X, vertex.Z));
                var column = Math.Clamp((int)Math.Round((vertex.X - source.OriginX) / spacing),
                    0, source.Columns);
                var row = Math.Clamp((int)Math.Round((vertex.Z - source.OriginZ) / spacing),
                    0, source.Rows);
                var fade = fadeWeights[row * (source.Columns + 1) + column];
                if (fade < .999f)
                {
                    colour = horizonTint.Lerp(colour, fade);
                    horizonFadeVertices++;
                }
                surface.SetColor(WodraWorldStyle.CompatibilityVertexColor(colour));
                surface.AddVertex(vertex);
            }
            surface.Index();
            var mesh = surface.Commit();
            mesh.SurfaceSetMaterial(0, material);
            root.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, mesh.SurfaceGetArrays(0));
            TriangleCount += chunk.Indices.Length / 3;
        }
    }

    private static float[] BuildEdgeFadeWeights(RouteTerrainChunkData chunk)
    {
        const int fadeSteps = 7;
        var columns = chunk.Columns + 1;
        var rows = chunk.Rows + 1;
        var distances = Enumerable.Repeat(float.PositiveInfinity, columns * rows).ToArray();
        var pending = new PriorityQueue<int, float>();
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var index = row * columns + column;
            if (chunk.ElevationsMeters[index].HasValue && TouchesMappedCell(chunk, column, row)) continue;
            distances[index] = 0;
            pending.Enqueue(index, 0);
        }

        while (pending.TryDequeue(out var index, out var distance))
        {
            if (distance > distances[index] + 1e-4f || distance >= fadeSteps) continue;
            var row = index / columns;
            var column = index - row * columns;
            for (var rowStep = -1; rowStep <= 1; rowStep++)
            for (var columnStep = -1; columnStep <= 1; columnStep++)
            {
                if (rowStep == 0 && columnStep == 0) continue;
                var nextRow = row + rowStep;
                var nextColumn = column + columnStep;
                if (nextRow < 0 || nextRow >= rows || nextColumn < 0 || nextColumn >= columns) continue;
                var step = rowStep == 0 || columnStep == 0 ? 1f : 1.414214f;
                var nextDistance = distance + step;
                var nextIndex = nextRow * columns + nextColumn;
                if (nextDistance >= distances[nextIndex]) continue;
                distances[nextIndex] = nextDistance;
                pending.Enqueue(nextIndex, nextDistance);
            }
        }

        for (var index = 0; index < distances.Length; index++)
        {
            if (!float.IsFinite(distances[index]))
            {
                distances[index] = 1f;
                continue;
            }
            var t = Math.Clamp(distances[index] / fadeSteps, 0, 1);
            distances[index] = t * t * (3f - 2f * t);
        }
        return distances;
    }

    private static bool TouchesMappedCell(RouteTerrainChunkData chunk, int column, int row)
    {
        for (var rowOffset = -1; rowOffset <= 0; rowOffset++)
        for (var columnOffset = -1; columnOffset <= 0; columnOffset++)
        {
            var cellColumn = column + columnOffset;
            var cellRow = row + rowOffset;
            if (cellColumn < 0 || cellColumn >= chunk.Columns || cellRow < 0 || cellRow >= chunk.Rows) continue;
            if (chunk.CellMask[cellRow * chunk.Columns + cellColumn]) return true;
        }
        return false;
    }

    private static TerrainMeshBuildResult ExcludeLocalTerrainOverlap(TerrainMeshBuildResult build,
        IReadOnlyList<RouteTerrainChunkData> sourceChunks, double spacing,
        IReadOnlyList<VisualRouteSample> routeSamples,
        double localTerrainCoverageRadiusMeters, out int removedTriangles)
    {
        removedTriangles = 0;
        if (localTerrainCoverageRadiusMeters <= 0 || !(spacing > 0)) return build;

        // The coarse nationwide COG remains scenery-only. Keep it outside the
        // route-local DEM footprint so its lower-resolution surface cannot sit
        // above or cut through the higher-resolution riding terrain.
        // The pilot's mapped backdrop is intentionally coarser than the route
        // DEM. Trimming it at `local radius + half a cell` left a visible sky
        // slit between the 25 m route-terrain ring and the 60 m backdrop ring.
        // Keep a half-cell overlap so the broad terrain remains continuous;
        // the route DEM stays authoritative inside its collision radius.
        var cutoff = Math.Max(0, localTerrainCoverageRadiusMeters - spacing * 0.5);
        var distanceFields = sourceChunks.ToDictionary(chunk => chunk.Id,
            chunk => RouteDistanceField.Build(chunk, spacing, routeSamples));
        var keptChunks = new TerrainChunkMeshData[build.Chunks.Length];
        var keptTriangles = 0;
        for (var chunkIndex = 0; chunkIndex < build.Chunks.Length; chunkIndex++)
        {
            var source = build.Chunks[chunkIndex];
            var field = distanceFields[source.Id];
            var indices = new List<int>(source.Indices.Length);
            for (var i = 0; i + 2 < source.Indices.Length; i += 3)
            {
                var aIndex = source.Indices[i];
                var bIndex = source.Indices[i + 1];
                var cIndex = source.Indices[i + 2];
                var aDistance = field.Sample(source.Vertices[aIndex].X, source.Vertices[aIndex].Z);
                var bDistance = field.Sample(source.Vertices[bIndex].X, source.Vertices[bIndex].Z);
                var cDistance = field.Sample(source.Vertices[cIndex].X, source.Vertices[cIndex].Z);
                if (Math.Min(aDistance, Math.Min(bDistance, cDistance)) < cutoff)
                {
                    removedTriangles++;
                    continue;
                }
                indices.Add(aIndex);
                indices.Add(bIndex);
                indices.Add(cIndex);
            }
            keptTriangles += indices.Count / 3;
            keptChunks[chunkIndex] = new TerrainChunkMeshData(source.Id, source.Vertices, source.Normals,
                indices.ToArray());
        }
        return build with { Chunks = keptChunks, TriangleCount = keptTriangles };
    }

    private sealed class RouteDistanceField
    {
        private readonly RouteTerrainChunkData _chunk;
        private readonly double _spacing;
        private readonly float[] _distances;

        private RouteDistanceField(RouteTerrainChunkData chunk, double spacing, float[] distances)
        {
            _chunk = chunk;
            _spacing = spacing;
            _distances = distances;
        }

        public static RouteDistanceField Build(RouteTerrainChunkData chunk, double spacing,
            IReadOnlyList<VisualRouteSample> routeSamples)
        {
            var columns = chunk.Columns + 1;
            var rows = chunk.Rows + 1;
            var distances = Enumerable.Repeat(float.PositiveInfinity, columns * rows).ToArray();
            var queue = new PriorityQueue<int, float>();
            for (var segment = 0; segment < routeSamples.Count - 1; segment++)
            {
                var a = routeSamples[segment].Position;
                var b = routeSamples[segment + 1].Position;
                var dx = b.X - a.X;
                var dz = b.Z - a.Z;
                var length = Math.Sqrt(dx * dx + dz * dz);
                var steps = Math.Max(1, (int)Math.Ceiling(length / (spacing * 0.5)));
                for (var step = 0; step <= steps; step++)
                {
                    var t = step / (double)steps;
                    var x = a.X + dx * t;
                    var z = a.Z + dz * t;
                    var column = Math.Clamp((int)Math.Round((x - chunk.OriginX) / spacing), 0, chunk.Columns);
                    var row = Math.Clamp((int)Math.Round((z - chunk.OriginZ) / spacing), 0, chunk.Rows);
                    var centerX = chunk.OriginX + column * spacing;
                    var centerZ = chunk.OriginZ + row * spacing;
                    var deltaX = x - centerX;
                    var deltaZ = z - centerZ;
                    var seedDistance = (float)Math.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
                    var index = row * columns + column;
                    if (seedDistance >= distances[index]) continue;
                    distances[index] = seedDistance;
                    queue.Enqueue(index, seedDistance);
                }
            }

            var diagonal = (float)(spacing * Math.Sqrt(2));
            while (queue.TryDequeue(out var index, out var distance))
            {
                if (distance > distances[index] + 1e-4f) continue;
                var row = index / columns;
                var column = index - row * columns;
                for (var rowOffset = -1; rowOffset <= 1; rowOffset++)
                for (var columnOffset = -1; columnOffset <= 1; columnOffset++)
                {
                    if (rowOffset == 0 && columnOffset == 0) continue;
                    var nextRow = row + rowOffset;
                    var nextColumn = column + columnOffset;
                    if (nextRow < 0 || nextRow >= rows || nextColumn < 0 || nextColumn >= columns) continue;
                    var stepDistance = rowOffset == 0 || columnOffset == 0 ? (float)spacing : diagonal;
                    var nextDistance = distance + stepDistance;
                    var nextIndex = nextRow * columns + nextColumn;
                    if (nextDistance >= distances[nextIndex]) continue;
                    distances[nextIndex] = nextDistance;
                    queue.Enqueue(nextIndex, nextDistance);
                }
            }
            return new RouteDistanceField(chunk, spacing, distances);
        }

        public float Sample(double x, double z)
        {
            var column = Math.Clamp((int)Math.Round((x - _chunk.OriginX) / _spacing), 0, _chunk.Columns);
            var row = Math.Clamp((int)Math.Round((z - _chunk.OriginZ) / _spacing), 0, _chunk.Rows);
            return _distances[row * (_chunk.Columns + 1) + column];
        }
    }

    public void UpdateForRideDistance(double distanceMeters)
    {
        if (_meshes.Count == 0 || _route is null) return;
        var distance = _route.LengthMeters > 0
            ? ((_route.IsPointToPoint || distanceMeters < _route.LengthMeters)
                ? Math.Clamp(distanceMeters, 0, _route.LengthMeters)
                : distanceMeters % _route.LengthMeters)
            : 0;
        var routePosition = _route.GetPoseAtDistance(distance).Position;
        var distanceToPilot = DistanceToPilotSection(routePosition.X, routePosition.Z);
        LastDistanceToPilotMeters = distanceToPilot;
        foreach (var mesh in _meshes)
        {
            var isMidTier = mesh.Name == "MidBackdrop";
            var coverageRadius = isMidTier ? _midCoverageRadiusMeters : _farCoverageRadiusMeters;
            mesh.Visible = coverageRadius > 0 && distanceToPilot <= coverageRadius;
        }
    }

    private double DistanceToPilotSection(float x, float z)
    {
        var point = new System.Numerics.Vector2(x, z);
        var minimumSquared = double.PositiveInfinity;
        for (var i = 1; i < _pilotRoutePoints.Length; i++)
        {
            var a = _pilotRoutePoints[i - 1];
            var b = _pilotRoutePoints[i];
            var segment = b - a;
            var lengthSquared = segment.LengthSquared();
            var amount = lengthSquared > 1e-8f
                ? Math.Clamp(System.Numerics.Vector2.Dot(point - a, segment) / lengthSquared, 0, 1)
                : 0;
            var nearest = a + segment * (float)amount;
            minimumSquared = Math.Min(minimumSquared, System.Numerics.Vector2.DistanceSquared(point, nearest));
        }
        return double.IsFinite(minimumSquared) ? Math.Sqrt(minimumSquared) : double.PositiveInfinity;
    }

    private static float StableVariation(float x, float z)
    {
        var hash = Math.Sin(x * .071 + z * .113) * 43758.5453;
        return (float)(hash - Math.Floor(hash));
    }
}
