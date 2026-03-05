"""Run full ship generator export and inspect final mesh stats before/after GLB write."""
import sys, os, math
sys.path.insert(0, r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender")

import bpy
from ship_generator import create_ship

output_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"

for ship_type in ['battleship', 'cruiser', 'destroyer', 'carrier', 'torpedo_boat', 'submarine']:
    create_ship(ship_type, output_dir)
    
    # After create_ship, hull_obj should be the active object
    hull = bpy.context.view_layer.objects.active
    if hull and hull.data:
        v = len(hull.data.vertices)
        f = len(hull.data.polygons)
        m = len(hull.data.materials)
        file_path = os.path.join(output_dir, f"ship_{ship_type}_v24.glb")
        file_kb = os.path.getsize(file_path) / 1024 if os.path.exists(file_path) else 0
        print(f"EXPORT {ship_type}: {v} verts, {f} faces, {m} materials, {file_kb:.0f}KB")
    else:
        print(f"EXPORT {ship_type}: NO ACTIVE OBJECT!")
