"""Inspect exported GLB files: count nodes, meshes, primitives, materials, vertex counts."""
import sys, os
sys.path.insert(0, r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender")

# Use Blender's built-in JSON parser for glTF
import json, struct

def inspect_glb(path):
    """Read GLB binary header and JSON chunk to count resources."""
    with open(path, 'rb') as f:
        # GLB header: magic(4) version(4) length(4)
        magic = f.read(4)
        if magic != b'glTF':
            print(f"  NOT A GLB FILE")
            return
        version, total_len = struct.unpack('<II', f.read(8))
        
        # Chunk 0: JSON
        chunk_len, chunk_type = struct.unpack('<II', f.read(8))
        json_data = f.read(chunk_len).decode('utf-8')
        gltf = json.loads(json_data)
        
        # Count resources
        meshes = gltf.get('meshes', [])
        nodes = gltf.get('nodes', [])
        materials = gltf.get('materials', [])
        accessors = gltf.get('accessors', [])
        
        total_verts = 0
        total_prims = 0
        for mi, mesh in enumerate(meshes):
            prims = mesh.get('primitives', [])
            total_prims += len(prims)
            for pi, prim in enumerate(prims):
                attrs = prim.get('attributes', {})
                pos_idx = attrs.get('POSITION')
                if pos_idx is not None and pos_idx < len(accessors):
                    count = accessors[pos_idx].get('count', 0)
                    total_verts += count
                    mat_idx = prim.get('material', -1)
                    mat_name = materials[mat_idx].get('name', '?') if 0 <= mat_idx < len(materials) else 'none'
        
        mat_names = [m.get('name', '?') for m in materials]
        
        print(f"  Meshes: {len(meshes)}, Primitives: {total_prims}, Vertices: {total_verts}")
        print(f"  Materials: {len(materials)} -> {mat_names}")
        print(f"  Nodes: {len(nodes)}, Accessors: {len(accessors)}")

models_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
for ship_type in ['battleship', 'cruiser', 'destroyer', 'torpedo_boat', 'submarine', 'carrier']:
    path = os.path.join(models_dir, f"ship_{ship_type}_v24.glb")
    if os.path.exists(path):
        size_kb = os.path.getsize(path) / 1024
        print(f"\n{ship_type} ({size_kb:.0f}KB):")
        try:
            inspect_glb(path)
        except Exception as e:
            print(f"  ERROR: {e}")
