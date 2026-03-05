"""Render all 3 aircraft for review — Claude Opus 4.6"""
import bpy, os, math, mathutils

MODELS_DIR = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
OUT_DIR = r"C:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output"

aircraft = [
    ("aircraft_fighter_v8.glb", "fighter"),
    ("aircraft_bomber_v8.glb", "dive_bomber"),
    ("aircraft_torpedo_bomber_v8.glb", "torpedo_bomber"),
]

for glb_name, label in aircraft:
    glb_path = os.path.join(MODELS_DIR, glb_name)
    if not os.path.exists(glb_path):
        print(f"SKIP: {glb_path} not found")
        continue

    # Clear scene
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0: bpy.data.meshes.remove(block)

    # Import
    bpy.ops.import_scene.gltf(filepath=glb_path)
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
    diag = (max_v - min_v).length

    # Camera — 3/4 bow quarter view
    cam_dist = diag * 0.9
    elev = math.radians(25)
    azim = math.radians(55)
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

    # Lighting
    bpy.ops.object.light_add(type='SUN', location=(50, 50, 100))
    sun = bpy.context.active_object
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(45), math.radians(15), math.radians(-30))
    bpy.ops.object.light_add(type='SUN', location=(-50, -30, 60))
    fill = bpy.context.active_object
    fill.data.energy = 1.2
    fill.rotation_euler = (math.radians(55), math.radians(-20), math.radians(150))

    # Sky background
    world = bpy.context.scene.world or bpy.data.worlds.new("World")
    bpy.context.scene.world = world
    world.use_nodes = True
    world.node_tree.nodes.clear()
    bg = world.node_tree.nodes.new(type='ShaderNodeBackground')
    bg.inputs[0].default_value = (0.15, 0.35, 0.60, 1.0)
    bg.inputs[1].default_value = 1.0
    output = world.node_tree.nodes.new(type='ShaderNodeOutputWorld')
    world.node_tree.links.new(bg.outputs[0], output.inputs[0])

    # Render
    out_path = os.path.join(OUT_DIR, f"render_review_{label}.png")
    bpy.context.scene.render.resolution_x = 1920
    bpy.context.scene.render.resolution_y = 1080
    bpy.context.scene.render.filepath = out_path
    try:
        bpy.context.scene.eevee.taa_render_samples = 64
    except:
        pass
    bpy.ops.render.render(write_still=True)
    print(f"RENDER_OK: {label} -> {out_path}")

print("ALL_RENDERS_DONE")
