# Alpha.105 route-loading evidence

## Packaged Compatibility run

The Windows `0.1.0-alpha.105` export was built from source commit `bfd209f720dde2b8b58493334177db99cb099865` and run through its actual executable and main RideScreen. The ZIP SHA-256 is `3cb16807c60430a0981015e676522ac5afd587a074e78e671e57649d51998ed5`. The exported executable reported OpenGL 3.3 Compatibility on NVIDIA Quadro P620, driver 582.67, at Medium quality. A fresh isolated user-data directory was used with developer mode disabled. The review completed the normal first-run rider-profile dialog, opened route selection through the home screen's **Ride a route** action, and exercised Start Ride through the normal route selector. Trainer readings came from Wodra's simulated trainer; no physical trainer, sensor or multiplayer service was connected. The package metadata and Alpha feed identify this build as `0.1.0-alpha.105`; the raw export's diagnostics identify it as an unpackaged build because this run did not use a Velopack install or portable launcher.

The total, peak working set and worst-frame figures cover the interval from Start Ride through the first playable frame presentation. Progress remains indeterminate because the construction stages do not expose reliable percentage work units.

| Scenario | Click to playable | Peak process working set | Worst loading frame | Worst stage |
| --- | ---: | ---: | ---: | --- |
| Pine Hill, first completed load in a fresh profile | 9.08 s | 838 MiB | 401 ms | Building mapped street sections |
| Pine Hill, warm restart | 6.71 s | 976 MiB | 276 ms | Applying shared route scenery |
| Dunedin One-way: Oval to Gardens Loop | 14.15 s | 1,203 MiB | 228 ms | Building route landmarks and buildings |
| Otago Central Rail Trail: Clyde–Alexandra | 23.95 s | 1,246 MiB | 714 ms | Building route vegetation |

The exact-head packaged review passed 49 assertions. It verified Pine Hill's default catalogue entry, 1,322.4 m loop and 27.2 m ascent, route map and elevation preview, loading metadata/stage, simulated trainer connection and live telemetry, injected construction failure and recovery, cancellation, duplicate Start Ride suppression, timer/FIT remaining stopped during construction, timer/FIT starting after the first playable frame, FIT finalization on exit, warm restart and switching to Dunedin and gravel routes. The first Pine Hill loading screen was presented 8.5 ms after the click. The previous local export measured 8.91/6.69/14.24/23.97 s for these cases; the exact-head run was 9.08/6.71/14.15/23.95 s. The route-ready differences are within run variation; this did not demonstrate a practical route-time optimization. The worst gravel loading frame remained about 714 ms. Sequential route switches raised the measured process working set to 1,246 MiB, and memory reclamation between route exits was not demonstrated. The test captures the real route-selection and loading screens in the local review output.

The packaged `builtin-route-manifest.json` contains eight route bundles, including Pine Hill. The normal selector displays nine choices because the built-in 250 m indoor velodrome is procedural and is not a route bundle. `ReleaseChannelPolicy.ps1` still lists seven Stable route IDs. The package manifest and route catalogue report Pine Hill as non-experimental, and its runtime assets and sidecars are present in the export.

![Alpha.105 route selector with Pine Hill visible](alpha105-route-selection-p620-compat.png)

![Packaged Compatibility route-loading screen showing Pine Hill, its preview, live trainer telemetry and current stage](alpha105-route-loading-p620-compat.png)

`route_start_clicked`, `route_loading_screen_presented`, each `route_loading_stage_started`/`completed` pair, `route_scene_ready`, `ride_first_playable_frame_presented`, `ride_simulation_started`, and `ride_fit_recording_started` were observed in lifecycle order. Developer-disabled runs intentionally emit no debug ride snapshot. A separate current-code debug-enabled Pine Hill check logged its first debug snapshot 520 ms after the first playable frame. The Alpha.104 snapshot was 11.8 s after its visual route construction marker; this follow-up shows that Alpha.105's first snapshot follows playability promptly, but the endpoints differ and do not identify exactly where all of the old 11.8 s was spent. The Alpha.104 and Alpha.105 runs differ in route, renderer and test setup, so they are not a controlled performance comparison.

The exported package printed the expected `WorldLoad` error for the intentionally invalid test route, then passed recovery. Godot also printed renderer RID/ObjectDB leak warnings at the review process's forced test shutdown; these are test-run shutdown diagnostics, not a clean long-session leak measurement. Peak working set is reported because it is directly instrumented during loading, but memory reclamation after each route exit was not separately profiled.

## Headless source route matrix

The current Debug assembly was built and tested with Godot 4.8 .NET, the dummy/headless renderer, isolated user data, developer mode disabled and simulated trainer telemetry. These timings are useful for the harness and must not be compared directly with the packaged P620 Compatibility run.

| Scenario | Click to playable | Peak process working set | Worst loading frame |
| --- | ---: | ---: | ---: |
| Pine Hill, cold start | 18.31 s | 985 MiB | 362 ms |
| Pine Hill, warm restart | 17.11 s | 1,077 MiB | 257 ms |
| Dunedin One-way: Oval to Gardens Loop | 34.14 s | 1,224 MiB | 236 ms |
| Otago Central Rail Trail: Clyde–Alexandra | 58.55 s | 1,229 MiB | 861 ms |

The loading stage with the largest duration remains shared route scenery: approximately 13.1 s on Pine Hill, 25.5 s on Dunedin One-way and 53.8 s on the gravel route in the headless measurements. The loading screen stays in its staged, indeterminate state while chunk and batch construction yields to the UI. Long route builds still take time, and the gravel case can still have a noticeable sub-second frame stall.

## Alpha.104 comparison

The Alpha.104 Dunedin One-way physical test recorded 16.0 s to visual route construction, 27.8 s from ride-start to the first debug snapshot, and a 27.4 s maximum wall-frame duration. The current packaged Compatibility run recorded 15.33 s click-to-first-playable on Dunedin One-way with a 240 ms worst loading frame. Alpha.104 machine/renderer details were not available for a controlled comparison; these measurements use different lifecycle endpoints and should be read as field context, not a benchmark claim. FIT now begins only after `ride_first_playable_frame_presented`.

## Forward+ adapter diagnostics

Separate local Pine Hill runs used Godot 4.8 D3D12 Forward+ at Medium quality and explicitly selected these adapters. The packaged project renderer is Compatibility, so these are adapter-targeted development diagnostics, not packaged Compatibility measurements.

| GPU and quality | Route-ready | Click to first playable | Peak process working set | Worst loading frame | First debug snapshot after playable | Result |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Quadro P620, Medium | 28.95 s | 28.95 s | 1,340 MiB | 925 ms, placing trees and ground cover | 828 ms | 21 assertions passed |
| UHD 630, Medium | 30.75 s | 30.75 s | 1,958 MiB | 1,575 ms, shared route scenery | 3,545 ms | 21 assertions passed |

In these matched Medium Forward+ runs, UHD 630 reached the first playable frame 1.8 s later than P620, used 618 MiB more working set and had a 650 ms higher worst loading-frame duration. Both runs passed the 5 s snapshot assertion. The Alpha.105 Compatibility package was run on P620; UHD 630 Compatibility performance was not available in this session.

## Functional and packaging regression results

- `PineHillRideScreenReviewTest.tscn`: 53 source production assertions passed. Pine Hill completed three closed laps; HUD lap transitions worked and normal ride exit finalized a 215-sample FIT over 3,974.5 m. It also covered failure recovery, duplicate Start Ride handling, warm restart, trainer telemetry, AI riders, pacers, companion rider snapshots and Dunedin/gravel route switching.
- The current packaged Compatibility route-loading review passed 49 assertions on the real RideScreen entry path, with developer mode disabled and simulated trainer telemetry. Its process printed Godot RID/ObjectDB leak warnings at test shutdown; this harness quit after validation, so these are not a clean long-session leak measurement.
- `RouteCatalogueRideScreenReviewTest.tscn`: 74 assertions passed with developer mode disabled, including Pine Hill's default catalogue entry, route preview and elevation profile.
- `DeviceConnectionAutomationReviewTest.tscn`: passed with simulated Windows trainer, heart-rate monitor and steering sensor. Connected-device handoff into FIT replay passed after the Dunedin route load and released the prior trainer client.
- Release packaging verified eight Alpha route bundles, Pine Hill's runtime assets and sidecars, the Windows executable/runtime, user-data isolation smoke, portable XC asset smoke, Velopack installer/feed and SHA-256. Stable retains its seven-route allowlist. The package was built locally for review; no release was published.
- `IndoorCycling.VisualRoute.Tests`, route-package verification and release-channel policy checks passed. Physical trainer, ANT+/BLE sensor and live multiplayer checks were unavailable; this evidence does not claim those as verified.
