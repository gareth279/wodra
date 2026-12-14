"""Bake a two-sided foliage card from the existing CC0 broadleaf. Run in Blender background."""
import bpy
from mathutils import Vector
from pathlib import Path
import sys

asset, destination = map(Path, sys.argv[sys.argv.index("--") + 1:])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(asset.resolve()))
points = [obj.matrix_world @ Vector(v) for obj in bpy.context.scene.objects
          if obj.type == "MESH" for v in obj.bound_box]
lo = Vector(map(min, zip(*points)))
hi = Vector(map(max, zip(*points)))
center = (lo + hi) / 2
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 8
scene.cycles.use_denoising = True
scene.render.film_transparent = True
scene.world = bpy.data.worlds.new("Overcast studio")
scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.7, .76, .85, 1)
bpy.ops.object.light_add(type="SUN", rotation=(.6, -.65, -.3))
bpy.context.object.data.energy = 2.8
bpy.ops.object.camera_add(location=center + Vector((0, -30, 0)))
camera = bpy.context.object
camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
camera.data.type = "ORTHO"
camera.data.ortho_scale = max(hi.x-lo.x, hi.z-lo.z)*1.03
scene.camera = camera
scene.render.resolution_x = scene.render.resolution_y = 640
scene.render.resolution_percentage = 100
scene.render.filepath = str(destination.resolve())
bpy.ops.render.render(write_still=True)
