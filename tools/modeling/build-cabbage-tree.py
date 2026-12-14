"""Author a normalized, vertex-coloured ti kouka garden silhouette. Run with blender -b -P."""
import bpy
from math import cos, sin, tau
from mathutils import Vector
from pathlib import Path
from random import Random

bpy.ops.wm.read_factory_settings(use_empty=True)
rng = Random(194)
vertices, faces, colors = [], [], []

def face(points, color):
    start = len(vertices)
    vertices.extend(points)
    faces.append(tuple(range(start, len(vertices))))
    colors.extend([(*color, 1)] * len(points))

def stem(start, end, r0, r1):
    axis = (end - start).normalized()
    cross = axis.cross(Vector((0, 1, 0))).normalized()
    side = axis.cross(cross)
    for i in range(8):
        u = cross*cos(tau*i/8) + side*sin(tau*i/8)
        v = cross*cos(tau*(i+1)/8) + side*sin(tau*(i+1)/8)
        shade = rng.uniform(.75, 1.1)
        face([start + u*r0, start + v*r0, end + v*r1, end + u*r1],
             tuple(shade*n for n in (.23,.20,.15)))

fork = Vector((.01,0,.46))
stem(Vector((0,0,0)), fork, .04, .026)
for dx,dy,h in ((-.13,.05,.74),(.12,.035,.90),(.05,-.14,.67)):
    crown = Vector((dx,dy,h))
    stem(fork,crown,.023,.014)
    for leaf in range(89):
        age=leaf/89
        angle=leaf*2.39996+rng.uniform(-.09,.09)
        radial=Vector((cos(angle),sin(angle),0))
        cross=Vector((-sin(angle),cos(angle),0))
        spread=.1+.18*sin(age*2.8)
        rise=.23*(1-age)
        hang=.27*age*age
        width=rng.uniform(.006,.012)
        shade=rng.uniform(.70,1.21)
        color=(.21,.29,.13) if age<.78 else (.33,.28,.18)
        prev=None
        for t in (0,.25,.57,.83,1):
            mid=crown+radial*spread*t+Vector((0,0,rise*t-hang*t*t))
            edge=cross*(width*(1-t)**.58)
            strip=(mid-edge,mid+edge)
            if prev: face([prev[0],prev[1],strip[1],strip[0]],tuple(shade*c for c in color))
            prev=strip

mesh=bpy.data.meshes.new("Cordyline")
mesh.from_pydata(vertices,[],faces)
mesh.update()
attrib=mesh.color_attributes.new(name="Color",type="FLOAT_COLOR",domain="POINT")
for element,color in zip(attrib.data,colors): element.color=color
obj=bpy.data.objects.new("Garden cabbage tree",mesh)
bpy.context.collection.objects.link(obj)
mat=bpy.data.materials.new("Leaf and bark")
mat.use_nodes=True
principled=mat.node_tree.nodes.get("Principled BSDF")
attribute=mat.node_tree.nodes.new("ShaderNodeVertexColor")
attribute.layer_name="Color"
mat.node_tree.links.new(attribute.outputs["Color"],principled.inputs["Base Color"])
principled.inputs["Roughness"].default_value=.88
mesh.materials.append(mat)
target=Path(__file__).resolve().parents[2]/"src/IndoorCycling.Game/Assets/World/VisualStudy/cabbage-tree.glb"
bpy.ops.export_scene.gltf(filepath=str(target),export_format="GLB",export_yup=True)
