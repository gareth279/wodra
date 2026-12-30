# Runtime vegetation asset inventory

## Quaternius tree LODs

The five prepared tree scenes in this folder are based on Quaternius's [Stylized Nature MegaKit](https://quaternius.com/packs/stylizednaturemegakit.html), with the source models distributed through the [Poly Pizza bundle](https://poly.pizza/bundle/Stylized-Nature-MegaKit-T34GZFA0fm).

- **Author:** Quaternius.
- **Licence:** CC0 1.0 Universal. Attribution is not required; WODRA records the creator and source as courtesy credit.
- **Source model IDs:** broadleaf `QVOop92WmG`, `YWjGDJ9F7g`, `qZtx0AHhcy`; conifer `rfnxJv0Rqa`, `igSu0cPoBz`.
- **Source GLBs and textures:** unchanged.
- **WODRA modifications:** generated named Near, Medium and Far mesh nodes; runtime applies muted instance/material tint, adjusts bark width, and uses two-sided alpha scissor for the leaf maps.
- **Generation:** `tools/modeling/prepare_quaternius_tree_lods.py` imports each source GLB, duplicates the source meshes, runs Blender Decimate at 1.0, 0.32 and 0.16 separately for bark and foliage, then exports the three named nodes. The script checks the material count in every tier.

## Original WODRA vegetation

Trees, shrubs, ferns, flax, tussock, dry grass, rocks, fallen timber and distant vegetation masses authored by WODRA use procedural meshes and project-authored palettes. Their variant, size, orientation and cluster choices are deterministic. These assets have no third-party dependency.

## Textures

The redistributed CC0 ground texture sources, authors, modifications and runtime uses are recorded in [`../VisualStudy/ASSET_LICENSES.md`](../VisualStudy/ASSET_LICENSES.md). No commercial asset dependency is used by the two reference environments.
