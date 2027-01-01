# Pine Hill route Alpha.105 readiness

## Route promotion

Alpha.105 includes Pine Hill in the normal route selector and Alpha route bundle. It is listed as a nonexperimental route with canonical ID `pine-hill-test`, display name **Pine Hill, Dunedin**, loop type, road discipline, mapped route preview, elevation profile, 1,322.354 m chainage and about 27.18 m positive ascent. The route's existing closed geometry, scenery sidecars, authored scene assets, loop policy and shared Graphics V2 integration remain in place.

The route sidecars are embedded in the game assembly. The regular Alpha route bundle copies all eight JSON sidecars, attribution, an asset manifest and hashed copies of the authored GLBs/texture. Godot's Windows PCK export uses `all_resources`, which carries the authored assets and their embedded GLB dependencies. The production RideScreen test runs without a user-installed Pine Hill package and with developer mode disabled in the catalogue review.

## Route-loading lifecycle

Start Ride shows a route-loading screen with the selected route, distance, ascent, map/elevation preview and current construction stage. Progress remains indeterminate because the stages do not expose reliable percentage work units. The UI receives frames between terrain chunks and bounded building, vegetation and street batches; terrain mesh data is built on a worker thread, while Godot nodes and meshes remain on the main thread. Cancel returns to route selection. A failed route load leaves an error message and a route-selection recovery action.

The lifecycle log includes `ride_start_clicked`, `route_loading_screen_presented`, per-stage start/completion events, `visual_route_loaded`, `route_scene_ready`, `ride_simulation_started`, `ride_fit_recording_started` and `ride_first_playable_frame_presented`. The loading completion record carries total duration, peak process working set and worst wall-frame gap. The ride timer, trainer simulation and FIT recorder start only after the route scene is ready.

The Alpha.104 physical test recorded 16.0 s for visual route construction, a first debug snapshot 27.8 s after Start Ride, and a 27.4 s maximum wall frame. Alpha.105 results and test conditions are in the [route-loading evidence](evidence/alpha105-route-loading.md) and [release notes](../release-notes/v0.1.0-alpha.105.md). The evidence labels route, cold/warm state, graphics profile and hardware; simulated trainer telemetry is not physical trainer validation.

## Provenance and known limits

Route geometry and mapped features are © OpenStreetMap contributors, ODbL 1.0. Elevation is based on the New Zealand Contour-Interpolated 8 m DEM, Geographx / Toitū Te Whenua Land Information New Zealand, CC BY 4.0. The reduced mature-tree mesh derives from Poly Haven's *Tree Small 02*, CC0 1.0. The footage owner approved public distribution in Wodra of the cropped, rectified fence texture on 1 January 2027 NZDT. The approval covers that derived texture only and is documented in the [route attribution file](../src/IndoorCycling.Game/Data/Routes/pine-hill-test.ATTRIBUTION.md). The Alpha.105 pull request prepares the route and does not publish a release.

Residential building style, species, road width and several roadside placements remain approximate. The source capture has no calibrated camera intrinsics or surveyed object locations. Historical image comparisons and the earlier 1.68 km point-to-point prototype are documented in [the intersection review](pine-hill-intersection-visual-review.md); they predate the current closed-loop route data. Current loop and scenery validation evidence is in [the loop ride report](evidence/pine-hill-loop/README.md).
