using Godot;
using System;
using System.Linq;
using System.Collections.Generic;

// Offline CPU skinning for the review scene only. Sample the real surfaces rather
// than assuming the wrist and ankle transforms are contact points.
internal static class VisualPilotContacts
{
    private sealed class SkinSamples
    {
        private readonly Vector3[] _vertices;
        private readonly int[] _bones;
        private readonly float[] _weights;
        private readonly int[] _indices;
        private readonly Transform3D[] _bind;
        private readonly Transform3D[] _pose;
        private readonly int[] _boneIds;
        private readonly Skeleton3D _rig;
        private readonly int[] _used;
        public SkinSamples(MeshInstance3D mesh, int surface, Skeleton3D rig, bool hands)
        {
            var data = mesh.Mesh.SurfaceGetArrays(surface);
            _vertices = data[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            _bones = data[(int)Mesh.ArrayType.Bones].AsInt32Array();
            _weights = data[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            _rig = rig;
            var skin = mesh.Skin;
            var binds = Enumerable.Range(0,skin.GetBindCount()).ToArray();
            _bind = binds.Select(skin.GetBindPose).ToArray();
            _pose = new Transform3D[binds.Length];
            _boneIds = binds.Select(i => skin.GetBindBone(i) >= 0 ? skin.GetBindBone(i)
                : rig.FindBone(skin.GetBindName(i))).ToArray();
            var hand = _boneIds.Select(i => rig.GetBoneName(i).ToString())
                .Select(name => name.StartsWith("metacarpal") || name.StartsWith("finger") || name.StartsWith("wrist")).ToArray();
            _indices = hands ? Enumerable.Range(0,_vertices.Length).Where(i =>
                Enumerable.Range(4*i,4).Any(j => _weights[j] > .2f && hand[_bones[j]])).ToArray()
                : data[(int)Mesh.ArrayType.Index].AsInt32Array();
            _used = _indices.SelectMany(i => Enumerable.Range(4*i,4)).Select(i => _bones[i]).Distinct().ToArray();
        }

        public Vector3[] Sample(Transform3D inverse)
        {
            var root = inverse * _rig.GlobalTransform;
            foreach (int b in _used) _pose[b] = root * _rig.GetBoneGlobalPose(_boneIds[b]) * _bind[b];
            var result = new Vector3[_indices.Length];
            for (int k=0;k<result.Length;k++)
            {
                int i = _indices[k];
                for (int j=4*i;j<4*i+4;j++)
                    result[k] += (_pose[_bones[j]] * _vertices[i]) * _weights[j];
            }
            return result;
        }
    }

    // Index small triangles in cockpit space, including every cell touched by their bounds.
    private sealed class GripSurface
    {
        private readonly Dictionary<Vector3I,List<int>> _cells = new();
        private readonly Vector3[] _faces;
        private static Vector3I Cell(Vector3 v) => (Vector3I)(v/.02f).Floor();
        public GripSurface(MeshInstance3D mesh)
        {
            _faces = mesh.Mesh.GetFaces();
            for (int i=0;i<_faces.Length;i+=3)
            {
                var a = _faces[i]; var b = _faces[i+1]; var c = _faces[i+2];
                if (Mathf.Abs(a.X)<.15f && Mathf.Abs(b.X)<.15f && Mathf.Abs(c.X)<.15f) continue;
                var lo = Cell(a.Min(b).Min(c)-Vector3.One*.012f);
                var hi = Cell(a.Max(b).Max(c)+Vector3.One*.012f);
                for (int x=lo.X;x<=hi.X;x++)
                for (int y=lo.Y;y<=hi.Y;y++)
                for (int z=lo.Z;z<=hi.Z;z++)
                {
                    var key = new Vector3I(x,y,z);
                    if (!_cells.TryGetValue(key,out var list)) _cells[key] = list = new();
                    list.Add(i);
                }
            }
        }
        public float Gap(Vector3[] points, int side)
        {
            float best = float.PositiveInfinity;
            foreach (var p in points)
            {
                if (best < 1e-6f) break; // Sub-millimetre witness is sufficient.
                if (side*p.X < .15f || !_cells.TryGetValue(Cell(p),out var list)) continue;
                foreach (var i in list)
                {
                    var a = _faces[i]; var b = _faces[i+1]; var c = _faces[i+2];
                    var n = (b-a).Cross(c-a);
                    if (n.LengthSquared()<1e-18f) continue;
                    float height = (p-a).Dot(n);
                    float d = height*height/n.LengthSquared();
                    if (d >= best) continue;
                    if ((b-a).Cross(p-a).Dot(n) >= 0 && (c-b).Cross(p-b).Dot(n) >= 0 &&
                        (a-c).Cross(p-c).Dot(n) >= 0) best = d;
                    else
                    {
                        best = Math.Min(best,p.DistanceSquaredTo(Geometry3D.GetClosestPointToSegment(p,a,b)));
                        best = Math.Min(best,p.DistanceSquaredTo(Geometry3D.GetClosestPointToSegment(p,b,c)));
                        best = Math.Min(best,p.DistanceSquaredTo(Geometry3D.GetClosestPointToSegment(p,c,a)));
                    }
                }
            }
            return Mathf.Sqrt(best);
        }
    }

    // Vertical clearance at the top of the actual pedal platform, in pedal coordinates.
    private static float Clearance(Vector3[] sole, Vector3 top)
    {
        float gap = float.PositiveInfinity;
        for (int i=0;i<sole.Length;i+=3)
        {
            var a = sole[i]; var u = sole[i+1]-a; var v = sole[i+2]-a; var p = top-a;
            var det = u.X*v.Z-u.Z*v.X;
            if (Mathf.Abs(det)<1e-9f) continue;
            float s = (p.X*v.Z-p.Z*v.X)/det, t = (u.X*p.Z-u.Z*p.X)/det;
            if (s>=0 && t>=0 && s+t<=1) gap = Math.Min(gap,s*u.Y+t*v.Y-p.Y);
        }
        return gap;
    }

    private static bool CheckTrailShell(CyclistVisual rider, Skeleton3D rig)
    {
        var bib = (MeshInstance3D)rider.FindChild("RiderBibShortsShell",true,false);
        var legs = new SkinSamples(bib,1,rig,false);
        var saddle = (MeshInstance3D)rider.FindChild("RoadBikeSaddle",true,false);
        var crank = (Node3D)rider.FindChild("CrankPivot",true,false);
        using var seat = new TriangleMesh();
        seat.CreateFromFaces(saddle.Mesh.GetFaces());
        var knees = new[] {rig.FindBone("lowerleg01.L"),rig.FindBone("lowerleg01.R")};
        int hits = 0;
        float knee = float.PositiveInfinity, above = float.PositiveInfinity;
        var inverse = saddle.GlobalTransform.AffineInverse();
        var toBike = rider.GlobalTransform.AffineInverse()*saddle.GlobalTransform;
        var bottom = rider.ToLocal(crank.GlobalPosition);
        for (int phase=0;phase<360;phase+=5)
        {
            rider.SetReviewCrankPhase(phase);
            var shell = legs.Sample(inverse);
            var centers = knees.Select(b => inverse*rig.GlobalTransform*rig.GetBoneGlobalPose(b).Origin).ToArray();
            for (int i=0;i<shell.Length;i++)
            {
                var p = shell[i];
                knee = Mathf.Min(knee,Mathf.Min(p.DistanceTo(centers[0]),p.DistanceTo(centers[1])));
                above = Mathf.Min(above,(toBike*p).Y-bottom.Y-.20f);
                var q = shell[i%3==2 ? i-2 : i+1];
                if (Mathf.Min(Mathf.Abs(p.X),Mathf.Abs(q.X))>.072f) continue;
                if (seat.IntersectSegment(p,q).Count>0) hits++;
            }
        }
        GD.Print($"Pilot shell saddle crossings={hits} knee center={knee:F3}m crank margin={above:F3}m");
        return hits==0 && knee>.06f && above>0;
    }

    private static bool CheckHelmet(CyclistVisual rider, Skeleton3D rig)
    {
        var helmet = (MeshInstance3D)rider.FindChild("PilotHelmet",true,false);
        var attachment = rider.FindChild("CyclingHelmetHeadAttachment",true,false) as BoneAttachment3D;
        if (attachment is null || attachment.BoneName != "head" || !attachment.IsAncestorOf(helmet) ||
            !helmet.Visible || helmet.Mesh is null || helmet.Mesh.GetSurfaceCount() != 2)
        {
            GD.Print("Pilot helmet attachment/visibility/surface contract failed");
            return false;
        }

        var shellVertices = helmet.Mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var strapArrays = helmet.Mesh.SurfaceGetArrays(1);
        var strapVertices = strapArrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var strapColors = strapArrays[(int)Mesh.ArrayType.Color].AsColorArray();
        var strapWeb = new Color("263039");
        int JoinedStrapVertices(int side) => Enumerable.Range(0, strapVertices.Length).Count(index =>
            Math.Abs(strapColors[index].R - strapWeb.R) < .01f &&
            Math.Abs(strapColors[index].G - strapWeb.G) < .01f &&
            Math.Abs(strapColors[index].B - strapWeb.B) < .01f &&
            strapVertices[index].DistanceTo(new Vector3(side * .060f, -.022f, .007f)) <= .012f);
        var leftJoinVertices = JoinedStrapVertices(-1);
        var rightJoinVertices = JoinedStrapVertices(1);
        var minimumShellVertices = rider.VisualStyle == CyclistVisualStyle.MountainBike ? 1350 : 1000;
        if (shellVertices.Length < minimumShellVertices || strapVertices.Length < 1000 ||
            leftJoinVertices < 8 || rightJoinVertices < 8)
        {
            GD.Print($"Pilot helmet fit/strap geometry failed: shellVertices={shellVertices.Length}, " +
                $"strapVertices={strapVertices.Length}, leftYJoin={leftJoinVertices}, rightYJoin={rightJoinVertices}, style={rider.VisualStyle}");
            return false;
        }
        GD.Print($"Pilot helmet style={rider.VisualStyle} follows head bone; shellVertices={shellVertices.Length}, " +
            $"strapYJoinVertices={leftJoinVertices}/{rightJoinVertices}");
        var skin = new SkinSamples((MeshInstance3D)rider.FindChild("Human",true,false),0,rig,false);
        var faces = helmet.Mesh.GetFaces();
        int head = rig.FindBone("head");
        int hits = 0;
        for (int phase=0;phase<360;phase+=5)
        {
            rider.SetReviewCrankPhase(phase);
            var frame = rig.GlobalTransform*rig.GetBoneGlobalPose(head);
            using var body = new TriangleMesh();
            body.CreateFromFaces(skin.Sample(frame.AffineInverse()));
            for (int i=0;i<faces.Length;i++)
            {
                var p = faces[i]; var q = faces[i%3==2 ? i-2 : i+1];
                if (body.IntersectSegment(p,q).Count == 0) continue;
                if (hits<3) GD.Print($"Helmet hit at {phase} degrees, edge {i} {p*1000} {q*1000}");
                hits++;
            }
        }
        GD.Print($"Pilot helmet surface crossings={hits}");
        return hits==0;
    }

    public static bool CheckEnhancedHelmet(CyclistVisual rider)
    {
        if (rider.VisualStyle == CyclistVisualStyle.Legacy || !rider.UsesEnhancedPresentation) return false;
        var rig = (Skeleton3D)rider.FindChildren("*", "Skeleton3D", true, false).Single();
        return CheckHelmet(rider, rig);
    }

    public static bool Check(CyclistVisual rider, Skeleton3D rig, Node3D? steer, string mode)
    {
        MeshInstance3D Part(string name) => (MeshInstance3D)rider.FindChild(name,true,false);
        var hands = new SkinSamples(Part("Human"),0,rig,true);
        var bar = Part(mode=="mtb" ? "ForkKit" : "RoadBikeCockpit");
        var surface = new GripSurface(bar);
        // The imported shoe splits its underside across both material surfaces.
        var shoes = new[] { "L","R" }.Select(s => {
            var shoe = Part("CyclingShoe"+s);
            return Enumerable.Range(0,shoe.Mesh.GetSurfaceCount()).Select(i => new SkinSamples(shoe,i,rig,false)).ToArray();
        }).ToArray();
        var pedals = new[] { Part("LeftPedal"),Part("RightPedal") };
        var tops = pedals.Select(m => {
            var center = m.GetAabb().GetCenter();
            return m.Mesh.GetFaces().Where(p => Mathf.Abs(p.X-center.X)<.025f && Mathf.Abs(p.Z-center.Z)<.025f)
                .Where(p => p.Y > center.Y).OrderBy(p => (p.X-center.X)*(p.X-center.X)+(p.Z-center.Z)*(p.Z-center.Z)-.01f*p.Y).First();
        }).ToArray();
        float peak = 0, low = float.PositiveInfinity, high = float.NegativeInfinity;
        var axis = steer?.Quaternion.GetAxis() ?? Vector3.Up;
        foreach (float angle in steer == null ? new[]{0f} : new[]{-.045f,-.0225f,0f,.0225f,.045f})
        {
            if (steer != null) steer.Quaternion = new Quaternion(axis.Normalized(),angle);
            for (int phase=0;phase<360;phase+=5)
            {
                rider.SetReviewCrankPhase(phase);
                var samples = hands.Sample(bar.GlobalTransform.AffineInverse());
                for (int i=0;i<2;i++)
                {
                    peak = Math.Max(peak,surface.Gap(samples,2*i-1));
                    var inverse = pedals[i].GlobalTransform.AffineInverse();
                    float gap = shoes[i].Min(section => Clearance(section.Sample(inverse),tops[i]));
                    low = Math.Min(low,gap);
                    high = Math.Max(high,gap);
                }
            }
        }
        GD.Print($"Pilot {mode} worst hand gap={peak*1000:F2}mm, sole clearance={low*1000:F2}..{high*1000:F2}mm");
        return peak < .012f && low > -.012f && high < .012f &&
            (mode != "mtb" || CheckTrailShell(rider,rig)) &&
            (mode == "legacy" || CheckHelmet(rider,rig));
    }
}
