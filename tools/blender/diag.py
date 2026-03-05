"""Diagnostic: trace ship generator object counts and join results."""
import sys
import os

sys.path.insert(0, r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender")

import bpy
from ship_generator import (
    clear_scene, create_hull, build_battleship, join_objects, finalize_model,
    create_material, HULL_PARAMS, add_box
)

ship_type = 'battleship'
l, w, h = 251, 36, 45

clear_scene()

# Step 1: Hull
hull_obj = create_hull(l, w, h, ship_type)
hull_verts = len(hull_obj.data.vertices)
hull_faces = len(hull_obj.data.polygons)
print(f"\n{'='*60}")
print(f"DIAG: Hull verts={hull_verts} faces={hull_faces}")

# Step 2: Build superstructure
detail_objs = build_battleship(l, w, h)
print(f"DIAG: build_battleship returned {len(detail_objs)} objects")
total_detail_verts = 0
zero_count = 0
for i, obj in enumerate(detail_objs):
    v = len(obj.data.vertices) if obj.data else 0
    total_detail_verts += v
    if v == 0:
        zero_count += 1
        print(f"  ZERO: obj[{i}] '{obj.name}' has 0 verts!")
print(f"DIAG: Total detail verts={total_detail_verts} (zero_count={zero_count})")

# Step 3: Join details
print(f"DIAG: Joining {len(detail_objs)} detail objs...")
super_mesh = join_objects(detail_objs, f"super_{ship_type}")
if super_mesh:
    sv = len(super_mesh.data.vertices)
    sf = len(super_mesh.data.polygons)
    print(f"DIAG: super_mesh joined OK: {sv} verts, {sf} faces")
else:
    print(f"DIAG: ERROR join_objects returned None!")

# Step 4: Deck
fb = HULL_PARAMS.get(ship_type, {}).get('freeboard', 0)
d = add_box(0, 0, fb + 0.1, (w*0.75)/2, (l*0.7)/2, 0.2)
deck_mesh = join_objects([d], f"deck_{ship_type}")
dv = len(deck_mesh.data.vertices) if deck_mesh else 0
print(f"DIAG: deck_mesh: {dv} verts")

# Step 5: Check scene
all_objs = list(bpy.data.objects)
print(f"DIAG: Scene has {len(all_objs)} objects total")
for o in all_objs:
    ov = len(o.data.vertices) if hasattr(o, 'data') and hasattr(o.data, 'vertices') else -1
    print(f"  '{o.name}': {ov} verts, parent={o.parent.name if o.parent else 'None'}")

# Step 6: Parent and join
if super_mesh:
    super_mesh.parent = hull_obj
if deck_mesh:
    deck_mesh.parent = hull_obj

print(f"DIAG: hull children={len(list(hull_obj.children_recursive))}")

bpy.ops.object.select_all(action='DESELECT')
for obj in [hull_obj, super_mesh, deck_mesh]:
    if obj:
        obj.select_set(True)
        for child in obj.children_recursive:
            child.select_set(True)

try:
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
except Exception as e:
    print(f"DIAG: transform_apply error: {e}")

bpy.ops.object.select_all(action='DESELECT')
hull_obj.select_set(True)
bpy.context.view_layer.objects.active = hull_obj
for part in [super_mesh, deck_mesh]:
    if part: part.select_set(True)
for child in hull_obj.children_recursive:
    child.select_set(True)

sel_count = len(bpy.context.selected_objects)
print(f"DIAG: Selected for final join: {sel_count}")

bpy.ops.object.join()

final_verts = len(hull_obj.data.vertices)
final_faces = len(hull_obj.data.polygons)
final_mats = len(hull_obj.data.materials)
print(f"\n{'='*60}")
print(f"FINAL: {final_verts} verts, {final_faces} faces, {final_mats} materials")
print(f"Hull was: {hull_verts} verts")
print(f"Detail was: {total_detail_verts} verts")  
print(f"Gain: +{final_verts - hull_verts} verts from superstructure")
if final_verts > hull_verts + 500:
    print("STATUS: OK - Superstructure geometry present")
else:
    print("STATUS: FAIL - Superstructure geometry LOST!")
print(f"{'='*60}")
