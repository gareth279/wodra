# Graphics and Visual Architecture V2 — Phase 1

Issue: [#187](https://github.com/gareth279/wodra/issues/187) · Base: Godot 4.8 merge [#186](https://github.com/gareth279/wodra/pull/186) · Spike branch: `spike/graphics-architecture-v2`

## Recommendation

Keep Compatibility as the production default while using renderer selection as a restart-time capability choice. The NVIDIA Quadro P620 initializes all three Godot 4.8 renderers and both Vulkan and D3D12 RenderingDevice backends. Compatibility/OpenGL remains the only validated minimum path so far; this one workstation does not establish which renderer should be the default for customer hardware. Continue to treat appearance as an asset, material and art-direction problem as well as a renderer problem: the unchanged-asset P620 comparison is currently CPU/animation limited and shows only modest gains from enabling renderer features.

The reversible RideScreen spike is in [`RideJitterRealtimeReviewTest.cs`](../src/IndoorCycling.Game/Tests/RideJitterRealtimeReviewTest.cs) with an isolated-data runner in [`Run-GraphicsArchitectureV2.ps1`](../tools/Run-GraphicsArchitectureV2.ps1). It duplicates the route Environment and changes the live test viewport only; it does not edit `project.godot` or add a graphics settings UI.

## Current architecture and visual constraints

`project.godot` selects `gl_compatibility` (OpenGL 3) for production. Its `rendering_device/driver.windows="d3d12"` setting does not move the Compatibility renderer onto D3D12: Godot's Compatibility renderer is OpenGL based. Mobile and Forward+ use RenderingDevice, where Vulkan and D3D12 can be selected at launch. Renderer and API therefore form separate decisions.

`RideWorldView` builds the world and `WorldEnvironment` at runtime. The current ride uses a single procedural sky, sky-derived ambient light and a directional sun with real-time shadows. Existing fog and Filmic tonemapping are active. Road, rider and bicycle are existing low-poly/art-directed assets; the imported rider has real skin, outfit, helmet and bike materials, but little authored texture/normal/roughness detail. The rider is a full weighted mesh, not a placeholder block.

Route geometry and LiDAR elevation are authoritative data. Scenery/terrain meshes are visual observers. Vegetation is generated in 400 m chunks out to 1 km; route scene content is shown inside 220 m. Existing uses of `MultiMeshInstance3D` reduce repeated vegetation draw overhead, but there is no general shared scenery LOD system. Godot's mesh importer LOD setting is enabled, though a production asset-by-asset triangle reduction audit has not been completed. These facts make foliage density/distance, road-side asset quality and terrain/material shading stronger near-term levers than a renderer switch alone.

The remaining visual ceiling is split across renderer capability (Compatibility has fewer advanced screen-space effects), lighting/material tuning (current ambient fill and flat stylised surfaces), model/texture detail (especially road furniture and vegetation), procedural scene density/variety, GPU/CPU budget, and art direction. A renderer change cannot manufacture better silhouettes, rider clothing folds, road markings, vegetation variety or composition.

## Machine and renderer compatibility

Measured workstation: Windows 10 Enterprise 26H2; Intel Core i7-9700 (8 cores); 48 GiB RAM; NVIDIA Quadro P620 (2 GiB VRAM, driver 582.67); Intel UHD Graphics 630 (shared memory, driver 31.0.101.2141). The P620 is Godot GPU index 0 and UHD 630 index 1 for Vulkan/Direct3D launches. Primary display is 3440×1440. Godot executable is the locally pinned 4.8 stable .NET build.

| Godot method | Backend | Quadro P620 | Intel UHD 630 | Notes |
| --- | --- | --- | --- | --- |
| Compatibility | OpenGL 3 | **Pass** | Not separately selectable | Production default; OpenGL launch followed the display adapter selection |
| Mobile | Vulkan | **Pass** | **Pass** | RenderingDevice; both devices completed RideScreen |
| Forward+ | Vulkan | **Pass** | **Pass** | RenderingDevice; both devices completed RideScreen |
| Mobile | D3D12 | **Pass** | **Pass** | Both GPU indices completed the production scene |
| Forward+ | D3D12 | **Pass** | **Pass** | Both GPU indices completed the production scene |

“Pass” means Godot 4.8 initialized the selected backend/method and the production RideScreen benchmark scene reached PASS. D3D12/Vulkan successful initialization does not prove every route feature, shader or export target works. UHD 630 one-run samples at 1152×648 were Mobile/Vulkan 33.55 FPS / 22.36 ms GPU p50, Mobile/D3D12 31.58 FPS / 23.87 ms GPU p50, Forward+/Vulkan 33.33 FPS / 23.40 ms GPU p50, and Forward+/D3D12 31.58 FPS / 24.66 ms GPU p50. Renderer memory was 277.3, 460.8, 308.4 and 493.4 MiB, respectively. They establish initialization, not a frame-rate qualification. Compatibility cannot be GPU-index-selected through the RenderingDevice option because it uses OpenGL; its measured adapter followed Windows display routing to the NVIDIA card. Android TV is not represented by this Windows PC: it needs a separate Mobile/Vulkan device/export test and shader/VRAM budget.

Official Godot 4.8 renderer overview describes Compatibility as OpenGL, Mobile as a trimmed RenderingDevice renderer, and Forward+ as the full RenderingDevice renderer; renderer selection and advanced features differ by platform. See [renderer overview](https://docs.godotengine.org/en/4.8/tutorials/rendering/renderers.html), [system requirements](https://docs.godotengine.org/en/4.8/about/system_requirements.html), and [command-line renderer controls](https://docs.godotengine.org/en/4.8/tutorials/editor/command_line_tutorial.html).

## Controlled results

The active comparison uses Godot 4.8 stable on the P620, 1152×648 actual window and viewport, identity final transform, 59.973 Hz display, VSync enabled, the production Dunedin road RideScreen and 12 visible imported riders. Same route section, rider animation/cadence and 12-second samples are used. Each process gets fresh APPDATA, LOCALAPPDATA and TEMP under its output directory. The harness records CSV frame pacing, process/physics time, RenderingServer CPU/GPU time, draw calls, rendered objects and renderer memory. Screenshots and a short 45-frame moving capture happen outside measured intervals.

| Renderer profile | Animated p50 / p95 frame time | p50 FPS | GPU p50 / p95 | Render CPU p50 / p95 | Video memory p50 | Draw calls p50 / p95 | Repeats |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Compatibility/OpenGL baseline | 29.74 / 33.33 ms (29.17–30.30 / 30.95–35.71) | 33.65 | 7.37 / 7.73 ms | 2.83 / 3.39 ms | 180.5 MiB | 1409 / 1472 | 2 |
| Mobile/Vulkan baseline | 28.57 / 29.17 ms (28.57–28.75 / 29.17–29.97) | 35.00 | 4.69 / 5.04 ms | 1.00 / 1.12 ms | 269.7 MiB | 664 / 708 | 3 |
| Forward+/Vulkan baseline | 29.15 / 31.48 ms (29.13–29.17 / 29.63–33.33) | 34.31 | 6.14 / 6.67 ms | 1.07 / 1.23 ms | 302.7 MiB | 977 / 1023 | 2 |
| Compatibility + 4× MSAA + SSAO | 29.17 / 29.17 ms | 34.29 | 8.43 / 8.86 ms | 2.83 / 3.07 ms | 209.0 MiB | 1415 / 1476 | 1 |
| Mobile + 4× MSAA + brighter sky ambient | 28.57 / 28.79 ms | 35.00 | 5.28 / 5.80 ms | 1.00 / 1.09 ms | 293.5 MiB | 664 / 708 | 1 |
| Forward+ + TAA + SSAO | One run: 29.17 / 42.42 ms | 34.29 | 9.34 / 10.04 ms | 1.19 / 1.60 ms | 338.3 MiB | 977 / 1026 | 1 |
| Forward+ + TAA + SSAO + SSIL | One run: 28.57 / 29.17 ms | 35.00 | 10.52 / 11.33 ms | 1.23 / 1.39 ms | 359.1 MiB | 976 / 1031 | 1 |

Cells show the median of each run's phase median (p50 FPS, frame time, render CPU/GPU and draw calls) and run-to-run min–max for frame time in parentheses. Renderer video memory is the steady phase p50. Selected reproducible frame CSVs are included in [`docs/evidence/graphics-v2/`](evidence/graphics-v2/); complete raw run summaries remain under ignored `artifacts/graphics-architecture-v2/`. The old accepted Godot 4.6.2→4.8 performance change is documented separately in [`controlled-window/README.md`](../artifacts/godot-48-upgrade/controlled-window/README.md); it is not counted as a graphics renderer regression.

At this workload, frame p50 is roughly 29 ms while renderer GPU time is roughly 5–8 ms and render CPU time is roughly 1–3 ms. This points away from GPU fill as the primary bottleneck and toward game update/animation work; the measured values are consistent with the existing 12-rider skeletal-sampling A/B harness. GPU timestamps vary with clock state and VSync is enabled, so use them as directional evidence, not a stand-alone ranking. The true 1920×1080 Mobile/Vulkan run used a 1920×1080 actual viewport, 35 FPS p50, 31.25 ms p95, 7.65/8.17 ms GPU p50/p95 and 283.9 MiB renderer memory; the P620 can run this resolution with the same 12-rider content. A timed run measured scene setup 3.37 s, production route load 61 ms, warmup 26.54 s / 691 frames and total process time 78.46 s. Shader cache and isolated history initialization warnings remain in some runs; the benchmark scene still renders and exits 0. Godot also emits RID/ObjectDB leak warnings at process shutdown across render methods, so teardown warnings remain an evidence limitation to track.

## In-game comparison gallery

The table intentionally uses one route section, camera, rider count and viewport. Final measured profile images will be placed in `docs/evidence/graphics-v2/`.

| Production baseline | Best Compatibility | Best Mobile | Best Forward+ |
| --- | --- | --- | --- |
| ![Compatibility baseline RideScreen](evidence/graphics-v2/compatibility-baseline.png) | ![Compatibility prototype RideScreen](evidence/graphics-v2/compatibility-prototype.png) | ![Mobile prototype RideScreen](evidence/graphics-v2/mobile-prototype.png) | ![Forward+ prototype RideScreen](evidence/graphics-v2/forward-prototype.png) |

The 12-rider Mobile/Vulkan profile also passed at an actual 1920×1080 viewport: ![Mobile 1920 by 1080 RideScreen](evidence/graphics-v2/mobile-1920x1080.png). Selected raw frame traces: [Compatibility baseline CSV](evidence/graphics-v2/compatibility-baseline.csv), [Mobile baseline CSV](evidence/graphics-v2/mobile-baseline.csv), [Forward+ baseline CSV](evidence/graphics-v2/forward-baseline.csv), [Compatibility AO/MSAA CSV](evidence/graphics-v2/compatibility-prototype.csv), [Mobile MSAA/ambient CSV](evidence/graphics-v2/mobile-prototype.csv), [Forward+ TAA/AO CSV](evidence/graphics-v2/forward-taa-ao.csv), and [Forward+ TAA/AO/SSIL CSV](evidence/graphics-v2/forward-taa-ao-ssil.csv).

The renderer comparison is matched on the Dunedin road. Additional production RideScreen images are linked in the route gallery below. Pine Hill residential, Otago Central gravel, Velodrome and XC/MTB scenes were previously reviewed on Godot 4.8 and remain in [`artifacts/godot-48-upgrade/4.8/`](../artifacts/godot-48-upgrade/4.8/); they provide environment coverage, not a matched multi-renderer set. A generic benchmark attempt on the gravel package crashed before backend startup (Windows process exit `-1073740791`), so this phase uses the prior 4.8 gravel RideScreen evidence rather than claiming a new renderer result for it. The moving 45-frame RideScreen sequence from Forward+ TAA/AO is encoded alongside the selected stills for review.

| Road, 12 riders | Signal Hill MTB, solo | Rider and bicycle side view | More route coverage |
| --- | --- | --- | --- |
| ![Dunedin road production route](evidence/graphics-v2/compatibility-baseline.png) | ![Signal Hill MTB production route](evidence/graphics-v2/signal-hill-mtb.png) | ![Close side view of cyclist and bicycle](evidence/graphics-v2/rider-bicycle-side.png) | [Pine Hill](evidence/graphics-v2/pine-hill.png) · [Otago Central gravel](evidence/graphics-v2/gravel.png) · [Velodrome](evidence/graphics-v2/velodrome-side.png) · [XC/MTB](evidence/graphics-v2/xc-mtb.png) |

![Velodrome side view](evidence/graphics-v2/velodrome-side.png)

The [45-frame Forward+ TAA/AO motion capture](evidence/graphics-v2/forward-taa-ao-motion.mp4) supports a moving-scene check. The Pine Hill, gravel and XC/MTB captures are existing Godot 4.8 route reviews, not matched renderer comparisons. A generic benchmark attempt on the gravel package crashed before backend startup (Windows process exit `-1073740791`), so this phase uses the prior Godot 4.8 gravel RideScreen capture rather than claiming a new renderer result for it.

## Reversible profiles and scalable architecture

The spike prototypes are deliberately narrow and in-memory. On this still frame, Compatibility AO/MSAA slightly improves contact shading and edge stability at +1.06 ms GPU p50 and +28.5 MiB renderer memory; Mobile's 4× MSAA and sky fill also read a little more evenly but add about 0.6 ms GPU p50 and +23.8 MiB. Forward+ TAA/AO shows the most improvement in the screen-space shading but softens detail slightly and costs +3.2 ms GPU p50 and +35.6 MiB versus baseline. Its p95 frame time is 42.42 ms in one pass, so repeat it before considering High. SSIL adds another 1.18 ms GPU p50 and ~20.8 MiB, with no clear static-screen improvement; do not include it in a recommended profile on current evidence.

The spike prototypes are deliberately narrow and in-memory:

- **Compatibility low:** keep current Environment and material path; test 4× MSAA and SSAO as supported by Compatibility. Keep texture/shadow/foliage budgets conservative.
- **Mobile medium:** Mobile renderer, 4× MSAA and slightly increased sky ambient contribution. Use fewer expensive screen-space effects and keep shader variants compatible with Android-class Vulkan devices.
- **Forward+ high:** TAA and moderate SSAO. Test SSIL separately; accept it only if its visual contribution is clear at camera motion and the GPU cost is bounded.
- **Ultra (deferred):** Forward+ with higher shadow distance/resolution, richer environment/material maps and denser scenery only on measured hardware. No evidence here justifies enabling it by default.

Renderer choice is a process-start setting, so a future user-visible profile change should stage the preference and restart into a small startup probe. Persist “last known good” separately from “requested”; if the next boot does not report renderer-ready, relaunch with Compatibility and preserve the selected route/profile. Never switch rendering method during a ride. User-level knobs (resolution scale, shadow quality/distance, foliage density/distance, texture budget, AA) should be capability-bounded and should not create separate worlds. Keep imported source materials shared; select compatible shader variants and effect budgets per renderer. Use route chunking, MultiMesh batching and explicit distance bands before adding full-screen effects to low tier. Expose resolution scaling on RenderingDevice only after image quality and UI-safe scaling are validated.

Compatibility's narrow feature set can still serve low tier; Mobile is not automatically faster or universally compatible. Forward+ should be an opt-in/high-capability option pending wider hardware telemetry. For Android TV, Mobile is the lead candidate but remains unverified. Keep graphics profiles in a separately versioned setting with safe defaults so update channels and FIT/profile settings remain untouched.

## Open-source pipeline review

| Tool | Current evidence / fit | Recommendation |
| --- | --- | --- |
| Godot native instancing / LOD | `MultiMeshInstance3D`, visibility ranges, imported mesh LOD and route chunks can improve current scenery without replacing authoritative route data. A full production LOD triangle audit is still needed. | First implementation package: profile vegetation density/range and add measured per-asset LODs. |
| Terrain3D | v1.1.0-stable supports Godot 4.5–4.8+, C# bindings, up to 10 terrain LOD levels and foliage instancing; MIT. The release describes mobile/web as improved but still experimental. | Prototype in a disposable side scene using a licensed DEM. Preserve road/route centerline and sampled elevations exactly; do not replace production terrain yet. [Release](https://github.com/TokisanGames/Terrain3D/releases), [license](https://github.com/TokisanGames/Terrain3D/blob/main/LICENSE.txt). |
| Poly Haven / ambientCG | Both publish CC0 assets/materials. | Suitable sources for selected authored surface studies after checking scale, texel density and palette; not wholesale asset-library downloads. [Poly Haven license](https://polyhaven.com/license), [ambientCG license](https://docs.ambientcg.com/license/). |
| Blender / GLB | Blender 5.2.2 LTS is installed; Wodra modeling docs record MPFB 2.0.18 in the user's Blender 5.2 extension profile. GLB/glTF remains the runtime interchange already used by the project. Blender 5.2 LTS support is published through July 2028; current upstream patch is 5.2.5, so consider a patch update separately after source-file backup. | Continue the scripted .blend → GLB → Godot review pipeline. It is already reproducible and preserves baked actions/material slots. [Blender 5.2 LTS](https://www.blender.org/releases/5-2/), [glTF manual](https://docs.blender.org/manual/en/5.2/addons/scene_gltf2.html). |
| Blender MCP | This machine has no Blender MCP server/extension configured in Codex. MCP adapters are third party (not a Godot/Blender requirement); live-session adapters can modify the open Blender document, while batch `bpy` scripts give a more reviewable reproducible path. | Keep Blender MCP out of the first art pass. If later adopted, isolate it to a disposable Blender process, pin a maintained adapter and allowlist operations. Existing scripts work without it. |
| MPFB | Installed version 2.0.18; addon/source is GPL-3.0, bundled base assets are CC0 per upstream licensing. It already underpins the Wodra human mesh. | Retain as base-body authoring tool; it does not produce cycling fit, fitted clothing, bike-contact hands or a production pedal animation automatically. [MPFB license](https://github.com/makehumancommunity/mpfb2/blob/master/LICENSE.md). |
| AI image-to-3D | TripoSR code is MIT and reconstruction can output meshes, but one-view reconstruction is not a clean production cyclist: it does not supply a topology/rig/handhold/pedal-contact guarantee. Model weights and any hosted service terms must be checked separately from code license. The P620's 2 GiB VRAM and shared CPU budget do not justify a large local model install. | Use only for noncritical shape ideation or static props after licensing and topology review; do not drive Rider V2 from image-to-3D output. No model weights were downloaded. [TripoSR upstream](https://github.com/VAST-AI-Research/TripoSR). |
| Texture baking / mesh optimization | Blender and GLB can bake material maps and simplify/LOD meshes, but visual-only optimizations must be checked on the real imported Rider and route at all renderer methods. | Add this as a measured asset pipeline step after the art direction is approved. Preserve separate bike/rider material IDs, skeleton weights and pedal/hand contacts. |

## Rider V2 handoff

The editable production sources live under `tools/modeling/source/`; the accepted runtime model is `src/IndoorCycling.Game/Assets/Models/WodraCyclist.glb`. The current body, bike and stylised low-poly art direction are intentional. Lighting can improve skin and fabric readability, but new proportions, folds, helmet/face silhouette, detailed bicycle components and deformation require modeling and animation work.

Runtime expects the imported model to contain a `Skeleton3D` and `AnimationPlayer` with a complete bilateral `PedalCycle` clip. `CyclistVisual` seeks that baked clip from the trainer cadence rather than free-running it, and separately synchronizes the crank visual phase. Replacement must preserve Godot's exported bone names/weights, root scale/orientation, rider-to-bike fit, saddle/pelvis fit, left/right pedal contacts, and cadence-driven full-cycle animation. Production validation expects rider child markers named `Contact_LeftHood`, `Contact_RightHood`, `Contact_Saddle`, `Contact_LeftPedal` and `Contact_RightPedal`; the skeleton uses `palm_contact.L/R`, `pedal_contact.L/R`, `foot.L/R`, `shoe.L/R`, `shoe_heel.L/R`, `shoe_toe.L/R` and `shoe_ankle_opening.L/R`. The project’s Blender review checks the imported mesh against moving contacts across a full cycle, including the hand palm on the actual brake hood, pelvis on saddle, and the shoe forefoot on each pedal. Existing Blender checks exercise cycle continuity, hood grip, pelvis/saddle and shoe-to-pedal contact; reuse them before replacing the GLB. The 12-rider benchmark also measures skeletal sampling cost, so preserve appearance at local/high quality while planning a documented reduced animation/update budget for distant traffic only if visual and multiplayer behavior remain correct.

## Follow-on work packages

1. **V2 visuals baseline:** approve an art direction sheet and lighting/material targets with matched day, road, trail and indoor scenes; capture the same cameras at 1152×648 and 1920×1080.
2. **Scenery quality/performance:** measure generated chunk count, triangles, draw calls and overdraw; add explicit vegetation and road-furniture LOD/distance presets, then repeat 12-rider routes.
3. **Renderer capability probe:** test P620 plus representative Intel iGPU and target Android TV hardware; cover Compatibility/OpenGL and Vulkan Mobile/Forward+ with clean startup/recovery paths.
4. **Terrain3D proof:** import one licensed DEM into a disposable side project and compare height, route-chainage, seam, collision and mobile rendering against current route data.
5. **Rider V2 production:** Astra-led silhouette/kit/helmet/bike design; create the replacement in the established Blender source, preserve contact/animation interfaces, and run Blender + Godot in-game visual/contact/performance checks.
6. **Material pipeline:** test a small authored normal/roughness/packed map set and LODs on existing assets, then document material slots, compression, VRAM and renderer fallbacks.

## Test limitations

- The development GPU is a 2 GiB Pascal Quadro with a busy desktop; this is useful for an older PC constraint but does not represent modern discrete GPU performance.
- Repeated benchmarks remain sensitive to VSync, GPU clocks, OS activity and route warmup. Report run medians and ranges.
- Setup installer execution was not part of this task; no installer was launched and no owner profile was used.
- The current media evidence is one production route for the renderer matrix. Existing 4.8 reviews cover additional environments but are not renderer-matched.
- Godot's end-of-process RID/ObjectDB leak warnings persist in the harness after a successful render; note and fix them before using process teardown as a product-health signal.
