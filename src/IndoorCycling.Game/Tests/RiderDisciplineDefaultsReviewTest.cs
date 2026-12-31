using Godot;
using IndoorCycling.Core.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

/// <summary>Checks the ordinary route-picker rider defaults through the production RideScreen.</summary>
public partial class RiderDisciplineDefaultsReviewTest : Node
{
    private int _assertions;

    public override async void _Ready()
    {
        try
        {
            System.Environment.SetEnvironmentVariable("WODRA_VISUAL_PILOT", null);
            DisplayServer.WindowSetSize(new Vector2I(1280, 720));
            var screen = GD.Load<PackedScene>("res://Scenes/RideScreen.tscn").Instantiate<Control>();
            AddChild(screen);
            await Frames(8);

            var profile = new RiderProfileRecord(Guid.NewGuid(), "Rider Defaults Review",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 74, 9, true, 50);
            await GameBootstrap.SaveProfileAsync(profile);
            await GameBootstrap.SetActiveProfileAsync(profile.Id);
            GameBootstrap.Settings.DummyTrainer.Mode = "Watts";
            GameBootstrap.Settings.DummyTrainer.TargetWatts = 220;
            GameBootstrap.Settings.DummyTrainer.CadenceRpm = 86;
            GameBootstrap.ConfigureFakeTrainerMode();

            var session = screen.GetNode<RideSessionNode>("RideSessionNode");
            var world = screen.GetNode<RideWorldView>("RideWorldView");
            var hud = screen.GetNode<HudController>("HudController");
            var selection = screen.GetNode<RouteSelectionPanelController>("RouteSelectionPanel");
            var road = RouteCatalog.GetById("dunedin-one-way-oval-gardens")
                ?? throw new InvalidOperationException("The bundled Road route is unavailable.");
            var mtb = RouteCatalog.GetById("signal-hill-big-easy-mtb")
                ?? throw new InvalidOperationException("The bundled MTB route is unavailable.");

            selection.ShowRouteSelection();
            await StartSelectedRoute(screen, selection, session, hud, road);
            var roadRider = world.PlayerRider ?? throw new InvalidOperationException("Road RideScreen did not create the player rider.");
            Assert(session.CurrentRoute?.Id == road.Id
                && roadRider.VisualStyle == CyclistVisualStyle.Road
                && roadRider.UsesEnhancedPresentation && roadRider.UsesImportedModel,
                $"normal route-picker Road Start Ride selects the enhanced imported road rider with override unset (style={roadRider.VisualStyle}, enhanced={roadRider.UsesEnhancedPresentation}, imported={roadRider.UsesImportedModel})");
            Assert(VisualPilotContacts.CheckEnhancedHelmet(roadRider),
                "normal Road selection keeps the head-bound helmet, both Y strap joins, and head-phase clearance");
            var roadRig = roadRider.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().Single();
            var roadSteerer = roadRider.FindChild("Steerer", true, false) as Node3D;
            Assert(VisualPilotContacts.Check(roadRider, roadRig, roadSteerer, "road"),
                "normal Road selection preserves grip, pedal, helmet, and contact checks");

            await session.ExitToRouteSelectionAsync();
            await StartSelectedRoute(screen, selection, session, hud, mtb);
            var mtbRider = world.PlayerRider ?? throw new InvalidOperationException("MTB RideScreen did not create the player rider.");
            Assert(session.CurrentRoute?.Id == mtb.Id
                && mtbRider.VisualStyle == CyclistVisualStyle.MountainBike
                && mtbRider.UsesEnhancedPresentation && mtbRider.UsesImportedModel
                && mtbRider.FindChild("ForkKit", true, false) is MeshInstance3D,
                $"normal route-picker MTB Start Ride selects the enhanced imported MTB rider and fork with override unset (style={mtbRider.VisualStyle}, enhanced={mtbRider.UsesEnhancedPresentation}, imported={mtbRider.UsesImportedModel})");
            Assert(VisualPilotContacts.CheckEnhancedHelmet(mtbRider),
                "normal MTB selection keeps the visor, head-bound helmet, both Y strap joins, and head-phase clearance");

            GD.Print($"[RiderDisciplineDefaultsReview] PASS {_assertions} assertions; normal route-picker Road and MTB; WODRA_VISUAL_PILOT unset");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PushError($"[RiderDisciplineDefaultsReview] FAIL: {error}");
            GetTree().Quit(1);
        }
    }

    private async Task StartSelectedRoute(Control screen, RouteSelectionPanelController selection,
        RideSessionNode session, HudController hud, RouteDefinition route)
    {
        selection.Show();
        hud.Hide();
        var choice = selection.FindChildren("RouteChoice", "Button", true, false).OfType<Button>()
            .SingleOrDefault(button => button.Text.StartsWith(route.Name + "\n", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{route.Name} is missing from the production route picker.");
        choice.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        if (selection.SelectedRouteId != route.Id)
            throw new InvalidOperationException($"The route picker did not select {route.Id}.");
        var start = selection.FindChildren("StartRide", "Button", true, false).OfType<Button>().Single();
        if (start.Disabled) throw new InvalidOperationException($"Start Ride is disabled for {route.Id}.");
        start.EmitSignal(BaseButton.SignalName.Pressed);
        await Settle(2);
        if (session.CurrentRoute?.Id != route.Id)
            throw new InvalidOperationException($"The production Start Ride action did not start {route.Id}.");
        GD.Print($"[RiderDisciplineDefaultsReview] route-picker started {route.Id}; player={screen.GetNode<RideWorldView>("RideWorldView").PlayerRider?.VisualStyle}");
    }

    private void Assert(bool condition, string message)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(message);
        GD.Print($"[RiderDisciplineDefaultsReview] PASS: {message}");
    }

    private async Task Settle(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
