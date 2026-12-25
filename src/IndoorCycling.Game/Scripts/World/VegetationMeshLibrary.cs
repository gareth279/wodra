using System;
using System.Collections.Generic;
using Godot;

/// <summary>Shared procedural plant meshes and small atlas-backed cutout billboards for MultiMesh rendering.</summary>
public static class VegetationMeshLibrary
{
    private static readonly Dictionary<string, Mesh> Meshes = new(StringComparer.Ordinal);

    public static Mesh Get(string kind, bool distant = false)
    {
        var key = $"{kind}:{distant}";
        if (Meshes.TryGetValue(key, out var mesh)) return mesh;
        Meshes[key] = mesh = kind switch
        {
            "pine" or "conifer" => Tree(conifer: true, distant),
            "shrub" or "hedge" => Shrub(distant),
            "fern" => Fern(distant),
            "flax" => GroundPlant(kind, distant),
            "dry-grass" or "tussock" => GroundPlant(kind, distant),
            _ => Tree(conifer: false, distant)
        };
        return mesh;
    }

    public static Color InstanceColor(string kind, ulong seed)
    {
        var palette = kind switch
        {
            "pine" or "conifer" => new[] { new Color(.72f,.78f,.64f), new Color(.80f,.84f,.69f), new Color(.67f,.74f,.59f) },
            "fern" => new[] { new Color(.74f,.81f,.64f), new Color(.82f,.87f,.68f), new Color(.68f,.76f,.58f) },
            "flax" => new[] { new Color(.76f,.82f,.65f), new Color(.84f,.88f,.70f), new Color(.68f,.76f,.57f) },
            "tussock" or "dry-grass" => new[] { new Color(.80f,.77f,.60f), new Color(.86f,.82f,.65f), new Color(.71f,.73f,.54f) },
            "shrub" or "hedge" => new[] { new Color(.72f,.80f,.62f), new Color(.80f,.86f,.66f), new Color(.66f,.74f,.57f) },
            _ => new[] { new Color(.74f,.81f,.64f), new Color(.82f,.87f,.68f), new Color(.67f,.76f,.58f), new Color(.78f,.80f,.61f) }
        };
        var mixed = seed ^ (seed >> 29) ^ (seed << 17);
        mixed *= 0x9E3779B97F4A7C15UL;
        return palette[(int)(mixed % (uint)palette.Length)];
    }

    private static Mesh Tree(bool conifer, bool distant)
        => LeafCards(conifer ? "pine.png" : "broadleaf.png", distant ? 2 : 3,
            conifer ? .86f : 1.10f, 1f);

    private static Mesh Shrub(bool distant)
        => LeafCards("bough.png", distant ? 2 : 4, distant ? .78f : .92f, distant ? .82f : .92f);

    private static Mesh GroundPlant(string kind, bool distant)
    {
        var mesh = new ArrayMesh();
        var leaves = new SurfaceTool();
        leaves.Begin(Mesh.PrimitiveType.Triangles);
        leaves.SetMaterial(new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1
        });
        var count = distant ? 5 : kind == "fern" ? 8 : kind == "flax" ? 9 : 12;
        for (var index = 0; index < count; index++)
        {
            var angle = index * Mathf.Tau / count + .17f * (index % 3);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var length = kind switch
            {
                "fern" => distant ? .66f : .84f,
                "flax" => distant ? .80f : 1.02f,
                "dry-grass" => .64f + .1f * (index % 4),
                _ => .53f + .19f * (index % 5) / 4f
            };
            var spread = kind switch { "fern" => .42f, "flax" => .31f, _ => .45f };
            var width = kind switch { "fern" => .085f, "flax" => .07f, _ => .042f };
            var shade = .80f + .045f * (index % 5);
            var color = kind is "tussock" or "dry-grass"
                ? new Color(shade, shade * .98f, shade * .72f)
                : new Color(shade * .78f, shade, shade * .70f);
            AddCurvedBlade(leaves, direction, length, spread, width, kind == "flax" ? .08f : .015f, color,
                distant ? 2 : 4);
        }
        leaves.Commit(mesh);
        return mesh;
    }

    private static Mesh Fern(bool distant)
        => LeafCards("frond.png", distant ? 2 : 3, distant ? .78f : .82f, distant ? .88f : 1f);

    private static Mesh LeafCards(string textureName, int cardCount, float width, float height)
    {
        var mesh = new ArrayMesh();
        var cards = new SurfaceTool();
        cards.Begin(Mesh.PrimitiveType.Triangles);
        cards.SetMaterial(new StandardMaterial3D
        {
            AlbedoTexture = GD.Load<Texture2D>($"res://Assets/World/VisualStudy/{textureName}"),
            AlbedoColor = new Color(.9f, .94f, .84f),
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = .38f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = .96f
        });
        for (var card = 0; card < cardCount; card++)
        {
            var angle = card * Mathf.Pi / cardCount + .17f * (card % 2);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var offset = direction * (.035f * (card % 2));
            var lowerLeft = offset - side * width * .5f;
            var lowerRight = offset + side * width * .5f;
            var upperLeft = offset + Vector3.Up * height - side * width * .39f + direction * .08f;
            var upperRight = offset + Vector3.Up * height + side * width * .39f + direction * .08f;
            AddTexturedTriangle(cards, lowerLeft, upperRight, lowerRight,
                new Vector2(0, 1), new Vector2(1, 0), new Vector2(1, 1));
            AddTexturedTriangle(cards, lowerLeft, upperLeft, upperRight,
                new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0));
        }
        cards.Commit(mesh);
        return mesh;
    }

    private static void AddTexturedTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c,
        Vector2 uvA, Vector2 uvB, Vector2 uvC)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        tool.SetNormal(normal); tool.SetUV(uvA); tool.AddVertex(a);
        tool.SetNormal(normal); tool.SetUV(uvB); tool.AddVertex(b);
        tool.SetNormal(normal); tool.SetUV(uvC); tool.AddVertex(c);
    }

    private static void AddCurvedBlade(SurfaceTool tool, Vector3 direction, float length, float spread,
        float width, float startY, Color color, int segments)
    {
        var side = direction.Cross(Vector3.Up).Normalized();
        for (var segment = 0; segment < segments; segment++)
        {
            var t0 = (float)segment / segments;
            var t1 = (float)(segment + 1) / segments;
            var c0 = BladeCenter(direction, t0, length, spread, startY);
            var c1 = BladeCenter(direction, t1, length, spread, startY);
            var w0 = width * (1 - t0) * (.55f + .45f * Mathf.Sin(Mathf.Pi * t0));
            var w1 = width * (1 - t1) * (.55f + .45f * Mathf.Sin(Mathf.Pi * t1));
            AddTriangle(tool, c0 - side * w0, c1 - side * w1, c1 + side * w1, Vector3.Up * .45f + direction * .55f, color);
            AddTriangle(tool, c0 - side * w0, c1 + side * w1, c0 + side * w0, Vector3.Up * .45f + direction * .55f, color);
        }
    }

    private static Vector3 BladeCenter(Vector3 direction, float t, float length, float spread, float startY)
    {
        var outward = spread * t * t;
        var rise = startY + length * Mathf.Sin(t * Mathf.Pi * .62f);
        return direction * outward + Vector3.Up * rise;
    }

    private static void AddTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 normal) =>
        AddTriangle(tool, a, b, c, normal, Colors.White);

    private static void AddTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color color)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-8f) return;
        normal = normal.LengthSquared() > 1e-8f ? normal.Normalized() : cross.Normalized();
        if (cross.Dot(normal) < 0) (b, c) = (c, b);
        tool.SetColor(color);
        tool.SetNormal(normal);
        tool.AddVertex(a);
        tool.SetColor(color);
        tool.SetNormal(normal);
        tool.AddVertex(b);
        tool.SetColor(color);
        tool.SetNormal(normal);
        tool.AddVertex(c);
    }
}
