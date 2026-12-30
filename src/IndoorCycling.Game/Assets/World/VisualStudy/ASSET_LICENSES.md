# Environmental texture and lighting provenance

The pilot uses the following redistributed Poly Haven source assets. Poly Haven lists its HDRIs, textures and models as CC0; attribution is not required. WODRA records the creators and sources for review and courtesy credit.

| Asset files | Source and author(s) | Licence | Use and modifications |
|---|---|---|---|
| `aerial_grass_rock-color.jpg`, `aerial_grass_rock-normal.jpg`, `aerial_grass_rock-arm.jpg` | [Aerial Grass Rock](https://polyhaven.com/a/aerial_grass_rock), Rob Tuytel | CC0 | Existing shared verge/terrain detail and trail-edge source. Original maps are unchanged; shaders apply biome tint and scale. |
| `forest_ground_04-color.jpg`, `forest_ground_04-normal.jpg`, `forest_ground_04-arm.jpg` | [Forest Ground 04](https://polyhaven.com/a/forest_ground_04), photography and processing by Rob Tuytel, minor adjustment by Rico Cilliers | CC0 | Existing shared ground material and fallback forest-floor detail. Original maps are unchanged; shader sampling and tint provide the pilot blend. |
| `asphalt_04-color.jpg`, `asphalt_04-normal.jpg`, `asphalt_04-arm.jpg` | [Asphalt 04](https://polyhaven.com/a/asphalt_04), photography by Sergej Majboroda, processing by Jenelle van Heerden | CC0 | Existing road, trail and ground-detail source. Original maps are unchanged. |
| `forrest_ground_01-diff.jpg` | [Forest Ground 01](https://polyhaven.com/a/forrest_ground_01), Rob Tuytel | CC0 | Added woodland forest-floor colour detail. The source image is unchanged; WODRA's terrain shader blends and tints it by mapped canopy/forest masks. |
| `rocky_terrain_02-diff.jpg` | [Rocky Terrain 02](https://polyhaven.com/a/rocky_terrain_02), Amal Kumar | CC0 | Added Central Otago exposed-soil colour detail. The pilot shader samples this diffuse map only for the terrain's soil/gravel layer; the aerial grass-rock source supplies its normal and ARM maps. The source image is unchanged. |
| `withered_grass-diff.jpg` | [Withered Grass](https://polyhaven.com/a/withered_grass), Charlotte Baglioni | CC0 | Added Central Otago straw-coloured ground detail. The source diffuse image is unchanged; Medium and High blend it into the dryland terrain at different scales and strengths. |
| `kloppenheim_06.hdr` | [Kloppenheim 06](https://polyhaven.com/a/kloppenheim_06), Greg Zaal | CC0 | Existing shared ambient panorama. WODRA uses it as low-energy environment fill; the file is unchanged. |

The `*-arm.jpg` maps are source ambient-occlusion/roughness/metalness packs. These terrain materials sample them through the project shader's material path where configured; they are not separately modified. No source maps were repainted or redistributed in another format. `sparse_grass-diff.jpg` (Sparse Grass, Amal Kumar, Poly Haven CC0) was evaluated as a damp, brown-green surface but is not referenced by runtime materials.
