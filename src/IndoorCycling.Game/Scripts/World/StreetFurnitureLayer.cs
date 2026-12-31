using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

/// <summary>Static OSM roadside object proxies batched into category/route-chunk MultiMeshes.</summary>
public partial class StreetFurnitureLayer : Node3D
{
    private const double ChunkLengthMeters = 400;
    private const double VisibleDistanceMeters = 900;
    private const double NearbyDistanceMeters = 100;
    private static readonly Mesh BenchWoodMesh = BuildCombinedBoxes(
        (new Vector3(1.25f,.075f,.12f),new Vector3(0,.48f,-.15f)),
        (new Vector3(1.25f,.075f,.12f),new Vector3(0,.48f,0)),
        (new Vector3(1.25f,.075f,.12f),new Vector3(0,.48f,.15f)),
        (new Vector3(1.25f,.12f,.11f),new Vector3(0,.66f,.17f)),
        (new Vector3(1.25f,.12f,.11f),new Vector3(0,.82f,.17f)),
        (new Vector3(1.25f,.12f,.11f),new Vector3(0,.98f,.17f)));
    private static readonly Mesh BenchFrameMesh = BuildCombinedBoxes(
        (new Vector3(.09f,.44f,.09f),new Vector3(-.48f,.22f,0)),
        (new Vector3(.09f,.44f,.09f),new Vector3(.48f,.22f,0)),
        (new Vector3(.07f,.55f,.07f),new Vector3(-.48f,.71f,.15f)),
        (new Vector3(.07f,.55f,.07f),new Vector3(.48f,.71f,.15f)));
    private sealed record Chunk(double CenterDistanceMeters, IReadOnlyList<Node3D> Nodes);
    private sealed record PlacedItem(RouteStreetFurnitureItemData Item, StreetFurnitureVisualPlacement Placement);
    public readonly record struct NearestFurnitureDebug(long OsmId,string Category,Godot.Vector3 SourcePosition,
        Godot.Vector3 VisualPosition,bool Relocated,bool ProxySuppressed);
    private readonly List<Chunk> _chunks = [];
    private readonly List<PlacedItem> _placements = [];
    private IReadOnlyList<RouteStreetFurnitureItemData> _items = [];
    private double _routeLengthMeters;

    public int LoadedCount { get; private set; }
    public int NearbyCount { get; private set; }
    public int MultiMeshCount { get; private set; }
    public int SceneNodeCount => 1 + _chunks.Sum(chunk => chunk.Nodes.Count);
    public double BuildMilliseconds { get; private set; }
    public int SourceItemsInsideRideRoad { get; private set; }
    public int PhysicalProxiesSuppressed { get; private set; }
    public int ProxiesRelocatedRoadside { get; private set; }
    public int IntentionallyRetainedInRoad { get; private set; }
    public int FootprintIntrusionsDetected { get; private set; }
    public int FootprintIntrusionsUnresolved { get; private set; }

    public void Configure(VisualRoute visualRoute, RouteDefinition route, RouteStreetFurnitureData data,
        RoadCorridorGeometry? sharedCorridor = null)
    {
        if (_chunks.Count > 0 || LoadedCount > 0) throw new InvalidOperationException("Street-furniture layer is already configured.");
        var timer = Stopwatch.StartNew();
        _routeLengthMeters = route.DistanceMeters;
        var riderMargin=(float)IndoorCycling.Core.Simulation.SteeringLateralController.RiderMarginMeters;
        var corridor=sharedCorridor??new RoadCorridorGeometry(visualRoute,ProceduralRoad.WidthMeters,
            route.Capabilities.MaximumLateralOffsetMeters??ProceduralRoad.WidthMeters/2-riderMargin,riderMargin);
        _items = data.Items;
        LoadedCount = data.Items.Count;
        foreach(var item in data.Items)
        {
            var source = visualRoute.GetPositionForCoordinate(item.Latitude,item.Longitude,item.ElevationMeters!.Value);
            var nearest = visualRoute.GetPoseAtDistance(item.NearestRouteDistanceMeters);
            var placement=StreetFurniturePlacementMath.Place(item.Category,source,nearest.Position,nearest.Forward,
                item.DistanceFromRouteMeters,ProceduralRoad.WidthMeters,visualRoute,item.NearestRouteDistanceMeters,corridor);
            if(placement.ClearanceViolationDetected)FootprintIntrusionsDetected++;
            if(placement.ClearanceUnresolved)FootprintIntrusionsUnresolved++;
            _placements.Add(new PlacedItem(item,placement));
            if(item.DistanceFromRouteMeters<ProceduralRoad.WidthMeters/2)SourceItemsInsideRideRoad++;
            if(placement.ProxySuppressed)PhysicalProxiesSuppressed++;
            if(placement.Relocated)ProxiesRelocatedRoadside++;
            if(placement.RetainedInRoad)IntentionallyRetainedInRoad++;
        }
        var nodesByChunk = new Dictionary<int, List<Node3D>>();
        var centers = new Dictionary<int, double>();
        var chunks = _placements.Where(placed=>!placed.Placement.ProxySuppressed)
            .GroupBy(placed => ChunkIndex(placed.Item.NearestRouteDistanceMeters)).OrderBy(group => group.Key);
        foreach (var chunk in chunks)
        {
            var nodes = new List<Node3D>();
            foreach (var category in chunk.GroupBy(placed => placed.Item.Category, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                var items = category.ToArray();
                var parts = Parts(category.Key);
                foreach (var part in parts)
                {
                    var transforms = items.Select(placed =>
                    {
                        var item=placed.Item;
                        var position = ProceduralRoad.ToGodot(placed.Placement.VisualPosition);
                        var degrees = item.DirectionDegrees ?? item.RouteTangentDegrees;
                        var rotation = -degrees * Math.PI / 180d;
                        var rotationBasis = new Basis(Vector3.Up, (float)rotation);
                        var basis = new Basis(rotationBasis.X * part.Scale.X,
                            rotationBasis.Y * part.Scale.Y, rotationBasis.Z * part.Scale.Z);
                        var bounds = part.Mesh.GetAabb().Size;
                        var worldSize = RoadsidePrimitiveMath.WorldAabbSize(
                            new System.Numerics.Vector3(bounds.X, bounds.Y, bounds.Z),
                            new System.Numerics.Vector3(part.Scale.X, part.Scale.Y, part.Scale.Z), (float)rotation);
                        if (!RoadsidePrimitiveMath.IsPlausibleStreetFurnitureSize(worldSize))
                            throw new InvalidOperationException($"Street-furniture part '{part.Name}' in category '{category.Key}' exceeds the {RoadsidePrimitiveMath.MaximumStreetFurnitureExtentMeters:F0} m primitive bound.");
                        // Local offsets are in metres; rotate them, but never apply the mesh's size scale to placement.
                        var offset = rotationBasis * part.LocalOffset;
                        return new Transform3D(basis, position + offset);
                    }).ToArray();
                    var instance = CreateMultiMesh($"{category.Key}-{part.Name}", part.Mesh, part.Material, transforms);
                    AddChild(instance); nodes.Add(instance); MultiMeshCount++;
                }
            }
            nodesByChunk[chunk.Key] = nodes;
            centers[chunk.Key] = CenterDistance(chunk.Key);
        }
        foreach (var group in nodesByChunk.OrderBy(item => item.Key))
            _chunks.Add(new Chunk(centers[group.Key], group.Value));
        timer.Stop(); BuildMilliseconds = timer.Elapsed.TotalMilliseconds;
    }

    public void UpdateForRideDistance(double rideDistanceMeters)
    {
        if (_routeLengthMeters <= 0) return;
        var wrapped = Wrap(rideDistanceMeters);
        NearbyCount = _items.Count(item => RouteDistance(item.NearestRouteDistanceMeters, wrapped) <= NearbyDistanceMeters);
        foreach (var chunk in _chunks)
        {
            var visible = RouteDistance(chunk.CenterDistanceMeters, wrapped) <= VisibleDistanceMeters;
            foreach (var node in chunk.Nodes) node.Visible = visible;
        }
    }

    public NearestFurnitureDebug? GetNearestDebugState(double rideDistanceMeters)
    {
        var nearest=_placements.OrderBy(placed=>RouteDistance(placed.Item.NearestRouteDistanceMeters,Wrap(rideDistanceMeters))).FirstOrDefault();
        if(nearest is null)return null;
        var source=ProceduralRoad.ToGodot(nearest.Placement.SourcePosition);
        var visual=ProceduralRoad.ToGodot(nearest.Placement.VisualPosition);
        return new NearestFurnitureDebug(nearest.Item.OsmId,nearest.Item.Category,source,visual,
            nearest.Placement.Relocated,nearest.Placement.ProxySuppressed);
    }

    private int ChunkIndex(double distance) => Math.Clamp((int)(distance / ChunkLengthMeters), 0,
        Math.Max(0, (int)Math.Ceiling(_routeLengthMeters / ChunkLengthMeters) - 1));
    private double CenterDistance(int index) => Math.Min(_routeLengthMeters - .01, index * ChunkLengthMeters + ChunkLengthMeters / 2);
    private double Wrap(double distance) => ((_routeLengthMeters + distance % _routeLengthMeters) % _routeLengthMeters);
    private double RouteDistance(double a, double b)
    {
        var difference = Math.Abs(a - b);
        return Math.Min(difference, _routeLengthMeters - difference);
    }

    private sealed record Part(string Name, Mesh Mesh, Material Material, Vector3 Scale, Vector3 LocalOffset);
    private static IReadOnlyList<Part> Parts(string category)
    {
        var pole = new StandardMaterial3D { AlbedoColor = new Color(.24f,.25f,.24f), Roughness = 1 };
        var sign = new StandardMaterial3D
        {
            AlbedoColor = category is "stop-sign" or "traffic-signal" ? new Color(.78f,.12f,.1f)
                : category == "bus-stop" ? new Color(.19f,.39f,.52f) : new Color(.86f,.83f,.70f),
            Roughness = 1
        };
        var wood = new StandardMaterial3D { AlbedoColor = new Color(.43f,.28f,.15f), Roughness = 1 };
        var gray = new StandardMaterial3D { AlbedoColor = new Color(.34f,.36f,.37f), Roughness = 1 };
        var lampGlass = new StandardMaterial3D { AlbedoColor = new Color(.92f,.82f,.58f), Roughness = .72f };
        var signalHousing = new StandardMaterial3D { AlbedoColor = new Color(.055f,.065f,.075f), Roughness = .9f };
        var signalRed = new StandardMaterial3D { AlbedoColor = new Color(.8f,.035f,.025f), Roughness = .45f };
        var signalAmber = new StandardMaterial3D { AlbedoColor = new Color(.95f,.48f,.025f), Roughness = .45f };
        var signalGreen = new StandardMaterial3D { AlbedoColor = new Color(.03f,.55f,.12f), Roughness = .45f };
        Part Cylinder(string name, Material material, Vector3 scale, float y) =>
            new(name, new CylinderMesh { TopRadius = .5f, BottomRadius = .5f, Height = 1, RadialSegments = 6 }, material, scale, new Vector3(0,y,0));
        Part Box(string name, Material material, Vector3 scale, Vector3 offset) =>
            new(name, new BoxMesh { Size = Vector3.One }, material, scale, offset);
        Part Lens(string name, Material material, float y) =>
            new(name, new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 4 }, material,
                new Vector3(.105f,.105f,.045f), new Vector3(0,y,.132f));
        return category switch
        {
            "street-lamp" => [Cylinder("pole",pole,new(.12f,6,.12f),3),
                Box("lamp-arm",pole,new(.09f,.12f,.62f),new(0,5.72f,-.36f)),
                Box("lamp-housing",gray,new(.50f,.15f,.30f),new(0,5.83f,-.65f)),
                Box("lamp-diffuser",lampGlass,new(.38f,.035f,.21f),new(0,5.74f,-.65f))],
            "traffic-signal" => [Cylinder("pole",pole,new(.11f,4, .11f),2), Box("signal-housing",signalHousing,new(.30f,.92f,.24f),new(0,3.82f,0)),
                Lens("signal-red",signalRed,4.12f),Lens("signal-amber",signalAmber,3.83f),Lens("signal-green",signalGreen,3.54f)],
            "stop-sign" or "give-way-sign" or "traffic-sign" => [Cylinder("pole",pole,new(.1f,2.3f,.1f),1.15f), Box("sign",sign,new(.72f,.72f,.09f),new(0,2.15f,0))],
            "bollard" => [Cylinder("bollard",sign,new(.26f,.85f,.26f),.425f)],
            "crossing" => [Cylinder("crossing-post",pole,new(.13f,1.8f,.13f),.9f), Box("crossing-marker",sign,new(.46f,.38f,.12f),new(0,1.65f,0))],
            "bus-stop" => [Cylinder("stop-pole",pole,new(.12f,2.7f,.12f),1.35f), Box("stop-plate",sign,new(.5f,.62f,.1f),new(0,2.45f,0))],
            "bench" => [new("bench-slats",BenchWoodMesh,wood,Vector3.One,Vector3.Zero),
                new("bench-frame",BenchFrameMesh,gray,Vector3.One,Vector3.Zero)],
            _ => [Cylinder("marker",gray,new(.16f,1,.16f),.5f)]
        };
    }

    private static Mesh BuildCombinedBoxes(params (Vector3 Size,Vector3 Offset)[] boxes)
    {
        var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        foreach(var (size,offset) in boxes)
            surface.AppendFrom(new BoxMesh { Size=size },0,new Transform3D(Basis.Identity,offset));
        var mesh=new ArrayMesh();
        surface.Commit(mesh);
        surface.Dispose();
        return mesh;
    }

    private static MultiMeshInstance3D CreateMultiMesh(string name, Mesh mesh, Material material, IReadOnlyList<Transform3D> transforms)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = transforms.Count };
        for (var i = 0; i < transforms.Count; i++) multi.SetInstanceTransform(i, transforms[i]);
        return new MultiMeshInstance3D { Name = name, Multimesh = multi, MaterialOverride = material };
    }
}
