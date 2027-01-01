using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Godot;

public sealed record VegetationTreePlacement(
    string Kind,
    Vector3 Position,
    float HeightMeters,
    float CanopyRadiusMeters,
    double RouteDistanceMeters,
    ulong Seed,
    ulong ClusterSeed,
    bool GeneratedFromArea);

public sealed record VegetationAreaTreeGenerationResult(
    IReadOnlyList<VegetationTreePlacement> Trees,
    int ClusterCount);

/// <summary>Fills mapped canopy polygons with deterministic, terrain-aligned groups of reusable trees.</summary>
public static class VegetationAreaTreeGenerator
{
    private const double MaximumRouteDistanceMeters = 120;

    public static VegetationAreaTreeGenerationResult Generate(VisualRoute visualRoute,
        RouteDefinition route, IReadOnlyList<RouteVegetationAreaData> areas,
        IReadOnlyList<Vector3> occupiedTreePositions, RoadCorridorGeometry? corridor,
        VegetationTerrainSampler terrain, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var generated = new List<VegetationTreePlacement>();
        if (areas.Count == 0) return new(generated, 0);
        var occupied = new List<Vector3>(occupiedTreePositions);
        var routeIndex = new BackgroundStreetGeometry.RouteSegmentSpatialIndex(visualRoute.Samples);
        var originElevation = route.Points?.FirstOrDefault()?.ElevationMeters ?? 0;
        var clustersBuiltTotal = 0;

        foreach (var area in areas.OrderBy(item => item.NearestRouteDistanceMeters).ThenBy(item => item.OsmId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (area.Polygon.Length < 4 || area.BaseElevationMeters is null) continue;
            var plan = VegetationEnvironmentClassifier.Plan(area, route);
            if (plan.ClusterCount == 0) continue;
            var seed = StableSeed(route.Id, area.OsmType, area.OsmId, area.Category);
            var random = new Random(unchecked((int)(seed ^ (seed >> 32))));
            var clustersBuilt = 0;
            var centerAttempts = Math.Max(240, plan.ClusterCount * 140);

            for (var attempt = 0; attempt < centerAttempts && clustersBuilt < plan.ClusterCount; attempt++)
            {
                if ((attempt & 31) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (!TrySampleInside(area.Polygon, random, out var centerLongitude, out var centerLatitude)) continue;
                var centerWorld = ToGodot(visualRoute.GetPositionForCoordinate(centerLatitude, centerLongitude,
                    area.BaseElevationMeters ?? originElevation));
                var centerNearest = routeIndex.Nearest(ToNumerics(centerWorld));
                if (centerNearest.DistanceSquared > MaximumRouteDistanceMeters * MaximumRouteDistanceMeters) continue;
                var clusterSeed = seed ^ ((ulong)(uint)attempt * 0xD6E8FEB86659FD93UL);

                var radius = Range(random, plan.MinimumClusterRadiusMeters, plan.MaximumClusterRadiusMeters);
                var desiredTrees = random.Next(plan.MinimumTreesPerCluster, plan.MaximumTreesPerCluster + 1);
                var treesPlaced = 0;
                for (var treeAttempt = 0; treeAttempt < desiredTrees * 8 && treesPlaced < desiredTrees; treeAttempt++)
                {
                    var angle = random.NextDouble() * Math.PI * 2;
                    var distance = Math.Sqrt(random.NextDouble()) * radius;
                    var latitude = centerLatitude + Math.Sin(angle) * distance / 111_320d;
                    var longitudeScale = Math.Max(.2, Math.Cos(centerLatitude * Math.PI / 180));
                    var longitude = centerLongitude + Math.Cos(angle) * distance / (111_320d * longitudeScale);
                    if (!Inside(longitude, latitude, area.Polygon)) continue;

                    var sourcePosition = ToGodot(visualRoute.GetPositionForCoordinate(latitude, longitude,
                        area.BaseElevationMeters ?? originElevation));
                    var nearest = routeIndex.Nearest(ToNumerics(sourcePosition));
                    if (nearest.DistanceSquared > MaximumRouteDistanceMeters * MaximumRouteDistanceMeters) continue;
                    if (!terrain.TrySample(sourcePosition, out var ground, out var normal)
                        || !VegetationTerrainSampler.IsWithinSlope(normal, plan.MaximumTreeSlopeDegrees)) continue;

                    var kind = plan.Cover == VegetationCoverType.Woodland && random.NextDouble() < .24
                        ? "conifer" : "broadleaf";
                    var height = (float)(kind == "conifer" ? Range(random, 7, 13) : Range(random, 4.5, 11));
                    var canopyRadius = (float)(kind == "conifer"
                        ? Math.Min(Range(random, 1.55, 3.0), height * .27)
                        : Math.Min(Range(random, 2.0, 3.8), height * .40));
                    if (!ClearOfRideable(corridor, ground, canopyRadius)) continue;
                    var minimumSpacing = plan.Cover == VegetationCoverType.Woodland ? 3.4 : 5.2;
                    if (occupied.Any(existing => existing.DistanceSquaredTo(ground) < minimumSpacing * minimumSpacing)) continue;
                    var instanceSeed = clusterSeed ^ ((ulong)(uint)(treeAttempt * 977 + treesPlaced) * 0x9E3779B97F4A7C15UL);
                    generated.Add(new VegetationTreePlacement(kind, ground, height, canopyRadius,
                        nearest.DistanceMeters, instanceSeed, clusterSeed, true));
                    occupied.Add(ground);
                    treesPlaced++;
                }
                if (treesPlaced > 0)
                {
                    clustersBuilt++;
                    clustersBuiltTotal++;
                }
            }
        }
        return new VegetationAreaTreeGenerationResult(generated, clustersBuiltTotal);
    }

    public static ulong StableSeed(string routeId, string osmType, long osmId, string category)
    {
        const ulong offset = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var hash = offset;
        foreach (var character in $"{routeId}|{osmType}|{osmId}|{category}")
        {
            hash ^= character;
            hash *= prime;
        }
        return hash;
    }

    /// <summary>
    /// Derives a stable seed for one sample of a mapped feature. OSM ways such
    /// as shelterbelts contain many placements with the same feature ID, so
    /// including the quantized route-space position prevents every sample from
    /// receiving the same species and scatter offset.
    /// </summary>
    public static ulong StableSampleSeed(string routeId, string source, long osmId,
        string category, Vector3 position)
    {
        // Half-metre quantization avoids tiny conversion noise while preserving
        // distinct positions for adjacent tree samples. Elevation is omitted so
        // terrain resampling cannot reshuffle a mapped feature's appearance.
        var xHalfMeters = (long)Math.Round(position.X * 2d, MidpointRounding.AwayFromZero);
        var zHalfMeters = (long)Math.Round(position.Z * 2d, MidpointRounding.AwayFromZero);
        return StableSeed(routeId, source, osmId, $"{category}|x2:{xHalfMeters}|z2:{zHalfMeters}");
    }

    private static bool ClearOfRideable(RoadCorridorGeometry? corridor, Vector3 center, float radius)
    {
        if (corridor is null) return true;
        var points = new[]
        {
            new System.Numerics.Vector2(center.X - radius, center.Z - radius),
            new System.Numerics.Vector2(center.X - radius, center.Z + radius),
            new System.Numerics.Vector2(center.X + radius, center.Z + radius),
            new System.Numerics.Vector2(center.X + radius, center.Z - radius)
        };
        var clearance = corridor.MeasurePolygon(points);
        return !clearance.Intersects && clearance.ClearanceMeters >= RoadCorridorGeometry.RoadsideClearanceMeters;
    }

    private static bool TrySampleInside(double[][] polygon, Random random, out double longitude, out double latitude)
    {
        longitude = latitude = 0;
        if (polygon.Length < 4) return false;
        var minLongitude = polygon.Min(point => point[0]);
        var maxLongitude = polygon.Max(point => point[0]);
        var minLatitude = polygon.Min(point => point[1]);
        var maxLatitude = polygon.Max(point => point[1]);
        if (maxLongitude <= minLongitude || maxLatitude <= minLatitude) return false;
        for (var attempt = 0; attempt < 72; attempt++)
        {
            var candidateLongitude = minLongitude + random.NextDouble() * (maxLongitude - minLongitude);
            var candidateLatitude = minLatitude + random.NextDouble() * (maxLatitude - minLatitude);
            if (!Inside(candidateLongitude, candidateLatitude, polygon)) continue;
            longitude = candidateLongitude;
            latitude = candidateLatitude;
            return true;
        }
        return false;
    }

    private static bool Inside(double longitude, double latitude, double[][] polygon)
    {
        var inside = false;
        for (var index = 0; index < polygon.Length; index++)
        {
            var previous = (index + polygon.Length - 1) % polygon.Length;
            var a = polygon[index];
            var b = polygon[previous];
            if ((a[1] > latitude) != (b[1] > latitude)
                && longitude < (b[0] - a[0]) * (latitude - a[1]) / (b[1] - a[1]) + a[0])
                inside = !inside;
        }
        return inside;
    }

    private static double Range(Random random, double minimum, double maximum) =>
        minimum + random.NextDouble() * (maximum - minimum);

    private static Vector3 ToGodot(System.Numerics.Vector3 value) => new(value.X, value.Y, value.Z);
    private static System.Numerics.Vector3 ToNumerics(Vector3 value) => new(value.X, value.Y, value.Z);
}
