# Alpha.106 sustained ride performance

## Scope

This work starts at `v0.1.0-alpha.105` (`4b9ae1001e6287cbc4367fbfc80e2e788833d680`). It targets the warmed, continuous RideScreen path and keeps route geometry, rider appearance, renderer defaults, and trainer physics unchanged.

Two measured hot paths were changed:

- Ambient car following now forms a conservative swept-path bound before running the existing exact overlap checks. Invalid bounds and obstacle groups beyond the 256-entry stack filter continue through the exact path. A test-only reference implementation compares the old and filtered calculations.
- Route point interpolation caches a stable distance-sorted index in a weak table keyed by the route point collection. Gradient sampling uses binary bounds and avoids constructing a full `RoutePoint`. Segment fallback lookup uses a direct loop to avoid a per-query LINQ closure. The weak table keeps the cache out of `RouteDefinition` record equality.

No scenery, culling, LOD, geometry, renderer, or trainer-protocol work was added.

## Owner-provided Alpha.104 R7 evidence

The local owner-provided R7 350 Compatibility diagnostic archive was reviewed without copying the raw archive into the repository. The Dunedin One-way ride measured 3.638 km over 10:48. Its route construction took 16.0 s; the first debug snapshot appeared 27.8 s after the ride-start event. Warm-ride wall-frame p50/p95 were 52.375/65.125 ms, and the maximum wall frame was 27.446 s. Peak working set was 1,522,671,616 bytes (1.418 GiB).

The screen reported 11 AI riders while the sustained diagnostic counter reported 8. Treat the R7 rider count as inconsistent; do not compare it as a matched 11-AI sample. This is historical evidence only. No R7 hardware run was available for Alpha.106.

## Extended matched P620 RideScreen runs

The before/after runs used the same review harness and controls: Godot 4.8, Quadro P620, Compatibility/OpenGL 3, Medium, 1920×1080, VSync enabled, Dunedin One-way: Oval to Gardens Loop, rear three-quarter camera, 1200 m start, 0.5 W/kg test input, and a 1,000 m measured ride segment. Each run lasted about 5:41. Start distances differed by less than 0.61 m. The frame recorder reports 0.25 ms histogram bins; renderer CPU/GPU are sampled every 250 ms and process counters every second.

Times are milliseconds. “AI 11” is player plus 11 AI riders; “AI 0” is player only. Allocated bytes are the mean per-second managed allocation sample. Working set is process working set.

### Player plus 11 AI riders

| Metric | Alpha.105 | Alpha.106 |
| --- | ---: | ---: |
| Ride window / frames / measured AI count | 340.885 s / 16,003 / 11 | 340.753 s / 20,435 / 11 |
| Wall p50 / p95 / p99 / max | 21.125 / 23.625 / 25.375 / 86.965 | 16.625 / 17.125 / 17.125 / 62.381 |
| Frames >17 ms / ≥33.33 ms / ≥50 ms / ≥100 ms | 16,002 / 1 / 1 / 0 | 1,292 / 1 / 1 / 0 |
| Ambient build p95 / update p95 | 6.625 / 9.625 | 0.375 / 3.625 |
| Renderer CPU p95 / GPU p95 | 3.375 / 12.375 | 3.125 / 13.625 |
| Managed allocation mean / second | 6,664,936 B | 316,384 B |
| Gen0 collections / second | 1.0627 | 0.05065 |
| Mean / peak working set | 1,196,045,813 / 1,229,668,352 B | 1,198,736,057 / 1,209,995,264 B |

For this longer window, wall p50/p95/p99/max improved by 21.3%/27.5%/32.5%/28.3%. Allocation and Gen0 rates fell by about 95%. Peak working set fell by 19,673,088 bytes (18.8 MiB); mean working set was effectively unchanged and was about 2.6 MiB higher on the candidate.

The candidate is near 60 fps at the median, but p95 is 17.125 ms (about 58 fps), just over a strict 16.67 ms 60 fps frame budget. Renderer GPU p95 rose from 12.375 to 13.625 ms in the longer capture, even as wall pacing and managed allocation improved. GPU work is now closer to the limiting frame budget and remains a bottleneck to investigate with more controlled GPU profiling.

### Player only

| Metric | Alpha.105 | Alpha.106 |
| --- | ---: | ---: |
| Ride window / frames / measured AI count | 340.753 s / 20,435 / 0 | 340.736 s / 20,434 / 0 |
| Wall p50 / p95 / p99 / max | 16.625 / 17.125 / 17.125 / 63.280 | 16.625 / 17.125 / 17.125 / 53.474 |
| Frames >17 ms / ≥33.33 ms / ≥50 ms / ≥100 ms | 1,017 / 2 / 1 / 0 | 1,144 / 1 / 1 / 0 |
| Ambient build p95 / update p95 | 0.875 / 6.625 | 0.125 / 3.125 |
| Renderer CPU p95 / GPU p95 | 1.875 / 9.375 | 1.875 / 8.625 |
| Managed allocation mean / second | 829,963 B | 200,236 B |
| Gen0 collections / second | 0.1325 | 0.0321 |
| Peak working set | 1,173,307,392 B | 1,181,151,232 B |

AI-0 wall p50/p95/p99 were unchanged; the maximum was lower by 9.806 ms. Ambient costs and managed allocation fell, while peak working set rose by about 7.5 MiB. The single 0.25 ms p95 histogram-bin resolution does not support an AI-0 wall-pacing regression claim.

### Shared long-frame event and short-run correction

All four long captures had a ≥50 ms frame near 95.2–95.3 s and 1,737 m on this route. The AI-11 maxima were 86.965 ms on Alpha.105 and 62.381 ms on Alpha.106; AI-0 maxima were 63.280 and 53.474 ms. Similar timing and route position with and without AI suggests this stall was not removed by the ambient hot-path change. Its cause is not identified. There were no `RideSessionProcessWallMs` samples, so the captured data cannot attribute that stall to a particular worker or main-thread subsystem.

The earlier 220-frame (~3.7 s) comparison was exploratory and overstated the long-run AI-11 p95 gain: its 38% estimate is superseded by 27.5% in the ~5:41 runs. The short-run candidate ambient-build p95 is **0.38 ms**. A previous evidence table said 2.88 ms; the exact-source production scenery logs show p95 0.38 ms, matching the narrative and long-run 0.375 ms. Short captures are not used for the primary performance conclusion.

## Route loading and packaged ride validation

The local Alpha.106 Windows package was exercised from its normal exported main scene with Godot Compatibility/OpenGL 3 on the Quadro P620. It used an isolated fresh user-data root, developer mode disabled, and a simulated trainer. The package review hook invoked the same normal home, route selector, and Start Ride UI actions; it did not override the exported scene. Live simulated trainer telemetry continued during route loading.

The normal route selector showed Pine Hill and the other packaged routes. The packaged review passed 66 production assertions covering the Pine Hill catalogue metadata and preview, loading-stage telemetry, first playable frame, duplicate Start Ride protection, route-load failure recovery, cancellation and retry, timer/FIT start ordering, and route switching.

| Packaged route action | Click to playable | Peak working set | Worst loading frame | Worst stage |
| --- | ---: | ---: | ---: | --- |
| First Pine Hill load | 16.488 s | 826.3 MiB | 462.6 ms | Applying shared route scenery |
| Warm Pine Hill restart | 14.659 s | 1,048.0 MiB | 268.1 ms | Applying shared route scenery |
| Switch to Dunedin One-way | 33.318 s | 1,265.2 MiB | 245.0 ms | Building route landmarks and buildings |
| Switch to Otago Central Rail Trail gravel | 111.093 s | 1,301.5 MiB | 662.7 ms | Building route vegetation |

The first Pine Hill ride started its timer and FIT only after the first playable frame. With simulated trainer control it completed three laps (about 3.974 km); normal ride-end finalized a FIT file containing 216 samples and about 3.978 km. The trainer stayed connected through loading and route switches. The invalid test route failed back to selection without starting timer/FIT, then cancel/retry succeeded. Route-switch exits also finalized their FIT files.

These are candidate package cold/warm observations, not Alpha.105-versus-Alpha.106 loading comparisons. Loading is much faster than the historical 27.8 s wait to first debug snapshot on the Alpha.104 R7 ride only as a different route, machine, and instrumentation path; this is not a controlled before/after comparison. The packaged results still show substantial per-frame stalls and high working-set growth, especially on the gravel route. Loading responsiveness is improved as a lifecycle and telemetry experience, but the 245–663 ms worst loading frames and 111 s gravel load remain unsolved performance bottlenecks.

The sustained harness also recorded route-load stages separately from the ride window. Alpha.105/Alpha.106 AI-0 route-load values were 47.683/47.495 s; AI-11 values were 33.794/50.824 s. These one-off startup captures varied materially and are not treated as a matched improvement or regression. The continuous frame window begins after loading and settling, so the long-run ride tables do not include loading stalls.

## Contrasting route and package catalogue

The Alpha.106 candidate completed a P620 Compatibility run on Otago Central Rail Trail: Clyde–Alexandra, Gravel, 16.1 km. Its measured warmed window had 304 frames, wall p50/p95/max of 16.62/17.12/17.20 ms, 0 ms ambient build/update, and a 962,502,656 byte working-set peak. This candidate-only route smoke does not compare Alpha.105 and Alpha.106 performance on gravel.

The Windows Alpha.106 archive was built locally as `0.1.0-alpha.106`. Archive verification passed for the executable, managed runtime, all eight Alpha route packages, extracted-app isolation, and packaged XC asset smokes. Its ZIP SHA-256 is `5305c5e3ce91e908811dd6e96577b77d2cee7c47bfe70e2b1d51f0bb22caf1c0`. The argument-free executable showed the normal home and route selector with developer mode off, Pine Hill as a normal Road loop (1.3 km, 27 m ascent), and Otago Central Rail Trail as Gravel. This validation did not use a Velopack installation and is not updater-feed evidence.

## Validation and limits

- Release and Debug Godot game builds succeeded. The build reports 281 warnings, including existing EOS SDK and application warnings; no errors.
- The Release physics/utility console suite passed all 93 checks, including gradient/duplicate-point interpolation, zero-allocation warmed gradient sampling, record-equality stability, and route clone handling.
- `AmbientTrafficFollowingReviewTest.tscn` passed its exact-reference comparison across 300 deterministic layouts and a 300-obstacle overflow group, plus the existing following, overtake, pedestrian, crossing, and player-physics invariance scenarios.
- The exported Alpha.106 Windows package ran on a Quadro P620 Compatibility/OpenGL 3 path with developer mode disabled and isolated user data. This was a simulated-trainer UI/ride test, not a physical trainer test.
- No real trainer, live multiplayer session, or post-change R7 ride was available. Issue #201 remains open; this work does not claim a trainer disconnect fix.
- The UHD 630 could not be forced for a Compatibility comparison through the existing harness (`--gpu-index` is unsupported by Godot Compatibility on this setup). No UHD 630 result is claimed.
- Raw owner R7 diagnostics and raw local P620 logs remain outside the repository. This file contains aggregate measurements only.
