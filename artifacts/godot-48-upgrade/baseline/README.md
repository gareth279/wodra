# Godot 4.6.2 performance and route baseline

Captured on 2026-12-13 before changing the project toolchain. Baseline source commit: `3c531c28a4e2117e9a50710492d6989fdfaf0de7` (merged Phase 1 main). This is the comparison point for the Godot 4.8 upgrade. The original single-run measurements below are preserved; the later four-repeat, exact-window comparison is in [`../controlled-window/README.md`](../controlled-window/README.md).

## Machine and runtime

- Windows x64, build 10.0.26300
- Intel Core i7-9700, 8 cores / 8 logical processors
- NVIDIA Quadro P620, 2 GiB, driver 32.0.15.8267; Intel UHD 630 also present
- Godot `4.6.2.stable.mono.official.71f334935`
- Official 4.6.2 mono editor archive SHA-256 `7c530d4b45d9f7aadd788b85a4d9dbdb5f2a239a72999afd7d29fda506fbedb6`; matching template archive SHA-256 `fe1c9fc57e1f97b3b1143a7120cb16e4afaf35655bceaf0e5d7d374c8cfe09fa`
- .NET SDK 10.0.204; project SDK pin was Godot.NET.Sdk 4.6.2 and target framework `net8.0-windows10.0.19041.0`
- OpenGL Compatibility renderer; runtime reported OpenGL 3.3 on the Quadro P620
- Road capture window 1152x648 at 59.973 Hz with VSync; route scene checks used production RideScreen paths
- Test app data, local app data, and temporary files were redirected to D: for these captures

## Build and regression starting point

- .NET 10.0.204 Debug solution build: passed, 0 errors, 8 warnings.
- .NET 10.0.204 Release solution build: passed, 0 errors, 7 warnings.
- Godot 4.6.2 headless import and startup: passed.
- Current-main Windows CI and CodeQL: all required checks passed before this upgrade branch was created; the Release headless scene suite completed in 32:43.
- Production route and subsystem reviews were run on this machine as listed below. CI warning counts are not treated as local warning counts.

## Dunedin road, 12 riders

The same 12-rider live RideScreen scenario and realtime review harness will be used after the upgrade. The harness produced three phases in [`ride-jitter-realtime.csv`](ride-jitter-realtime.csv) and its summarized measurements in [`summary.txt`](summary.txt).

| Phase | Frames | Frame time p50 / p95 / p99 / max (ms) | >17 ms | >=33.33 ms |
| --- | ---: | ---: | ---: | ---: |
| Animated baseline | 408 | 29.19 / 30.00 / 33.84 / 51.14 | 408 | 15 |
| Skeletal sampling disabled | 435 | 27.78 / 28.57 / 29.17 / 29.72 | 435 | 0 |
| Animated restart, steer, coast | 406 | 29.63 / 30.66 / 33.33 / 34.98 | 406 | 12 |

The current machine is GPU or system limited around 30 FPS in this 12-rider scene. These numbers are a baseline for paired comparison, not a 60 FPS acceptance claim. The CSV records frame timing, draw calls, render objects and Godot's renderer memory counters. The renderer counters do not measure total physical VRAM use.

## Other route and gameplay coverage

- [`pine-hill/`](pine-hill/) includes the production Pine Hill ride review, lap evidence, and `pine-render-performance-final.csv`. The 4.6.2 run completed 3 laps (3,974.7 m; 215 FIT samples; 3,979.0 m recorded) and reported median FPS 42.4, p95 frame time 26.30 ms, maximum 1,461,216 primitives / 1,333 draw calls, and peak renderer video memory 222.3 MiB.
- [`gravel/`](gravel/) includes representative production Gravel route captures. The gravel RideScreen review completed 37 assertions.
- [`mtb-xc/`](mtb-xc/) includes representative MTB and XC captures plus motion CSVs from the full MTB/XC review.
- [`velodrome/`](velodrome/) includes initial matched 1152x648 Velodrome RideScreen debug-on and debug-off views. The expanded 267-assertion windowed/maximized/fullscreen review was later run against this exact Godot 4.6.2 parent checkout and is summarized in [`../controlled-window/README.md`](../controlled-window/README.md).
- [`dunedin-12-riders-godot-4.6.2.log`](dunedin-12-riders-godot-4.6.2.log) and [`velodrome-godot-4.6.2.log`](velodrome-godot-4.6.2.log) preserve engine/runtime logs.

These are production route and RideScreen flows driven by the project's simulated/test inputs; they do not establish physical trainer, BLE, ANT+, or Strava interoperability. Run the same scenarios and capture settings under 4.8 before drawing conclusions. Compare gameplay visually alongside timing data because average FPS alone can conceal hitching.
