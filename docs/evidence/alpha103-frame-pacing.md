# Alpha.103 frame pacing investigation

**Candidate:** `codex/alpha-103-frame-pacing`, based on Alpha.102 tag `0f50f12e82f92d11725ae0e9d78d7babe2057da7`

**Scope:** bounded ride-time diagnostics and matched local measurements. No game-loop or graphics-performance optimization is included in this checkpoint.

## Executive summary

Alpha.101 user archives describe intermittent lag but do not contain frame-level timing, so they cannot establish whether CPU, rendering, loading, allocation, or another cause produced it. This branch adds an opt-in, bounded production RideScreen recorder to the existing debug ride review and diagnostic ZIP export. It records ride position for long frames, aggregate frame-time percentiles and threshold counts, stage timings, renderer monitors, allocations/GC, draw and geometry counters, memory, and scene counts. It uses histograms plus a 256-entry detail ring instead of per-frame log output.

Local RideScreen runs establish useful starting points, but do not identify a single dominant cause or support a safe performance code change yet. A P620 single-rider Dunedin run and an Intel UHD 630 Low/Vulkan run met the measured 60/30 FPS application-side targets respectively; a 12-rider P620 run did not hold 60 FPS. The Road and explicit Legacy rider controls were effectively tied in one matched 1 km comparison. A separate 1.5 km Road run had substantially different pacing with the same reported VSync/window settings, and the application frame interval did not always match the display refresh. Therefore these numbers are diagnostic observations, not verified physical presentation rates or a release-level performance guarantee.

## What was measured

All Alpha.103 runs used the actual production RideScreen in a Windows 10 debug build of Godot 4.8, scripted 1.3 W/kg movement, and warm-up before the steady traversal sample. P620 runs used a Quadro P620, OpenGL Compatibility/OpenGL 3, 1920×1080, Medium, one repetition per case. The 12-rider case adds eleven AI rider nodes. The Rail Trail case had no traffic or AI. UHD testing selected Intel UHD 630 with Vulkan Forward Mobile, GPU index 1, 1920×1080 Low; this is not the same renderer as the P620 comparison.

| Case | Steady sample | Wall frame p50 / p95 / p99 / max | >17 ms / ≥33.33 ms / ≥50 ms | App FPS monitor |
| --- | ---: | ---: | ---: | ---: |
| P620 Dunedin Road, 1.5 km | 24,961 frames | 10.38 / 13.12 / 15.12 / 30.04 ms | 39 / 0 / 0 | 93.92 mean |
| P620 Dunedin Road, matched 1 km repeat | one traversal | 16.62 / 16.88 / 17.12 / 35.37 ms | 120 / 11 / 0 | 59.74 mean |
| P620 Dunedin explicit Legacy, matched 1 km | one traversal | 16.62 / 16.88 / 16.88 / 33.44 ms | 94 / 4 / 0 | 59.75 mean |
| P620 Dunedin, 12 rider nodes, 1 km | one traversal | 23.88 / 28.62 / 30.62 / 47.65 ms | 6,557 / 9 / 0 | 40.83 mean |
| P620 Rail Trail, 1.5 km | 12,939 frames | 16.62 / 16.88 / 17.12 / 33.61 ms | 135 / 2 / 0 | 59.75 mean |
| UHD 630 Low, Vulkan, Dunedin 1 km | 7,089 frames | 22.38 / 26.12 / 29.12 / 47.34 ms | 7,071 / 21 / 0 | 44.11 mean |

P620 Road 1.5 km sampled renderer CPU p50/p95/p99 of 1.62/2.12/2.62 ms and GPU 4.62/8.38/10.12 ms. It averaged 330 draw calls (389 max), 976 render objects, about 576k render primitives, 337 MB video memory, and 1,065 MB process working set. These are Godot monitor values; the primitive counter includes pass/index effects and is not a rendered-triangle count.

On the matched P620 1 km Road run, renderer CPU p95 was 2.38 ms, GPU p95 10.38 ms, draw calls averaged 330, render primitives 577k, video memory 341 MB, and working set 1,068 MB. The Legacy control had the same wall p95 (16.88 ms), renderer CPU p95 2.38 ms, GPU p95 9.38 ms, 344 mean draw calls, 676k primitives, 343 MB video memory, and 1,081 MB working set. This one-pair sample does not show a material pacing penalty from the default Road model; it is not enough to claim a performance benefit or regression.

The 12-rider P620 case did not meet 60 FPS: its FPS monitor averaged 40.83 and p99 wall interval was 30.62 ms. It did not exceed 50 ms in the steady sample. Renderer CPU/GPU p95 were 4.12/14.62 ms; mean draw calls were 890, render objects 1,565, and primitives 1.41 million. Working set averaged 1.21 GB and video memory 383 MB. Multiple scene and presentation costs rise together, so this does not isolate riders as the cause.

The Rail Trail P620 case was close to 60 FPS with two intervals at or above 33.33 ms and none at 50 ms. It traversed the user's noted 10.52–10.62 km marker area, but this was not a visual terrain-gap audit. Mean draw calls were 207, render objects 917, primitives 395k, video memory 310 MB, and working set 967 MB. No traffic or AI was present.

The UHD 630 Low/Vulkan case averaged 44.11 FPS, with p99 29.12 ms and no ≥50 ms sample, meeting the 30 FPS application-side target for this run. GPU p95 was 21.12 ms and CPU p95 0.88 ms. The test's sampling-overhead p99 was about 8.88 ms (11.2 ms maximum), which can perturb iGPU tail timings; interpret its p95/p99 and individual long-frame counts cautiously. OpenGL Compatibility selected the NVIDIA adapter even when an adapter index was passed, so Intel was tested on Vulkan Mobile instead. A 720p run was not needed to meet the observed 30 FPS target.

## Earlier release comparison and limits

Previously collected single-run P620 Medium/Compatibility 1080p data at 1.5 km reported Alpha.101 Legacy wall p50/p95/p99 11.11/12.50/13.91 ms, and Alpha.102 default Road 12.24/14.29/16.67 ms. The current Alpha.103 1.5 km Road run reported 10.38/13.12/15.12 ms. These are not a controlled before/after experiment: runs were single repetitions, harness/build state may differ, and the current 1 km Road and Legacy runs both had 16.88 ms p95. The reported VSync state was enabled while the 1.5 km run's app frame monitor averaged 93.92 FPS on a 59.97 Hz display; another run with the same declared settings averaged about 59.7. PresentMon was unavailable, so physical presentation and missed display intervals were not measured. Do not infer a driver, rider, renderer, or workload cause from these comparisons.

The workstation has an Intel Core i7-9700, Quadro P620, and Intel UHD 630. The Radeon R7 350 from the user archives is not installed here. No actual R7 reproduction or physical trainer ride was possible. The released Alpha.102 player default remains the Road/MTB route-selected enhanced rider; this checkpoint makes no changes to that default, trainer, physics, traffic, or route behavior.

The two provided Alpha.101 diagnostic ZIPs (`wodra-diagnostics-20261231-140945-adef0132.zip`, 4,209,923 bytes; `wodra-diagnostics-20261231-162339-48f37f1c.zip`, 5,727,327 bytes) contain roughly half-second aggregate snapshots but no frame/process/physics/render/GPU/draw/GC timings. The Dunedin archive records the user's intermittent lag and sampled GPU around 40% / CPU spikes around 94%, but has no frame-level sample to correlate. Route-load records show 17,943.28 ms for Dunedin (including 902 ms buildings and 329 ms background streets) and 11,397.60 ms for Rail Trail. Terrain build sums are reported as 314,836 ms and 185,204 ms respectively; these exceed the route-load elapsed time and should not be read as wall-clock route-load durations. The Rail Trail archive reports 1,283 loaded trees, 172 terrain chunks, and 46,226 scenery instances; loaded counts do not indicate rendered work. The apparent terrain gaps at 10,519.6 m and 10,620.3 m are preserved for a separate landscape investigation and were not changed here.

## Instrumentation behavior

`RideFramePacingRecorder` is only active for debug RideSession captures. It stores fixed-bucket histograms for percentile estimates and up to 256 long-frame records with route position, wall delta and contemporaneous stage/renderer/counter snapshots. The diagnostic export includes the summary as `frame-pacing.json`, and explicitly distinguishes absent capture data from measured zero values. No per-frame log is emitted. A test verifies that delayed Godot process/physics monitor snapshots and render samples do not themselves trigger long-frame records. Godot documents built-in monitors as potentially lagging by up to a second; FPS also updates once per second ([Godot 4.8 Performance API](https://docs.godotengine.org/en/4.8/classes/class_performance.html)).

The current per-frame scene timings cover scenery update, ambient build/update, and rider presentation. Terrain and vegetation chunk visibility/counts and pipeline compilation counters are sampled, but terrain chunk construction and render-thread uploads do not yet have event-level timers. Those costs cannot be correlated to a particular long frame from this checkpoint.

The recorder and the existing review sampler both query some counters. On the UHD run, the measured sampling-overhead tail reached 11.2 ms, which is not negligible. This checkpoint adds diagnostic visibility, not a claim of zero overhead. Treat single-frame attribution and UHD tail counts as provisional until a low-overhead external presentation capture is available.

## Validation

- Debug solution build: passed; 0 errors, 8 existing warnings.
- Debug Physics regression executable, including the new recorder tests: passed.
- Release solution build: passed; 0 errors, 8 existing warnings.
- All 11 Release .NET suites listed in `.github/workflows/windows-validation.yml`: passed (Physics, Persistence, Recording, Trainer.Recovery, VisualRoute, Multiplayer.Integration, Multiplayer.Protocol, RouteBuilder, Strava.Client, Strava.Broker, Update).
- Nine-route VisualRoute quality audit: passed, 2,092 findings reviewed, 93 corrected, 0 unresolved.
- Production RideScreen runs: Dunedin P620 Road, matched explicit Legacy, 12 rider nodes, Rail Trail P620, and Dunedin UHD 630 Low/Vulkan all completed. Diagnostic ZIP smoke verified the exported `frame-pacing.json` member.
- No meaningful performance optimization was made because these measurements do not isolate a safe code-level bottleneck. No route corridor, determinism, camera, physics, trainer, traffic, or rendering behavior was changed.

Raw RideScreen summaries, metadata, and both exported pacing JSON files for the six cases are retained under `investigation/wodra-alpha-103-frame-pacing/runs/` outside the Git repository. Current-frame diagnostic data is based on actual production RideScreen execution; no screenshot capture occurred inside the timed traversal interval.

## Recommendation

Use this as the first bounded diagnostic checkpoint for Alpha.103 and collect a fresh export from the user's Radeon R7 350 ride before targeting a performance optimization. Next priority should be repeatable external presentation timing plus matched repeated runs. The 12-rider P620 case and the user's R7 stutter report merit follow-up, but this evidence does not justify attributing either one to scenery loading, draw calls, GPU saturation, rider geometry, or GC yet.

## Bounded sampler refinement and Release check (2027-01-01)

The follow-up keeps wall-frame and `RideSessionNode` callback timing on every ride frame. Renderer/Godot performance counters are polled every 250 ms; process CPU, working set, private commit, managed allocation, and GC counters every 1,000 ms; scene counts reuse the existing debug scene snapshot. Only fresh values enter counter aggregates. Long-frame records retain the latest cached observations with explicit age and freshness flags. The fixed 256-entry detail ring and histograms remain bounded. At a nominal 60 FPS this changes renderer/performance polling from up to 60 to 4 times per second (93.3% fewer polls) and process/memory/GC polling from 60 to 1 time per second (98.3% fewer polls). These are call-count reductions, not measured time or FPS gains. `diagnosticSamplingOverheadMs` measures the production `RideSessionNode.RecordFramePacingSample` path with `Stopwatch` and reports it one sample later.

This is a lower-polling implementation, not a completed recorder-overhead experiment. `diagnosticSamplingOverheadMs` measures only the production recorder method and is available in the JSON percentiles; it still needs a matched, otherwise-identical recorder-on / recorder-off ride to establish frame impact. I did not obtain that control in this pass. The previously reported UHD 630 sampling-overhead tail came from the overlapping `RideJitterRealtimeReviewTest` sampler and is not evidence for recorder-only overhead. I also did not rerun the P620, UHD 630, or Rail Trail traversal cases with this change, so the earlier performance table above remains the last runtime measurement. The current workstation has no Radeon R7 350, and no physical trainer ride was performed.

### Release settings and collection path

In the normal startup screen, open **Settings**, expand **Advanced / Testing & Diagnostics**, and switch **Debug Overlay** on before starting a new ride. The setting is part of `RideScreen.tscn` and is wired without a `#if DEBUG` gate; the startup controller persists it to settings. The recorder initializes when a new debug ride begins. Debug rides keep the existing practice/progress behavior. After the ride, use **Diagnostics** under the same advanced section, select the Wodra application session, and choose **Export selected session**. The existing exporter adds `frame-pacing.json` to the ZIP. This describes the code path; the UI interaction was not verified in the local portable window described below.

### Release and regression results

- Release solution build: passed, 0 errors and 7 existing warnings.
- All 11 .NET Release regression suites: passed, including the new stale-counter freshness/age assertions.
- Nine-route quality audit: passed, 2,092 findings reviewed, 93 corrected, 0 unresolved.
- Manually assembled portable Release package headless main-scene smoke: exit 0 with `USER DATA ISOLATION VERIFIED`, `GameBootstrap initialised`, and imported rider-model startup messages.
- A clean interactive launch of that portable package produced a blank white window. No startup UI, Debug Overlay control, fake-trainer ride, or UI-driven diagnostic export could be confirmed. This was a local template-plus-managed-publish smoke package, not a Velopack installation. Treat normal Release UI/export acceptance as unverified, not as a product regression proven against the standard installer.
- The publisher script did not complete in this environment: its Godot version probe reported an empty exit code after printing the version, and the D: volume was full during the first package attempt. The successful headless smoke used the already-built C: portable directory. The Godot editor command-line executable was not found in the installed/tool paths searched, so I could not rerun the graphics harness.

The exact user path for collection is therefore ready for Gareth to try in the installed game, but a current-source runtime export and recorder-off comparison remain open evidence gaps. No gameplay, route, trainer, physics, rider, scenery, or rendering feature behavior was changed by this refinement.
