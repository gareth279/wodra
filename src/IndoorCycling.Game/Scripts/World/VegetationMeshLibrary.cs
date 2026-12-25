using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>Original solid, low-poly vegetation meshes shared by every route and graphics tier.</summary>
public enum VegetationDetailTier { Near, Medium, Far }

public static class VegetationMeshLibrary
{
    private static readonly Dictionary<(string Kind, VegetationDetailTier Tier), Mesh> Meshes = new();
    private static readonly Dictionary<(string Kind, int Variant), Mesh> NearTreeMeshes = new();
    private static readonly string[] BroadleafAssets =
    [
        "res://Assets/World/Vegetation/Quaternius/tree-broadleaf-01.glb",
        "res://Assets/World/Vegetation/Quaternius/tree-broadleaf-02.glb",
        "res://Assets/World/Vegetation/Quaternius/tree-broadleaf-03.glb"
    ];
    private static readonly string[] ConiferAssets =
    [
        "res://Assets/World/Vegetation/Quaternius/tree-conifer-01.glb",
        "res://Assets/World/Vegetation/Quaternius/tree-conifer-02.glb"
    ];

    public static int NearTreeVariantCount(string kind) =>
        NormalizeKind(kind) == "conifer" ? ConiferAssets.Length : BroadleafAssets.Length;

    public static int NearTreeVariantIndex(string kind, ulong seed) =>
        (int)(Mix(seed) % (uint)NearTreeVariantCount(kind));

    /// <summary>Detailed, licensed 3D tree mesh used only in the close tree LOD.</summary>
    public static Mesh GetNearTree(string kind, int variant)
    {
        kind = NormalizeKind(kind);
        var assets = kind == "conifer" ? ConiferAssets : BroadleafAssets;
        variant = Math.Abs(variant) % assets.Length;
        var key = (kind, variant);
        if (NearTreeMeshes.TryGetValue(key, out var cached)) return cached;

        var packedScene = GD.Load<PackedScene>(assets[variant]);
        var root = packedScene?.Instantiate();
        if (root is null) return Get(kind, VegetationDetailTier.Near);
        try
        {
            var model = root as MeshInstance3D
                ?? root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                    .OfType<MeshInstance3D>().FirstOrDefault();
            if (model?.Mesh is null) return Get(kind, VegetationDetailTier.Near);
            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D sourceMaterial) continue;
                var material = sourceMaterial.Duplicate() as BaseMaterial3D ?? sourceMaterial;
                var sourceTransparency = sourceMaterial.Transparency;
                var isFoliage = sourceTransparency != BaseMaterial3D.TransparencyEnum.Disabled
                    || sourceMaterial.ResourceName.Contains("leaf", StringComparison.OrdinalIgnoreCase);
                if (sourceTransparency != BaseMaterial3D.TransparencyEnum.Disabled)
                {
                    material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                    // The source trees use blended, antialiased leaf atlases. A low
                    // cutout threshold keeps their fine edges and avoids large gaps.
                    material.AlphaScissorThreshold = .20f;
                }
                if (isFoliage)
                {
                    var foliageTint = kind == "conifer"
                        ? new Color(.70f, .78f, .66f)
                        : new Color(.66f, .76f, .60f);
                    var sourceAlbedo = material.AlbedoColor;
                    material.AlbedoColor = new Color(sourceAlbedo.R * foliageTint.R,
                        sourceAlbedo.G * foliageTint.G, sourceAlbedo.B * foliageTint.B, sourceAlbedo.A);
                    material.BacklightEnabled = true;
                    material.Backlight = kind == "conifer"
                        ? new Color(.10f, .14f, .08f)
                        : new Color(.12f, .15f, .08f);
                }
                material.Roughness = 1f;
                material.Metallic = 0f;
                material.CullMode = BaseMaterial3D.CullModeEnum.Back;
                mesh.SurfaceSetMaterial(surface, material);
            }
            NearTreeMeshes.Add(key, mesh);
            return mesh;
        }
        finally { root.Free(); }
    }

    public static Mesh Get(string kind, bool distant = false) =>
        Get(kind, distant ? VegetationDetailTier.Far : VegetationDetailTier.Near);

    public static Mesh Get(string kind, VegetationDetailTier tier)
    {
        kind = NormalizeKind(kind);
        var key = (kind, tier);
        if (Meshes.TryGetValue(key, out var mesh)) return mesh;
        mesh = kind switch
        {
            "pine" or "conifer" => Tree(conifer: true, tier),
            "broadleaf" => Tree(conifer: false, tier),
            "shrub" or "hedge" => Shrub(tier),
            "fern" => Fern(tier),
            "cabbage" => CabbageTree(tier),
            "flax" => Rosette("flax", tier),
            "dry-grass" or "tussock" => Grass(kind, tier),
            _ => Tree(conifer: false, tier)
        };
        Meshes.Add(key, mesh);
        return mesh;
    }

    public static Color InstanceColor(string kind, ulong seed)
    {
        var palette = NormalizeKind(kind) switch
        {
            // Procedural meshes already carry their own vertex colours. Instance
            // colours are gentle variation multipliers; dark palette values here
            // were multiplying the leaf albedo twice and made the medium/far tree
            // LODs nearly black under ambient occlusion.
            "pine" or "conifer" => new[] { new Color(.50f, .62f, .46f), new Color(.57f, .68f, .50f), new Color(.46f, .58f, .41f) },
            "fern" => new[] { new Color(.52f, .64f, .43f), new Color(.58f, .68f, .48f), new Color(.47f, .59f, .40f) },
            "flax" or "cabbage" => new[] { new Color(.51f, .63f, .42f), new Color(.58f, .69f, .47f), new Color(.46f, .58f, .38f) },
            "tussock" => new[] { new Color(.76f, .66f, .43f), new Color(.84f, .74f, .48f), new Color(.68f, .60f, .39f) },
            "dry-grass" => new[] { new Color(.72f, .66f, .47f), new Color(.80f, .73f, .52f), new Color(.65f, .60f, .42f) },
            "shrub" or "hedge" => new[] { new Color(.52f, .64f, .44f), new Color(.59f, .69f, .49f), new Color(.47f, .59f, .41f) },
            "broadleaf" => new[] { new Color(.52f, .64f, .44f), new Color(.60f, .70f, .50f), new Color(.48f, .60f, .40f), new Color(.55f, .62f, .44f) },
            _ => new[] { new Color(.52f, .64f, .44f), new Color(.59f, .69f, .49f), new Color(.47f, .59f, .41f), new Color(.55f, .62f, .44f) }
        };
        var mixed = Mix(seed);
        var color = palette[(int)(mixed % (uint)palette.Length)];
        var value = .91f + ((mixed >> 9) & 15) / 100f;
        return new Color(color.R * value, color.G * value, color.B * value, 1);
    }

    private static string NormalizeKind(string kind) => kind.Trim().ToLowerInvariant() switch
    {
        "pine" or "conifer" => "conifer",
        "broadleaf" or "tree" => "broadleaf",
        "shrub" or "hedge" => "shrub",
        "fern" => "fern",
        "cabbage" => "cabbage",
        "flax" => "flax",
        "dry-grass" => "dry-grass",
        "tussock" => "tussock",
        _ => "broadleaf"
    };

    private static Mesh Tree(bool conifer, VegetationDetailTier tier)
    {
        var tool = NewSurface();
        var brown = new Color(.86f, .57f, .38f);
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(0, conifer ? .97f : .55f, 0),
            conifer ? .052f : .058f, conifer ? .012f : .025f, 7, brown);
        if (conifer)
        {
            var (sections, sides) = tier switch
            {
                VegetationDetailTier.Near => (5, 8),
                VegetationDetailTier.Medium => (4, 7),
                _ => (3, 6)
            };
            for (var section = 0; section < sections; section++)
            {
                var t = (float)section / Math.Max(1, sections - 1);
                var bottom = .12f + t * .43f;
                var top = Math.Min(.98f, bottom + (tier == VegetationDetailTier.Far ? .40f : .45f));
                var radius = .43f * (1 - t * .61f);
                AddConeSection(tool, bottom, radius, top, radius * .43f, sides,
                    new Color(.79f + .025f * (section % 2), .85f, .70f + .025f * (section % 3)));
            }
        }
        else
        {
            if (tier == VegetationDetailTier.Far)
            {
                // A compact, softly uneven canopy reads as a vegetation mass at
                // range. Near and medium tiers provide the recognizable branching
                // silhouette, so this remains inexpensive at the horizon.
                AddEllipsoid(tool, new Vector3(0, .73f, 0), new Vector3(.46f, .40f, .45f),
                    7, 4, new Color(.82f, .87f, .73f), 1);
                AddEllipsoid(tool, new Vector3(-.23f, .83f, .08f), new Vector3(.25f, .29f, .27f),
                    6, 3, new Color(.80f, .85f, .70f), 2);
                AddEllipsoid(tool, new Vector3(.22f, .65f, -.08f), new Vector3(.27f, .27f, .25f),
                    6, 3, new Color(.85f, .89f, .75f), 3);
            }
            else
            {
                // Offset crown lobes break the single round "lollipop" outline.
                // This stays solid geometry, so it has no billboard overdraw.
                var detailed = tier == VegetationDetailTier.Near;
                var parts = detailed ? 5 : 4;
                var centres = new[]
                {
                    new Vector3(0, .77f, 0),
                    new Vector3(-.21f, .66f, -.04f),
                    new Vector3(.18f, .88f, .10f),
                    new Vector3(-.02f, 1.02f, -.13f),
                    new Vector3(.08f, .69f, -.18f)
                };
                var radii = new[]
                {
                    new Vector3(.40f, .39f, .39f),
                    new Vector3(.30f, .29f, .28f),
                    new Vector3(.31f, .30f, .29f),
                    new Vector3(.28f, .27f, .28f),
                    new Vector3(.25f, .24f, .25f)
                };
                for (var i = 0; i < parts; i++)
                    AddEllipsoid(tool, centres[i], radii[i], detailed ? 8 : 7, detailed ? 5 : 4,
                        new Color(.82f + .025f * (i % 3), .87f + .015f * (i % 2), .73f + .02f * (i % 4)),
                        (ulong)i + 1);
            }
        }
        return tool.Commit();
    }

    private static Mesh Shrub(VegetationDetailTier tier)
    {
        var tool = NewSurface();
        var (sprigs, segments, rings) = tier switch
        {
            VegetationDetailTier.Near => (7, 6, 4),
            VegetationDetailTier.Medium => (5, 5, 3),
            _ => (4, 5, 3)
        };
        for (var index = 0; index < sprigs; index++)
        {
            var angle = index * Mathf.Tau / sprigs + .21f * (index % 3);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var root = new Vector3(0, .06f, 0);
            var tip = direction * (.20f + .025f * (index % 3))
                + Vector3.Up * (.42f + .055f * (index % 4));
            AddTaperedCylinder(tool, root, tip, .018f, .008f, 4, new Color(.44f, .32f, .20f));

            // Small separated leaf clusters retain a broad shrub silhouette while
            // avoiding the repeated oversized oval masses of the previous mesh.
            for (var leaf = 0; leaf < 3; leaf++)
            {
                var offset = leaf switch
                {
                    0 => Vector3.Zero,
                    1 => side * (.075f + .01f * (index % 2)) - direction * .025f,
                    _ => -side * (.07f + .012f * (index % 3)) + direction * .035f
                };
                var center = tip + offset + Vector3.Up * (leaf == 0 ? .015f : -.035f);
                var width = .105f + .012f * ((index + leaf) % 3);
                AddEllipsoid(tool, center, new Vector3(width, .105f + .01f * (leaf % 2), width * .74f),
                    segments, rings,
                    new Color(.76f + .025f * ((index + leaf) % 3), .83f + .02f * (index % 2),
                        .61f + .02f * ((index + 2 * leaf) % 4)),
                    (ulong)(index * 3 + leaf + 6));
            }
        }
        return tool.Commit();
    }

    private static Mesh Fern(VegetationDetailTier tier)
    {
        var tool = NewSurface();
        var (fronds, leafPairs) = tier switch
        {
            VegetationDetailTier.Near => (8, 8),
            VegetationDetailTier.Medium => (6, 6),
            _ => (4, 4)
        };
        for (var frond = 0; frond < fronds; frond++)
        {
            var angle = frond * Mathf.Tau / fronds + .12f * (frond % 3);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var length = .66f + .11f * (frond % 3);
            var spread = .19f + .10f * (frond % 4) / 3f;
            var prior = FrondPoint(direction, 0, length, spread);
            for (var segment = 1; segment <= 4; segment++)
            {
                var t = segment / 4f;
                var next = FrondPoint(direction, t, length, spread);
                AddTaperedCylinder(tool, prior, next, .011f * (1 - t * .42f), .007f * (1 - t * .3f), 4,
                    new Color(.83f, .62f, .40f));
                prior = next;
            }
            for (var leaf = 1; leaf <= leafPairs; leaf++)
            {
                var t = .14f + .77f * leaf / (leafPairs + 1f);
                var root = FrondPoint(direction, t, length, spread);
                var leafLength = (.17f + .045f * (frond % 3)) * (1 - .52f * t);
                for (var sign = -1; sign <= 1; sign += 2)
                {
                    // A narrow triangle read as a bare rachis at ride distance.
                    // Use a small, tapered blade with enough width to catch light.
                    var leafletWidth = .068f * (1 - .68f * t);
                    var bladeStart = root + direction * leafletWidth;
                    var bladeEnd = root + side * sign * leafLength
                        + direction * (.045f * (1 - t)) + Vector3.Up * .035f;
                    var bladeFarEdge = bladeEnd + direction * leafletWidth * .28f;
                    var colourVariation = .025f * ((leaf + frond) % 3);
                    AddTwoSidedQuad(tool, root - direction * leafletWidth, bladeStart,
                        bladeEnd, bladeFarEdge,
                        new Color(.76f + colourVariation, .84f + colourVariation, .64f + colourVariation));
                }
            }
        }
        return tool.Commit();
    }

    private static Vector3 FrondPoint(Vector3 direction, float t, float length, float spread) =>
        direction * (spread * t * t) + Vector3.Up * (.12f + length * Mathf.Sin(t * Mathf.Pi * .57f));

    private static Mesh CabbageTree(VegetationDetailTier tier)
    {
        var tool = NewSurface();
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(0, .78f, 0), .065f, .035f, 7,
            new Color(.88f, .58f, .37f));
        var count = tier switch { VegetationDetailTier.Near => 12, VegetationDetailTier.Medium => 8, _ => 5 };
        var segments = tier == VegetationDetailTier.Near ? 5 : 3;
        for (var leaf = 0; leaf < count; leaf++)
        {
            var angle = leaf * Mathf.Tau / count + .09f * (leaf % 4);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var priorA = new Vector3(0, .74f, 0);
            var priorB = priorA + side * .025f;
            for (var segment = 1; segment <= segments; segment++)
            {
                var t = segment / (float)segments;
                var center = direction * (.46f * t) + Vector3.Up * (.75f + .18f * Mathf.Sin(t * Mathf.Pi * .82f) - .18f * t);
                var width = .027f * (1 - t * .76f) * (.9f + .1f * (leaf % 3));
                var left = center - side * width;
                var right = center + side * width;
                AddTwoSidedQuad(tool, priorA, priorB, left, right,
                    new Color(.92f + .025f * (leaf % 4), .96f, .84f + .025f * (segment % 3)));
                priorA = left;
                priorB = right;
            }
        }
        return tool.Commit();
    }

    private static Mesh Rosette(string kind, VegetationDetailTier tier)
    {
        var tool = NewSurface();
        var count = tier switch { VegetationDetailTier.Near => 13, VegetationDetailTier.Medium => 9, _ => 5 };
        var segments = tier == VegetationDetailTier.Near ? 4 : 3;
        for (var leaf = 0; leaf < count; leaf++)
        {
            var angle = leaf * Mathf.Tau / count + .16f * (leaf % 3);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var length = kind == "flax" ? .88f : .74f + .09f * (leaf % 3);
            var spread = kind == "flax" ? .34f : .27f;
            var priorA = new Vector3(0, .07f, 0);
            var priorB = priorA + side * .035f;
            for (var segment = 1; segment <= segments; segment++)
            {
                var t = segment / (float)segments;
                var center = direction * (spread * t * t) + Vector3.Up * (.06f + length * Mathf.Sin(t * Mathf.Pi * .58f));
                var width = (kind == "flax" ? .042f : .031f) * (1 - t * .88f) * (.88f + .12f * (leaf % 4));
                var left = center - side * width;
                var right = center + side * width;
                AddTwoSidedQuad(tool, priorA, priorB, left, right,
                    new Color(.91f + .025f * (leaf % 3), .96f, .84f + .03f * (segment % 3)));
                priorA = left;
                priorB = right;
            }
        }
        return tool.Commit();
    }

    private static Mesh Grass(string kind, VegetationDetailTier tier)
    {
        var tool = NewSurface();
        var blades = tier switch { VegetationDetailTier.Near => 13, VegetationDetailTier.Medium => 8, _ => 5 };
        var segments = tier == VegetationDetailTier.Near ? 3 : 2;
        for (var blade = 0; blade < blades; blade++)
        {
            var angle = blade * Mathf.Tau / blades + .24f * (blade % 3);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var height = kind == "dry-grass" ? .37f + .10f * (blade % 4) : .55f + .15f * (blade % 5) / 4f;
            var reach = kind == "dry-grass" ? .18f : .28f;
            var priorA = Vector3.Zero;
            var priorB = side * .024f;
            for (var segment = 1; segment <= segments; segment++)
            {
                var t = segment / (float)segments;
                var center = direction * (reach * t * t) + Vector3.Up * (height * Mathf.Sin(t * Mathf.Pi * .60f));
                var width = .026f * (1 - t * .88f);
                var left = center - side * width;
                var right = center + side * width;
                var shade = .84f + .04f * (blade % 4);
                var tint = kind == "dry-grass"
                    ? new Color(shade + .06f, shade, shade * .77f)
                    : new Color(shade + .10f, shade + .06f, shade * .78f);
                AddTwoSidedQuad(tool, priorA, priorB, left, right, tint);
                priorA = left;
                priorB = right;
            }
        }
        return tool.Commit();
    }

    private static SurfaceTool NewSurface()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetMaterial(new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            Roughness = 1f
        });
        return tool;
    }

    private static void AddEllipsoid(SurfaceTool tool, Vector3 center, Vector3 radii,
        int segments, int rings, Color tint, ulong seed)
    {
        Vector3 Point(float latitude, float longitude)
        {
            var irregular = 1f + .045f * Mathf.Sin(longitude * 3 + (float)(seed % 11))
                + .025f * Mathf.Cos(longitude * 5 + latitude * 2);
            return center + new Vector3(
                Mathf.Cos(latitude) * Mathf.Cos(longitude) * radii.X * irregular,
                Mathf.Sin(latitude) * radii.Y * (1 + .025f * Mathf.Sin(longitude * 4)),
                Mathf.Cos(latitude) * Mathf.Sin(longitude) * radii.Z * irregular);
        }
        Vector3 Normal(Vector3 point) => new(
            (point.X - center.X) / Math.Max(.001f, radii.X * radii.X),
            (point.Y - center.Y) / Math.Max(.001f, radii.Y * radii.Y),
            (point.Z - center.Z) / Math.Max(.001f, radii.Z * radii.Z));
        for (var row = 0; row < rings; row++)
        {
            var lat0 = -.5f * Mathf.Pi + Mathf.Pi * row / rings;
            var lat1 = -.5f * Mathf.Pi + Mathf.Pi * (row + 1) / rings;
            for (var column = 0; column < segments; column++)
            {
                var lon0 = Mathf.Tau * column / segments;
                var lon1 = Mathf.Tau * (column + 1) / segments;
                var p00 = Point(lat0, lon0); var p01 = Point(lat0, lon1);
                var p10 = Point(lat1, lon0); var p11 = Point(lat1, lon1);
                var variation = .93f + .035f * ((row + column + (int)seed) % 3);
                var color = new Color(tint.R * variation, tint.G * variation, tint.B * variation, 1);
                AddTriangle(tool, p00, p10, p11, Normal(p00), Normal(p10), Normal(p11), color);
                AddTriangle(tool, p00, p11, p01, Normal(p00), Normal(p11), Normal(p01), color);
            }
        }
    }

    private static void AddConeSection(SurfaceTool tool, float bottomY, float bottomRadius,
        float topY, float topRadius, int segments, Color color)
    {
        var seed = bottomY * 13.7f;
        Vector3 Ring(float angle, float y, float radius) => new(
            Mathf.Cos(angle) * radius * (1 + .055f * Mathf.Sin(angle * 3 + seed)), y,
            Mathf.Sin(angle) * radius * (1 + .055f * Mathf.Sin(angle * 3 + seed)));
        for (var segment = 0; segment < segments; segment++)
        {
            var a0 = Mathf.Tau * segment / segments + seed * .08f;
            var a1 = Mathf.Tau * (segment + 1) / segments + seed * .08f;
            var b0 = Ring(a0, bottomY, bottomRadius); var b1 = Ring(a1, bottomY, bottomRadius);
            var t0 = Ring(a0, topY, topRadius); var t1 = Ring(a1, topY, topRadius);
            var n0 = new Vector3(Mathf.Cos(a0), .16f, Mathf.Sin(a0));
            var n1 = new Vector3(Mathf.Cos(a1), .16f, Mathf.Sin(a1));
            AddTriangle(tool, b0, b1, t1, n0, n1, n1, color);
            AddTriangle(tool, b0, t1, t0, n0, n1, n0, color);
        }
    }

    private static void AddTaperedCylinder(SurfaceTool tool, Vector3 start, Vector3 end,
        float startRadius, float endRadius, int segments, Color color)
    {
        var axis = (end - start).Normalized();
        if (axis.LengthSquared() < .001f) return;
        var reference = Mathf.Abs(axis.Dot(Vector3.Up)) < .92f ? Vector3.Up : Vector3.Right;
        var x = axis.Cross(reference).Normalized();
        var z = axis.Cross(x).Normalized();
        for (var segment = 0; segment < segments; segment++)
        {
            var angle0 = Mathf.Tau * segment / segments;
            var angle1 = Mathf.Tau * (segment + 1) / segments;
            var radial0 = x * Mathf.Cos(angle0) + z * Mathf.Sin(angle0);
            var radial1 = x * Mathf.Cos(angle1) + z * Mathf.Sin(angle1);
            var a = start + radial0 * startRadius; var b = start + radial1 * startRadius;
            var c = end + radial1 * endRadius; var d = end + radial0 * endRadius;
            AddTriangle(tool, a, b, c, radial0, radial1, radial1, color);
            AddTriangle(tool, a, c, d, radial0, radial1, radial0, color);
        }
    }

    private static void AddTwoSidedQuad(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTwoSidedTriangle(tool, a, b, c, color);
        AddTwoSidedTriangle(tool, b, d, c, color);
    }

    private static void AddTwoSidedTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        if (normal.LengthSquared() < .001f) return;
        AddTriangle(tool, a, b, c, normal, color);
        AddTriangle(tool, c, b, a, -normal, color);
    }

    private static void AddTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c,
        Vector3 normal, Color color) => AddTriangle(tool, a, b, c, normal, normal, normal, color);

    private static void AddTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c,
        Vector3 normalA, Vector3 normalB, Vector3 normalC, Color color)
    {
        var face = (b - a).Cross(c - a);
        if (face.LengthSquared() < 1e-8f) return;
        if (face.Dot(normalA + normalB + normalC) < 0)
        {
            (b, c) = (c, b);
            (normalB, normalC) = (normalC, normalB);
        }
        tool.SetColor(color); tool.SetNormal(normalA.Normalized()); tool.AddVertex(a);
        tool.SetColor(color); tool.SetNormal(normalB.Normalized()); tool.AddVertex(b);
        tool.SetColor(color); tool.SetNormal(normalC.Normalized()); tool.AddVertex(c);
    }

    private static ulong Mix(ulong value)
    {
        value ^= value >> 30; value *= 0xBF58476D1CE4E5B9UL;
        value ^= value >> 27; value *= 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }
}
