
import bpy, os, math, mathutils

MODEL_DIR = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
OUT_PATH = r"C:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output\fighter\render_fighter_beam.png"
AZIM = 90
ELEV = 25

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)

clear_scene()

glb = os.path.join(MODEL_DIR, "aircraft_fighter_v8.glb")
if not os.path.exists(glb):
    print("SKIP: no model found for fighter")
    quit()

bpy.ops.import_scene.gltf(filepath=glb)
obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']

# Bounds
min_v = mathutils.Vector((1e9,1e9,1e9))
max_v = mathutils.Vector((-1e9,-1e9,-1e9))
for obj in obs:
    for corner in obj.bound_box:
        wc = obj.matrix_world @ mathutils.Vector(corner)
        for i in range(3):
            min_v[i] = min(min_v[i], wc[i])
            max_v[i] = max(max_v[i], wc[i])
center = (min_v + max_v) / 2
size = max_v - min_v
diag = size.length

# Camera
cam_dist = diag * 0.9
elev = math.radians(ELEV)
azim = math.radians(AZIM)
cam_x = center.x + cam_dist * math.cos(elev) * math.sin(azim)
cam_y = center.y + cam_dist * math.cos(elev) * math.cos(azim)
cam_z = center.z + cam_dist * math.sin(elev)
bpy.ops.object.camera_add(location=(cam_x, cam_y, cam_z))
cam = bpy.context.active_object
direction = center - mathutils.Vector((cam_x, cam_y, cam_z))
rot_quat = direction.to_track_quat('-Z', 'Y')
cam.rotation_euler = rot_quat.to_euler()
cam.data.type = 'ORTHO'
cam.data.ortho_scale = diag * 0.65
cam.data.clip_start = 0.1
cam.data.clip_end = cam_dist * 3
bpy.context.scene.camera = cam

# EEVEE
try:
    bpy.context.scene.render.engine = 'BLENDER_EEVEE_NEXT'
except:
    bpy.context.scene.render.engine = 'BLENDER_EEVEE'

# Sun lighting
bpy.ops.object.light_add(type='SUN', location=(50, 50, 100))
sun = bpy.context.active_object
sun.data.energy = 3.0
sun.rotation_euler = (math.radians(45), math.radians(15), math.radians(-30))
bpy.ops.object.light_add(type='SUN', location=(-50, -30, 60))
fill = bpy.context.active_object
fill.data.energy = 1.0
fill.rotation_euler = (math.radians(55), math.radians(-20), math.radians(150))

# World
world = bpy.context.scene.world or bpy.data.worlds.new("World")
bpy.context.scene.world = world
world.use_nodes = True
world.node_tree.nodes.clear()
bg = world.node_tree.nodes.new(type='ShaderNodeBackground')
bg.inputs[0].default_value = (0.12, 0.28, 0.50, 1.0)
bg.inputs[1].default_value = 1.0
output = world.node_tree.nodes.new(type='ShaderNodeOutputWorld')
world.node_tree.links.new(bg.outputs[0], output.inputs[0])

# Render
bpy.context.scene.render.resolution_x = 1920
bpy.context.scene.render.resolution_y = 1080
bpy.context.scene.render.filepath = OUT_PATH
try:
    bpy.context.scene.eevee.taa_render_samples = 64
except:
    pass
bpy.ops.render.render(write_still=True)
print(f"SCULPTOR_RENDER_OK: {OUT_PATH}")
