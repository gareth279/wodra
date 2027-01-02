# Alpha.107 terrain continuity evidence

## Finding

The Alpha.101 private ride markers are at 10,519.627 m and 10,620.263 m. The matching Alpha.106 packaged Compatibility captures show continuous local road terrain and visible regional backdrop at both markers; the candidate renders the same local segment. This pass did **not** reproduce a literal ground hole at those two sampled points, so it does not claim that the field defect itself is fixed.

A separate, reproducible continuity defect was present in the shared backdrop policy. Alpha.106 showed the regional terrain only while route chainage was within a 500 m pilot section plus a short margin. Its authored far DEM radius was 30 km, but the world hid that terrain as the rider moved away from the pilot section. The Alpha.106 rendered view at 10.80 km has only the flat procedural horizon; the candidate view at the same chainage shows the matching regional DEM hills. The candidate also keeps the authored far tier visible at the route start and at 4.07 km, which is about 6.0 km from the pilot section.

`EnvironmentBackdropLayer` now measures XZ distance from the rider's route position to the nearest segment of the authored pilot section. It keeps the mid tier inside its authored 3,060 m coverage (radius plus half the transition overlap) and the far tier inside its 30,000 m coverage. Existing DEM masks and meshes remain authoritative; no route geometry, elevation, generated DEM or scenery asset changed. The per-frame lookup uses the pilot section's sampled route segments only.

## Packaged Windows graphics and lifecycle checks

The applications were Windows x64 exports made with the repository `publish.ps1` pipeline from the released Alpha.106 source commit `d65722745ec4946aa0b138db952fcddb2512088f` and the Alpha.107 candidate source. The Alpha.106 baseline export included only local review harness instrumentation; production source was unchanged. Every run used a fresh isolated profile, normal Home → Ride a route → route selection → Start Ride entry, developer mode off, and Wodra's simulated trainer. No physical trainer was connected. P620 Compatibility runs used Medium quality, 1152×648, OpenGL 3.3 Compatibility, Quadro P620 driver 582.67. The UHD runs used Low quality, the same window size, Vulkan 1.3 Forward Mobile, GPU index 1 (Intel UHD Graphics 630 driver 31.0.101.2141), following the existing graphics harness because Compatibility cannot select the UHD adapter on this machine.

The actual packaged route review passed its first-playable visible HUD check (speed, power, cadence, distance, elapsed, Pause and Menu), live value updates, simulated trainer telemetry during construction, timer/FIT start after playability, failure recovery, cancellation, duplicate-start suppression, manual hide/show, and pause/resume. The final local Alpha.107 package passed 57 Rail Trail assertions and captured the route scene at 15 chainages from 0 to 16.14 km, including the two reported markers. The route package smoke check verified all eight Alpha routes. The local review ZIP SHA-256 is `3cfa04ea3be6cf6ff5365ba3c6f15edaf9c8dcd667ac810b31890fe9c5f080bd`; this was not published.

The full packaged Pine Hill review passed 73 production assertions, completed three laps, finalized FIT on ride exit, and then switched through the Rail Trail and gravel route while preserving trainer connectivity. The local headless Rail Trail regression passed 56 assertions at the same 15 chainages, including nonzero authored far coverage and tier visibility at both reported markers. Windows validation now runs this terrain review after the normal production HUD review.

The local Release package pipeline completed its build and all eight Alpha route/asset smokes. All 11 existing Release .NET regression suites passed, followed by the offline route-quality audit (nine routes, 2,092 findings, zero unresolved). The focused terrain review also passed after a Debug game build.

| Packaged run | Click to first playable | Peak process working set | Worst loading frame | Worst stage |
| --- | ---: | ---: | ---: | --- |
| Alpha.106 source baseline, Rail Trail, cold | 28.898 s | 939.5 MiB | 1,108.2 ms | Building route vegetation |
| Alpha.107 first candidate, Rail Trail, cold | 28.306 s | 930.7 MiB | 905.2 ms | Building route vegetation |
| Alpha.107 final package, Rail Trail, cold | 29.870 s | 938.8 MiB | 1,121.8 ms | Building route vegetation |
| Alpha.106 source baseline, Dunedin One-way, 11 AI, cold | 17.832 s | 1,136.6 MiB | 469.1 ms | Placing trees and ground cover |
| Alpha.107 candidate, Dunedin One-way, 11 AI, cold | 17.895 s | 1,137.0 MiB | 443.6 ms | Placing trees and ground cover |
| Alpha.106, Dunedin One-way, 11 AI, UHD 630 Low, cold | 17.984 s | 2,098.6 MiB | 770.1 ms | Adding AI riders |
| Alpha.107, Dunedin One-way, 11 AI, UHD 630 Low, cold | 17.921 s | 2,099.5 MiB | 571.5 ms | Placing trees and ground cover |

These are individual cold runs, so the startup spread (including two candidate runs at 28.306 and 29.870 s) is larger than the difference from the single 28.898 s baseline. The route construction path and worst-stage label are unchanged; these samples do not show a repeatable material startup regression and do not establish a warm-start distribution.

The matched P620 Dunedin One-way frame sample used 686 actual Compatibility frames over about five seconds in each build, with 11 AI riders and the same default view and profile settings:

| Frame window | p50 | p95 | p99 | max | ≥16.67 ms | ≥33.3 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Alpha.106 | 7.109 ms | 9.285 ms | 10.609 ms | 33.330 ms | 1 | 1 |
| Alpha.107 | 7.122 ms | 9.040 ms | 10.271 ms | 33.170 ms | 1 | 0 |

The maximum primitive count was 1.69M before and 1.74M after; maximum draw calls were 963 in both, and peak reported video memory was 382.3 MiB in both. This short start-of-ride window meets the P620 16.67 ms p95 target; it is not a full-route sustained ride result. The Rail Trail itself has no AI traffic, so it is used for landscape coverage and startup checks rather than the 11-AI comparison.

The matched UHD 630 Low Dunedin One-way sample used the actual Mobile/Vulkan device path and 11 AI riders. Both windows were about five seconds:

| Frame window | frames | p50 | p95 | p99 | max | ≥16.67 ms | ≥33.3 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Alpha.106 | 349 | 13.776 ms | 18.290 ms | 19.067 ms | 20.327 ms | 44 | 0 |
| Alpha.107 | 352 | 13.677 ms | 18.352 ms | 19.709 ms | 21.691 ms | 32 | 0 |

Both runs meet the 33.3 ms p95 budget for 30 FPS on the UHD 630 Low profile. Alpha.107 p95 was 0.062 ms higher, with no 33.3 ms frames; this is within the short-window variation. Peak reported video memory was 481.3 MiB before and 481.4 MiB after; process working set was about 2.10 GiB in both. This remains a short start-of-ride sample, not sustained route traversal.

The packaged Alpha.107 first-playable screenshots show actual rendered windows and HUDs. Captured route-scene images are from the actual packaged Compatibility app and shared world, using the review's aligned rider-height route camera. Screenshots and CSVs below are generated review evidence, not the private Alpha.101 field photos or raw diagnostics.

## Evidence files

- [Before 10.62 km](alpha107-terrain-continuity/before-10.62km.png) and [after 10.62 km](alpha107-terrain-continuity/after-10.62km.png), where the reported local segment rendered continuously in both builds.
- [Before 10.80 km](alpha107-terrain-continuity/before-10.80km.png) and [after 10.80 km](alpha107-terrain-continuity/after-10.80km.png), showing the removed chainage cutoff.
- [Candidate 4.07 km far-tier view](alpha107-terrain-continuity/after-4.07km-far-tier.png).
- [Candidate visible HUD at first playability](alpha107-terrain-continuity/alpha107-first-playable-dunedin-hud.png) and [Rail Trail first-playable HUD](alpha107-terrain-continuity/alpha107-first-playable-rail-hud.png).
- [UHD 630 Low first-playable HUD](alpha107-terrain-continuity/alpha107-first-playable-uhd630-hud.png).
- [Packaged Pine Hill three-lap ride](alpha107-terrain-continuity/alpha107-pine-three-laps-complete.png) and its [generated ride telemetry](alpha107-terrain-continuity/alpha107-pine-ride-summary.csv).
- [Candidate route coverage observations](alpha107-terrain-continuity/alpha107-rail-checkpoints.json).
- [Alpha.106 11-AI frame window](alpha107-terrain-continuity/alpha106-dunedin-ai11-render-window.csv) and [Alpha.107 11-AI frame window](alpha107-terrain-continuity/alpha107-dunedin-ai11-render-window.csv).
- [Alpha.106 UHD 630 Low frame window](alpha107-terrain-continuity/alpha106-uhd630-mobile-ai11-render-window.csv) and [Alpha.107 UHD 630 Low frame window](alpha107-terrain-continuity/alpha107-uhd630-mobile-ai11-render-window.csv).
- [Candidate Rail Trail frame window](alpha107-terrain-continuity/alpha107-rail-render-window.csv).

## Limits

No physical trainer, real R7 performance comparison, or live multiplayer session was used. The private Alpha.101 archive and marker remain local and are not part of this evidence. Lighting, default visual quality, rider models, route geometry and trainer protocols were not changed.
