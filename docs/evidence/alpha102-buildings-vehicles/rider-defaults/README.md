# Road and MTB rider defaults

This is a focused rider integration follow-up on the Alpha.102 draft. It changes only how the existing road/MTB visual presentations are selected; it does not alter the building and vehicle pilot.

## Ordinary ride behavior

With `WODRA_VISUAL_PILOT` unset, the production RideScreen selects the presentation from the selected route's existing `RouteDiscipline`:

| Selected route discipline | Rider and bicycle presentation |
|---|---|
| Road | Enhanced road |
| Gravel | Enhanced road |
| MountainBike | Enhanced MTB, including its fork presentation |
| Track / IndoorTraining | Enhanced road |

The normal route picker already exposes discipline with each route, so selecting and starting a MountainBike route selects the MTB presentation without a developer environment variable. No bike picker was added. Existing `WODRA_VISUAL_PILOT=road`, `mtb`, or `legacy` values remain explicit diagnostic overrides. An invalid value warns and falls back to the route discipline. If the imported model contract fails, the enhanced request emits a warning before the procedural fallback; that is not a silent legacy selection.

## Native production RideScreen checks

Both review scenes clear `WODRA_VISUAL_PILOT` inside the test process. They use the actual `RideScreen.tscn` and `RideSessionNode` with the dummy trainer, rather than directly constructing a rider preview.

- Road: `RiderTrafficRideScreenReviewTest.tscn` passed at 1280 × 720 on the Quadro P620, Godot 4.8 / OpenGL Compatibility. The production road RideScreen reported `VisualStyle=Road`, `UsesEnhancedPresentation=True`, and `UsesImportedModel=True`. Camera/model review finished at 720 m with 61.482 m minimum rider-to-actor envelope clearance, four local AI riders, 15 ambient cars, and 90 recorded frames.
- MTB: `MountainBikeRideScreenReviewTest.tscn` selected Signal Hill Big Easy through the normal route picker and Start Ride path, then passed the assertion for `VisualStyle=MountainBike`, enhanced presentation, and the imported `ForkKit`. It completed the 5,114.85 m dummy ride, wrote the FIT, and recorded a continuous camera trace; the largest sampled one-second camera displacement was 24.2 m. The review scene also passed its production camera/rider finite-position checks at 960 × 540, 1152 × 648, and 1920 × 1080. Its later XC course checks are outside this rider-default change.

These runs exercised production simulation and dummy-trainer flows; the change does not touch physics, trainer code, route data, or rider animation/contact calculations. The MTB test checks the route start alignment and lateral corridor, while the road test checks rider framing and actor clearance. Physical-trainer validation was not performed.

## Captures

The road capture is the actual RideScreen at 1280 × 720. The MTB capture is the actual Signal Hill RideScreen at 1920 × 1080. The test harness overlay is visible in both. The MTB long-ride trace and full-resolution checkpoint sequence remain under ignored local `artifacts/alpha102-rider-default-mtb/`.

| Normal road route | Normal MTB route |
|---|---|
| ![Enhanced road rider and bicycle in production RideScreen](road-ridescreen-1280x720.png) | ![Enhanced MTB rider and bicycle in production RideScreen](mtb-ridescreen-1920x1080.png) |

## Performance context

The preceding matched P620 Medium solo 1080p production RideScreen comparison in the parent report measured Alpha.101 at 82.5 median FPS, 14.29 ms frame p95, 2.85 ms render CPU p95 and 8.76 ms render GPU p95; the Alpha.102 candidate's enhanced road presentation measured 84.0 median FPS, 13.89 ms frame p95, 2.65 ms render CPU p95 and 9.10 ms render GPU p95. The selection change makes the same enhanced presentation the no-override default, so those measurements cover its mesh and materials. No separate new no-override timing run was made for this selection-only change, and no corresponding fresh UHD 630 run was made.

At the original pilot handoff, the package/installer launch-flow check was still pending. The release-gate follow-up below now records a successful local package build and a clean-profile launch of its portable executable. The installed app reached the actual route picker; ride start still requires a trainer and ANT+ key on this machine.

## Release-gate follow-up — 31 December 2026

### CI helmet failure and correction

Windows Release run `52890135459` failed in `RiderFinishingSceneReviewTest` with “Production rider is missing the rigid helmet local pose.” This was an obsolete test assumption, not a helmet regression: with no override the Road route now selects the enhanced `PilotHelmet` attached under `CyclingHelmetHeadAttachment`, while this exhaustive scene validates the authored legacy `CyclingHelmetRigidPose` assembly. The scene now explicitly selects `WODRA_VISUAL_PILOT=legacy` and asserts that choice before running its existing helmet fit, head pose, strap, contact and framing checks. No assertions were removed or relaxed.

The enhanced helmet contract is now checked separately on ordinary Road and MTB routes: the visible helmet is attached to the `head` bone, both dark strap webs contain the left and right Y joins, the Road and MTB shell geometry is present, and the helmet has no sampled head-surface crossings over the pedal cycle. MTB also checks the larger visor shell. The source RideScreen test reported 1,116 Road shell vertices and 1,404 MTB shell vertices, with nine strap-web vertices at each join and zero surface crossings.

The route-selected enhanced style applies to the player only. `RideWorldView` explicitly builds ghost, remote, AI and pacer visuals as `Legacy`, and the production Road review asserts that the four non-player visuals retain this presentation. This avoids an incidental global change to other riders.

### Focused route-picker acceptance

`RiderDisciplineDefaultsReviewTest.tscn` starts the real `RideScreen.tscn` with the dummy trainer and clears `WODRA_VISUAL_PILOT`. It selects both routes from the production route picker and presses each normal **Start Ride** action. All five assertions passed:

- Dunedin One-way Road selected an enhanced imported Road rider; enhanced helmet head attachment, both strap joins and pedal-cycle clearance passed; existing grip and pedal contact checks passed.
- Signal Hill Big Easy MTB selected an enhanced imported MTB rider and `ForkKit`; the visor, head attachment, both strap joins and pedal-cycle clearance passed.

The focused scene exited 0 on Godot 4.8. Its headless shutdown still printed renderer RID/ObjectDB leak warnings after the PASS marker, consistent with the existing review harness teardown behavior.

### Packaged clean-profile check

`publish.ps1 -Channel alpha -Version 0.1.0-alpha.102` completed locally on the candidate source and produced the portable Windows x64 export, ZIP, Velopack Setup and full package. Archive checks verified the executable, managed runtime, notices and seven route packages. The extracted executable passed its clean user-data isolation startup check, and the packaged XC route-asset smoke passed. The local package is at `C:\Users\garet\Wodra-alpha102-review-package`; it was not installed or published.

The portable packaged executable was also launched with a new isolated APPDATA/LOCALAPPDATA profile and `WODRA_VISUAL_PILOT` unset. The production route picker showed nine routes, defaulted to the Dunedin Road route, and selected Signal Hill Big Easy with its MountainBike discipline and route details. The packaged **Start Ride** action reached trainer setup but could not continue because this machine has no trainer and reports an unset/invalid ANT+ network key. Thus the installed-package ride itself was not exercised; the source production RideScreen test above starts both routes through the same picker path with the dummy trainer.

### Fresh P620 samples

Single-run 100 m traversals used Godot 4.8, Quadro P620, OpenGL Compatibility/OpenGL 3, Medium, VSync enabled, Dunedin One-way/Oval Gardens, RearThreeQuarter, 1920 × 1080, 1.3 W/kg, with checkpoint captures skipped. The 12-rider Legacy control differs only by the explicit diagnostic override. Both 12-rider runs include a warm-up of about 52–54 seconds.

| Sample | Median FPS | Frame p50 / p95 / p99 / max | Render CPU p95 | Render GPU p95 | Draw calls p95 / max | Renderer video memory p95 | Process working set p95 / private commit p95 | Frames ≥33.33 ms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| No override, 1 rider | 60.00 | 16.67 / 16.67 / 16.67 / 18.06 ms | 2.66 ms | 13.78 ms | 433 / 434 | 325.4 MiB | 1,023.0 / 1,390.8 MiB | 0 / 982 |
| No override, 12 riders | 38.82 | 25.76 / 30.00 / 33.02 / 35.41 ms | 4.35 ms | 18.42 ms | 968 / 976 | 365.5 MiB | 1,150.6 / 1,560.8 MiB | 4 / 626 |
| `WODRA_VISUAL_PILOT=legacy`, 12 riders | 40.00 | 25.00 / 29.05 / 30.56 / 33.43 ms | 4.17 ms | 17.99 ms | 982 / 990 | 371.4 MiB | 1,146.3 / 1,564.6 MiB | 1 / 643 |

The solo profile met the 60 FPS target. Its frame-time distribution is VSync-capped, so the measured 13.78 ms GPU p95 is the more useful headroom indicator. Both 12-rider samples missed 60 FPS and were close to 40 FPS. Their near-identical result suggests the Road player's enhanced default was not the main cause of the current stress-load rate; this one-run control is not proof of equivalence. Both are slower than the earlier matched P620 candidate run at 46.2 median FPS. The lower result appeared with both default and Legacy settings, so environment or run-to-run load remains unresolved; repeated quiet-machine comparison is needed before treating the earlier headroom as stable.

Raw run summaries, metadata and CSVs are retained under `D:\wodra_dev\investigation\alpha102-rider-release-gate\perf\`.

### Release-gate status

The candidate remains a draft. Debug and Release solution builds passed, the focused route-picker and helmet checks passed, and the local package/installer pipeline passed. The exact-head GitHub checks must be observed after this follow-up is pushed. No merge or publication was performed. Physical trainer operation could not be validated.
