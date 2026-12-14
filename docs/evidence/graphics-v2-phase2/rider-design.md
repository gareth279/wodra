# Rider V2 • design review

![Production cyclist seen from four directions at four pedal phases](rider-production.jpg)

All sixteen exposures use the current imported player, bicycle and cadence clip in Godot 4.8 RideScreen. Read across a row to inspect a pose, and down a column to inspect a contact through the cycle. The grey background and common lens make the negative space between limbs and bicycle legible.

## Fit study

The side view reads as a road cyclist. The saddle, hoods and pedals give the pose a convincing overall span. At the top of the stroke the jersey and bent thigh almost meet. From the rear, the broad, smooth band at the bib hem and the uniformly lit calves draw more attention than the back panels. From the front, the helmet and dark eye band carry almost the entire head silhouette. At three-quarter the fingers and hood merge into one shape.

| Feature | Sculpt and fit target | Review camera |
| --- | --- | --- |
| Body and posture | Preserve hip-to-saddle height and forefoot reach. Model a lean thigh taper, patella, calf belly and narrower Achilles. Give the shoulder blade and elbow separate planes. Keep a soft elbow and neutral wrist on the hoods. | Side at 0°, 90°, 180° and 270°. Check the compressed hip at top dead centre. |
| Kit | Shape the jersey around a forward-tilted torso, with a shorter front, longer back and shallow pocket volume. Use a curved side panel, narrow cuff, two or three low-amplitude tension folds behind the shoulder and a continuous leg gripper. | Rear and three-quarter. Cuff width and pocket openings should read at normal chase size. |
| Face and helmet | Sculpt the brow, cheek plane, jaw and ear around the existing head pivot. Keep a visible forehead margin, temple clearance and strap path below the ear. Use matte warm skin, a soft grazing highlight and a restrained darker occlusion at the helmet rim. | Front and three-quarter, with helmet on and off. |
| Hands and shoes | Wrap finger pads under the actual hood body. Separate thumb web and index finger. Match the shoe last to the pedal with a hard outsole, flexible upper and a shaped opening around the ankle. Keep cleat location and bilateral contact markers. | Hood close-up, heel from rear, shoe side at top and bottom of stroke. |

The side-on hood photograph gives a reference for elbow bend, wrist line and pelvis rotation. Team photography shows how a light jersey panel separates shoulder, sleeve and upper arm at riding distance. Both are external visual references. [Hood-position photograph](https://www.bicycling.com/skills-tips/a71095941/drops-vs-hoods-aerodynamics/) · [INEOS race photograph](https://www.ineosgrenadiers.com/news/big-day-out-for-connor-at-strade-bianche/)

## Reversible kit proof

![Petrol jersey, dark side panels, sleeve bands and graphite bibs on the production skeleton](rider-kit.jpg)

The proof adds a rest-pose coordinate channel to a private copy of the jersey and bib meshes. Dark petrol side panels, a narrow sleeve band and a second cloth roughness follow the existing skin weights. Compare the outer shoulder at 90° and the rear torso at 270°. The panel edge stays attached as the arms and thighs move. The proof tests how much tailoring reads on this base. Face, fingers, shoes and hip deformation still need authored meshes. The bright edge at some angles and the blocky sleeve-to-arm transition need a modelling pass before the kit goes into production.

## Production choice

| Approach | What carries over | Cost and decision |
| --- | --- | --- |
| Refine the MPFB body | Editable body topology, fit, action and contact tests | Best starting point for corrective sculpting of visible skin. The current mask-derived garment surfaces constrain pocket volume and cuff fit. |
| Adapt a redistributable character | A candidate such as Blender Studio's Snow offers a developed face, deformation controls and authored silhouette. Its CC BY terms require the stated credit. | New proportions, reweighting, helmet fit, fingers, outfits and baking back to Wodra's contact skeleton make this the highest-risk route. No Snow assets are in the prototype. [Asset and licence](https://studio.blender.org/characters/snow/v4/) |
| **Hybrid on the accepted skeleton** | Existing bicycle, scale, crank phase, hood/saddle/pedal markers and cadence sampling | Recommend a fitted garment shell and selective head, hand and shoe replacements on the existing bones. Rig and validate one cyclist before producing kit variants. |

Start with one neutral clay turntable, four pedal phases and both actual hood contacts. On acceptance, author the garment panels in Blender, transfer weights and bake cloth normals and a roughness atlas. Export a candidate GLB under a separate name. Replay the existing full-cycle contact checks and the matched RideScreen poses before considering a production swap. [Phase 1 rig and animation handoff](../../graphics-architecture-v2-assessment.md#rider-v2-handoff)
