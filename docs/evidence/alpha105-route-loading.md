# Alpha.105 route-loading evidence

## Test conditions

Automated route reviews used the repository-pinned Godot 4.8 .NET runtime, a Debug game build, isolated user data and the simulated trainer. Headless results use Godot's dummy renderer. They cover a first Pine Hill load, a warm Pine Hill restart, Dunedin One-way and the Otago Central Rail Trail gravel route. `route_scene_ready` records completion of scene construction. The loading lifecycle remains open until the first playable frame is rendered, so the final loading time, peak memory and worst frame include that presentation step.

The P620 and UHD 630 runs used the actual local GPUs with Godot 4.8 D3D12 Forward+ and the standard Low or Medium game quality setting. Godot only supports selecting an adapter by index on Forward+ or Mobile, so these are adapter-targeted diagnostics; the packaged project renderer is Compatibility. Trainer telemetry in all runs was simulated. No physical trainer, ANT+/BLE device, EOS multiplayer session or companion client was connected.

## Alpha.104 comparison

The Alpha.104 Dunedin One-way physical test recorded 16.0 s to visual route construction, 27.8 s from ride-start to the first debug snapshot, and a 27.4 s maximum wall-frame duration. Alpha.104 started FIT recording before visual route construction completed.

On the pinned Godot 4.8 headless harness, the first Pine Hill debug snapshot arrived 0.53 s after the first playable frame. The loading-frame maximum across the headless route matrix was 0.87 s. These figures use different routes, renderers and runtime conditions, so they do not establish a like-for-like startup speedup. Dunedin One-way reached its first playable frame in 34.7 s in the headless run, so total route startup remains a bottleneck.

## Headless route matrix

| Scenario | Route-ready time | Peak process working set | Worst loading frame | First snapshot after playable |
| --- | ---: | ---: | ---: | ---: |
| Pine Hill cold start | 18.39 s | 998 MiB | 371 ms | 528 ms |
| Pine Hill warm restart | 17.42 s | 1,081 MiB | 265 ms | Not sampled |
| Dunedin One-way: Oval to Gardens Loop | 34.65 s | 1,230 MiB | 241 ms | Not sampled |
| Otago Central Rail Trail: Clyde–Alexandra | 59.22 s | 1,241 MiB | 870 ms | Not sampled |

The startup cost is concentrated in shared route scenery: 13.1 s on Pine Hill, 25.5 s on Dunedin One-way and 53.8 s on the gravel route. Data parsing and profile setup each took under 0.01 s on Pine Hill. Selection-time preloading was not added because the measured bottleneck is scene construction, and moving that work earlier would add memory use without a demonstrated reduction in total work. The UI stays in its staged loading state during construction, but gravel remains a long load.

## Adapter-targeted Pine Hill runs

| GPU and quality | Route-ready | Click to first playable | Peak process working set | Worst loading frame | First debug snapshot after playable | Result |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Quadro P620, Medium | 28.95 s | 28.95 s | 1,340 MiB | 925 ms, placing trees and ground cover | 828 ms | 21 assertions passed |
| UHD 630, Medium | 30.75 s | 30.75 s | 1,958 MiB | 1,575 ms, shared route scenery | 3,545 ms | 21 assertions passed |

In these matched Medium Forward+ runs, UHD 630 reached the first playable frame 1.8 s later than the P620, used 618 MiB more working set and had a 650 ms higher worst loading-frame duration. Its first snapshot followed the playable frame by 3.5 s, compared with 0.8 s on P620. Both runs passed the 5 s snapshot assertion. These adapter-targeted runs are diagnostics on real GPUs; the trainer was simulated and neither run used the packaged Compatibility renderer.

## Functional regression results

- `PineHillRideScreenReviewTest.tscn`: 53 production assertions passed. Pine Hill completed three closed laps; the HUD advanced through lap transitions; normal ride exit finalized FIT with 215 samples over 3,974.5 m. Failure recovery, duplicate Start Ride handling, warm restart, trainer telemetry, AI riders, pacers, companion rider snapshot, and Dunedin/gravel route switching also passed.
- `RouteCatalogueRideScreenReviewTest.tscn`: 74 assertions passed with developer mode disabled, including the default Pine Hill selector entry, route preview and elevation profile.
- `DeviceConnectionAutomationReviewTest.tscn`: passed with a simulated Windows trainer, heart-rate monitor and steering sensor. The connected-device handoff into FIT replay passed after the expected Dunedin route load, and the prior trainer client was released.
- `IndoorCycling.VisualRoute.Tests`, the Alpha/Stable route-package verifier and release-channel policy checks passed. Alpha package verification found eight route packages, including Pine Hill's embedded runtime assets; Stable retains its seven-route allowlist.
