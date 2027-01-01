# Asset sources and reproduction

## Runtime materials and sources

| Resource | Authoring source and rights | Runtime treatment |
| --- | --- | --- |
| Chipseal and worn paint grain | [Poly Haven Asphalt 04](https://polyhaven.com/a/asphalt_04), Sergej Majboroda and Jenelle van Heerden, CC0 | 512 px colour, OpenGL normal and packed AO/roughness/metal maps. Project at 4 m with a second low-frequency sample. Share with the concrete study at a different scale and contrast. |
| Trail tread, shoulder, soil and rock | [Poly Haven Forest Ground 04](https://polyhaven.com/a/forest_ground_04), Rob Tuytel and Rico Cilliers, CC0 | Three 512 px maps. Fit the 3.2 m source scale and continue it over the shoulder to the terrain. |
| Terrain and berm variation | [Poly Haven Aerial Grass Rock](https://polyhaven.com/a/aerial_grass_rock), CC0 | Three 512 px maps. Use a smaller, art-directed repeat for grass variation. |
| Daylight panorama | [Kloppenheim 06 Pure Sky](https://polyhaven.com/a/kloppenheim_06_puresky), Greg Zaal and Jarod Guest, CC0 | 1K HDR background with a directional sun and cool ambient fill. This is a lighting reference independent of route geography. |
| Broadleaf and clipped hedge | [Tree Small 02](https://polyhaven.com/a/tree_small_02), Rico Cilliers, CC0. The existing Wodra Pine Hill GLB supplies the editable bake input. | One transparent Blender bake. Use the whole crown and trunk for distant trees, and overlapping crown crops for dense hedges. |
| Forked cabbage tree, pine sprays, fern fronds, tussocks, fixtures, kit treatment | New Wodra authoring for this study. Wodra may distribute these outputs with the project. The hedge composite also uses the CC0 broadleaf bake. | One small vertex-coloured GLB, seeded foliage images, shared batched meshes and inline Godot materials. Source scripts are checked in. |
| Geography and observed scenery | Existing Wodra packages. Mapped geometry © OpenStreetMap contributors, ODbL 1.0. LINZ Otago LiDAR terrain attribution includes AAM NZ and Otago Regional Council, CC BY 4.0. | Authoritative route data is read-only. Proposed frontage, planting and timber detail are artistic inferences. Existing owner-supplied footage and fence imagery retain their original permissions. [Pine Hill attribution](../../../src/IndoorCycling.Game/Data/Routes/pine-hill-test.ATTRIBUTION.md) · [Signal Hill sources](../../signal-hill-mtb-mvp.md) |

Poly Haven permits redistribution and modification of its assets under CC0. The reference photographs and commercial-game screenshots linked in the direction and rider sheets stay with their publishers. [Poly Haven asset licence](https://polyhaven.com/license)

## Regenerate the art

From the checkout, use Python 3 with Pillow and Blender 5.2. The Python importer reads the public file manifests, verifies the downloaded bytes and downsamples three 1K material sets. All runtime inputs needed to ride the prototypes are committed. Each foliage batch is generated once from a repeatable seed.

```powershell
. .\tools\Enter-WodraDevelopmentEnvironment.ps1
$blender = 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe'
$assets = 'src/IndoorCycling.Game/Assets/World/VisualStudy'
python tools/modeling/import-study-surfaces.py
& $blender -b -P tools/modeling/bake-study-tree.py -- src/IndoorCycling.Game/Assets/World/PineHill/PineHillMatureBroadleaf.glb "$assets/broadleaf.png"
python tools/modeling/draw-study-foliage.py
& $blender -b -P tools/modeling/build-cabbage-tree.py
dotnet build src/IndoorCycling.Game -m:1 -p:EnableEpicOnlineServices=false -p:NuGetAudit=false
& $env:GODOT_PATH --headless --path src/IndoorCycling.Game --import
```

## Ride and measure

The Phase 1 runner launches the real RideScreen with isolated settings and its dummy trainer. Use a short disposable output path to keep nested Windows shader-cache paths manageable. The Pine Hill package resolves from the checked-out route directory.

```powershell
. .\tools\Enter-WodraDevelopmentEnvironment.ps1
$env:WODRA_PACKAGED_ROUTES_DIR = (Resolve-Path routes/user-packages).Path
$out = Join-Path $env:WODRA_TEMP_ROOT 'visual-review'
New-Item -ItemType Directory -Force $out | Out-Null
$review = @{
    GodotExe = $env:GODOT_PATH; Method = 'gl_compatibility'; Driver = 'opengl3'
    Camera = 'GameplayRefined'; Window = '1920x1080'; VisibleRiders = 1
    PowerWkg = 4; ClipFrames = 60; OutputRoot = $out; VisualStudy = 'prototype'
}
./tools/Run-GraphicsArchitectureV2.ps1 @review -Route pine-hill-test -StartDistance 195
./tools/Run-GraphicsArchitectureV2.ps1 @review -Route signal-hill-big-easy-mtb -StartDistance 45
```

Add `-Explore` to a prototype invocation to keep the live ride open after sampling and use the normal ride controls. Close the review window to end the isolated session.

For a matched performance control set `VisualStudy='production'` and `ClipFrames=0`. To run Mobile, set `Method='mobile'`, `Driver='vulkan'` and pass `-GpuIndex 0` (P620) or `1` (UHD 630 on this workstation). The 12-rider workload uses Pine Hill, 270 m start and 1152×648. The runner verifies the active renderer and output size. Screenshots and motion capture occur outside the 12-second animated sampling interval. The presentation materials cover shared visible route meshes. Extra placement is confined to the two study sections. The environment lives only for the review process.

For the rider matrix, use a separate disposable profile in the same scoped PowerShell session.

```powershell
$riderRoot = Join-Path $env:WODRA_TEMP_ROOT 'rider-design'
$env:APPDATA = Join-Path $riderRoot 'app'
$env:LOCALAPPDATA = Join-Path $riderRoot 'local'
$env:WODRA_REVIEW_ROOT = $riderRoot
$env:WODRA_VISUAL_REVIEW_OUTPUT = Join-Path $riderRoot 'plates'
$env:WODRA_VISUAL_REVIEW_RESOLUTION = '1280x720'
New-Item -ItemType Directory -Force $env:APPDATA,$env:LOCALAPPDATA,$env:WODRA_VISUAL_REVIEW_OUTPUT | Out-Null
& $env:GODOT_PATH --headless --path src/IndoorCycling.Game --script res://Tests/VerifyReviewUserData.gd
if ($LASTEXITCODE -ne 0) { throw 'User-data isolation failed' }
& $env:GODOT_PATH --path src/IndoorCycling.Game --scene res://Tests/RiderFinishingSceneReviewTest.tscn -- --require-userdata-under $riderRoot --rider-design-study
```
