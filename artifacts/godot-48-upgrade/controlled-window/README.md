# Matched Godot 4.6.2 and 4.8 runs

Four repeats per engine used the production Dunedin road RideScreen with 12 visible imported riders, rear three-quarter camera, the same route and dummy-trainer setup, OpenGL Compatibility, enabled VSync, and a 59.973 Hz display. Every run passed a guard requiring both the actual window and logical viewport to be exactly 1152×648, with content scale 1 and an identity final transform. Runs 1–3 were collected consecutively per engine; repeat 4 was a back-to-back 4.6.2/4.8 confirmation pair.

Host: Windows, Intel Core i7-9700, NVIDIA Quadro P620, driver 582.67. Each run used a new isolated APPDATA/LOCALAPPDATA/TEMP profile. There were no FIT files or ride histories in these runs.

The table pools frame samples from all four repeats for each engine. Per-run summaries and full CSV samples are retained in the version/repeat folders.

| Production RideScreen phase | Engine | Frame p50 / p95 | Median FPS | Frames ≥33.33 ms | Draw calls p50 / p95 | Renderer memory p50 / p95 |
|---|---|---:|---:|---:|---:|---:|
| Animated baseline | 4.6.2 | 30.56 / 36.11 ms | 32.73 | 12.5% | 1622 / 1680 | 175.4 / 175.4 MiB |
| Animated baseline | 4.8 | 30.56 / 35.71 ms | 32.73 | 11.5% | 1432 / 1482 | 176.6 / 176.6 MiB |
| Skeletal sampling disabled | 4.6.2 | 28.57 / 35.71 ms | 35.00 | 12.5% | 1617 / 1665 | 175.4 / 175.4 MiB |
| Skeletal sampling disabled | 4.8 | 30.56 / 38.10 ms | 32.73 | 27.3% | 1335 / 1364 | 176.6 / 176.6 MiB |
| Animated restart, steer, coast | 4.6.2 | 30.00 / 34.72 ms | 33.33 | 14.1% | 1662 / 1697 | 175.4 / 175.4 MiB |
| Animated restart, steer, coast | 4.8 | 33.33 / 39.82 ms | 30.00 | 55.4% | 1409 / 1454 | 176.6 / 176.6 MiB |

Normal animated-baseline frame timing is effectively unchanged, and Godot 4.8 reports fewer draw calls and render objects. The active restart/steering/coasting phase is consistently slower in all four paired runs: pooled frame p50 is 11.1% higher, p95 is 14.7% higher, median FPS is 10.0% lower, and the share of frames at or above 33.33 ms rises by 41.3 percentage points. Its process-time p50 also rises from 33.22 ms to 40.17 ms. That is a measurable CPU-side performance concern; this acceptance does not claim that performance is fully clear.

The disabled-animation phase is also slower in the pooled four-run data, but individual runs vary more. The regular animated baseline and the active steering phase are the stronger indicators here. Renderer video-memory counters are Godot's reported renderer allocation, not total physical VRAM.

## Visual review

The same expanded visible Velodrome review ran on both the PR parent with Godot 4.6.2 and the upgraded code with Godot 4.8. Both passed 267 production assertions. At a 1280×720 window with the 1152×648 logical viewport, both report content scale 1, screen scale 1, final transform 1.1111, and top HUD bounds `(798, 12)` with size `(344, 236)`. Maximized and fullscreen Velodrome HUD bounds also pass.

The earlier 4.8 failure at `y=-19` came from growing the top panel to its combined minimum size while the size setter preserved the lower edge and shifted the authored top edge upward. `HudController` now restores the panel's pre-resize position after applying the minimum height. The regression check still requires the whole panel and feedback to remain inside the viewport; it was not weakened.

Four screenshots per engine are retained under `visual-review/`: the road ghost/segment HUD and Velodrome windowed, maximized, and fullscreen states.
