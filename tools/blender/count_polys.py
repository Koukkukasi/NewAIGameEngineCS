"""Count polygons in each ship v8 GLB model"""
import bpy
import os
import glob

model_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"

for glb in sorted(glob.glob(os.path.join(model_dir, "ship_*_v8.glb"))):
    # Clear scene
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)
    
    # Import GLB
    bpy.ops.import_scene.gltf(filepath=glb)
    
    total_verts = 0
    total_faces = 0
    total_tris = 0
    for obj in bpy.context.scene.objects:
        if obj.type == 'MESH':
            mesh = obj.data
            total_verts += len(mesh.vertices)
            total_faces += len(mesh.polygons)
            total_tris += sum(len(p.vertices) - 2 for p in mesh.polygons)
    
    name = os.path.basename(glb)
    print(f"{name:35s} | Verts: {total_verts:6d} | Faces: {total_faces:6d} | Tris: {total_tris:6d}")

print("\nDone!")
