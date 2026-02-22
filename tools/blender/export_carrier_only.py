"""
Export only the carrier model — runs via ship_generator.py functions.
Usage: blender --background --python export_carrier_only.py
"""
import sys, os

# Ensure the ship_generator module can be imported
sys.path.insert(0, os.path.dirname(__file__))

from ship_generator import clear_scene, create_ship

import bpy

output_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
os.makedirs(output_dir, exist_ok=True)

# Generate the carrier using the full create_ship pipeline (hull + superstructure + markings)
create_ship('carrier', output_dir)

# Find ALL carrier-related objects (main hull + white markings)
carrier_objs = []
for obj in bpy.data.objects:
    if 'carrier' in obj.name.lower() or 'marking' in obj.name.lower():
        carrier_objs.append(obj)

if carrier_objs:
    bpy.ops.object.select_all(action='DESELECT')
    for obj in carrier_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = carrier_objs[0]

    out_path = os.path.join(output_dir, "ship_carrier_v7.glb")
    try:
        bpy.ops.export_scene.gltf(
            filepath=out_path,
            export_format='GLB',
            use_selection=True,
            export_apply=True,
            export_normals=True,
            export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=out_path,
            export_format='GLB',
            use_selection=True,
            export_normals=True,
        )
    print(f"✅ Exported ship_carrier_v7.glb to {out_path}")
else:
    print("❌ Could not find carrier objects!")
