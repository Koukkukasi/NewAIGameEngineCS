"""Render ship models with 3D view for visual inspection (V2)."""
import bpy
import os
import math
import mathutils

MODEL_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
OUT_DIR = r"C:\Users\ilmiv\.gemini\antigravity\brain\1d10f305-33b6-4355-9524-0ece7ec8c1e4"

SHIPS = [
    ("ship_battleship.glb", "render_battleship.png"),
    ("ship_cruiser.glb", "render_cruiser.png"),
    ("ship_destroyer.glb", "render_destroyer.png"),
    ("ship_carrier.glb", "render_carrier.png"),
    ("ship_submarine.glb", "render_submarine.png"),
    ("ship_torpedo_boat.glb", "render_torpedo_boat.png"),
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)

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
    
    print(f"{glb_name}: Size=({size.x:.1f}, {size.y:.1f}, {size.z:.1f})")
    
    # ── Camera: 3/4 bow view using ORTHO for reliability ──
    # Place camera to starboard-forward-elevated, looking at center
    cam_dist = diag * 1.5
    # Spherical coordinates: elevated 25°, rotated 30° from beam
    elev = math.radians(25)
    azim = math.radians(60)  # 60° from bow = classic 3/4 view
    
    cam_x = center.x + cam_dist * math.cos(elev) * math.sin(azim)
    cam_y = center.y + cam_dist * math.cos(elev) * math.cos(azim)
    cam_z = center.z + cam_dist * math.sin(elev)
    
    bpy.ops.object.camera_add(location=(cam_x, cam_y, cam_z))
    cam = bpy.context.active_object
    
    # Point at center using track_to
    direction = center - mathutils.Vector((cam_x, cam_y, cam_z))
    rot_quat = direction.to_track_quat('-Z', 'Y')
    cam.rotation_euler = rot_quat.to_euler()
    
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = diag * 0.75  # Frame the ship nicely
    cam.data.clip_start = 0.1
    cam.data.clip_end = cam_dist * 3
    bpy.context.scene.camera = cam
    
    # ── Workbench renderer with STUDIO lighting ──
    bpy.context.scene.render.engine = 'BLENDER_WORKBENCH'
    shading = bpy.context.scene.display.shading
    shading.light = 'STUDIO'
    shading.studio_light = 'studio.sl'
    shading.color_type = 'MATERIAL'
    shading.show_shadows = True
    shading.shadow_intensity = 0.5
    
    # Give objects a material color
    colors = {
        'battleship': (0.30, 0.32, 0.35, 1.0),   # Dark grey
        'cruiser': (0.35, 0.35, 0.38, 1.0),       # Medium grey
        'destroyer': (0.40, 0.40, 0.42, 1.0),     # Light grey
        'carrier': (0.28, 0.30, 0.32, 1.0),       # Dark grey
        'submarine': (0.20, 0.22, 0.25, 1.0),     # Very dark
        'torpedo_boat': (0.38, 0.38, 0.40, 1.0),  # Grey
    }
    ship_type = glb_name.replace('ship_', '').replace('.glb', '')
    color = colors.get(ship_type, (0.35, 0.35, 0.38, 1.0))
    
    for obj in obs:
        obj.color = color
        if obj.data.materials:
            for mat in obj.data.materials:
                mat.diffuse_color = color
    
    # Background
    world = bpy.context.scene.world
    if not world:
        world = bpy.data.worlds.new("World")
        bpy.context.scene.world = world
    try:
        world.use_nodes = False
    except:
        pass
    world.color = (0.55, 0.70, 0.85)  # Light sky blue
    
    # Render settings
    bpy.context.scene.render.resolution_x = 1280
    bpy.context.scene.render.resolution_y = 720
    bpy.context.scene.render.film_transparent = False
    
    # Output
    out_path = os.path.join(OUT_DIR, out_name)
    bpy.context.scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    print(f"✅ {out_path}")

# Render all ships
for glb, out in SHIPS:
    render_ship(glb, out)
print("\n🎉 Done!")
