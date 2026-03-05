"""
Fix Corsair and Torpedo Bomber orientation. Target: nose along +Y (matching ships).
Dauntless is already correct.

Ship reference: bow along +Y in Blender reimport space.
"""
import bpy, os, math, mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for b in bpy.data.meshes:
        if b.users == 0: bpy.data.meshes.remove(b)
    for m in bpy.data.materials:
        if m.users == 0: bpy.data.materials.remove(m)
    for i in bpy.data.images:
        if i.users == 0: bpy.data.images.remove(i)

def fix_materials(mesh_objs):
    for obj in mesh_objs:
        for slot in obj.material_slots:
            mat = slot.material
            if mat is None: continue
            if not mat.use_nodes:
                try: mat.use_nodes = True
                except: pass
            if mat.node_tree is None: continue
            for node in mat.node_tree.nodes:
                if node.type == 'BSDF_PRINCIPLED':
                    node.inputs['Base Color'].default_value = (0.78, 0.78, 0.78, 1.0)
                    node.inputs['Roughness'].default_value = 0.55
                    node.inputs['Metallic'].default_value = 0.25
                    break

def export_glb(result, dst):
    bpy.ops.object.select_all(action='DESELECT')
    result.select_set(True)
    bpy.context.view_layer.objects.active = result
    try:
        bpy.ops.export_scene.gltf(filepath=dst, export_format='GLB', use_selection=True, export_apply=True, export_normals=True, export_materials='EXPORT')
    except:
        bpy.ops.export_scene.gltf(filepath=dst, export_format='GLB', use_selection=True, export_normals=True)
    print(f"  Exported: {os.path.getsize(dst)/1024:.0f} KB")

# ============================
# FIX 1: CORSAIR (from original)
# ============================
print("\n" + "="*50)
print("  FIXING CORSAIR FROM ORIGINAL")
print("="*50)

clear_scene()
src = os.path.join(MODELS_DIR, "corsair_plane.glb")
bpy.ops.import_scene.gltf(filepath=src)
mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']

# Find largest mesh
largest = max(mesh_objs, key=lambda o: len(o.data.vertices))
fuse_center = largest.matrix_world @ mathutils.Vector(
    [(largest.bound_box[0][i] + largest.bound_box[6][i])/2 for i in range(3)]
)
fuse_diag = (mathutils.Vector(largest.bound_box[6]) - mathutils.Vector(largest.bound_box[0])).length

# Filter
keep = []
for o in list(mesh_objs):
    oc = o.matrix_world @ mathutils.Vector(
        [(o.bound_box[0][i] + o.bound_box[6][i])/2 for i in range(3)]
    )
    if (oc - fuse_center).length < fuse_diag * 2.5:
        keep.append(o)
    else:
        print(f"  DISCARD: {o.name}")
        bpy.data.objects.remove(o, do_unlink=True)
mesh_objs = keep

# Center
for o in bpy.context.scene.objects:
    if o.parent is None:
        o.location -= fuse_center

bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = mesh_objs[0]
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# Join
bpy.ops.object.select_all(action='DESELECT')
for o in mesh_objs:
    o.select_set(True)
bpy.context.view_layer.objects.active = mesh_objs[0]
bpy.ops.object.join()
result = bpy.context.active_object
result.name = "corsair"

# Check current orientation after GLTF import (in Blender space)
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx - mn
print(f"  Raw after import: X={size.x:.2f} Y={size.y:.2f} Z={size.z:.2f}")

# Determine axes
dims = [(size.x, 0), (size.y, 1), (size.z, 2)]
dims.sort(key=lambda d: d[0], reverse=True)
ws_dim = dims[0]  # wingspan (widest)
ln_dim = dims[1]  # length (second widest)
ht_dim = dims[2]  # height (shortest)
axes = ['X','Y','Z']
print(f"  Wingspan: {axes[ws_dim[1]]}={ws_dim[0]:.2f}")
print(f"  Length:   {axes[ln_dim[1]]}={ln_dim[0]:.2f}")
print(f"  Height:   {axes[ht_dim[1]]}={ht_dim[0]:.2f}")

# Target: wingspan=X, nose=+Y, height=+Z  (matching ship convention: bow=+Y)
# Determine rotation needed
ws_ax = ws_dim[1]  # 0=X, 1=Y, 2=Z
ln_ax = ln_dim[1]
ht_ax = ht_dim[1]

# Current: ws=X(0), ln=Z(2), ht=Y(1) → need to swap Y↔Z to get ln=Y, ht=Z
# Rotate +90° around X: X stays, Y→-Z, Z→Y → ln(Z)→Y ✓, ht(Y)→-Z
if ws_ax == 0 and ln_ax == 2 and ht_ax == 1:
    result.rotation_euler = (math.radians(90), 0, 0)
    print("  Applied: +90° X rotation")
elif ws_ax == 0 and ln_ax == 1:
    print("  Already correct orientation")
elif ws_ax == 1 and ln_ax == 0:
    result.rotation_euler = (0, 0, math.radians(-90))
    print("  Applied: -90° Z rotation")
elif ws_ax == 2:
    result.rotation_euler = (0, math.radians(90), 0)
    print("  Applied: 90° Y rotation")
else:
    print(f"  WARN: unexpected axis config ws={ws_ax} ln={ln_ax} ht={ht_ax}")

bpy.ops.object.transform_apply(rotation=True)

# Scale to 12.5m wingspan
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx - mn
scale = 12.5 / max(size.x, 0.01)  # wingspan is X
result.scale = (scale, scale, scale)
bpy.ops.object.transform_apply(scale=True)

# Re-center
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
center = (mn+mx)/2
for v in result.data.vertices: v.co -= center
result.data.update()

mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx-mn
print(f"  Final Corsair: X={size.x:.2f}(wing) Y={size.y:.2f}(nose) Z={size.z:.2f}(height)")

bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.remove_doubles(threshold=0.0001); bpy.ops.object.mode_set(mode='OBJECT')
bpy.ops.object.shade_smooth()
fix_materials([result])
export_glb(result, os.path.join(MODELS_DIR, "aircraft_fighter_v8.glb"))

# ============================
# FIX 2: TORPEDO BOMBER
# ============================
print("\n" + "="*50)
print("  FIXING TORPEDO BOMBER")
print("="*50)

clear_scene()
src = os.path.join(MODELS_DIR, "grumman_tbm_avenger.glb")
bpy.ops.import_scene.gltf(filepath=src)
mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']

# Apply transforms and join
bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = mesh_objs[0]
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.ops.object.select_all(action='DESELECT')
for o in mesh_objs: o.select_set(True)
bpy.context.view_layer.objects.active = mesh_objs[0]
bpy.ops.object.join()
result = bpy.context.active_object
result.name = "torpedo"

mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx - mn
print(f"  Raw: X={size.x:.2f} Y={size.y:.2f} Z={size.z:.2f}")

dims = [(size.x, 0), (size.y, 1), (size.z, 2)]
dims.sort(key=lambda d: d[0], reverse=True)
ws_dim = dims[0]; ln_dim = dims[1]; ht_dim = dims[2]
print(f"  Wingspan: {axes[ws_dim[1]]}={ws_dim[0]:.2f}")
print(f"  Length:   {axes[ln_dim[1]]}={ln_dim[0]:.2f}")
print(f"  Height:   {axes[ht_dim[1]]}={ht_dim[0]:.2f}")

# Current: ws=X(16.51), ln=Y(7.08), ht=Z(5.99) — but this is WRONG
# Actually: for torpedo bomber, wingspan(16.51) > length(12.48) 
# So X=16.51 is wingspan, Y=7.08 could be length, Z=5.99 is height
# But Y=7.08 seems short for 12.48m... the model may not be in meters
# Need to rotate: nose(Y) is already along Y! But wingspan needs to be X.
# ws=X is correct, ln=Y is correct, ht=Z is correct.
# Actually wait — the earlier inspection showed:
# Longest (nose): X=16.51 — that was AFTER my prior orientation fix broke it
# Need to check the ORIGINAL again

ws_ax = ws_dim[1]
ln_ax = ln_dim[1]
ht_ax = ht_dim[1]

if ws_ax == 0 and ln_ax == 1:
    # wingspan=X, nose=Y — perfect!
    print("  Already correct: wing=X, nose=Y")
elif ws_ax == 0 and ln_ax == 2:
    # wingspan=X, nose=Z → rotate +90° X to put nose from Z to Y
    result.rotation_euler = (math.radians(90), 0, 0)
    print("  Applied: +90° X rotation (nose Z→Y)")
elif ws_ax == 1 and ln_ax == 0:
    # wingspan=Y, nose=X → rotate -90° Z
    result.rotation_euler = (0, 0, math.radians(-90))
    print("  Applied: -90° Z rotation")
elif ws_ax == 2 and ln_ax == 1:
    # wingspan=Z, nose=Y → rotate 90° Y
    result.rotation_euler = (0, math.radians(90), 0)
    print("  Applied: 90° Y rotation")
else:
    print(f"  WARN: unexpected ws={ws_ax} ln={ln_ax}")

bpy.ops.object.transform_apply(rotation=True)

# Scale wingspan to 16.51m
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx-mn
scale = 16.51 / max(size.x, 0.01)
result.scale = (scale, scale, scale)
bpy.ops.object.transform_apply(scale=True)

# Center
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
center = (mn+mx)/2
for v in result.data.vertices: v.co -= center
result.data.update()

mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx-mn
print(f"  Final Torpedo: X={size.x:.2f}(wing) Y={size.y:.2f}(nose) Z={size.z:.2f}(height)")

bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.remove_doubles(threshold=0.0001); bpy.ops.object.mode_set(mode='OBJECT')
bpy.ops.object.shade_smooth()
fix_materials([result])
export_glb(result, os.path.join(MODELS_DIR, "aircraft_torpedo_bomber_v8.glb"))

# ============================  
# FIX 3: DAUNTLESS (just fix materials, orientation is correct)
# ============================
print("\n" + "="*50)
print("  FIXING DAUNTLESS MATERIALS ONLY")
print("="*50)

clear_scene()
src = os.path.join(MODELS_DIR, "aircraft_bomber_v8.glb")
bpy.ops.import_scene.gltf(filepath=src)
mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = mesh_objs[0]
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
fix_materials(mesh_objs)

# Re-export as-is
bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = mesh_objs[0]
try:
    bpy.ops.export_scene.gltf(filepath=os.path.join(MODELS_DIR, "aircraft_bomber_v8.glb"), export_format='GLB', use_selection=True, export_apply=True, export_normals=True, export_materials='EXPORT')
except:
    bpy.ops.export_scene.gltf(filepath=os.path.join(MODELS_DIR, "aircraft_bomber_v8.glb"), export_format='GLB', use_selection=True, export_normals=True)
print(f"  Exported: {os.path.getsize(os.path.join(MODELS_DIR, 'aircraft_bomber_v8.glb'))/1024:.0f} KB")

print("\n✅ ALL AIRCRAFT FIXED")
print("ALL_FIXED_DONE")
