"""Create compact, texture-preserving WODRA LOD nodes from a CC0 Quaternius tree.

Run with Blender in background mode and pass source GLB plus destination GLB
after ``--``. The source is imported into a fresh scene and is never modified.
"""

from pathlib import Path
import sys

import bpy


args = sys.argv[sys.argv.index("--") + 1:]
if len(args) != 2:
    raise SystemExit("usage: -- <source.glb> <destination.glb>")

source, destination = map(Path, args)
destination.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(source.resolve()))
source_meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
if not source_meshes:
    raise RuntimeError(f"No tree mesh found in {source}")
source_tree = max(source_meshes, key=lambda obj: len(obj.data.polygons))
source_triangles = sum(max(0, len(poly.vertices) - 2) for poly in source_tree.data.polygons)

# Shared 512 px maps retain the source atlas style while keeping the pilot
# textures practical on modest hardware.
for image in bpy.data.images:
    if image.has_data and max(image.size) > 512:
        scale = 512 / max(image.size)
        image.scale(max(1, round(image.size[0] * scale)),
                    max(1, round(image.size[1] * scale)))
        image.update()

# Keep the source silhouette at rider distance, then reduce geometry smoothly
# for the medium and far bands. Reduce material surfaces separately so the
# Far tier cannot lose its leaf material when bark and foliage share vertices.
lods = (("Near", 1.0), ("Medium", 0.22), ("Far", 0.08))
lod_objects = []
for tier, ratio in lods:
    tree = source_tree.copy()
    tree.data = source_tree.data.copy()
    tree.name = f"WodraTree{tier}"
    bpy.context.collection.objects.link(tree)
    if ratio < 1.0:
        bpy.ops.object.select_all(action="DESELECT")
        tree.select_set(True)
        bpy.context.view_layer.objects.active = tree
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        objects_before_split = set(bpy.data.objects)
        bpy.ops.mesh.separate(type="MATERIAL")
        bpy.ops.object.mode_set(mode="OBJECT")
        pieces = [tree] + [obj for obj in bpy.data.objects
                           if obj not in objects_before_split and obj.type == "MESH"]
        for piece in pieces:
            bpy.ops.object.select_all(action="DESELECT")
            piece.select_set(True)
            bpy.context.view_layer.objects.active = piece
            modifier = piece.modifiers.new(f"WODRA {tier.lower()} material budget", "DECIMATE")
            modifier.decimate_type = "COLLAPSE"
            modifier.ratio = ratio
            modifier.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        bpy.ops.object.select_all(action="DESELECT")
        for piece in pieces:
            piece.select_set(True)
        bpy.context.view_layer.objects.active = pieces[0]
        bpy.ops.object.join()
        tree = bpy.context.view_layer.objects.active
        tree.name = f"WodraTree{tier}"
    triangles = sum(max(0, len(poly.vertices) - 2) for poly in tree.data.polygons)
    source_materials = {poly.material_index for poly in source_tree.data.polygons}
    output_materials = {poly.material_index for poly in tree.data.polygons}
    if len(output_materials) < len(source_materials):
        raise RuntimeError(f"{tier} LOD lost a source material: "
                           f"source={len(source_materials)} output={len(output_materials)}")
    lod_objects.append(tree)
    print(f"tier={tier.lower()} ratio={ratio:.3f} triangles={triangles} "
          f"materials={len(output_materials)}")

for obj in source_meshes:
    bpy.data.objects.remove(obj, do_unlink=True)
bpy.ops.object.select_all(action="DESELECT")
for tree in lod_objects:
    tree.select_set(True)
bpy.context.view_layer.objects.active = lod_objects[0]
bpy.ops.export_scene.gltf(
    filepath=str(destination.resolve()),
    export_format="GLB",
    use_selection=True,
    export_apply=True,
    export_cameras=False,
    export_lights=False,
    export_materials="EXPORT",
    export_image_format="AUTO",
    export_texcoords=True,
    export_normals=True,
    export_tangents=False,
    export_yup=True,
)
print(f"source={source.name} source_triangles={source_triangles} output={destination}")
