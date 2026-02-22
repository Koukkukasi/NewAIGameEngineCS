import bpy
import os
import math
import mathutils

# Paths
model_path = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\ship_battleship.glb"
output_path = r"C:\Users\ilmiv\.gemini\antigravity\brain\1d10f305-33b6-4355-9524-0ece7ec8c1e4\battleship_v10_bismarck.png"

# 1. Clear scene
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()

# 2. Import GLB
bpy.ops.import_scene.gltf(filepath=model_path)

# 3. Auto-fit bounding box
obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
min_vec = mathutils.Vector((float('inf'), float('inf'), float('inf')))
max_vec = mathutils.Vector((float('-inf'), float('-inf'), float('-inf')))
for obj in obs:
    for corner in obj.bound_box:
        wc = obj.matrix_world @ mathutils.Vector(corner)
        for i in range(3):
            min_vec[i] = min(min_vec[i], wc[i])
            max_vec[i] = max(max_vec[i], wc[i])

center = (min_vec + max_vec) / 2
ship_length = max_vec.y - min_vec.y
ship_height = max_vec.z - min_vec.z

print(f"Ship BBox: Length={ship_length:.1f}, Height={ship_height:.1f}, Center={center}")

# 4. PURE SIDE VIEW — Camera on +X axis looking toward -X
bpy.ops.object.camera_add(location=(ship_length * 2, center.y, center.z))
cam = bpy.context.active_object
cam.rotation_euler = (math.radians(90), 0, math.radians(90))
cam.data.type = 'ORTHO'
cam.data.ortho_scale = ship_length * 1.05  # Tight fit with 5% margin
cam.data.clip_start = 0.1
cam.data.clip_end = 5000
bpy.context.scene.camera = cam

# 5. Render Settings (White Background Silhouette)
bpy.context.scene.render.engine = 'BLENDER_WORKBENCH'
bpy.context.scene.display.shading.light = 'FLAT'
bpy.context.scene.display.shading.color_type = 'SINGLE'
bpy.context.scene.display.shading.single_color = (0, 0, 0)

bpy.context.scene.world.use_nodes = False
bpy.context.scene.world.color = (1, 1, 1)

bpy.context.scene.render.resolution_x = 1024
bpy.context.scene.render.resolution_y = 512
bpy.context.scene.render.film_transparent = False

# 6. Render
bpy.context.scene.render.filepath = output_path
bpy.ops.render.render(write_still=True)
print(f"DONE: {output_path}")
