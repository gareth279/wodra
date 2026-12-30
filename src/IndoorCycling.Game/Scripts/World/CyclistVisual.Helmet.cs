using Godot;
using System.Collections.Generic;

public partial class CyclistVisual
{
    private static ArrayMesh? _roadHelmet, _trailHelmet;
    private StandardMaterial3D? _pilotShell;

    private void AttachPilotHelmet(Skeleton3D skeleton, bool trail)
    {
        foreach (var old in _helmetParts) old.Visible = false;
        _helmetParts.Clear();
        _rigidHelmetSkeleton = skeleton;
        var head = new BoneAttachment3D { Name = "CyclingHelmetHeadAttachment", BoneName = "head" };
        skeleton.AddChild(head);
        var mesh = trail ? _trailHelmet ??= HelmetMesh(true) : _roadHelmet ??= HelmetMesh(false);
        var helmet = new MeshInstance3D { Name = "PilotHelmet", Mesh = mesh };
        head.AddChild(helmet);
        _helmetParts.Add(helmet);
        _pilotShell = new StandardMaterial3D {
            AlbedoColor = new Color(trail ? "31535c" : "aec1cd"),
            Roughness = .57f, CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        helmet.SetSurfaceOverrideMaterial(0,_pilotShell);
    }

    // Millimetres in the imported head bone frame. +Z points through the face.
    // Fit the whole assembly to the head so looking down cannot displace the chin band.
    private static ArrayMesh HelmetMesh(bool trail)
    {
        var mesh = new ArrayMesh();
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var colors = new List<Color>();
        var dark = new Color("18202b");
        var accent = new Color(trail ? "ffb345" : "29c7bb");
        var web = new Color("263039");

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color color, bool smooth)
        {
            var n = (c-a).Cross(b-a);
            if (n.LengthSquared()<.0001f) return;
            if (n.Dot(outward)<0) { (b,c)=(c,b); n=-n; }
            n = n.Normalized();
            foreach (var p in new[] {a,b,c})
            {
                vertices.Add(p*.001f);
                normals.Add(smooth ? DomeNormal(p) : n);
                colors.Add(color);
            }
        }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color, bool smooth=false)
        {
            Triangle(a,b,c,normal,color,smooth);
            Triangle(a,c,d,normal,color,smooth);
        }
        void Commit(bool painted)
        {
            var data = new Godot.Collections.Array();
            data.Resize((int)Mesh.ArrayType.Max);
            data[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
            data[(int)Mesh.ArrayType.Normal] = normals.ToArray();
            if (!painted) data[(int)Mesh.ArrayType.Color] = colors.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,data);
            vertices.Clear(); normals.Clear(); colors.Clear();
        }
        static Vector3 DomeNormal(Vector3 p) =>
            new Vector3(p.X/86,(p.Y-58)/128,(p.Z-7)/171).Normalized();
        Vector3 Dome(float cross, float along)
        {
            float x = Mathf.Sin(cross), z = Mathf.Cos(cross)*Mathf.Cos(along);
            float y = Mathf.Cos(cross)*Mathf.Sin(along);
            float low = 59+14*z-(trail ? 17 : 6)*Mathf.Pow(Mathf.Max(0,-z),2);
            return new Vector3(86*x,low+112*y,7+122*z+6*Mathf.Min(z,0)-12*y);
        }
        // Raised longitudinal ribs over a recessed charcoal liner.
        float[] cuts = {-Mathf.Pi/2,-1.04f,-.87f,-.62f,-.46f,-.23f,-.10f,
                        .10f,.23f,.46f,.62f,.87f,1.04f,Mathf.Pi/2};
        const int steps = 24;
        bool Vent(int i,int j) => i%2==1 && (j is >=2 and <=9 || j is >=13 and <=21);
        for (int i=0;i<cuts.Length-1;i++)
        for (int j=0;j<steps;j++)
        {
            if (Vent(i,j)) continue;
            float t = Mathf.Pi*j/steps, u = Mathf.Pi*(j+1)/steps;
            var a = Dome(cuts[i],t); var b = Dome(cuts[i+1],t);
            var c = Dome(cuts[i+1],u); var d = Dome(cuts[i],u);
            Quad(a,b,c,d,DomeNormal((a+c)/2),Colors.White,true);
        }
        if (trail)
        {
            Vector3 Peak(float x,float length) => new(71*x,74-15*x*x-3*length,120-55*x*x+length*(43-14*x*x));
            for (int i=-8;i<8;i++)
            {
                float x=i/8f, y=(i+1)/8f;
                Quad(Peak(x,0),Peak(y,0),Peak(y,1),Peak(x,1),Vector3.Up,Colors.White);
                var lip = Vector3.Down*2;
                Quad(Peak(x,1),Peak(y,1),Peak(y,1)+lip,Peak(x,1)+lip,Vector3.Back,Colors.White);
                Quad(Peak(x,0)+lip,Peak(y,0)+lip,Peak(y,1)+lip,Peak(x,1)+lip,Vector3.Down,Colors.White);
            }
        }
        Commit(true);
        for (int i=0;i<cuts.Length-1;i++)
        for (int j=0;j<steps;j++)
        {
            float t = Mathf.Pi*j/steps, u = Mathf.Pi*(j+1)/steps;
            var a = Dome(cuts[i],t); var b = Dome(cuts[i+1],t);
            var c = Dome(cuts[i+1],u); var d = Dome(cuts[i],u);
            Vector3 Inner(Vector3 p) => p-4*DomeNormal(p);
            void Wall(Vector3 p,Vector3 q,Vector3 inside) =>
                Quad(p,q,Inner(q),Inner(p),inside-p,dark);
            if (Vent(i,j))
            {
                var mid = (a+b+c+d)/4;
                Quad(Inner(a),Inner(b),Inner(c),Inner(d),DomeNormal(mid),new Color("0c1219"),true);
                Wall(a,d,mid); Wall(b,c,mid);
                if (!Vent(i,j-1)) Wall(a,b,mid);
                if (!Vent(i,j+1)) Wall(c,d,mid);
            }
            if (j!=0 && j!=steps-1) continue;
            var left = j==0 ? a : d; var right = j==0 ? b : c;
            Vector3 Rim(Vector3 p) => Inner(p)-Vector3.Up*6;
            Quad(left,right,Rim(right),Rim(left),DomeNormal(left+right),dark);
            Quad(Rim(left),Rim(right),Rim(right)*.83f,Rim(left)*.83f,Vector3.Down,dark);
        }

        // The two edges meet at each bend and continue around the jaw.
        void Tape(Vector3[] path, Vector3[] across, Color color)
        {
            for (int i=1;i<path.Length;i++)
            {
                var p=path[i-1]; var q=path[i];
                var normal = new Vector3(p.X,Mathf.Min(0,p.Y),0);
                Quad(p-across[i-1],p+across[i-1],q+across[i],q-across[i],normal,color);
                foreach (int sign in new[] {-1,1})
                {
                    var a = p+sign*across[i-1]; var b = q+sign*across[i];
                    var rise = normal.Normalized()*.8f;
                    Quad(a,b,b+rise,a+rise,sign*across[i],dark);
                }
            }
        }
        foreach (int side in new[] {-1,1})
        {
            Vector3 P(float x,float y,float z) => new(side*x,y,z);
            var join=P(60,-22,7);
            var front = new[] {P(66,71,56),P(66,64,53),P(68,50,44),P(70,32,34),P(71,12,26),
                P(70,-4,21),P(66,-13,16),join};
            var rear = new[] {P(70,56,-48),P(69,40,-38),P(69,25,-31),P(66,9,-23),
                P(64,-5,-14),P(61,-15,-5),join};
            foreach (var run in new[] {front,rear})
            {
                var across = new Vector3[run.Length];
                for (int i=0;i<run.Length;i++)
                {
                    var tangent = run[System.Math.Min(run.Length-1,i+1)]-run[System.Math.Max(0,i-1)];
                    across[i] = tangent.Cross(Vector3.Right).Normalized()*4.5f;
                }
                Tape(run,across,web);
            }
            var jaw = new[] {join,P(60,-26,22),P(59,-32,37),P(54,-40,48),P(46,-50,56),
                P(36,-60,62),P(26,-68,65),P(15,-74,66),P(0,-76,66)};
            var widths = new[] {P(1,5,1),P(1,5,2),P(1,4,3),P(0,3,4),P(0,2,5),
                P(0,1,5),P(0,0,5),P(0,0,5),P(0,0,5)};
            Tape(jaw,widths,web);
            var plate = new[] {P(65,-15,-2),P(66,-15,17),P(62,-28,15),P(61,-28,4)};
            var inward = Vector3.Left*side*3;
            Quad(plate[0],plate[1],plate[2],plate[3],Vector3.Right*side,dark);
            for (int i=0;i<4;i++)
            {
                var a = plate[i]; var b = plate[(i+1)%4];
                Quad(a,b,b+inward,a+inward,(a+b)/2-join,dark);
            }
            Quad(P(64,-21,4),P(65,-21,13),P(64,-24,13),P(63,-24,4),Vector3.Right*side,accent);
        }
        Quad(new(-9,-77,59),new(9,-77,59),new(9,-77,73),new(-9,-77,73),Vector3.Down,dark);
        foreach (float z in new[] {59f,73f})
            Quad(new(-9,-77,z),new(9,-77,z),new(9,-75,z),new(-9,-75,z),Vector3.Back*(z-66),dark);
        foreach (int side in new[] {-1,1})
        {
            float x = side*9;
            Quad(new(x,-77,59),new(x,-77,73),new(x,-75,73),new(x,-75,59),Vector3.Right*side,dark);
        }
        Commit(false);
        mesh.SurfaceSetMaterial(1,new StandardMaterial3D {
            VertexColorUseAsAlbedo=true, VertexColorIsSrgb=true, Roughness=.88f,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled });
        return mesh;
    }
}
