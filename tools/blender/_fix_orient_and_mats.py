"""
Fix aircraft: rotate nose from +Z to +Y (Blender convention) so GLTF export
maps it to -Z (game forward via CreateWorld). Also override dark materials
to neutral light grey for faction color tinting.

Blender → GLTF axis mapping:
  Blender X → GLTF X
  Blender Y → GLTF -Z  (forward!)
  Blender Z → GLTF Y   (up)

Game uses CreateWorld(forward) which aligns model -Z to forward.
So model nose must be at GLTF -Z = Blender +Y.

Current models have: wingspan=X, height=Y, nose=Z
Need:                wingspan=X, height=Z, nose=Y  (rotate -90° around X)
"""
import bpy, os, math, mathutils

MODELS_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
RENDER_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender\sculptor_output"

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
    for i in bpy.data.images:
        if i.users == 0: bpy.data.images.remove(i)

for glb_name in AIRCRAFT:
    glb_path = os.path.join(MODELS_DIR, glb_name)
    if not os.path.exists(glb_path):
        print(f"  SKIP: {glb_name}")
        continue
    
    print(f"\n{'='*50}")
    print(f"  Fixing: {glb_name}")
    print(f"{'='*50}")
    
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=glb_path)
    
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    if not mesh_objs:
        print("  ERROR: No meshes"); continue
    
    # Select all and apply transforms
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = mesh_objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    
    # STEP 1: Rotate -90° around X to swap Y↔Z
    # This puts nose from +Z to +Y, height from +Y to +Z
    for obj in mesh_objs:
        obj.rotation_euler = (math.radians(-90), 0, 0)
    
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = mesh_objs[0]
    bpy.ops.object.transform_apply(rotation=True)
    
    # Verify orientation
    mn = mathutils.Vector((1e9,1e9,1e9))
    mx = mathutils.Vector((-1e9,-1e9,-1e9))
    for obj in mesh_objs:
        for v in obj.data.vertices:
            co = obj.matrix_world @ v.co
            for i in range(3):
                mn[i] = min(mn[i], co[i])
                mx[i] = max(mx[i], co[i])
    size = mx - mn
    print(f"  After rotation: X={size.x:.2f} Y={size.y:.2f} Z={size.z:.2f}")
    print(f"  (X=wingspan, Y=nose→tail, Z=height)")
    
    # STEP 2: Fix materials - override to light neutral grey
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
                    print(f"  Material fixed: {mat.name}")
                    break
    
    # STEP 3: Re-export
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
    print(f"  Exported: {fs:.0f} KB")

print("\n✅ All aircraft: orientation fixed + materials brightened")
print("ORIENT_FIX_DONE")
