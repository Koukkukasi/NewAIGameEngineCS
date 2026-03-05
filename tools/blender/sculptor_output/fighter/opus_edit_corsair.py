"""Opus 4.6 Corsair Edit — Import corsair_v2 + sculpt improvements"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# === IMPORT EXISTING MODEL ===
GLB_IN = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\aircraft_corsair_v2.glb"
GLB_OUT = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\aircraft_corsair_v3.glb"

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
bpy.ops.import_scene.gltf(filepath=GLB_IN)

# Get all mesh objects
mesh_objects = [o for o in bpy.context.scene.objects if o.type == 'MESH']
target = max(mesh_objects, key=lambda o: len(o.data.vertices))
print(f"Editing: {target.name} ({len(target.data.vertices)} verts)")

# Get bounding box
bpy.context.view_layer.objects.active = target
min_v = Vector((1e9,1e9,1e9))
max_v = Vector((-1e9,-1e9,-1e9))
for v in target.data.vertices:
    wc = target.matrix_world @ v.co
    for i in range(3):
        min_v[i] = min(min_v[i], wc[i])
        max_v[i] = max(max_v[i], wc[i])
center = (min_v + max_v) / 2
size = max_v - min_v
print(f"Bounds: {min_v} to {max_v}")
print(f"Size: {size}")

# === EDIT 1: Enhance the gull wing bend ===
# The wing vertices that are close to the fuselage need to dip DOWN more
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(target.data)
bm.verts.ensure_lookup_table()

wing_root_x = size.x * 0.15  # inner wing zone
for v in bm.verts:
    wx = abs(v.co.x)
    # Inner wing section — dip DOWN for gull wing
    if wing_root_x < wx < size.x * 0.3:
        if abs(v.co.z) < size.z * 0.3:  # wing verts only, not fuselage
            t = (wx - wing_root_x) / (size.x * 0.15)
            v.co.z -= t * size.z * 0.06  # dip down

    # Outer wing section — angle UP slightly
    if wx > size.x * 0.3:
        if abs(v.co.z) < size.z * 0.3:
            t = (wx - size.x * 0.3) / (size.x * 0.2)
            t = min(t, 1.0)
            v.co.z += t * size.z * 0.03  # angle up

# === EDIT 2: Round wing tips ===
# Taper wing tip vertices inward
wing_tip_x = size.x * 0.45
for v in bm.verts:
    wx = abs(v.co.x)
    if wx > wing_tip_x:
        t = (wx - wing_tip_x) / (size.x * 0.05)
        t = min(t, 1.0)
        # Pull in toward center on Z
        v.co.z *= (1.0 - t * 0.5)
        # Taper chord
        v.co.y *= (1.0 - t * 0.3)

# === EDIT 3: Taper vertical tail ===
tail_y = min_v.y + size.y * 0.05
for v in bm.verts:
    if v.co.y < tail_y + size.y * 0.15:
        # Upper tail verts — taper toward top
        if v.co.z > center.z + size.z * 0.2:
            height_t = (v.co.z - center.z - size.z * 0.2) / (size.z * 0.3)
            height_t = min(max(height_t, 0), 1.0)
            # Taper in X (thinner)
            v.co.x *= (1.0 - height_t * 0.4)
            # Taper trailing edge
            v.co.y = v.co.y + height_t * size.y * 0.02

bmesh.update_edit_mesh(target.data)
bpy.ops.object.mode_set(mode='OBJECT')

# === EDIT 4: Improve material contrast ===
for mat in target.data.materials:
    if mat is None:
        continue
    if not mat.use_nodes:
        continue
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if not bsdf:
        continue

    name_lower = mat.name.lower()
    if "cowl" in name_lower or "engine" in name_lower:
        bsdf.inputs['Base Color'].default_value = (0.06, 0.06, 0.08, 1.0)
        bsdf.inputs['Metallic'].default_value = 0.85
        bsdf.inputs['Roughness'].default_value = 0.25
    elif "canopy" in name_lower or "glass" in name_lower:
        bsdf.inputs['Base Color'].default_value = (0.45, 0.65, 0.80, 1.0)
        bsdf.inputs['Alpha'].default_value = 0.4
        bsdf.inputs['Roughness'].default_value = 0.1
    elif "prop" in name_lower or "blade" in name_lower:
        bsdf.inputs['Base Color'].default_value = (0.06, 0.04, 0.03, 1.0)
        bsdf.inputs['Roughness'].default_value = 0.65
    elif "gear" in name_lower or "wheel" in name_lower:
        bsdf.inputs['Base Color'].default_value = (0.03, 0.03, 0.03, 1.0)
        bsdf.inputs['Roughness'].default_value = 0.85

# === Apply smooth shading ===
bpy.context.view_layer.objects.active = target
bpy.ops.object.shade_smooth()

# === Export ===
bpy.ops.object.select_all(action='DESELECT')
target.select_set(True)
bpy.context.view_layer.objects.active = target
bpy.ops.export_scene.gltf(
    filepath=GLB_OUT, export_format='GLB', use_selection=True,
    export_apply=True, export_normals=True, export_materials='EXPORT',
    export_draco_mesh_compression_enable=False)
print(f"SCULPTOR_EXPORT_OK: {GLB_OUT}")
print(f"VERTICES: {len(target.data.vertices)}")
print(f"FACES: {len(target.data.polygons)}")
print(f"MATERIALS: {len(target.data.materials)}")
