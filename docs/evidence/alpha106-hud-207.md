# Alpha.106 HUD regression fix (#207)

## Reproduced cause and correction

Route selection hides the `HudController` parent. The route-ready path refreshed its child panels but never showed that parent again, leaving the rendered ride without metrics or controls. `RideSessionNode` now prepares and shows the normal HUD before presenting the first playable frame. Simulation time and FIT recording still start after that frame. The saved HUD preference remains in effect, and developer mode is not required.

The previous review gap was that CI's Pine Hill scene ran headlessly and asserted route/loading/timer behavior without asserting effective HUD visibility. The RideScreen review now checks the HUD parent, metrics, gradient, and Pause/Menu controls at first playability; waits for distance and elapsed labels to advance; and captures the rendered first-playable frame in non-headless runs. Windows validation requires the new visibility and live-value assertions, with developer mode off. The same review continues through three laps, FIT finalization, route switching, duplicate starts, cancellation, and recovery.

## Exported Windows package check

The screenshot below came from the exported `Wodra.exe` and `Wodra.pck` built from source commit `5cf3a266` using the Windows Desktop Release preset. It ran the exported main scene and drove the normal home, route selector, and Start Ride controls in packaged review mode. The adjacent built-in route bundle was generated from the same checkout as `0.1.0-alpha.106`; it contained eight Alpha routes. This was a real Compatibility renderer window, not a headless or source-scene capture.

Machine: NVIDIA Quadro P620, driver 582.67, Godot 4.8, OpenGL Compatibility, Medium, 1152×648. Each run used a fresh isolated profile, developer mode off, and the simulated trainer at 1,500 W / 95 rpm. No physical trainer was attached.

| Route | Metadata loaded from normal selector | Click to playable | Peak working set | Worst loading frame and stage | Result |
| --- | --- | ---: | ---: | --- | --- |
| Dunedin South Dunedin Coastal Loop | 8,276.4 m; 74.5 m ascent | 19.173 s | 1,161.8 MiB | 381.5 ms; placing trees and ground cover | 27 assertions passed |
| Pine Hill, Dunedin | 1,322.4 m; 27.2 m ascent | 9.228 s | 826.5 MiB | 394.3 ms; applying shared route scenery | 35 assertions passed |

Both package runs verified the visible HUD at first playability, live simulated telemetry, advancing distance/timer labels, manual hide/show, Pause/Resume, and delayed simulation/FIT start. South Dunedin also exercised the loading failure recovery, cancel/retry, and duplicate Start Ride path. The first-frame timer is expected to show zero; it advances after simulation starts.

The South Dunedin run recorded 23.5 km/h, 1,500 W, 95 rpm, and a visible route map. Its FIT and ride timer began after the first playable frame. The separately executed CI-order headless suite passed 72 production assertions, including three Pine Hill laps (3,974.8 m), FIT finalization with 219 samples, and Dunedin/gravel route-switch lifecycle checks. The companion trace review passed 360 identical samples with relay success, HTTP failure, timeout, and companion-disabled scenarios.

### Captured first playable frame

![Exported Alpha.106 Compatibility ride frame showing the South Dunedin rider, live HUD metrics, route map, and ride controls.](alpha106-hud-207-south-first-playable.png)

Screenshot SHA-256: `5ed1466b2bb8b6b753f7c1aae8fb053a57a7107eddb5e8abb744e30364889889`.

## Package identity

- Source commit: `5cf3a266`
- Version manifest: `0.1.0-alpha.106`; eight Alpha route packages
- `Wodra.exe` SHA-256: `5cce4904559ce47e75964617c38d1db924320f36faa46add6d7a8fa99a335fae`
- `Wodra.pck` SHA-256: `c114bace7f5352cc065e2c1b03d0dfde70259fa1e037eedfdb3a31bae8348db2`
- `Routes/builtin-route-manifest.json` SHA-256: `3a3b80b6d9d6462cbac3e72ee0df13974d4705e80ff2183e1b2cb095f48994ff`
- Release game build: 0 errors, 7 existing warnings

These checks used simulated trainer telemetry on the P620. They do not establish behavior on the owner's physical trainer, migrated user profile, other GPUs, or live multiplayer. Private field photos and raw diagnostics are not included.
