# Wodra visual quality prototypes

Two 450 m sections run in the production RideScreen on Godot 4.8. Pine Hill covers 85–535 m of the experimental residential loop. Signal Hill covers 35–485 m of the Big Easy climb. The strongest change is on Signal Hill, where trunks, low planting and exposed ground now describe the scale of the hillside. On Pine Hill the chipseal, kerb, berm, fence and window sill read as distinct surfaces from the saddle.

| Route | Production | Prototype | In motion |
| --- | --- | --- | --- |
| Pine Hill | ![Pine Hill production chase view](evidence/graphics-v2-phase2/pine-before-chase.jpg) | ![Pine Hill improved chase view](evidence/graphics-v2-phase2/pine-after-chase.jpg) | [Ride clip](evidence/graphics-v2-phase2/pine-ride.mp4) |
| Signal Hill | ![Signal Hill production chase view](evidence/graphics-v2-phase2/signal-before-chase.jpg) | ![Signal Hill improved chase view](evidence/graphics-v2-phase2/signal-after-chase.jpg) | [Ride clip](evidence/graphics-v2-phase2/signal-ride.mp4) |

Open the stills at 1920×1080. Each production/prototype pair uses the same paused live ride, camera transform, cyclist pose and HUD state. Both movies show the running simulation with the normal chase camera. The clips retain the sampled presentation timing. [Run, ride or regenerate the prototypes](evidence/graphics-v2-phase2/pipeline.md) · [Rider V2 design and fit study](evidence/graphics-v2-phase2/rider-design.md)

## Visual direction

![Pine Hill reference footage, Wodra production and revised frontage, Signal Hill trail and palette](evidence/graphics-v2-phase2/direction.jpg)

**Pine Hill.** Take the height of the kerb, width of a paling and spacing of garden entrances from the street footage. Keep the cool chipseal darker than the path. Weatherboards need a shallow shadow line, and glazing needs a sill thick enough to catch daylight. Forked cabbage trees, clipped hedges and an occasional letterbox give a property an entrance at rider scale. Preserve the mapped street openings, observation-led paint and individual building outlines. The inferred gardens convey a streetscape, with no claim of surveyed property boundaries. [Original street footage and Wodra checkpoints](evidence/pine-hill-loop/pine-source-game-comparison-1.jpg) · [Phase 1 production frame](evidence/graphics-v2/pine-hill.png)

**Signal Hill.** Hold the tread as the lightest continuous shape. Use short fern fronds and tussocks at wheel height, broken trunks in the middle distance and softer crowns on the ridge. Variable gaps let the rider see the next turn. Sample foliage roots on the rendered terrain and let narrow soil margins meet the same slope. The tree mixture is an artistic reconstruction. [Production reference](evidence/graphics-v2/signal-hill-mtb.png) · [Mapped Big Easy route and sources](signal-hill-mtb-mvp.md)

**Game references.** The road, low wall, greenery and roof silhouettes in Forza Horizon 4's Ambleside image form distinct layers before the eye reaches the sky. Borrow that depth sequence and use Pine Hill's own boundary types. The forest descent in Lonely Mountains uses canopy gaps and shadow to reveal the path through dense planting. That pattern influenced Signal Hill's open riding line. [Ambleside location comparison and screenshot](https://racinggames.gg/article/forza-horizon-4-how-realistic-are-the-locations) · [Megagon forest descent image and interview](https://www.redbull.com/za-en/lonely-mountains-downhill-kickstarter-interview)

## Inspections

| Subject | Production | Prototype |
| --- | --- | --- |
| Pine Hill kerb, berm and chipseal | [Street edge](evidence/graphics-v2-phase2/pine-before-detail.jpg) | [Street edge](evidence/graphics-v2-phase2/pine-after-detail.jpg) |
| Mapped Pine Hill house | [Facade](evidence/graphics-v2-phase2/pine-before-assets.jpg) | [Weatherboards, glazing and frontage](evidence/graphics-v2-phase2/pine-after-assets.jpg) |
| Big Easy tread and soil shoulder | [Trail surface](evidence/graphics-v2-phase2/signal-before-detail.jpg) | [Trail surface](evidence/graphics-v2-phase2/signal-after-detail.jpg) |
| Big Easy hillside | [Slope](evidence/graphics-v2-phase2/signal-before-assets.jpg) | [Ground cover, branching and canopy](evidence/graphics-v2-phase2/signal-after-assets.jpg) |
| Higher renderer, P620 Mobile/Vulkan | [Pine Hill prototype](evidence/graphics-v2-phase2/pine-after-chase-mobile.jpg) | [Signal Hill prototype](evidence/graphics-v2-phase2/signal-after-chase-mobile.jpg) |

The first pass made pale asphalt blend into the concrete and left the forest looking like cutouts on a slope. The revised pass darkens the road, splits the clipped footpath quads into grass and concrete, grounds foliage on triangles, and gives the near pines and ferns individual branches and fronds. A second Pine Hill inspection exposed a hedge extending across the junction in the production view. The prototype clips decorative hedge footprints against both the active road and the mapped background streets.

The two renderer captures preserve the same palette and silhouettes, with brighter highlights in Compatibility. On Pine Hill the repeated window spacing, large gaps between some houses and geometric pedestrians still reveal the source assets. On Signal Hill some distant crowns repeat, rocks have round profiles, and the raised shoulder is conspicuous on tight turns. The comparison supports a production pass on these assets. Phase 1 informed the renderer choice. This study measures the new art on Compatibility and Mobile. [Phase 1 renderer evidence](graphics-architecture-v2-assessment.md)

## Performance

Each row is one 12-second animated interval, with VSync enabled. Frame time is elapsed time between consecutive sampler callbacks, excluding the first partial interval. The archive also contains the original Phase 1 engine-delta and RenderingServer timestamps. “Primitives” is the Godot frame counter including render passes, in thousands. “Route / art” is time in the session-start call and the subsequent initial construction of the art layer. First draw and warm-up are separate. [Measurement CSV](evidence/graphics-v2-phase2/measurements.csv) · [Frame traces, metadata and selected logs](evidence/graphics-v2-phase2/measurements.zip)

| GPU / renderer | Route / art | Riders / viewport | Frame p50 / p95 ms | GPU p50 ms | Draws / primitives k, p50 | Renderer MiB | Route / art ms |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |
| P620 Compatibility | Pine production | 1 / 1080p | 16.69 / 19.41 | 3.37 | 428 / 612 | 204.9 | 54 / 0 |
| P620 Compatibility | Pine prototype | 1 / 1080p | 16.67 / 16.93 | 4.53 | 443 / 909 | 220.4 | 50 / 315 |
| P620 Mobile | Pine prototype | 1 / 1080p | 16.67 / 16.92 | 6.11 | 256 / 909 | 352.5 | 55 / 387 |
| P620 Compatibility | Signal production | 1 / 1080p | 16.67 / 16.87 | 4.94 | 209 / 417 | 138.7 | 50 / 0 |
| P620 Compatibility | Signal prototype | 1 / 1080p | 16.68 / 17.04 | 11.06 | 288 / 1,137 | 158.1 | 44 / 179 |
| P620 Mobile | Signal prototype | 1 / 1080p | 16.68 / 17.37 | 14.03 | 135 / 1,137 | 271.6 | 49 / 227 |
| P620 Compatibility | Pine production | 12 / 648p | 29.73 / 38.54 | 5.08 | 1,052 / 1,437 | 231.8 | 53 / 0 |
| P620 Compatibility | Pine prototype | 12 / 648p | 29.80 / 38.30 | 5.87 | 844 / 1,420 | 249.4 | 54 / 344 |
| UHD 630 Mobile | Signal prototype | 1 / 648p | 28.48 / 37.39 | 26.62 | 135 / 1,076 | 255.5 | 43 / 219 |

The solo P620 runs sustain the 60 Hz display interval at the median. Forest GPU time more than doubles with the new foliage. On Intel the GPU occupies most of the 28.48 ms median frame. For this adapter, tune fern instance distance, cutout overdraw and shadow casters first. The crowded road comparison stays around 30 ms at the median. AI actors, camera frusta and desktop load vary across processes, so the lower crowded-scene draw count and small p95 differences should not be interpreted as a speedup. Phase 1 supplies the wider P620/UHD 630 capability comparison. The existing harness still emits shutdown RID/ObjectDB warnings after successful captures.

The study adds about 3.3 MiB of runtime source assets and shaders before Godot import. Nine shared 512 px ground maps cover the three surfaces. Each distributed foliage or frontage mesh uses one MultiMesh batch per type in the section. The detailed cabbage tree has 2,200 triangles, the branched pine 490, the fern 66 and the distant crossed tree cards six. The forest sample constructs 101 branched pines and 1,408 fern clumps. Per-batch counts and triangles are recorded in the run logs.

## Production work packages

1. **Street frontage kit.** Build three measured facade bays, entrance canopies, gates and garage details around the existing mapped footprint and roof rules. Review at least one bend and one side street against the Pine Hill footage, including a traverse of the junction with the hedge correction.
2. **Trail edge and plant kit.** Sculpt two additional native broadleaf silhouettes and irregular rock clusters. Fit the soil shoulder directly to the tread cross-section at sharp bends. Approve the near tree, fern and rock against the moving chase view.
3. **Chunked budgets.** Split the section-wide batches into route chunks, add camera-distance LOD and a low-tier shadow-caster budget, cache terrain lookup data, and repeat the Intel forest and 12-rider road measurements. Prioritise the forest's additional GPU time and the initial art build.
4. **Rider V2.** Author the fitted garment shell and visible hand/head/shoe replacements on the accepted contact skeleton. Gate integration on owner review at four angles, a continuous pedal cycle, hood and shoe contact, and the multiplayer crowd budget. [Rider design](evidence/graphics-v2-phase2/rider-design.md)
