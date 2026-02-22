"""
Flat terrain generator — produces a simple 200x200 flat green ground mesh.
No height variation, uniform dark green vertex color.
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/flat_terrain.py
"""
import bpy
import bmesh
import os

TERRAIN_SIZE = 8000.0   # 8km to ensure edges never visible
SUBDIVISIONS = 100      # 100x100 grid = enough resolution
TILE = TERRAIN_SIZE / SUBDIVISIONS

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")
OUTPUT_FILE = os.path.join(OUTPUT_DIR, "terrain_flat.glb")

# Clean scene
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()

# Create mesh
mesh = bpy.data.meshes.new("FlatTerrain")
bm = bmesh.new()

half = TERRAIN_SIZE / 2.0
verts = []
for gz in range(SUBDIVISIONS + 1):
    row = []
    for gx in range(SUBDIVISIONS + 1):
        x = -half + gx * TILE
        z = -half + gz * TILE
        v = bm.verts.new((x, 0.0, z))
        row.append(v)
    verts.append(row)

bm.verts.ensure_lookup_table()

# Create faces
for gz in range(SUBDIVISIONS):
    for gx in range(SUBDIVISIONS):
        v0 = verts[gz][gx]
        v1 = verts[gz][gx + 1]
        v2 = verts[gz + 1][gx + 1]
        v3 = verts[gz + 1][gx]
        bm.faces.new([v0, v1, v2, v3])

bm.faces.ensure_lookup_table()

# Uniform vertex color — dark battlefield green
color_layer = bm.loops.layers.color.new("Col")
for face in bm.faces:
    for loop in face.loops:
        loop[color_layer] = (0.22, 0.35, 0.14, 1.0)

bm.to_mesh(mesh)
bm.free()

# Create object
obj = bpy.data.objects.new("FlatTerrain", mesh)
bpy.context.collection.objects.link(obj)
obj.select_set(True)
bpy.context.view_layer.objects.active = obj

# Material
mat = bpy.data.materials.new("GroundMat")
mat.use_nodes = True
nodes = mat.node_tree.nodes
links = mat.node_tree.links
nodes.clear()
output = nodes.new('ShaderNodeOutputMaterial')
bsdf = nodes.new('ShaderNodeBsdfPrincipled')
vcol = nodes.new('ShaderNodeVertexColor')
vcol.layer_name = "Col"
links.new(vcol.outputs['Color'], bsdf.inputs['Base Color'])
bsdf.inputs['Roughness'].default_value = 1.0
bsdf.inputs['Metallic'].default_value = 0.0
links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])
obj.data.materials.append(mat)

# Flat shading
bpy.ops.object.shade_flat()

# Export
os.makedirs(OUTPUT_DIR, exist_ok=True)
bpy.ops.export_scene.gltf(
    filepath=OUTPUT_FILE,
    export_format='GLB',
    use_selection=True,
    export_apply=True,
    export_normals=True,
)
print(f"[TERRAIN] ✅ Flat terrain exported to {OUTPUT_FILE}")
print(f"[TERRAIN] Size: {TERRAIN_SIZE}m, Grid: {SUBDIVISIONS}x{SUBDIVISIONS}")
