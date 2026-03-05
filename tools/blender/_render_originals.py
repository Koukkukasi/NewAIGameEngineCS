"""Render preview of original procedural aircraft models."""
import bpy, os, math, mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
RENDER_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output"

ORIGINALS = [
    ("aircraft_bomber_v7.glb", "render_original_bomber_v7.png"),
    ("aircraft_torpedo_bomber_v7.glb", "render_original_torpedo_v7.png"),
    ("aircraft_corsair_v2.glb", "render_original_corsair_v2.png"),
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for b in bpy.data.meshes:
        if b.users == 0: bpy.data.meshes.remove(b)
    for m in bpy.data.materials:
        if m.users == 0: bpy.data.materials.remove(m)

for glb, render_name in ORIGINALS:
    src = os.path.join(MODELS_DIR, glb)
    if not os.path.exists(src):
        print(f"SKIP: {glb}")
        continue
    
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=src)
    
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    if not mesh_objs:
        print(f"NO MESHES: {glb}")
        continue
    
    # Stats
    total_v = sum(len(o.data.vertices) for o in mesh_objs)
    mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
    for o in mesh_objs:
        for v in o.data.vertices:
            co = o.matrix_world @ v.co
            for i in range(3): mn[i]=min(mn[i],co[i]); mx[i]=max(mx[i],co[i])
    sz = mx - mn
    center = (mn + mx) / 2
    print(f"\n{glb}: {total_v} verts, size=({sz.x:.2f}, {sz.y:.2f}, {sz.z:.2f})")
    
    # Camera
    d = sz.length * 1.2
    cam_pos = (center.x + d*0.4, center.y - d*0.6, center.z + d*0.35)
    bpy.ops.object.camera_add(location=cam_pos)
    cam = bpy.context.active_object
    cam.rotation_euler = (center - mathutils.Vector(cam_pos)).to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = 50
    bpy.context.scene.camera = cam
    
    # Lights
    bpy.ops.object.light_add(type='SUN', location=(5, -5, 10))
    bpy.context.active_object.data.energy = 4.0
    bpy.ops.object.light_add(type='SUN', location=(-5, 5, 5))
    bpy.context.active_object.data.energy = 2.0
    
    # World
    w = bpy.context.scene.world or bpy.data.worlds.new("W")
    bpy.context.scene.world = w
    try: w.use_nodes = True
    except: pass
    bg = w.node_tree.nodes.get("Background")
    if bg:
        bg.inputs['Color'].default_value = (0.50, 0.65, 0.85, 1.0)
        bg.inputs['Strength'].default_value = 0.8
    
    # Render
    s = bpy.context.scene
    s.render.resolution_x = 1024
    s.render.resolution_y = 768
    rp = os.path.join(RENDER_DIR, render_name)
    s.render.filepath = rp
    s.render.image_settings.file_format = 'PNG'
    s.render.engine = 'BLENDER_EEVEE'
    bpy.ops.render.render(write_still=True)
    print(f"  Rendered: {rp}")

print("\nORIGINAL_RENDER_DONE")
