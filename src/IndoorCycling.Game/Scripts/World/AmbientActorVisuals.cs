using Godot;
using System;
using System.Collections.Generic;

/// <summary>Low-poly, non-collidable car proxy. Meshes and palette materials are shared.</summary>
public partial class AmbientCarVisual : Node3D
{
    private static readonly StandardMaterial3D[] BodyPalette =
    [
        Material(new Color(.55f,.22f,.16f)), Material(new Color(.20f,.31f,.38f)),
        Material(new Color(.68f,.62f,.45f)), Material(new Color(.22f,.32f,.25f)),
        Material(new Color(.60f,.60f,.57f)), Material(new Color(.28f,.27f,.26f))
    ];
    private static readonly StandardMaterial3D Glass = Material(new Color(.16f,.22f,.27f));
    private static readonly StandardMaterial3D Tyre = Material(new Color(.035f,.04f,.045f));
    private static readonly StandardMaterial3D Trim = Material(new Color(.14f,.16f,.17f));
    private static readonly StandardMaterial3D Lamp = Material(new Color(.92f,.78f,.45f));
    private static readonly StandardMaterial3D TailLamp = Material(new Color(.72f,.10f,.075f));
    private static readonly ArrayMesh CarMesh = CreateCarMesh();

    public void Build(Random random)
    {
        var paint = BodyPalette[random.Next(BodyPalette.Length)];
        var instance = new MeshInstance3D { Name = "LowPolyHatchback", Mesh = CarMesh };
        instance.SetSurfaceOverrideMaterial(0, paint);
        instance.SetSurfaceOverrideMaterial(1, Glass);
        instance.SetSurfaceOverrideMaterial(2, Trim);
        instance.SetSurfaceOverrideMaterial(3, Lamp);
        instance.SetSurfaceOverrideMaterial(4, TailLamp);
        AddChild(instance);
    }

    public void SetPose(System.Numerics.Vector3 position, System.Numerics.Vector3 heading)
    {
        GlobalPosition = new Vector3(position.X, position.Y, position.Z);
        var forward = new Vector3(heading.X, heading.Y, heading.Z);
        if (forward.LengthSquared() > .00001f) LookAt(GlobalPosition + forward, Vector3.Up);
    }

    public const int ApproximateTriangleCount = 484;

    private static ArrayMesh CreateCarMesh()
    {
        var body = new BoxMesh { Size = new Vector3(1.82f,.55f,4.45f) };
        var hood = new BoxMesh { Size = new Vector3(1.70f,.14f,1.25f) };
        var trunk = new BoxMesh { Size = new Vector3(1.68f,.12f,.68f) };
        var cabin = new BoxMesh { Size = new Vector3(1.42f,.66f,1.95f) };
        var pane = new BoxMesh { Size = new Vector3(.035f,.34f,.66f) };
        var windshield = new BoxMesh { Size = new Vector3(1.25f,.35f,.045f) };
        var wheel = new CylinderMesh { TopRadius = .32f, BottomRadius = .32f, Height = .20f, RadialSegments = 8 };
        var bumper = new BoxMesh { Size = new Vector3(1.88f,.13f,.12f) };
        var grille = new BoxMesh { Size = new Vector3(.48f,.16f,.04f) };
        var mirror = new BoxMesh { Size = new Vector3(.13f,.10f,.20f) };
        var headlight = new BoxMesh { Size = new Vector3(.22f,.15f,.045f) };
        var taillight = new BoxMesh { Size = new Vector3(.20f,.17f,.05f) };
        var hub = new CylinderMesh { TopRadius = .13f, BottomRadius = .13f, Height = .22f, RadialSegments = 8 };
        var mesh = new ArrayMesh();

        AddSurface(mesh, Material(Colors.White),
            (body, At(0,.72f,0)), (hood, At(0,1.03f,-1.29f)), (trunk, At(0,1.00f,1.65f)),
            (cabin, At(0,1.31f,.08f)));
        AddSurface(mesh, Glass,
            (windshield, At(0,1.34f,-.96f, new Vector3(.32f,0,0))),
            (windshield, At(0,1.34f,1.05f, new Vector3(-.32f,0,0))),
            (pane, At(-.72f,1.36f,-.38f)), (pane, At(.72f,1.36f,-.38f)),
            (pane, At(-.72f,1.36f,.46f)), (pane, At(.72f,1.36f,.46f)));

        var trimMeshes = new List<(Mesh Mesh, Transform3D Transform)>
        {
            (bumper, At(0,.47f,-2.23f)), (bumper, At(0,.47f,2.23f)),
            (grille, At(0,.66f,-2.25f)),
            (mirror, At(-.84f,1.12f,-.62f)), (mirror, At(.84f,1.12f,-.62f))
        };
        var wheelBasis = new Basis(Vector3.Back, Mathf.Pi / 2);
        var hubBasis = new Basis(Vector3.Back, Mathf.Pi / 2);
        for (var side = -1; side <= 1; side += 2)
        for (var end = -1; end <= 1; end += 2)
        {
            var position = new Vector3(side*.81f,.32f,end*1.35f);
            trimMeshes.Add((wheel,new Transform3D(wheelBasis,position)));
            trimMeshes.Add((hub,new Transform3D(hubBasis,position + new Vector3(side*.045f,0,0))));
        }
        AddSurface(mesh, Trim, trimMeshes.ToArray());
        AddSurface(mesh, Lamp,
            (headlight, At(-.58f,.78f,-2.25f)), (headlight, At(.58f,.78f,-2.25f)));
        AddSurface(mesh, TailLamp,
            (taillight, At(-.60f,.78f,2.25f)), (taillight, At(.60f,.78f,2.25f)));
        return mesh;
    }

    private static Transform3D At(float x, float y, float z, Vector3 rotation = default) =>
        new(Basis.FromEuler(rotation), new Vector3(x,y,z));

    private static void AddSurface(ArrayMesh target, Material material,
        params (Mesh Mesh, Transform3D Transform)[] parts)
    {
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (mesh, transform) in parts) surface.AppendFrom(mesh, 0, transform);
        surface.SetMaterial(material);
        surface.Commit(target);
        surface.Dispose();
    }

    private static StandardMaterial3D Material(Color color) => new() { AlbedoColor = color, Roughness = .9f };
}

/// <summary>Simple four-limb walking proxy with a deterministic alternating gait.</summary>
public partial class AmbientPedestrianVisual : Node3D
{
    private static readonly BoxMesh TorsoMesh = new() { Size = new Vector3(.36f, .55f, .22f) };
    private static readonly SphereMesh HeadMesh = new() { Radius = .14f, Height = .28f, RadialSegments = 6, Rings = 3 };
    private static readonly CylinderMesh LimbMesh = new() { TopRadius = .055f, BottomRadius = .055f, Height = 1, RadialSegments = 6 };
    private static readonly StandardMaterial3D[] Shirts =
    [ Material(new Color(.30f,.37f,.47f)), Material(new Color(.55f,.31f,.22f)),
      Material(new Color(.39f,.43f,.30f)), Material(new Color(.50f,.48f,.39f)) ];
    private static readonly StandardMaterial3D[] Trousers =
    [ Material(new Color(.12f,.15f,.18f)), Material(new Color(.28f,.25f,.20f)), Material(new Color(.20f,.27f,.30f)) ];
    private static readonly StandardMaterial3D Skin = Material(new Color(.67f,.49f,.37f));
    private readonly MeshInstance3D[] _limbs = new MeshInstance3D[4];
    private double _phase;

    public void Build(Random random)
    {
        AddChild(new MeshInstance3D { Name = "Torso", Mesh = TorsoMesh, MaterialOverride = Shirts[random.Next(Shirts.Length)], Position = new Vector3(0, 1.08f, 0) });
        AddChild(new MeshInstance3D { Name = "Head", Mesh = HeadMesh, MaterialOverride = Skin, Position = new Vector3(0, 1.49f, 0) });
        _limbs[0] = Limb("LeftLeg", Trousers[random.Next(Trousers.Length)]);
        _limbs[1] = Limb("RightLeg", Trousers[random.Next(Trousers.Length)]);
        _limbs[2] = Limb("LeftArm", Shirts[random.Next(Shirts.Length)]);
        _limbs[3] = Limb("RightArm", Shirts[random.Next(Shirts.Length)]);
        UpdateGait(0);
    }

    public void AdvanceGait(double deltaSeconds, float speedMetersPerSecond)
    {
        _phase += deltaSeconds * (3.0 + Math.Clamp(speedMetersPerSecond, 0, 2) * .35);
        UpdateGait(_phase);
    }

    public void SetPose(System.Numerics.Vector3 position, System.Numerics.Vector3 heading)
    {
        GlobalPosition = new Vector3(position.X, position.Y, position.Z);
        var forward = new Vector3(heading.X, heading.Y, heading.Z);
        if (forward.LengthSquared() > .00001f) LookAt(GlobalPosition + forward, Vector3.Up);
    }

    public const int ApproximateTriangleCount = 144;

    private MeshInstance3D Limb(string name, Material material)
    {
        var limb = new MeshInstance3D { Name = name, Mesh = LimbMesh, MaterialOverride = material };
        AddChild(limb); return limb;
    }

    private void UpdateGait(double phase)
    {
        if (_limbs[0] is null) return;
        var swing = (float)Math.Sin(phase) * .24f;
        SetLimb(_limbs[0], new Vector3(-.11f,.79f,0), new Vector3(-.11f,.12f,swing));
        SetLimb(_limbs[1], new Vector3(.11f,.79f,0), new Vector3(.11f,.12f,-swing));
        SetLimb(_limbs[2], new Vector3(-.20f,1.29f,0), new Vector3(-.25f,.88f,-swing));
        SetLimb(_limbs[3], new Vector3(.20f,1.29f,0), new Vector3(.25f,.88f,swing));
    }

    private static void SetLimb(MeshInstance3D limb, Vector3 from, Vector3 to)
    {
        var delta = to - from; var length = delta.Length();
        if (length < .0001f) return;
        limb.Position = (from + to) * .5f;
        limb.Basis = new Basis(new Quaternion(Vector3.Up, delta / length));
        limb.Scale = new Vector3(1, length, 1);
    }

    private static StandardMaterial3D Material(Color color) => new() { AlbedoColor = color, Roughness = .95f };
}
