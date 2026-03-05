"""
Normalize aircraft models for the game engine:
1. Center at origin
2. Orient nose along -Z (game forward for CreateWorld)
3. Scale to proper game size (~1m = 1 unit, wingspan ~12m)
4. Re-export

Game uses: Transform.Rotation = Quaternion.CreateFromRotationMatrix(
    Matrix4x4.CreateWorld(Vector3.Zero, carrierForward, Vector3.UnitY))
So the model's "front" should face -Z (or +Z depending on convention).

The game's ship models face +Z forward (bow towards +Z).
Aircraft should match: nose towards +Z in model space.
"""
import bpy, os, math, mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
RENDER_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output"

# Source files (original downloads) and targets
AIRCRAFT = [
    {
        "src": "corsair_plane.glb",
        "dst": "aircraft_fighter_v8",
        "target_wingspan": 12.5,  # F4U: 12.50m
        "target_length": 10.26,
    },
    {
        "src": "stb_dauntless.glb",
        "dst": "aircraft_bomber_v8",
        "target_wingspan": 12.65,
        "target_length": 10.09,
    },
    {
        "src": "grumman_tbm_avenger.glb",
        "dst": "aircraft_torpedo_bomber_v8",
        "target_wingspan": 16.51,
        "target_length": 12.48,
    },
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for b in bpy.data.meshes:
        if b.users == 0: bpy.data.meshes.remove(b)
    for m in bpy.data.materials:
        if m.users == 0: bpy.data.materials.remove(m)
    for i in bpy.data.images:
        if i.users == 0: bpy.data.images.remove(i)

def get_bounds(obj):
    mn = mathutils.Vector((1e9,1e9,1e9))
    mx = mathutils.Vector((-1e9,-1e9,-1e9))
    for v in obj.data.vertices:
        co = obj.matrix_world @ v.co
        for i in range(3):
            mn[i] = min(mn[i], co[i])
            mx[i] = max(mx[i], co[i])
    return mn, mx

def process(cfg):
    src_path = os.path.join(MODELS_DIR, cfg["src"])
    dst_path = os.path.join(MODELS_DIR, f"{cfg['dst']}.glb")
    
    if not os.path.exists(src_path):
        print(f"  SKIP: {src_path} not found")
        return False
    
    print(f"\n{'='*60}")
    print(f"  {cfg['src']} -> {cfg['dst']}.glb")
    print(f"{'='*60}")
    
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=src_path)
    
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    if not mesh_objs:
        print("  ERROR: No meshes")
        return False
    
    # Find largest mesh (fuselage)
    largest = max(mesh_objs, key=lambda o: len(o.data.vertices))
    
    # Filter: only keep parts within reasonable distance of largest
    fuse_center = largest.matrix_world @ mathutils.Vector(
        [(largest.bound_box[0][i] + largest.bound_box[6][i])/2 for i in range(3)]
    )
    fuse_diag = (mathutils.Vector(largest.bound_box[6]) - mathutils.Vector(largest.bound_box[0])).length
    threshold = fuse_diag * 3.0
    
    keep = []
    for o in mesh_objs:
        oc = o.matrix_world @ mathutils.Vector(
            [(o.bound_box[0][i] + o.bound_box[6][i])/2 for i in range(3)]
        )
        if (oc - fuse_center).length < threshold:
            keep.append(o)
        else:
            print(f"  DISCARD distant part: {o.name}")
            bpy.data.objects.remove(o, do_unlink=True)
    
    mesh_objs = keep
    
    # Center on fuselage
    for o in bpy.context.scene.objects:
        if o.parent is None:
            o.location -= fuse_center
    
    # Apply transforms
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = mesh_objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    
    # Join all
    bpy.ops.object.select_all(action='DESELECT')
    for o in mesh_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = mesh_objs[0]
    bpy.ops.object.join()
    
    result = bpy.context.active_object
    result.name = cfg["dst"]
    
    # Clean
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.remove_doubles(threshold=0.0001)
    bpy.ops.object.mode_set(mode='OBJECT')
    
    # Measure current size
    mn, mx = get_bounds(result)
    size = mx - mn
    center = (mn + mx) / 2
    print(f"  Raw size: X={size.x:.3f} Y={size.y:.3f} Z={size.z:.3f}")
    
    # Determine which axis is wingspan (widest), which is length (second), which is height
    dims = [(size.x, 'X', 0), (size.y, 'Y', 1), (size.z, 'Z', 2)]
    dims.sort(key=lambda d: d[0], reverse=True)
    
    wingspan_axis = dims[0]
    length_axis = dims[1]
    height_axis = dims[2]
    
    print(f"  Wingspan axis: {wingspan_axis[1]} ({wingspan_axis[0]:.3f})")
    print(f"  Length axis:   {length_axis[1]} ({length_axis[0]:.3f})")
    print(f"  Height axis:   {height_axis[1]} ({height_axis[0]:.3f})")
    
    # Scale to match target wingspan
    current_wingspan = wingspan_axis[0]
    target_ws = cfg["target_wingspan"]
    scale_factor = target_ws / max(current_wingspan, 0.001)
    print(f"  Scale factor: {scale_factor:.3f} (target wingspan: {target_ws}m)")
    
    result.scale = (scale_factor, scale_factor, scale_factor)
    bpy.context.view_layer.objects.active = result
    bpy.ops.object.transform_apply(scale=True)
    
    # Now orient: Game expects wingspan along X, nose along +Z, up along +Y
    # Determine rotation needed:
    # wingspan_axis should map to X
    # length_axis should map to Z  
    # height_axis should map to Y
    
    rot_euler = [0, 0, 0]
    
    # If wingspan is Y, rotate 90° around Z to put it on X
    if wingspan_axis[1] == 'Y':
        rot_euler[2] = math.radians(90)
    elif wingspan_axis[1] == 'Z':
        rot_euler[1] = math.radians(90)
    # If wingspan is already X, no rotation needed for that
    
    # After wingspan rotation, check if length needs adjusting
    # This gets complex with compound rotations, so let's use a matrix approach
    
    # Simpler: just assign rotation based on axis mapping
    # We want: wingspan=X, length=Z, height=Y
    ws_idx = wingspan_axis[2]  # 0=X, 1=Y, 2=Z
    ln_idx = length_axis[2]
    ht_idx = height_axis[2]
    
    # Build rotation matrix that maps current axes to desired axes
    # desired: wing=X(0), height=Y(1), length=Z(2)
    # Create mapping: current_axis_index -> desired_axis_index
    
    if ws_idx == 0 and ln_idx == 1 and ht_idx == 2:
        # X=wing, Y=length, Z=height -> need Y<->Z swap: rotate 90° around X
        result.rotation_euler = (math.radians(-90), 0, 0)
    elif ws_idx == 0 and ln_idx == 2 and ht_idx == 1:
        # X=wing, Z=length, Y=height -> PERFECT, no rotation
        pass
    elif ws_idx == 1 and ln_idx == 0 and ht_idx == 2:
        # Y=wing, X=length, Z=height -> rotate 90° Z, then -90° X
        result.rotation_euler = (math.radians(-90), 0, math.radians(90))
    elif ws_idx == 1 and ln_idx == 2 and ht_idx == 0:
        # Y=wing, Z=length, X=height -> rotate 90° Z
        result.rotation_euler = (0, 0, math.radians(90))
    elif ws_idx == 2 and ln_idx == 0 and ht_idx == 1:
        # Z=wing, X=length, Y=height -> rotate 90° Y
        result.rotation_euler = (0, math.radians(90), 0)
    elif ws_idx == 2 and ln_idx == 1 and ht_idx == 0:
        # Z=wing, Y=length, X=height -> rotate 90° Y, then -90° X
        result.rotation_euler = (math.radians(-90), math.radians(90), 0)
    
    print(f"  Rotation: ({math.degrees(result.rotation_euler[0]):.0f}, {math.degrees(result.rotation_euler[1]):.0f}, {math.degrees(result.rotation_euler[2]):.0f})")
    
    bpy.ops.object.transform_apply(rotation=True)
    
    # Re-center after rotation
    mn2, mx2 = get_bounds(result)
    center2 = (mn2 + mx2) / 2
    for v in result.data.vertices:
        v.co -= center2
    result.data.update()
    
    # Final check
    mn3, mx3 = get_bounds(result)
    size3 = mx3 - mn3
    print(f"  Final size: X={size3.x:.3f} Y={size3.y:.3f} Z={size3.z:.3f}")
    print(f"  (X=wingspan, Y=height, Z=length)")
    
    # Smooth shade
    bpy.ops.object.shade_smooth()
    
    # Stats
    print(f"  Verts: {len(result.data.vertices)}, Faces: {len(result.data.polygons)}, Mats: {len(result.data.materials)}")
    
    # Export
    bpy.ops.object.select_all(action='DESELECT')
    result.select_set(True)
    bpy.context.view_layer.objects.active = result
    try:
        bpy.ops.export_scene.gltf(
            filepath=dst_path, export_format='GLB', use_selection=True,
            export_apply=True, export_normals=True, export_materials='EXPORT',
        )
    except:
        bpy.ops.export_scene.gltf(filepath=dst_path, export_format='GLB', use_selection=True, export_normals=True)
    
    fs = os.path.getsize(dst_path) / 1024
    print(f"  Exported: {fs:.0f} KB")
    
    # Quick render
    d = size3.length * 1.0
    cam_pos = (d*0.5, -d*0.7, d*0.35)
    bpy.ops.object.camera_add(location=cam_pos)
    cam = bpy.context.active_object
    cam.rotation_euler = (-mathutils.Vector(cam_pos)).to_track_quat('-Z','Y').to_euler()
    cam.data.lens = 50
    bpy.context.scene.camera = cam
    bpy.ops.object.light_add(type='SUN', location=(5,-5,10)); bpy.context.active_object.data.energy=4.0
    bpy.ops.object.light_add(type='SUN', location=(-5,5,5)); bpy.context.active_object.data.energy=2.0
    w = bpy.context.scene.world or bpy.data.worlds.new("W"); bpy.context.scene.world = w
    try: w.use_nodes=True
    except: pass
    bg=w.node_tree.nodes.get("Background")
    if bg: bg.inputs['Color'].default_value=(0.50,0.65,0.85,1.0); bg.inputs['Strength'].default_value=0.8
    s=bpy.context.scene; s.render.resolution_x=1024; s.render.resolution_y=768
    rp = os.path.join(RENDER_DIR, f"render_{cfg['dst']}_norm.png")
    s.render.filepath=rp
    s.render.image_settings.file_format='PNG'; s.render.engine='BLENDER_EEVEE'
    bpy.ops.render.render(write_still=True)
    print(f"  Rendered: {rp}")
    return True


print("\n" + "="*60)
print("  NORMALIZING AIRCRAFT MODELS")
print("="*60)

ok = 0
for cfg in AIRCRAFT:
    if process(cfg):
        ok += 1

print(f"\n✅ {ok}/3 models normalized")
print("NORMALIZE_DONE")
