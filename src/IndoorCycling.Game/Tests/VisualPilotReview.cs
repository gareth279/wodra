using Godot;
public partial class VisualPilotReview : Node3D
{
    public override async void _Ready()
    {
        var style = CyclistVisualStylePolicy.ForRoute(RouteDiscipline.Road);
        var mode = style switch
        {
            CyclistVisualStyle.MountainBike => "mtb",
            CyclistVisualStyle.Legacy => "legacy",
            _ => "road"
        };
        var rider = new CyclistVisual();
        AddChild(rider);
        rider.Build(visualStyle: style);
        if (!rider.UsesImportedModel) { GetTree().Quit(1); return; }
        var folder = OS.GetEnvironment("WODRA_REVIEW_DIR");
        if (string.IsNullOrEmpty(folder)) folder = OS.GetUserDataDir();
        System.IO.Directory.CreateDirectory(folder);
        int index = 0;
        var camera = new Camera3D { Fov = 28 };
        AddChild(camera);
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-40,35,0), LightEnergy = 1.6f });
        camera.Environment = new Godot.Environment {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("dce4ec"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White,
            AmbientLightEnergy = .85f };
        rider.UpdateFromRideState(Vector3.Zero,Vector3.Forward,26,85,0,false,.1);
        rider.SetReviewCrankPhase(45);
        foreach (var view in new[] { new Vector3(4,1,.1f), new Vector3(1.61f,1.54f,4.04f),new Vector3(2,1.3f,-3.5f), new Vector3(.57f,1.32f,1.46f), new Vector3(1.21f,1.45f,-1.39f),
            new Vector3(.57f,1.32f,1.46f), new Vector3(.57f,1.32f,1.46f), new Vector3(.57f,1.32f,1.46f) })
        {
            if (index >= 5) rider.SetReviewCrankPhase(45 + 90*(index-4));
            camera.Position = view;
            camera.LookAt(index switch { 3 or >= 5 => new Vector3(0,1.09f,.19f), 4 => new Vector3(0,1.02f,-.36f), _ => new Vector3(0,.85f,0) });
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var path = System.IO.Path.Combine(folder, $"{mode}-{index++}.png");
            using var image = GetViewport().GetTexture().GetImage();
            if (image.SavePng(path) != Error.Ok) { GetTree().Quit(2); return; }
        }
        // Matched garment views, independent of camera bounds and garment volume.
        camera.Fov = 24;
        foreach (int phase in new[] {45,135,225,315})
        {
            rider.SetReviewCrankPhase(phase);
            foreach (var (label, eye) in new[] {
                ("rear", new Vector3(1.35f,1.55f,1.95f)),
                ("side", new Vector3(2.23f,1.13f,.06f)),
                ("back", new Vector3(0,1.48f,2.34f)) })
            {
                camera.Position = eye;
                camera.LookAt(new Vector3(0,1.125f,.02f));
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var frame = GetViewport().GetTexture().GetImage();
                if (frame.SavePng(System.IO.Path.Combine(folder,$"{mode}-{label}-{phase}.png")) != Error.Ok)
                {
                    GetTree().Quit(2);
                    return;
                }
            }
        }
        rider.SetReviewCrankPhase(45);
        var skull = (Skeleton3D)rider.FindChildren("*","Skeleton3D",true,false)[0];
        var head = skull.GlobalTransform*skull.GetBoneGlobalPose(skull.FindBone("head"));
        var center = head * new Vector3(0,.043f,.012f);
        var fill = new DirectionalLight3D { LightEnergy = .72f, RotationDegrees = new Vector3(24,143,0) };
        AddChild(fill);
        foreach (var (label, offset) in new[] {
            ("side",new Vector3(.76f,-.025f,0)),
            ("front",new Vector3(.27f,-.53f,-.47f)),
            ("rear",new Vector3(.56f,.31f,.41f)),
            ("chin",new Vector3(-.10f,-.38f,-.048f)) })
        {
            camera.Fov = label == "chin" ? 47 : 25;
            camera.Position = center+offset;
            camera.LookAt(center);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var frame = GetViewport().GetTexture().GetImage();
            if (frame.SavePng(System.IO.Path.Combine(folder,$"{mode}-head-{label}.png")) != Error.Ok)
            {
                GetTree().Quit(2);
                return;
            }
        }
        fill.Visible = false;
        var chase = new ChaseCamera { Environment = camera.Environment };
        AddChild(chase);
        chase.MakeCurrent();
        chase.Follow(Vector3.Zero,Vector3.Forward,1.0/60);
        foreach (int phase in new[] {45,135,225,315})
        {
            rider.SetReviewCrankPhase(phase);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var frame = GetViewport().GetTexture().GetImage();
            if (frame.SavePng(System.IO.Path.Combine(folder,$"{mode}-ride-{phase}.png")) != Error.Ok)
            {
                GetTree().Quit(2);
                return;
            }
        }
        rider.SetReviewCrankPhase(45);
        int surfaces = 0, triangles = 0;
        foreach (MeshInstance3D part in rider.FindChildren("*","MeshInstance3D",true,false))
        {
            if (!part.IsVisibleInTree()) continue;
            surfaces += part.Mesh.GetSurfaceCount();
            triangles += part.Mesh.GetFaces().Length / 3;
        }
        GD.Print($"Pilot {mode} visible surfaces={surfaces} triangles={triangles}");
        var wheel = rider.WheelAngleRadians;
        var crank = rider.CrankAngleRadians;
        rider.UpdateFromRideState(Vector3.Zero, Vector3.Forward, 26, 85, 0, true, .1);
        if (wheel != rider.WheelAngleRadians || crank != rider.CrankAngleRadians)
        {
            GetTree().Quit(3);
            return;
        }
        var front = (Node3D)rider.FindChild("FrontWheelSpin", true, false);
        var rig = (Skeleton3D)rider.FindChildren("*","Skeleton3D",true,false)[0];
        var steer = rider.FindChild("Steerer",true,false) as Node3D;
        float maxError = 0;
        var initial = front.Position;
        bool attached = mode == "legacy" || (front.GetParent() == steer &&
            rider.FindChild("ForkKit",true,false).GetParent() == steer &&
            (mode != "road" || rider.FindChild("RoadBikeCockpit",true,false).GetParent() == steer));
        for (int i = 1; i <= 72; i++)
        {
            var heading = Vector3.Forward.Rotated(Vector3.Up, i * .004f);
            rider.UpdateFromRideState(Vector3.Zero, heading, 26, 85, 0, false, 1.0/60);
            attached &= front.Position.IsEqualApprox(initial);
            if (mode != "mtb") continue;
            foreach (int side in new[] {-1,1})
            {
                var palm = rig.GlobalTransform * rig.GetBoneGlobalPose(rig.FindBone(side<0 ? "metacarpal2.L" : "metacarpal2.R")).Origin;
                var grip = steer!.ToGlobal(new Vector3(side*.309f,.162f,-.035f));
                maxError = Mathf.Max(maxError, palm.DistanceTo(grip));
            }
        }
        GD.Print($"Pilot {mode} attached={attached} max palm to grip axis={maxError:F4}m");
        var yaw = (rider.GlobalBasis.Inverse() * front.GlobalBasis).X.Z;
        GD.Print($"Pilot {mode} steering axis Z={yaw} nodes={rider.ApproximateNodeCount}");
        bool turned = Mathf.Abs(yaw) > .001f;
        bool ok = attached && maxError < .04f && turned == (mode != "legacy") && Mathf.Abs(yaw) <= .046f &&
            wheel != rider.WheelAngleRadians && crank != rider.CrankAngleRadians;
        ok &= VisualPilotContacts.Check(rider,rig,steer,mode);
        GetTree().Quit(ok ? 0 : 4);
    }
}
