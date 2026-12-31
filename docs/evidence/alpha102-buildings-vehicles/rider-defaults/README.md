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

The package/installer launch-flow check is still pending. The native RideScreen tests above are the verified evidence for the selected models; they should not be read as a packaged installer test.
