"""Render corsair_v2 baseline to see what the 'almost done' version looks like"""
import bpy, math, mathutils, os

GLB = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\aircraft_corsair_v2.glb"
OUT = r"C:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output\render_corsair_v2_baseline.png"

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
bpy.ops.import_scene.gltf(filepath=GLB)

obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
min_v = mathutils.Vector((1e9,1e9,1e9))
max_v = mathutils.Vector((-1e9,-1e9,-1e9))
for obj in obs:
    for corner in obj.bound_box:
        wc = obj.matrix_world @ mathutils.Vector(corner)
        for i in range(3):
            min_v[i] = min(min_v[i], wc[i])
            max_v[i] = max(max_v[i], wc[i])

center = (min_v + max_v) / 2
diag = (max_v - min_v).length

# Print model info
total_verts = sum(len(o.data.vertices) for o in obs)
total_faces = sum(len(o.data.polygons) for o in obs)
total_mats = sum(len(o.data.materials) for o in obs)
print(f"CORSAIR_V2 BASELINE:")
print(f"  Objects: {len(obs)}")
print(f"  Vertices: {total_verts}")
print(f"  Faces: {total_faces}")
print(f"  Materials: {total_mats}")
print(f"  Bounds: {min_v} to {max_v}")
print(f"  Diagonal: {diag:.2f}m")
for o in obs:
    print(f"  Object '{o.name}': {len(o.data.vertices)} verts, {len(o.data.materials)} mats")

cam_dist = diag * 0.9
elev, azim = math.radians(25), math.radians(55)
cam_loc = (center.x + cam_dist*math.cos(elev)*math.sin(azim),
           center.y + cam_dist*math.cos(elev)*math.cos(azim),
           center.z + cam_dist*math.sin(elev))
bpy.ops.object.camera_add(location=cam_loc)
cam = bpy.context.active_object
direction = center - mathutils.Vector(cam_loc)
cam.rotation_euler = direction.to_track_quat('-Z','Y').to_euler()
cam.data.type = 'ORTHO'
cam.data.ortho_scale = diag * 0.65
cam.data.clip_end = cam_dist * 3
bpy.context.scene.camera = cam

try: bpy.context.scene.render.engine = 'BLENDER_EEVEE_NEXT'
except: bpy.context.scene.render.engine = 'BLENDER_EEVEE'

bpy.ops.object.light_add(type='SUN', location=(50,50,100))
sun = bpy.context.active_object
sun.data.energy = 3.5
sun.rotation_euler = (math.radians(45), math.radians(15), math.radians(-30))

world = bpy.context.scene.world or bpy.data.worlds.new("World")
bpy.context.scene.world = world
world.use_nodes = True
world.node_tree.nodes.clear()
bg = world.node_tree.nodes.new(type='ShaderNodeBackground')
bg.inputs[0].default_value = (0.15, 0.35, 0.60, 1.0)
output = world.node_tree.nodes.new(type='ShaderNodeOutputWorld')
world.node_tree.links.new(bg.outputs[0], output.inputs[0])

bpy.context.scene.render.resolution_x = 1920
bpy.context.scene.render.resolution_y = 1080
bpy.context.scene.render.filepath = OUT
bpy.ops.render.render(write_still=True)
print(f"RENDER_OK: {OUT}")
