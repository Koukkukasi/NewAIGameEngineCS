"""
Fix aircraft materials: override dark Sketchfab materials with light neutral
colors so the game's faction color tinting works (shader multiplies base × color).
"""
import bpy, os, mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"

AIRCRAFT = [
    "aircraft_fighter_v8.glb",
    "aircraft_bomber_v8.glb",
    "aircraft_torpedo_bomber_v8.glb",
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for b in bpy.data.meshes:
        if b.users == 0: bpy.data.meshes.remove(b)
    for m in bpy.data.materials:
        if m.users == 0: bpy.data.materials.remove(m)

for glb_name in AIRCRAFT:
    glb_path = os.path.join(MODELS_DIR, glb_name)
    if not os.path.exists(glb_path):
        print(f"  SKIP: {glb_name}")
        continue
    
    print(f"\n{'='*50}")
    print(f"  Fixing materials: {glb_name}")
    print(f"{'='*50}")
    
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=glb_path)
    
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    
    # Override ALL materials to be light neutral grey
    # This lets the game's Color tinting show vibrant faction colors
    for obj in mesh_objs:
        for slot in obj.material_slots:
            mat = slot.material
            if mat is None:
                continue
            
            # Access the Principled BSDF
            if not mat.use_nodes:
                try:
                    mat.use_nodes = True
                except:
                    pass
            
            if mat.node_tree is None:
                continue
            
            bsdf = None
            for node in mat.node_tree.nodes:
                if node.type == 'BSDF_PRINCIPLED':
                    bsdf = node
                    break
            
            if bsdf:
                old_color = list(bsdf.inputs['Base Color'].default_value)
                # Set to light neutral grey (0.75) — bright enough for color tinting
                bsdf.inputs['Base Color'].default_value = (0.75, 0.75, 0.75, 1.0)
                bsdf.inputs['Roughness'].default_value = 0.6
                bsdf.inputs['Metallic'].default_value = 0.2
                print(f"  {mat.name}: ({old_color[0]:.2f},{old_color[1]:.2f},{old_color[2]:.2f}) -> (0.75, 0.75, 0.75)")
            else:
                print(f"  {mat.name}: No Principled BSDF found")
    
    # Re-export
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = mesh_objs[0]
    
    try:
        bpy.ops.export_scene.gltf(
            filepath=glb_path, export_format='GLB',
            use_selection=True, export_apply=True,
            export_normals=True, export_materials='EXPORT',
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=glb_path, export_format='GLB',
            use_selection=True, export_normals=True,
        )
    
    fs = os.path.getsize(glb_path) / 1024
    print(f"  Re-exported: {fs:.0f} KB")

print("\n✅ All materials fixed to light grey")
print("MATERIAL_FIX_DONE")
