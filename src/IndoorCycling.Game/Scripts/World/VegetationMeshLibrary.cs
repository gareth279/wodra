using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>Original solid, low-poly vegetation meshes shared by every route and graphics tier.</summary>
public enum VegetationDetailTier { Near, Medium, Far }

public static class VegetationMeshLibrary
{
    private static readonly Dictionary<(string Kind, VegetationDetailTier Tier, int Variant), Mesh> Meshes = new();
    private static readonly Dictionary<(string Kind, int Variant), Mesh> NearTreeMeshes = new();
    private static readonly Dictionary<(string Kind, VegetationDetailTier Tier, int Variant), Mesh>
        EnvironmentalStudyTrees = new();
    private const string EnvironmentalBroadleafAtlas =
        "res://Assets/World/Vegetation/Wodra/woodland-leaf-clusters.png";
    private const string EnvironmentalDrylandTussockAtlas =
        "res://Assets/World/Vegetation/Wodra/central-dry-tussock-20261230.png";
    private const string EnvironmentalPolyHavenBroadleafLods =
        "res://Assets/World/Vegetation/PolyHaven/tree-small-02-variants-alpha-mask-lods.glb";
    private const string EnvironmentalQuaterniusWoodlandLods =
        "res://Assets/World/Vegetation/QuaterniusMegaKit/woodland-trees-wodra-lods.glb";
    private const string EnvironmentalFoliageShaderPath =
        "res://Assets/World/VisualStudy/foliage_matte.gdshader";
    private const string EnvironmentalFernAtlas =
        "res://Assets/World/VisualStudy/frond.png";
    private static Shader? _environmentalFoliageShader;
    private const int EnvironmentalWoodlandBroadleafVariantCount = 8;
    private const string WoodlandLeavesGreen =
        "res://Assets/World/Vegetation/Wodra/woodland-leaves-green.png";
    private const string WoodlandLeavesOlive =
        "res://Assets/World/Vegetation/Wodra/woodland-leaves-olive.png";
    private static readonly Dictionary<(string Kind, VegetationDetailTier Tier, int Variant, bool Dryland), Mesh> EnvironmentalStudyGrass = new();
    private static readonly Dictionary<(VegetationDetailTier Tier, int Variant, bool Dryland), Mesh> EnvironmentalStudyShrubs = new();
    private static readonly Dictionary<(VegetationDetailTier Tier, int Variant), Mesh> EnvironmentalStudyFerns = new();
    private static readonly Dictionary<(VegetationDetailTier Tier, int Variant), Mesh>
        EnvironmentalStudyRocks = new();
    private static readonly Dictionary<(string Kind, int Variant), Mesh> NearPlantMeshes = new();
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
    private static readonly string[] BroadleafStudyLodAssets =
    [
        "res://Assets/World/Vegetation/ToolbenchForest/round_large-wodra-lods.glb",
        "res://Assets/World/Vegetation/ToolbenchForest/round_medium-wodra-lods.glb"
    ];
    private static readonly string[] ConiferStudyLodAssets =
    [
        "res://Assets/World/Vegetation/ToolbenchForest/pine_tall-wodra-lods.glb",
        "res://Assets/World/Vegetation/ToolbenchForest/pine_medium-wodra-lods.glb"
    ];
    private static readonly string[] BroadleafPilotLodAssets =
    [
        "res://Assets/World/Vegetation/Quaternius/tree-broadleaf-01-wodra-lods.glb",
        "res://Assets/World/Vegetation/Quaternius/tree-broadleaf-02-wodra-lods.glb",
        "res://Assets/World/Vegetation/Quaternius/tree-broadleaf-03-wodra-lods.glb"
    ];
    private static readonly string[] ConiferPilotLodAssets =
    [
        "res://Assets/World/Vegetation/Quaternius/tree-conifer-01-wodra-lods.glb",
        "res://Assets/World/Vegetation/Quaternius/tree-conifer-02-wodra-lods.glb"
    ];
    private static readonly string[] GrazedTussockLodAssets =
    [
        "res://Assets/World/Vegetation/Tevy/GrazedTussock/grazed-grass-tussock-lod0.glb",
        "res://Assets/World/Vegetation/Tevy/GrazedTussock/grazed-grass-tussock-lod1.glb",
        "res://Assets/World/Vegetation/Tevy/GrazedTussock/grazed-grass-tussock-lod2.glb"
    ];
    private static readonly string[] KayKitBroadleafAssets =
    [
        "res://Assets/World/Vegetation/KayKitForest/Tree_1_A_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_1_B_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_1_C_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_2_A_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_2_B_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_2_C_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_2_D_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_2_E_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_3_A_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_3_B_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_3_C_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_4_A_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_4_B_Color1.gltf",
        "res://Assets/World/Vegetation/KayKitForest/Tree_4_C_Color1.gltf"
    ];
    private const string WodraLowPolyTreePalette =
        "res://Assets/World/Vegetation/LowPolyTreeSampler/woodland-palette.png";
    private static readonly string[] LowPolyBroadleafAssets =
    [
        "res://Assets/World/Vegetation/LowPolyTreeSampler/Tree_Oak_M_01.glb",
        "res://Assets/World/Vegetation/LowPolyTreeSampler/Tree_Birch_Twin_M_01.glb"
    ];
    private static readonly string[] LowPolyConiferAssets =
    [
        "res://Assets/World/Vegetation/LowPolyTreeSampler/Tree_Pine_M_01.glb",
        "res://Assets/World/Vegetation/LowPolyTreeSampler/Tree_Spruce_S_01.glb"
    ];
    private static readonly Dictionary<string, string[]> PlantAssets = new(StringComparer.Ordinal)
    {
        ["fern"] = ["", "", "", ""],
        // WODRA's original matte shrub meshes keep near, medium and far
        // silhouettes consistent. Imported source bushes were evaluated but
        // their colour and twig shapes did not hold together across lighting.
        ["shrub"] = ["", "", "", ""],
        ["field-bush"] = ["", "", "", ""],
        // The CC0 source grass tufts read as oversized agave leaves at rider
        // distance. Keep this family in WODRA's clustered procedural meshes.
        ["tussock"] = ["", "", "", "", "", ""],
        ["dry-grass"] = ["", "", "", ""],
        ["rock"] = ["Rock_Medium_1", "Rock_Medium_2", "Rock_Medium_3"]
    };

    public static int NearTreeVariantCount(string kind) =>
        NormalizeKind(kind) switch
        {
            "conifer" => ConiferAssets.Length,
            "poplar" => 4,
            "broadleaf" or "cabbage" => BroadleafAssets.Length,
            _ => BroadleafAssets.Length
        };

    public static int NearTreeVariantIndex(string kind, ulong seed) =>
        (int)(Mix(seed) % (uint)NearTreeVariantCount(kind));

    public static int EnvironmentalStudyTreeVariantCount(string kind) => NormalizeKind(kind) switch
    {
        "broadleaf" => EnvironmentalWoodlandBroadleafVariantCount,
        "conifer" => ConiferPilotLodAssets.Length,
        _ => 4
    };

    public static int EnvironmentalStudyTreeVariantIndex(string kind, ulong seed) =>
        (int)(Mix(seed) % (uint)EnvironmentalStudyTreeVariantCount(kind));

    /// <summary>Muted deterministic regional colour variation for study trees.</summary>
    public static Color EnvironmentalStudyTreeColor(string kind, ulong seed, bool dryland = false)
    {
        var normalized = NormalizeKind(kind);
        var hash = Mix(seed);
        var variation = .92f + ((hash >> 9) & 255) / 3187.5f;
        var tint = dryland
            ? normalized == "conifer"
                ? new Color(.78f, .81f, .70f)
                : new Color(.78f, .78f, .63f)
            : normalized == "conifer"
            ? new Color(.96f, .98f, .91f)
            : normalized == "poplar"
                ? new Color(.97f, .95f, .87f)
                : new Color(.96f, .98f, .91f);
        // Tree meshes already carry a regional palette. Instance colours only
        // make small, correlated shifts; a second dark tint made shaded foliage
        // read almost black and amplified the brightness gap between sources.
        var palette = ((hash >> 24) % 5UL) switch
        {
            0 when normalized == "broadleaf" => new Color(.95f, .92f, .83f),
            1 when normalized == "broadleaf" => new Color(.90f, .97f, .86f),
            2 when normalized == "conifer" => new Color(.91f, .97f, .96f),
            _ => new Color(1f, 1f, 1f)
        };
        return new Color(tint.R * variation * palette.R, tint.G * variation * palette.G,
            tint.B * variation * palette.B, 1);
    }

    public static Color EnvironmentalStudyFoliageColor(string kind, ulong seed, bool dryland = false)
    {
        var variation = .94f + ((Mix(seed) >> 11) & 31) / 516f;
        var tint = NormalizeKind(kind) switch
        {
            // Environmental meshes carry their own regional vertex palettes.
            // The former .74-.79 multiplier darkened every authored colour a
            // second time, making shrubs look like nearly black stone clumps.
            // Keep instance tint close to neutral and let the seed provide the
            // small differences between specimens.
            "fern" => new Color(.91f, .94f, .82f),
            "shrub" when dryland => new Color(.88f, .88f, .81f),
            "field-bush" when dryland => new Color(.88f, .87f, .80f),
            "shrub" => new Color(.90f, .93f, .82f),
            "field-bush" => new Color(.88f, .91f, .80f),
            "flax" or "cabbage" => new Color(.90f, .92f, .84f),
            // Rocks and fallen timber share the foliage MultiMesh path for
            // batching, but must keep mineral and bark hues rather than the
            // generic green foliage tint.
            "rock" => dryland ? new Color(.98f, .95f, .90f) : new Color(.94f, .94f, .91f),
            "fallen-log" => new Color(.92f, .82f, .68f),
            // Keep the authored straw/olive vertex colours intact. The old
            // second warm tint pushed dry grass toward pale cream in sun.
            "dry-grass" => dryland ? new Color(.86f, .88f, .78f) : new Color(.94f, .92f, .84f),
            "tussock" => dryland ? new Color(.88f, .89f, .79f) : new Color(.94f, .92f, .82f),
            _ => new Color(.90f, .92f, .82f)
        };
        return new Color(tint.R * variation, tint.G * variation, tint.B * variation, 1);
    }

    public static int PlantVariantCount(string kind) =>
        PlantAssets.TryGetValue(NormalizeKind(kind), out var assets) ? assets.Length : 1;

    public static int EnvironmentalStudyPlantVariantCount(string kind) =>
        NormalizeKind(kind) switch
        {
            // Ground-cover silhouettes are inexpensive, so keep six distinct
            // growth forms in the pilot to break up repeated tussock ribbons.
            // Shrubs stay at three to limit batch count around the rideable view.
            "tussock" or "dry-grass" => 6,
            "shrub" or "field-bush" => 3,
            "fern" => 4,
            _ => PlantVariantCount(kind)
        };

    public static bool UsesImportedNearAsset(string kind) =>
        PlantAssets.TryGetValue(NormalizeKind(kind), out var assets)
        && assets.Length > 0 && assets.All(asset => !string.IsNullOrWhiteSpace(asset));

    /// <summary>Study-only dry tussock mesh with tiered geometry and deterministic silhouette variants.</summary>
    public static Mesh GetEnvironmentalStudyPlant(string kind, VegetationDetailTier tier,
        bool dryland = false)
    {
        var variant = 0;
        var variantSeparator = kind.LastIndexOf('#');
        if (variantSeparator > 0 && int.TryParse(kind[(variantSeparator + 1)..], out var parsedVariant))
        {
            variant = parsedVariant;
            kind = kind[..variantSeparator];
        }
        kind = NormalizeKind(kind);
        if (kind is "shrub" or "field-bush")
        {
            variant = Math.Abs(variant) % EnvironmentalStudyPlantVariantCount(kind);
            var shrubKey = (tier, variant, dryland);
            if (EnvironmentalStudyShrubs.TryGetValue(shrubKey, out var shrubCached)) return shrubCached;
            var shrub = EnvironmentalShrub(tier, variant, dryland);
            EnvironmentalStudyShrubs.Add(shrubKey, shrub);
            GD.Print($"[VegetationAsset] kind=shrub tier={tier} variant={variant} source=WODRA-procedural-all-lods " +
                $"triangles={shrub.GetFaces().Length / 3} bounds={shrub.GetAabb()}");
            return shrub;
        }
        if (kind == "fern")
        {
            variant = Math.Abs(variant) % 8;
            var fernKey = (tier, variant);
            if (EnvironmentalStudyFerns.TryGetValue(fernKey, out var fernCached)) return fernCached;
            // Frond cards still read as flat leaves from the moving camera.
            // Use the original opaque, compound-frond mesh at every tier: its
            // tapered pinnae keep the fern silhouette, avoid alpha overdraw,
            // and hold the same shape language through LOD transitions.
            var fern = EnvironmentalFern(tier, variant);
            EnvironmentalStudyFerns.Add(fernKey, fern);
            GD.Print($"[VegetationAsset] kind=fern tier={tier} variant={variant} source=WODRA-opaque-3D-frond-LOD " +
                $"triangles={fern.GetFaces().Length / 3} bounds={fern.GetAabb()}");
            return fern;
        }
        if (kind == "rock") return GetEnvironmentalStudyRock(tier, variant);
        if (kind is not ("tussock" or "dry-grass")) return Get(kind, tier);
        variant = Math.Abs(variant) % EnvironmentalStudyPlantVariantCount(kind);
        var key = (kind, tier, variant, dryland);
        if (EnvironmentalStudyGrass.TryGetValue(key, out var cached)) return cached;
        // Keep the original WODRA curved, V-section blades at riding distance.
        // The wider flat quads tested in the first dryland pass read as flax
        // rosettes at normal camera height. A compact opaque mass remains the
        // cheap far tier.
        var mesh = dryland
            ? tier == VegetationDetailTier.Far
                ? EnvironmentalGrassMass(kind, variant, dryland: true)
                : kind == "tussock"
                    ? EnvironmentalTussock(tier, variant, dryland: true)
                    : EnvironmentalDryGrass(tier, variant, dryland: true)
            : tier == VegetationDetailTier.Far
                ? EnvironmentalGrassMass(kind, variant, dryland)
                : kind == "tussock"
                    ? EnvironmentalTussock(tier, variant, dryland)
                    : EnvironmentalDryGrass(tier, variant, dryland);
        EnvironmentalStudyGrass.Add(key, mesh);
        GD.Print($"[VegetationAsset] kind={kind} tier={tier} variant={variant} " +
            $"source={(dryland ? tier == VegetationDetailTier.Far ? "WODRA-opaque-far-mass" : "WODRA-curved-blade-procedural" : tier == VegetationDetailTier.Far ? "WODRA-opaque-far-mass" : "WODRA-procedural") } " +
            $"triangles={mesh.GetFaces().Length / 3} bounds={mesh.GetAabb()}");
        return mesh;
    }

    /// <summary>Original WODRA fern fronds arranged as low-overdraw radial cards.</summary>
    private static Mesh EnvironmentalTexturedFern(VegetationDetailTier tier, int variant)
    {
        var atlas = GD.Load<Texture2D>(EnvironmentalFernAtlas);
        if (atlas is null)
        {
            GD.PushWarning($"[VegetationAsset] fern atlas unavailable: {EnvironmentalFernAtlas}; using procedural fallback");
            return EnvironmentalFern(tier, variant);
        }

        var random = new Random(unchecked((int)Mix((ulong)(variant * 997 + 0xF31))));
        var count = tier switch
        {
            VegetationDetailTier.Near => 13,
            VegetationDetailTier.Medium => 10,
            _ => 6
        };
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        var heightVariation = (variant % 4) switch { 0 => .92f, 1 => 1.04f, 2 => .86f, _ => 1.12f };
        var widthVariation = (variant % 3) switch { 0 => .96f, 1 => 1.08f, _ => .88f };
        for (var frond = 0; frond < count; frond++)
        {
            var angle = Mathf.Tau * frond / count + variant * .37f
                + Range(random, -.18f, .18f);
            // The source atlas depicts a complete fern frond. Full metre-wide
            // cards read as oversized leaves at rider height, so the shared
            // clump uses slimmer, shorter fronds and a few more overlapping
            // silhouettes to retain the fern character.
            var height = Range(random, .58f, .76f) * heightVariation;
            var width = height * Range(random, .27f, .38f) * widthVariation;
            var lean = Range(random, .11f, .24f) * height;
            var rootRadius = Range(random, .035f, .13f);
            var tintValue = Range(random, .85f, .96f);
            var tint = new Color(tintValue, tintValue * Range(random, .96f, 1.02f),
                tintValue * Range(random, .82f, .94f));
            AddEnvironmentalFernCard(tool, angle, rootRadius, width, height, lean, tint);
        }
        tool.GenerateNormals();
        var mesh = tool.Commit();
        var shader = GD.Load<Shader>(EnvironmentalFoliageShaderPath);
        if (shader is null)
        {
            GD.PushWarning($"[VegetationAsset] foliage shader unavailable: {EnvironmentalFoliageShaderPath}; using procedural fern fallback");
            return EnvironmentalFern(tier, variant);
        }
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("foliage_texture", atlas);
        material.SetShaderParameter("palette_tint", new Vector3(.84f, .89f, .76f));
        material.SetShaderParameter("saturation", .12f);
        material.SetShaderParameter("cutout_threshold", .28f);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    private static void AddEnvironmentalFernCard(SurfaceTool tool, float angle, float rootRadius,
        float width, float height, float lean, Color tint)
    {
        var radial = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
        var tangent = new Vector3(-radial.Z, 0, radial.X);
        var center = radial * rootRadius;
        var a = center - tangent * (width * .5f);
        var b = center + tangent * (width * .5f);
        var c = b + Vector3.Up * height + radial * lean;
        var d = a + Vector3.Up * height + radial * lean;
        var vertices = new[] { a, b, c, a, c, d, b, a, d, b, d, c };
        var uvs = new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0),
            new Vector2(0, 1), new Vector2(1, 0), new Vector2(0, 0),
            new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0),
            new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0)
        };
        for (var index = 0; index < vertices.Length; index++)
        {
            tool.SetColor(tint);
            tool.SetUV(uvs[index]);
            tool.AddVertex(vertices[index]);
        }
    }

    /// <summary>Original opaque, wind-swept dryland blades with tiered geometry.</summary>
    private static Mesh EnvironmentalProceduralDrylandTuft(string kind, VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 6;
        var tussock = kind == "tussock";
        var seed = unchecked((ulong)(variant * 0x45D9F3B + (tussock ? 0x7153 : 0x2B67)));
        var random = new Random(unchecked((int)Mix(seed)));
        var tool = NewSurface();
        var bladeCount = tier switch
        {
            VegetationDetailTier.Near => tussock ? 32 : 24,
            VegetationDetailTier.Medium => tussock ? 20 : 16,
            _ => tussock ? 8 : 6
        };
        var palette = (variant % 6) switch
        {
            0 => (new Color(.48f, .43f, .31f), new Color(.32f, .35f, .28f)),
            1 => (new Color(.51f, .44f, .31f), new Color(.34f, .36f, .27f)),
            2 => (new Color(.46f, .43f, .32f), new Color(.31f, .35f, .29f)),
            3 => (new Color(.50f, .43f, .30f), new Color(.33f, .35f, .26f)),
            4 => (new Color(.47f, .44f, .33f), new Color(.30f, .34f, .28f)),
            _ => (new Color(.49f, .44f, .32f), new Color(.33f, .36f, .28f))
        };
        // A compact crown at ground level makes the silhouette read as a
        // clump of tussock blades instead of a handful of spikes on bare soil.
        AddEllipsoid(tool, new Vector3(0, .036f, 0), new Vector3(.12f, .040f, .11f),
            tier == VegetationDetailTier.Near ? 8 : 6, 3,
            palette.Item1.Lerp(palette.Item2, .58f).Lightened(.04f), (ulong)(variant * 127 + 211));
        var height = tussock ? .72f : .50f;
        var wind = new Vector2(MathF.Cos(variant * .73f + .41f), MathF.Sin(variant * .73f + .41f)) * .12f;
        for (var blade = 0; blade < bladeCount; blade++)
        {
            var angle = Mathf.Tau * blade / bladeCount + Range(random, -.42f, .42f);
            var outward = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var cross = new Vector3(-outward.Y, 0, outward.X);
            var rootRadius = Range(random, .015f, .10f);
            var root = new Vector3(outward.X * rootRadius, 0, outward.Y * rootRadius);
            var lean = outward * Range(random, .16f, tussock ? .38f : .30f) + wind;
            var bladeHeight = height * Range(random, .72f, 1.22f);
            var bladeWidth = Range(random, tussock ? .026f : .016f, tussock ? .050f : .032f);
            var segments = tier switch
            {
                VegetationDetailTier.Near => 3,
                VegetationDetailTier.Medium => 2,
                _ => 1
            };
            var shade = .82f + .18f * random.NextSingle();
            var dry = palette.Item1 * shade;
            var olive = palette.Item2 * (.90f + .18f * random.NextSingle());
            for (var segment = 0; segment < segments; segment++)
            {
                var t0 = segment / (float)segments;
                var t1 = (segment + 1f) / segments;
                var curve0 = t0 * t0 * (.68f + .42f * t0);
                var curve1 = t1 * t1 * (.68f + .42f * t1);
                var centre0 = root + new Vector3(lean.X * curve0, bladeHeight * t0, lean.Y * curve0);
                var centre1 = root + new Vector3(lean.X * curve1, bladeHeight * t1, lean.Y * curve1);
                var width0 = bladeWidth * (1f - .88f * t0);
                var width1 = bladeWidth * (1f - .88f * t1);
                var a = centre0 - cross * width0;
                var b = centre0 + cross * width0;
                var c = centre1 + cross * width1;
                var d = centre1 - cross * width1;
                AddDrylandBladeQuad(tool, a, b, c, d, segment == 0 ? olive : dry);
            }
        }

        tool.GenerateNormals();
        var mesh = tool.Commit();
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            BacklightEnabled = false,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            MetallicSpecular = 0f,
            Roughness = 1f,
            Metallic = 0f
        });
        return mesh;
    }

    private static void AddDrylandBladeQuad(SurfaceTool tool, Vector3 a, Vector3 b,
        Vector3 c, Vector3 d, Color colour)
    {
        foreach (var point in new[] { a, b, c, a, c, d, c, b, a, d, c, a })
        {
            tool.SetColor(colour);
            tool.AddVertex(point);
        }
    }

    /// <summary>Legacy cutout-card source retained for A/B asset studies.</summary>
    private static Mesh EnvironmentalDrylandTuft(string kind, VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 6;
        var tussock = kind == "tussock";
        var atlas = GD.Load<Texture2D>(EnvironmentalDrylandTussockAtlas);
        if (atlas is null)
        {
            GD.PushWarning($"[VegetationAsset] dryland tussock atlas unavailable: {EnvironmentalDrylandTussockAtlas}; using WODRA procedural fallback");
            return tussock ? EnvironmentalTussock(tier, variant, true)
                : EnvironmentalDryGrass(tier, variant, true);
        }

        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        var tint = variant switch
        {
            0 => new Color(.76f, .78f, .66f),
            1 => new Color(.82f, .78f, .62f),
            2 => new Color(.72f, .77f, .66f),
            3 => new Color(.84f, .80f, .68f),
            4 => new Color(.75f, .72f, .60f),
            _ => new Color(.80f, .78f, .68f)
        };
        var windAngle = variant * .39f + .17f * MathF.Sin(variant * 1.31f);
        var widthScale = variant switch { 1 => .92f, 2 => 1.09f, 3 => .97f, 4 => 1.14f, 5 => .86f, _ => 1f };
        var heightScale = variant switch { 1 => .91f, 2 => 1.04f, 3 => .86f, 4 => 1.10f, 5 => .97f, _ => 1f };
        var planeCount = tier switch
        {
            VegetationDetailTier.Near => 5,
            VegetationDetailTier.Medium => 3,
            _ => 2
        };
        var spread = tussock ? .76f : .56f;
        var height = (tussock ? .62f : .45f) * heightScale;
        for (var plane = 0; plane < planeCount; plane++)
        {
            var angle = windAngle + Mathf.Pi * plane / planeCount;
            var axis = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var offset = new Vector3(MathF.Cos(angle + .8f), 0,
                MathF.Sin(angle + .8f)) * (.018f * (plane - (planeCount - 1) * .5f));
            AddEnvironmentalTussockCard(tool, offset, axis, spread * widthScale, height, tint);
        }
        tool.GenerateNormals();
        var mesh = tool.Commit();
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            AlbedoTexture = atlas,
            AlbedoColor = new Color(.76f, .78f, .68f),
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = .30f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            BacklightEnabled = false,
            Roughness = 1f,
            Metallic = 0f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
        });
        return mesh;
    }

    private static void AddEnvironmentalTussockCard(SurfaceTool tool, Vector3 center,
        Vector3 horizontalAxis, float width, float height, Color tint)
    {
        var half = horizontalAxis.Normalized() * (width * .5f);
        var bottomLeft = center - half;
        var bottomRight = center + half;
        var topLeft = bottomLeft + Vector3.Up * height;
        var topRight = bottomRight + Vector3.Up * height;
        var vertices = new[]
        {
            bottomLeft, bottomRight, topRight, bottomLeft, topRight, topLeft,
            bottomRight, bottomLeft, topLeft, bottomRight, topLeft, topRight
        };
        var uvs = new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0),
            new Vector2(0, 1), new Vector2(1, 0), new Vector2(0, 0),
            new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0),
            new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0)
        };
        for (var index = 0; index < vertices.Length; index++)
        {
            tool.SetColor(tint);
            tool.SetUV(uvs[index]);
            tool.AddVertex(vertices[index]);
        }
    }

    private static Mesh EnvironmentalGrazedTussock(string kind, VegetationDetailTier tier, int variant)
    {
        var path = GrazedTussockLodAssets[tier switch
        {
            VegetationDetailTier.Near => 0,
            VegetationDetailTier.Medium => 1,
            _ => 2
        }];
        var packedScene = GD.Load<PackedScene>(path);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.PushWarning($"[VegetationAsset] licensed dry-tussock asset unavailable: {path}; using WODRA mesh");
            return tier == VegetationDetailTier.Far
                ? EnvironmentalGrassMass(kind, variant, true)
                : kind == "tussock" ? EnvironmentalTussock(tier, variant, true)
                    : EnvironmentalDryGrass(tier, variant, true);
        }

        try
        {
            var model = root as MeshInstance3D
                ?? root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                    .OfType<MeshInstance3D>().FirstOrDefault();
            if (model?.Mesh is null)
            {
                GD.PushWarning($"[VegetationAsset] no mesh in licensed dry-tussock asset: {path}; using WODRA mesh");
                return tier == VegetationDetailTier.Far
                    ? EnvironmentalGrassMass(kind, variant, true)
                    : kind == "tussock" ? EnvironmentalTussock(tier, variant, true)
                        : EnvironmentalDryGrass(tier, variant, true);
            }

            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            var assetTransform = Transform3D.Identity;
            for (Node? cursor = model; cursor is Node3D node; cursor = node.GetParent())
            {
                assetTransform = node.Transform * assetTransform;
                if (cursor == root) break;
            }
            mesh = BakeMeshTransform(mesh, assetTransform);
            var paletteTint = variant switch
            {
                1 => new Color(.93f, .88f, .75f),
                2 => new Color(.86f, .89f, .76f),
                _ => new Color(.96f, .91f, .78f)
            };
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D source) continue;
                var material = source.Duplicate() as BaseMaterial3D ?? source;
                var sourceColor = material.AlbedoColor;
                material.AlbedoColor = new Color(sourceColor.R * paletteTint.R,
                    sourceColor.G * paletteTint.G, sourceColor.B * paletteTint.B, sourceColor.A);
                // The authored alpha is a leaf cutout. Scissoring retains its
                // shape and avoids the blended-card overdraw that becomes costly
                // when the clustered grass field overlaps.
                if (material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled)
                {
                    material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                    material.AlphaScissorThreshold = .38f;
                    material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                }
                material.Roughness = .96f;
                material.Metallic = 0f;
                mesh.SurfaceSetMaterial(surface, material);
            }
            GD.Print($"[VegetationAssetInspect] kind={kind} tier={tier} variant={variant} " +
                $"source=Tevy-CC0-Grazed-Tussock path={path} surfaces={mesh.GetSurfaceCount()} " +
                $"triangles={mesh.GetFaces().Length / 3} bounds={mesh.GetAabb()}");
            return mesh;
        }
        finally { root.Free(); }
    }

    /// <summary>Original, tiered tree meshes used by bounded environmental studies.</summary>
    public static Mesh GetNearTree(string kind, int variant)
    {
        kind = NormalizeKind(kind);
        if (kind == "poplar")
        {
            variant = Math.Abs(variant) % NearTreeVariantCount(kind);
            var poplarKey = (kind, variant);
            if (NearTreeMeshes.TryGetValue(poplarKey, out var poplarCached)) return poplarCached;
            var poplar = Poplar(VegetationDetailTier.Near, variant);
            NearTreeMeshes.Add(poplarKey, poplar);
            return poplar;
        }
        var assets = kind == "conifer" ? ConiferAssets : BroadleafAssets;
        // Non-asset families (for example cabbage trees) share the broadleaf
        // source array but can have a wider procedural variation range. Clamp
        // again to the selected asset family before indexing or caching.
        variant = Math.Abs(variant) % assets.Length;
        var key = (kind, variant);
        if (NearTreeMeshes.TryGetValue(key, out var cached)) return cached;
        var packedScene = GD.Load<PackedScene>(assets[variant]);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.Print($"[VegetationTreeAsset] kind={kind} variant={variant} source=procedural-fallback " +
                $"reason=unavailable path={assets[variant]}");
            return Get(kind, VegetationDetailTier.Near);
        }
        try
        {
            var model = root as MeshInstance3D
                ?? root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                    .OfType<MeshInstance3D>().FirstOrDefault();
            if (model?.Mesh is null)
            {
                GD.Print($"[VegetationTreeAsset] kind={kind} variant={variant} source=procedural-fallback " +
                    $"reason=no-mesh path={assets[variant]}");
                return Get(kind, VegetationDetailTier.Near);
            }
            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D sourceMaterial) continue;
                var material = sourceMaterial.Duplicate() as BaseMaterial3D ?? sourceMaterial;
                if (sourceMaterial.Transparency != BaseMaterial3D.TransparencyEnum.Disabled)
                {
                    // Preserve the glTF material's imported transparency mode.
                    // AlphaDepthPrePass is Godot's representation of the source
                    // BLEND material; converting it to scissor removes its
                    // feathered leaf edge and changes the creator's silhouette.
                    material.Transparency = sourceMaterial.Transparency;
                    material.AlphaScissorThreshold = sourceMaterial.AlphaScissorThreshold;
                }
                var isFoliage = sourceMaterial.ResourceName.Contains("leaf", StringComparison.OrdinalIgnoreCase)
                    || sourceMaterial.Transparency != BaseMaterial3D.TransparencyEnum.Disabled;
                GD.Print($"[VegetationMaterialInspect] kind={kind} variant={variant} surface={surface} " +
                    $"name={sourceMaterial.ResourceName} transparency={sourceMaterial.Transparency} " +
                    $"albedo={sourceMaterial.AlbedoColor} texture={sourceMaterial.AlbedoTexture?.ResourcePath} " +
                    $"foliageClassified={isFoliage}");
                if (isFoliage)
                {
        var foliageTint = kind == "conifer"
            ? new Color(.60f, .67f, .51f)
            : new Color(.63f, .69f, .52f);
                    var sourceAlbedo = material.AlbedoColor;
                    material.AlbedoColor = new Color(sourceAlbedo.R * foliageTint.R,
                        sourceAlbedo.G * foliageTint.G, sourceAlbedo.B * foliageTint.B, sourceAlbedo.A);
                    // The source atlases are already saturated. Strong backlight
                    // plus the route's neutral outdoor fill washed them toward
                    // lime on Compatibility, so keep the leaf material opaque,
                    // matte and two-sided with no extra transmitted-light term.
                    material.BacklightEnabled = sourceMaterial.BacklightEnabled;
                    material.CullMode = sourceMaterial.CullMode;
                }
                else
                {
                    // Quaternius' warm bark atlas renders peach under WODRA's
                    // sun and reads like an overexposed trunk. Neutral brown
                    // remapping retains its texture detail and avoids the orange
                    // cast without changing the redistributed source texture.
                    var barkTint = kind == "conifer"
                        ? new Color(.60f, .60f, .55f)
                        : new Color(.62f, .59f, .51f);
                    var sourceAlbedo = material.AlbedoColor;
                    material.AlbedoColor = new Color(sourceAlbedo.R * barkTint.R,
                        sourceAlbedo.G * barkTint.G, sourceAlbedo.B * barkTint.B, sourceAlbedo.A);
                }
                material.Roughness = 1f;
                material.Metallic = 0f;
                mesh.SurfaceSetMaterial(surface, material);
            }
            NearTreeMeshes.Add(key, mesh);
            GD.Print($"[VegetationTreeAsset] kind={kind} variant={variant} source=Quaternius-CC0 " +
                $"path={assets[variant]} surfaces={mesh.GetSurfaceCount()} bounds={mesh.GetAabb()}");
            return mesh;
        }
        finally { root.Free(); }
    }

    /// <summary>
    /// Bounded Alpha.101 art studies use licensed, prepared broadleaf and
    /// conifer LODs at rider and medium distance, with compact opaque WODRA
    /// silhouettes beyond the point where leaf cards resolve.
    /// Production routes keep their existing shared meshes until the pilot has
    /// passed visual review.
    /// </summary>
    public static Mesh GetEnvironmentalStudyTree(string kind, VegetationDetailTier tier, int variant)
    {
        kind = NormalizeKind(kind);
        variant = Math.Abs(variant) % EnvironmentalStudyTreeVariantCount(kind);
        var key = (kind, tier, variant);
        if (EnvironmentalStudyTrees.TryGetValue(key, out var cached)) return cached;
        var mesh = kind switch
        {
            // Use the CC0 prepared tree LODs with WODRA's matte, two-sided
            // alpha-scissor material. The first procedural crowns read as
            // faceted pom-poms from the riding camera; the prepared models have
            // clearer branching and canopy silhouettes without blended-alpha
            // overdraw.
            "broadleaf" or "conifer" => EnvironmentalQuaterniusTree(kind, tier, variant),
            "poplar" => Poplar(tier, variant),
            "cabbage" => EnvironmentalCabbageTree(tier, variant),
            _ => Tree(conifer: false, tier, variant)
        };
        if (kind is "poplar" or "cabbage")
            ApplyEnvironmentalTreeMaterial(mesh);
        EnvironmentalStudyTrees[key] = mesh;
        var source = kind switch
        {
            "broadleaf" or "conifer" => "Quaternius-CC0-matte-alpha-scissor-LOD",
            _ => "WODRA-procedural"
        };
        GD.Print($"[VegetationTreeAsset] kind={kind} tier={tier} variant={variant} " +
            $"source={source} " +
            $"baseTriangles={mesh.GetFaces().Length / 3} bounds={mesh.GetAabb()}");
        return mesh;
    }

    /// <summary>Original low-cost broadleaf forms authored for the WODRA outdoor palette.</summary>
    private static Mesh EnvironmentalWodraBroadleaf(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % EnvironmentalStudyTreeVariantCount("broadleaf");
        var random = new Random(unchecked((int)Mix((ulong)(variant * 1301 + 0x3A17))));
        var tool = NewSurface();
        var trunk = (variant % 4) switch
        {
            0 => new Color(.29f, .20f, .13f),
            1 => new Color(.32f, .23f, .15f),
            2 => new Color(.26f, .19f, .14f),
            _ => new Color(.31f, .22f, .14f)
        };
        var canopy = (variant % 5) switch
        {
            0 => new Color(.27f, .37f, .25f),
            1 => new Color(.29f, .38f, .27f),
            2 => new Color(.25f, .34f, .24f),
            3 => new Color(.28f, .38f, .28f),
            _ => new Color(.27f, .36f, .23f)
        };
        var spread = (variant % 5) switch
        {
            1 => .37f,
            2 => .42f,
            3 => .35f,
            4 => .40f,
            _ => .38f
        };
        var crownHeight = (variant % 5) switch
        {
            1 => .48f,
            2 => .45f,
            3 => .51f,
            4 => .46f,
            _ => .49f
        };
        var trunkTop = (variant % 4) switch { 0 => .55f, 1 => .59f, 2 => .52f, _ => .57f };
        var leanAngle = variant * 1.71f + Range(random, -.24f, .24f);
        var lean = new Vector2(MathF.Cos(leanAngle), MathF.Sin(leanAngle))
            * Range(random, .018f, .052f);
        var sides = tier == VegetationDetailTier.Near ? 7 : 6;
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(lean.X * .32f, trunkTop, lean.Y * .32f),
            tier == VegetationDetailTier.Near ? .021f : .019f, .0055f, sides, trunk);

        // Short tapered limbs support the crown without the thick exposed
        // branch lattice seen in the imported MegaKit trees.
        var branchCount = tier == VegetationDetailTier.Near ? 6 : tier == VegetationDetailTier.Medium ? 5 : 3;
        var branchTips = new List<Vector3>(branchCount);
        for (var branch = 0; branch < branchCount; branch++)
        {
            var angle = Mathf.Tau * branch / branchCount + variant * .37f
                + Range(random, -.22f, .22f);
            var startY = Range(random, .38f, .48f);
            var branchReach = spread * Range(random, .34f, .58f);
            var tip = new Vector3(lean.X + MathF.Cos(angle) * branchReach,
                Range(random, .57f, .79f), lean.Y + MathF.Sin(angle) * branchReach);
            AddTaperedCylinder(tool,
                new Vector3(lean.X * .22f, startY, lean.Y * .22f), tip,
                .006f, .0018f, tier == VegetationDetailTier.Near ? 5 : 4,
                trunk.Lightened(.035f * (branch % 3)));
            branchTips.Add(tip);
        }

        var crownCentre = new Vector3(lean.X * .42f, .77f, lean.Y * .42f);
        AddIrregularBroadleafCrown(tool, crownCentre, spread, crownHeight, variant, tier, canopy);
        AddBroadleafLeafSprays(tool, random, crownCentre, spread, crownHeight, variant, tier, canopy,
            branchTips);

        var mesh = tool.Commit();
        ApplyEnvironmentalTreeMaterial(mesh);
        return mesh;
    }

    /// <summary>
    /// Overlapping, uneven foliage masses give the leaf sprays a continuous
    /// crown silhouette without the flat lower edge of a lathed umbrella.
    /// Small variation in position, scale and tone breaks up the round puffs
    /// used in the first procedural tree study.
    /// </summary>
    private static void AddIrregularBroadleafCrown(SurfaceTool tool, Vector3 centre,
        float spread, float crownHeight, int variant, VegetationDetailTier tier, Color baseColour)
    {
        var random = new Random(unchecked((int)Mix((ulong)(variant * 1907 + (int)tier * 31 + 0x7651))));
        var lobeCount = tier switch
        {
            VegetationDetailTier.Near => 30,
            VegetationDetailTier.Medium => 18,
            _ => 9
        };
        for (var lobe = 0; lobe < lobeCount; lobe++)
        {
            // Sample an ellipsoidal crown volume with irregular radii. Keeping
            // the lobes smaller than the crown lets them merge into one canopy
            // at riding distance while retaining a broken silhouette nearby.
            var vertical = Range(random, -.78f, .78f);
            var angle = random.NextSingle() * Mathf.Tau + variant * .31f;
            var radial = MathF.Sqrt(Math.Max(.02f, 1f - vertical * vertical))
                * Range(random, .18f, .83f);
            var position = centre + new Vector3(
                MathF.Cos(angle) * spread * radial,
                vertical * crownHeight * .47f,
                MathF.Sin(angle) * spread * radial);
            var size = Range(random, .82f, 1.22f);
            var xRadius = spread * Range(random, .15f, .24f) * size;
            var zRadius = spread * Range(random, .14f, .23f) * size;
            var yRadius = crownHeight * Range(random, .085f, .145f) * size;
            var tone = Range(random, .89f, 1.025f);
            var colour = new Color(baseColour.R * tone, baseColour.G * tone,
                baseColour.B * (tone + Range(random, -.012f, .018f)));
            var segments = tier == VegetationDetailTier.Near ? 7 : 6;
            AddEllipsoid(tool, position, new Vector3(xRadius, yRadius, zRadius),
                segments, tier == VegetationDetailTier.Near ? 4 : 3, colour,
                (ulong)(variant * 733 + lobe * 29 + 0x4B1));
        }
    }

    /// <summary>Small opaque leaf sprays add a readable edge to the crown without alpha overdraw.</summary>
    private static void AddBroadleafLeafSprays(SurfaceTool tool, Random random, Vector3 centre,
        float spread, float crownHeight, int variant, VegetationDetailTier tier, Color baseColour,
        IReadOnlyList<Vector3> branchTips)
    {
        var sprayCount = tier switch
        {
            VegetationDetailTier.Near => 88,
            VegetationDetailTier.Medium => 48,
            _ => 18
        };
        var leavesPerSpray = tier == VegetationDetailTier.Near ? 6 : tier == VegetationDetailTier.Medium ? 5 : 3;
        for (var spray = 0; spray < sprayCount; spray++)
        {
            var angle = random.NextSingle() * Mathf.Tau + variant * .19f;
            var vertical = Range(random, -.92f, .92f);
            var profile = MathF.Sqrt(Math.Max(.035f, 1f - vertical * vertical));
            var radius = spread * profile * MathF.Sqrt(random.NextSingle()) * Range(random, .28f, 1.02f);
            var root = centre + new Vector3(MathF.Cos(angle) * radius,
                vertical * crownHeight * .48f + Range(random, -.018f, .018f),
                MathF.Sin(angle) * radius);
            if (branchTips.Count > 0)
                root = root.Lerp(branchTips[spray % branchTips.Count], .12f);
            var outward = new Vector3(MathF.Cos(angle), Range(random, .02f, .52f),
                MathF.Sin(angle)).Normalized();
            var side = Vector3.Up.Cross(outward).Normalized();
            if (side.LengthSquared() < .001f) side = Vector3.Right;
            for (var leaf = 0; leaf < leavesPerSpray; leaf++)
            {
                var fan = Range(random, -.78f, .78f);
                var leafAxis = (outward.Rotated(Vector3.Up, fan) * .72f
                    + Vector3.Up * Range(random, .16f, .67f)).Normalized();
                var leafSide = (side.Rotated(leafAxis, Range(random, -.7f, .7f))).Normalized();
                // Tree meshes are unit-height and instance-scaled to 5.5–16 m.
                // Earlier 3–4.6 cm unit-mesh leaves therefore became 0.17–0.74 m
                // broad leaves in the rendered tree. This range keeps foliage
                // fragments close to plausible leaf scale after tree scaling.
                var length = tier switch
                {
                    VegetationDetailTier.Near => Range(random, .010f, .017f),
                    VegetationDetailTier.Medium => Range(random, .012f, .020f),
                    _ => Range(random, .016f, .026f)
                };
                var width = length * Range(random, .30f, .43f);
                var tip = root + leafAxis * length;
                var middle = root.Lerp(tip, .52f) + leafSide * Range(random, -.14f, .14f) * width;
                var tone = .92f + .07f * ((spray + leaf + variant) % 5) / 4f;
                var leafColour = new Color(baseColour.R * tone,
                    baseColour.G * (tone + .015f), baseColour.B * (tone + .005f));
                AddTwoSidedTriangle(tool, root, middle + leafSide * width, tip, leafColour);
                AddTwoSidedTriangle(tool, tip, middle - leafSide * width, root,
                    leafColour.Darkened(.055f));
            }
        }
    }

    /// <summary>Original opaque silhouettes for distant woodland where leaf cards no longer resolve.</summary>
    private static Mesh EnvironmentalForestMass(string kind, int variant)
    {
        variant = Math.Abs(variant) % EnvironmentalStudyTreeVariantCount(kind);
        var random = new Random(unchecked((int)Mix((ulong)(variant * 977 + (kind == "conifer" ? 613 : 137)))));
        var tool = NewSurface();
        var bark = new Color(.31f, .25f, .19f);
        // Distant tree masses are viewed as overlapping silhouettes. A thick
        // central stem survives as a visible pole at 100 m and makes each tree
        // look like a low-poly street lamp, so keep only a narrow scaffold.
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(0, .79f, 0), .026f, .009f, 7, bark);

        if (kind == "conifer")
        {
            var green = new Color(.25f, .36f, .30f);
            var shade = new Color(.22f, .32f, .27f);
            AddConeSection(tool, .18f, .31f, .98f, .012f, 9, green.Lightened(.035f));
            AddConeSection(tool, .42f, .25f, 1.00f, .006f, 9, shade.Lightened(.025f));
            AddConeSection(tool, .63f, .19f, 1.00f, 0f, 8, green.Lightened(.055f));
        }
        else
        {
            var palettes = WoodlandBroadleafPalette;
            var crown = palettes[variant % palettes.Length];
            var width = variant switch { 1 => .36f, 2 => .43f, 3 => .39f, _ => .40f };
            var height = variant switch { 1 => .30f, 2 => .24f, 4 => .28f, _ => .27f };
            var lobeCount = variant switch { 2 => 6, 3 => 4, _ => 5 };
            AddEllipsoid(tool, new Vector3(0, .77f, 0),
                new Vector3(width * .76f, height * 1.10f, width * .70f), 10, 5,
                crown.Lightened(.035f), (ulong)(variant * 71 + 1));
            for (var lobe = 0; lobe < lobeCount; lobe++)
            {
                var angle = Mathf.Tau * lobe / lobeCount + variant * .41f
                    + Range(random, -.28f, .28f);
                var radius = width * Range(random, .34f, .52f);
                var centre = new Vector3(MathF.Cos(angle) * radius,
                    .73f + Range(random, -.09f, .10f), MathF.Sin(angle) * radius);
                var lobeScale = Range(random, .82f, 1.16f);
                var tint = (lobe % 3) switch
                {
                    0 => crown,
                    1 => crown.Darkened(.035f),
                    _ => crown.Lightened(.025f)
                };
                AddEllipsoid(tool, centre,
                    new Vector3(width * .56f * lobeScale, height * .82f * lobeScale,
                        width * .50f * lobeScale), 8, 4, tint,
                    (ulong)(variant * 131 + lobe * 17 + 9));
            }
        }

        var mesh = tool.Commit();
        GD.Print($"[VegetationTreeAsset] kind={kind} tier=Far variant={variant} " +
            $"source=WODRA-opaque-forest-mass triangles={mesh.GetFaces().Length / 3} bounds={mesh.GetAabb()}");
        return mesh;
    }

    private static readonly Color[] WoodlandBroadleafPalette =
    [
        new(.27f, .35f, .24f),
        new(.29f, .37f, .25f),
        new(.26f, .34f, .24f),
        new(.28f, .36f, .26f),
        new(.30f, .35f, .23f),
        new(.27f, .34f, .25f),
        new(.30f, .38f, .26f),
        new(.28f, .37f, .24f)
    ];

    /// <summary>Original opaque multi-cluster broadleaf tree used by the woodland pilot.</summary>
    private static Mesh EnvironmentalWoodlandBroadleaf(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % EnvironmentalWoodlandBroadleafVariantCount;
        var random = new Random(unchecked((int)Mix((ulong)(variant * 1301 + 0x3A17))));
        var tool = NewSurface();
        var bark = (variant % 4) switch
        {
            0 => new Color(.27f, .20f, .15f),
            1 => new Color(.30f, .22f, .16f),
            2 => new Color(.25f, .19f, .15f),
            _ => new Color(.29f, .21f, .16f)
        };
        var canopy = WoodlandBroadleafPalette[variant];
        var shape = variant switch
        {
            0 => (widthX: .38f, widthZ: .33f, baseY: .45f, height: .46f, leanX: -.045f, leanZ: .020f, upper: .92f),
            1 => (widthX: .31f, widthZ: .39f, baseY: .43f, height: .50f, leanX: .020f, leanZ: -.050f, upper: .88f),
            2 => (widthX: .42f, widthZ: .35f, baseY: .53f, height: .35f, leanX: .055f, leanZ: .008f, upper: .82f),
            3 => (widthX: .34f, widthZ: .41f, baseY: .46f, height: .44f, leanX: -.025f, leanZ: .046f, upper: .89f),
            4 => (widthX: .40f, widthZ: .32f, baseY: .48f, height: .40f, leanX: .034f, leanZ: .028f, upper: .86f),
            5 => (widthX: .32f, widthZ: .36f, baseY: .41f, height: .51f, leanX: -.018f, leanZ: -.038f, upper: .91f),
            _ => (widthX: .37f, widthZ: .38f, baseY: .49f, height: .39f, leanX: .044f, leanZ: -.015f, upper: .84f)
        };
        var branchCount = tier == VegetationDetailTier.Near ? 5 : 4;
        var treeTop = shape.baseY + shape.height * shape.upper;
        AddTaperedCylinder(tool, Vector3.Zero,
            new Vector3(shape.leanX * .42f, treeTop, shape.leanZ * .42f),
            tier == VegetationDetailTier.Near ? .038f : .034f, .006f,
            tier == VegetationDetailTier.Near ? 9 : 7, bark);

        var branchTips = new Vector3[branchCount];
        for (var branch = 0; branch < branchCount; branch++)
        {
            var angle = Mathf.Tau * branch / branchCount + variant * .47f
                + Range(random, -.34f, .34f);
            var branchStartY = shape.baseY - Range(random, .075f, .16f);
            var reach = Range(random, .56f, .82f);
            var tip = new Vector3(
                shape.leanX + MathF.Cos(angle) * shape.widthX * reach,
                shape.baseY + shape.height * Range(random, .50f, .83f),
                shape.leanZ + MathF.Sin(angle) * shape.widthZ * reach);
            AddTaperedCylinder(tool,
                new Vector3(shape.leanX * .18f, branchStartY, shape.leanZ * .18f),
                tip, .009f, .002f, tier == VegetationDetailTier.Near ? 5 : 4,
                bark.Lightened(.018f * (branch % 3)));
            branchTips[branch] = tip;
        }

        // Model the canopy as a loose crown of smaller, overlapping foliage
        // clumps. The previous single lathed canopy shell produced flat, uniform
        // umbrella silhouettes at normal ride distance. Staggered clumps retain
        // volume and leave small gaps where branch structure can show through.
        var near = tier == VegetationDetailTier.Near;
        var clumpCount = near ? 16 : 10;
        for (var clump = 0; clump < clumpCount; clump++)
        {
            // Three deliberately uneven crown bands avoid a ball or cone outline.
            var band = clump % 3;
            var bandIndex = clump / 3;
            var bandCount = band switch { 0 => near ? 6 : 4, 1 => near ? 5 : 3, _ => near ? 5 : 3 };
            var angle = Mathf.Tau * bandIndex / bandCount + variant * .37f
                + band * .73f + Range(random, -.42f, .42f);
            var radial = band switch
            {
                0 => Range(random, .36f, .54f),
                1 => Range(random, .48f, .69f),
                _ => Range(random, .20f, .38f)
            };
            var bandY = band switch
            {
                0 => Range(random, .18f, .37f),
                1 => Range(random, .44f, .69f),
                _ => Range(random, .75f, .93f)
            };
            var radialX = MathF.Cos(angle) * shape.widthX * radial;
            var radialZ = MathF.Sin(angle) * shape.widthZ * radial;
            var centre = new Vector3(shape.leanX * bandY + radialX,
                shape.baseY + shape.height * bandY,
                shape.leanZ * bandY + radialZ);
            var branchIndex = clump % branchTips.Length;
            if (band != 2) centre = centre.Lerp(branchTips[branchIndex], .10f);
            var lobeScale = Range(random, .84f, 1.18f);
            var canopyTint = ((clump + variant) % 5) switch
            {
                0 => canopy.Darkened(.060f),
                1 => canopy.Darkened(.025f),
                2 => canopy,
                3 => canopy.Lightened(.018f),
                _ => canopy.Lightened(.032f)
            };
            var xRadius = shape.widthX * Range(random, .28f, .39f) * lobeScale;
            var zRadius = shape.widthZ * Range(random, .28f, .40f) * lobeScale;
            var yRadius = shape.height * Range(random, .24f, .34f) * lobeScale;
            AddEllipsoid(tool, centre, new Vector3(xRadius, yRadius, zRadius),
                near ? 8 : 6, near ? 4 : 3, canopyTint,
                (ulong)(variant * 733 + clump * 29 + 0x4B1));
        }
        return tool.Commit();
    }

    private static void AddIrregularBroadleafCrown(SurfaceTool tool, float widthX, float widthZ,
        float baseY, float height, Vector2 lean, int segments, int variant, Color palette)
    {
        ReadOnlySpan<float> ringHeights = stackalloc float[] { 0f, .13f, .34f, .61f, .84f, 1f };
        ReadOnlySpan<float> ringWidths = stackalloc float[] { .25f, .69f, 1f, .91f, .62f, .035f };
        var rings = new Vector3[ringHeights.Length][];
        var phase = variant * .83f;
        for (var ring = 0; ring < ringHeights.Length; ring++)
        {
            rings[ring] = new Vector3[segments];
            for (var segment = 0; segment < segments; segment++)
            {
                var angle = Mathf.Tau * segment / segments;
                var broadLobe = .105f * MathF.Sin(angle * 3f + phase)
                    + .055f * MathF.Cos(angle * 5f - phase * .7f);
                var smallBreakup = .035f * MathF.Sin(angle * 7f + ring * .91f + phase * 1.3f);
                var irregular = Math.Clamp(1f + broadLobe + smallBreakup, .77f, 1.23f);
                var width = ringWidths[ring] * irregular;
                var centreShift = ringHeights[ring] * .42f;
                var yBreakup = .012f * MathF.Sin(angle * 3f + phase + ring * .4f);
                rings[ring][segment] = new Vector3(
                    lean.X * centreShift + MathF.Cos(angle) * widthX * width,
                    baseY + height * ringHeights[ring] + yBreakup,
                    lean.Y * centreShift + MathF.Sin(angle) * widthZ * width);
            }
        }

        var bottom = new Vector3(lean.X * .2f, baseY - .012f, lean.Y * .2f);
        var top = new Vector3(lean.X * .5f, baseY + height + .015f, lean.Y * .5f);
        for (var segment = 0; segment < segments; segment++)
        {
            var next = (segment + 1) % segments;
            AddOrganicCanopyTriangle(tool, bottom, rings[0][next], rings[0][segment],
                palette.Darkened(.035f));
            for (var ring = 0; ring < ringHeights.Length - 1; ring++)
            {
                var value = .93f + .055f * MathF.Sin(segment * 1.71f + variant * .9f)
                    + .018f * ring;
                var shade = new Color(palette.R * value, palette.G * value, palette.B * value);
                AddOrganicCanopyTriangle(tool, rings[ring][segment], rings[ring][next],
                    rings[ring + 1][next], shade);
                AddOrganicCanopyTriangle(tool, rings[ring][segment], rings[ring + 1][next],
                    rings[ring + 1][segment], shade);
            }
            AddOrganicCanopyTriangle(tool, rings[^1][segment], rings[^1][next], top,
                palette.Lightened(.018f));
        }
    }

    private static void AddOrganicCanopyTriangle(SurfaceTool tool, Vector3 a, Vector3 b,
        Vector3 c, Color color)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        if (normal.LengthSquared() > .001f) AddTriangle(tool, a, b, c, normal, color);
    }

    private static Mesh EnvironmentalQuaterniusWoodlandTree(VegetationDetailTier tier, int variant)
    {
        var packedScene = GD.Load<PackedScene>(EnvironmentalQuaterniusWoodlandLods);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.PushWarning($"[VegetationTreeAsset] environmental source unavailable: {EnvironmentalQuaterniusWoodlandLods}; using WODRA procedural fallback");
            return EnvironmentalBroadleaf(tier, variant);
        }

        try
        {
            var tierName = tier switch
            {
                VegetationDetailTier.Near => "Near",
                VegetationDetailTier.Medium => "Medium",
                _ => "Far"
            };
            var requestedNode = $"WodraTreeBroadleaf{variant:00}{tierName}";
            var model = root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                .OfType<MeshInstance3D>()
                .FirstOrDefault(candidate => string.Equals(candidate.Name.ToString(), requestedNode,
                    StringComparison.Ordinal));
            if (model?.Mesh is null)
            {
                GD.PushWarning($"[VegetationTreeAsset] missing {requestedNode} in {EnvironmentalQuaterniusWoodlandLods}; using WODRA procedural fallback");
                return EnvironmentalBroadleaf(tier, variant);
            }

            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            var transform = Transform3D.Identity;
            for (Node? cursor = model; cursor is Node3D node; cursor = node.GetParent())
            {
                transform = node.Transform * transform;
                if (cursor == root) break;
            }
            mesh = BakeMeshTransform(mesh, transform);
            var sourceBounds = mesh.GetAabb();
            var unitScale = 1f / Math.Max(.001f, sourceBounds.Size.Y);
            mesh = BakeMeshTransform(mesh, new Transform3D(
                Basis.Identity.Scaled(Vector3.One * unitScale),
                new Vector3(-sourceBounds.GetCenter().X * unitScale,
                    -sourceBounds.Position.Y * unitScale,
                    -sourceBounds.GetCenter().Z * unitScale)));
            // The imported leaf card arrangement is already complete. The
            // earlier near-only rotated copy doubled card overdraw and created
            // broad patches at grazing angles, so preserve the source crown.
            // The source branch scaffold is deliberately finer than the trunk.
            // The source's low-poly bark scaffold dominated the canopy at
            // rider distance. Keep the tree's authored branch pattern but
            // reduce its horizontal mass so the crown becomes the silhouette.
            mesh = RefineQuaterniusTreeBark(mesh, .18f);

            var foliageMaterials = new List<string>();
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D source) continue;
                Material? material = source.Duplicate() as BaseMaterial3D ?? source;
                var foliage = source.ResourceName.Contains("leaf", StringComparison.OrdinalIgnoreCase)
                    || source.AlbedoTexture?.ResourcePath.Contains("Leaves", StringComparison.OrdinalIgnoreCase) == true;
                if (foliage)
                {
                    // The source atlas is one flat olive hue with a leaf cutout.
                    // Multiplying it in StandardMaterial preserved its excessive
                    // saturation. A matte shader remaps the hue, keeps the atlas
                    // alpha and vertex colour, and removes specular response.
                    material = CreateEnvironmentalFoliageMaterial(source, variant);
                    foliageMaterials.Add($"{source.ResourceName}:source-atlas-alpha-scissor");
                }
                else
                {
                    var barkMaterial = (BaseMaterial3D)material;
                    barkMaterial.Roughness = 1f;
                    barkMaterial.Metallic = 0f;
                    barkMaterial.MetallicSpecular = 0f;
                    barkMaterial.SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled;
                    barkMaterial.ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel;
                    // Quaternius' glTF trunk COLOR_0 includes a very dark base
                    // gradient. Compatibility applies it multiplicatively, and
                    // it remains nearly black even when directional shadows are
                    // disabled. Keep the bark texture's authored detail while
                    // letting WODRA lighting and palette own trunk value.
                    barkMaterial.VertexColorUseAsAlbedo = false;
                    // The MegaKit bark atlas is cool grey. The former blue
                    // multiplier made it lavender in WODRA's outdoor sun, so
                    // retain its fine texture while remapping it to warm native
                    // bark values. Keep imported vertex gradients disabled:
                    // they multiply to near-black in Compatibility.
                    var bark = barkMaterial.AlbedoColor;
                    barkMaterial.AlbedoColor = new Color(bark.R * .55f, bark.G * .75f,
                        bark.B * .65f, bark.A);
                }
                mesh.SurfaceSetMaterial(surface, material);
            }

            GD.Print($"[VegetationTreeAsset] kind=broadleaf tier={tier} variant={variant} " +
                $"source=Quaternius-MegaKit-CC0 triangles={mesh.GetFaces().Length / 3} " +
                $"sourceBounds={sourceBounds} normalizedBounds={mesh.GetAabb()} " +
                $"foliageMaterials={string.Join(',', foliageMaterials)} path={EnvironmentalQuaterniusWoodlandLods}");
            return mesh;
        }
        finally { root.Free(); }
    }

    private static Material CreateEnvironmentalFoliageMaterial(BaseMaterial3D source, int variant)
    {
        _environmentalFoliageShader ??= GD.Load<Shader>(EnvironmentalFoliageShaderPath);
        if (_environmentalFoliageShader is null)
        {
            GD.PushWarning($"[VegetationTreeAsset] matte foliage shader unavailable: {EnvironmentalFoliageShaderPath}");
            var fallback = source.Duplicate() as BaseMaterial3D ?? new StandardMaterial3D();
            fallback.AlbedoColor = new Color(.48f, .52f, .39f, fallback.AlbedoColor.A);
            fallback.Roughness = 1f;
            fallback.Metallic = 0f;
            fallback.MetallicSpecular = 0f;
            fallback.SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled;
            fallback.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            fallback.AlphaScissorThreshold = .20f;
            fallback.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            return fallback;
        }

        var material = new ShaderMaterial { Shader = _environmentalFoliageShader };
        material.SetShaderParameter("foliage_texture", source.AlbedoTexture);
        var tint = (variant % 5) switch
        {
            // Keep the creator's leaf texture readable while turning down the
            // lime cast seen under high ambient fill in the first pilot.
            0 => new Vector3(.66f, .70f, .52f),
            1 => new Vector3(.64f, .70f, .54f),
            2 => new Vector3(.68f, .68f, .51f),
            3 => new Vector3(.65f, .70f, .55f),
            _ => new Vector3(.67f, .69f, .52f)
        };
        material.SetShaderParameter("palette_tint", tint);
        material.SetShaderParameter("saturation", .14f);
        material.SetShaderParameter("cutout_threshold", .28f);
        return material;
    }

    private static Mesh EnvironmentalKayKitTree(int variant)
    {
        variant = Math.Abs(variant) % KayKitBroadleafAssets.Length;
        var path = KayKitBroadleafAssets[variant];
        var packedScene = GD.Load<PackedScene>(path);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.PushWarning($"[VegetationTreeAsset] KayKit candidate unavailable: {path}; using WODRA procedural fallback");
            return EnvironmentalBroadleaf(VegetationDetailTier.Medium, variant);
        }

        try
        {
            var model = root as MeshInstance3D
                ?? root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                    .OfType<MeshInstance3D>().FirstOrDefault();
            if (model?.Mesh is null)
            {
                GD.PushWarning($"[VegetationTreeAsset] no mesh in KayKit candidate: {path}; using WODRA procedural fallback");
                return EnvironmentalBroadleaf(VegetationDetailTier.Medium, variant);
            }

            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            var transform = Transform3D.Identity;
            for (Node? cursor = model; cursor is Node3D node; cursor = node.GetParent())
            {
                transform = node.Transform * transform;
                if (cursor == root) break;
            }
            mesh = BakeMeshTransform(mesh, transform);
            var sourceBounds = mesh.GetAabb();
            var unitScale = 1f / Math.Max(.001f, sourceBounds.Size.Y);
            mesh = BakeMeshTransform(mesh, new Transform3D(
                Basis.Identity.Scaled(Vector3.One * unitScale),
                new Vector3(-sourceBounds.GetCenter().X * unitScale,
                    -sourceBounds.Position.Y * unitScale,
                    -sourceBounds.GetCenter().Z * unitScale)));

            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D source) continue;
                var material = source.Duplicate() as BaseMaterial3D ?? source;
                // The CC0 atlas combines bark and foliage on one opaque surface.
                // A restrained neutral tint preserves its facet variation while
                // taking the pastel edge off the source palette under daylight.
                var tint = new Color(.82f, .86f, .75f, source.AlbedoColor.A);
                material.AlbedoColor = new Color(source.AlbedoColor.R * tint.R,
                    source.AlbedoColor.G * tint.G, source.AlbedoColor.B * tint.B,
                    source.AlbedoColor.A);
                material.Roughness = .94f;
                material.Metallic = 0f;
                material.BacklightEnabled = false;
                material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                mesh.SurfaceSetMaterial(surface, material);
            }
            GD.Print($"[VegetationTreeAsset] kind=broadleaf variant={variant} source=KayKit-Forest-CC0 " +
                $"triangles={mesh.GetFaces().Length / 3} sourceBounds={sourceBounds} " +
                $"normalizedBounds={mesh.GetAabb()} path={path}");
            return mesh;
        }
        finally { root.Free(); }
    }

    private static Mesh EnvironmentalLowPolyTree(string kind, int variant)
    {
        var assets = kind == "conifer" ? LowPolyConiferAssets : LowPolyBroadleafAssets;
        // Keep the upper half of the variant range for the second muted palette.
        // Reducing modulo the asset count here made paletteVariant permanently
        // zero even though the shared generator requested two palette variants.
        variant = Math.Abs(variant) % (assets.Length * 2);
        var paletteVariant = variant / assets.Length;
        var assetVariant = variant % assets.Length;
        var path = assets[assetVariant];
        var packedScene = GD.Load<PackedScene>(path);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.PushWarning($"[VegetationTreeAsset] Low Poly Tree Sampler candidate unavailable: {path}; using WODRA procedural fallback");
            return kind == "conifer" ? EnvironmentalConifer(VegetationDetailTier.Medium, variant)
                : EnvironmentalBroadleaf(VegetationDetailTier.Medium, variant);
        }

        try
        {
            var model = root as MeshInstance3D
                ?? root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                    .OfType<MeshInstance3D>()
                    .Where(candidate => candidate.Visible)
                    .OrderByDescending(candidate => candidate.Mesh?.GetFaces().Length ?? 0)
                    .FirstOrDefault();
            if (model?.Mesh is null)
            {
                GD.PushWarning($"[VegetationTreeAsset] no render mesh in Low Poly Tree Sampler candidate: {path}; using WODRA procedural fallback");
                return kind == "conifer" ? EnvironmentalConifer(VegetationDetailTier.Medium, variant)
                    : EnvironmentalBroadleaf(VegetationDetailTier.Medium, variant);
            }

            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            var transform = Transform3D.Identity;
            for (Node? cursor = model; cursor is Node3D node; cursor = node.GetParent())
            {
                transform = node.Transform * transform;
                if (cursor == root) break;
            }
            mesh = BakeMeshTransform(mesh, transform);
            var sourceBounds = mesh.GetAabb();
            var unitScale = 1f / Math.Max(.001f, sourceBounds.Size.Y);
            mesh = BakeMeshTransform(mesh, new Transform3D(
                Basis.Identity.Scaled(Vector3.One * unitScale),
                new Vector3(-sourceBounds.GetCenter().X * unitScale,
                    -sourceBounds.Position.Y * unitScale,
                    -sourceBounds.GetCenter().Z * unitScale)));

            var palette = GD.Load<Texture2D>(WodraLowPolyTreePalette);
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                var source = mesh.SurfaceGetMaterial(surface) as BaseMaterial3D;
                var material = source?.Duplicate() as BaseMaterial3D ?? new StandardMaterial3D();
                var regionalTint = kind == "conifer"
                    ? paletteVariant == 0 ? new Color(.80f, .87f, .86f) : new Color(.72f, .80f, .78f)
                    : paletteVariant == 0 ? new Color(.80f, .87f, .72f) : new Color(.72f, .80f, .64f);
                material.AlbedoColor = regionalTint;
                material.AlbedoTexture = palette;
                material.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
                material.VertexColorUseAsAlbedo = false;
                material.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
                material.BacklightEnabled = false;
                material.Roughness = .94f;
                material.Metallic = 0f;
                mesh.SurfaceSetMaterial(surface, material);
            }
            GD.Print($"[VegetationTreeAsset] kind={kind} variant={variant} source=LowPolyTreeSampler-CC0 " +
                $"triangles={mesh.GetFaces().Length / 3} sourceBounds={sourceBounds} " +
                $"normalizedBounds={mesh.GetAabb()} surfaces={mesh.GetSurfaceCount()} " +
                $"palette={palette?.ResourcePath ?? "missing"} paletteVariant={paletteVariant} " +
                "filter=nearest vertexColour=off " +
                $"path={path}");
            return mesh;
        }
        finally { root.Free(); }
    }

    private static Mesh EnvironmentalPolyHavenTree(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 4;
        var packedScene = GD.Load<PackedScene>(EnvironmentalPolyHavenBroadleafLods);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.PushWarning($"[VegetationTreeAsset] environmental source unavailable: {EnvironmentalPolyHavenBroadleafLods}; using WODRA procedural fallback");
            return EnvironmentalBroadleaf(tier, variant);
        }

        try
        {
            var tierName = tier switch
            {
                VegetationDetailTier.Near => "Near",
                VegetationDetailTier.Medium => "Medium",
                _ => "Far"
            };
            var requestedNode = $"WodraBroadleaf{variant:00}{tierName}";
            var model = root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                .OfType<MeshInstance3D>()
                .FirstOrDefault(candidate => string.Equals(candidate.Name.ToString(), requestedNode,
                    StringComparison.Ordinal));
            if (model?.Mesh is null)
            {
                GD.PushWarning($"[VegetationTreeAsset] missing {requestedNode} in {EnvironmentalPolyHavenBroadleafLods}; using WODRA procedural fallback");
                return EnvironmentalBroadleaf(tier, variant);
            }

            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            var transform = Transform3D.Identity;
            for (Node? cursor = model; cursor is Node3D node; cursor = node.GetParent())
            {
                transform = node.Transform * transform;
                if (cursor == root) break;
            }
            mesh = BakeMeshTransform(mesh, transform);
            var sourceBounds = mesh.GetAabb();
            var unitScale = 1f / Math.Max(.001f, sourceBounds.Size.Y);
            mesh = BakeMeshTransform(mesh, new Transform3D(
                Basis.Identity.Scaled(Vector3.One * unitScale),
                new Vector3(-sourceBounds.GetCenter().X * unitScale,
                    -sourceBounds.Position.Y * unitScale,
                    -sourceBounds.GetCenter().Z * unitScale)));

            var leafDetails = new List<string>();
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D source) continue;
                var material = source.Duplicate() as BaseMaterial3D ?? source;
                var foliage = source.ResourceName.Contains("leaf", StringComparison.OrdinalIgnoreCase)
                    || source.AlbedoTexture?.ResourcePath.Contains("leaves", StringComparison.OrdinalIgnoreCase) == true;
                material.Roughness = Math.Max(.86f, source.Roughness);
                material.Metallic = 0f;
                if (foliage)
                {
                    // The source GLB declares BLEND but its RGB atlas has a
                    // black backing. WODRA's CC0 derivative supplies alpha and
                    // uses a cutout to retain the authored leaf silhouettes.
                    material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                    material.AlphaScissorThreshold = .5f;
                    material.BacklightEnabled = false;
                    leafDetails.Add($"{source.ResourceName}:{source.CullMode}/alpha-scissor");
                }
                mesh.SurfaceSetMaterial(surface, material);
            }

            GD.Print($"[VegetationTreeAsset] kind=broadleaf tier={tier} variant={variant} " +
                $"source=PolyHaven-CC0-alpha-mask triangles={mesh.GetFaces().Length / 3} " +
                $"sourceBounds={sourceBounds} normalizedBounds={mesh.GetAabb()} " +
                $"leafMaterials={string.Join(',', leafDetails)} path={EnvironmentalPolyHavenBroadleafLods}");
            return mesh;
        }
        finally { root.Free(); }
    }

    private static Mesh EnvironmentalToolbenchTree(string kind, VegetationDetailTier tier, int variant)
    {
        var paths = kind == "conifer" ? ConiferStudyLodAssets : BroadleafStudyLodAssets;
        var assetVariant = Math.Abs(variant) % paths.Length;
        var path = paths[assetVariant];
        var packedScene = GD.Load<PackedScene>(path);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.PushWarning($"[VegetationTreeAsset] environmental source unavailable: {path}; using WODRA procedural fallback");
            var fallback = kind == "conifer" ? EnvironmentalConifer(tier, variant) : EnvironmentalBroadleaf(tier, variant);
            ApplyEnvironmentalTreeMaterial(fallback);
            return fallback;
        }
        try
        {
            var requestedNode = tier switch
            {
                VegetationDetailTier.Near => "WodraTreeNear",
                VegetationDetailTier.Medium => "WodraTreeMedium",
                _ => "WodraTreeFar"
            };
            var model = root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                .OfType<MeshInstance3D>()
                .FirstOrDefault(candidate => string.Equals(candidate.Name.ToString(), requestedNode,
                    StringComparison.Ordinal));
            if (model?.Mesh is null)
            {
                GD.PushWarning($"[VegetationTreeAsset] missing {requestedNode} in {path}; using WODRA procedural fallback");
                var fallback = kind == "conifer" ? EnvironmentalConifer(tier, variant) : EnvironmentalBroadleaf(tier, variant);
                ApplyEnvironmentalTreeMaterial(fallback);
                return fallback;
            }
            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            var assetTransform = Transform3D.Identity;
            for (Node? cursor = model; cursor is Node3D node; cursor = cursor.GetParent())
            {
                assetTransform = node.Transform * assetTransform;
                if (cursor == root) break;
            }
            // Godot's GLTF scene importer keeps this FBX-derived mesh Z-up in
            // its raw Mesh resource. MultiMesh consumes the raw mesh and drops
            // the imported node transform, so bake the Y-up correction here.
            assetTransform = new Transform3D(
                new Basis(Vector3.Right, -Mathf.Pi / 2f), Vector3.Zero) * assetTransform;
            mesh = BakeMeshTransform(mesh, assetTransform);
            var sourceBounds = mesh.GetAabb();
            var sourceHeight = Math.Max(.001f, sourceBounds.Size.Y);
            var unitScale = 1f / sourceHeight;
            var normalizedTransform = new Transform3D(
                Basis.Identity.Scaled(new Vector3(unitScale, unitScale, unitScale)),
                new Vector3(-sourceBounds.GetCenter().X * unitScale,
                    -sourceBounds.Position.Y * unitScale,
                    -sourceBounds.GetCenter().Z * unitScale));
            mesh = BakeMeshTransform(mesh, normalizedTransform);
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D source) continue;
                var material = source.Duplicate() as BaseMaterial3D ?? source;
                var foliage = source.ResourceName.Contains("leaf", StringComparison.OrdinalIgnoreCase)
                    || source.ResourceName.Contains("pine", StringComparison.OrdinalIgnoreCase)
                    || source.AlbedoTexture?.ResourcePath.Contains("Leaves", StringComparison.OrdinalIgnoreCase) == true
                    || source.Transparency != BaseMaterial3D.TransparencyEnum.Disabled;
                var sourceTint = material.AlbedoColor;
                var regionalTint = foliage
                    ? kind == "conifer" ? new Color(.44f, .50f, .42f) : new Color(.42f, .48f, .37f)
                    : new Color(.50f, .43f, .34f);
                material.AlbedoColor = new Color(sourceTint.R * regionalTint.R,
                    sourceTint.G * regionalTint.G, sourceTint.B * regionalTint.B, sourceTint.A);
                material.Roughness = .92f;
                material.Metallic = 0f;
                if (foliage)
                {
                    // The selected CC0 tree set uses solid, closed low-poly
                    // leaf masses rather than cutout cards. Keep its intended
                    // opaque material and back-face culling; only legacy cutout
                    // sources retain alpha scissor.
                    if (material.AlbedoTexture is not null
                        || source.Transparency != BaseMaterial3D.TransparencyEnum.Disabled)
                    {
                        material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                        material.AlphaScissorThreshold = .28f;
                    }
                    else material.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
                    material.CullMode = BaseMaterial3D.CullModeEnum.Back;
                    material.BacklightEnabled = false;
                }
                mesh.SurfaceSetMaterial(surface, material);
            }
            GD.Print($"[VegetationTreeAsset] kind={kind} tier={tier} variant={variant} " +
                $"source=Toolbench-CC0-prepared-LOD triangles={mesh.GetFaces().Length / 3} " +
                $"sourceBounds={sourceBounds} normalizedBounds={mesh.GetAabb()} " +
                $"bakedTransform={assetTransform} path={path}");
            return mesh;
        }
        finally { root.Free(); }
    }

    private static Mesh EnvironmentalQuaterniusTree(string kind, VegetationDetailTier tier, int variant)
    {
        var paths = kind == "conifer" ? ConiferPilotLodAssets : BroadleafPilotLodAssets;
        var path = paths[Math.Abs(variant) % paths.Length];
        var packedScene = GD.Load<PackedScene>(path);
        var root = packedScene?.Instantiate();
        if (root is null)
        {
            GD.PushWarning($"[VegetationTreeAsset] environmental source unavailable: {path}; using WODRA procedural fallback");
            var fallback = kind == "conifer" ? EnvironmentalConifer(tier, variant) : EnvironmentalBroadleaf(tier, variant);
            ApplyEnvironmentalTreeMaterial(fallback);
            return fallback;
        }
        try
        {
            var requestedNode = tier switch
            {
                VegetationDetailTier.Near => "WodraTreeNear",
                VegetationDetailTier.Medium => "WodraTreeMedium",
                _ => "WodraTreeFar"
            };
            var model = root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                .OfType<MeshInstance3D>()
                .FirstOrDefault(candidate => string.Equals(candidate.Name.ToString(), requestedNode,
                    StringComparison.Ordinal));
            if (model?.Mesh is null)
            {
                GD.PushWarning($"[VegetationTreeAsset] missing {requestedNode} in {path}; using WODRA procedural fallback");
                var fallback = kind == "conifer" ? EnvironmentalConifer(tier, variant) : EnvironmentalBroadleaf(tier, variant);
                ApplyEnvironmentalTreeMaterial(fallback);
                return fallback;
            }

            var mesh = model.Mesh.Duplicate(true) as Mesh ?? model.Mesh;
            var transform = Transform3D.Identity;
            for (Node? cursor = model; cursor is Node3D node; cursor = node.GetParent())
            {
                transform = node.Transform * transform;
                if (cursor == root) break;
            }
            mesh = BakeMeshTransform(mesh, transform);
            var sourceBounds = mesh.GetAabb();
            var unitScale = 1f / Math.Max(.001f, sourceBounds.Size.Y);
            mesh = BakeMeshTransform(mesh, new Transform3D(
                Basis.Identity.Scaled(Vector3.One * unitScale),
                new Vector3(-sourceBounds.GetCenter().X * unitScale,
                    -sourceBounds.Position.Y * unitScale,
                    -sourceBounds.GetCenter().Z * unitScale)));
            // Avoid the broad crowns created by the earlier 9% foliage stretch.
            // A restrained adjustment preserves the creator's silhouette while
            // leaving space between neighbouring canopies for natural variation.
            mesh = ScaleQuaterniusFoliage(mesh, kind == "conifer" ? 1.02f : 1.035f);
            // The Quaternius broadleaf bark surface flares dramatically at the
            // base. At rider-camera distances that imported taper reads as a
            // thick polygon column. Narrow only the opaque bark/branch surface;
            // the leaf surface keeps its authored crown width and silhouette.
            mesh = RefineQuaterniusTreeBark(mesh, kind == "conifer" ? .48f : .24f);
            // Keep the prepared silhouette as authored. A second overlapping
            // leaf layer filled gaps but made the cutout canopy too dense and
            // costly from the near rider camera.

            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.SurfaceGetMaterial(surface) is not BaseMaterial3D source) continue;
                var foliage = IsQuaterniusFoliageSurface(source);
                Material material;
                if (foliage)
                {
                    // Keep the creator's leaf texture and UVs, but move foliage
                    // to one matte, two-sided alpha-cutout shader. The imported
                    // glTF material used blended transparency; Compatibility
                    // made its values vary too sharply between lit and shaded
                    // faces and the green shifted toward lime in direct sun.
                    material = CreateEnvironmentalFoliageMaterial(source, variant);
                }
                else
                {
                    var bark = source.Duplicate() as BaseMaterial3D ?? source;
                    bark.AlbedoColor = new Color(bark.AlbedoColor.R * .50f,
                        bark.AlbedoColor.G * .62f, bark.AlbedoColor.B * .58f,
                        bark.AlbedoColor.A);
                    bark.VertexColorUseAsAlbedo = false;
                    bark.Roughness = .98f;
                    bark.Metallic = 0f;
                    bark.MetallicSpecular = 0f;
                    bark.SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled;
                    material = bark;
                }
                mesh.SurfaceSetMaterial(surface, material);
            }
            GD.Print($"[VegetationTreeAsset] kind={kind} tier={tier} variant={variant} " +
                $"source=Quaternius-CC0-prepared-LOD triangles={mesh.GetFaces().Length / 3} " +
                $"foliageAlphaMode={(kind is "broadleaf" or "conifer" ? "alpha-scissor" : "n/a")} " +
                $"sourceBounds={sourceBounds} normalizedBounds={mesh.GetAabb()} path={path}");
            return mesh;
        }
        finally { root.Free(); }
    }

    private static bool IsQuaterniusFoliageSurface(BaseMaterial3D material) =>
        material.ResourceName.Contains("leaf", StringComparison.OrdinalIgnoreCase)
        || material.ResourceName.Contains("pine", StringComparison.OrdinalIgnoreCase)
        || material.AlbedoTexture?.ResourcePath.Contains("Leaves", StringComparison.OrdinalIgnoreCase) == true
        || material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled;

    private static Mesh RefineQuaterniusTreeBark(Mesh source, float horizontalScale)
    {
        if (source.GetSurfaceCount() == 0 || Math.Abs(horizontalScale - 1f) < .001f) return source;
        var output = new ArrayMesh();
        for (var surface = 0; surface < source.GetSurfaceCount(); surface++)
        {
            var arrays = source.SurfaceGetArrays(surface).Duplicate(true);
            if (source.SurfaceGetMaterial(surface) is BaseMaterial3D material
                && !IsQuaterniusFoliageSurface(material))
            {
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                for (var vertex = 0; vertex < vertices.Length; vertex++)
                    vertices[vertex] = new Vector3(vertices[vertex].X * horizontalScale,
                        vertices[vertex].Y, vertices[vertex].Z * horizontalScale);
                arrays[(int)Mesh.ArrayType.Vertex] = vertices;

                var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var normalBasis = Basis.Identity.Scaled(new Vector3(
                    1f / horizontalScale, 1f, 1f / horizontalScale));
                for (var vertex = 0; vertex < normals.Length; vertex++)
                    normals[vertex] = (normalBasis * normals[vertex]).Normalized();
                if (normals.Length > 0) arrays[(int)Mesh.ArrayType.Normal] = normals;
            }
            var destinationSurface = output.GetSurfaceCount();
            output.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            if (source.SurfaceGetMaterial(surface) is { } surfaceMaterial)
                output.SurfaceSetMaterial(destinationSurface, surfaceMaterial);
        }
        return output.GetSurfaceCount() > 0 ? output : source;
    }

    private static Mesh ScaleQuaterniusFoliage(Mesh source, float horizontalScale)
    {
        if (source.GetSurfaceCount() == 0 || Math.Abs(horizontalScale - 1f) < .001f) return source;
        var output = new ArrayMesh();
        for (var surface = 0; surface < source.GetSurfaceCount(); surface++)
        {
            var arrays = source.SurfaceGetArrays(surface).Duplicate(true);
            if (source.SurfaceGetMaterial(surface) is BaseMaterial3D material
                && IsQuaterniusFoliageSurface(material))
            {
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                for (var vertex = 0; vertex < vertices.Length; vertex++)
                    vertices[vertex] = new Vector3(vertices[vertex].X * horizontalScale,
                        vertices[vertex].Y, vertices[vertex].Z * horizontalScale);
                arrays[(int)Mesh.ArrayType.Vertex] = vertices;
                var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var normalBasis = Basis.Identity.Scaled(new Vector3(
                    1f / horizontalScale, 1f, 1f / horizontalScale));
                for (var vertex = 0; vertex < normals.Length; vertex++)
                    normals[vertex] = (normalBasis * normals[vertex]).Normalized();
                if (normals.Length > 0) arrays[(int)Mesh.ArrayType.Normal] = normals;
            }
            var destinationSurface = output.GetSurfaceCount();
            output.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            if (source.SurfaceGetMaterial(surface) is { } sourceMaterial)
                output.SurfaceSetMaterial(destinationSurface, sourceMaterial);
        }
        return output.GetSurfaceCount() > 0 ? output : source;
    }

    private static Mesh AddQuaterniusFoliageVariation(Mesh source, VegetationDetailTier tier,
        int variant)
    {
        // One small, rotated crown layer closes visible gaps in the CC0 leaf
        // cards at bicycle distance. Medium and Far keep the original budgets.
        var addLayer = tier == VegetationDetailTier.Near;
        if (!addLayer) return source;
        var output = new ArrayMesh();
        var crownCentre = source.GetAabb().GetCenter();
        var angle = .19f + Math.Abs(variant % 5) * .027f;
        var cosine = MathF.Cos(angle);
        var sine = MathF.Sin(angle);
        var offset = new Vector3(.016f * (variant % 2 == 0 ? 1 : -1), .004f,
            .014f * (variant % 3 - 1));
        for (var surface = 0; surface < source.GetSurfaceCount(); surface++)
        {
            var arrays = source.SurfaceGetArrays(surface).Duplicate(true);
            output.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            if (source.SurfaceGetMaterial(surface) is not BaseMaterial3D material
                || !IsQuaterniusFoliageSurface(material)) continue;

            var copy = arrays.Duplicate(true);
            var vertices = copy[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (var vertex = 0; vertex < vertices.Length; vertex++)
            {
                var relative = vertices[vertex] - crownCentre;
                vertices[vertex] = crownCentre + new Vector3(
                    relative.X * cosine - relative.Z * sine,
                    relative.Y * .985f,
                    relative.X * sine + relative.Z * cosine) + offset;
            }
            copy[(int)Mesh.ArrayType.Vertex] = vertices;
            var normals = copy[(int)Mesh.ArrayType.Normal].AsVector3Array();
            for (var vertex = 0; vertex < normals.Length; vertex++)
                normals[vertex] = new Vector3(normals[vertex].X * cosine - normals[vertex].Z * sine,
                    normals[vertex].Y, normals[vertex].X * sine + normals[vertex].Z * cosine).Normalized();
            if (normals.Length > 0) copy[(int)Mesh.ArrayType.Normal] = normals;
            var destinationSurface = output.GetSurfaceCount();
            output.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, copy);
            output.SurfaceSetMaterial(destinationSurface, source.SurfaceGetMaterial(surface));
        }
        for (var surface = 0; surface < source.GetSurfaceCount(); surface++)
            output.SurfaceSetMaterial(surface, source.SurfaceGetMaterial(surface));
        return output.GetSurfaceCount() > 0 ? output : source;
    }

    private static Mesh BakeMeshTransform(Mesh source, Transform3D transform)
    {
        if (transform.IsEqualApprox(Transform3D.Identity)) return source;
        var baked = new ArrayMesh();
        for (var surface = 0; surface < source.GetSurfaceCount(); surface++)
        {
            var arrays = source.SurfaceGetArrays(surface).Duplicate(true);
            var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (var index = 0; index < vertices.Length; index++)
                vertices[index] = transform * vertices[index];
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;

            var normalBasis = transform.Basis.Inverse().Transposed();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            for (var index = 0; index < normals.Length; index++)
                normals[index] = (normalBasis * normals[index]).Normalized();
            if (normals.Length > 0) arrays[(int)Mesh.ArrayType.Normal] = normals;

            var outputSurface = baked.GetSurfaceCount();
            baked.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            baked.SurfaceSetMaterial(outputSurface, source.SurfaceGetMaterial(surface));
        }
        return baked.GetSurfaceCount() > 0 ? baked : source;
    }

    /// <summary>
    /// Ground-cover meshes are authored around a small tuft core, so their raw
    /// bounds are shorter than the instance height supplied by the landscape
    /// placer. Normalize only Y and keep the lowest vertex at the origin; this
    /// makes the shared width/height placement values describe visible plant
    /// size and keeps the near/medium/far LODs on the same scale.
    /// </summary>
    private static Mesh NormalizeGroundCoverHeight(Mesh source)
    {
        var bounds = source.GetAabb();
        if (bounds.Size.Y < .001f) return source;
        // Keep foliage below its placement envelope. Full one-unit stems made
        // the first normalized dryland pass look like upright reeds in open views.
        var scale = .62f / bounds.Size.Y;
        return BakeMeshTransform(source, new Transform3D(
            Basis.Identity.Scaled(new Vector3(1f, scale, 1f)),
            new Vector3(0f, -bounds.Position.Y * scale, 0f)));
    }

    private static Mesh EnvironmentalLeafCardBroadleaf(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 8;
        var atlas = GD.Load<Texture2D>(EnvironmentalBroadleafAtlas);
        if (atlas is null)
        {
            GD.PrintErr($"[VegetationAtlas] unable to load {EnvironmentalBroadleafAtlas}; using opaque fallback");
            return EnvironmentalBroadleaf(tier, variant);
        }
        var random = new Random(unchecked((int)Mix((ulong)(variant + 2141))));
        var bark = new Color(.30f + .018f * (variant % 3), .23f + .012f * (variant % 2), .16f);
        var scaffold = NewSurface();
        var crownWidth = variant switch { 1 or 4 => 1.02f, 2 or 7 => .84f, _ => .94f };
        var crownHeight = variant switch { 1 or 5 => .77f, 2 or 6 => .66f, _ => .71f };
        var crownY = variant switch { 1 or 5 => .55f, 2 or 6 => .52f, _ => .54f };
        var trunkTop = new Vector3(.014f * (variant % 3 - 1), .64f, -.010f * (variant % 2));
        AddTaperedCylinder(scaffold, Vector3.Zero, trunkTop,
            tier == VegetationDetailTier.Near ? .019f : .016f, .0065f,
            tier == VegetationDetailTier.Near ? 7 : 6, bark);

        // A broadleaf crown should grow out of a branching scaffold rather than
        // sit on a long bare pole. Short, individually angled limbs tuck under
        // the leaf clusters and break the repeated straight-trunk silhouette.
        var branchCount = tier == VegetationDetailTier.Near ? 7 : 5;
        var branchTips = new List<Vector3>(branchCount * 2);
        for (var branch = 0; branch < branchCount; branch++)
        {
            var angle = branch * Mathf.Tau / branchCount + variant * .43f
                + Range(random, -.30f, .30f);
            var startY = Range(random, .31f, .50f);
            // Keep the visible branch ends tucked inside the cutout crown.
            // The previous 0.49 crown-width reach left bare twigs outside the
            // leaf cards from common rider-camera angles.
            var reach = crownWidth * Range(random, .18f, .27f);
            var tip = new Vector3(
                MathF.Cos(angle) * reach + trunkTop.X * .32f,
                Range(random, .53f, .70f),
                MathF.Sin(angle) * reach + trunkTop.Z * .32f);
            AddTaperedCylinder(scaffold,
                new Vector3(trunkTop.X * .25f, startY, trunkTop.Z * .25f), tip,
                tier == VegetationDetailTier.Near ? .010f : .008f, .0025f,
                tier == VegetationDetailTier.Near ? 5 : 4,
                bark.Lightened(.035f * (branch % 3)));
            var forkAngle = angle + Range(random, -.62f, .62f);
            var forkTip = tip + new Vector3(
                MathF.Cos(forkAngle) * Range(random, .025f, .050f),
                Range(random, -.025f, .045f),
                MathF.Sin(forkAngle) * Range(random, .025f, .050f));
            AddTaperedCylinder(scaffold, tip, forkTip, .0048f, .0015f, 4,
                bark.Lightened(.08f + .02f * (branch % 2)));
            branchTips.Add(tip);
            branchTips.Add(forkTip);
        }

        var mesh = scaffold.Commit() as ArrayMesh ?? new ArrayMesh();
        var canopy = new SurfaceTool();
        canopy.Begin(Mesh.PrimitiveType.Triangles);
        var crownOffset = new Vector3(.018f * (variant % 3 - 1), 0, .014f * (variant % 2));
        var clusterCount = tier switch
        {
            VegetationDetailTier.Near => 192,
            VegetationDetailTier.Medium => 128,
            _ => 48
        };
        for (var cluster = 0; cluster < clusterCount; cluster++)
        {
            // Sample the complete crown volume rather than placing cards on
            // horizontal rings. This removes the visibly tiered canopy while
            // keeping deterministic opaque leaf clusters and low overdraw.
            var yDirection = random.NextSingle() * 2f - 1f;
            var azimuth = random.NextSingle() * Mathf.Tau + variant * .31f;
            var coreCluster = cluster < Math.Max(7, clusterCount / 4);
            var radialLimit = coreCluster ? .34f : .52f;
            var radial = MathF.Pow(random.NextSingle(), 1f / 3f) * radialLimit;
            var horizontal = MathF.Sqrt(Math.Max(0f, 1f - yDirection * yDirection)) * radial;
            var center = new Vector3(
                MathF.Cos(azimuth) * horizontal * crownWidth * .43f,
                crownY + yDirection * radial * crownHeight * .72f,
                MathF.Sin(azimuth) * horizontal * crownWidth * .43f) + crownOffset;
            var branchTip = branchTips[cluster % branchTips.Count];
            center = center.Lerp(branchTip, Range(random, .12f, .28f));
            var cardWidth = crownWidth * (coreCluster
                ? Range(random, .17f, .26f) : Range(random, .14f, .22f));
            var cardHeight = crownHeight * (coreCluster
                ? Range(random, .21f, .31f) : Range(random, .17f, .24f));
            var clusterColour = new Color(Range(random, .90f, .99f),
                Range(random, .92f, 1.00f), Range(random, .88f, .96f));
            var atlasVariant = random.Next(4);
            var planeCount = tier == VegetationDetailTier.Far ? 1 : 2;
            for (var plane = 0; plane < planeCount; plane++)
            {
                var cardAngle = azimuth + Mathf.Pi * plane / planeCount
                    + Range(random, -.5f, .5f);
                var horizontalAxis = new Vector3(MathF.Cos(cardAngle), 0, MathF.Sin(cardAngle));
                var tilt = Range(random, -.45f, .45f);
                var axis = (horizontalAxis * MathF.Cos(tilt) + Vector3.Up * MathF.Sin(tilt)).Normalized();
                var up = (Vector3.Up * MathF.Cos(tilt) - horizontalAxis * MathF.Sin(tilt)).Normalized();
                AddLeafAtlasCard(canopy, center, axis, up, cardWidth, cardHeight,
                    atlasVariant, clusterColour);
            }
        }
        canopy.SetMaterial(new StandardMaterial3D
        {
            AlbedoTexture = atlas,
            // The hand-built atlas contains bright leaf tips for silhouette
            // readability. A muted material multiplier keeps direct sun from
            // turning those tips lime on the Compatibility renderer.
            AlbedoColor = new Color(.92f, .95f, .87f),
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = .44f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            BacklightEnabled = false,
            Roughness = .98f,
            Metallic = 0f,
            VertexColorUseAsAlbedo = true,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
        });
        canopy.GenerateNormals();
        canopy.Commit(mesh);
        return mesh;
    }

    private static void AddLeafAtlasCard(SurfaceTool tool, Vector3 center, Vector3 axis,
        Vector3 upAxis, float width, float height, int variant, Color color)
    {
        var half = axis.Normalized() * (width * .5f);
        var up = upAxis.Normalized() * (height * .5f);
        var bottomLeft = center - half - up;
        var bottomRight = center + half - up;
        var topRight = center + half + up;
        var topLeft = center - half + up;
        const float atlasInset = 2f / 1024f;
        var u0 = (variant % 2) * .5f + atlasInset;
        var v0 = (variant / 2) * .5f + atlasInset;
        var u1 = (variant % 2 + 1) * .5f - atlasInset;
        var v1 = (variant / 2 + 1) * .5f - atlasInset;
        var vertices = new[]
        {
            bottomLeft, bottomRight, topRight, bottomLeft, topRight, topLeft,
            bottomRight, bottomLeft, topLeft, bottomRight, topLeft, topRight
        };
        var uvs = new[]
        {
            new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0),
            new Vector2(u0, v1), new Vector2(u1, v0), new Vector2(u0, v0),
            new Vector2(u1, v1), new Vector2(u0, v1), new Vector2(u0, v0),
            new Vector2(u1, v1), new Vector2(u0, v0), new Vector2(u1, v0)
        };
        for (var index = 0; index < vertices.Length; index++)
        {
            tool.SetColor(WodraWorldStyle.CompatibilityVertexColor(color));
            tool.SetUV(uvs[index]);
            tool.AddVertex(vertices[index]);
        }
    }

    /// <summary>Matte WODRA schist silhouettes for the bounded environmental study.</summary>
    public static Mesh GetEnvironmentalStudyRock(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 3;
        var key = (tier, variant);
        if (EnvironmentalStudyRocks.TryGetValue(key, out var cached)) return cached;
        var mesh = Rock(tier, variant, environmentalStudy: true);
        EnvironmentalStudyRocks.Add(key, mesh);
        return mesh;
    }

    public static Mesh Get(string kind, bool distant = false) =>
        Get(kind, distant ? VegetationDetailTier.Far : VegetationDetailTier.Near);

    public static Mesh Get(string kind, VegetationDetailTier tier)
    {
        var variant = 0;
        var variantSeparator = kind.LastIndexOf('#');
        if (variantSeparator > 0 && int.TryParse(kind[(variantSeparator + 1)..], out var parsedVariant))
        {
            variant = parsedVariant;
            kind = kind[..variantSeparator];
        }
        kind = NormalizeKind(kind);
        var key = (kind, tier, variant);
        if (Meshes.TryGetValue(key, out var mesh)) return mesh;
        if (tier == VegetationDetailTier.Near && PlantAssets.ContainsKey(kind))
        {
            mesh = GetNearPlant(kind, variant);
            Meshes.Add(key, mesh);
            return mesh;
        }
        if (kind is "conifer" or "broadleaf")
        {
            mesh = tier == VegetationDetailTier.Near
                ? GetNearTree(kind, variant % NearTreeVariantCount(kind))
                : Tree(conifer: kind == "conifer", tier, variant % NearTreeVariantCount(kind));
            Meshes.Add(key, mesh);
            return mesh;
        }
        mesh = kind switch
        {
            "pine" or "conifer" => Tree(conifer: true, tier),
            "broadleaf" => Tree(conifer: false, tier),
            "poplar" => Poplar(tier, variant),
            "fallen-log" => FallenLog(tier),
            "rock" => Rock(tier),
            "shrub" or "hedge" or "field-bush" => Shrub(tier, variant),
            "fern" => Fern(tier, variant),
            "cabbage" => CabbageTree(tier),
            "flax" => Rosette("flax", tier),
            "dry-grass" or "tussock" => Grass(kind, tier, variant),
            _ => Tree(conifer: false, tier)
        };
        Meshes.Add(key, mesh);
        return mesh;
    }

    private static Mesh GetNearPlant(string kind, int variant)
    {
        var assets = PlantAssets[kind];
        variant = Math.Abs(variant) % assets.Length;
        var key = (kind, variant);
        if (NearPlantMeshes.TryGetValue(key, out var cached)) return cached;
        if (string.IsNullOrWhiteSpace(assets[variant]))
        {
            var fallback = CreatePlantFallback(kind, variant);
            NearPlantMeshes.Add(key, fallback);
            return fallback;
        }
        var path = assets[variant].StartsWith("res://", StringComparison.Ordinal)
            ? assets[variant]
            : $"res://Assets/World/Vegetation/QuaterniusMegaKit/{assets[variant]}.gltf";
        var loaded = LoadNormalizedAsset(path, kind, kind switch
        {
            "tussock" or "dry-grass" or "field-bush" or "shrub" => Colors.White,
            "rock" => new Color(.94f, .94f, .91f),
            "fern" => new Color(.92f, .95f, .84f),
            _ => Colors.White
        });
        if (loaded is not null)
        {
            NearPlantMeshes.Add(key, loaded);
            return loaded;
        }
        var fallbackMesh = CreatePlantFallback(kind, variant);
        NearPlantMeshes.Add(key, fallbackMesh);
        return fallbackMesh;
    }

    private static Mesh? LoadNormalizedAsset(string path, string kind, Color assetTint,
        bool remapVertexColors = true)
    {
        var packedScene = GD.Load<PackedScene>(path);
        var root = packedScene?.Instantiate();
        if (root is null) return null;
        try
        {
            var model = root as MeshInstance3D
                ?? root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false)
                    .OfType<MeshInstance3D>().FirstOrDefault();
            if (model?.Mesh is not ArrayMesh source) return null;
            var sourceBounds = source.GetAabb();
            var size = sourceBounds.Size;
            if (size.X < .001f || size.Y < .001f || size.Z < .001f)
                return null;

            var normalized = new ArrayMesh();
            for (var surface = 0; surface < source.GetSurfaceCount(); surface++)
            {
                var arrays = source.SurfaceGetArrays(surface).Duplicate(true);
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                for (var index = 0; index < vertices.Length; index++)
                    vertices[index] = new Vector3((vertices[index].X - sourceBounds.GetCenter().X) / size.X,
                        (vertices[index].Y - sourceBounds.Position.Y) / size.Y,
                        (vertices[index].Z - sourceBounds.GetCenter().Z) / size.Z);
                arrays[(int)Mesh.ArrayType.Vertex] = vertices;
                var assetColors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                var hasVertexColors = assetColors.Length == vertices.Length;
                if (hasVertexColors && remapVertexColors)
                {
                    for (var index = 0; index < assetColors.Length; index++)
                        assetColors[index] = RemapAssetVertexColor(kind, vertices[index], assetColors[index]);
                    arrays[(int)Mesh.ArrayType.Color] = assetColors;
                }
                var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                for (var index = 0; index < normals.Length; index++)
                    normals[index] = new Vector3(normals[index].X * size.X,
                        normals[index].Y * size.Y, normals[index].Z * size.Z).Normalized();
                if (normals.Length > 0) arrays[(int)Mesh.ArrayType.Normal] = normals;
                normalized.AddSurfaceFromArrays(source.SurfaceGetPrimitiveType(surface), arrays);
                if (source.SurfaceGetMaterial(surface) is BaseMaterial3D sourceMaterial)
                {
                    var material = sourceMaterial.Duplicate() as BaseMaterial3D ?? sourceMaterial;
                    // GLTF vertex colours are authored as a strong albedo input.
                    // Keep the source material multiplier at white for those
                    // meshes, otherwise a dark authored base colour and the
                    // vertex palette are multiplied together.
                    material.AlbedoColor = hasVertexColors ? assetTint : new Color(
                        sourceMaterial.AlbedoColor.R * assetTint.R,
                        sourceMaterial.AlbedoColor.G * assetTint.G,
                        sourceMaterial.AlbedoColor.B * assetTint.B,
                        sourceMaterial.AlbedoColor.A);
                    if (sourceMaterial.Transparency != BaseMaterial3D.TransparencyEnum.Disabled)
                    {
                        material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                    material.AlphaScissorThreshold = .32f;
                        material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                        material.BacklightEnabled = false;
                    }
                    material.Roughness = .98f;
                    material.Metallic = 0f;
                    material.VertexColorUseAsAlbedo = true;
                    normalized.SurfaceSetMaterial(surface, material);
                }
            }
            return normalized;
        }
        finally { root.Free(); }
    }

    private static Color RemapAssetVertexColor(string kind, Vector3 position, Color source)
    {
        var variation = Mathf.Clamp(.88f + (source.R + source.G + source.B) * .42f, .88f, 1.12f);
        if (kind is "broadleaf" or "conifer")
        {
            var radius = new Vector2(position.X, position.Z).Length();
            var bark = position.Y < .48f && radius < .105f;
            var palette = bark ? new Color(.30f, .23f, .16f)
                : kind == "conifer" ? new Color(.18f, .30f, .16f)
                : new Color(.27f, .42f, .22f);
            return new Color(palette.R * variation, palette.G * variation,
                palette.B * variation, source.A);
        }

        if (kind is "shrub" or "field-bush")
        {
            var dry = source.R > source.G * 1.18f;
            var dark = !dry && source.G < .10f;
            var palette = dry ? new Color(.55f, .45f, .27f)
                : dark ? new Color(.19f, .31f, .16f) : new Color(.27f, .42f, .21f);
            return new Color(palette.R * variation, palette.G * variation,
                palette.B * variation, source.A);
        }

        if (kind is "tussock" or "dry-grass")
        {
            var dry = source.R > source.G * 1.10f;
            var palette = dry ? new Color(.67f, .57f, .36f) : new Color(.33f, .45f, .22f);
            return new Color(palette.R * variation, palette.G * variation,
                palette.B * variation, source.A);
        }

        if (kind == "rock")
        {
            // Quaternius' source palette is warm and saturated. Preserve the
            // authored facet values as small variation, but remap them to a
            // subdued schist grey with just a trace of Otago's warm stone.
            var sourceWarmth = source.R - source.B;
            var tone = .88f + (source.R + source.G + source.B) / 3f * .18f;
            return new Color(.48f * tone + sourceWarmth * .018f,
                .49f * tone, .47f * tone - sourceWarmth * .018f, source.A);
        }

        return source;
    }

    private static Mesh CreatePlantFallback(string kind, int variant = 0) => kind switch
    {
        "rock" => Rock(VegetationDetailTier.Near),
        "fern" => Fern(VegetationDetailTier.Near, variant),
        "shrub" or "field-bush" => Shrub(VegetationDetailTier.Near, variant),
        "tussock" or "dry-grass" => Grass(kind, VegetationDetailTier.Near, variant),
        _ => Shrub(VegetationDetailTier.Near)
    };

    public static Color InstanceColor(string kind, ulong seed)
    {
        var palette = NormalizeKind(kind) switch
        {
            // Procedural meshes already carry their own vertex colours. Instance
            // colours are gentle variation multipliers; dark palette values here
            // were multiplying the leaf albedo twice and made the medium/far tree
            // LODs nearly black under ambient occlusion.
            // Imported near trees use their original vertex palette after the
            // same restrained remap. Keep the solid LODs close to that palette
            // instead of tinting them almost thirty percent darker at transition.
            "pine" or "conifer" => new[] { new Color(.84f, .88f, .82f), new Color(.88f, .86f, .79f), new Color(.81f, .87f, .88f) },
            "poplar" => new[] { new Color(.50f, .57f, .46f), new Color(.48f, .53f, .44f), new Color(.54f, .56f, .47f) },
            "fallen-log" => new[] { new Color(.94f, .87f, .75f), new Color(.89f, .83f, .74f) },
            "fern" => new[] { new Color(.80f, .88f, .64f), new Color(.84f, .90f, .68f), new Color(.75f, .84f, .62f) },
            "flax" or "cabbage" => new[] { new Color(.78f, .86f, .62f), new Color(.84f, .90f, .67f), new Color(.75f, .82f, .60f) },
            "tussock" => new[] { new Color(.82f, .74f, .54f), new Color(.86f, .76f, .53f), new Color(.78f, .72f, .51f) },
            "dry-grass" => new[] { new Color(.90f, .81f, .58f), new Color(.86f, .80f, .57f), new Color(.88f, .77f, .54f) },
            "field-bush" => new[] { new Color(.80f, .86f, .65f), new Color(.84f, .78f, .58f), new Color(.74f, .82f, .63f) },
            "rock" => new[] { new Color(.70f, .64f, .52f), new Color(.64f, .62f, .56f), new Color(.75f, .66f, .50f) },
            "shrub" or "hedge" => new[] { new Color(.82f, .88f, .68f), new Color(.86f, .90f, .70f), new Color(.78f, .84f, .62f) },
            "broadleaf" => new[] { new Color(.82f, .86f, .80f), new Color(.86f, .84f, .77f), new Color(.80f, .86f, .84f), new Color(.84f, .88f, .80f) },
            _ => new[] { new Color(.72f, .82f, .62f), new Color(.78f, .85f, .66f), new Color(.66f, .77f, .56f), new Color(.74f, .82f, .63f) }
        };
        var mixed = Mix(seed);
        var color = palette[(int)(mixed % (uint)palette.Length)];
        var value = .91f + ((mixed >> 9) & 15) / 100f;
        return new Color(color.R * value * .90f, color.G * value * .90f, color.B * value * .90f, 1);
    }

    private static string NormalizeKind(string kind)
    {
        var variantSeparator = kind.LastIndexOf('#');
        if (variantSeparator > 0) kind = kind[..variantSeparator];
        return kind.Trim().ToLowerInvariant() switch
        {
            "pine" or "conifer" => "conifer",
            "poplar" => "poplar",
            "fallen-log" or "log" => "fallen-log",
            "broadleaf" or "tree" => "broadleaf",
            "shrub" or "hedge" => "shrub",
            "field-bush" => "field-bush",
            "fern" => "fern",
            "cabbage" => "cabbage",
            "flax" => "flax",
            "dry-grass" => "dry-grass",
            "tussock" => "tussock",
            "rock" => "rock",
            _ => "broadleaf"
        };
    }

    private static Mesh Poplar(VegetationDetailTier tier, int variant)
    {
        var tool = NewSurface();
        var brown = new Color(.30f, .23f, .17f);
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(0, 1.0f, 0), .040f, .009f, 7, brown);
        var branchCount = tier == VegetationDetailTier.Near ? 9 : tier == VegetationDetailTier.Medium ? 6 : 4;
        for (var branch = 0; branch < branchCount; branch++)
        {
            var angle = Mathf.Tau * branch / branchCount + variant * .37f;
            var level = .36f + .065f * ((branch + variant) % 5);
            var reach = .14f + .025f * ((branch * 3 + variant) % 4);
            var tip = new Vector3(Mathf.Cos(angle) * reach, level + .24f, Mathf.Sin(angle) * reach);
            AddTaperedCylinder(tool, new Vector3(0, level, 0), tip, .014f, .005f, 4, brown);
        }

        // A narrow column keeps the shelterbelt silhouette, while overlapping
        // lobes preserve a leafy mass at every distance. A single smooth cone
        // collapsed to a sharp, oversized leaf shape in the rider view.
        var spread = (variant % 4) switch { 1 => 1.10f, 2 => .92f, 3 => 1.04f, _ => 1f };
        var segments = tier == VegetationDetailTier.Near ? 8 : tier == VegetationDetailTier.Medium ? 6 : 5;
        var leaf = (variant % 4) switch
        {
            1 => new Color(.25f, .32f, .21f),
            2 => new Color(.23f, .30f, .20f),
            3 => new Color(.26f, .33f, .22f),
            _ => new Color(.24f, .31f, .21f)
        };
        var lobeCount = tier == VegetationDetailTier.Near ? 10
            : tier == VegetationDetailTier.Medium ? 7 : 4;
        AddEllipsoid(tool, new Vector3(0, .69f, 0), new Vector3(.115f * spread, .245f, .115f * spread),
            segments, tier == VegetationDetailTier.Far ? 3 : 4, leaf.Darkened(.035f), (ulong)(variant + 317));
        for (var lobe = 0; lobe < lobeCount; lobe++)
        {
            var angle = lobe * Mathf.Tau / lobeCount + variant * .31f
                + .09f * MathF.Sin(lobe * 2.1f + variant);
            var level = .43f + .48f * (lobe % 5) / 4f;
            var radius = (.065f + .055f * ((lobe * 3 + variant) % 5) / 4f) * spread;
            var center = new Vector3(MathF.Cos(angle) * radius, level,
                MathF.Sin(angle) * radius);
            var horizontal = (.095f + .035f * ((lobe + variant) % 4) / 3f) * spread;
            var vertical = .10f + .035f * ((lobe * 2 + variant) % 3) / 2f;
            var tone = .94f + .045f * ((lobe + variant) % 4) / 3f;
            AddEllipsoid(tool, center, new Vector3(horizontal, vertical, horizontal * .82f),
                segments, tier == VegetationDetailTier.Far ? 3 : 4,
                new Color(leaf.R * tone, leaf.G * tone, leaf.B * (1.02f - .02f * (lobe % 3))),
                (ulong)(lobe * 13 + variant * 37 + 1));
        }
        return tool.Commit();
    }

    private static Mesh Tree(bool conifer, VegetationDetailTier tier, int variant = 0)
    {
        var tool = NewSurface();
        var brown = new Color(.31f, .24f, .17f);
        variant = Math.Abs(variant) % 8;
        var leanAngle = variant * 2.399963f;
        var leanMagnitude = new[] { .02f, .075f, .11f, .045f, .13f, .065f, .095f, .035f }[variant];
        var lean = new Vector2(MathF.Cos(leanAngle) * leanMagnitude,
            MathF.Sin(leanAngle) * leanMagnitude);
        var trunkHeight = conifer ? .97f : .55f;
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(lean.X, trunkHeight, lean.Y),
            conifer ? .040f : .042f, conifer ? .010f : .018f, 7, brown);
        if (conifer)
        {
            AddConiferCanopy(tool, tier, variant);
        }
        else
        {
            if (tier != VegetationDetailTier.Far)
            {
                var branchCount = tier == VegetationDetailTier.Near ? 6 : 4;
                for (var branch = 0; branch < branchCount; branch++)
                {
                    var angle = Mathf.Tau * branch / branchCount + variant * .29f;
                    var level = .34f + .055f * (branch % 3);
                    var reach = .21f + .025f * (branch % 2);
                    var tipHeight = .66f + .07f * ((branch + variant) % 3);
                    var trunkAtLevel = new Vector3(lean.X * level / trunkHeight, level,
                        lean.Y * level / trunkHeight);
                    var tip = new Vector3(lean.X * tipHeight / trunkHeight + Mathf.Cos(angle) * reach,
                        tipHeight, lean.Y * tipHeight / trunkHeight + Mathf.Sin(angle) * reach);
                    AddTaperedCylinder(tool, trunkAtLevel, tip, .021f, .008f, 5,
                        new Color(.30f, .23f, .17f));
                }
            }
            var shapeSpread = new[] { 1.00f, 1.27f, .82f, 1.10f, 1.37f, .91f, 1.16f, .87f }[variant];
            var heightScale = new[] { 1.00f, .79f, 1.23f, .91f, .82f, 1.31f, 1.09f, .96f }[variant];
            AddBroadleafCanopy(tool, tier, variant, shapeSpread, heightScale, lean);
        }
        return tool.Commit();
    }

    private static Mesh EnvironmentalShrub(VegetationDetailTier tier, int variant, bool dryland)
    {
        variant = Math.Abs(variant) % 6;
        var tool = NewSurface();
        var random = new Random(unchecked((int)Mix((ulong)(variant + 2731))));
        var palette = dryland
            ? new[]
            {
                new Color(.42f, .40f, .29f), new Color(.44f, .41f, .30f),
                new Color(.40f, .40f, .30f), new Color(.44f, .41f, .31f),
                new Color(.42f, .41f, .30f), new Color(.41f, .41f, .30f)
            }[variant]
            : new[]
            {
                new Color(.34f, .42f, .28f), new Color(.37f, .44f, .29f),
                new Color(.33f, .40f, .27f), new Color(.37f, .44f, .30f),
                new Color(.35f, .43f, .29f), new Color(.34f, .43f, .28f)
            }[variant];
        var spread = dryland ? .91f : 1f;
        var lobeCount = tier switch
        {
            VegetationDetailTier.Near => 22,
            // Medium is used for the close vegetation tier on the P620 path.
            // Five lobes left obvious individual leaf-shaped gaps in the shrub.
            VegetationDetailTier.Medium => 11,
            _ => 7
        };
        var ringSegments = tier == VegetationDetailTier.Near ? 7 : tier == VegetationDetailTier.Medium ? 6 : 5;
        // One latitude band places every vertex at a pole, so all far-tier
        // ellipsoid triangles collapse to zero area and SurfaceTool commits an
        // empty mesh. Keep two bands at Far so distant shrub silhouettes survive
        // the LOD transition and remain visible on the Compatibility renderer.
        var ringBands = tier == VegetationDetailTier.Far ? 2 : 3;
        // The branch-and-triangle version exposed bare twigs and read as a
        // handful of oversized leaves at rider distance. Use overlapping,
        // irregular matte foliage masses instead. The small dark core anchors
        // the shrub while the lobes create a continuous, broken-edged crown.
        AddEllipsoid(tool, new Vector3(0, .105f, 0),
            new Vector3(.16f * spread, .11f, .15f * spread), ringSegments, ringBands,
            palette.Darkened(.13f), (ulong)(variant * 193 + 271));
        for (var lobe = 0; lobe < lobeCount; lobe++)
        {
            var angle = Mathf.Tau * lobe / lobeCount + variant * .49f
                + Range(random, -.34f, .34f);
            var radius = Range(random, .11f, .25f) * spread;
            var centre = new Vector3(MathF.Cos(angle) * radius,
                Range(random, .15f, .34f), MathF.Sin(angle) * radius * Range(random, .82f, 1.16f));
            // Smaller, more numerous lobes form a continuous low shrub crown
            // instead of reading as a handful of oversized leaves.
            var width = Range(random, .078f, .125f) * spread;
            var height = Range(random, .068f, .112f);
            var shade = (lobe % 4) switch
            {
                0 => palette,
                1 => palette.Darkened(.055f),
                2 => palette.Lightened(.035f),
                _ => palette.Darkened(.02f)
            };
            AddEllipsoid(tool, centre, new Vector3(width, height, width * Range(random, .78f, 1.18f)),
                ringSegments, ringBands, shade, (ulong)(variant * 733 + lobe * 29 + 0x4B1));
        }
        var mesh = tool.Commit();
        if (mesh.GetSurfaceCount() == 0)
            throw new InvalidOperationException($"Environmental shrub LOD is empty: tier={tier}, variant={variant}");
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            MetallicSpecular = 0f,
            Roughness = 1f
        });
        return mesh;
    }

    private static Mesh EnvironmentalConifer(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 8;
        var tool = NewSurface();
        var brown = new Color(.25f, .20f, .15f);
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(0, .97f, 0), .026f, .008f, 7, brown);
        AddEnvironmentalConiferCanopy(tool, tier, variant);
        return tool.Commit();
    }

    private static void AddEnvironmentalConiferCanopy(SurfaceTool tool,
        VegetationDetailTier tier, int variant)
    {
        var random = new Random(unchecked((int)Mix((ulong)(variant + 4703))));
        var spread = (variant % 4) switch { 0 => .94f, 1 => 1.08f, 2 => .88f, _ => 1.02f };
        var green = (variant % 4) switch
        {
            0 => new Color(.20f, .29f, .20f),
            1 => new Color(.22f, .30f, .21f),
            2 => new Color(.19f, .28f, .20f),
            _ => new Color(.23f, .31f, .21f)
        };
        var foliage = green.Lightened(.02f * (variant % 3));
        var segments = tier == VegetationDetailTier.Near ? 9 : tier == VegetationDetailTier.Medium ? 7 : 5;
        AddConeSection(tool, .22f, .36f * spread, .50f, .28f * spread,
            segments, foliage.Darkened(.05f));
        AddConeSection(tool, .44f, .29f * spread, .72f, .19f * spread,
            segments, foliage);
        AddConeSection(tool, .65f, .20f * spread, .96f, .012f,
            segments, foliage.Lightened(.015f));

        var whorls = tier switch
        {
            VegetationDetailTier.Near => 4,
            VegetationDetailTier.Medium => 3,
            _ => 2
        };
        var branchesPerWhorl = 3;
        var crownSegments = tier == VegetationDetailTier.Near ? 5 : 4;
        for (var whorl = 0; whorl < whorls; whorl++)
        {
            var t = whorl / (float)Math.Max(1, whorls - 1);
            var centreY = .32f + .54f * t;
            var envelope = 1f - .58f * t;
            for (var branch = 0; branch < branchesPerWhorl; branch++)
            {
                var angle = Mathf.Tau * branch / branchesPerWhorl + whorl * .61f
                    + variant * .23f + Range(random, -.16f, .16f);
                var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                var branchStart = new Vector3(0, centreY, 0);
                var length = (.18f + .22f * envelope) * spread * Range(random, .90f, 1.08f);
                var branchTip = direction * length + Vector3.Up * Range(random, .02f, .08f);
                AddTaperedCylinder(tool, branchStart, branchTip, .011f, .003f,
                    tier == VegetationDetailTier.Near ? 4 : 3,
                    new Color(.27f, .20f, .14f).Lightened(.025f * (branch % 2)));
                var radius = (.075f + .052f * envelope) * spread;
                AddEllipsoid(tool, branchTip + direction * .018f,
                    new Vector3(radius, radius * .70f, radius * .82f),
                    crownSegments, 2, foliage.Lightened(.015f * (branch % 3)),
                    (ulong)(variant * 79 + whorl * 11 + branch + 503));
            }
        }
    }

    /// <summary>
    /// Crossed, alpha-cutout tree cards preserve a detailed crown silhouette at a
    /// small geometry cost. The broadleaf cutout is baked from Poly Haven's CC0
    /// Tree Small 02 source; the radiata-style pine cutout is generated by WODRA.
    /// </summary>
    private static Mesh EnvironmentalAtlasTree(string kind, VegetationDetailTier tier, int variant)
    {
        var isConifer = kind == "conifer";
        var texturePath = isConifer
            ? "res://Assets/World/VisualStudy/pine.png"
            : "res://Assets/World/VisualStudy/broadleaf.png";
        var texture = GD.Load<Texture2D>(texturePath);
        if (texture is null)
            return isConifer ? EnvironmentalConifer(tier, variant) : EnvironmentalBroadleaf(tier, variant);

        var planes = tier switch
        {
            VegetationDetailTier.Near => 4,
            VegetationDetailTier.Medium => 3,
            _ => 2
        };
        var halfWidth = kind == "poplar" ? .265f : isConifer ? .41f : .39f;
        var angleOffset = (variant % 8) * .137f;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var plane = 0; plane < planes; plane++)
        {
            // Equally spaced plane directions avoid a dominant flat side view.
            var angle = angleOffset + Mathf.Pi * plane / planes;
            var across = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * halfWidth;
            AddTexturedTreeQuad(tool, -across, across, Vector3.Zero, Vector3.Up);
        }

        var mesh = tool.Commit();
        _environmentalFoliageShader ??= GD.Load<Shader>(EnvironmentalFoliageShaderPath);
        Material material;
        if (_environmentalFoliageShader is not null)
        {
            var shaderMaterial = new ShaderMaterial { Shader = _environmentalFoliageShader };
            shaderMaterial.SetShaderParameter("foliage_texture", texture);
            shaderMaterial.SetShaderParameter("palette_tint", isConifer
                ? new Vector3(.51f, .61f, .43f)
                : new Vector3(.52f, .61f, .41f));
            shaderMaterial.SetShaderParameter("saturation", .18f);
            shaderMaterial.SetShaderParameter("cutout_threshold", .34f);
            material = shaderMaterial;
        }
        else
        {
            material = new StandardMaterial3D
            {
                AlbedoTexture = texture,
                AlbedoColor = isConifer ? new Color(.66f, .72f, .60f) : new Color(.66f, .73f, .59f),
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
                AlphaScissorThreshold = .34f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
                Roughness = 1f,
                Metallic = 0f
            };
        }
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    private static void AddTexturedTreeQuad(SurfaceTool tool, Vector3 bottomLeft, Vector3 bottomRight,
        Vector3 up, Vector3 top)
    {
        var vertices = new[]
        {
            bottomLeft + up, bottomRight + up, bottomRight + top, bottomLeft + top,
            bottomRight + up, bottomLeft + up, bottomLeft + top, bottomRight + top
        };
        var uvs = new[]
        {
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0),
            new Vector2(1, 1), new Vector2(0, 1), new Vector2(0, 0), new Vector2(1, 0)
        };
        var order = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 };
        for (var i = 0; i < order.Length; i++)
        {
            tool.SetColor(Colors.White);
            tool.SetUV(uvs[order[i]]);
            tool.AddVertex(vertices[order[i]]);
        }
    }

    private static Mesh EnvironmentalBroadleaf(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 8;
        var tool = NewSurface();
        var trunk = new Color(.29f + .010f * (variant % 3), .23f + .008f * (variant % 2), .17f);
        var random = new Random(unchecked((int)Mix((ulong)(variant + 901))));
        var crownSpread = (variant % 3) switch { 0 => .92f, 1 => 1.08f, _ => 1f };
        var leanAngle = Mathf.Tau * variant / 8f;
        var lean = new Vector2(MathF.Cos(leanAngle), MathF.Sin(leanAngle))
            * (.014f + .012f * (variant % 3));
        // Mature broadleaf crowns begin lower on the stem. The old .70-.81
        // attachment left a long bare pole below a small crown at rider scale.
        var trunkTop = .59f + .022f * (variant % 4);
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(lean.X * .25f, trunkTop, lean.Y * .25f),
            .022f, .006f, tier == VegetationDetailTier.Near ? 7 : 5, trunk);

        // Keep the branch scaffold compact so the opaque leaf sprays define the
        // silhouette while a few limbs remain visible beneath the canopy.
        var mainBranches = tier switch
        {
            VegetationDetailTier.Near => 4,
            VegetationDetailTier.Medium => 3,
            _ => 2
        };
        var branchTips = new List<Vector3>(mainBranches * 3);
        for (var branch = 0; branch < mainBranches; branch++)
        {
            var angle = Mathf.Tau * branch / mainBranches + variant * .31f
                + Range(random, -.24f, .24f);
            var startY = Range(random, .36f, .52f);
            var reach = Range(random, .20f, .30f) * crownSpread;
            var tip = new Vector3(lean.X + MathF.Cos(angle) * reach,
                Range(random, .58f, .73f), lean.Y + MathF.Sin(angle) * reach);
            AddTaperedCylinder(tool, new Vector3(lean.X * .20f, startY, lean.Y * .20f), tip,
                .008f, .0022f, tier == VegetationDetailTier.Near ? 5 : 4,
                trunk.Lightened(.04f * (branch % 3)));
            branchTips.Add(tip);
            if (tier == VegetationDetailTier.Far) continue;
            for (var fork = 0; fork < 1; fork++)
            {
                var forkAngle = angle + (fork == 0 ? -.55f : .62f) + Range(random, -.22f, .22f);
                var forkTip = tip + new Vector3(MathF.Cos(forkAngle) * Range(random, .08f, .16f),
                    Range(random, .025f, .075f), MathF.Sin(forkAngle) * Range(random, .08f, .16f));
                AddTaperedCylinder(tool, tip, forkTip, .0048f, .0015f, 4,
                    trunk.Lightened(.07f + .025f * (fork % 2)));
                branchTips.Add(forkTip);
            }
        }

        var palette = (variant % 6) switch
        {
            0 => new Color(.26f, .34f, .22f),
            1 => new Color(.29f, .36f, .24f),
            2 => new Color(.25f, .32f, .21f),
            3 => new Color(.27f, .35f, .24f),
            4 => new Color(.30f, .36f, .22f),
            _ => new Color(.26f, .33f, .24f)
        };
        // Opaque, overlapping foliage volumes give the tiny pointed leaf meshes
        // a continuous canopy at cycling distance. The leaf sprays break their
        // silhouettes and keep the crowns from reading as repeated spheres.
        AddBroadleafCanopyMasses(tool, tier, variant, crownSpread, lean, palette, random);
        AddBroadleafLeafSprays(tool, tier, variant, crownSpread, lean, palette, branchTips);
        return tool.Commit();
    }

    private static void AddBroadleafLeafSprays(SurfaceTool tool, VegetationDetailTier tier, int variant,
        float spread, Vector2 lean, Color palette, IReadOnlyList<Vector3> branchTips)
    {
        if (tier == VegetationDetailTier.Far)
        {
            var centre = new Vector3(lean.X * .45f, .80f, lean.Y * .45f);
            var crown = new Color(palette.R * .94f, palette.G * .97f, palette.B * .92f);
            AddEllipsoid(tool, centre, new Vector3(.225f * spread, .180f, .220f * spread),
                9, 4, crown, (ulong)(variant * 311 + 719));
            for (var lobe = 0; lobe < 4; lobe++)
            {
                var angle = Mathf.Tau * lobe / 4f + variant * .63f;
                var radius = .125f * spread;
                var offset = new Vector3(MathF.Cos(angle) * radius, .015f * (lobe % 2),
                    MathF.Sin(angle) * radius);
                AddEllipsoid(tool, centre + offset, new Vector3(.115f, .105f, .115f),
                    7, 3, crown * (.94f + .02f * lobe), (ulong)(variant * 127 + lobe + 901));
            }
            return;
        }
        // Each spray is built from small, opaque, pointed leaf meshes arranged
        // in several planes around a short twig. The clusters stay volumetric
        // from the rider view and avoid both alpha-card overdraw and the large
        // faceted spheres from earlier crown experiments.
        var sprayCount = tier switch
        {
            VegetationDetailTier.Near => 112,
            _ => 76
        };
        var leavesPerSpray = tier switch
        {
            VegetationDetailTier.Near => 4,
            _ => 3
        };
        var random = new Random(unchecked(variant * 193 + (int)tier * 719 + 0x219));
        for (var spray = 0; spray < sprayCount; spray++)
        {
            var angle = spray * 2.399963f + variant * .73f + Range(random, -.28f, .28f);
            var radial = Range(random, .075f, .245f) * spread;
            var branchTip = branchTips[spray % branchTips.Count];
            var centre = new Vector3(
                lean.X * .45f + MathF.Cos(angle) * radial,
                Range(random, .555f, .900f),
                lean.Y * .45f + MathF.Sin(angle) * radial * Range(random, .84f, 1.18f));
            centre = centre.Lerp(branchTip, Range(random, .10f, .34f));
            var outward = new Vector3(MathF.Cos(angle), Range(random, .16f, .46f), MathF.Sin(angle)).Normalized();
            var reference = Mathf.Abs(outward.Dot(Vector3.Up)) < .88f ? Vector3.Up : Vector3.Right;
            var side = outward.Cross(reference).Normalized();
            var up = side.Cross(outward).Normalized();
            for (var leaf = 0; leaf < leavesPerSpray; leaf++)
            {
                var leafAngle = Mathf.Tau * leaf / leavesPerSpray + Range(random, -.32f, .32f);
                var plane = side * MathF.Cos(leafAngle) + up * MathF.Sin(leafAngle);
                var direction = (outward * Range(random, .42f, .77f)
                    + plane * Range(random, -.36f, .36f) + Vector3.Up * Range(random, -.12f, .24f)).Normalized();
                // These leaves represent small sprays from the bike camera,
                // rather than botany-scale single leaves that disappeared at
                // 10–30 m and left the branches bare.
                // These are small leaflets in a larger canopy. The earlier
                // 7–12% crown-length leaves expanded to roughly half a metre
                // after tree normalization and read as individual paddles.
                var leafLength = tier switch
                {
                    VegetationDetailTier.Near => Range(random, .022f, .038f),
                    _ => Range(random, .026f, .042f)
                };
                var halfWidth = leafLength * Range(random, .20f, .29f);
                var root = centre + plane * Range(random, -.012f, .012f)
                    + direction * Range(random, -.008f, .006f);
                var midpoint = root + direction * leafLength * .52f;
                var tip = root + direction * leafLength;
                var rootLeft = root - plane * halfWidth * .22f;
                var rootRight = root + plane * halfWidth * .22f;
                var midLeft = midpoint - plane * halfWidth;
                var midRight = midpoint + plane * halfWidth;
                var leafColor = palette * Range(random, .87f, 1.08f);
                AddLitLeafTriangle(tool, rootLeft, midLeft, tip, leafColor);
                AddLitLeafTriangle(tool, tip, midRight, rootRight, leafColor);
            }
        }
    }

    private static void AddBroadleafCanopyMasses(SurfaceTool tool, VegetationDetailTier tier,
        int variant, float spread, Vector2 lean, Color palette, Random random)
    {
        var centre = new Vector3(lean.X * .42f, .735f, lean.Y * .42f);
        var segmentCount = tier == VegetationDetailTier.Near ? 8 : tier == VegetationDetailTier.Medium ? 7 : 5;
        // Small canopy clusters make a broken broadleaf crown. Large, evenly
        // spaced ellipsoids hid the leaf sprays and read as oversized pads.
        AddEllipsoid(tool, centre,
            new Vector3(.042f * spread, .045f, .046f * spread), segmentCount,
            tier == VegetationDetailTier.Near ? 4 : 3,
            palette.Lightened(.012f), (ulong)(variant * 311 + 719));
        var lobes = tier switch
        {
            VegetationDetailTier.Near => 22,
            VegetationDetailTier.Medium => 15,
            _ => 7
        };
        for (var lobe = 0; lobe < lobes; lobe++)
        {
            var angle = Mathf.Tau * lobe / lobes + variant * .63f + Range(random, -.37f, .37f);
            var radius = Range(random, .085f, .220f) * spread;
            var lobeCentre = centre + new Vector3(MathF.Cos(angle) * radius,
                Range(random, -.135f, .135f), MathF.Sin(angle) * radius * Range(random, .76f, 1.18f));
            var size = Range(random, .76f, 1.24f);
            var shade = (lobe % 3) switch
            {
                0 => palette,
                1 => palette.Darkened(.035f),
                _ => palette.Lightened(.025f)
            };
            AddEllipsoid(tool, lobeCentre,
                new Vector3(.028f * size * spread, .037f * size, .031f * size * spread),
                tier == VegetationDetailTier.Near ? 7 : tier == VegetationDetailTier.Medium ? 6 : 4,
                tier == VegetationDetailTier.Near ? 3 : 2,
                shade, (ulong)(variant * 733 + lobe * 29 + 0x4B1));
        }
    }

    private static void AddLitLeafTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        if (normal.LengthSquared() < .001f) return;
        if (normal.Y < 0) normal = -normal;
        AddTriangle(tool, a, b, c, normal, normal, normal, color);
        AddTriangle(tool, c, b, a, normal, normal, normal, color);
    }

    private static Mesh EnvironmentalCabbageTree(VegetationDetailTier tier, int variant)
    {
        var tool = NewSurface();
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(0, .84f, 0), .060f, .034f, 7,
            new Color(.34f, .25f, .17f));
        var leafCount = tier switch
        {
            VegetationDetailTier.Near => 17 + variant % 3,
            VegetationDetailTier.Medium => 12 + variant % 2,
            _ => 8
        };
        var segments = tier == VegetationDetailTier.Near ? 4 : 3;
        var lengthScale = variant switch { 1 => .89f, 2 => 1.06f, 3 => .96f, 4 => .92f, 5 => 1.02f, _ => 1f };
        for (var leaf = 0; leaf < leafCount; leaf++)
        {
            var angle = leaf * Mathf.Tau / leafCount + variant * .21f + .06f * (leaf % 3);
            var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var priorA = new Vector3(0, .80f, 0);
            var priorB = priorA + side * .014f;
            // Scale the source fronds to recognisable cabbage-tree leaves.
            // Older dimensions expanded them to multi-metre spears after the
            // tree was normalised to its mature world height.
            var length = (.16f + .055f * ((leaf + variant) % 4)) * lengthScale;
            for (var segment = 1; segment <= segments; segment++)
            {
                var t = segment / (float)segments;
                var centre = direction * (length * t * t)
                + Vector3.Up * (.81f + .10f * MathF.Sin(t * Mathf.Pi * .83f) - .035f * t);
                var width = .008f * (1f - t * .84f) * (.90f + .10f * ((leaf + variant) % 3));
                var left = centre - side * width;
                var right = centre + side * width;
                var colourVariation = .012f * ((leaf + variant) % 4);
                AddTwoSidedQuad(tool, priorA, priorB, left, right,
                    new Color(.27f + colourVariation, .35f + colourVariation, .21f + colourVariation * .5f));
                priorA = left;
                priorB = right;
            }
        }
        return tool.Commit();
    }

    private static void AddConiferCanopy(SurfaceTool tool, VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 8;
        var random = new Random(unchecked((int)Mix((ulong)(variant + 1409))));
        var whorls = tier switch
        {
            VegetationDetailTier.Near => 7,
            VegetationDetailTier.Medium => 5,
            _ => 3
        };
        var branchesPerWhorl = tier switch
        {
            VegetationDetailTier.Near => 5,
            VegetationDetailTier.Medium => 4,
            _ => 3
        };
        var spread = variant switch { 1 => 1.12f, 2 => .88f, 3 => 1.04f, 4 => .94f, 5 => 1.16f, 6 => .91f, 7 => 1.07f, _ => 1f };
        var green = (variant % 4) switch
        {
            0 => new Color(.22f, .32f, .21f),
            1 => new Color(.24f, .34f, .22f),
            2 => new Color(.21f, .31f, .22f),
            _ => new Color(.25f, .34f, .22f)
        };
        var bark = new Color(.27f, .20f, .14f);
        // Conifers carry a continuous, broken-edged needle mass through the
        // centre of each whorl. The previous branch-tip-only crowns exposed
        // long brown sticks and read as dead trees at rider distance.
        var tierSegments = tier == VegetationDetailTier.Near ? 10 : tier == VegetationDetailTier.Medium ? 8 : 6;
        var foliageTone = new[] { .94f, 1.02f, .97f, 1.05f }[variant % 4];
        var foliage = new Color(green.R * foliageTone, green.G * foliageTone, green.B * foliageTone);
        AddConeSection(tool, .22f, .37f * spread, .50f, .30f * spread, tierSegments, foliage.Darkened(.035f));
        AddConeSection(tool, .43f, .31f * spread, .70f, .22f * spread, tierSegments, foliage);
        AddConeSection(tool, .63f, .23f * spread, .86f, .13f * spread, tierSegments, foliage.Lightened(.015f));
        AddConeSection(tool, .79f, .14f * spread, .98f, .012f, tierSegments, foliage);
        for (var whorl = 0; whorl < whorls; whorl++)
        {
            var t = whorl / (float)Math.Max(1, whorls - 1);
            var centreY = .31f + .59f * t + Range(random, -.025f, .025f);
            var envelope = MathF.Pow(Math.Max(.04f, 1f - t), .62f);
            var branchLength = (.12f + .31f * envelope) * spread * Range(random, .88f, 1.10f);
            for (var branch = 0; branch < branchesPerWhorl; branch++)
            {
                var angle = Mathf.Tau * branch / branchesPerWhorl + whorl * .57f
                    + variant * .31f + Range(random, -.14f, .14f);
                var branchStart = new Vector3(0, centreY - .035f, 0);
                var branchTip = new Vector3(MathF.Cos(angle) * branchLength,
                    centreY + .035f + Range(random, -.02f, .035f), MathF.Sin(angle) * branchLength);
                AddTaperedCylinder(tool, branchStart, branchTip,
                    tier == VegetationDetailTier.Near ? .013f : .010f, .0045f,
                    tier == VegetationDetailTier.Near ? 5 : 4, bark);
                var leafRadius = (.10f + .075f * envelope) * spread * Range(random, .88f, 1.14f);
                var crown = branchTip + new Vector3(MathF.Cos(angle) * .035f, .018f, MathF.Sin(angle) * .035f);
                var tone = Range(random, .92f, 1.08f);
                var colour = new Color(green.R * tone, green.G * tone, green.B * Range(random, .94f, 1.05f));
                AddEllipsoid(tool, crown, new Vector3(leafRadius, leafRadius * .68f,
                    leafRadius * Range(random, .78f, 1.12f)),
                    tier == VegetationDetailTier.Near ? 7 : tier == VegetationDetailTier.Medium ? 6 : 4,
                    tier == VegetationDetailTier.Near ? 4 : 3,
                    colour, (ulong)(variant * 101 + whorl * 13 + branch + 811));
            }
        }
    }

    private static void AddBroadleafCanopy(SurfaceTool tool, VegetationDetailTier tier,
        int variant, float spread, float heightScale, Vector2 lean)
    {
        // A rounded central crown and a few overlapping lobes read as a leafy
        // canopy at rider distance. Every lobe remains part of one opaque mesh,
        // so there are no large leaf cards, transparency sorting or dark seams.
        var baseColour = variant switch
        {
            0 => new Color(.255f, .325f, .205f),
            1 => new Color(.275f, .340f, .210f),
            2 => new Color(.245f, .315f, .195f),
            3 => new Color(.265f, .330f, .220f),
            4 => new Color(.285f, .345f, .210f),
            5 => new Color(.250f, .320f, .220f),
            6 => new Color(.265f, .315f, .200f),
            _ => new Color(.255f, .345f, .210f)
        };
        var segments = tier == VegetationDetailTier.Near ? 10 : tier == VegetationDetailTier.Medium ? 8 : 6;
        var rings = tier == VegetationDetailTier.Near ? 4 : tier == VegetationDetailTier.Medium ? 3 : 2;
        // Lift and widen the central leaf mass so crown lobes join into a
        // continuous canopy. The earlier small core left outer lobes separated
        // like berries around bare branches, most visibly at medium and far
        // distance. Keep a slightly asymmetric crown across variants.
        var crownHeight = variant switch { 1 => .71f, 2 => .66f, 3 => .74f, 4 => .67f, 5 => .76f, _ => .70f };
        var coreWidth = tier switch
        {
            VegetationDetailTier.Near => .235f,
            VegetationDetailTier.Medium => .245f,
            _ => .255f
        };
        var coreHeight = tier == VegetationDetailTier.Far ? .185f : .20f;
        AddEllipsoid(tool, new Vector3(lean.X * .7f, crownHeight, lean.Y * .7f), new Vector3(coreWidth * spread,
            coreHeight * heightScale, coreWidth * (.92f + .035f * (variant % 3))),
            segments, rings, baseColour, (ulong)(variant + 71));

        var lobes = tier switch
        {
            VegetationDetailTier.Near => 18 + variant % 5,
            VegetationDetailTier.Medium => 13 + variant % 4,
            _ => 7 + variant % 3
        };
        for (var lobe = 0; lobe < lobes; lobe++)
        {
            var angle = lobe * Mathf.Tau / lobes + variant * .81f
                + .12f * MathF.Sin(lobe * 2.37f + variant * .71f);
            var radius = (.09f + .11f * ((lobe * 5 + variant * 3) % 11) / 10f) * spread;
            var verticalDrift = .055f * MathF.Sin(angle * 1.7f + variant * .83f)
                + .018f * ((lobe + variant) % 3);
            var center = new Vector3(MathF.Cos(angle) * radius + lean.X,
                (crownHeight - .015f + verticalDrift) * heightScale,
                MathF.Sin(angle) * radius * (.88f + .03f * (lobe % 3)) + lean.Y);
            var lobeWidth = (.078f + .045f * ((lobe * 7 + 2 * variant) % 9) / 8f) * spread;
            var tone = .96f + .018f * ((lobe + variant) % 4);
            var colour = new Color(baseColour.R * tone,
                baseColour.G * (.90f + .035f * ((lobe + variant) % 4)),
                baseColour.B * (.92f + .025f * (lobe % 3)));
            AddEllipsoid(tool, center, new Vector3(lobeWidth,
                (.052f + .022f * ((lobe * 3 + variant) % 7) / 6f) * heightScale,
                lobeWidth * (.88f + .025f * (lobe % 3))),
                segments, rings,
                colour, (ulong)(lobe + variant * 17 + 1));
        }
    }

    private static Mesh Shrub(VegetationDetailTier tier, int variant = 0)
    {
        var tool = NewSurface();
        variant = Math.Abs(variant) % 4;
        var (sprigs, segments, rings) = tier switch
        {
            VegetationDetailTier.Near => (7 + variant % 3, 6, 4),
            VegetationDetailTier.Medium => (5 + variant % 2, 5, 3),
            _ => (4, 5, 3)
        };
        for (var index = 0; index < sprigs; index++)
        {
            var angle = index * Mathf.Tau / sprigs + .21f * (index % 3) + variant * .27f;
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var root = new Vector3(0, .06f, 0);
            var tip = direction * (.18f + .035f * ((index + variant) % 3))
                + Vector3.Up * (.40f + .055f * ((index + variant) % 4));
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
                var width = .095f + .014f * ((index + leaf + variant) % 4);
                AddEllipsoid(tool, center, new Vector3(width * 1.22f, .116f + .01f * (leaf % 2), width * .82f),
                    segments, rings,
                        new Color(.25f + .023f * ((index + leaf + variant) % 3),
                        .37f + .022f * ((index + variant) % 3),
                        .18f + .018f * ((index + 2 * leaf + variant) % 4)),
                    (ulong)(index * 3 + leaf + 6));
            }
        }
        return tool.Commit();
    }

    private static Mesh Fern(VegetationDetailTier tier, int variant = 0)
    {
        var tool = NewSurface();
        variant = Math.Abs(variant) % 4;
        var (fronds, leafPairs, stemSegments) = tier switch
        {
            VegetationDetailTier.Near => (7 + variant % 2, 5 + variant % 2, 2),
            VegetationDetailTier.Medium => (5 + variant % 2, 4, 2),
            _ => (3, 2, 1)
        };
        for (var frond = 0; frond < fronds; frond++)
        {
            var angle = frond * Mathf.Tau / fronds + .12f * (frond % 3) + variant * .23f;
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            // Adult ground ferns are broad, low rosettes. The earlier steep
            // arch made this mesh read as a miniature conifer from the rider
            // camera. Carry the fronds farther across the ground and keep the
            // leaf tips below knee height after instance scaling.
            var length = (.76f + .070f * (frond % 4)) * (variant switch { 1 => .92f, 2 => 1.08f, _ => 1f });
            var spread = .34f + .16f * (frond % 4) / 3f;
            var prior = FrondPoint(direction, 0, length, spread);
            for (var segment = 1; segment <= stemSegments; segment++)
            {
                var t = segment / (float)stemSegments;
                var next = FrondPoint(direction, t, length, spread);
                AddTaperedCylinder(tool, prior, next, .011f * (1 - t * .42f), .007f * (1 - t * .3f), 4,
                    new Color(.48f, .36f, .23f));
                prior = next;
            }
            for (var leaf = 1; leaf <= leafPairs; leaf++)
            {
                var t = .14f + .77f * leaf / (leafPairs + 1f);
                var root = FrondPoint(direction, t, length, spread);
                    var leafLength = (.145f + .055f * (frond % 3)) * (1 - .32f * t);
                for (var sign = -1; sign <= 1; sign += 2)
                {
                    // Narrow, raised pinnae keep the fern's compound frond
                    // silhouette visible without forming a dark flat leaf card.
                    var leafletWidth = .040f * (1 - .48f * t);
                    var bladeStart = root + direction * leafletWidth;
                    var bladeEnd = root + side * sign * leafLength
                        + direction * (.035f * (1 - t)) + Vector3.Up * (.030f + .045f * (1 - t));
                    var bladeFarEdge = bladeEnd + direction * leafletWidth * .36f;
                    var colourVariation = .025f * ((leaf + frond) % 3);
                    AddTwoSidedQuad(tool, root - direction * leafletWidth, bladeStart,
                        bladeEnd, bladeFarEdge,
                    new Color(.30f + colourVariation, .42f + colourVariation, .22f + colourVariation * .5f));
                }
            }
        }
        return tool.Commit();
    }

    private static Vector3 FrondPoint(Vector3 direction, float t, float length, float spread) =>
        direction * (spread * t * t) + Vector3.Up * (.035f + length * .34f * Mathf.Sin(t * Mathf.Pi * .50f));

    private static Mesh CabbageTree(VegetationDetailTier tier)
    {
        var tool = NewSurface();
        AddTaperedCylinder(tool, Vector3.Zero, new Vector3(0, .78f, 0), .065f, .035f, 7,
            new Color(.48f, .33f, .21f));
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
                    new Color(.31f + .025f * (leaf % 4), .43f, .22f + .02f * (segment % 3)));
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
                    new Color(.34f + .025f * (leaf % 3), .45f, .24f + .025f * (segment % 3)));
                priorA = left;
                priorB = right;
            }
        }
        return tool.Commit();
    }

    private static Mesh Grass(string kind, VegetationDetailTier tier, int variant = 0)
    {
        if (kind == "tussock") return Tussock(tier, variant);
        var tool = NewSurface();
        variant = Math.Abs(variant) % 4;
        var blades = tier switch
        {
            VegetationDetailTier.Near => kind == "tussock" ? 34 + variant * 2 : 18 + variant * 2,
            VegetationDetailTier.Medium => kind == "tussock" ? 22 + variant * 2 : 13 + variant * 2,
            _ => kind == "tussock" ? 11 + variant : 8 + variant
        };
        var segments = tier switch
        {
            VegetationDetailTier.Near => 4,
            VegetationDetailTier.Medium => 3,
            _ => 2
        };
        var isTussock = kind == "tussock";
        var isDryGrass = kind == "dry-grass";
        if (isTussock || isDryGrass)
        {
            // A broad, low base keeps distant tufts reading as grass clumps
            // instead of thin spokes. Tussock remains rounder and taller than
            // the shorter straw-grass form.
            var coreTone = isTussock
                ? new Color(.43f + .008f * variant, .39f + .007f * variant, .28f + .006f * variant)
                : new Color(.38f + .010f * variant, .34f + .009f * variant, .25f + .007f * variant);
            var coreScale = isTussock ? new Vector3(.19f, .045f, .18f) : new Vector3(.22f, .045f, .20f);
            AddEllipsoid(tool, new Vector3(0, .065f, 0), coreScale,
                tier == VegetationDetailTier.Near ? 7 : 6, tier == VegetationDetailTier.Far ? 3 : 4,
                coreTone, (ulong)(31 + variant));
            if (isTussock && tier != VegetationDetailTier.Far)
            {
                for (var clump = 0; clump < 3; clump++)
                {
                    var angle = Mathf.Tau * clump / 3f + variant * .61f;
                    var offset = new Vector3(Mathf.Cos(angle) * .10f, .061f + .008f * (clump % 2),
                        Mathf.Sin(angle) * .10f);
                    AddEllipsoid(tool, offset, new Vector3(.064f, .043f, .060f), 5, 3,
                        coreTone.Lightened(.025f * (clump % 2)), (ulong)(39 + clump + variant));
                }
            }
        }
        for (var blade = 0; blade < blades; blade++)
        {
            var bunchCount = isTussock ? 7 : 2 + variant % 2;
            var bunch = blade % bunchCount;
            var bunchAngle = bunch * Mathf.Tau / bunchCount + variant * .19f
                + .13f * MathF.Sin(bunch * 2.17f + variant * .71f);
            var bunchCenter = new Vector3(Mathf.Cos(bunchAngle) * (kind == "tussock" ? .055f : .035f), .018f,
                Mathf.Sin(bunchAngle) * (kind == "tussock" ? .055f : .035f));
            var bladesPerBunch = Math.Max(1, (blades + bunchCount - 1) / bunchCount);
            var bladeInBunch = blade / bunchCount;
            var fan = (bladeInBunch - (bladesPerBunch - 1) * .5f) * .19f;
            var angle = bunchAngle + fan + .11f * MathF.Sin(blade * 2.41f + variant * 1.7f);
            var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var side = direction.Cross(Vector3.Up).Normalized();
            var tussock = kind == "tussock";
            var variantHeight = variant switch { 1 => 1.10f, 2 => .90f, _ => 1f };
            var height = tussock ? (.68f + .27f * (blade % 7) / 6f) * variantHeight
                : kind == "dry-grass" ? (.60f + .22f * (blade % 5) / 4f) * variantHeight
                : .55f + .15f * (blade % 5) / 4f;
            var reach = (tussock ? .36f : kind == "dry-grass" ? .32f : .25f)
                * (variant switch { 1 => .92f, 2 => 1.10f, 3 => .82f, _ => 1f });
            var priorA = bunchCenter;
            var bladeWidth = tussock ? .012f : kind == "dry-grass" ? .022f : .026f;
            var priorB = bunchCenter + side * bladeWidth;
            for (var segment = 1; segment <= segments; segment++)
            {
                var t = segment / (float)segments;
                var center = bunchCenter + direction * (reach * MathF.Pow(t, 1.35f))
                    + Vector3.Up * (height * MathF.Sin(t * Mathf.Pi * (tussock ? .96f : .76f))
                        * (1f - t * (tussock ? .32f : .10f)));
                var width = bladeWidth * (1 - t * (tussock ? .82f : .88f));
                var left = center - side * width;
                var right = center + side * width;
                var dryland = kind is "dry-grass" or "tussock";
                var shade = (tussock ? .40f + .010f * (blade % 7) : .36f + .010f * (blade % 6))
                    + variant * .006f;
                var tint = dryland
                    ? new Color(shade + .10f, shade + .06f, shade - .025f)
                    : new Color(shade - .03f, shade + .08f, shade * .58f);
                var bladeTint = tint.Lerp(new Color(.50f, .42f, .25f), t * .14f);
                AddTwoSidedQuad(tool, priorA, priorB, left, right, bladeTint);
                priorA = left;
                priorB = right;
            }
        }
        return tool.Commit();
    }

    private static Mesh EnvironmentalFern(VegetationDetailTier tier, int variant)
    {
        variant = Math.Abs(variant) % 8;
        var tool = NewSurface();
        var palettes = new[]
        {
            new Color(.32f, .43f, .27f), new Color(.34f, .45f, .28f),
            new Color(.31f, .41f, .26f), new Color(.35f, .46f, .29f),
            new Color(.32f, .43f, .25f), new Color(.31f, .44f, .28f),
            new Color(.34f, .43f, .27f), new Color(.32f, .45f, .27f)
        };
        var foliage = palettes[variant];
        var frondCount = tier switch
        {
            VegetationDetailTier.Near => 9 + variant % 2,
            VegetationDetailTier.Medium => 6 + variant % 2,
            _ => 4
        };
        var leafletPairs = tier switch
        {
            VegetationDetailTier.Near => 7,
            VegetationDetailTier.Medium => 5,
            _ => 3
        };
        var spread = (variant % 4) switch { 0 => .94f, 1 => 1.08f, 2 => .88f, _ => 1.02f };
        var heightVariation = (variant % 3) switch { 0 => .94f, 1 => 1.08f, _ => 1f };
        AddEllipsoid(tool, new Vector3(0, .025f, 0), new Vector3(.10f, .035f, .10f),
            tier == VegetationDetailTier.Near ? 7 : 5, 2, foliage.Darkened(.22f), (ulong)(variant + 419));

        for (var frond = 0; frond < frondCount; frond++)
        {
            var angle = Mathf.Tau * frond / frondCount + variant * .29f
                + .10f * MathF.Sin(frond * 1.73f + variant * .41f);
            var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var side = new Vector3(-direction.Z, 0, direction.X);
            var length = (.48f + .15f * ((frond * 3 + variant) % 5) / 4f) * spread;
            var height = (.48f + .18f * ((frond * 5 + variant) % 7) / 6f) * heightVariation;
            var root = direction * (.035f + .028f * (frond % 3)) + Vector3.Up * .08f;
            var baseColor = foliage * (.91f + .08f * ((frond + variant) % 4) / 3f);
            var previous = root;
            var rachisSegments = tier == VegetationDetailTier.Near ? 4 : tier == VegetationDetailTier.Medium ? 2 : 2;
            for (var segment = 1; segment <= rachisSegments; segment++)
            {
                var t = segment / (float)rachisSegments;
                var arch = MathF.Sin(MathF.Min(1f, t) * Mathf.Pi * .76f);
                var center = root + direction * (length * t) + Vector3.Up * (height * arch);
                var stemHalfWidth = .009f * (1f - .52f * t);
                var priorA = previous - side * stemHalfWidth;
                var priorB = previous + side * stemHalfWidth;
                var nextA = center - side * stemHalfWidth;
                var nextB = center + side * stemHalfWidth;
                AddTwoSidedQuad(tool, priorA, priorB, nextA, nextB, baseColor.Darkened(.10f));
                previous = center;
            }

            for (var leaflet = 0; leaflet < leafletPairs; leaflet++)
            {
                var t = .18f + .72f * leaflet / Math.Max(1f, leafletPairs - 1f);
                var arch = MathF.Sin(t * Mathf.Pi * .76f);
                var stem = root + direction * (length * t) + Vector3.Up * (height * arch);
                var envelope = MathF.Sin((.12f + .78f * t) * Mathf.Pi);
                // Narrow pointed pinnae make the fronds read as ferns from the
                // riding camera. The wider quads used in the first pilot read
                // as separate oversize leaves at close range.
                var leafletReach = (.060f + .084f * envelope) * spread;
                var leafletLength = (.068f + .044f * envelope) * spread;
                var tint = baseColor.Lightened(.035f + .055f * envelope);
                foreach (var sign in new[] { -1f, 1f })
                {
                    var rootA = stem - direction * (leafletLength * .24f) + Vector3.Up * .010f;
                    var rootB = stem + direction * (leafletLength * .24f) + Vector3.Up * .014f;
                    var belly = stem + side * (sign * leafletReach * .60f)
                        + direction * (leafletLength * .22f) + Vector3.Up * (.018f + .012f * envelope);
                    var bellyHalfWidth = direction * (leafletLength * .24f);
                    var bellyA = belly - bellyHalfWidth;
                    var bellyB = belly + bellyHalfWidth;
                    var tip = stem + side * (sign * leafletReach)
                        + direction * (leafletLength * .38f) - Vector3.Up * (.010f + .012f * envelope);
                    var pinna = sign < 0 ? tint.Darkened(.045f) : tint;
                    AddTwoSidedTriangle(tool, rootA, rootB, bellyA, pinna);
                    AddTwoSidedQuad(tool, bellyA, rootB, bellyB, tip, pinna);
                    if (tier != VegetationDetailTier.Far)
                        AddTaperedCylinder(tool, stem, tip, .0035f, .0016f, 3, pinna.Darkened(.10f));
                }
            }
        }

        var mesh = NormalizeGroundCoverHeight(tool.Commit());
        ApplyEnvironmentalGrassMaterial(mesh);
        return mesh;
    }

    private static Mesh EnvironmentalTussock(VegetationDetailTier tier, int variant, bool dryland)
    {
        variant = Math.Abs(variant) % 6;
        var random = new Random(unchecked((int)Mix((ulong)(variant * 1987 + (int)tier * 211 + 0x72A1))));
        var tool = NewSurface();
        var palette = dryland ? variant switch
        {
            0 => (Base: new Color(.36f, .35f, .26f), Leaf: new Color(.43f, .39f, .26f)),
            1 => (Base: new Color(.37f, .35f, .25f), Leaf: new Color(.45f, .39f, .25f)),
            2 => (Base: new Color(.35f, .36f, .27f), Leaf: new Color(.42f, .39f, .27f)),
            3 => (Base: new Color(.37f, .36f, .26f), Leaf: new Color(.44f, .40f, .25f)),
            4 => (Base: new Color(.36f, .34f, .26f), Leaf: new Color(.42f, .38f, .26f)),
            _ => (Base: new Color(.35f, .36f, .27f), Leaf: new Color(.41f, .39f, .27f))
        } : variant switch
        {
            0 => (Base: new Color(.33f, .33f, .25f), Leaf: new Color(.42f, .40f, .29f)),
            1 => (Base: new Color(.34f, .33f, .25f), Leaf: new Color(.43f, .41f, .30f)),
            2 => (Base: new Color(.35f, .33f, .26f), Leaf: new Color(.44f, .40f, .29f)),
            3 => (Base: new Color(.34f, .34f, .26f), Leaf: new Color(.42f, .41f, .31f)),
            4 => (Base: new Color(.35f, .32f, .24f), Leaf: new Color(.43f, .39f, .28f)),
            _ => (Base: new Color(.32f, .34f, .25f), Leaf: new Color(.41f, .41f, .30f))
        };
        var heightVariation = variant switch { 1 => .91f, 2 => 1.08f, 3 => .97f, 4 => 1.13f, 5 => .88f, _ => 1f };
        var spreadVariation = variant switch { 1 => 1.12f, 2 => .90f, 3 => .97f, 4 => .86f, 5 => 1.16f, _ => 1f };
        var (leafCount, segmentCount, halfWidth) = tier switch
        {
            VegetationDetailTier.Near => (42 + variant % 5, 4, .015f),
            VegetationDetailTier.Medium => (30 + variant % 4, 3, .011f),
            _ => (18 + variant % 3, 2, .007f)
        };
        // Low basal sheaths only cover the first few centimetres of blade. A
        // dark, broad root looked like a black polygon badge under each plant.
        AddEllipsoid(tool, new Vector3(0, .025f, 0), new Vector3(.105f, .032f, .100f),
            tier == VegetationDetailTier.Near ? 8 : 6, 2,
            palette.Base, (ulong)(variant + 101));
        var tuftCount = tier == VegetationDetailTier.Near ? 4 : tier == VegetationDetailTier.Medium ? 3 : 2;
        var bladesPerTuft = (int)MathF.Ceiling(leafCount / (float)tuftCount);
        var tuftAngle = variant * .41f + Range(random, -.30f, .30f);
        var tuftOffsets = Enumerable.Range(0, tuftCount).Select(tuft =>
        {
            var angle = tuftAngle + Mathf.Tau * tuft / tuftCount + Range(random, -.42f, .42f);
            // Spread the small basal fans far enough to read as a broad tussock
            // clump at bicycle distance instead of a single starburst plant.
            var radius = Range(random, .060f, .16f);
            return new Vector3(MathF.Cos(angle) * radius, .026f + Range(random, -.006f, .014f),
                MathF.Sin(angle) * radius);
        }).ToArray();
        for (var blade = 0; blade < leafCount; blade++)
        {
            var tuft = blade % tuftCount;
            var localBlade = blade / tuftCount;
            var angle = tuftAngle + Mathf.Tau * localBlade / Math.Max(1, bladesPerTuft)
                + tuft * 1.73f + Range(random, -.58f, .58f);
            var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var side = new Vector3(-direction.Z, 0, direction.X);
            // Dryland plants lean into a low, wind-combed tussock silhouette.
            // The earlier steep radial blades read as decorative agave crowns
            // when a field of near-identical plants filled the riding view.
            var height = (.32f + .24f * random.NextSingle()) * heightVariation;
            var reach = (.20f + .24f * random.NextSingle()) * spreadVariation;
            var root = tuftOffsets[tuft] + direction * Range(random, .012f, .040f)
                + side * Range(random, -.026f, .026f);
            var widthVariation = .82f + .18f * random.NextSingle();
            var priorCenter = root;
            var priorHalf = halfWidth * widthVariation;
            var leafTone = .86f + .14f * random.NextSingle();
            var bladeBase = new Color(palette.Leaf.R * leafTone,
                palette.Leaf.G * (.94f + .06f * ((blade + 1) % 4) / 3f),
                palette.Leaf.B * (.93f + .07f * (blade % 3) / 2f));
            for (var segment = 1; segment <= segmentCount; segment++)
            {
                var t = segment / (float)segmentCount;
                var bend = reach * MathF.Pow(t, 1.17f);
                // Most blades lift as a soft arch and settle toward the soil.
                // A few fine stems stay upright, breaking the old sharp radial
                // starburst without turning the plant into a flat grass card.
                var rise = (blade + variant * 3) % 19 == 0
                    ? height * .67f * t * (1f - .20f * t)
                    : height * (.72f * MathF.Sin(t * Mathf.Pi * .70f) + .04f * t);
                var center = root + direction * bend + Vector3.Up * rise
                    + side * (.025f * MathF.Sin(t * Mathf.Pi) * MathF.Sin(angle * 1.7f));
                var taper = .12f + .88f * MathF.Pow(1f - t, 1.12f);
                var half = halfWidth * widthVariation * taper;
                var tipColor = palette.Leaf.Lightened(.035f + .035f * ((blade + variant) % 3));
                var faceColor = bladeBase.Lerp(tipColor, t * .48f);
                AddFoliageVBladeSegment(tool, priorCenter, center, side, priorHalf, half, faceColor);
                priorCenter = center;
                priorHalf = half;
            }
        }
        var mesh = NormalizeGroundCoverHeight(tool.Commit());
        ApplyEnvironmentalGrassMaterial(mesh);
        return mesh;
    }

    /// <summary>Opaque, low polygon ground-cover mass used beyond the medium LOD.</summary>
    private static Mesh EnvironmentalGrassMass(string kind, int variant, bool dryland)
    {
        variant = Math.Abs(variant) % 6;
        var isTussock = kind == "tussock";
        var tool = NewSurface();
        var baseColor = isTussock
            ? dryland ? new Color(.36f, .31f, .22f) : new Color(.30f, .31f, .23f)
            : dryland ? new Color(.37f, .32f, .22f) : new Color(.32f, .33f, .24f);
        var leafColor = isTussock
            ? dryland ? new Color(.43f, .38f, .25f) : new Color(.40f, .40f, .29f)
            : dryland ? new Color(.40f, .35f, .23f) : new Color(.40f, .40f, .29f);
        var variantTone = .92f + variant % 4 * .035f;
        baseColor *= variantTone;
        leafColor *= variantTone;
        // This tier must still read as a plant when a whole spatial batch is
        // evaluated at one LOD distance. Use an opaque low-poly crown with a
        // broad rooted base; tiny blade cards collapsed into pinpricks in the
        // long Central Otago camera views.
        AddEllipsoid(tool, new Vector3(0, .052f, 0), new Vector3(.19f, .052f, .17f),
            5, 1, baseColor, (ulong)(variant + 503));
        // Far plants are opaque landscape silhouettes. Long curved blades at
        // that distance added substantial GPU work while collapsing into the
        // same small tuft on screen, so spend vertices on near and medium
        // models and keep only a few broad shape cues here.
        var bladeCount = isTussock ? 10 : 8;
        const int segmentCount = 1;
        const int tuftCount = 3;
        for (var blade = 0; blade < bladeCount; blade++)
        {
            var tuft = blade % tuftCount;
            var withinTuft = blade / tuftCount;
            var tuftAngle = Mathf.Tau * tuft / tuftCount + variant * .37f
                + .22f * MathF.Sin(tuft * 1.91f + variant * .63f);
            var angle = tuftAngle + (withinTuft - 1f) * .34f
                + .13f * MathF.Sin(blade * 1.91f + variant * .63f);
            var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var side = new Vector3(-direction.Z, 0, direction.X);
            var root = direction * (.030f + .032f * (blade % 3)) + Vector3.Up * .055f;
            var reach = (isTussock ? .28f : .25f) + .11f * ((blade * 3 + variant) % 5) / 4f;
            var height = (isTussock ? .45f : .39f) + .12f * ((blade * 2 + variant) % 4) / 3f;
            var halfWidth = (isTussock ? .027f : .023f) + .007f * (blade % 3);
            var priorCenter = root;
            var priorHalf = halfWidth;
            for (var segment = 1; segment <= segmentCount; segment++)
            {
                var t = segment / (float)segmentCount;
                var rise = MathF.Sin(t * Mathf.Pi * .70f) * (1f - .34f * t);
                var center = root + direction * (reach * MathF.Pow(t, 1.14f))
                    + Vector3.Up * height * rise
                    + side * (.018f * MathF.Sin(t * Mathf.Pi) * MathF.Sin(angle * 1.7f));
                var half = halfWidth * (1f - .80f * t);
                var tipColor = leafColor.Lightened(.035f * (blade % 3));
                AddFoliageVBladeSegment(tool, priorCenter, center, side, priorHalf, half,
                    leafColor.Lerp(tipColor, t * .50f));
                priorCenter = center;
                priorHalf = half;
            }
        }
        var mesh = NormalizeGroundCoverHeight(tool.Commit());
        ApplyEnvironmentalGrassMaterial(mesh);
        return mesh;
    }

    private static Mesh EnvironmentalDryGrass(VegetationDetailTier tier, int variant, bool dryland)
    {
        variant = Math.Abs(variant) % 6;
        var tool = NewSurface();
        var palettes = dryland ? new[]
        {
            new Color(.39f, .37f, .27f), new Color(.42f, .38f, .27f),
            new Color(.38f, .37f, .28f), new Color(.43f, .39f, .28f),
            new Color(.40f, .38f, .29f), new Color(.38f, .36f, .26f)
        } : new[]
        {
            new Color(.40f, .38f, .29f), new Color(.42f, .39f, .28f),
            new Color(.38f, .38f, .30f), new Color(.43f, .39f, .28f),
            new Color(.40f, .39f, .31f), new Color(.41f, .37f, .27f)
        };
        var leaf = palettes[variant];
        var baseTone = dryland ? new Color(.31f, .27f, .18f) : new Color(.34f, .33f, .25f);
        var (bladeCount, segments, halfWidth) = tier switch
        {
            VegetationDetailTier.Near => (38 + variant % 5, 3, .016f),
            VegetationDetailTier.Medium => (26 + variant % 4, 2, .012f),
            _ => (16 + variant % 3, 1, .008f)
        };
        AddEllipsoid(tool, new Vector3(0, .030f, 0), new Vector3(.038f, .016f, .036f),
            tier == VegetationDetailTier.Near ? 7 : 5, 1, baseTone, (ulong)(variant + 211));
        var heightVariation = variant switch { 1 => 1.08f, 2 => .91f, 3 => 1.12f, 4 => .96f, 5 => .88f, _ => 1f };
        var spreadVariation = variant switch { 1 => .90f, 2 => 1.12f, 3 => .96f, 4 => 1.08f, 5 => .86f, _ => 1f };
        for (var blade = 0; blade < bladeCount; blade++)
        {
            var angle = blade * 2.399963f + variant * .47f
                + .12f * MathF.Sin(blade * 1.73f + variant * .31f);
            var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var side = new Vector3(-direction.Z, 0, direction.X);
            var spreadSample = ((blade * 43 + variant * 31) % 101) / 100f;
            var rootRadius = .024f + .078f * MathF.Sqrt(spreadSample);
            var root = direction * rootRadius + Vector3.Up * (.040f + .007f * (blade % 3));
            var lengthFraction = .68f + .32f * ((blade * 3 + variant * 5) % 9) / 8f;
            var height = (.20f + .14f * lengthFraction) * heightVariation;
            var reach = (.16f + .19f * ((blade * 7 + variant * 2) % 9) / 8f) * spreadVariation;
            var widthVariation = .82f + .18f * ((blade + variant * 2) % 5) / 4f;
            var priorCenter = root;
            var priorHalf = halfWidth * widthVariation;
            var tone = .90f + .10f * ((blade * 2 + variant) % 5) / 4f;
            var bladeColor = new Color(leaf.R * tone, leaf.G * (.96f + .04f * (blade % 3) / 2f),
                leaf.B * (.93f + .07f * ((blade + variant) % 4) / 3f));
            for (var segment = 1; segment <= segments; segment++)
            {
                var t = segment / (float)segments;
                // Bend the leaf out from the crown and let its outer third
                // settle back down. Straight radial leaves made a single plant
                // read as a spiky ornamental rosette at the close-up camera.
                var rise = MathF.Sin(t * Mathf.Pi * .72f) * (1f - .56f * t);
                var center = root + direction * (reach * MathF.Pow(t, 1.18f)
                    + .018f * MathF.Sin(t * Mathf.Pi) * MathF.Sin(angle * 1.5f))
                    + Vector3.Up * height * rise;
                var half = halfWidth * widthVariation * (1f - .68f * t);
                AddFoliageVBladeSegment(tool, priorCenter, center, side, priorHalf, half,
                    bladeColor.Lerp(leaf.Lightened(.035f), t * .45f));
                priorCenter = center;
                priorHalf = half;
            }
        }
        var mesh = tool.Commit();
        ApplyEnvironmentalGrassMaterial(mesh);
        return mesh;
    }

    private static void ApplyEnvironmentalGrassMaterial(Mesh mesh) => mesh.SurfaceSetMaterial(0,
        new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            // These meshes author a stable normal for both faces. Per-vertex
            // diffuse lighting restores depth without per-pixel shader cost.
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            BacklightEnabled = false,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            MetallicSpecular = 0f,
            Roughness = 1f
        });

    private static void ApplyEnvironmentalTreeMaterial(Mesh mesh)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            MetallicSpecular = 0f,
            Roughness = 1f,
            Metallic = 0f
        };
        for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            mesh.SurfaceSetMaterial(surface, material);
    }

    private static Mesh Tussock(VegetationDetailTier tier, int variant)
    {
        var tool = NewSurface();
        var blades = tier switch
        {
            VegetationDetailTier.Near => 42 + variant % 3 * 4,
            VegetationDetailTier.Medium => 30 + variant % 2 * 4,
            _ => 20 + variant % 2 * 2
        };
        variant = Math.Abs(variant) % 6;
        var heightVariation = variant switch
        {
            1 => .90f, 2 => 1.10f, 3 => .96f, 4 => 1.04f, 5 => .86f, _ => 1f
        };
        var spreadVariation = variant switch
        {
            1 => 1.10f, 2 => .91f, 3 => 1.04f, 4 => .86f, 5 => 1.18f, _ => 1f
        };
        var baseColour = (variant % 4) switch
        {
            0 => new Color(.52f, .48f, .31f),
            1 => new Color(.56f, .51f, .32f),
            2 => new Color(.50f, .47f, .34f),
            _ => variant < 4 ? new Color(.54f, .49f, .32f) : new Color(.49f, .46f, .30f)
        };

        // Narrow, curved ribbons read as many thin tussock leaves at riding
        // distance. The removed solid core looked like a polygon base plate,
        // while round wires became too dark and sparse in Compatibility.
        var segmentCount = tier == VegetationDetailTier.Near ? 4
            : tier == VegetationDetailTier.Medium ? 3 : 2;
        // Compatibility-rendered blades were sub-pixel at the riding camera
        // and aliased into bright hairlines. Broaden the ribbon at its root and
        // taper it toward the tip so dry tussock reads as a tuft, not wire.
        var halfWidthBase = tier == VegetationDetailTier.Near ? .046f
            : tier == VegetationDetailTier.Medium ? .036f : .026f;
        var bunchCount = tier == VegetationDetailTier.Near ? 7
            : tier == VegetationDetailTier.Medium ? 6 : 5;
        var bladesPerBunch = (blades + bunchCount - 1) / bunchCount;
        for (var blade = 0; blade < blades; blade++)
        {
            var bunch = Math.Min(bunchCount - 1, blade / bladesPerBunch);
            var withinBunch = blade - bunch * bladesPerBunch;
            var fan = (withinBunch - (bladesPerBunch - 1) * .5f) * .11f;
            var angle = Mathf.Tau * bunch / bunchCount + fan + variant * .29f
                + .10f * MathF.Sin(bunch * 2.37f + variant * .61f)
                + .045f * MathF.Sin(blade * 1.91f + variant * .73f);
            var direction = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var side = new Vector3(-direction.Z, 0, direction.X);
            var baseRadius = .008f + .020f * ((blade * 7 + variant * 3) % blades) / Math.Max(1f, blades - 1);
            var reach = (.12f + .12f * ((blade * 5 + variant) % 7) / 6f) * spreadVariation;
            var height = (.60f + .22f * ((blade * 3 + variant) % 9) / 8f) * heightVariation;
            var start = direction * baseRadius + Vector3.Up * .014f;
            var bladeTone = .91f + .08f * ((blade + variant * 2) % 5) / 4f;
            var bladeColour = new Color(baseColour.R * bladeTone,
                baseColour.G * (bladeTone + .025f * (blade % 3)),
                baseColour.B * (bladeTone - .02f * (blade % 2)));
            var priorA = start - side * halfWidthBase;
            var priorB = start + side * halfWidthBase;
            for (var segment = 1; segment <= segmentCount; segment++)
            {
                var t = segment / (float)segmentCount;
                var centre = start + direction * (reach * MathF.Pow(t, 1.42f))
                    + Vector3.Up * height * t * (1f - .14f * t);
                var halfWidth = halfWidthBase * (1f - t * .90f)
                    * (.82f + .18f * ((blade + bunch) % 4) / 3f);
                var left = centre - side * halfWidth;
                var right = centre + side * halfWidth;
                var tint = t > .68f ? bladeColour.Lightened(.035f) : bladeColour;
                AddTwoSidedQuad(tool, priorA, priorB, left, right, tint);
                priorA = left;
                priorB = right;
            }
        }
        return tool.Commit();
    }

    private static Mesh Rock(VegetationDetailTier tier, int variant = 0, bool environmentalStudy = false)
    {
        var tool = NewSurface();
        variant = Math.Abs(variant) % 3;
        var sides = tier switch { VegetationDetailTier.Near => 8, VegetationDetailTier.Medium => 7, _ => 6 };
        var lower = new Vector3[sides];
        var shoulder = new Vector3[sides];
        var crown = new Vector3[sides];
        for (var i = 0; i < sides; i++)
        {
            var angle = Mathf.Tau * i / sides;
            var irregular = .80f + .16f * ((i * 7 + 3 + variant * 2) % 5) / 4f;
            lower[i] = new Vector3(Mathf.Cos(angle) * .36f * irregular, .04f,
                Mathf.Sin(angle) * .41f * irregular);
            shoulder[i] = new Vector3(Mathf.Cos(angle) * .50f * irregular,
                .26f + .06f * ((i * 3 + 1) % 4), Mathf.Sin(angle) * .48f * irregular);
            crown[i] = new Vector3(Mathf.Cos(angle) * .32f * irregular,
                .42f + .08f * ((i * 5 + 2) % 4), Mathf.Sin(angle) * .33f * irregular);
        }
        for (var i = 0; i < sides; i++)
        {
            var next = (i + 1) % sides;
            var tone = .86f + .055f * ((i + variant) % 4);
                var baseStone = !environmentalStudy ? new Color(.38f, .35f, .30f)
                : variant switch
                {
                    0 => new Color(.30f, .31f, .30f),
                    1 => new Color(.34f, .33f, .30f),
                    _ => new Color(.29f, .30f, .29f)
                };
            var stone = baseStone * tone;
            AddFlatTriangle(tool, lower[i], shoulder[i], shoulder[next], stone);
            AddFlatTriangle(tool, lower[i], shoulder[next], lower[next], stone.Darkened(.05f));
            AddFlatTriangle(tool, shoulder[i], crown[i], crown[next], stone.Lightened(.05f));
            AddFlatTriangle(tool, shoulder[i], crown[next], shoulder[next], stone);
            AddFlatTriangle(tool, crown[i], new Vector3(.025f, .59f, -.015f), crown[next], stone.Lightened(.10f));
        }
        return tool.Commit();
    }

    private static Mesh FallenLog(VegetationDetailTier tier)
    {
        var tool = NewSurface();
        var sides = tier switch { VegetationDetailTier.Near => 8, VegetationDetailTier.Medium => 6, _ => 5 };
        AddTaperedCylinder(tool, new Vector3(0, .5f, -.5f), new Vector3(0, .5f, .5f),
            .34f, .30f, sides, new Color(.39f, .29f, .20f));
        AddTaperedCylinder(tool, new Vector3(0, .5f, .49f), new Vector3(0, .5f, .51f),
            .30f, .27f, sides, new Color(.53f, .42f, .29f));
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
            AddTriangle(tool, b0, t1, b1, n0, n1, n1, color);
            AddTriangle(tool, b0, t0, t1, n0, n0, n1, color);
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

    /// <summary>
    /// Grass ribbons are visible from both sides, but should keep one stable
    /// diffuse normal. Flipping normals on the reverse faces created alternating
    /// bright and nearly black blades under the directional sun.
    /// </summary>
    private static void AddFoliageLitQuad(SurfaceTool tool, Vector3 a, Vector3 b,
        Vector3 c, Vector3 d, Color color)
    {
        var geometricNormal = (b - a).Cross(c - a).Normalized();
        if (geometricNormal.LengthSquared() < .001f) return;
        // Thin grass blades turn almost edge-on to the low sun. Using the
        // physical front/back normal made one side nearly black and the other
        // yellow on Compatibility. Give both faces a restrained sky-facing
        // diffuse normal; geometry and directional shadows remain unchanged.
        var diffuseNormal = new Vector3(geometricNormal.X * .28f,
            Math.Max(.84f, Math.Abs(geometricNormal.Y)), geometricNormal.Z * .28f).Normalized();
        AddTriangle(tool, a, b, c, diffuseNormal, color);
        AddTriangle(tool, c, b, a, diffuseNormal, color);
        AddTriangle(tool, b, d, c, diffuseNormal, color);
        AddTriangle(tool, c, d, b, diffuseNormal, color);
    }

    /// <summary>Two shallow faces give a grass blade a folded, volumetric section.</summary>
    private static void AddFoliageVBladeSegment(SurfaceTool tool, Vector3 priorCenter,
        Vector3 center, Vector3 side, float priorHalfWidth, float halfWidth, Color color)
    {
        const float ridgeLift = .08f;
        var priorLeft = priorCenter - side * priorHalfWidth;
        var priorRidge = priorCenter + Vector3.Up * (priorHalfWidth * ridgeLift);
        var priorRight = priorCenter + side * priorHalfWidth;
        var left = center - side * halfWidth;
        var ridge = center + Vector3.Up * (halfWidth * ridgeLift);
        var right = center + side * halfWidth;
        AddFoliageLitTriangle(tool, priorLeft, priorRidge, ridge, color);
        AddFoliageLitTriangle(tool, priorLeft, ridge, left, color);
        AddFoliageLitTriangle(tool, priorRidge, priorRight, right, color);
        AddFoliageLitTriangle(tool, priorRidge, right, ridge, color);
    }

    private static void AddFoliageLitTriangle(SurfaceTool tool, Vector3 a, Vector3 b,
        Vector3 c, Color color)
    {
        var geometricNormal = (b - a).Cross(c - a).Normalized();
        if (geometricNormal.LengthSquared() < .001f) return;
        // The previous .84 minimum pushed every folded face toward the sky and
        // erased relief between dry blades. Keep both sides readable while
        // restoring a little sun and shade across each clump.
        var diffuseNormal = new Vector3(geometricNormal.X * .38f,
            Math.Max(.68f, Math.Abs(geometricNormal.Y)), geometricNormal.Z * .38f).Normalized();
        tool.SetNormal(diffuseNormal);
        tool.SetColor(color);
        tool.AddVertex(a);
        tool.SetNormal(diffuseNormal);
        tool.SetColor(color);
        tool.AddVertex(b);
        tool.SetNormal(diffuseNormal);
        tool.SetColor(color);
        tool.AddVertex(c);
    }

    private static void AddFlatTriangle(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        var normal = (b - a).Cross(c - a).Normalized();
        if (normal.LengthSquared() > .001f) AddTriangle(tool, a, b, c, normal, color);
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
        // Tiny foliage clusters use authored dimensions below 10 cm in mesh
        // space. A 1e-8 squared-area cut-off removed most of their faces and
        // left only trunks and a few coarse cores in generated tree crowns.
        // Keep only genuinely degenerate triangles while preserving the
        // small leaf volumes that the rider camera needs to read as canopy.
        if (face.LengthSquared() < 1e-12f) return;
        if (face.Dot(normalA + normalB + normalC) < 0)
        {
            (b, c) = (c, b);
            (normalB, normalC) = (normalC, normalB);
        }
        tool.SetColor(WodraWorldStyle.CompatibilityVertexColor(color)); tool.SetNormal(normalA.Normalized()); tool.AddVertex(a);
        tool.SetColor(WodraWorldStyle.CompatibilityVertexColor(color)); tool.SetNormal(normalB.Normalized()); tool.AddVertex(b);
        tool.SetColor(WodraWorldStyle.CompatibilityVertexColor(color)); tool.SetNormal(normalC.Normalized()); tool.AddVertex(c);
    }

    private static float Range(Random random, float minimum, float maximum) =>
        Mathf.Lerp(minimum, maximum, random.NextSingle());

    private static ulong Mix(ulong value)
    {
        value ^= value >> 30; value *= 0xBF58476D1CE4E5B9UL;
        value ^= value >> 27; value *= 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }
}
