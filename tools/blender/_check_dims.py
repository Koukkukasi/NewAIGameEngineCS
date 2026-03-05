"""
Inspect all 3 aircraft model dimensions after GLTF reimport in Blender.
Compare to ship model to determine correct axis assignment.
"""
import bpy, os, mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"

MODELS = [
    "ship_destroyer_v24.glb",
    "aircraft_fighter_v8.glb",
    "aircraft_bomber_v8.glb",
    "aircraft_torpedo_bomber_v8.glb",
]

for m in MODELS:
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for b in bpy.data.meshes:
        if b.users == 0: bpy.data.meshes.remove(b)
    
    p = os.path.join(MODELS_DIR, m)
    if not os.path.exists(p): continue
    
    bpy.ops.import_scene.gltf(filepath=p)
    objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    
    mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
    total_v = 0
    for o in objs:
        total_v += len(o.data.vertices)
        for v in o.data.vertices:
            co = o.matrix_world @ v.co
            for i in range(3): mn[i]=min(mn[i],co[i]); mx[i]=max(mx[i],co[i])
    
    sz = mx - mn
    print(f"\n{m}:")
    print(f"  X={sz.x:.2f}  Y={sz.y:.2f}  Z={sz.z:.2f}  verts={total_v}")

print("\nDIMENSION_CHECK_DONE")
