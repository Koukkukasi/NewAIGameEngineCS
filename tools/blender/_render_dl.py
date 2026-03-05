"""Quick render of downloaded Corsair model."""
import bpy, os, math, mathutils

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for b in bpy.data.meshes:
        if b.users == 0: bpy.data.meshes.remove(b)

def render(glb_path, out_path):
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=glb_path)
    obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    if not obs:
        print("NO MESH OBJECTS"); return
    total_verts = sum(len(o.data.vertices) for o in obs)
    total_faces = sum(len(o.data.polygons) for o in obs)
    total_mats = len(set(m.name for o in obs for m in o.data.materials if m))
    print(f"  VERTS: {total_verts}")
    print(f"  FACES: {total_faces}")
    print(f"  MATERIALS: {total_mats}")
    print(f"  OBJECTS: {len(obs)}")
    mn = mathutils.Vector((1e9,1e9,1e9))
    mx = mathutils.Vector((-1e9,-1e9,-1e9))
    for o in obs:
        for c in o.bound_box:
            wc = o.matrix_world @ mathutils.Vector(c)
            for i in range(3): mn[i]=min(mn[i],wc[i]); mx[i]=max(mx[i],wc[i])
    center=(mn+mx)/2; size=mx-mn; diag=size.length
    print(f"  SIZE: {size.x:.2f} x {size.y:.2f} x {size.z:.2f}")
    dist=diag*1.3
    cam_pos=(center.x+dist*0.6,center.y+dist*0.7,center.z+dist*0.4)
    bpy.ops.object.camera_add(location=cam_pos)
    cam=bpy.context.active_object
    d=center-mathutils.Vector(cam_pos)
    cam.rotation_euler=d.to_track_quat('-Z','Y').to_euler()
    cam.data.lens=50
    bpy.context.scene.camera=cam
    bpy.ops.object.light_add(type='SUN',location=(10,10,15))
    bpy.context.active_object.data.energy=3.0
    bpy.ops.object.light_add(type='SUN',location=(-8,-3,8))
    bpy.context.active_object.data.energy=1.5
    w=bpy.context.scene.world or bpy.data.worlds.new("W")
    bpy.context.scene.world=w
    try: w.use_nodes=True
    except: pass
    bg=w.node_tree.nodes.get("Background")
    if bg: bg.inputs['Color'].default_value=(0.55,0.70,0.90,1.0); bg.inputs['Strength'].default_value=0.8
    s=bpy.context.scene
    s.render.resolution_x=1024; s.render.resolution_y=768
    s.render.filepath=out_path
    s.render.image_settings.file_format='PNG'
    s.render.engine='BLENDER_EEVEE'
    bpy.ops.render.render(write_still=True)
    print(f"  RENDERED: {out_path}")

GLB=r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\corsair_plane.glb"
OUT=r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output\render_corsair_dl.png"
os.makedirs(os.path.dirname(OUT),exist_ok=True)
render(GLB, OUT)
print("RENDER_DONE")
