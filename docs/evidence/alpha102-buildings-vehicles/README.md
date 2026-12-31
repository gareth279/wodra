# Alpha.102 buildings, vehicles and street furniture pilot

**Status:** Draft pilot for visual review. No merge or release. Baseline: Alpha.101 `5287a491c08c6497386b3651a9441ff7d0490953`.

## Executive summary

The shared building treatment adds readable storey lines, a grounded plinth, larger framed windows and restrained facade piers to mapped buildings. City materials use a quieter blue-grey, warm stone, brown and sage palette. Ambient cars now use one shared 484-triangle ArrayMesh with five material surfaces. Lamps, bus-stop signs and benches have more recognizable silhouettes; bench parts are combined into two shared meshes. No third-party assets were added; all new geometry uses original procedural meshes and Godot primitives.

The result is a visible, modest improvement over the flat Alpha.101 building blocks, but it is not a full environmental art pass. The captured city still has over-bright facades and broad, plain terrain. The car mesh was exercised in production RideScreen traffic, but the matched screenshots do not show a close car view. Owner visual acceptance is still needed.

## Matched production captures

These are HUD-free 1920 × 1080 images from the production RideScreen, captured on the Quadro P620 with Godot 4.8, OpenGL Compatibility/OpenGL 3, Medium quality, RearThreeQuarter camera, VSync on. The three route chainages are identical for Alpha.101 and Alpha.102.

| Rolling Loop chainage | Alpha.101 | Alpha.102 candidate |
|---|---|---|
| 480.106 m | ![Alpha.101 at 480 m](rolling-480m-alpha101.png) | ![Alpha.102 at 480 m](rolling-480m-alpha102.png) |
| 550.746 m | ![Alpha.101 at 551 m](rolling-551m-alpha101.png) | ![Alpha.102 at 551 m](rolling-551m-alpha102.png) |
| 573.300 m | ![Alpha.101 at 573 m](rolling-573m-alpha101.png) | ![Alpha.102 at 573 m](rolling-573m-alpha102.png) |

The runner also captured rider-camera frames with HUD and vegetation-detail images locally; the table keeps the directly matched full-resolution scenery frames together. The full source captures remain in the ignored local `artifacts/alpha102-final` and `artifacts/alpha102-baseline` folders.

## Architecture and geography

- Styling remains shared and category-driven. It does not branch on route names.
- Buildings keep their OSM footprints and heights. Added detail stays attached to the sampled footprint and the building camera-occlusion mesh is validated by the geometry tests.
- Existing corridor filtering, street-furniture placement and traffic eligibility remain in place. Rideable route geometry and elevation, road surfaces, and rider/traffic collision geometry were not changed. Building camera-obstruction bodies use the updated facade mesh and remain camera-clearance only. Ride physics, trainer policy, and traffic decisions were not changed.
- Existing mapped Dunedin buildings and street-furniture sidecars provide the city content. Central Otago Rail Trail has no building or street-furniture sidecar, so this pilot adds no structures there. Its open setting is preserved.
- No new external asset licensing obligations were introduced.

## Performance comparison

All rows are 100 m continuous production RideScreen traversals with matched baseline/candidate settings, VSync enabled, and the same route, camera and rider count. CPU/GPU are Godot render CPU/GPU p95 frame-time measurements. The 12-rider profile is a deliberately busier graphics harness load; the one-rider row reflects a normal solo ride.

| Hardware / setting | Alpha.101 median FPS; frame p50/p95/p99 (ms) | Candidate median FPS; frame p50/p95/p99 (ms) | Render CPU/GPU p95 (ms), baseline → candidate | p95 draw calls | Video memory p95 | System working set p95 |
|---|---:|---:|---:|---:|---:|---:|
| Quadro P620, Medium, 1920×1080, 12 riders | 45.0; 22.22 / 22.92 / 23.47 | 46.2; 21.67 / 23.33 / 24.29 | 2.97 / 13.38 → 3.01 / 13.89 | 966 → 956 | 345.8 → 365.2 MiB | 1080.4 → 1136.3 MiB |
| Quadro P620, Medium, 1280×720, 12 riders | 45.0; 22.22 / 22.92 / 23.98 | 46.2; 21.67 / 22.73 / 23.14 | 3.03 / 9.90 → 2.98 / 10.31 | 966 → 956 | 337.0 → 356.4 MiB | 1076.7 → 1127.8 MiB |
| Quadro P620, Medium, 1280×720, 1 rider | 96.0; 10.42 / 10.61 / 10.77 | 100.0; 10.00 / 10.61 / 11.67 | 1.87 / 5.82 → 1.90 / 6.19 | 400 → 404 | 297.8 → 317.4 MiB | 974.8 → 1011.1 MiB |
| Intel UHD 630, Low, 1920×1080, 12 riders | 38.8; 25.76 / 27.08 / 28.09 | 40.0; 25.00 / 25.76 / 27.20 | 1.03 / 20.47 → 1.05 / 20.66 | 403 → 381 | 467.0 → 486.8 MiB | 2025.5 → 2045.0 MiB |

The P620 solo ride exceeds 60 FPS at 720p. The 12-rider harness does not: it stayed near 45–46 FPS at both tested resolutions on both revisions. The candidate’s p95 frame time is similar, with a small improvement at 720p and a 0.41 ms increase at 1080p; the measured p95 GPU time rose by 0.41–0.51 ms in those P620 stress runs. The candidate used about 19–20 MiB more render video memory. The UHD 630 Low 1080p run stayed above the 30 FPS objective throughout the measured 100 m and recorded no frames at or above 33.33 ms. No measured traversal reached a 33.33 ms frame. Single-run scene setup and route-load metadata was: P620 1080p 2.24→2.29 s / 65.3→60.9 ms; P620 720p 2.24→2.27 s / 63.1→60.8 ms; UHD 630 1080p 5.14→4.04 s / 132.0→63.7 ms. Those load values are warm-cache single runs and are context only. These results cover Dunedin One Way/Oval Gardens; they do not represent every route or camera.

An initial uncapped P620 run did not reach the harness warm-up speed guard and is excluded from the comparison. A separate dedicated camera screenshot scene produced its 24 view/debug images and passed the HUD exclusion check, but did not reach its final steady-follow PASS before it was stopped after several minutes; that scene result is not counted as a pass.

## Validation

- Debug and Release solution builds: pass (Debug 8 warnings, Release 7 warnings; no errors).
- All 11 regression projects in `windows-validation.yml`: pass.
- Godot `RouteWorldSmokeTest.tscn`: pass. Four Dunedin route meshes built; all eight routes with vegetation sidecars passed deterministic generation and corridor checks. Rolling Loop issue #80 chainages 0–600 m passed camera-clearance checks, and lateral steering camera framing passed.
- `PublisherRoutePackages.Tests.ps1`: pass. Standard and opt-in route-package archives verified, covering 7 and 8 routes respectively.
- Production RideScreen traversals: pass on P620 Medium (1080p and 720p, 12 riders and solo) and Intel UHD 630 Low (1080p, 12 riders). Captures were outside timed traversal intervals.
- Dedicated 24-image camera scene: incomplete as described above. No full candidate release package was built; this is a source pilot, not a release candidate.
- Physical trainer validation: not performed; this is a visual change.

## Review and readiness

This is a reviewable, narrowly scoped pilot, not a release-ready result. Please review the matched city screenshots and the reported 12-rider P620 performance miss. The shared style can be carried forward only after owner visual acceptance; no wider route rollout is part of this branch.
