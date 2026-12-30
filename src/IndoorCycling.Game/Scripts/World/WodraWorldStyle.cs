using System;
using System.Linq;
using Godot;

/// <summary>Shared art direction values for Wodra's route-local world rendering.</summary>
public static class WodraWorldStyle
{
    public static readonly Color Sunlight = new(0.98f, 0.96f, 0.91f);
    public static readonly Color SkyTop = new(0.20f, 0.35f, 0.57f);
    public static readonly Color SkyHorizon = new(0.64f, 0.75f, 0.83f);
    public static readonly Color GroundHorizon = new(0.42f, 0.50f, 0.52f);
    public static readonly Color Grass = new(0.39f, 0.44f, 0.29f);
    public static readonly Color Meadow = new(0.44f, 0.50f, 0.33f);
    public static readonly Color Forest = new(0.25f, 0.36f, 0.23f);
    public static readonly Color Rock = new(0.42f, 0.43f, 0.39f);
    public static readonly Color Asphalt = new(0.20f, 0.21f, 0.22f);

    /// <summary>
    /// Keep authored vertex and instance colours unchanged on Compatibility.
    /// Converting this data to linear made WODRA's procedural foliage nearly
    /// black in the renderer A/B capture; BaseMaterial3D's sRGB vertex option
    /// does not provide the same conversion on the Compatibility backend.
    /// </summary>
    public static Color CompatibilityVertexColor(Color authoredColor) => authoredColor;

    // Balance directional sunlight and broad colour fill. The Compatibility
    // renderer has no practical SSAO path, so near foliage casts the strongest
    // affordable contact cues while the neutral fill keeps shaded terrain legible.
    public const float SunEnergy = 0.84f;
    public const float AmbientEnergy = 0.80f;
    public const float FogDensity = 0.00094f;
    public const float FogAerialPerspective = 0.46f;
    public const float FogSkyAffect = 0.16f;
    public const int ShadowDistanceMeters = 132;
    public const float VegetationVisibleDistanceMeters = 1000;
    public const int VegetationChunkLengthMeters = 400;

    /// <summary>Apply the pilot's data-classified regional light and atmosphere in the real route world.</summary>
    public static bool ApplyEnvironmentalProfile(RideWorldView world, string? profile)
    {
        var normalized = profile?.Trim().ToLowerInvariant();
        if (normalized is not ("woodland" or "dryland")) return false;

        var woodland = normalized == "woodland";
        // The previous pilot filled almost every face with ambient light and
        // weakened the sun to compensate. That kept foliage bright but erased
        // crown shape, trunk modelling and contact. Retain enough fill for
        // Compatibility while restoring a directional key for readable depth.
        // Keep total lit exposure close to the earlier profile while shifting
        // energy from broad fill toward directional light. This restores crown
        // modelling and local shadow contrast without clipping foliage.
        var ambientEnergy = woodland ? .64f : .68f;
        var sunlightEnergy = woodland ? .91f : .82f;
        var environmentNode = world.GetChildren().OfType<WorldEnvironment>().FirstOrDefault();
        if (environmentNode?.Environment is { } current)
        {
            var environment = current.Duplicate(true) as Godot.Environment ?? current;
            var skyTop = woodland ? new Color(.21f, .35f, .53f) : new Color(.25f, .40f, .58f);
            var skyHorizon = woodland ? new Color(.54f, .65f, .72f) : new Color(.52f, .64f, .73f);
            var groundHorizon = woodland ? new Color(.37f, .42f, .40f) : new Color(.43f, .43f, .39f);
            environment.BackgroundMode = Godot.Environment.BGMode.Sky;
            environment.Sky = new Sky
            {
                SkyMaterial = new ProceduralSkyMaterial
                {
                    SkyTopColor = skyTop,
                    SkyHorizonColor = skyHorizon,
                    GroundBottomColor = groundHorizon.Darkened(.22f),
                    GroundHorizonColor = groundHorizon,
                    SkyCurve = .24f,
                    GroundCurve = .18f,
                    SunAngleMax = 12,
                    SunCurve = .12f
                }
            };
            environment.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            environment.AmbientLightColor = woodland
                ? new Color(.91f, .91f, .88f) : new Color(.91f, .89f, .84f);
            // The pilot's low fill crushed shaded soil and tussock into dark olive.
            // Restore a broad sky component and soften the directional key so
            // shadowed ground stays legible without clipping foliage.
            environment.AmbientLightEnergy = ambientEnergy;
            environment.AmbientLightSkyContribution = woodland ? .59f : .62f;
            environment.FogEnabled = true;
            environment.FogLightColor = woodland
                ? new Color(.60f, .67f, .72f) : new Color(.62f, .66f, .66f);
            environment.FogLightEnergy = woodland ? .24f : .26f;
            // The backdrop meshes extend several kilometres beyond the route.
            // The earlier 0.0006 density erased the Central Otago ranges before
            // they reached the horizon, leaving an empty pale sky. Keep near
            // woodland haze subtle and let the long dryland views retain depth.
            environment.FogDensity = woodland ? .00042f : .00038f;
            environment.FogAerialPerspective = woodland ? .38f : .58f;
            environment.FogSunScatter = woodland ? .035f : .020f;
            environment.TonemapMode = Godot.Environment.ToneMapper.Filmic;
            environment.TonemapExposure = .93f;
            world.GetChildren().OfType<WorldEnvironment>().First().Environment = environment;
        }

        if (world.GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun)
        {
            sun.ShadowEnabled = true;
            sun.RotationDegrees = new Vector3(-31, -42, 0);
            sun.LightColor = woodland ? new Color(.98f, .99f, .97f) : new Color(.98f, .98f, .95f);
            sun.LightEnergy = sunlightEnergy;
            sun.ShadowOpacity = woodland ? .75f : .68f;
            sun.ShadowBlur = woodland ? .26f : .34f;
            sun.DirectionalShadowMaxDistance = woodland ? 34 : 42;
        }

        GD.Print($"[EnvironmentalLighting] profile={normalized} ambient={ambientEnergy:F2} " +
            $"sun={sunlightEnergy:F2} exposure=.93 fog={(woodland ? .00042f : .00038f):F5} " +
            "renderer=compatibility contact=near-and-medium-directional-plus-canopy-map");
        return true;
    }

    public static Color TerrainFaceColor(float heightMeters, float upwardness, float variation)
    {
        var color = heightMeters switch
        {
            < 18 => Grass,
            < 80 => Grass.Lerp(Meadow, Math.Clamp((heightMeters - 18) / 62f, 0, 0.52f)),
            _ => Meadow.Lerp(Rock, Math.Clamp((heightMeters - 80) / 180f, 0, 0.68f))
        };
        if (upwardness < 0.78f) color = color.Lerp(Rock, Math.Clamp((0.78f - upwardness) * 1.8f, 0, 0.58f));
        return color.Lerp(upwardness < 0.78f ? Rock : Meadow, variation * 0.12f);
    }

    public static Color BackdropTerrainFaceColor(string biome, float elevationMeters,
        float upwardness, float variation)
    {
        var dryland = string.Equals(biome, "dryland", StringComparison.OrdinalIgnoreCase);
        // Central Otago's mapped pilot sits around 130–315 m. The old 350 m
        // first break assigned nearly every nearby hill the same flat colour.
        // Put bands around the section's actual elevation range so real DEM
        // relief contributes depth without inventing any landforms.
        var low = dryland ? new Color(.43f, .41f, .33f) : new Color(.33f, .39f, .30f);
        var middle = dryland ? new Color(.51f, .48f, .39f) : new Color(.39f, .44f, .35f);
        var high = dryland ? new Color(.60f, .56f, .47f) : new Color(.44f, .48f, .41f);
        var rock = dryland ? new Color(.42f, .42f, .39f) : new Color(.37f, .40f, .36f);
        var color = dryland ? elevationMeters switch
        {
            < 150 => low,
            < 260 => low.Lerp(middle, Math.Clamp((elevationMeters - 150) / 110f, 0, 1)),
            _ => middle.Lerp(high, Math.Clamp((elevationMeters - 260) / 240f, 0, 1))
        } : elevationMeters switch
        {
            < 350 => low,
            < 900 => low.Lerp(middle, Math.Clamp((elevationMeters - 350) / 550f, 0, 1)),
            _ => middle.Lerp(high, Math.Clamp((elevationMeters - 900) / 850f, 0, 1))
        };
        if (upwardness < .80f)
            color = color.Lerp(rock, Math.Clamp((.80f - upwardness) * 1.55f, 0, .80f));
        return color.Lerp(dryland ? rock : high, (variation - .5f) * .16f);
    }
}
