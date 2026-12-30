# WODRA Alpha.101 — Combined route and rider review handoff

- **Branch:** `codex/alpha-101-vegetation`
- **Pull request:** [#197](https://github.com/gareth279/wodra/pull/197) (draft, open)
- **Alpha.100 baseline:** `ab49bd0fd2f1d28236d05d4c72cc935a4b7d22dd`
- **Review scope:** shared environmental rollout on all nine playable routes; integrated road/MTB rider visual pilot; no route geometry regeneration.

## Executive summary

The shared environmental field now runs on all eight outdoor routes. Classification uses route environment and available sidecars, with a conservative default for outdoor routes lacking specific vegetation data; procedural Velodrome is excluded. Deterministic placement, profile-based materials, instanced spatial batches, distance tiers and rideable-corridor exclusions are preserved. The closeout adjusts Medium and Low vegetation budgets to improve P620 headroom and the UHD Low path.

The combined candidate is reviewable but **not release-ready**. P620 Medium achieved a 60 FPS p95 on all nine routes at 1920×1080. Its Signal Hill Big Easy p99 was 16.97 ms, slightly over 16.67 ms, with no traversal frames at or above 33.33 ms. UHD 630 Low at 1920×1080 missed the 30 FPS p95 goal on Signal Hill (34.85 ms); a targeted 1280×720 run met it (20.83 ms p95, 22.92 ms p99). The camera review also found one integrated-candidate framing miss. That test passed on the isolated Alpha.100 control with the same camera scenario, so the candidate result remains an unresolved review blocker.

The rider/bike work is present on the branch as a process-scoped opt-in (`WODRA_VISUAL_PILOT=road` or `mtb`); the default rider remains the Alpha.100 presentation. The pilot had passed its isolated road/MTB visual, animation, steering and contact checks before this combined review. The single camera miss below prevents an unqualified rider acceptance claim. No gameplay, trainer, route geometry or collision behavior was changed in the final closeout tune.

## Environmental investigation and art direction

The recommended WODRA direction is a grounded field-guide diorama: matte, legible riding surfaces; restrained regional palettes; recognizable silhouettes; irregular clusters; layered foreground, middle distance and terrain backdrop; and gentle haze. The route remains the visual anchor. Regional identity should come from supported terrain and land-cover inputs, not route-name render branches or guessed landmarks. Reference sources and the earlier four-pass pilot analysis are listed in the previous investigation material and the pilot sheets below.

Root causes found in the existing pipeline:

- Dark terrain came from low-albedo inputs, dark broad vertex colour and Filmic tone mapping. One generic ground treatment also hid differences between forest floor and exposed dry ground.
- Bright or inconsistent foliage came from mixed imported tints, leaf backlighting and alpha blending. Leaf cards and opaque procedural plants consequently received different lighting and sorting.
- Repeated/angular silhouettes are primarily asset limitations. The runtime Quaternius crowns and original WODRA low-poly plants are inexpensive and reusable, but remain visibly stylized and repeat at route scale.
- The conspicuous tree bands follow long vegetation polygons and limited sidecar coverage. Signal Hill has two woodland polygons and 76 mapped trees. The Rail Trail sidecar has 18 cover polygons and 250 mapped trees overall, but the selected pilot area has no mapped tree points.
- Empty or generic-looking ground reflects limited OSM land-use specificity and incomplete cover. Source data does not identify native species, forest age, local geology or shelterbelts at enough resolution to justify detailed real-world placement.
- Hard trail edges remain visible where existing terrain and rideable-surface materials meet. The current palette and material blending help, but do not remove that seam at all camera distances.
- Contact shading remains constrained by the Compatibility renderer and shadow budget. No expensive screen-space effect was introduced.

`RideWorldView`, `WodraWorldStyle`, `RouteSceneryLayer`, `TerrainLayer`, `VegetationLayer`, `VegetationAreaTreeGenerator` and `VegetationTerrainSampler` retain shared responsibilities. Stable seeds, multiscale noise, land-cover masks, slope/elevation checks, cluster variation, spatial MultiMesh batches and LOD ranges drive the field. The selection policy uses route environment and sidecar/profile data, not route names. Route and camera clearances remain active.

## Environmental classification and rollout

| Route | Environment/profile used | Rollout result |
|---|---|---|
| Dunedin One Way Oval Gardens | Urban road, conservative shared field | Shared field enabled |
| Dunedin Rolling Loop | Urban road, conservative shared field | Shared field enabled |
| Dunedin Signal Hill Climbing Loop | Road, conservative shared field | Shared field enabled |
| Dunedin South Coastal Loop | Coastal road, conservative shared field | Shared field enabled |
| Otago Central Rail Trail Clyde–Alexandra | Dryland profile and available sidecars | Shared field enabled; open landscape retained |
| Pine Hill Test | Road, conservative shared field | Shared field enabled |
| Signal Hill Big Easy MTB | Woodland profile, mapped trees and cover areas | Shared field enabled; woodland clusters generated |
| WODRA XC Skills Loop | MountainBike, conservative shared field and mapped trees | Shared field enabled |
| WODRA Velodrome 250 | Indoor/procedural | Vegetation excluded |

The Dryland and Woodland profiles are data-backed profiles, not per-route shader branches. Open regions receive conservative grasses, scrub and ground variation. The implementation does not claim a specific outcrop or shelterbelt without supporting data. All recorded route-geometry JSON SHA256 values match Alpha.100; no existing route package was regenerated.

The shared Low setting keeps near-ground character while reducing medium/far density and range. Medium keeps the near canopy and fern detail and shortens the far field. Higher settings retain larger ranges and vegetation shadow detail. Batching and shared materials remain in place. The native environment field is spatially chunked, and Velodrome does not allocate vegetation.

## Assets and licensing

No new third-party dependency was introduced by the final closeout tune. Runtime inventory and attribution are in `src/IndoorCycling.Game/Assets/World/Vegetation/ASSET_LICENSES.md` and `src/IndoorCycling.Game/Assets/World/VisualStudy/ASSET_LICENSES.md`.

| Runtime assets | Source and rights | WODRA changes |
|---|---|---|
| Broadleaf and conifer tree LODs | Quaternius Stylized Nature MegaKit, CC0 1.0 Universal; author/source and model IDs recorded in the runtime inventory | Generated Near/Medium/Far mesh tiers; muted deterministic tint, bark adjustment and two-sided alpha scissor |
| Shrubs, ferns, flax, tussock, grasses, rocks, fallen timber and distant masses | Original WODRA procedural meshes and palettes | Deterministic shape, colour, orientation, scale and cluster variation |
| Ground texture sources | Poly Haven CC0 maps; authors, source links and uses recorded in the VisualStudy inventory | Used with regional palette and terrain blending |
| Terrain backdrop data | LINZ elevation data under CC BY 4.0 | Derived visual backdrop sidecars; existing rideable terrain and route points remain unchanged |

No commercial or uncertain-license dependency was added. The pilot source inventory covers modifications and generation methods; evaluated-only candidates are not runtime dependencies.

## Matched visual evidence

Each source screenshot is 1920×1080 and screenshot capture was outside performance timing. The nine-route comparison uses the same route start, resolution, camera and P620 Medium setting for Alpha.100 and this candidate. The prior pilot sheets retain six locations per 500 m section, with normal rider-camera, HUD-free scenery and vegetation-detail views across Alpha.100 and the three Alpha.101 passes.

- [Nine-route Alpha.100 versus combined Alpha.101, P620 Medium](nine-route-alpha100-vs-combined-alpha101-p620-medium.jpg)
- [Pilot Low versus Medium rider-camera comparison](pilot-low-vs-medium-final-rider-camera.jpg) — Low uses Intel UHD 630 Mobile/Vulkan and Medium uses Quadro P620 Compatibility/OpenGL3, so this is a settings and hardware comparison, not a same-GPU A/B.
- [Signal Hill four-pass rider-camera comparison](signal-hill-four-pass-medium-rider-camera.jpg)
- [Signal Hill Low versus Medium, HUD-free](signal-hill-low-vs-medium-hud-free.jpg)
- [Signal Hill scenery and vegetation details](signal-hill-medium-detail-and-scenery.jpg)
- [Central Rail Trail four-pass rider-camera comparison](central-rail-trail-four-pass-medium-rider-camera.jpg)
- [Central Rail Trail Low versus Medium, HUD-free](central-rail-trail-low-vs-medium-hud-free.jpg)
- [Central Rail Trail scenery and vegetation details](central-rail-trail-medium-detail-and-scenery.jpg)

The nine-route contact sheet shows improved regional ground colour and fuller scenery. Remaining visible defects include a banded/one-sided woodland composition at Signal Hill, oversized nearby trunks, repeated plant silhouettes, and broad uniform sections of dry terrain. Urban street trees can read too large. These images do not meet the earlier visual acceptance request for immediately convincing regional environments. The current all-route Low/Medium sheet is not a controlled same-hardware comparison.

Full-resolution captures, per-route logs, performance summaries, source indexes and baseline files remain under `D:\wodra_dev\investigation\wodra-alpha-101-vegetation\review-candidate-2026-12-31\`. A continuous 30–60 second screen video was not captured; the production traversal harness supplies timed still capture and the 500 m benchmark evidence. Physical BLE/ANT+ trainer testing was not performed.

## Performance comparison

Reference machine: Intel Core i7-9700, Quadro P620 2 GB and Intel UHD Graphics 630. P620 runs used Compatibility/OpenGL3 at 1920×1080, Medium, VSync off. UHD runs used Mobile/Vulkan on adapter index 1 at 1920×1080, Low; OpenGL adapter index 1 selected the P620, so Vulkan was used to reach the UHD 630. Each route used a 500 m production RideScreen traversal with one rider and 4.5 W/kg dummy trainer. Results are single-run comparisons, not a repeatability study. Screenshot capture was kept outside timed samples.

### P620 Medium — wall-frame and render GPU time

| Route | Alpha.100 p95 (ms) | Alpha.101 p50 / p95 / p99 / max (ms) | GPU p95 (ms) | Draw calls p95 | Frames ≥33.33 ms |
|---|---:|---:|---:|---:|---:|
| Dunedin One Way Oval Gardens | 11.67 | 11.11 / 11.67 / 11.90 / 14.84 | 5.46 | 424 | 0 |
| Dunedin Rolling Loop | 14.29 | 13.64 / 14.29 / 14.85 / 18.92 | 5.49 | 423 | 0 |
| Dunedin Signal Hill Climbing Loop | 13.89 | 13.64 / 15.28 / 16.67 / 21.46 | 4.99 | 376 | 0 |
| Dunedin South Coastal Loop | 13.33 | 11.90 / 13.30 / 14.81 / 21.98 | 5.08 | 401 | 0 |
| Otago Central Rail Trail | 4.55 | 6.94 / 8.05 / 8.33 / 10.10 | 7.84 | 650 | 0 |
| Pine Hill Test | 11.67 | 10.79 / 11.90 / 12.97 / 17.84 | 5.35 | 513 | 0 |
| Signal Hill Big Easy MTB | 6.67 | 12.96 / 16.10 / 16.97 / 18.06 | 15.53 | 646 | 0 |
| WODRA Velodrome 250 | 4.76 | 4.17 / 4.55 / 4.55 / 5.83 | 4.74 | 208 | 0 |
| WODRA XC Skills Loop | 6.67 | 5.56 / 6.06 / 6.11 / 7.90 | 5.92 | 480 | 0 |

All nine P620 p95 values meet 16.67 ms. Signal Hill p99 is 16.97 ms, which is 0.30 ms over that frame budget; it has 100 samples over 17 ms but no samples at or above 33.33 ms. Render CPU p95 is 1.02–2.76 ms and GPU p95 is 4.74–15.53 ms. GPU p99 peaks at 16.58 ms. Draw-call p95 is 208–650; visible render objects p95 is 840–1,359. Renderer-reported video memory p95 is 135.4–341.2 MiB. Process working set p95 is 721.7–1,359.7 MiB and private commit p95 is 901.9–1,716.1 MiB. Scene setup measured 2,165.1–2,282.9 ms; route load measured 42.3–52.7 ms. Signal Hill is the P620 limit route: its GPU p95 increased from 6.60 to 15.53 ms against Alpha.100, though wall-frame p95 remains inside budget.

### UHD 630 Low — 1080p and targeted 720p fallback

| Route | Alpha.100 p95 (ms) | Alpha.101 p95 / p99 / max (ms) | Alpha.101 frames ≥33.33 ms |
|---|---:|---:|---:|
| Dunedin One Way Oval Gardens | 20.83 | 23.33 / 25.00 / 26.16 | 0 |
| Dunedin Rolling Loop | 25.00 | 25.00 / 25.76 / 121.52 | 2 |
| Dunedin Signal Hill Climbing Loop | 22.22 | 22.61 / 23.61 / 25.91 | 0 |
| Dunedin South Coastal Loop | 20.37 | 19.70 / 20.83 / 23.30 | 0 |
| Otago Central Rail Trail | 20.83 | 24.05 / 25.93 / 28.96 | 0 |
| Pine Hill Test | 20.37 | 19.44 / 20.05 / 50.97 | 1 |
| Signal Hill Big Easy MTB | 30.00 | 34.85 / 38.10 / 45.06 | 887 |
| WODRA Velodrome 250 | 22.30 | 20.83 / 22.74 / 26.46 | 0 |
| WODRA XC Skills Loop | 23.61 | 20.37 / 21.66 / 25.34 | 0 |

The 30 FPS frame budget is 33.33 ms. Signal Hill misses at 1080p; the two isolated maximum outliers on Rolling and Pine Hill do not move their p95 above target. On the targeted 1280×720 Signal Hill fallback, p50/p95/p99/max was 18.75 / 20.83 / 22.92 / 26.09 ms, with no frames ≥33.33 ms. Low renderer-reported video memory p95 is 289.6–484.2 MiB and process working-set p95 is 1,380.7–2,490.0 MiB. Scene setup at UHD Low measured 3,758.2–3,888.4 ms and route load 41.9–54.0 ms. The UHD path does not meet the 1080p Signal Hill objective.

## Validation and blockers

- Debug build: `dotnet build .\wodra.sln -c Debug --no-restore` — exit 0, 284 warnings, 0 errors.
- Release build: `dotnet build .\wodra.sln -c Release --no-restore` — exit 0, 284 warnings, 0 errors. Existing NU1903 warning for SQLitePCLRaw.lib.e_sqlite3 2.1.6 remains; it was not changed in this graphical pass.
- All 11 applicable .NET console regression suites passed in Debug and Release (22 runs total). These are console regression projects invoked with `dotnet run`, not a `dotnet test` test-adapter suite.
- Offline route quality audit passed in Debug and Release: 9 routes, 2,092 findings, 93 corrected, 0 unresolved.
- Packaged RouteWorldSmoke passed: constructed/released the configured route meshes; vegetation seed, camera framing and vegetation corridor audits passed. Eight outdoor vegetation sidecars passed deterministic/corridor checks; Velodrome had no vegetation placements. Off-road alignment samples for Rail Trail, Signal Hill MTB and XC Loop retained default lateral offset 0.00 m.
- RidePhysicsAmbientTrafficInvarianceReviewTest passed through the production RideScreen/RideSession path, preserving route progress, telemetry, trainer grade and FIT inputs across identical inputs and injected hitches. The Godot process emitted ObjectDB/RID leak diagnostics on exit after the PASS; this is a test-scene cleanup warning to follow up, not a failed assertion.
- Pilot Road and MTB reviews passed their isolated model/animation/steering/contact checks; baseline mode was captured in the same pilot review. The isolated Alpha.100 camera control passed the complete production RideScreen centering review.
- **Combined candidate camera blocker:** in the isolated candidate profile, the 740 m scenario at 1500×900, HUD debug off, FrontThreeQuarter view, after 120 settle frames measured offset (-0.0400, -0.0037), beyond the existing ±0.02 horizontal threshold. The Alpha.100 control at the corresponding scenario passed with offset (-0.0116, -0.0128). No assertion was weakened. The root cause is not established and this result needs follow-up before rider release acceptance.
- The Gravel production review requires the output assertion summary and road → gravel → velodrome → road transition marker. It bounds generated area trees and clusters against the sidecar-derived shared budget and accounts for each mapped source tree as rendered, scene-suppressed or corridor-suppressed. On pushed head `e797c0a7`, Windows validation Debug and Release passed in run [52774109909](https://github.com/gareth279/wodra/actions/runs/52774109909); Actions, C#, JavaScript/TypeScript and Python CodeQL passed in run [52774103011](https://github.com/gareth279/wodra/actions/runs/52774103011). Documentation-only head `7e97ec3a` then passed Debug and CodeQL but its Release Gravel review hit the runner's 120-second process timeout in run [52780832482](https://github.com/gareth279/wodra/actions/runs/52780832482). No assertion failure was reported. The same isolated headless review passed locally twice with all 27 production assertions, in 103,327 ms and 104,809 ms. Runner commit `4a278cfc` sets a 240-second hard bound and records the bound, elapsed time, exit/timeout status, and captured stdout/stderr/review-log byte counts in its process metadata; assertions and generated-tree budgets are unchanged. On that head, Windows validation Debug passed in 2:23 and Release in 35:09 in run [52787025619](https://github.com/gareth279/wodra/actions/runs/52787025619); the Release headless production review step, including Gravel, passed. Actions, C#, JavaScript/TypeScript, Python and CodeQL passed in run [52787017817](https://github.com/gareth279/wodra/actions/runs/52787017817). Report-only head `0dd9d3c0` passed Debug and all CodeQL analyses. Its Release headless production step, including Gravel, passed in 42:31, but the full job hit the configured 45-minute workflow timeout during PHP runtime installation; later PHP and regression steps were cancelled in run [52793912019](https://github.com/gareth279/wodra/actions/runs/52793912019). The Windows job bound is now 60 minutes to allow the existing full suite to finish under slower hosted-runner conditions; no checks or assertions changed, and its new run is pending.
- No remaining route rollout, merge or publication is authorized. Keep PR #197 draft pending owner visual review.

## Remaining limitations and release readiness

Visual evidence is not yet at the requested environmental acceptance standard. Signal Hill still has a conspicuous banded canopy, one-sided open views and large close trunks. Rail Trail has dry colour but repeated thin plants and visually uniform ground. Urban trees can be oversized. Texture transitions and close contact shading remain visible limits. Low 1080p misses the UHD goal on Signal Hill, though 720p works. A single candidate camera-review condition fails versus the baseline control. One-run benchmarks cannot establish frame-time repeatability. No 30–60 second video or physical trainer run was captured.

**Release readiness: not ready.** The branch is a combined review checkpoint only. Resolve the candidate camera framing result and obtain owner visual acceptance before considering release. The broader visual sheet can guide the next iteration; this handoff does not request further route expansion.
