"""
Fix Corsair FINAL: Much tighter outlier removal, match Dauntless scale,
correct orientation to match ships (nose=+Y).

Working reference dimensions (in Blender reimport):
  Dauntless: X=9.51(wing) Y=12.65(nose) Z=3.59(height) — CORRECT
  Ship:      Y=124.60 (bow along Y) — CORRECT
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

clear_scene()
src = os.path.join(MODELS_DIR, "corsair_plane.glb")
bpy.ops.import_scene.gltf(filepath=src)

mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
print(f"Imported {len(mesh_objs)} objects")

# Print each object's center and size
for o in mesh_objs:
    c = o.matrix_world @ mathutils.Vector(
        [(o.bound_box[0][i] + o.bound_box[6][i])/2 for i in range(3)]
    )
    s = mathutils.Vector([abs(o.bound_box[6][i] - o.bound_box[0][i]) for i in range(3)])
    print(f"  {o.name[:30]:30s} verts={len(o.data.vertices):6d}  center=({c.x:8.2f},{c.y:8.2f},{c.z:8.2f})  size=({s.x:.2f},{s.y:.2f},{s.z:.2f})")

# Find the object with the MOST vertices — that's the fuselage
largest = max(mesh_objs, key=lambda o: len(o.data.vertices))
print(f"\nMain body: {largest.name} ({len(largest.data.vertices)} verts)")

# Use ONLY this object — discard all others
to_delete = [o for o in mesh_objs if o is not largest]
for o in to_delete:
    print(f"  Deleting: {o.name}")
    bpy.data.objects.remove(o, do_unlink=True)

# Also check if there are other large objects near the main body
# Actually, let me just keep the largest object only
result = largest
result.name = "corsair"

# Apply transforms
bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = result
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# Center
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
center = (mn+mx)/2
for v in result.data.vertices: v.co -= center
result.data.update()

# Check dimensions
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx - mn
print(f"\nFuselage only: X={size.x:.3f} Y={size.y:.3f} Z={size.z:.3f}")

# Determine axes
dims = [(size.x, 0), (size.y, 1), (size.z, 2)]
dims.sort(key=lambda d: d[0], reverse=True)
axes = ['X','Y','Z']
print(f"  Widest:  {axes[dims[0][1]]}={dims[0][0]:.3f} (wingspan)")
print(f"  Medium:  {axes[dims[1][1]]}={dims[1][0]:.3f} (length)")
print(f"  Narrow:  {axes[dims[2][1]]}={dims[2][0]:.3f} (height)")

# Rotate to: wingspan=X, nose=+Y, height=+Z
ws_ax = dims[0][1]
ln_ax = dims[1][1]
ht_ax = dims[2][1]

# Map current → target using rotation
if ws_ax == 0 and ln_ax == 2 and ht_ax == 1:
    # ws=X, ln=Z, ht=Y → rotate 90° around X: Z→Y, Y→-Z
    result.rotation_euler = (math.radians(90), 0, 0)
    print("  Rotate: +90° X (Z→Y, Y→-Z)")
elif ws_ax == 0 and ln_ax == 1 and ht_ax == 2:
    # Already correct
    print("  Already correct: ws=X, nose=Y, ht=Z")
elif ws_ax == 1 and ln_ax == 0:
    result.rotation_euler = (0, 0, math.radians(-90))
    print("  Rotate: -90° Z")
elif ws_ax == 2 and ln_ax == 1:
    result.rotation_euler = (0, math.radians(90), 0)
    print("  Rotate: 90° Y")
else:
    print(f"  WARN: ws={ws_ax} ln={ln_ax} ht={ht_ax}")

bpy.ops.object.transform_apply(rotation=True)

# Scale to match Dauntless: Dauntless has wing=9.51, nose=12.65
# Corsair real wingspan = 12.50m, Dauntless = 12.65m — similar
# Since Dauntless wing is 9.51 in model space, scale Corsair wing to ~12.5
# (The game applies Scale=3.0 to both, so model space determines relative size)
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
size = mx - mn
current_wing = size.x  # wingspan should now be on X
target_wing = 12.5  # Real wingspan
scale = target_wing / max(current_wing, 0.01)
print(f"  Scale: {scale:.4f} (current wing={current_wing:.2f} → target={target_wing})")
result.scale = (scale, scale, scale)
bpy.ops.object.transform_apply(scale=True)

# Final center
mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
center = (mn+mx)/2
for v in result.data.vertices: v.co -= center
result.data.update()

mn = mathutils.Vector((1e9,1e9,1e9)); mx = mathutils.Vector((-1e9,-1e9,-1e9))
for v in result.data.vertices:
    for i in range(3): mn[i]=min(mn[i],v.co[i]); mx[i]=max(mx[i],v.co[i])
sz = mx-mn
print(f"\n  FINAL: X={sz.x:.2f}(wing) Y={sz.y:.2f}(nose) Z={sz.z:.2f}(height)")
print(f"  Verts: {len(result.data.vertices)}, Faces: {len(result.data.polygons)}")

# Clean
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.remove_doubles(threshold=0.0001)
bpy.ops.object.mode_set(mode='OBJECT')
bpy.ops.object.shade_smooth()

# Brighten materials
for slot in result.material_slots:
    mat = slot.material
    if mat is None: continue
    if not mat.use_nodes:
        try: mat.use_nodes = True
        except: pass
    if mat.node_tree is None: continue
    for node in mat.node_tree.nodes:
        if node.type == 'BSDF_PRINCIPLED':
            node.inputs['Base Color'].default_value = (0.78, 0.78, 0.78, 1.0)
            break

# Export
dst = os.path.join(MODELS_DIR, "aircraft_fighter_v8.glb")
bpy.ops.object.select_all(action='DESELECT')
result.select_set(True)
bpy.context.view_layer.objects.active = result
try:
    bpy.ops.export_scene.gltf(filepath=dst, export_format='GLB', use_selection=True, export_apply=True, export_normals=True, export_materials='EXPORT')
except:
    bpy.ops.export_scene.gltf(filepath=dst, export_format='GLB', use_selection=True, export_normals=True)

print(f"  Exported: {os.path.getsize(dst)/1024:.0f} KB")
print("CORSAIR_FINAL_DONE")
