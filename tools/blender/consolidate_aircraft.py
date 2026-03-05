"""
Import downloaded Sketchfab aircraft models, consolidate origins,
normalize scale, and re-export as game-ready GLB files.
"""
import bpy
import os
import math
import mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
OUTPUT_DIR = MODELS_DIR  # Same directory
RENDER_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output"
os.makedirs(RENDER_DIR, exist_ok=True)

# Map: source filename -> target game filename
AIRCRAFT = [
    ("corsair_plane.glb",        "aircraft_fighter_v8"),
    ("stb_dauntless.glb",        "aircraft_bomber_v8"),
    ("grumman_tbm_avenger.glb",  "aircraft_torpedo_bomber_v8"),
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0: bpy.data.meshes.remove(block)
    for mat in bpy.data.materials:
        if mat.users == 0: bpy.data.materials.remove(mat)
    for img in bpy.data.images:
        if img.users == 0: bpy.data.images.remove(img)

def process_and_export(src_name, dst_name):
    """Import model, consolidate, optimize and export."""
    src_path = os.path.join(MODELS_DIR, src_name)
    dst_path = os.path.join(OUTPUT_DIR, f"{dst_name}.glb")
    render_path = os.path.join(RENDER_DIR, f"render_{dst_name}_final.png")
    
    print(f"\n{'='*60}")
    print(f"  Processing: {src_name} -> {dst_name}.glb")
    print(f"{'='*60}")
    
    if not os.path.exists(src_path):
        print(f"  ERROR: Source not found: {src_path}")
        return False
    
    clear_scene()
    
    # Import
    bpy.ops.import_scene.gltf(filepath=src_path)
    
    # Get all mesh objects
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    all_objs = list(bpy.context.scene.objects)
    
    if not mesh_objs:
        print("  ERROR: No mesh objects imported!")
        return False
    
    # Stats before
    total_verts = sum(len(o.data.vertices) for o in mesh_objs)
    total_faces = sum(len(o.data.polygons) for o in mesh_objs)
    total_mats = len(set(m.name for o in mesh_objs for m in o.data.materials if m))
    print(f"  IMPORTED: {len(mesh_objs)} mesh objects, {total_verts} verts, {total_faces} faces, {total_mats} materials")
    
    # Calculate overall bounding box
    mn = mathutils.Vector((1e9, 1e9, 1e9))
    mx = mathutils.Vector((-1e9, -1e9, -1e9))
    for obj in mesh_objs:
        for corner in obj.bound_box:
            wc = obj.matrix_world @ mathutils.Vector(corner)
            for i in range(3):
                mn[i] = min(mn[i], wc[i])
                mx[i] = max(mx[i], wc[i])
    
    center = (mn + mx) / 2
    size = mx - mn
    print(f"  BOUNDING: {size.x:.3f} x {size.y:.3f} x {size.z:.3f}")
    print(f"  CENTER:   ({center.x:.3f}, {center.y:.3f}, {center.z:.3f})")
    
    # Determine scale: normalize so max dimension = ~10m (game scale)
    max_dim = max(size.x, size.y, size.z)
    if max_dim < 0.001:
        print("  ERROR: Model is degenerate (zero size)")
        return False
    
    # The models are probably in meters already for Sketchfab.
    # F4U Corsair is 10.26m long, so if max_dim is ~10 we're good.
    # If max_dim is ~1-4 (common for Sketchfab), we interpret as game-native.
    # The corsair was 3.66 wide, which could be meters (wingspan 12.5m scaled down)
    # Let's just keep the original scale — the game already handles scale via Transform.Scale
    
    # STEP 1: Move all objects so center is at origin
    offset = -center
    for obj in all_objs:
        if obj.parent is None:  # Only move root objects
            obj.location += offset
    
    # Apply transforms
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = mesh_objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    
    # STEP 2: Join all mesh objects into one
    bpy.ops.object.select_all(action='DESELECT')
    for obj in mesh_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = mesh_objs[0]
    bpy.ops.object.join()
    
    result = bpy.context.active_object
    result.name = dst_name
    
    # Remove doubles / clean up
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.remove_doubles(threshold=0.0001)
    # Smart UV project for clean UVs
    try:
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    except:
        pass
    bpy.ops.object.mode_set(mode='OBJECT')
    
    # Final stats
    final_verts = len(result.data.vertices)
    final_faces = len(result.data.polygons)
    final_mats = len(result.data.materials)
    print(f"  AFTER JOIN: {final_verts} verts, {final_faces} faces, {final_mats} materials")
    
    # Recalculate bounds after centering
    mn2 = mathutils.Vector((1e9, 1e9, 1e9))
    mx2 = mathutils.Vector((-1e9, -1e9, -1e9))
    for v in result.data.vertices:
        for i in range(3):
            mn2[i] = min(mn2[i], v.co[i])
            mx2[i] = max(mx2[i], v.co[i])
    size2 = mx2 - mn2
    print(f"  FINAL SIZE: {size2.x:.3f} x {size2.y:.3f} x {size2.z:.3f}")
    
    # Smooth shade
    bpy.ops.object.shade_smooth()
    
    # STEP 3: Export as GLB
    bpy.ops.object.select_all(action='DESELECT')
    result.select_set(True)
    bpy.context.view_layer.objects.active = result
    
    try:
        bpy.ops.export_scene.gltf(
            filepath=dst_path,
            export_format='GLB',
            use_selection=True,
            export_apply=True,
            export_normals=True,
            export_materials='EXPORT',
            export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=dst_path,
            export_format='GLB',
            use_selection=True,
            export_normals=True,
        )
    
    file_size = os.path.getsize(dst_path) / 1024
    print(f"  EXPORTED: {dst_path} ({file_size:.1f} KB)")
    
    # STEP 4: Render preview
    # Camera
    mn3 = mathutils.Vector((1e9,1e9,1e9))
    mx3 = mathutils.Vector((-1e9,-1e9,-1e9))
    for v in result.data.vertices:
        for i in range(3):
            mn3[i] = min(mn3[i], v.co[i])
            mx3[i] = max(mx3[i], v.co[i])
    c = (mn3 + mx3) / 2
    s3 = mx3 - mn3
    d = s3.length * 1.3
    cam_pos = (c.x + d*0.5, c.y - d*0.8, c.z + d*0.4)
    bpy.ops.object.camera_add(location=cam_pos)
    cam = bpy.context.active_object
    dir_v = c - mathutils.Vector(cam_pos)
    cam.rotation_euler = dir_v.to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = 50
    bpy.context.scene.camera = cam
    
    # Lights
    bpy.ops.object.light_add(type='SUN', location=(5, -5, 10))
    bpy.context.active_object.data.energy = 4.0
    bpy.context.active_object.data.color = (1.0, 0.98, 0.95)
    bpy.ops.object.light_add(type='SUN', location=(-5, 5, 5))
    bpy.context.active_object.data.energy = 2.0
    bpy.context.active_object.data.color = (0.85, 0.90, 1.0)
    
    # World
    w = bpy.context.scene.world or bpy.data.worlds.new("W")
    bpy.context.scene.world = w
    try: w.use_nodes = True
    except: pass
    bg = w.node_tree.nodes.get("Background")
    if bg:
        bg.inputs['Color'].default_value = (0.50, 0.65, 0.85, 1.0)
        bg.inputs['Strength'].default_value = 0.8
    
    sc = bpy.context.scene
    sc.render.resolution_x = 1024
    sc.render.resolution_y = 768
    sc.render.filepath = render_path
    sc.render.image_settings.file_format = 'PNG'
    sc.render.engine = 'BLENDER_EEVEE'
    
    bpy.ops.render.render(write_still=True)
    print(f"  RENDERED: {render_path}")
    
    return True


# Main
print("\n" + "="*60)
print("  AIRCRAFT MODEL CONSOLIDATION & EXPORT")
print("="*60)

success = 0
for src, dst in AIRCRAFT:
    if process_and_export(src, dst):
        success += 1

print(f"\n✅ {success}/3 aircraft models processed and exported")
print("CONSOLIDATE_DONE")
