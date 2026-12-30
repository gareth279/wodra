using System;
using System.Diagnostics;
using System.Linq;
using Godot;

/// <summary>Headless Godot smoke coverage for the real built-in and installed Dunedin world packages.</summary>
public partial class RouteWorldSmokeTest : Node
{
    public override async void _Ready()
    {
        try
        {
            VerifyMappedTreeSampleSeeding();
            var ids = new[]
            {
                "dunedin-one-way-oval-gardens", "dunedin-south-coastal-loop",
                "dunedin-rolling-loop", "dunedin-signal-hill-climbing-loop"
            };
            foreach (var id in ids) await BuildRoute(id);
            GD.Print("[RouteWorldSmoke] PASS: all four route meshes constructed and released.");
            await VerifyPlayableRouteVegetationCorridors();
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError($"[RouteWorldSmoke] FAIL: {exception}");
            GetTree().Quit(1);
        }
    }

    private static void VerifyMappedTreeSampleSeeding()
    {
        const string routeId = "seed-regression-route";
        const string source = "tree-row";
        const long osmId = 1198528334;
        var firstPosition = new Vector3(182.25f, 0, -74.5f);
        var firstSeed = VegetationAreaTreeGenerator.StableSampleSeed(routeId, source,
            osmId, "poplar", firstPosition);
        var repeatedSeed = VegetationAreaTreeGenerator.StableSampleSeed(routeId, source,
            osmId, "poplar", firstPosition);
        var adjacentSampleSeed = VegetationAreaTreeGenerator.StableSampleSeed(routeId, source,
            osmId, "poplar", firstPosition + new Vector3(2, 0, 0));
        if (firstSeed != repeatedSeed || firstSeed == adjacentSampleSeed)
            throw new InvalidOperationException("Mapped samples sharing an OSM way ID must be deterministic and position-distinct.");
        GD.Print("[VegetationSeedAudit] PASS: mapped samples sharing one OSM way ID remain stable and position-distinct.");
    }

    private async System.Threading.Tasks.Task VerifyPlayableRouteVegetationCorridors()
    {
        VerifyFarShrubGeometry();
        var poplarVariantCount = VegetationMeshLibrary.NearTreeVariantCount("poplar");
        for (var variant = 0; variant < poplarVariantCount; variant++)
        {
            var mesh = VegetationMeshLibrary.GetNearTree("poplar", variant);
            if (mesh.GetSurfaceCount() == 0 || mesh.GetAabb().Size.Y <= 0)
                throw new InvalidOperationException($"Poplar near-LOD variant {variant} has no renderable geometry.");
        }
        GD.Print($"[VegetationAssetAudit] PASS kind=poplar nearVariants={poplarVariantCount} " +
            "geometry=procedural sourceArrayBounded=true");
        var ids = new[]
        {
            "dunedin-one-way-oval-gardens", "dunedin-rolling-loop",
            "dunedin-signal-hill-climbing-loop", "dunedin-south-coastal-loop",
            "otago-central-rail-trail-clyde-alexandra", "pine-hill-test",
            "signal-hill-big-easy-mtb", "wodra-velodrome-250", "wodra-xc-skills-loop"
        };
        var assembly = typeof(RouteCatalog).Assembly;
        var audited = 0;
        foreach (var id in ids)
        {
            var route = RouteCatalog.GetById(id)
                ?? throw new InvalidOperationException($"Playable route {id} is not installed.");
            var rideableWidth = route.Environment switch
            {
                RouteEnvironment.Road => ProceduralRoad.WidthMeters,
                RouteEnvironment.Trail => TrailEnvironmentBuilder.RideableTrailWidthMeters,
                RouteEnvironment.MountainBike => TrailEnvironmentBuilder.MountainBikeRibbonWidthMeters,
                _ => 0f
            };
            var resolvedLine = route.ResolvedDefaultLateralOffsetMeters;
            if (rideableWidth > 0 && Math.Abs(resolvedLine) > rideableWidth * .5f
                - IndoorCycling.Core.Simulation.SteeringLateralController.RiderMarginMeters + .001f)
                throw new InvalidOperationException($"Route {id} default rider line is outside its rideable surface: " +
                    $"offset={resolvedLine:F2}m width={rideableWidth:F2}m environment={route.Environment}.");
            if (route.Environment is RouteEnvironment.Trail or RouteEnvironment.MountainBike
                && route.Capabilities.DefaultLateralOffsetMeters is null && Math.Abs(resolvedLine) > .001f)
                throw new InvalidOperationException($"Route {id} off-road default rider line is not centred: {resolvedLine:F2}m.");
            if (route.Environment is RouteEnvironment.Trail or RouteEnvironment.MountainBike)
                VerifyRiderTrailAlignment(route, rideableWidth);
            var resource = $"Wodra.GameData.Routes.{id}.";
            var vegetationResource = resource + "vegetation.json";
            if (!RoutePackageFiles.Exists(assembly, vegetationResource, id))
            {
                GD.Print($"[VegetationCorridorAudit] route={id} no vegetation sidecar; no vegetation placements.");
                continue;
            }

            var visual = new VisualRoute(route);
            var world = new Node3D { Name = $"VegetationAudit_{id}" };
            AddChild(world);
            try
            {
                var routeIndex = new BackgroundStreetGeometry.RouteSegmentSpatialIndex(visual.Samples);
                var streets = RouteBackgroundStreetDataLoader.TryLoadEmbedded(assembly,
                    resource + "streets.json", id);
                var backgroundRoads = streets is null
                    ? Array.Empty<TerrainRoadCorridor>()
                    : BackgroundStreetGeometry.BuildTerrainCorridors(visual, streets, routeIndex);
                var terrain = new TerrainLayer { Name = "AuditTerrain" };
                if (terrain.Configure(visual, resource + "terrain.json", id, backgroundRoads, route.Discipline))
                {
                    world.AddChild(terrain);
                    terrain.UpdateForRideDistance(0);
                }

                var data = RouteVegetationDataLoader.LoadEmbedded(assembly, vegetationResource, id);
                var vegetation = new VegetationLayer { Name = "AuditVegetation" };
                world.AddChild(vegetation);
                vegetation.Configure(visual, route, data, backgroundRoads);
                vegetation.SetGraphicsQuality("medium", 0);

                var corridor = VegetationEnvironmentClassifier.CreateRideableCorridor(visual, route);
                var minimumClearance = double.PositiveInfinity;
                if (corridor is not null)
                {
                    foreach (var tree in vegetation.TreePlacements)
                    {
                        var radius = tree.CanopyRadiusMeters;
                        var clearance = corridor.MeasurePolygon([
                            new System.Numerics.Vector2(tree.Position.X - radius, tree.Position.Z - radius),
                            new System.Numerics.Vector2(tree.Position.X - radius, tree.Position.Z + radius),
                            new System.Numerics.Vector2(tree.Position.X + radius, tree.Position.Z + radius),
                            new System.Numerics.Vector2(tree.Position.X + radius, tree.Position.Z - radius)
                        ]);
                        minimumClearance = Math.Min(minimumClearance, clearance.ClearanceMeters);
                        if (clearance.Intersects || clearance.ClearanceMeters < RoadCorridorGeometry.RoadsideClearanceMeters)
                            throw new InvalidOperationException($"Route {id} tree canopy entered the rideable corridor: " +
                                $"kind={tree.Kind} position={tree.Position} clearance={clearance.ClearanceMeters:F2} m.");
                    }
                }

                var occupiedTrees = vegetation.TreePlacements.Where(tree => !tree.GeneratedFromArea)
                    .Select(tree => tree.Position).ToArray();
                var terrainSampler = vegetation.TerrainSampler
                    ?? throw new InvalidOperationException($"Route {id} has no vegetation terrain sampler.");
                var regenerated = VegetationAreaTreeGenerator.Generate(visual, route, data.Areas,
                    occupiedTrees, corridor, terrainSampler);
                var runtimeGenerated = vegetation.TreePlacements.Where(tree => tree.GeneratedFromArea).ToArray();
                if (regenerated.Trees.Count != vegetation.GeneratedAreaTrees
                    || regenerated.Trees.Count != runtimeGenerated.Length
                    || regenerated.Trees.Where((tree, index) => tree.Seed != runtimeGenerated[index].Seed
                        || tree.Position != runtimeGenerated[index].Position).Any())
                    throw new InvalidOperationException($"Route {id} vegetation placement is not deterministic across repeated generation.");

                audited++;
                GD.Print($"[VegetationCorridorAudit] PASS route={id} environment={route.Environment} " +
                    $"sourceTrees={data.Trees.Count} mappedTrees={vegetation.MappedTreesLoaded} " +
                    $"areaTrees={vegetation.GeneratedAreaTrees} clusters={vegetation.GeneratedTreeClusters} " +
                    $"placements={vegetation.TreePlacements.Count} minimumCanopyClearance=" +
                    $"{(double.IsFinite(minimumClearance) ? $"{minimumClearance:F2}m" : "n/a")} deterministic=true");
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
            finally
            {
                RemoveChild(world);
                world.Free();
            }
        }

        if (audited == 0) throw new InvalidOperationException("No playable route vegetation sidecars were audited.");
        GD.Print($"[VegetationCorridorAudit] PASS: {audited} playable route vegetation sidecars passed corridor and deterministic-generation checks.");
    }

    private static void VerifyFarShrubGeometry()
    {
        var variants = VegetationMeshLibrary.EnvironmentalStudyPlantVariantCount("shrub");
        foreach (var dryland in new[] { false, true })
        for (var variant = 0; variant < variants; variant++)
        {
            var mesh = VegetationMeshLibrary.GetEnvironmentalStudyPlant($"shrub#{variant}",
                VegetationDetailTier.Far, dryland);
            if (mesh.GetSurfaceCount() == 0 || mesh.GetAabb().Size.LengthSquared() <= .001f)
                throw new InvalidOperationException($"Far shrub LOD has no renderable geometry: " +
                    $"dryland={dryland} variant={variant}.");
        }
        GD.Print($"[VegetationAssetAudit] PASS kind=shrub tier=Far variants={variants} " +
            "biomes=woodland,dryland geometry=renderable");
    }

    private static void VerifyRiderTrailAlignment(RouteDefinition route, float rideableWidth)
    {
        var visual = new VisualRoute(route);
        var laneOffset = route.ResolvedDefaultLateralOffsetMeters;
        var sampleFractions = new[] { 0d, .125, .25, .5, .75, .875, .999 };
        foreach (var fraction in sampleFractions)
        {
            var distance = visual.LengthMeters * fraction;
            var pose = visual.GetPoseAtDistance(distance);
            var rider = new IndoorCycling.Core.Models.RiderState("player", "Alignment audit", route.Id,
                distance, pose.LoopDistanceMeters, 1, laneOffset, 0, 0, 0, true, 0);
            var rendered = RiderVisualInputMath.Create(rider, pose, route.GetGradientAt(distance));
            var dx = rendered.Position.X - pose.Position.X;
            var dz = rendered.Position.Z - pose.Position.Z;
            var renderedLateral = Math.Sqrt(dx * dx + dz * dz);
            var expectedLateral = Math.Abs(laneOffset);
            var clearance = rideableWidth * .5 - renderedLateral
                - IndoorCycling.Core.Simulation.SteeringLateralController.RiderMarginMeters;
            if (Math.Abs(renderedLateral - expectedLateral) > .01 || clearance < -.001)
                throw new InvalidOperationException($"Route {route.Id} rendered rider is misaligned with its trail ribbon at {distance:F1} m: " +
                    $"lateral={renderedLateral:F3} m expected={expectedLateral:F3} m surfaceClearance={clearance:F3} m.");
        }
        GD.Print($"[RouteRideAlignment] PASS route={route.Id} environment={route.Environment} " +
            $"samples={sampleFractions.Length} defaultLateral={laneOffset:F2}m trailWidth={rideableWidth:F2}m");
    }

    private async System.Threading.Tasks.Task BuildRoute(string id)
    {
        var timer = Stopwatch.StartNew();
        var route = RouteCatalog.GetById(id) ?? throw new InvalidOperationException($"Route package {id} is not installed.");
        var visual = new VisualRoute(route);
        var resource = $"Wodra.GameData.Routes.{id}.";
        var streets = RouteBackgroundStreetDataLoader.TryLoadEmbedded(typeof(RouteCatalog).Assembly,
            resource + "streets.json", id);
        if (streets is null || streets.Streets.Count == 0)
            throw new InvalidOperationException($"Route {id} has no background street sidecar.");
        var routeIndex = new BackgroundStreetGeometry.RouteSegmentSpatialIndex(visual.Samples);
        var world = new Node3D { Name = $"Smoke_{id}" };
        AddChild(world);
        try
        {
            var road = ProceduralRoad.BuildRibbon(visual, ProceduralRoad.WidthMeters, 0, WodraWorldStyle.Asphalt);
            if (!HasAcrossAndChainageUvs(road))
                throw new InvalidOperationException($"Route {id} road ribbon has no across-surface and chainage UVs.");
            world.AddChild(road);
            var rider = new CyclistVisual { Name = "SmokeCyclist" };
            rider.Build();
            world.AddChild(rider);

            var buildingResource = resource + "buildings.json";
            var buildings = RouteBuildingDataLoader.LoadEmbedded(typeof(RouteCatalog).Assembly, buildingResource, id);
            var buildingLayer = new BuildingLayer { Name = "SmokeBuildings" };
            world.AddChild(buildingLayer);
            buildingLayer.Configure(visual, route, buildings);
            if (buildingLayer.BuildingsLoaded + buildingLayer.BuildingsSuppressedForRideCorridor != buildings.Count)
                throw new InvalidOperationException($"Route {id} neither built nor corridor-filtered every source building.");

            var streetLayer = new BackgroundStreetLayer { Name = "SmokeStreets" };
            world.AddChild(streetLayer);
            streetLayer.Configure(visual, streets, routeIndex);
            var roadCorridors = BackgroundStreetGeometry.BuildTerrainCorridors(visual, streets, routeIndex);
            var terrainLayer = new TerrainLayer { Name = "SmokeTerrain" };
            world.AddChild(terrainLayer);
            if (!terrainLayer.Configure(visual, resource + "terrain.json", id, roadCorridors))
                throw new InvalidOperationException($"Route {id} has no terrain mesh.");
            var vegetationData = RouteVegetationDataLoader.LoadEmbedded(typeof(RouteCatalog).Assembly,
                resource + "vegetation.json", id);
            var vegetationLayer = new VegetationLayer { Name = "SmokeVegetation" };
            world.AddChild(vegetationLayer);
            vegetationLayer.Configure(visual, route, vegetationData, roadCorridors);
            if (vegetationLayer.TreePlacements.Count != vegetationLayer.TreesLoaded)
                throw new InvalidOperationException($"Route {id} vegetation placement diagnostics do not match rendered trees.");
            var rideableCorridor = VegetationEnvironmentClassifier.CreateRideableCorridor(visual, route);
            if (rideableCorridor is not null)
            {
                foreach (var tree in vegetationLayer.TreePlacements)
                {
                    var radius = tree.CanopyRadiusMeters;
                    var clearance = rideableCorridor.MeasurePolygon([
                        new System.Numerics.Vector2(tree.Position.X - radius, tree.Position.Z - radius),
                        new System.Numerics.Vector2(tree.Position.X - radius, tree.Position.Z + radius),
                        new System.Numerics.Vector2(tree.Position.X + radius, tree.Position.Z + radius),
                        new System.Numerics.Vector2(tree.Position.X + radius, tree.Position.Z - radius)
                    ]);
                    if (clearance.Intersects || clearance.ClearanceMeters < RoadCorridorGeometry.RoadsideClearanceMeters)
                        throw new InvalidOperationException($"Route {id} tree canopy entered the rideable corridor: " +
                            $"kind={tree.Kind} position={tree.Position} clearance={clearance.ClearanceMeters:F2} m.");
                }
            }
            var occupiedTrees = vegetationLayer.TreePlacements.Where(tree => !tree.GeneratedFromArea)
                .Select(tree => tree.Position).ToArray();
            var generatedAgain = VegetationAreaTreeGenerator.Generate(visual, route, vegetationData.Areas,
                occupiedTrees, rideableCorridor, vegetationLayer.TerrainSampler
                    ?? throw new InvalidOperationException($"Route {id} has no vegetation terrain sampler."));
            var runtimeAreaTrees = vegetationLayer.TreePlacements.Where(item => item.GeneratedFromArea).ToArray();
            if (generatedAgain.Trees.Count != vegetationLayer.GeneratedAreaTrees
                || generatedAgain.Trees.Count != runtimeAreaTrees.Length
                || generatedAgain.Trees.Where((tree, index) => tree.Seed != runtimeAreaTrees[index].Seed
                    || tree.Position != runtimeAreaTrees[index].Position).Any())
                throw new InvalidOperationException($"Route {id} vegetation placement is not deterministic across repeated generation.");
            var camera = new ChaseCamera { Name = "SmokeCamera" };
            world.AddChild(camera);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (id == "dunedin-rolling-loop")
                await VerifyCameraVolumeCollision(visual, camera, world);
            var distances = id == "dunedin-rolling-loop"
                ? new[] { 0d, 50d, 60d, 85d, 200d, 210d, 225.564230d, 242.390684d, 350d,
                    450d, 480.106d, 550.746d, 573.300d, 600d, 225.564230d }
                : id == "dunedin-signal-hill-climbing-loop" ? new[] { 0d, 3500d, 8000d, 12700d }
                : id == "dunedin-south-coastal-loop" ? new[] { 0d, 5000d }
                : new[] { 0d, 5000d };
            var previousDistance = 0d;
            foreach (var distance in distances)
            {
                streetLayer.UpdateForRideDistance(distance);
                terrainLayer.UpdateForRideDistance(distance);
                vegetationLayer.UpdateForRideDistance(distance);
                buildingLayer.UpdateForRideDistance(distance);
                if (streetLayer.VisibleChunkCount == 0)
                    throw new InvalidOperationException($"Route {id} has no visible street chunks at {distance:F0} m.");
                if (distance + 100 < previousDistance) camera.ResetFollow();
                var pose = visual.GetPoseAtDistance(distance);
                camera.Follow(ProceduralRoad.ToGodot(pose.Position), ProceduralRoad.ToGodot(pose.Forward), 1d / 60);
                if (!Finite(camera.GlobalPosition) || !Finite(camera.DesiredPosition))
                    throw new InvalidOperationException($"Route {id} camera produced a nonfinite position at {distance:F3} m.");
                if (id == "dunedin-rolling-loop" && distance is >= 210 and <= 600)
                    GD.Print($"[CameraClearanceSmoke] route={id} distance={distance:F3}m view={camera.View} " +
                        $"result={camera.ClearanceResult} source={camera.ObstructionSource ?? "none"} " +
                        $"desired={camera.DesiredPosition} resolved={camera.GlobalPosition}");
                previousDistance = distance;
            }

            if (id == "dunedin-rolling-loop")
            {
                await VerifySustainedRightLaneCameraFollow(visual, camera, buildingLayer, terrainLayer);
                await VerifyReleasedAndHighSpeedCameraFollow(visual, camera, buildingLayer, terrainLayer);
                await VerifyRiderBoundsFraming(visual, rider, camera);
                foreach (var view in RiderCameraViewCycle.Views)
                foreach (var lane in new[] { -1.75f, 0f, 1.75f })
                {
                    var pose = visual.GetPoseAtDistance(225.564230);
                    var position = RiderLaneMath.OffsetPosition(pose.Position, pose.Forward, lane);
                    camera.SetView(view);
                    camera.ResetFollow();
                    buildingLayer.UpdateForRideDistance(225.564230);
                    terrainLayer.UpdateForRideDistance(225.564230);
                    camera.Follow(ProceduralRoad.ToGodot(position), ProceduralRoad.ToGodot(pose.Forward), 0);
                    if (!Finite(camera.GlobalPosition))
                        throw new InvalidOperationException($"Camera clearance failed at Rolling City 225.564 m, lane {lane}, view {view}.");
                }

                foreach (var speedMetersPerSecond in new[] { 30d / 3.6, 62d / 3.6 })
                {
                    camera.SetView(RiderCameraView.GameplayRefined);
                    camera.ResetFollow();
                    var positionDistance = 210d;
                    for (var frame = 0; frame < 180; frame++)
                    {
                        positionDistance = Math.Min(250, positionDistance + speedMetersPerSecond / 60);
                        var pose = visual.GetPoseAtDistance(positionDistance);
                        buildingLayer.UpdateForRideDistance(positionDistance);
                        terrainLayer.UpdateForRideDistance(positionDistance);
                        camera.Follow(ProceduralRoad.ToGodot(pose.Position), ProceduralRoad.ToGodot(pose.Forward), 1d / 60);
                        if (!Finite(camera.GlobalPosition))
                            throw new InvalidOperationException($"Camera sweep failed at {speedMetersPerSecond * 3.6:F0} km/h and {positionDistance:F3} m.");
                    }
                }
            }
            timer.Stop();
            GD.Print($"[RouteWorldSmoke] route={id} buildings={buildingLayer.BuildingsLoaded} " +
                $"corridorSuppressed={buildingLayer.BuildingsSuppressedForRideCorridor} " +
                $"buildingTriangles={buildingLayer.TriangleCount} buildingMs={buildingLayer.BuildMilliseconds:F1} " +
                $"streets={streetLayer.LoadedStreetCount} streetMeshes={streetLayer.MeshChunkCount} " +
                $"streetTriangles={streetLayer.TriangleCount} streetMs={streetLayer.BuildMilliseconds} " +
                $"terrainChunks={terrainLayer.TerrainChunksLoaded} terrainTriangles={terrainLayer.TerrainTriangleCount} " +
                $"terrainRefinedCells={terrainLayer.RoadRefinedCellCount} vegetationAreas={vegetationLayer.VegetationAreaCount} " +
                $"trees={vegetationLayer.TreesLoaded} mappedTrees={vegetationLayer.MappedTreesLoaded} " +
                $"areaTrees={vegetationLayer.GeneratedAreaTrees} treeClusters={vegetationLayer.GeneratedTreeClusters} " +
                $"visibleTreeInstances={vegetationLayer.VisibleTreeInstanceCount} " +
                $"suppressedRoadOverlays={vegetationLayer.RoadOverlapSuppressedAreaCount} " +
                $"vegetationMeshes={vegetationLayer.AreaMeshInstanceCount} vegetationMs={vegetationLayer.BuildMilliseconds:F1} " +
                $"worldBuildMs={timer.Elapsed.TotalMilliseconds:F1} views=road,rider,buildings,streets,terrain,vegetation,camera");
        }
        finally
        {
            RemoveChild(world);
            world.Free();
        }
    }

    private async System.Threading.Tasks.Task VerifyRiderBoundsFraming(VisualRoute route, CyclistVisual rider, ChaseCamera camera)
    {
        foreach (var sample in new[] { (699.672, RiderCameraView.Side), (725.002, RiderCameraView.FrontThreeQuarter) })
        foreach (var lane in new[] { -1.75f, 0f, 1.75f })
        {
            var pose = route.GetPoseAtDistance(sample.Item1);
            var position = RiderLaneMath.OffsetPosition(pose.Position, pose.Forward, lane);
            var forward = ProceduralRoad.ToGodot(pose.Forward);
            rider.GlobalPosition = ProceduralRoad.ToGodot(position);
            rider.LookAt(rider.GlobalPosition + forward, Vector3.Up);
            camera.SetView(sample.Item2);
            camera.ResetFollow();
            var bounds = rider.GetWorldVisualBounds();
            camera.Follow(rider.GlobalPosition, forward, 0, bounds, new Rect2(0, 0, 1, 1));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var viewport = camera.GetViewport().GetVisibleRect();
            for (var cornerIndex = 0; cornerIndex < 8; cornerIndex++)
            {
                var corner = bounds.Position + new Vector3((cornerIndex & 1) == 0 ? 0 : bounds.Size.X,
                    (cornerIndex & 2) == 0 ? 0 : bounds.Size.Y, (cornerIndex & 4) == 0 ? 0 : bounds.Size.Z);
                var projected = camera.UnprojectPosition(corner);
                if (!float.IsFinite(projected.X) || !float.IsFinite(projected.Y) ||
                    projected.X < viewport.Size.X * .025f || projected.X > viewport.Size.X * .975f ||
                    projected.Y < viewport.Size.Y * .025f || projected.Y > viewport.Size.Y * .975f)
                    throw new InvalidOperationException($"Rider/bike bounds escaped the viewport after settling: view={sample.Item2}, distance={sample.Item1:F3}m, lane={lane}, corner={projected}, viewport={viewport.Size}.");
            }
        }
        GD.Print("[CameraFramingRegression] PASS: side/front-three-quarter bounds remain inside viewport through lateral steering.");
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X)
        && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool HasAcrossAndChainageUvs(MeshInstance3D surface)
    {
        if (surface.Mesh is null || surface.Mesh.GetSurfaceCount() == 0) return false;
        var arrays = surface.Mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        return uvs.Length == vertices.Length && uvs.Length > 0
            && uvs.Min(uv => uv.X) <= .001f && uvs.Max(uv => uv.X) >= .999f
            && uvs.Max(uv => uv.Y) > uvs.Min(uv => uv.Y);
    }

    private async System.Threading.Tasks.Task VerifyCameraVolumeCollision(VisualRoute route,
        ChaseCamera camera, Node3D world)
    {
        var distance = 225.564230;
        var pose = route.GetPoseAtDistance(distance);
        var rider = ProceduralRoad.ToGodot(pose.Position);
        var forward = ProceduralRoad.ToGodot(pose.Forward);
        var desired = ChaseCameraMath.FollowPosition(
            new System.Numerics.Vector3(rider.X, rider.Y, rider.Z),
            new System.Numerics.Vector3(forward.X, forward.Y, forward.Z), camera.View);
        var target = ProceduralRoad.ToGodot(new System.Numerics.Vector3(desired.X, desired.Y, desired.Z));
        var anchor = rider + Vector3.Up * 1.05f;
        var wall = new StaticBody3D
        {
            Name = "SmokeCameraWall",
            Position = anchor.Lerp(target, .7f),
            CollisionLayer = 1u << 1,
            CollisionMask = 0
        };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.4f, 3f, 1.4f) } });
        world.AddChild(wall);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        camera.ResetFollow();
        camera.Follow(rider, forward, 0);
        if (camera.ClearanceResult != "boom-clamped" || camera.ObstructionSource != wall.Name.ToString())
            throw new InvalidOperationException($"Camera volume sweep did not detect the synthetic wall: {camera.ClearanceResult}/{camera.ObstructionSource}.");

        wall.GlobalPosition = camera.GlobalPosition;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var nextPose = route.GetPoseAtDistance(242.390684);
        camera.Follow(ProceduralRoad.ToGodot(nextPose.Position), ProceduralRoad.ToGodot(nextPose.Forward), 1d / 60);
        if (camera.ClearanceResult != "camera-overlap-recovered")
            throw new InvalidOperationException($"A camera beginning inside a collision mesh was not retracted: {camera.ClearanceResult}.");
        world.RemoveChild(wall);
        wall.Free();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async System.Threading.Tasks.Task VerifySustainedRightLaneCameraFollow(VisualRoute route,
        ChaseCamera camera, BuildingLayer buildings, TerrainLayer terrain)
    {
        const float rightLaneMeters = 3.05f;
        const double speedMetersPerSecond = 61d / 3.6d;
        const double startDistance = 200d;
        const double endDistance = 420d;
        var first = route.GetPoseAtDistance(startDistance);
        var firstCenter = ProceduralRoad.ToGodot(first.Position);
        // RiderLaneMath's positive value is route-left; the right key drives the
        // offset negative. Verify the actual world-space side rather than relying
        // on the sign shown in a diagnostic field.
        var firstLane = ProceduralRoad.ToGodot(RiderLaneMath.OffsetPosition(first.Position, first.Forward, -rightLaneMeters));
        var flatForward = ProceduralRoad.ToGodot(first.Forward);
        var flatRight = new Vector3(flatForward.X, 0, flatForward.Z).Cross(Vector3.Up).Normalized();
        var signedLane = (firstLane - firstCenter).Dot(flatRight);
        if (Math.Abs(signedLane - rightLaneMeters) > .02f)
            throw new InvalidOperationException($"Right lane steering sign mismatch: expected +{rightLaneMeters:F2}m, world-space offset was {signedLane:F2}m.");

        camera.SetView(RiderCameraView.GameplayRefined);
        camera.ResetFollow();
        Vector3? firstCameraPosition = null;
        Vector3? afterLongAdvance = null;
        var maxRiderDistance = 0f;
        var frames = (int)Math.Ceiling((endDistance - startDistance) / (speedMetersPerSecond / 60));
        for (var frame = 0; frame <= frames; frame++)
        {
            var distance = Math.Min(endDistance, startDistance + frame * speedMetersPerSecond / 60);
            var pose = route.GetPoseAtDistance(distance);
            var lanePosition = RiderLaneMath.OffsetPosition(pose.Position, pose.Forward, -rightLaneMeters);
            var rider = ProceduralRoad.ToGodot(lanePosition);
            var forward = ProceduralRoad.ToGodot(pose.Forward);
            buildings.UpdateForRideDistance(distance);
            terrain.UpdateForRideDistance(distance);
            camera.Follow(rider, forward, 1d / 60);
            if (!Finite(camera.GlobalPosition) || !Finite(camera.DesiredPosition))
                throw new InvalidOperationException($"Sustained camera follow became nonfinite at {distance:F2}m.");
            if (!camera.HasClearanceAtCurrentPosition())
                throw new InvalidOperationException($"Camera volume remained inside scenery at {distance:F2}m ({camera.ClearanceResult}/{camera.ObstructionSource}); camera={camera.GlobalPosition}, desired={camera.DesiredPosition}, rider={rider}, follow={camera.RiderToCameraDistance:F2}m.");
            if (!camera.CanSeeRider(rider))
                throw new InvalidOperationException($"Camera lost direct rider visibility at {distance:F2}m ({camera.ClearanceResult}/{camera.ObstructionSource}).");
            firstCameraPosition ??= camera.GlobalPosition;
            maxRiderDistance = Math.Max(maxRiderDistance, camera.GlobalPosition.DistanceTo(rider));
            if (distance >= 390) afterLongAdvance = camera.GlobalPosition;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }

        if (afterLongAdvance is null || firstCameraPosition is null
            || firstCameraPosition.Value.DistanceTo(afterLongAdvance.Value) < 20f)
            throw new InvalidOperationException("Camera did not advance with the rider through the sustained route section.");
        if (maxRiderDistance > 24f)
            throw new InvalidOperationException($"Camera exceeded bounded follow distance during sustained route traversal: {maxRiderDistance:F1}m.");
        GD.Print($"[CameraFollowRegression] route=dunedin-rolling-loop section={startDistance:F0}-{endDistance:F0}m " +
            $"lane=right({signedLane:F2}m) speed=61km/h " +
            $"maxRiderDistance={maxRiderDistance:F2}m cameraAdvance={firstCameraPosition!.Value.DistanceTo(afterLongAdvance!.Value):F2}m " +
            $"result={camera.ClearanceResult} source={camera.ObstructionSource ?? "none"}");
    }

    private async System.Threading.Tasks.Task VerifyReleasedAndHighSpeedCameraFollow(VisualRoute route,
        ChaseCamera camera, BuildingLayer buildings, TerrainLayer terrain)
    {
        const double speedMetersPerSecond = 62d / 3.6d;
        const double frameRate = 30;
        const double startDistance = 450;
        const double endDistance = 600;
        camera.SetView(RiderCameraView.GameplayRefined);
        camera.ResetFollow();
        var frames = (int)Math.Ceiling((endDistance - startDistance) / (speedMetersPerSecond / frameRate));
        var maxRiderDistance = 0f;
        for (var frame = 0; frame <= frames; frame++)
        {
            var distance = Math.Min(endDistance, startDistance + frame * speedMetersPerSecond / frameRate);
            var release = Math.Clamp((distance - 485) / 30, 0, 1);
            var laneOffset = (float)(-3.05 + (1.75 + 3.05) * release);
            var pose = route.GetPoseAtDistance(distance);
            var rider = ProceduralRoad.ToGodot(RiderLaneMath.OffsetPosition(pose.Position, pose.Forward, laneOffset));
            var forward = ProceduralRoad.ToGodot(pose.Forward);
            buildings.UpdateForRideDistance(distance);
            terrain.UpdateForRideDistance(distance);
            camera.Follow(rider, forward, 1d / frameRate);
            if (!camera.HasClearanceAtCurrentPosition() || !camera.CanSeeRider(rider))
                throw new InvalidOperationException($"Released/high-speed camera invalid at {distance:F2}m: {camera.ClearanceResult}/{camera.ObstructionSource}.");
            maxRiderDistance = Math.Max(maxRiderDistance, camera.GlobalPosition.DistanceTo(rider));
            if (maxRiderDistance > 24f)
                throw new InvalidOperationException($"Released/high-speed camera exceeded bounded follow distance: {maxRiderDistance:F1}m.");
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }

        // The debug route jump used during owner inspection must clear stale
        // camera state and immediately resolve a valid pose at the new location.
        var jumpDistance = 225.564230;
        var jumpPose = route.GetPoseAtDistance(jumpDistance);
        var jumpRider = ProceduralRoad.ToGodot(RiderLaneMath.OffsetPosition(jumpPose.Position, jumpPose.Forward, 1.75f));
        buildings.UpdateForRideDistance(jumpDistance);
        terrain.UpdateForRideDistance(jumpDistance);
        camera.ResetFollow();
        camera.Follow(jumpRider, ProceduralRoad.ToGodot(jumpPose.Forward), 0);
        if (!camera.HasClearanceAtCurrentPosition() || !camera.CanSeeRider(jumpRider)
            || camera.GlobalPosition.DistanceTo(jumpRider) > 12f)
            throw new InvalidOperationException("Camera did not safely reset after the Rolling City debug reposition.");
        GD.Print($"[CameraFollowVariants] route=dunedin-rolling-loop section={startDistance:F0}-{endDistance:F0}m " +
            $"speed=62km/h frameRate={frameRate:F0} steering=right-held-then-released maxRiderDistance={maxRiderDistance:F2}m " +
            $"debugReposition={jumpDistance:F3}m result={camera.ClearanceResult}");
    }

}
