# Pine Hill route

Pine Hill is a first-class Dunedin road route in Alpha.105. The catalogue keeps its canonical ID, `pine-hill-test`, so saved efforts, FIT files and existing route references continue to match. The selector displays it as **Pine Hill, Dunedin**.

## Route data

The route is a closed loop with 1,322.354 m of mapped chainage and about 27.18 m of positive ascent. It uses the existing mapped centreline, elevations, exact lap seam and loop behavior. Promotion changes catalogue visibility and packaging; it does not alter route geometry or physics. Its route preview and elevation profile are generated from the same route definition used by the ride world.

The route points and OSM/LINZ sidecars are embedded under `src/IndoorCycling.Game/Data/Routes`. Alpha packaging includes them in the normal route bundle without a developer setting, special launch argument or user-installed package. The authored intersection and mature-tree GLBs remain in `src/IndoorCycling.Game/Assets/World/PineHill`; the Windows export includes their `res://` dependencies in the application PCK, and the Alpha route package carries hashed runtime asset copies.

Mapped geometry and features are © OpenStreetMap contributors, ODbL 1.0. Elevation uses the New Zealand Contour-Interpolated 8 m DEM from Geographx and Toitū Te Whenua Land Information New Zealand, CC BY 4.0. The mature broadleaf source model is Rico Cilliers / Poly Haven, *Tree Small 02*, CC0 1.0; the reduced runtime model is a derivative. Wodra authored the intersection scene assembly.

The fence texture comes from footage supplied by the route owner. The route bundle includes no video, GPS source track, unredacted frame or private ride recording. The texture does not carry a separate public license; public release of it still requires the footage owner's approval. This provenance limitation is recorded in [the route attribution file](../src/IndoorCycling.Game/Data/Routes/pine-hill-test.ATTRIBUTION.md).

## Scenery and limitations

The route retains its OSM building, landmark, street-furniture, street, terrain and vegetation sidecars, plus the existing route-relative observations and authored models. The Blender-authored intersection contains a house, boarded fence, pole, give-way sign, kerb ramp and garden details. The two mature-tree observations use the existing reduced Poly Haven model. Shared Graphics V2 scenery remains in place.

The road ribbon uses Wodra's documented 7 m rendering fallback because the source map does not provide surveyed width. Residential styles and tree species are visual estimates; the 8 m DEM does not resolve small retaining walls, garden banks or individual roadside details. The authored scene is a local visual approximation and does not change route centerline, elevation or steering geometry. See the historical [intersection visual review](pine-hill-intersection-visual-review.md) and [loop ride evidence](evidence/pine-hill-loop/README.md) for the prior capture comparisons and three-lap FIT review.

## Validation

`IndoorCycling.VisualRoute.Tests` checks the canonical ID, catalogue metadata, route fingerprint, closed seam, elevation profile and scenery sidecars. The production RideScreen review checks that the route appears with developer mode disabled, loads from a clean catalogue, displays its map/elevation preview, and keeps AI, trainer control, lap HUD and FIT behavior on the normal ride path. Alpha.105 loading diagnostics record the clicked event, first loading-screen presentation, each route construction stage, scene readiness, first playable rendered frame, simulation/FIT start, peak working set and worst loading-frame stall.
