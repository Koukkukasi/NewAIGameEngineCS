"""Render ship models with EEVEE for proper PBR material visualization (V4)."""
import bpy
import os
import math
import mathutils

MODEL_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
OUT_DIR = r"C:\Users\ilmiv\.gemini\antigravity\brain\e35a6624-c4a8-4c11-a883-cd7b42b48c89"

SHIPS = [
    ("ship_battleship_v10.glb", "render_battleship.png"),
    ("ship_cruiser_v10.glb", "render_cruiser.png"),
    ("ship_destroyer_v10.glb", "render_destroyer.png"),
    ("ship_carrier_v10.glb", "render_carrier.png"),
    ("ship_submarine_v10.glb", "render_submarine.png"),
    ("ship_torpedo_boat_v10.glb", "render_torpedo_boat.png"),
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)
    for block in bpy.data.materials:
        if block.users == 0:
            bpy.data.materials.remove(block)

def get_bbox(objects):
    min_v = mathutils.Vector((1e9, 1e9, 1e9))
    max_v = mathutils.Vector((-1e9, -1e9, -1e9))
    for obj in objects:
        if obj.type != 'MESH':
            continue
        for corner in obj.bound_box:
            wc = obj.matrix_world @ mathutils.Vector(corner)
            for i in range(3):
                min_v[i] = min(min_v[i], wc[i])
                max_v[i] = max(max_v[i], wc[i])
    return min_v, max_v

def render_ship(glb_name, out_name):
    clear_scene()
    
    # Import
    glb_path = os.path.join(MODEL_DIR, glb_name)
    if not os.path.exists(glb_path):
        print(f"SKIP: {glb_path} not found")
        return
    bpy.ops.import_scene.gltf(filepath=glb_path)
    
    # Get bounds
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    min_v, max_v = get_bbox(obs)
    center = (min_v + max_v) / 2
    size = max_v - min_v
    diag = size.length
    
    print(f"{glb_name}: Size=({size.x:.1f}, {size.y:.1f}, {size.z:.1f}), Meshes={len(obs)}")
    
    # ── Camera: 3/4 bow view ──
    cam_dist = diag * 0.9
    elev = math.radians(30)  # Higher elevation for better overview
    azim = math.radians(55)  # Slight angle from bow
    
    cam_x = center.x + cam_dist * math.cos(elev) * math.sin(azim)
    cam_y = center.y + cam_dist * math.cos(elev) * math.cos(azim)
    cam_z = center.z + cam_dist * math.sin(elev)
    
    bpy.ops.object.camera_add(location=(cam_x, cam_y, cam_z))
    cam = bpy.context.active_object
    
    direction = center - mathutils.Vector((cam_x, cam_y, cam_z))
    rot_quat = direction.to_track_quat('-Z', 'Y')
    cam.rotation_euler = rot_quat.to_euler()
    
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = diag * 0.65  # Tighter framing
    cam.data.clip_start = 0.1
    cam.data.clip_end = cam_dist * 3
    bpy.context.scene.camera = cam
    
    # ── EEVEE Renderer — proper PBR with specular highlights ──
    try:
        bpy.context.scene.render.engine = 'BLENDER_EEVEE_NEXT'
    except:
        bpy.context.scene.render.engine = 'BLENDER_EEVEE'
    
    # Sun light — dramatic side lighting to show geometry
    bpy.ops.object.light_add(type='SUN', location=(50, 50, 100))
    sun = bpy.context.active_object
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(45), math.radians(15), math.radians(-30))
    
    # Fill light (softer, from opposite side)
    bpy.ops.object.light_add(type='SUN', location=(-50, -30, 60))
    fill = bpy.context.active_object
    fill.data.energy = 1.0
    fill.rotation_euler = (math.radians(55), math.radians(-20), math.radians(150))
    
    # World — ocean blue sky with gradient
    world = bpy.context.scene.world
    if not world:
        world = bpy.data.worlds.new("World")
        bpy.context.scene.world = world
    world.use_nodes = True
    nodes = world.node_tree.nodes
    nodes.clear()
    bg = nodes.new(type='ShaderNodeBackground')
    bg.inputs[0].default_value = (0.12, 0.28, 0.50, 1.0)  # Deep ocean blue
    bg.inputs[1].default_value = 1.0
    output = nodes.new(type='ShaderNodeOutputWorld')
    world.node_tree.links.new(bg.outputs[0], output.inputs[0])
    
    # Render settings
    bpy.context.scene.render.resolution_x = 1920
    bpy.context.scene.render.resolution_y = 1080
    bpy.context.scene.render.film_transparent = False
    
    # EEVEE quality settings
    try:
        bpy.context.scene.eevee.taa_render_samples = 64
        bpy.context.scene.eevee.use_ssr = True
        bpy.context.scene.eevee.use_ssr_refraction = True
    except:
        pass
    
    # Output
    out_path = os.path.join(OUT_DIR, out_name)
    bpy.context.scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    print(f"✅ {out_path}")

# Render all ships
os.makedirs(OUT_DIR, exist_ok=True)
for glb, out in SHIPS:
    render_ship(glb, out)
print("\n🎉 All V9 ship renders complete (EEVEE)!")
