# Alpha.107 corrective terrain review

## Finding and bounded correction

The initial Alpha.107 backdrop change made the Dunedin Rail Trail hills visible beyond the authored pilot section, but the actual Compatibility frames at 10.52, 10.62 and 10.80 km show broad sky blue gaps under detached terrain strips. I checked each DEM tier independently: far only still leaves floating strips, and mid only does too. The finite DEM masks do not cover enough of the visible horizon to form a continuous regional skyline; the gap is not repaired by changing tier overlap or the pilot distance.

The safe correction sets both Rail Trail backdrop radii to zero and makes `EnvironmentBackdropLayer` skip disabled tiers. The existing DEM samples, source attribution, route points, route geometry, elevations and scenery remain intact. The exported Compatibility review now shows continuous local terrain at all six sampled chainages. It has a flat procedural horizon and no distant regional hills. This is a rollback of the faulty regional coverage, not a claim that landscape continuity has been solved.

The reported Alpha.101 ground gap was not reproduced at the private diagnostic markers 10,519.627 m and 10,620.263 m in these captures. No claim is made that the historic local ground defect is fixed.

### Gravel shader regression found and corrected

The first CI run for this fallback correctly caught a gravel regression: `RouteSceneryLayer` had used the presence of a regional backdrop to decide whether to retain the trail's existing feathered shader. Disabling the disconnected backdrop therefore replaced the gravel tread shader with the generic opaque ground shader. The current source keeps an already assigned `trail_surface.gdshader` on the trail surface regardless of backdrop presence; route UVs and the feather remain intact.

The focused production RideScreen review passed 27 assertions headlessly and 39 assertions on the Windows Compatibility renderer after the correction. It exercised Start Ride through the production route selector, the Dunedin road → Rail Trail gravel → velodrome → road transitions, the trail shader assertion, and the visual checkpoint flow with an isolated fake-trainer profile. The new [10.56 km](alpha107-terrain-continuity/alpha107-current-source-compat-10560m.png) and [10.60 km](alpha107-terrain-continuity/alpha107-current-source-compat-10600m.png) screenshots were captured from this current source run on the P620 using Compatibility at 1152×648. They show continuous local ground and an integrated gravel tread at the reported adjacent chainages, without detached terrain strips. These two latest images are source-project review captures with the test-only debug overlay; they are not from an exported package.

## Exported Compatibility ride review

The route and ride lifecycle were checked with an exported Windows x64 test package using OpenGL Compatibility on the Quadro P620 at 1152×648, Medium quality. The review ran with developer mode disabled and an isolated profile. Its temporary test entry drives the production Home → route selection → Start Ride flow and production `RideScreen`; a simulated trainer supplied live values during construction. No physical trainer was connected.

The run passed 40 assertions: default route selection, loading presentation and cancellation, duplicate Start Ride suppression, timer and FIT remaining stopped until playability, visible HUD and controls at first playable, live power/cadence/speed/timer/distance updates, manual HUD hide/show, pause/resume, and the disabled Rail Trail tiers at six chainages. Measured cold click-to-playable was 31.894 s; peak working set was 763.8 MiB; worst loading frame was 432.7 ms while applying shared route scenery. These are a single instrumented-package sample and not a controlled Alpha.106 startup comparison.

The test-only exported ZIP SHA-256 was `52dc3359c15f3920fed91145060572d63d506c6e4332a9c8769c975c9ef2630b`. It was built locally for validation and was not published. The ordinary Windows package was also rebuilt from the reviewed working tree with the normal Home entry point. Its extracted startup smoke and eight Alpha route package checks passed. In the actual packaged Compatibility UI, the default selector showed nine entries (eight Alpha routes plus the indoor velodrome); Pine Hill was selectable with its route map, elevation profile and 1.32 km loop metadata while developer mode remained off. That ordinary local ZIP SHA-256 was `3b04d864f0b1f1f4f0c1ac1a4d06504bd20b9389699012edb9e6daf715b5991e`; neither package was published.

## Screenshots

- [Rejected initial Alpha.107 candidate at 10.80 km](alpha107-terrain-continuity/rejected-initial-candidate-10800m.png) shows the detached strips and blue void that triggered this correction.
- [Reviewed package at 10.52 km](alpha107-terrain-continuity/alpha107-rollback-rail-10520m.png), [10.62 km](alpha107-terrain-continuity/alpha107-rollback-rail-10620m.png), [10.725 km](alpha107-terrain-continuity/alpha107-rollback-rail-10725m.png), [10.80 km](alpha107-terrain-continuity/alpha107-rollback-rail-10800m.png), [11.10 km](alpha107-terrain-continuity/alpha107-rollback-rail-11100m.png), and [11.60 km](alpha107-terrain-continuity/alpha107-rollback-rail-11600m.png) show local terrain with the backdrop tiers disabled.
- [Current source Compatibility review at 10.56 km](alpha107-terrain-continuity/alpha107-current-source-compat-10560m.png) and [10.60 km](alpha107-terrain-continuity/alpha107-current-source-compat-10600m.png) include the gravel-shader preservation correction.
- [First-playable Rail Trail HUD from the exported Compatibility review](alpha107-terrain-continuity/alpha107-packaged-first-playable-rail-hud.png) shows the rider, ride values and normal controls.
- Earlier comparisons remain available: [Alpha.106 at 10.80 km](alpha107-terrain-continuity/before-10.80km.png), [rejected Alpha.107 at 10.62 km](alpha107-terrain-continuity/rejected-initial-candidate-10620m.png), and [rejected Alpha.107 at 4.07 km](alpha107-terrain-continuity/rejected-initial-candidate-4066m.png).

## Existing matched performance evidence

The matched short Dunedin One-way window used the same P620 Compatibility profile, 11 AI riders, resolution and view in Alpha.106 and the original Alpha.107 candidate. The corrective code only changes Rail Trail backdrop policy; Dunedin has no environment backdrop and does not execute that path.

| P620 Compatibility, 686 frames | p50 | p95 | p99 | max | ≥16.67 ms | ≥33.3 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Alpha.106 | 7.109 ms | 9.285 ms | 10.609 ms | 33.330 ms | 1 | 1 |
| Alpha.107 candidate | 7.122 ms | 9.040 ms | 10.271 ms | 33.170 ms | 1 | 0 |

These approximately five-second samples are retained as matched evidence for the unchanged Dunedin path; they are not a sustained ride result and were not rerun for this Rail Trail visual fallback. Existing UHD 630 Low paired data and run limits are in the linked CSVs below.

## Supporting evidence and limits

- [Rail Trail chainage observations](alpha107-terrain-continuity/alpha107-rail-checkpoints.json).
- [Alpha.106 P620 11-AI frame window](alpha107-terrain-continuity/alpha106-dunedin-ai11-render-window.csv) and [Alpha.107 P620 11-AI frame window](alpha107-terrain-continuity/alpha107-dunedin-ai11-render-window.csv).
- [Alpha.106 UHD 630 Low frame window](alpha107-terrain-continuity/alpha106-uhd630-mobile-ai11-render-window.csv) and [Alpha.107 UHD 630 Low frame window](alpha107-terrain-continuity/alpha107-uhd630-mobile-ai11-render-window.csv).
- [Rail Trail startup frame window](alpha107-terrain-continuity/alpha107-rail-render-window.csv).
- Prior first-playable screenshots: [Dunedin HUD](alpha107-terrain-continuity/alpha107-first-playable-dunedin-hud.png), [UHD 630 Low HUD](alpha107-terrain-continuity/alpha107-first-playable-uhd630-hud.png), and [Pine Hill three-lap ride](alpha107-terrain-continuity/alpha107-pine-three-laps-complete.png).

The private Alpha.101 archive and field photos are not included. No physical trainer, real R7 comparison or live multiplayer session was used. The historic ground-gap report remains unverified. Route geometry/elevation, lighting, graphics defaults, rider models and trainer protocols were not changed. The ordinary exported package and instrumented-package hashes above are from the pre-shader-guard fallback candidate; the latest shader guard has source review evidence and awaits exact-head CI before final package readiness is claimed.
