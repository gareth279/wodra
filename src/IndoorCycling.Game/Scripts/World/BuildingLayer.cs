using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Static, batched OSM footprint extrusions in the canonical route-local world frame.</summary>
public partial class BuildingLayer : Node3D
{
    private const double ChunkLengthMeters = 350;
    private const double VisibleDistanceMeters = 950;
    private sealed record Chunk(int Index, double CenterDistanceMeters, MeshInstance3D Instance,
        StaticBody3D CollisionBody);
    private readonly List<Chunk> _chunks = [];
    private double _routeLengthMeters;

    public int BuildingsLoaded { get; private set; }
    public int BuildingsSuppressedForRideCorridor { get; private set; }
    public int BuildingsIntersectingBackgroundStreetSurface { get; private set; }
    public int BuildingsSuppressedForAuthoredScene { get; private set; }
    public int ChunkCount => _chunks.Count;
    public int MeshInstanceCount => _chunks.Count;
    public int VisibleChunkCount => _chunks.Count(item => item.Instance.Visible);
    public int TriangleCount { get; private set; }
    public int FacadeTriangleCount { get; private set; }
    public int RoofTriangleCount { get; private set; }
    public int WindowTriangleCount { get; private set; }
    public int SurfaceCount { get; private set; }
    public int SharedMaterialCount { get; private set; }
    public int DetailedBuildingCount { get; private set; }
    public int RoofedBuildingCount { get; private set; }
    public int FlatRoofCount { get; private set; }
    public int GabledRoofCount { get; private set; }
    public int HippedRoofCount { get; private set; }
    public int FlatRoofFallbackCount { get; private set; }
    public int FootprintVertexCount { get; private set; }
    public double BuildMilliseconds { get; private set; }

    public void Configure(VisualRoute visualRoute, RouteDefinition route, IReadOnlyList<RouteBuildingData> buildings,
        IReadOnlyList<RouteSceneBuildingStyle>? authoredStyles = null, RoadCorridorGeometry? sharedCorridor = null)
        => ConfigureAsync(visualRoute, route, buildings, authoredStyles, sharedCorridor).GetAwaiter().GetResult();

    public async Task ConfigureAsync(VisualRoute visualRoute, RouteDefinition route, IReadOnlyList<RouteBuildingData> buildings,
        IReadOnlyList<RouteSceneBuildingStyle>? authoredStyles = null, RoadCorridorGeometry? sharedCorridor = null,
        Func<Task>? yieldBetweenBatches = null)
    {
        if (_chunks.Count > 0 || BuildingsLoaded > 0) throw new InvalidOperationException("Building layer is already configured.");
        var timer = Stopwatch.StartNew();
        _routeLengthMeters = route.DistanceMeters;
        var riderMargin = (float)IndoorCycling.Core.Simulation.SteeringLateralController.RiderMarginMeters;
        var corridor = sharedCorridor ?? new RoadCorridorGeometry(visualRoute, ProceduralRoad.WidthMeters,
            route.Capabilities.MaximumLateralOffsetMeters ?? ProceduralRoad.WidthMeters / 2 - riderMargin,
            riderMargin);
        var facadeMaterial = SharedMaterial("Facade");
        var roofMaterial = SharedMaterial("Roof");
        var windowMaterial = SharedMaterial("Window");
        var doorMaterial = SharedMaterial("Door");
        var garageMaterial = SharedMaterial("Garage");
        var styles = (authoredStyles ?? []).ToDictionary(item => item.OsmId);
        SharedMaterialCount = 5;
        var groups = buildings.GroupBy(item => Math.Clamp((int)(item.NearestRouteDistanceMeters / ChunkLengthMeters),
            0, Math.Max(0, (int)Math.Ceiling(_routeLengthMeters / ChunkLengthMeters) - 1))).OrderBy(group => group.Key);
        var processedBuildings = 0;
        foreach (var group in groups)
        {
            var start = group.Key * ChunkLengthMeters;
            var centerDistance = Math.Min(_routeLengthMeters - .01, start + ChunkLengthMeters / 2);
            var origin = ProceduralRoad.ToGodot(visualRoute.GetPoseAtDistance(centerDistance).Position);
            var facadeVertices = new List<(System.Numerics.Vector3 Vertex, Color Colour)>();
            var roofVertices = new List<(System.Numerics.Vector3 Vertex, Color Colour)>();
            var windowVertices = new List<(System.Numerics.Vector3 Vertex, Color Colour)>();
            var doorVertices = new List<(System.Numerics.Vector3 Vertex, Color Colour)>();
            var garageVertices = new List<(System.Numerics.Vector3 Vertex, Color Colour)>();
            var buildingCount = 0;
            foreach (var building in group)
            {
                if (yieldBetweenBatches is not null && ++processedBuildings % 16 == 0)
                    await yieldBetweenBatches();
                styles.TryGetValue(building.OsmId, out var authoredStyle);
                if (authoredStyle?.HideFromRenderer == true)
                {
                    BuildingsSuppressedForAuthoredScene++;
                    continue;
                }
                if (building.BaseElevationMeters is not { } elevation || building.Footprint.Count < 4) continue;
                var worldRing = building.Footprint.Select((point, index) =>
                {
                    var groundElevation = building.FootprintElevationMeters.Count == building.Footprint.Count
                        ? building.FootprintElevationMeters[index] ?? elevation : elevation;
                    var local = visualRoute.GetPositionForCoordinate(point.Latitude, point.Longitude, groundElevation);
                    var world = ProceduralRoad.ToGodot(local);
                    return new System.Numerics.Vector3(world.X, world.Y, world.Z);
                }).ToArray();
                var ring = worldRing.Select(point => new System.Numerics.Vector3(
                    point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z)).ToArray();
                var tags = building.SourceTags ?? new Dictionary<string, string>();
                var category = authoredStyle?.BuildingType ?? (building.VisualCategory == "generic"
                    ? BuildingVisualStyle.Classify(tags) : building.VisualCategory);
                var variant = building.MaterialVariant is >= 0 and < 10
                    ? building.MaterialVariant : BuildingVisualStyle.MaterialVariant(building.OsmId, category);
                var facadeColour = ToGodotColour(BuildingVisualStyle.FacadeColor(variant,
                    authoredStyle?.FacadeColour ?? tags.GetValueOrDefault("building:colour"), tags.GetValueOrDefault("building:material")));
                var roofColour = ToGodotColour(BuildingVisualStyle.RoofColor(variant,
                    authoredStyle?.RoofColour ?? tags.GetValueOrDefault("roof:colour"), tags.GetValueOrDefault("roof:material")));
                var rawRoofShape = authoredStyle?.RoofShape ?? tags.GetValueOrDefault("roof:shape");
                var footprintArea = FootprintArea(ring);
                var mappedOrInferredHeight = authoredStyle?.VisualHeightMeters is > 2 and <= 30
                    ? (float)authoredStyle.VisualHeightMeters.Value
                    : string.Equals(building.HeightSource, "Fallback", StringComparison.OrdinalIgnoreCase)
                        ? BuildingVisualStyle.ResolveFallbackVisualHeight(building.OsmId, category, footprintArea, (float)building.HeightMeters)
                        : (float)building.HeightMeters;
                var routeElevation = route.GetSampleAt(building.NearestRouteDistanceMeters).ElevationMeters;
                var footprintBases = building.FootprintElevationMeters.Count == building.Footprint.Count
                    ? building.FootprintElevationMeters.Where(value => value.HasValue).Select(value => value!.Value).ToArray()
                    : [];
                var minimumBase = footprintBases.Length > 0 ? footprintBases.Min() : elevation;
                var maximumBase = footprintBases.Length > 0 ? footprintBases.Max() : elevation;
                var footprintPolygon = worldRing.Select(point =>
                    new System.Numerics.Vector2(point.X, point.Z)).ToArray();
                var footprintClearance = corridor.MeasureRoutePolygon(footprintPolygon);
                var backgroundClearance = corridor.MeasureBackgroundPolygon(footprintPolygon);
                if (backgroundClearance.Intersects)
                {
                    BuildingsIntersectingBackgroundStreetSurface++;
                    GD.Print($"[RoadCorridor] building overlaps background street osm={building.OsmId} " +
                        $"streetOsm={backgroundClearance.SourceOsmId} route={route.Id} " +
                        $"clearance={backgroundClearance.ClearanceMeters:F2}m (retained)");
                }
                // Buildings may stand close to a kerb; suppress only an actual footprint overlap.
                // The shared roadside gap applies to smaller objects that can plausibly be shifted.
                var horizontalIntersection = footprintClearance.Intersects;
                if (horizontalIntersection && routeElevation is { } roadElevation
                    && BuildingCorridorPolicy.IntersectsRideCorridor(0,
                        corridor.ProtectedHalfWidthMeters * 2,
                        roadElevation, minimumBase, maximumBase, mappedOrInferredHeight))
                {
                    BuildingsSuppressedForRideCorridor++;
                    GD.Print($"[RoadCorridor] building suppressed osm={building.OsmId} route={route.Id} " +
                        $"chainage={building.NearestRouteDistanceMeters:F1} clearance={footprintClearance.ClearanceMeters:F2}m");
                    continue;
                }
                var shape = BuildingVisualStyle.ResolveRoofShape(building.OsmId, rawRoofShape, category,
                    building.HeightSource, footprintArea, Math.Min(ring.Max(point => point.X) - ring.Min(point => point.X),
                        ring.Max(point => point.Z) - ring.Min(point => point.Z)));
                var footprintWidth = Math.Min(ring.Max(point => point.X) - ring.Min(point => point.X),
                    ring.Max(point => point.Z) - ring.Min(point => point.Z));
                var roofHeight = BuildingVisualStyle.ResolveRoofHeight(mappedOrInferredHeight, footprintWidth,
                    tags.GetValueOrDefault("roof:height"), tags.GetValueOrDefault("roof:levels"));
                var storeys = BuildingVisualStyle.ResolveStoreys(tags.GetValueOrDefault("building:levels"), mappedOrInferredHeight);
                BuildingMeshGeometry.StyledMesh geometry;
                try { geometry = BuildingMeshGeometry.BuildStyled(ring, mappedOrInferredHeight,
                    shape, roofHeight, storeys, BuildingVisualStyle.ShouldAddFacadeDetail(building.DistanceFromRouteMeters),
                    facadePattern: BuildingVisualStyle.FacadePattern(building.OsmId),
                    addEntryDoor: category == "residential" && BuildingVisualStyle.ShouldAddFacadeDetail(building.DistanceFromRouteMeters),
                    addGarageDoor: string.Equals(tags.GetValueOrDefault("building"), "garage", StringComparison.OrdinalIgnoreCase),
                    addWeatherboardCourses: category == "residential" && building.DistanceFromRouteMeters <= 160,
                    addWindowFrames: category != "industrial/service" && BuildingVisualStyle.ShouldAddFacadeDetail(building.DistanceFromRouteMeters),
                    addFacadePiers: (category is "commercial/retail" or "office" or "civic/public" or "university/education")
                        && building.DistanceFromRouteMeters <= 160); }
                catch (ArgumentException) { continue; }
                Add(facadeVertices, geometry.Facade, facadeColour);
                Add(facadeVertices, geometry.WeatherboardCourses, facadeColour.Darkened(.12f));
                Add(facadeVertices, geometry.FacadeBands, facadeColour.Darkened(.15f));
                Add(facadeVertices, geometry.FacadePiers, facadeColour.Darkened(.10f));
                Add(facadeVertices, geometry.WindowFrames, facadeColour.Lightened(.25f));
                Add(roofVertices, geometry.Roof, roofColour);
                // Keep glazing visually dark, but lift it above black so shaded
                // facades retain a little readable blue-grey surface response.
                Add(windowVertices, geometry.Windows, new Color(.25f,.35f,.40f));
                Add(doorVertices, geometry.Doors, new Color(.25f,.17f,.12f));
                Add(garageVertices, geometry.GarageDoors, new Color(.31f,.34f,.34f));
                FacadeTriangleCount += geometry.FacadeTriangleCount;
                RoofTriangleCount += geometry.RoofTriangleCount;
                WindowTriangleCount += geometry.WindowTriangleCount;
                TriangleCount += geometry.FacadeTriangleCount + geometry.RoofTriangleCount + geometry.WindowTriangleCount
                    + geometry.FacadeBands.Length / 3 + geometry.WindowFrames.Length / 3
                    + geometry.FacadePiers.Length / 3 + geometry.WeatherboardCourses.Length / 3
                    + geometry.Doors.Length / 3 + geometry.GarageDoors.Length / 3;
                if (geometry.WindowCount > 0) DetailedBuildingCount++;
                if (geometry.RoofTriangleCount > 0) RoofedBuildingCount++;
                if (geometry.EffectiveRoofShape == "gabled") GabledRoofCount++;
                else if (geometry.EffectiveRoofShape == "hipped") HippedRoofCount++;
                else
                {
                    FlatRoofCount++;
                    if (!string.IsNullOrWhiteSpace(rawRoofShape)
                        && !rawRoofShape.Equals("flat", StringComparison.OrdinalIgnoreCase)) FlatRoofFallbackCount++;
                }
                FootprintVertexCount += building.Footprint.Count;
                buildingCount++;
            }
            if (buildingCount == 0) continue;
            var mesh = new ArrayMesh();
            AddSurface(mesh, facadeVertices, facadeMaterial);
            AddSurface(mesh, roofVertices, roofMaterial);
            AddSurface(mesh, windowVertices, windowMaterial);
            AddSurface(mesh, doorVertices, doorMaterial);
            AddSurface(mesh, garageVertices, garageMaterial);
            SurfaceCount += mesh.GetSurfaceCount();
            var instance = new MeshInstance3D
            {
                Name = $"BuildingsChunk{group.Key:D2}", Position = origin, Mesh = mesh,
            };
            AddChild(instance);
            var collisionBody = AddObstructionCollider(instance.Name, mesh, origin);
            _chunks.Add(new Chunk(group.Key, centerDistance, instance, collisionBody));
            BuildingsLoaded += buildingCount;
            if (yieldBetweenBatches is not null) await yieldBetweenBatches();
        }
        timer.Stop(); BuildMilliseconds = timer.Elapsed.TotalMilliseconds;
        GD.Print($"Buildings visual: loaded={BuildingsLoaded} corridorSuppressed={BuildingsSuppressedForRideCorridor} " +
            $"authoredSceneSuppressed={BuildingsSuppressedForAuthoredScene} detailed={DetailedBuildingCount} " +
            $"pitchedRoofs={RoofedBuildingCount} triangles={TriangleCount} " +
            $"facade={FacadeTriangleCount} roof={RoofTriangleCount} windows={WindowTriangleCount} " +
            $"chunks={ChunkCount} meshInstances={MeshInstanceCount} surfaces={SurfaceCount} " +
            $"sharedMaterials={SharedMaterialCount} buildMs={BuildMilliseconds:F1}");
    }

    public void UpdateForRideDistance(double distanceMeters)
    {
        if (_routeLengthMeters <= 0) return;
        var wrapped = ((_routeLengthMeters + distanceMeters % _routeLengthMeters) % _routeLengthMeters);
        foreach (var chunk in _chunks)
        {
            var difference = Math.Abs(chunk.CenterDistanceMeters - wrapped);
            var along = Math.Min(difference, _routeLengthMeters - difference);
            var visible = along <= VisibleDistanceMeters;
            chunk.Instance.Visible = visible;
            chunk.CollisionBody.CollisionLayer = visible ? 1u << 1 : 0;
        }
    }

#if DEBUG
    public string DebugChunkBounds(int index)
    {
        var chunk = _chunks.FirstOrDefault(item => item.Index == index);
        if (chunk is null) return "meshBounds=unavailable";
        var local = chunk.Instance.GetAabb();
        return $"mesh={chunk.Instance.Name} localBounds={local} " +
            $"transform={chunk.Instance.GlobalTransform}";
    }
#endif

    private static StandardMaterial3D SharedMaterial(string name) => new()
    {
        ResourceName = name, AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 0.92f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private StaticBody3D AddObstructionCollider(string name, Mesh mesh, Vector3 position)
    {
        var shape = mesh.CreateTrimeshShape();
        if (shape is null) throw new InvalidOperationException($"Building chunk '{name}' did not produce a collision mesh.");
        var body = new StaticBody3D
        {
            Name = $"{name}CameraCollision", Position = position,
            CollisionLayer = 1u << 1, CollisionMask = 0
        };
        body.AddChild(new CollisionShape3D { Shape = shape });
        AddChild(body);
        return body;
    }

    private static Color ToGodotColour(BuildingRgb colour) => new(colour.R, colour.G, colour.B);

    private static float FootprintArea(IReadOnlyList<System.Numerics.Vector3> closedRing)
    {
        double twiceArea = 0;
        for (var index = 0; index < closedRing.Count - 1; index++)
        {
            var current = closedRing[index]; var next = closedRing[index + 1];
            twiceArea += current.X * next.Z - next.X * current.Z;
        }
        return (float)(Math.Abs(twiceArea) * .5);
    }

    private static void Add(List<(System.Numerics.Vector3 Vertex, Color Colour)> target,
        IReadOnlyList<System.Numerics.Vector3> vertices, Color colour)
    {
        foreach (var vertex in vertices) target.Add((vertex, colour));
    }

    private static void AddSurface(ArrayMesh mesh, IReadOnlyList<(System.Numerics.Vector3 Vertex, Color Colour)> vertices,
        StandardMaterial3D material)
    {
        if (vertices.Count == 0) return;
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        surface.SetMaterial(material);
        foreach (var (vertex, colour) in vertices)
        {
            surface.SetColor(WodraWorldStyle.CompatibilityVertexColor(colour));
            surface.AddVertex(new Vector3(vertex.X, vertex.Y, vertex.Z));
        }
        surface.GenerateNormals();
        surface.Commit(mesh);
    }
}
