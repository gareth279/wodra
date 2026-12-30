using Godot;
using System.Collections.Generic;

public partial class CyclistVisual
{
    // These coordinates are in the Alpha.100 garment bind pose, before skinning.
    // Keep the zipper and sleeve bindings on the same eased envelope as the jersey.
    private static ArrayMesh CutJersey(Mesh source, bool trail)
    {
        var mesh = new ArrayMesh();
        for (int surface=0; surface<source.GetSurfaceCount(); surface++)
        {
            var data = source.SurfaceGetArrays(surface);
            var points = data[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = data[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var uv = new Vector2[points.Length];
            var panels = new Vector2[points.Length];
            for (int i=0;i<points.Length;i++)
            {
                var p = points[i];
                float x = Mathf.Abs(p.X);
                float sleeve = Mathf.SmoothStep(.16f,.215f,x);
                float back = Mathf.SmoothStep(.225f,.305f,p.Z);
                float waist = 1-Mathf.SmoothStep(1.22f,1.405f,p.Y);
                float ease = 1-Mathf.SmoothStep(1.45f,1.58f,p.Y);
                float crease = Mathf.Sin(93*p.Y+17*p.X+1.4f*Mathf.Sin(22*p.X));
                float allowance = (trail ? .017f : .007f) + waist*(trail ? .027f : .011f);
                float pockets = back*(1-Mathf.SmoothStep(.095f,.125f,x))*
                    Mathf.SmoothStep(1.21f,1.25f,p.Y)*(1-Mathf.SmoothStep(1.316f,1.341f,p.Y));
                float depth = ease*(allowance+waist*crease*(trail ? .005f : .0025f));
                if (!trail) depth += pockets*.012f;
                var radial = new Vector3(p.X,0,p.Z-.235f).Normalized();
                var direction = radial.Lerp(normals[i],Mathf.Max(sleeve,1-waist));
                p += direction*depth;
                // Compress the irregular painted transition into a sewn lower edge.
                p.Y = Mathf.Lerp(p.Y,1.211f,waist*.24f);
                p.Y -= waist*(trail ? .068f : .030f)*(.51f+.49f*back);
                if (trail)
                {
                    float drop = sleeve*(1-Mathf.SmoothStep(1.375f,1.49f,points[i].Y));
                    p += new Vector3(Mathf.Sign(p.X)*.013f,-.040f,0)*drop;
                }
                uv[i] = new Vector2(points[i].X,points[i].Y);
                panels[i] = new Vector2(back,sleeve);
                points[i] = p;
            }
            data[(int)Mesh.ArrayType.Vertex] = points;
            data[(int)Mesh.ArrayType.TexUV] = uv;
            data[(int)Mesh.ArrayType.TexUV2] = panels;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,data);
            mesh.SurfaceSetName(surface,((ArrayMesh)source).SurfaceGetName(surface));
        }
        return mesh;
    }

    private static readonly ShaderMaterial TrailShell = new()
    {
        Shader = new Shader { Code = """
            shader_type spatial;
            render_mode cull_disabled;
            uniform vec4 slate : source_color = vec4(.16,.215,.265,1.);
            void fragment() {
                float seam = smoothstep(.93,.98,UV.x);
                float hem = smoothstep(.86,.89,UV.y);
                float welt = smoothstep(.92,.97,UV.x)*(1.-smoothstep(.005,.015,abs(UV.y-.45)));
                ALBEDO = slate.rgb * (1.0-.28*seam-.32*hem+.58*welt);
                ROUGHNESS = .95;
                SPECULAR = .12;
            }
            """ }
    };

    // Two tapered legs in one surface. The liner remains visible around the
    // saddle. The inner opening rolls under the cuff instead of ending at a plane.
    private static void AddTrailShorts(MeshInstance3D bib, Skeleton3D rig)
    {
        var original = (ArrayMesh)bib.Mesh;
        var seat = original.SurfaceGetArrays(0);
        var hips = seat[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var panels = seat[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        for (int i=0;i<hips.Length;i++)
        {
            var p = hips[i];
            float ease = Mathf.SmoothStep(.91f,1.02f,p.Y)*(1-Mathf.SmoothStep(1.09f,1.19f,p.Y));
            float outer = Mathf.SmoothStep(.045f,.14f,Mathf.Abs(p.X));
            hips[i].X += Mathf.Sign(p.X)*outer*ease*.018f;
            hips[i].Z += ease*Mathf.SmoothStep(.27f,.32f,p.Z)*(.009f+.005f*outer);
            panels[i] = new Vector2(outer*.85f,0);
        }
        seat[(int)Mesh.ArrayType.Vertex] = hips;
        seat[(int)Mesh.ArrayType.TexUV] = panels;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,seat);
        bib.Mesh = mesh;
        bib.SetSurfaceOverrideMaterial(0,TrailShell);
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var indices = new List<int>();
        var bones = new List<int>();
        var weights = new List<float>();
        const int sides = 16;
        foreach (int side in new[] {-1,1})
        {
            string bone = side<0 ? "upperleg01.L" : "upperleg01.R";
            int bind = -1;
            for (int b=0;b<bib.Skin.GetBindCount();b++)
                if (bib.Skin.GetBindName(b)==bone || bib.Skin.GetBindBone(b)==rig.FindBone(bone)) { bind=b; break; }
            if (bind<0) throw new System.InvalidOperationException("Missing thigh bind " + bone);
            int start = points.Count;
            foreach (var (y,width,depth) in new[] {
                (1.025f,.058f,.069f),(.982f,.086f,.094f),(.946f,.092f,.103f),
                (.91f,.094f,.103f),(.865f,.09f,.098f),(.821f,.088f,.094f),
                (.798f,.091f,.096f),(.782f,.088f,.092f),(.758f,.087f,.09f),(.76f,.081f,.085f) })
            {
                for (int j=0;j<sides;j++)
                {
                    float a = j*Mathf.Tau/sides;
                    float x = Mathf.Cos(a), z = Mathf.Sin(a);
                    float t = (1.025f-y)/.267f;
                    float fold = .0035f*Mathf.Sin(5*a+7*t)+.002f*Mathf.Sin(3*a-17*t);
                    float radius = x*side < 0 ? width*(.82f-.34f*(1-Mathf.SmoothStep(.15f,.53f,t))*Mathf.SmoothStep(-.25f,.4f,z)) : width;
                    points.Add(new Vector3(side*.099f+x*(radius+fold),
                        y+.005f*Mathf.Sin(3*a+t*5),.233f+z*(depth+fold)));
                    normals.Add(new Vector3(x,.12f*Mathf.Cos(3*a-17*t),z).Normalized());
                    uv.Add(new Vector2(x*side,t));
                    bones.AddRange(new[] {bind,0,0,0});
                    weights.AddRange(new[] {1f,0,0,0});
                    int k = points.Count-1;
                    if (k-start < sides) continue;
                    int n = j==sides-1 ? k+1-sides : k+1;
                    indices.AddRange(new[] {k-sides,k,n,n,n-sides,k-sides});
                }
            }
        }
        var data = new Godot.Collections.Array();
        data.Resize((int)Mesh.ArrayType.Max);
        data[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        data[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        data[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        data[(int)Mesh.ArrayType.Index] = indices.ToArray();
        data[(int)Mesh.ArrayType.Bones] = bones.ToArray();
        data[(int)Mesh.ArrayType.Weights] = weights.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,data);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount()-1,TrailShell);
    }
}
