using System;

/// <summary>Shared land-cover rules for route vegetation; route names never select rendering behavior.</summary>
public enum VegetationCoverType
{
    Woodland,
    Parkland,
    Garden,
    Meadow,
    ManagedGrass,
    ConservativeScrub,
    None
}

public readonly record struct VegetationAreaPlan(
    VegetationCoverType Cover,
    int ClusterCount,
    int MinimumTreesPerCluster,
    int MaximumTreesPerCluster,
    float MinimumClusterRadiusMeters,
    float MaximumClusterRadiusMeters,
    float MaximumTreeSlopeDegrees,
    string UnderstoryKind);

public static class VegetationEnvironmentClassifier
{
    public static VegetationCoverType ClassifyArea(string? category) => category?.Trim().ToLowerInvariant() switch
    {
        "wood" or "forest" => VegetationCoverType.Woodland,
        "park" or "nature-reserve" => VegetationCoverType.Parkland,
        "garden" => VegetationCoverType.Garden,
        "grass" or "grassland" or "meadow" => VegetationCoverType.Meadow,
        "recreation" => VegetationCoverType.ManagedGrass,
        _ => VegetationCoverType.None
    };

    public static VegetationCoverType ConservativeRouteDefault(RouteDefinition route) => route.Environment switch
    {
        RouteEnvironment.Road => VegetationCoverType.ManagedGrass,
        RouteEnvironment.Trail when route.Discipline == RouteDiscipline.Gravel => VegetationCoverType.Meadow,
        RouteEnvironment.MountainBike => VegetationCoverType.ConservativeScrub,
        _ => VegetationCoverType.None
    };

    public static VegetationAreaPlan Plan(RouteVegetationAreaData area, RouteDefinition route)
    {
        var cover = ClassifyArea(area.Category);
        var squareMeters = Math.Max(0, area.AreaSquareMeters);
        var terrainFactor = area.ElevationVariationMeters > 16 ? .72 : 1;
        return cover switch
        {
            VegetationCoverType.Woodland => new(cover,
                ClusterCountByArea(squareMeters, 1800, 1, 64, terrainFactor), 7, 13, 9f, 18f, 52f, "fern"),
            VegetationCoverType.Parkland => new(cover,
                ClusterCount(squareMeters, 2500, 1, 9, terrainFactor), 2, 4, 4f, 10f, 38f, "shrub"),
            VegetationCoverType.Garden => new(cover,
                ClusterCount(squareMeters, 1400, 1, 5, terrainFactor), 1, 3, 2.5f, 6f, 32f, "shrub"),
            VegetationCoverType.Meadow => new(cover, 0, 0, 0, 0, 0, 55f, "tussock"),
            VegetationCoverType.ManagedGrass => new(cover, 0, 0, 0, 0, 0, 55f, "dry-grass"),
            _ => new(ConservativeRouteDefault(route), 0, 0, 0, 0, 0, 55f,
                ConservativeRouteDefault(route) == VegetationCoverType.ConservativeScrub ? "fern" : "tussock")
        };
    }

    public static string UnderstoryFor(string? category, RouteDefinition route) => ClassifyArea(category) switch
    {
        VegetationCoverType.Woodland => "fern",
        VegetationCoverType.Parkland or VegetationCoverType.Garden => "shrub",
        VegetationCoverType.Meadow => "tussock",
        VegetationCoverType.ManagedGrass => "dry-grass",
        _ => ConservativeRouteDefault(route) switch
        {
            VegetationCoverType.ConservativeScrub => "fern",
            VegetationCoverType.Meadow => "tussock",
            VegetationCoverType.ManagedGrass => "dry-grass",
            _ => "tussock"
        }
    };

    public static RoadCorridorGeometry? CreateRideableCorridor(VisualRoute visualRoute, RouteDefinition route)
    {
        var width = route.Environment switch
        {
            RouteEnvironment.Road => ProceduralRoad.WidthMeters,
            RouteEnvironment.Trail => TrailEnvironmentBuilder.RideableTrailWidthMeters,
            RouteEnvironment.MountainBike => TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters,
            _ => 0
        };
        if (width <= 0) return null;
        var riderMargin = (float)IndoorCycling.Core.Simulation.SteeringLateralController.RiderMarginMeters;
        var defaultLateralTravel = Math.Max(0f, width * .5f - riderMargin);
        return new RoadCorridorGeometry(visualRoute, width,
            route.Capabilities.MaximumLateralOffsetMeters ?? defaultLateralTravel, riderMargin);
    }

    private static int ClusterCount(double areaSquareMeters, double squareMetersPerCluster,
        int minimum, int maximum, double terrainFactor)
    {
        var raw = Math.Sqrt(Math.Max(0, areaSquareMeters) / squareMetersPerCluster) * terrainFactor;
        return Math.Clamp((int)Math.Round(raw), minimum, maximum);
    }

    private static int ClusterCountByArea(double areaSquareMeters, double squareMetersPerCluster,
        int minimum, int maximum, double terrainFactor)
    {
        var raw = Math.Ceiling(Math.Max(0, areaSquareMeters) / squareMetersPerCluster) * terrainFactor;
        return Math.Clamp((int)Math.Round(raw), minimum, maximum);
    }
}
