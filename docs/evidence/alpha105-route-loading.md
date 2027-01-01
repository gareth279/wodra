# Alpha.105 route-loading evidence

## Packaged Compatibility run

The Windows `0.1.0-alpha.105` package was built locally from the Alpha.105 branch and run through its exported executable and main RideScreen. The verified ZIP SHA-256 was `06429789e75f4e564eadf316202fc7a1e0b441a6ac6c6802517822764e5fc755`. The renderer reported OpenGL 3.3 Compatibility on NVIDIA Quadro P620, driver 582.67, at the standard Medium graphics quality. A fresh isolated user-data directory was used with developer mode disabled. The review completed the normal first-run rider-profile dialog, opened route selection through the home screen's **Ride a route** action, and then exercised Start Ride through the normal route selector. Trainer readings came from Wodra's simulated trainer; no physical trainer or multiplayer service was connected.

The total, peak working set and worst-frame figures cover the interval from Start Ride through the first playable frame presentation. Progress remains indeterminate because the construction stages do not expose reliable percentage work units.

| Scenario | Click to playable | Peak process working set | Worst loading frame | Worst stage |
| --- | ---: | ---: | ---: | --- |
| Pine Hill, cold app/route start | 8.91 s | 838 MiB | 396 ms | Applying shared route scenery |
| Pine Hill, warm restart | 6.69 s | 967 MiB | 279 ms | Applying shared route scenery |
| Dunedin One-way: Oval to Gardens Loop | 14.24 s | 1,123 MiB | 231 ms | Building route landmarks and buildings |
| Otago Central Rail Trail: Clyde–Alexandra | 23.97 s | 1,106 MiB | 717 ms | Building route vegetation |

The packaged review passed 49 assertions. It verified the default catalogue, Pine Hill name, 1,322.4 m loop and 27.2 m ascent, route map and elevation preview, loading metadata/stage, trainer connection and live telemetry, injected construction failure and return, cancellation, duplicate Start Ride suppression, timer/FIT remaining stopped during construction, timer/FIT starting after the first playable frame, FIT finalization on exit, warm restart and switching to Dunedin and gravel routes. The test captures the real route-selection and loading screens in the local review output.

![Alpha.105 route selector with Pine Hill visible](alpha105-route-selection-p620-compat.png)

![Packaged Compatibility route-loading screen showing Pine Hill, its preview, live trainer telemetry and current stage](alpha105-route-loading-p620-compat.png)

`route_scene_ready`, `ride_first_playable_frame_presented`, `ride_simulation_started`, and `ride_fit_recording_started` were observed in order. Developer-disabled runs intentionally emit no debug ride snapshot. The separately run current-code debug-enabled Pine Hill cold check reached its first playable frame in 18.00 s and logged the first debug snapshot 520 ms later. This closes the old unexplained post-construction delay in the measured lifecycle: the old Alpha.104 snapshot was 11.8 s after visual route construction, while the current debug snapshot followed the first playable frame by about half a second. The Alpha.104 and Alpha.105 runs differ in route, renderer and test setup, so they are not a controlled performance comparison.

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

The Alpha.104 Dunedin One-way physical test recorded 16.0 s to visual route construction, 27.8 s from ride-start to the first debug snapshot, and a 27.4 s maximum wall-frame duration. FIT recording began before visual route construction completed. Alpha.105's packaged Compatibility run recorded 13.94 s click-to-first-playable on Dunedin One-way with a 232 ms worst loading frame. The Alpha.104 machine/renderer details were not available for a controlled comparison; the values use different lifecycle endpoints and should be read as field context, not a benchmark claim.

## Forward+ adapter diagnostics

Separate local Pine Hill runs used Godot 4.8 D3D12 Forward+ at Medium quality and explicitly selected these adapters. The packaged project renderer is Compatibility, so these are adapter-targeted development diagnostics, not packaged Compatibility measurements.

| GPU and quality | Route-ready | Click to first playable | Peak process working set | Worst loading frame | First debug snapshot after playable | Result |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Quadro P620, Medium | 28.95 s | 28.95 s | 1,340 MiB | 925 ms, placing trees and ground cover | 828 ms | 21 assertions passed |
| UHD 630, Medium | 30.75 s | 30.75 s | 1,958 MiB | 1,575 ms, shared route scenery | 3,545 ms | 21 assertions passed |

In these matched Medium Forward+ runs, UHD 630 reached the first playable frame 1.8 s later than P620, used 618 MiB more working set and had a 650 ms higher worst loading-frame duration. Both runs passed the 5 s snapshot assertion. The Alpha.105 Compatibility package was run on P620; UHD 630 Compatibility performance was not available in this session.

## Functional and packaging regression results

- `PineHillRideScreenReviewTest.tscn`: 53 production assertions passed. Pine Hill completed three closed laps; HUD lap transitions worked and normal ride exit finalized a 215-sample FIT over 3,974.5 m. It also covered failure recovery, duplicate Start Ride handling, warm restart, trainer telemetry, AI riders, pacers, companion rider snapshots and Dunedin/gravel route switching.
- The current packaged Compatibility route-loading review passed 49 assertions on the real RideScreen entry path, with developer mode disabled and simulated trainer telemetry.
- `RouteCatalogueRideScreenReviewTest.tscn`: 74 assertions passed with developer mode disabled, including Pine Hill's default catalogue entry, route preview and elevation profile.
- `DeviceConnectionAutomationReviewTest.tscn`: passed with simulated Windows trainer, heart-rate monitor and steering sensor. Connected-device handoff into FIT replay passed after the Dunedin route load and released the prior trainer client.
- Release packaging verified eight Alpha route packages, Pine Hill's runtime assets and sidecars, the Windows executable/runtime, user-data isolation smoke, portable XC asset smoke, Velopack installer/feed and SHA-256. Stable retains its seven-route allowlist. The package was built for review; no release was published.
- `IndoorCycling.VisualRoute.Tests`, route-package verification and release-channel policy checks passed. Physical trainer, ANT+/BLE sensor and live multiplayer checks were unavailable; this evidence does not claim those as verified.
