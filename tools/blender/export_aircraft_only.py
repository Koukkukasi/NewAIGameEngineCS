"""
Export aircraft models — runs via ship_generator.py functions.
Usage: blender --background --python export_aircraft_only.py
"""
import sys, os

sys.path.insert(0, os.path.dirname(__file__))
from ship_generator import clear_scene, create_aircraft, create_torpedo_bomber

import bpy

output_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
os.makedirs(output_dir, exist_ok=True)

def export_glb(obj, filename):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    out_path = os.path.join(output_dir, filename)
    try:
        bpy.ops.export_scene.gltf(
            filepath=out_path, export_format='GLB',
            use_selection=True, export_apply=True,
            export_normals=True, export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=out_path, export_format='GLB',
            use_selection=True, export_normals=True,
        )
    print(f"✅ Exported {filename} to {out_path}")

# Export standard bomber
clear_scene()
bomber = create_aircraft('bomber')
export_glb(bomber, "aircraft_bomber_v7.glb")

# Export torpedo bomber
clear_scene()
torp_bomber = create_torpedo_bomber()
export_glb(torp_bomber, "aircraft_torpedo_bomber_v7.glb")
