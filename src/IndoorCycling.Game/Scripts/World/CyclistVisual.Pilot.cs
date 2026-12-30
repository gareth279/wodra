using Godot;

public partial class CyclistVisual
{
    private ShaderMaterial? _pilotKit;
    private static readonly Shader PilotFabric = new()
    {
        Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform vec4 jersey_color : source_color;
            uniform vec4 ink : source_color;
            uniform vec4 trim : source_color;
            uniform bool trail;
            void fragment() {
                float ridge = UV.y - 0.38 * abs(UV.x);
                float edge = max(fwidth(ridge), 0.001);
                float panel = smoothstep(1.365-edge, 1.365+edge, ridge);
                float stripe = 1.0-smoothstep(0.012-edge, 0.012+edge, abs(ridge-1.395));
                float piping = 1.0-smoothstep(0.004-edge, 0.004+edge, abs(ridge-1.426));
                float x = abs(UV.x);
                float side = smoothstep(.10,.125,x)*(1.-UV2.y);
                float hem = 1.-smoothstep(1.23,1.237,UV.y);
                float cuff = UV2.y*(1.-smoothstep(1.395,1.412,UV.y));
                float wrinkle = sin(93.*UV.y+17.*UV.x+1.4*sin(22.*UV.x));
                float shade = 1.+.075*wrinkle*(1.-smoothstep(1.23,1.39,UV.y));
                vec3 body = mix(jersey_color.rgb,ink.rgb,trail ? .28 : .08);
                vec3 kit = mix(body,jersey_color.rgb,panel);
                kit = mix(kit,ink.rgb,max(max(hem,cuff),side*.86));
                kit = mix(kit,trim.rgb,max(stripe,piping));
                if (!trail) {
                    float pocket = UV2.x*(1.-smoothstep(.105,.113,x))*smoothstep(1.234,1.247,UV.y);
                    float lip = 1.-smoothstep(.003,.008,abs(UV.y-1.318));
                    float divider = 1.-smoothstep(.001,.004,abs(x-.038));
                    kit = mix(kit,ink.rgb,pocket*(1.-smoothstep(1.318,1.324,UV.y))*(.32+.35*divider));
                    kit = mix(kit,ink.rgb,lip*pocket*.85);
                }
                ALBEDO = kit*shade;
                ROUGHNESS = .93;
                SPECULAR = .14;
            }
            """
    };

    // Bind-space height gives both hems a consistent edge through hip flexion.
    private static readonly ShaderMaterial PilotBib = new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode cull_disabled;
                uniform vec4 fabric : source_color = vec4(0.098, 0.149, 0.227, 1.0);
                uniform vec4 skin : source_color = vec4(0.58,0.36,0.25,1.0);
                uniform vec4 waistband : source_color = vec4(0.067,0.133,0.231,1.0);
                void fragment() {
                    float edge = max(fwidth(UV.y), 0.001);
                    float cuff = 1.0 - smoothstep(0.938-edge, 0.938+edge, UV.y);
                    float seat = smoothstep(0.925,1.025,UV.y);
                    float cloth = smoothstep(0.18,0.76,COLOR.g);
                    vec3 underlayer = mix(skin.rgb,waistband.rgb,seat);
                    ALBEDO = mix(underlayer,fabric.rgb * (1.0 - 0.23*cuff),cloth);
                    ROUGHNESS = 0.91;
                    SPECULAR = 0.16;
                    EMISSION = mix(skin.rgb * (0.55*(1.0-seat)),fabric.rgb * (0.11*seat),cloth);
                }
                """
        }
    };

    private void ApplyVisualPilot(Node root, bool trail)
    {
        var ink = new Color("11223b");
        _outfitMaterial!.SetShaderParameter("shorts_color",new Color("19263a"));
        var bib = FindModelNode<MeshInstance3D>(root,"RiderBibShortsShell")!;
        bib.SetSurfaceOverrideMaterial(0,PilotBib);
        var trim = new Color(trail ? "ffbc49" : "88f4dc");
        var paint = FrameMaterial(new Color(trail ? "e68622" : "099f9e"));
        var jersey = FindModelNode<MeshInstance3D>(root, "RiderJerseyShell")!;
        jersey.Mesh = CutJersey(jersey.Mesh,trail);
        if (trail) AddTrailShorts(bib,_rigidHelmetSkeleton!);
        _pilotKit = new ShaderMaterial { Shader = PilotFabric };
        _pilotKit.SetShaderParameter("jersey_color", _jerseyMaterial.AlbedoColor);
        _pilotKit.SetShaderParameter("trail",trail);
        _pilotKit.SetShaderParameter("ink", ink);
        _pilotKit.SetShaderParameter("trim", trim);
        jersey.SetSurfaceOverrideMaterial(0, _pilotKit);
        jersey.SetSurfaceOverrideMaterial(1, Material(trim));

        var frame = FindModelNode<MeshInstance3D>(root, "BikeFrame")!;
        for (int i = 0; i < frame.Mesh.GetSurfaceCount(); i++)
            if (frame.Mesh.SurfaceGetMaterial(i)?.ResourceName is "glossycolor" or "Flat_black.glossy")
                frame.SetSurfaceOverrideMaterial(i, paint);
        var cockpit = FindModelNode<MeshInstance3D>(root, "RoadBikeCockpit")!;
        // The imported static group includes the road fork as well as transmission details.
        FindModelNode<MeshInstance3D>(root, "RoadBikeStatic")!.Visible = false;
        cockpit.Visible = frame.Visible = !trail;
        var kit = new Node3D { Name = "PilotBike" };
        _bicycleModel.AddChild(kit);
        kit.Transform = GetTransformRelativeToCyclist(_bicycleModel).AffineInverse();
        var pivot = trail ? new Vector3(0,.86f,-.404f) : new Vector3(0,.865f,-.328f);
        _steerAxis = new Vector3(0,1,trail ? .424f : .30f).Normalized();
        _steerer = new Node3D { Name = "Steerer", Position = pivot };
        kit.AddChild(_steerer);

        void Mount(Node3D part, Vector3 position)
        {
            part.Owner = null;
            part.Reparent(_steerer, false);
            part.Position = position - pivot;
        }

        var hub = GetTransformRelativeToCyclist(_frontWheel).Origin;
        if (trail) hub.Z = -.66f;
        Mount(_frontWheel, hub);
        if (!trail) Mount(cockpit, GetTransformRelativeToCyclist(cockpit).Origin);
        var meshes = trail
            ? _trailMeshes ??= BuildKit(true, pivot, hub, paint)
            : _roadMeshes ??= BuildKit(false, pivot, hub, paint);
        kit.AddChild(new MeshInstance3D { Name = "FixedKit", Mesh = meshes.Frame });
        _steerer.AddChild(new MeshInstance3D { Name = "ForkKit", Mesh = meshes.Fork, Position = -pivot });
        if (!trail)
        {
            InvalidateStableLocalVisualBounds();
            return;
        }
        foreach (var wheel in new[] { _frontWheel, _rearWheel })
            wheel.AddChild(new MeshInstance3D { Mesh = TrailTyre, Rotation = new Vector3(0,0,Mathf.Pi/2), MaterialOverride = TyreMaterial });
        _trailPose = new TrailPose(_rigidHelmetSkeleton!, GetTransformRelativeToCyclist(_rigidHelmetSkeleton!), pivot);
        InvalidateStableLocalVisualBounds();
    }

    private Node3D? _steerer;
    private Vector3 _steerAxis;
    private TrailPose? _trailPose;
    private sealed record Kit(ArrayMesh Frame, ArrayMesh Fork);
    private static Kit? _trailMeshes, _roadMeshes;
    private static readonly TorusMesh TrailTyre = new() { InnerRadius = .28f, OuterRadius = .339f, Rings = 48, RingSegments = 10 };
    private static Vector3 Grip(float side) => new(side*.309f,1.022f,-.439f);

    // Batch by finish once per discipline. All coordinates are metres in cyclist space.
    private static Kit BuildKit(bool trail, Vector3 pivot, Vector3 hub, Material paint)
    {
        var batches = new System.Collections.Generic.Dictionary<Material,SurfaceTool>();
        void Tube(Vector3 a, Vector3 b, float radius, Material finish)
        {
            var axis = (b-a).Normalized();
            var normal = axis.Cross(Mathf.Abs(axis.Z) > .95f ? Vector3.Up : Vector3.Back).Normalized();
            var basis = new Basis(normal*(2*radius), b-a, normal.Cross(axis)*(2*radius));
            if (!batches.TryGetValue(finish, out var tool)) batches[finish] = tool = new SurfaceTool();
            tool.AppendFrom(RodMesh, 0, new Transform3D(basis, (a+b)*.5f));
        }
        ArrayMesh Commit()
        {
            var mesh = new ArrayMesh();
            foreach (var (finish, tool) in batches)
            {
                tool.SetMaterial(finish);
                tool.Commit(mesh);
                tool.Dispose();
            }
            batches.Clear();
            return mesh;
        }

        var dark = Material(new Color("202934"));
        var bb = new Vector3(0,.272f,.075f);
        var axle = new Vector3(.046f,.339f,.487f);
        Tube(axle+Vector3.Up*.045f, bb+Vector3.Up*.095f,.004f,MetalMaterial);
        Tube(axle-Vector3.Up*.045f, bb-Vector3.Up*.095f,.004f,MetalMaterial);
        var crown = trail ? new Vector3(0,.736f,-.457f) : new Vector3(0,.726f,-.37f);
        if (trail)
        {
            var seat = new Vector3(0,.638f,.171f);
            Tube(bb,seat,.026f,paint);
            Tube(bb,crown,.043f,paint);
            Tube(seat,pivot,.026f,paint);
            Tube(crown,pivot,.037f,paint);
            Tube(bb.Lerp(crown,.15f),bb.Lerp(crown,.46f),.044f,dark);
            foreach (float side in new[] {-1f,1f})
            {
                var end = new Vector3(side*.058f,.339f,.487f);
                Tube(end,bb+Vector3.Right*(side*.034f),.016f,paint);
                Tube(end,seat+Vector3.Right*(side*.015f),.014f,paint);
            }
        }
        var fixedMesh = Commit();
        if (!trail) Tube(pivot, new Vector3(0,.922f,-.311f),.018f,dark);
        foreach (float side in new[] {-1f,1f})
        {
            var end = hub + Vector3.Right*(side*.05f);
            var top = crown + Vector3.Right*(side*.05f);
            var seal = end.Lerp(top,.65f);
            Tube(end,seal,trail ? .025f : .014f,trail ? paint : dark);
            Tube(seal,top,.016f,trail ? MetalMaterial : dark);
            Tube(top,crown,trail ? .024f : .018f,dark);
            if (!trail) continue;
            var grip = Grip(side);
            Tube(new Vector3(0,1,-.42f),grip,.016f,dark);
            Tube(grip-Vector3.Right*(side*.061f),grip+Vector3.Right*(side*.068f),.019f,TyreMaterial);
        }
        if (trail)
        {
            var cap = new Vector3(0,.981f,-.353f);
            Tube(pivot,cap,.021f,dark);
            Tube(cap,new Vector3(0,1,-.42f),.022f,dark);
        }
        return new Kit(fixedMesh,Commit());
    }

    // Apply only after sampling. Restore first because constant tracks may be omitted by import.
    private sealed class TrailPose
    {
        private const float DirectionLengthSquaredEpsilon = 1e-10f;
        private readonly Skeleton3D _rig;
        private readonly Transform3D _toBike;
        private readonly Vector3 _pivot;
        private readonly int[] _bones;
        private readonly Quaternion[] _rest = new Quaternion[7];
        private bool _active;
        public TrailPose(Skeleton3D rig, Transform3D toBike, Vector3 pivot)
        {
            _rig = rig;
            _toBike = toBike;
            _pivot = pivot;
            _bones = System.Array.ConvertAll(new[] { "spine04", "upperarm01.L", "lowerarm01.L",
                "upperarm01.R", "lowerarm01.R", "wrist.L", "wrist.R", "metacarpal2.L", "metacarpal2.R" }, rig.FindBone);
        }
        public void Restore()
        {
            if (!_active) return;
            for (int i=0;i<_rest.Length;i++) _rig.SetBonePoseRotation(_bones[i],_rest[i]);
        }
        private Vector3 Point(int i) => _toBike * _rig.GetBoneGlobalPose(_bones[i]).Origin;
        private static bool Finite(Vector3 value) => float.IsFinite(value.X)
            && float.IsFinite(value.Y) && float.IsFinite(value.Z);
        private static bool TryUnit(Vector3 value, out Vector3 unit)
        {
            var lengthSquared = value.LengthSquared();
            if (!Finite(value) || !float.IsFinite(lengthSquared)
                || lengthSquared <= DirectionLengthSquaredEpsilon)
            {
                unit = Vector3.Zero;
                return false;
            }
            unit = value / Mathf.Sqrt(lengthSquared);
            return Finite(unit);
        }
        private static bool TryTurn(Vector3 from, Vector3 to, out Quaternion rotation)
        {
            if (!TryUnit(from, out var fromUnit) || !TryUnit(to, out var toUnit))
            {
                rotation = Quaternion.Identity;
                return false;
            }
            rotation = new Quaternion(fromUnit, toUnit);
            return float.IsFinite(rotation.X) && float.IsFinite(rotation.Y)
                && float.IsFinite(rotation.Z) && float.IsFinite(rotation.W);
        }
        private void Turn(int i, Quaternion rotation)
        {
            var pose = _toBike * _rig.GetBoneGlobalPose(_bones[i]);
            pose.Basis = new Basis(rotation) * pose.Basis;
            var cyclistPose = _toBike.AffineInverse() * pose;
            if (!UsableBasis(cyclistPose.Basis))
                return;
            var parent = _rig.GetBoneParent(_bones[i]);
            var parentPose = parent >= 0 ? _rig.GetBoneGlobalPose(parent) : Transform3D.Identity;
            if (parent >= 0 && !UsableBasis(parentPose.Basis)) return;
            var localBasis = (parentPose.AffineInverse() * cyclistPose).Basis;
            // A scaled parent can make this relative basis singular even when
            // its two useful axes still define a stable orientation. Extract
            // only the rotation and leave the imported bone position and scale
            // intact; SetBoneGlobalPose tries to decompose that singular basis.
            var rotationBasis = localBasis.Orthonormalized();
            if (!Finite(rotationBasis.X) || !Finite(rotationBasis.Y) || !Finite(rotationBasis.Z)
                || !float.IsFinite(rotationBasis.Determinant()) || rotationBasis.Determinant() < .99f)
                return;
            _rig.SetBonePoseRotation(_bones[i], rotationBasis.GetRotationQuaternion());
        }
        private static bool UsableBasis(Basis basis) => Finite(basis.X) && Finite(basis.Y) && Finite(basis.Z)
            && float.IsFinite(basis.Determinant()) && Mathf.Abs(basis.Determinant()) >= 1e-8f;
        public void Fit(Transform3D steer)
        {
            for (int i=0;i<_rest.Length;i++) _rest[i] = _rig.GetBonePoseRotation(_bones[i]);
            _active = true;
            Turn(0,new Quaternion(Vector3.Right,.145f));
            for (int arm=0;arm<2;arm++)
            {
                int upper = 1+arm*2, lower = upper+1;
                float side = arm==0 ? -1 : 1;
                Turn(5+arm,new Quaternion(Vector3.Forward,-side*1.27f));
                var shoulder = Point(upper);
                var elbow = Point(lower);
                var target = steer*(Grip(side)-_pivot-Vector3.Right*(side*.017f)) + Vector3.Up*.025f;
                var reach = target-shoulder;
                if (!TryUnit(reach, out var axis) || !TryUnit(elbow-shoulder, out _)) continue;
                var hand = Point(7+arm);
                float a = elbow.DistanceTo(shoulder), b = elbow.DistanceTo(hand);
                float reachLength = reach.Length();
                if (!float.IsFinite(a) || !float.IsFinite(b) || !float.IsFinite(reachLength)
                    || a <= 1e-5f || b <= 1e-5f || reachLength <= 1e-5f) continue;
                float along = Mathf.Clamp((a*a-b*b+reach.LengthSquared())/(2*reachLength),-a,a);
                var bendVector = new Vector3(side,-.7f,.55f).Slide(axis);
                if (!TryUnit(bendVector, out var bend))
                {
                    bendVector = Vector3.Up.Slide(axis);
                    if (!TryUnit(bendVector, out bend))
                    {
                        bendVector = Vector3.Right.Slide(axis);
                        if (!TryUnit(bendVector, out bend)) continue;
                    }
                }
                var aim = axis*along + bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                if (!TryTurn(elbow-shoulder, aim, out var upperRotation)) continue;
                Turn(upper, upperRotation);
                elbow = Point(lower);
                if (TryTurn(Point(7+arm)-elbow, target-elbow, out var lowerRotation)) Turn(lower, lowerRotation);
            }
        }
    }

    // Blend toward a single transverse fabric arc across the seat. Leave leg hems
    // and waistband alone. Reduce thigh pull only where the fabric spans both hips.
    private static void ShapeBib(Godot.Collections.Array arrays, int spine)
    {
        var bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
        var weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        for (int i=0;i<points.Length;i++)
        {
            var p = points[i];
            float blend = (1-Mathf.SmoothStep(.062f,.145f,Mathf.Abs(p.X))) *
                Mathf.SmoothStep(.907f,.979f,p.Y) * (1-Mathf.SmoothStep(1.095f,1.17f,p.Y)) *
                Mathf.SmoothStep(.248f,.285f,p.Z);
            if (blend <= 0) continue;
            float bridge = blend * (1-Mathf.SmoothStep(.023f,.082f,Mathf.Abs(p.X)));
            int anchor = System.Array.IndexOf(bones,spine,4*i,4);
            if (anchor >= 0)
            {
                for (int j=4*i;j<4*i+4;j++) weights[j] *= 1-bridge;
                weights[anchor] += bridge;
            }
            float dy = p.Y-1.054f;
            float arc = .361f - 2.15f*p.X*p.X - 4.75f*dy*dy;
            points[i].Z = Mathf.Lerp(p.Z,Mathf.Max(p.Z,arc),blend);
            var normal = new Vector3(4.3f*p.X,9.5f*dy,1).Normalized();
            normals[i] = normals[i].Lerp(normal,Mathf.Sqrt(blend)).Normalized();
        }
        arrays[(int)Mesh.ArrayType.TexUV] = System.Array.ConvertAll(points,p => new Vector2(p.X,p.Y));
        arrays[(int)Mesh.ArrayType.Weights] = weights;
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
    }
}
