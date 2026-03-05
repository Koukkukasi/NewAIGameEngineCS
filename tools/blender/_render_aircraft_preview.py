"""
Render all 3 aircraft models from a 3/4 front view for visual comparison.
Outputs PNG files to tools/blender/sculptor_output/
"""
import bpy
import os
import math
import mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
OUTPUT_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output"
os.makedirs(OUTPUT_DIR, exist_ok=True)

AIRCRAFT = [
    ("aircraft_fighter_v8.glb", "F4U Corsair (Fighter)"),
    ("aircraft_bomber_v8.glb", "SBD Dauntless (Dive Bomber)"),
    ("aircraft_torpedo_bomber_v8.glb", "TBF Avenger (Torpedo Bomber)"),
]

# Camera angles: name, azimuth, elevation
VIEWS = [
    ("front_quarter", 45, 25),
    ("side", 90, 15),
    ("top", 0, 85),
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)
    for mat in bpy.data.materials:
        if mat.users == 0:
            bpy.data.materials.remove(mat)

def render_model(glb_path, output_path, azim, elev):
    clear_scene()
    
    # Import model
    bpy.ops.import_scene.gltf(filepath=glb_path)
    
    # Get all mesh objects
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    if not obs:
        print(f"  WARNING: No mesh objects in {glb_path}")
        return False
    
    # Calculate bounds
    min_v = mathutils.Vector((1e9, 1e9, 1e9))
    max_v = mathutils.Vector((-1e9, -1e9, -1e9))
    for obj in obs:
        for corner in obj.bound_box:
            wc = obj.matrix_world @ mathutils.Vector(corner)
            for i in range(3):
                min_v[i] = min(min_v[i], wc[i])
                max_v[i] = max(max_v[i], wc[i])
    
    center = (min_v + max_v) / 2
    size = max_v - min_v
    diag = size.length
    
    # Camera setup
    cam_dist = diag * 1.2
    elev_rad = math.radians(elev)
    azim_rad = math.radians(azim)
    cam_x = center.x + cam_dist * math.cos(elev_rad) * math.sin(azim_rad)
    cam_y = center.y + cam_dist * math.cos(elev_rad) * math.cos(azim_rad)
    cam_z = center.z + cam_dist * math.sin(elev_rad)
    
    bpy.ops.object.camera_add(location=(cam_x, cam_y, cam_z))
    cam = bpy.context.active_object
    direction = center - mathutils.Vector((cam_x, cam_y, cam_z))
    rot_quat = direction.to_track_quat('-Z', 'Y')
    cam.rotation_euler = rot_quat.to_euler()
    cam.data.lens = 50
    bpy.context.scene.camera = cam
    
    # Lighting - 3 point setup
    # Key light
    bpy.ops.object.light_add(type='SUN', location=(cam_x + 5, cam_y + 5, cam_z + 10))
    key = bpy.context.active_object
    key.data.energy = 3.0
    key.data.color = (1.0, 0.98, 0.95)
    
    # Fill light
    bpy.ops.object.light_add(type='SUN', location=(cam_x - 8, cam_y - 3, cam_z + 5))
    fill = bpy.context.active_object
    fill.data.energy = 1.5
    fill.data.color = (0.85, 0.90, 1.0)
    
    # Rim light
    bpy.ops.object.light_add(type='SUN', location=(cam_x, cam_y - 10, cam_z + 3))
    rim = bpy.context.active_object
    rim.data.energy = 2.0
    
    # World background - sky blue
    world = bpy.context.scene.world
    if world is None:
        world = bpy.data.worlds.new("World")
        bpy.context.scene.world = world
    try:
        world.use_nodes = True
    except:
        pass
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs['Color'].default_value = (0.55, 0.70, 0.90, 1.0)
        bg.inputs['Strength'].default_value = 0.8
    
    # Render settings
    scene = bpy.context.scene
    scene.render.resolution_x = 800
    scene.render.resolution_y = 600
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.filepath = output_path
    scene.render.image_settings.file_format = 'PNG'
    
    # Use EEVEE for speed
    scene.render.engine = 'BLENDER_EEVEE'
    
    # Render
    bpy.ops.render.render(write_still=True)
    print(f"  ✅ Rendered: {output_path}")
    return True

# Main
print("\n" + "="*60)
print("  RENDERING ALL 3 AIRCRAFT MODELS")
print("="*60)

for glb_name, label in AIRCRAFT:
    glb_path = os.path.join(MODELS_DIR, glb_name)
    if not os.path.exists(glb_path):
        print(f"  SKIP: {glb_path} not found")
        continue
    
    print(f"\n  📷 {label}")
    for view_name, azim, elev in VIEWS:
        out_name = f"render_{glb_name.replace('.glb', '')}_{view_name}.png"
        out_path = os.path.join(OUTPUT_DIR, out_name)
        render_model(glb_path, out_path, azim, elev)

print("\n✅ ALL RENDERS COMPLETE")
print(f"   Output: {OUTPUT_DIR}")
print("RENDER_DONE")
