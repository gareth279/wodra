# Pine Hill route attribution

This file records provenance for the production Pine Hill route package. Its canonical route ID is `pine-hill-test`; the ID is retained for existing geometry, effort-history and FIT compatibility.

- Route geometry and mapped features: © OpenStreetMap contributors, ODbL 1.0.
- Elevation terrain: AAM NZ and Otago Regional Council, Otago Dunedin and Mosgiel LiDAR DEM (2021), supplied through Toitū Te Whenua Land Information New Zealand, CC BY 4.0.
- Mature broadleaf tree source asset: Rico Cilliers / Poly Haven, Tree Small 02, CC0 1.0. The Wodra runtime mesh is a reduced derivative.
- Wodra-authored intersection geometry and scene assembly: Wodra, 2026.
- Fence texture: cropped from the route owner's video captured 3 November 2026, then rectified for a fence mesh. On 1 January 2027 NZDT, Gareth confirmed the footage is his and expressly approved public distribution of this cropped texture in Wodra. This approval applies to the cropped and rectified fence texture only; no separate or broader footage license is asserted. No raw video, GPS original, vehicle plate, person, or unredacted frame is included in this package.

The package's `runtime-assets` folder records and hashes the authored runtime assets; the matching assets are also included in the Wodra application PCK for `res://` references to resolve. The cropped fence texture `PineHillGiveWayIntersection_PineHillWeatheredFence_4k.jpg` has SHA-256 `95440ff94cb99a3200ced78d5c6016322fe60456bbc2f11ef6a4ea03ade317a9` in the packaged `assets-manifest.json`.
