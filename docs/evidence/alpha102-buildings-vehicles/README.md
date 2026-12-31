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

An initial uncapped P620 run did not reach the harness warm-up speed guard and is excluded from the comparison. The dedicated camera scene has since completed: its 24 view/debug images and HUD exclusion check passed, followed by the steady-follow PASS documented below. The process emitted Godot renderer RID/ObjectDB leak warnings during shutdown after the assertions had passed; those warnings remain a test-harness limitation.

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

## Final evidence and validation pass — 31 December 2026

### Mapped street furniture in production RideScreen

The new pair below is a matched HUD-free capture from the actual production RideScreen on `dunedin-one-way-oval-gardens`, using the mapped traffic signal near 496 m. Both runs used Godot 4.8, Quadro P620, OpenGL Compatibility/OpenGL 3, Medium, 1920 × 1080, Side camera, VSync on, one rider, and the same capture request (496.040 m). The recorded positions were 496.187 m on Alpha.101 and 496.113 m on the candidate; both camera-clearance records were clear.

| Alpha.101 | Alpha.102 candidate |
|---|---|
| ![Alpha.101 mapped signal at 496 m](signal-alpha101-496m.png) | ![Alpha.102 mapped signal at 496 m](signal-alpha102-496m.png) |

### Ambient car mesh close-up

The RideScreen ambient-traffic run exercised the candidate car and passed its collision interaction, but the controlled traffic car did not appear in the saved riding-camera frames. The two images below therefore use a temporary native Godot asset-review scene which instantiates the exact production `AmbientCarVisual` node. Baseline and candidate used the same seed (101), camera, neutral platform and lighting, Godot 4.8, OpenGL Compatibility/OpenGL 3, P620, and 1920 × 1080. The generated mesh changed from 164 to 484 approximate triangles. These images compare the mesh silhouette and detail; they do not claim an in-world traffic composition or prove the car was visible during a ride.

| Alpha.101 production mesh | Alpha.102 production mesh |
|---|---|
| ![Alpha.101 AmbientCarVisual asset review](car-alpha101-asset-review.png) | ![Alpha.102 AmbientCarVisual asset review](car-alpha102-asset-review.png) |

No suburban or rural close-up was added. The available building and street-furniture inputs used for this pilot cover the mapped Dunedin city corridor; the Central Otago Rail Trail has no corresponding structure/furniture sidecar. No geography was fabricated to create an additional example. The bus-stop capture request also did not produce a clear sign close-up, so it is not presented as visual proof.

### Solo P620 Medium 1080p comparison

This adds a matched one-rider 100 m production RideScreen run at 1920 × 1080 to the previously reported 720p solo and 12-rider runs. Both builds used Godot 4.8, OpenGL Compatibility/OpenGL 3, P620 Medium, VSync, the same Dunedin One Way/Oval Gardens route and RearThreeQuarter camera, and the same 1.3 W/kg test input. Each row is one run; the process working-set difference is therefore indicative, not a repeated-run estimate.

| Metric | Alpha.101 | Candidate | Change |
|---|---:|---:|---:|
| Median FPS | 82.5 | 84.0 | +1.5 |
| Frame time p50 / p95 / p99 | 12.12 / 14.29 / 15.72 ms | 11.90 / 13.89 / 15.69 ms | −0.22 / −0.40 / −0.03 ms |
| Render CPU p95 | 2.85 ms | 2.65 ms | −0.20 ms |
| Render GPU p95 | 8.76 ms | 9.10 ms | +0.34 ms |
| Draw calls p95 | 465 | 446 | −19 |
| Video memory p95 | 307.1 MiB | 326.9 MiB | +19.8 MiB |
| Process working set p95 | 978.9 MiB | 1129.5 MiB | +150.6 MiB |
| Frames ≥ 33.33 ms | 0 / 1339 | 0 / 1382 | — |

This matched solo run cleared the 60 FPS target. The earlier 12-rider harness stayed around 45–46 FPS on both Alpha.101 and the candidate; that is a baseline load condition and should not be interpreted as a solo-ride regression.

### Camera review

The actual RideScreen camera review rendered 24 images at 1500 × 900 and 1920 × 1080 across all six presets, with debug overlay on and off. HUD exclusion passed. The final steady-follow gate passed after 180 frames: rider distance range 0.151 m, maximum camera step 0.214 m, and persistent safe rectangle `(0, 0), (0.70478505, 0.8765432)`. Godot then printed renderer RID, texture and ObjectDB leak warnings on process shutdown. The gate completed successfully, but the teardown warnings are retained here as an unresolved harness limitation.

The candidate car RideScreen interaction and the mapped signal clearance checks passed. The production run did not yield a visible car close-up, and there is no additional suburb/rural mapped structure example in this pilot. The city facades remain conspicuously bright and the terrain broad and plain in places; this evidence pass did not make further art changes. PR #198 remains a draft pending the owner’s visual decision.

### Normal road and MTB rider selection

The road and MTB appearances now follow the production route discipline when no diagnostic override is set. The focused native RideScreen verification, captures, and ordinary-user selection table are in [rider-defaults](rider-defaults/README.md). The normal route picker and Start Ride path select the enhanced MTB model for MountainBike routes and the enhanced road model for the remaining disciplines.
