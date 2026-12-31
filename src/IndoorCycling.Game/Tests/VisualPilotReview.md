# Rider and bike visual pilot

The enhanced road presentation is the default for ordinary rides. Route
discipline selects the enhanced MTB presentation for MountainBike routes, so
Signal Hill and the XC skills route do not need a developer setting. With
`WODRA_VISUAL_PILOT` unset, normal RideScreen uses route discipline. For
diagnosis only, set it to `road`, `mtb`, or `legacy` to force one presentation
for all visible riders.

## Review on Windows

From a complete checkout in a fresh PowerShell with Godot 4.8 .NET on PATH,
after the usual asset import:

```powershell
. ./tools/Enter-WodraDevelopmentEnvironment.ps1
Set-Location src/IndoorCycling.Game
dotnet build IndoorCycling.Game.csproj
$env:WODRA_REVIEW_DIR = Join-Path $env:TEMP WodraVisualPilot
Remove-Item Env:WODRA_VISUAL_PILOT -ErrorAction SilentlyContinue
godot --resolution 800x600 --rendering-method gl_compatibility Tests/VisualPilotReview.tscn
if ($LASTEXITCODE) { throw "Default road review failed" }
foreach ($mode in 'legacy','road','mtb') {
    $env:WODRA_VISUAL_PILOT = $mode
    godot --resolution 800x600 --rendering-method gl_compatibility Tests/VisualPilotReview.tscn
    if ($LASTEXITCODE) { throw "Review failed for $mode" }
}
Remove-Item Env:WODRA_VISUAL_PILOT -ErrorAction SilentlyContinue
godot Tests/RiderBikePreview.tscn -- --capture-preview
godot
Remove-Item Env:WODRA_REVIEW_DIR
```

The direct `godot` launch after the review loop uses route-discipline selection
when RideScreen has an active route. With no selected route, its direct rider
review defaults to Road. The loop confirms the explicit diagnostic overrides.
Review captures 0–4 are side, rear oblique, front oblique, bib and cockpit
at 45 degrees. Captures 5–7 repeat the bib at 135, 225 and 315 degrees.
Exit codes 1–4 indicate fallback model, write failure, pause drift or motion
and contact check failure. For integration use the combined patch against
ab49bd0 with git apply --check followed by git apply in a fresh worktree.

## Sources and design

Existing WodraCyclist, RiderGarments and CyclingHelmetRigid imports stay
in the repository under their existing terms (THIRD_PARTY_NOTICES.txt and
tools/modeling). This patch contains no imported models or textures.
The original procedural additions are the bind-space jersey pattern, seat
arc and weight adjustment, frame, fork, bars, tyres and chain runs.
The default importer, bike profile, trainer, simulation and camera logic
remain in use. Production RideWorldView selects presentation from route
discipline for the local rider, AI riders, pacers, ghosts and remote riders.
The process-wide override is optional and diagnostic only.

Both variants hide RoadBikeStatic because it combines the fixed fork with
small drivetrain parts. The pilot approximates the chain and omits some
hardware. The road frame, drop bars and rider fit are retained. The MTB
has a sloping hardtail frame, 1.147 m axle spacing, 754 mm bar, raised
torso and analytic two-link arm fit. The seated pelvis and lower body keep
the baked saddle and pedal contacts. The shared steerer follows bounded
lean while the wheel spins in its own coordinates. No suspension travel
or new steering inputs are simulated. Two cached meshes per discipline
batch tubes by material. Hidden imported meshes still use memory.

## Isolated Linux check

Godot 4.8 .NET, OpenGL compatibility, Mesa llvmpipe, 800 by 600.
The temporary net10.0 project used the production cyclist, garment, lane,
visual input and animation math sources, RiderState, pose declarations
from VisualRoute.cs and the three production model imports. The review
scene uses studio lighting and fixed cameras. Visible counts use full
mesh faces and surface counts, without renderer LOD, culling or batching.

| Mode | Nodes | Visible surfaces | Visible triangles |
|---|---:|---:|---:|
| Alpha.100 | 43 | 57 | 1,018,666 |
| Road | 47 | 49 | 735,185 |
| MTB | 49 | 46 | 490,346 |

The 72 updates at 60 Hz check pause, wheel and crank advance, steering
direction change magnitude, fork and hub parenting and the MTB second
metacarpal to grip centre distance (40 mm tolerance). This marker is
inside the hand. It cannot certify finger contact. Road fingers keep the
baked hood pose, with slight possible slip in a turn. A small lower bib
fold and a speck below the imported rear wheel remain visible.

Windows CsWinRT generation prevented a Linux game build. Check RideScreen,
the existing RiderBikePreview, real chase framing on bends and climbs,
hand and saddle fit across cadence, AI animation sampling, CPU and GPU
frame times, memory and load on representative Windows hardware before
integration. Triangle counts cannot establish frame rate or IK cost.

## Pass 3 review

The new ride captures use the production ChaseCamera in GameplayRefined
mode, in the isolated studio without route obstructions or HUD. The phone
sheet crops all three modes identically. Crank angles are 45, 135, 225 and
315 degrees. The eight pre-existing baseline PNGs matched the previous
review byte for byte. No extra rendered surfaces, nodes or triangles were
introduced by the seat shading, cuff or underlayer changes.

VisualPilotContacts samples both hands and both shoes every five crank
degrees. Road and MTB each use five steering settings spanning -0.045 to
+0.045 radians and baseline uses straight bars. The test CPU-skins weighted
hand vertices against outer cockpit triangles and stops searching when
one vertex is within 1 mm per hand. The worst witnessed gaps were 0.76 mm
baseline, 0.99 mm road and 1.00 mm MTB. This establishes proximity, not
finger wrap, contact pressure or absence of clipping. The imported shoes
split the outsole across two material groups. A vertical ray through a
central upper pedal vertex checks both groups. The measured signed range
was -6.49 to +7.93 mm for all modes, within the 12 mm authoring tolerance
in tools/modeling/retarget_pedals_163.py. Negative means overlap. A single
platform sample does not establish clearance across the entire sole.

The leg animation and saddle pose were retained given matching baseline
clearance. The inspection sweep runs only after the screenshots and motion
checks. It is deliberately CPU intensive and never runs during a ride.
A faint lower fabric fold remains in close-up. The Windows checks above
are still required.

## Pass 4 clothing study

The fitted road jersey and trail top are cut from the existing skinned
jersey shell at the cuff mask boundary. New bind-space ease, folds, dropped
hems and rear pocket relief move with the original skin. Pocket dividers,
piping and panel transitions use shader shading. The MTB seat uses the
existing shorts topology with extra room over the hips, and two tapered,
turned-under thigh shells share a single new skinned surface. These are
procedural garments, without cloth simulation or external assets.

Each mode now also saves rear, side and back views at 45, 135, 225 and
315 degrees. The phone comparison uses the same camera and crops for
both passes. For a pass 3 comparison use e395443 with the pass 4 capture
loop in VisualPilotReview.cs and the pass 3 VisualPilotContacts.cs.

| Mode | Nodes | Visible surfaces | Visible triangles |
|---|---:|---:|---:|
| Alpha.100 | 43 | 57 | 1,018,666 |
| Road | 47 | 49 | 735,058 |
| MTB | 49 | 47 | 490,795 |

The tighter cut removes 127 triangles from both jerseys. The two MTB
legs add 576 triangles and one surface. Counts are geometry proxies,
not timings. All twelve prior baseline images were byte-identical.
Contact results matched pass 3. At five-degree intervals the MTB outer
leg edges registered zero saddle intersections. Minimum sampled distance
to either knee centre was 138 mm and the lowest sampled vertex cleared
the upper bound of a 200 mm crank sweep by 276 mm. These checks cover
the new leg shells only. They do not guarantee continuous clearance of
all surfaces or exclude small overlaps at the seat, cuff or waistband.
Windows ride validation and performance review remain outstanding.

## Pass 5 helmet recovery

The pilot replaces the supplied rigid helmet with an original procedural mesh
attached directly to the head bone. Dimensions are in millimetres in the
Alpha.100 head frame. The shell ribs, recessed liner, MTB peak, two side
sliders and under-chin clasp are static geometry. The slider detail is visual.
The original purple/blue option uses a solid purple finish in pilot mode.

Side, front, rear-quarter and chin frames use a temporary fill light. It is
disabled for the production chase camera captures. The review tests helmet
triangle edges against CPU-skinned Human triangles every five crank degrees.
This discrete test cannot establish continuous collision freedom. Compare
against the preceding clothing pass by using its sources with the new
VisualPilotReview.cs camera loop. Full Windows ride testing remains needed.
