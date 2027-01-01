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

## Matched P620 RideScreen runs

The saved baseline and final candidate used the same review harness and controls: Godot 4.8, Quadro P620, Compatibility/OpenGL 3, Medium, 1920×1080, VSync enabled, Dunedin One-way: Oval to Gardens Loop, rear three-quarter camera, 1200 m start, 0.5 W/kg test input, and a 20 m measured traversal after the harness settling period. `VisibleRiders=1` means the player only; `VisibleRiders=12` means the player plus 11 AI riders. The final runs each sampled 220 frames. Intermediate broadphase-only data sampled 210 AI-11 frames.

Times below are milliseconds. Managed allocation is the harness's mean bytes per one-second sample; working-set peak is the largest sample in that ride window.

| Dunedin mode | Candidate | Wall p50 / p95 / max | Ambient build p95 | Ambient update p95 | Renderer CPU / GPU p95 | Managed bytes / s | Gen0 / s | Peak working set |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| AI 0 | Alpha.105 baseline | 16.62 / 16.88 / 31.57 | 0.88 | 9.12 | 2.38 / 4.62 | 825,554 | 0.14 | 1,174,609,920 B |
| AI 0 | Alpha.106 final | 16.62 / 17.12 / 17.17 | 0.10 | 2.88 | 1.62 / 3.88 | 199,670 | 0.03 | 1,161,863,168 B |
| AI 11 | Alpha.105 baseline | 23.12 / 27.62 / 31.54 | 8.38 | 11.38 | 3.88 / 9.12 | 6,625,281 | 1.05 | 1,333,882,880 B |
| AI 11 | Swept broadphase only | 16.88 / 20.62 / 33.33 | 8.62 | 3.88 | 3.62 / 8.62 | 6,595,918 | 1.05 | 1,295,507,456 B |
| AI 11 | Alpha.106 final | 16.62 / 17.12 / 17.23 | 2.88 | 3.12 | 2.88 / 7.88 | 319,674 | 0.05 | 1,290,395,648 B |

With 11 AI riders, the final wall p50 improved 28% and p95 improved 38% against the saved baseline. Ambient update p95 fell 73%; ambient build p95 fell 95% after the route-gradient lookup change. Managed allocations and Gen0 collections fell about 95%. No final AI-11 sample exceeded 33.33 ms; maximum was 17.23 ms. Median pacing was about 60 fps, while p95 frame time (17.12 ms) is about 58 fps. The short run met the P620 60 fps median target but does not establish long-ride stability.

The AI-0 median stayed 16.62 ms. Its p95 moved from 16.88 to 17.12 ms (one 0.25 ms histogram bin); the maximum improved from 31.57 to 17.17 ms. Ambient update p95 fell from 9.12 to 2.88 ms. Treat the small AI-0 p95 change as run-to-run variation, not a demonstrated regression or improvement.

The broadphase-only intermediate run isolated the first gain: AI-11 ambient update p95 dropped from 11.38 to 3.88 ms while ambient build remained 8.62 ms. The final route-point lookup reduced that remaining build cost to 0.38 ms p95 in the final exact-source run. These results point to reduced following and grade-sampling cost rather than scenery submission: scenery-update p95 remained 0.12 ms.

AI-11 peak working set decreased from 1.243 GiB to 1.201 GiB (about 42 MiB). Renderer GPU p95 decreased from 9.12 to 7.88 ms. The test still has roughly 7.9 ms of GPU time and 2.9 ms of renderer CPU time at p95; the wall p95 remains slightly above a strict 16.67 ms 60 fps threshold.

## Route load and contrasting route

The harness separately reported cold route-load time of 50.2 s (AI 0) and 50.8 s (AI 11) at baseline, and 47.8 s and 49.9 s in the final run. These are whole route-load stage measurements, not warmed ride-frame timings. The harness settles before recording the continuous frame window, so it does not provide a maximum wall-frame stall during route loading. The observed cold route-load values remain long and were not optimized in this milestone.

The final candidate also completed a P620 Compatibility run on Otago Central Rail Trail: Clyde–Alexandra, Gravel, 16.1 km. Its measured warmed window had 304 frames, wall p50/p95/max of 16.62/17.12/17.20 ms, 0 ms ambient build/update, and a 962,502,656 byte working-set peak. The cold route-load stage was 123.2 s. This is a candidate-only route smoke, not a matched before/after comparison.

## Packaged route catalogue

The Windows Alpha.106 archive was built locally with `publish.ps1` as `0.1.0-alpha.106`. Archive verification passed for the executable, managed runtime, and all eight Alpha route packages; extracted-app isolation and packaged XC asset smokes passed. Its local ZIP SHA-256 is `5305c5e3ce91e908811dd6e96577b77d2cee7c47bfe70e2b1d51f0bb22caf1c0`. No tag, GitHub upload, or public release was created.

The argument-free packaged executable opened the normal home screen and route selector on the P620. Developer mode was off. The selector displayed nine choices: the eight Alpha route packages plus the built-in 250 m velodrome. Pine Hill appeared as a normal Road loop (1.3 km, 27 m ascent), and the Otago Central route appeared as Gravel. Selecting Start Ride reached trainer readiness; this machine had no connected trainer, and its isolated user data had no ANT+ network key. No package ride, loading-stage telemetry, FIT recording, or physical trainer test could be completed from that screen. The local extracted executable is not a Velopack-installed app, so its update status is not installation/update-feed evidence.

## Validation and limits

- Release and Debug Godot game builds succeeded. The build reports 281 warnings, including existing EOS SDK and application warnings; no errors.
- The Release physics/utility console suite passed all 93 checks, including gradient/duplicate-point interpolation, zero-allocation warmed gradient sampling, record-equality stability, and route clone handling.
- `AmbientTrafficFollowingReviewTest.tscn` passed its exact-reference comparison across 300 deterministic layouts and a 300-obstacle overflow group, plus the existing following, overtake, pedestrian, crossing, and player-physics invariance scenarios.
- The P620 runs used the real RideScreen review harness and Compatibility renderer, not the installed Velopack application. The normal packaged home and route catalogue were checked separately; a packaged ride did not start because no trainer was connected.
- The UHD 630 could not be forced for a Compatibility comparison through the existing harness (`--gpu-index` is unsupported by Godot Compatibility on this setup). No UHD 630 result is claimed.
- No real trainer, live multiplayer session, or post-change R7 ride was available. Issue #201 remains open; this work does not claim a trainer disconnect fix.
- Raw owner R7 diagnostics and raw local P620 logs remain outside the repository. This file contains aggregate measurements only.
