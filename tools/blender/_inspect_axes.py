"""Quick inspection: import a working ship model and report which axis the bow faces."""
import bpy, mathutils, os

MODELS = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()

# Import a ship that works correctly in-game
ship = os.path.join(MODELS, "ship_destroyer_v24.glb")
if not os.path.exists(ship):
    # Try another
    for f in os.listdir(MODELS):
        if f.startswith("ship_") and f.endswith(".glb"):
            ship = os.path.join(MODELS, f)
            break

print(f"\nInspecting: {os.path.basename(ship)}")
bpy.ops.import_scene.gltf(filepath=ship)

mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
if not mesh_objs:
    print("No meshes found"); exit()

# Compute bounding box
mn = mathutils.Vector((1e9,1e9,1e9))
mx = mathutils.Vector((-1e9,-1e9,-1e9))
for o in mesh_objs:
    for v in o.data.vertices:
        co = o.matrix_world @ v.co
        for i in range(3):
            mn[i] = min(mn[i], co[i])
            mx[i] = max(mx[i], co[i])

size = mx - mn
center = (mn + mx) / 2
print(f"Size: X={size.x:.2f} Y={size.y:.2f} Z={size.z:.2f}")
print(f"Center: ({center.x:.2f}, {center.y:.2f}, {center.z:.2f})")

# The longest axis is the ship's length (bow-to-stern)
dims = [('X', size.x), ('Y', size.y), ('Z', size.z)]
dims.sort(key=lambda d: d[1], reverse=True)
print(f"\nLongest axis (bow-stern): {dims[0][0]} = {dims[0][1]:.2f}")
print(f"Medium axis (beam):      {dims[1][0]} = {dims[1][1]:.2f}")
print(f"Shortest axis (height):  {dims[2][0]} = {dims[2][1]:.2f}")
print(f"\n=> Ship bow faces along {dims[0][0]} axis in Blender after GLTF import")

# Also inspect the aircraft
print("\n" + "="*50)
for ac in ["aircraft_fighter_v8.glb", "aircraft_bomber_v8.glb", "aircraft_torpedo_bomber_v8.glb"]:
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    
    path = os.path.join(MODELS, ac)
    if not os.path.exists(path): continue
    
    bpy.ops.import_scene.gltf(filepath=path)
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    
    mn = mathutils.Vector((1e9,1e9,1e9))
    mx = mathutils.Vector((-1e9,-1e9,-1e9))
    for o in mesh_objs:
        for v in o.data.vertices:
            co = o.matrix_world @ v.co
            for i in range(3):
                mn[i] = min(mn[i], co[i])
                mx[i] = max(mx[i], co[i])
    size = mx - mn
    dims = [('X', size.x), ('Y', size.y), ('Z', size.z)]
    dims.sort(key=lambda d: d[1], reverse=True)
    print(f"\n{ac}:")
    print(f"  Size: X={size.x:.2f} Y={size.y:.2f} Z={size.z:.2f}")
    print(f"  Longest (nose): {dims[0][0]}={dims[0][1]:.2f}")
    print(f"  Medium (wing):  {dims[1][0]}={dims[1][1]:.2f}")
    print(f"  Short (height): {dims[2][0]}={dims[2][1]:.2f}")

print("\nINSPECT_DONE")
