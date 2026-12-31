using Godot;

public enum CyclistVisualStyle
{
    Road,
    MountainBike,
    Legacy
}

public static class CyclistVisualStylePolicy
{
    public static CyclistVisualStyle ForDiscipline(RouteDiscipline discipline) =>
        discipline == RouteDiscipline.MountainBike
            ? CyclistVisualStyle.MountainBike
            : CyclistVisualStyle.Road;

    public static CyclistVisualStyle ForRoute(RouteDiscipline discipline)
    {
        var routeStyle = ForDiscipline(discipline);
        var diagnosticOverride = OS.GetEnvironment("WODRA_VISUAL_PILOT").Trim().ToLowerInvariant();
        var style = diagnosticOverride switch
        {
            "road" => CyclistVisualStyle.Road,
            "mtb" => CyclistVisualStyle.MountainBike,
            "legacy" => CyclistVisualStyle.Legacy,
            "" => routeStyle,
            _ => routeStyle
        };

        if (diagnosticOverride is not ("" or "road" or "mtb" or "legacy"))
            GD.PushWarning($"Unknown WODRA_VISUAL_PILOT value '{diagnosticOverride}'; using route discipline {discipline} ({routeStyle}).");
        else if (diagnosticOverride.Length > 0)
            GD.Print($"[CyclistVisualStyle] diagnostic override={style}; routeDiscipline={discipline}; routeStyle={routeStyle}");
        else
            GD.Print($"[CyclistVisualStyle] selected={style}; routeDiscipline={discipline}; source=route-discipline");
        return style;
    }
}
