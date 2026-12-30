using System;
using System.Collections.Generic;
using Godot;
using System.Linq;
using NVector3 = System.Numerics.Vector3;
using IndoorCycling.Core.Simulation;

/// <summary>Trail-only surface presentation. Route points remain the shared, authoritative centreline.</summary>
public static class TrailEnvironmentBuilder
{
    /// <summary>Visual gravel running surface. This authored fallback is not a survey of trail width.</summary>
    public const float RideableTrailWidthMeters = 2.8f;
    /// <summary>MTB ribbon width is an art choice. It is not a measurement of untagged trail sections.</summary>
    public const float MountainBikeRibbonWidthMeters = 1.55f;

    public static IReadOnlyList<MeshInstance3D> Build(VisualRoute route, RouteDiscipline discipline,
        IReadOnlyList<TrailRollerDefinition>? rollers = null, bool dryland = false)
    {
        var isMountainBike = discipline == RouteDiscipline.MountainBike;
        var width = isMountainBike ? MountainBikeRibbonWidthMeters : RideableTrailWidthMeters;
        var surfaceColour = isMountainBike ? new Color(0.36f, 0.29f, 0.20f) : new Color(0.43f, 0.36f, 0.25f);

        var surface = rollers is { Count: > 0 }
            ? BuildProfiledSurface(route, width, 0.012f, surfaceColour, rollers)
            : ProceduralRoad.BuildRibbon(route, width, 0.012f, surfaceColour);
        surface.Name = isMountainBike ? "MountainBikeSingletrackSurface" : "GravelTrailSurface";
        surface.MaterialOverride = Material(surfaceColour, dryland, isMountainBike);

        // One textured trail ribbon keeps the rideable surface width and
        // collision unchanged. A second solid-color bed created two parallel
        // hard edges on otherwise continuous terrain, especially on steep MTB
        // slopes. The trail shader already blends its tread edge into the
        // regional ground palette.
        return [surface];
    }

    private static MeshInstance3D BuildProfiledSurface(VisualRoute route, float width, float height,
        Color color, IReadOnlyList<TrailRollerDefinition> rollers)
    {
        var centers = route.Samples.Select(sample => sample.Position + NVector3.UnitY * (float)RollerLift(sample.DistanceMeters)).ToArray();
        var quads = RoadRibbonMath.BuildQuads(centers, width);
        var surface = new SurfaceTool(); surface.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < quads.Count; i++)
        {
            var quad = quads[i];
            var up = NVector3.UnitY * height;
            var distanceStart = (float)route.Samples[i].DistanceMeters;
            var distanceEnd = (float)route.Samples[i + 1].DistanceMeters;
            Add(quad.StartLeft + up, quad.EndLeft + up, quad.StartRight + up,
                new Vector2(0, distanceStart), new Vector2(0, distanceEnd), new Vector2(1, distanceStart));
            Add(quad.StartRight + up, quad.EndLeft + up, quad.EndRight + up,
                new Vector2(1, distanceStart), new Vector2(0, distanceEnd), new Vector2(1, distanceEnd));
        }
        var mesh = surface.Commit();
        return new MeshInstance3D { Name = "MountainBikeSingletrackSurface", Mesh = mesh,
            MaterialOverride = Material(color, dryland: false, forest: true) };

        double RollerLift(double distance)
        {
            foreach (var roller in rollers)
            {
                if (distance < roller.StartMeters || distance > roller.EndMeters) continue;
                var t = (distance - roller.StartMeters) / (roller.EndMeters - roller.StartMeters);
                var peak = (roller.PeakMeters - roller.StartMeters) / (roller.EndMeters - roller.StartMeters);
                var lift = t <= peak
                    ? Math.Sin(Math.PI * .5 * Math.Clamp(t / peak, 0, 1))
                    : Math.Cos(Math.PI * .5 * Math.Clamp((t - peak) / (1 - peak), 0, 1));
                return lift * roller.HeightMeters;
            }
            return 0;
        }
        void Add(NVector3 a, NVector3 b, NVector3 c, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            var normal = NVector3.Normalize(NVector3.Cross(b - a, c - a));
            if (normal.Y < 0) normal = -normal;
            surface.SetNormal(new Godot.Vector3(normal.X, normal.Y, normal.Z));
            surface.SetUV(uvA);
            surface.AddVertex(new Godot.Vector3(a.X, a.Y, a.Z));
            surface.SetNormal(new Godot.Vector3(normal.X, normal.Y, normal.Z));
            surface.SetUV(uvB);
            surface.AddVertex(new Godot.Vector3(b.X, b.Y, b.Z));
            surface.SetNormal(new Godot.Vector3(normal.X, normal.Y, normal.Z));
            surface.SetUV(uvC);
            surface.AddVertex(new Godot.Vector3(c.X, c.Y, c.Z));
        }
    }

    private static ShaderMaterial Material(Color colour, bool dryland, bool forest)
    {
        var material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://Assets/World/VisualStudy/trail_surface.gdshader")
        };
        var treadTexture = dryland ? "rocky_terrain_02-diff.jpg" : "forest_ground_04-color.jpg";
        material.SetShaderParameter("base_map", GD.Load<Texture2D>(
            $"res://Assets/World/VisualStudy/{treadTexture}"));
        material.SetShaderParameter("surface_color", dryland
            ? new Color(.60f, .53f, .42f)
            : forest ? new Color(.50f, .44f, .34f) : colour);
        material.SetShaderParameter("texture_scale", dryland ? 4.8f : 3.8f);
        material.SetShaderParameter("edge_feather", .34f);
        return material;
    }
}
