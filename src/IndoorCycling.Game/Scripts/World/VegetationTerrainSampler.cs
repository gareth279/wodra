using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;

/// <summary>Samples the rendered terrain triangles so generated vegetation follows local elevation and slope.</summary>
public sealed class VegetationTerrainSampler
{
    private const float CellSizeMeters = 12;
    private readonly Node3D _routeRoot;
    private readonly Dictionary<Vector2I, List<Triangle>> _terrain = [];
    private readonly Dictionary<Vector2I, List<Triangle>> _fallback = [];

    private readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal);

    public VegetationTerrainSampler(Node3D routeRoot, bool initialize = true)
    {
        _routeRoot = routeRoot;
        if (initialize) Initialize();
    }

    public async Task InitializeAsync(Func<Task>? yieldBetweenBatches = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var layer in _routeRoot.GetChildren().OfType<Node3D>().Where(child => child is TerrainLayer))
        foreach (var mesh in layer.GetChildren().OfType<MeshInstance3D>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddMesh(_terrain, mesh);
            if (yieldBetweenBatches is not null) await yieldBetweenBatches();
        }
        foreach (var mesh in _routeRoot.GetChildren().OfType<MeshInstance3D>()
                     .Where(item => item.Name == "Ground"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddMesh(_fallback, mesh);
            if (yieldBetweenBatches is not null) await yieldBetweenBatches();
        }
        foreach (var layer in _routeRoot.GetChildren().OfType<Node3D>().Where(child => child is VegetationLayer))
        foreach (var mesh in layer.GetChildren().OfType<MeshInstance3D>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddMesh(_fallback, mesh);
            if (yieldBetweenBatches is not null) await yieldBetweenBatches();
        }
    }

    private void Initialize()
    {
        foreach (var layer in _routeRoot.GetChildren().OfType<Node3D>().Where(child => child is TerrainLayer))
            foreach (var mesh in layer.GetChildren().OfType<MeshInstance3D>()) AddMesh(_terrain, mesh);
        foreach (var mesh in _routeRoot.GetChildren().OfType<MeshInstance3D>()
                     .Where(item => item.Name == "Ground"))
            AddMesh(_fallback, mesh);
        foreach (var layer in _routeRoot.GetChildren().OfType<Node3D>().Where(child => child is VegetationLayer))
            foreach (var mesh in layer.GetChildren().OfType<MeshInstance3D>()) AddMesh(_fallback, mesh);
    }

    public bool TrySample(Vector3 point, out Vector3 ground, out Vector3 normal)
    {
        var cell = Cell(point);
        if (TrySample(_terrain, cell, point, out ground, out normal)) return true;
        return TrySample(_fallback, cell, point, out ground, out normal);
    }

    public static bool IsWithinSlope(Vector3 normal, float maximumDegrees)
    {
        if (!float.IsFinite(normal.Y)) return false;
        var upwardness = Math.Clamp(Math.Abs(normal.Normalized().Y), 0, 1);
        return Math.Acos(upwardness) * 180 / Math.PI <= maximumDegrees;
    }

    private void AddMesh(Dictionary<Vector2I, List<Triangle>> target, MeshInstance3D instance)
    {
        if (instance.Mesh is null) return;
        var faces = instance.Mesh.GetFaces();
        for (var index = 0; index + 2 < faces.Length; index += 3)
        {
            var a = ToRouteRoot(instance, faces[index]);
            var b = ToRouteRoot(instance, faces[index + 1]);
            var c = ToRouteRoot(instance, faces[index + 2]);
            var normal = (b - a).Cross(c - a);
            if (normal.LengthSquared() < 1e-8f) continue;
            normal = normal.Normalized();
            if (normal.Y < 0) normal = -normal;
            var triangle = new Triangle(a, b, c, normal);
            var low = Cell(a.Min(b).Min(c));
            var high = Cell(a.Max(b).Max(c));
            for (var x = low.X; x <= high.X; x++)
            for (var z = low.Y; z <= high.Y; z++)
            {
                var key = new Vector2I(x, z);
                if (!target.TryGetValue(key, out var triangles)) target[key] = triangles = [];
                triangles.Add(triangle);
            }
        }
    }

    private Vector3 ToRouteRoot(MeshInstance3D instance, Vector3 point)
    {
        Node current = instance;
        while (current != _routeRoot)
        {
            if (current is Node3D node3D) point = node3D.Transform * point;
            current = current.GetParent() ?? throw new InvalidOperationException("Terrain mesh is not a child of its route root.");
        }
        return point;
    }

    private static bool TrySample(Dictionary<Vector2I, List<Triangle>> source, Vector2I cell,
        Vector3 point, out Vector3 ground, out Vector3 normal)
    {
        ground = default;
        normal = Vector3.Up;
        if (!source.TryGetValue(cell, out var triangles)) return false;
        var bestY = float.NegativeInfinity;
        foreach (var triangle in triangles)
        {
            var u = triangle.B - triangle.A;
            var v = triangle.C - triangle.A;
            var q = point - triangle.A;
            var determinant = u.X * v.Z - u.Z * v.X;
            if (Math.Abs(determinant) < .00001f) continue;
            var s = (q.X * v.Z - q.Z * v.X) / determinant;
            var t = (u.X * q.Z - u.Z * q.X) / determinant;
            if (s < 0 || t < 0 || s + t > 1) continue;
            var y = triangle.A.Y + s * u.Y + t * v.Y;
            if (y <= bestY) continue;
            bestY = y;
            ground = new Vector3(point.X, y, point.Z);
            normal = triangle.Normal;
        }
        return float.IsFinite(bestY);
    }

    private static Vector2I Cell(Vector3 point) => new(
        Mathf.FloorToInt(point.X / CellSizeMeters), Mathf.FloorToInt(point.Z / CellSizeMeters));
}
