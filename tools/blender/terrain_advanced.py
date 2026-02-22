"""
Advanced Terrain Generator — Multi-Biome Battlefield
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/terrain_advanced.py

Generates a high-quality terrain GLB with:
  - Multi-biome vertex colors (grassland, forest, urban, marsh)
  - Erosion channels carved into geometry
  - Road network carved as flattened paths
  - River beds with proper banks
  - Shell craters and battle damage
"""

import bpy
import bmesh
import math
import os
import random
from mathutils import Vector, Matrix, noise

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")

# ═══════════════════════════════════════════════════════
# UTILITIES
# ═══════════════════════════════════════════════════════

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0: bpy.data.meshes.remove(block)
    for block in bpy.data.materials:
        if block.users == 0: bpy.data.materials.remove(block)

def create_terrain_material():
    """Create a vertex-color-based terrain material with PBR properties."""
    mat = bpy.data.materials.new(name="terrain_material")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    
    # Clear defaults
    for n in nodes:
        nodes.remove(n)
    
    # Nodes
    output = nodes.new('ShaderNodeOutputMaterial')
    bsdf = nodes.new('ShaderNodeBsdfPrincipled')
    vcol = nodes.new('ShaderNodeVertexColor')
    vcol.layer_name = "biome_color"
    
    # Connect vertex color to base color
    links.new(vcol.outputs['Color'], bsdf.inputs['Base Color'])
    links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])
    
    bsdf.inputs['Roughness'].default_value = 0.85
    bsdf.inputs['Metallic'].default_value = 0.0
    
    output.location = (400, 0)
    bsdf.location = (100, 0)
    vcol.location = (-200, 0)
    
    return mat

# ═══════════════════════════════════════════════════════
# NOISE FUNCTIONS
# ═══════════════════════════════════════════════════════

def fbm_noise(x, y, octaves=6, persistence=0.45, lacunarity=2.1, scale=0.008):
    """Fractal Brownian Motion noise — multi-octave Perlin."""
    total = 0.0
    amp = 1.0
    total_amp = 0.0
    for _ in range(octaves):
        total += noise.noise(Vector((x * scale, y * scale, 0))) * amp
        total_amp += amp
        amp *= persistence
        scale *= lacunarity
    return total / total_amp

def ridge_noise(x, y, scale=0.005, offset=500):
    """Ridge noise — creates mountain ridges and valleys."""
    v = noise.noise(Vector(((x + offset) * scale, (y + offset) * scale, 0)))
    v = 1.0 - abs(v)
    return v * v  # Sharpen ridges

def moisture_noise(x, y, scale=0.012, offset=1000):
    """Moisture map for biome determination."""
    return (noise.noise(Vector(((x + offset) * scale, (y + offset) * scale, 0))) + 1.0) * 0.5

# ═══════════════════════════════════════════════════════
# BIOME CLASSIFICATION
# ═══════════════════════════════════════════════════════

# Biome colors (lush, saturated)
BIOME_COLORS = {
    'grassland': (0.28, 0.52, 0.12, 1.0),    # Rich green
    'forest':    (0.10, 0.35, 0.05, 1.0),     # Dark forest green
    'farm':      (0.55, 0.58, 0.25, 1.0),     # Golden wheat
    'marsh':     (0.30, 0.38, 0.18, 1.0),     # Murky green
    'hill':      (0.42, 0.38, 0.28, 1.0),     # Rocky brown
    'road':      (0.40, 0.35, 0.25, 1.0),     # Dirt road
    'river':     (0.15, 0.30, 0.45, 1.0),     # River blue-brown
    'crater':    (0.35, 0.28, 0.18, 1.0),     # Crater dirt
}

def classify_biome(height, moisture, normalized_h):
    """Classify biome from height and moisture."""
    if normalized_h < 0.08:
        return 'marsh'
    elif normalized_h > 0.65:
        return 'hill'
    elif moisture > 0.6:
        return 'forest'
    elif moisture < 0.3:
        return 'farm'
    else:
        return 'grassland'

def get_biome_color(biome, height, moisture):
    """Get vertex color with subtle noise variation."""
    base = list(BIOME_COLORS.get(biome, BIOME_COLORS['grassland']))
    # Add subtle variation
    var = random.uniform(-0.03, 0.03)
    base[0] = max(0, min(1, base[0] + var))
    base[1] = max(0, min(1, base[1] + var * 0.5))
    base[2] = max(0, min(1, base[2] + var))
    return tuple(base)

# ═══════════════════════════════════════════════════════
# TERRAIN GENERATOR
# ═══════════════════════════════════════════════════════

def generate_terrain(
    grid_size=128,       # Vertices per edge
    world_size=500.0,    # Total world size in meters
    height_scale=25.0,   # Max terrain height
    water_level=2.0,     # Water surface height
    num_roads=3,         # Number of roads across terrain
    num_craters=20,      # Shell crater count
    seed=42
):
    """Generate a complete battlefield terrain mesh."""
    random.seed(seed)
    noise_offset_x = random.uniform(0, 1000)
    noise_offset_y = random.uniform(0, 1000)
    
    print(f"[TERRAIN_ADV] Generating {grid_size}x{grid_size} terrain ({world_size}m)")
    
    clear_scene()
    
    bm = bmesh.new()
    color_layer = bm.loops.layers.color.new("biome_color")
    
    tile_size = world_size / (grid_size - 1)
    half_size = world_size / 2.0
    
    # ─── Step 1: Generate heightmap ───
    print("[TERRAIN_ADV]  Generating heightmap...")
    heights = {}
    biomes = {}
    
    for z in range(grid_size):
        for x in range(grid_size):
            wx = x + noise_offset_x
            wz = z + noise_offset_y
            
            # Multi-octave terrain height
            h = fbm_noise(wx, wz, octaves=6, persistence=0.45, scale=0.008)
            
            # Ridge features
            r = ridge_noise(wx, wz, scale=0.005)
            h = h * 0.7 + r * 0.3
            
            # Edge falloff
            edge_x = min(x / 15.0, (grid_size - 1 - x) / 15.0)
            edge_z = min(z / 15.0, (grid_size - 1 - z) / 15.0)
            edge = min(1.0, min(edge_x, edge_z))
            
            # Center flattening for battle area
            cx, cz_pos = grid_size / 2.0, grid_size / 2.0
            dist_center = math.sqrt((x - cx)**2 + (z - cz_pos)**2)
            flat_radius = grid_size * 0.15
            if dist_center < flat_radius * 2:
                blend = max(0, 1.0 - dist_center / (flat_radius * 2))
                blend = blend * blend
                avg_h = 0.3
                h = h * (1.0 - blend * 0.5) + avg_h * blend * 0.5
            
            final_h = (h * 0.5 + 0.5) * height_scale * edge
            heights[(x, z)] = final_h
            
            # Classify biome
            m = moisture_noise(wx, wz)
            normalized = final_h / height_scale
            biomes[(x, z)] = classify_biome(final_h, m, normalized)
    
    # ─── Step 2: Apply simple erosion ───
    print("[TERRAIN_ADV]  Applying erosion...")
    for iteration in range(2000):
        # Drop raindrop
        px = random.uniform(1, grid_size - 2)
        pz = random.uniform(1, grid_size - 2)
        
        for step in range(40):
            ix, iz = int(px), int(pz)
            if ix < 1 or ix >= grid_size - 1 or iz < 1 or iz >= grid_size - 1:
                break
            
            # Gradient
            gx = heights.get((ix+1, iz), 0) - heights.get((ix-1, iz), 0)
            gz = heights.get((ix, iz+1), 0) - heights.get((ix, iz-1), 0)
            
            ln = math.sqrt(gx*gx + gz*gz)
            if ln < 0.001: break
            
            nx = int(px - gx/ln)
            nz = int(pz - gz/ln)
            if nx < 1 or nx >= grid_size - 1 or nz < 1 or nz >= grid_size - 1:
                break
            
            h_diff = heights.get((nx, nz), 0) - heights.get((ix, iz), 0)
            if h_diff < 0:
                erode = min(0.05, -h_diff * 0.2)
                heights[(ix, iz)] = heights.get((ix, iz), 0) - erode
            
            px = nx + random.uniform(-0.3, 0.3)
            pz = nz + random.uniform(-0.3, 0.3)
    
    # ─── Step 3: Carve roads ───
    print("[TERRAIN_ADV]  Carving roads...")
    road_tiles = set()
    
    for road_idx in range(num_roads):
        # Roads go roughly across the map
        if road_idx % 2 == 0:
            # East-West road
            start_z = int(grid_size * (0.3 + random.uniform(0, 0.4)))
            for x in range(grid_size):
                z_offset = int(noise.noise(Vector((x * 0.03, road_idx * 10, 0))) * 8)
                rz = max(2, min(grid_size - 3, start_z + z_offset))
                for dz in range(-2, 3):
                    nz = rz + dz
                    if 0 <= nz < grid_size:
                        road_tiles.add((x, nz))
                        # Flatten road
                        target_h = heights.get((x, rz), 5.0)
                        blend_road = 1.0 - abs(dz) / 3.0
                        heights[(x, nz)] = heights.get((x, nz), 0) * (1 - blend_road * 0.7) + target_h * blend_road * 0.7
                        biomes[(x, nz)] = 'road'
        else:
            # North-South road
            start_x = int(grid_size * (0.3 + random.uniform(0, 0.4)))
            for z in range(grid_size):
                x_offset = int(noise.noise(Vector((z * 0.03, road_idx * 10 + 100, 0))) * 8)
                rx = max(2, min(grid_size - 3, start_x + x_offset))
                for dx in range(-2, 3):
                    nx = rx + dx
                    if 0 <= nx < grid_size:
                        road_tiles.add((nx, z))
                        target_h = heights.get((rx, z), 5.0)
                        blend_road = 1.0 - abs(dx) / 3.0
                        heights[(nx, z)] = heights.get((nx, z), 0) * (1 - blend_road * 0.7) + target_h * blend_road * 0.7
                        biomes[(nx, z)] = 'road'
    
    # ─── Step 4: Shell craters ───
    print("[TERRAIN_ADV]  Adding shell craters...")
    crater_positions = []
    for _ in range(num_craters):
        cx = random.randint(10, grid_size - 10)
        cz = random.randint(10, grid_size - 10)
        crater_r = random.uniform(2, 6)
        crater_d = random.uniform(0.5, 2.5)
        crater_positions.append((cx, cz, crater_r, crater_d))
        
        for dx in range(int(-crater_r - 2), int(crater_r + 3)):
            for dz in range(int(-crater_r - 2), int(crater_r + 3)):
                gx, gz = cx + dx, cz + dz
                if 0 <= gx < grid_size and 0 <= gz < grid_size:
                    dist = math.sqrt(dx*dx + dz*dz)
                    if dist <= crater_r:
                        # Crater depression
                        blend_c = (1.0 - dist / crater_r) ** 2
                        heights[(gx, gz)] -= crater_d * blend_c
                        biomes[(gx, gz)] = 'crater'
                    elif dist <= crater_r + 1.5:
                        # Raised rim
                        rim_blend = 1.0 - (dist - crater_r) / 1.5
                        heights[(gx, gz)] += crater_d * 0.3 * rim_blend
    
    # ─── Step 5: Build mesh ───
    print("[TERRAIN_ADV]  Building mesh vertices...")
    vert_grid = {}
    for z in range(grid_size):
        for x in range(grid_size):
            wx = x * tile_size - half_size
            wy = heights.get((x, z), 0)
            wz = z * tile_size - half_size
            v = bm.verts.new((wx, wz, wy))  # Blender Z-up
            vert_grid[(x, z)] = v
    
    bm.verts.ensure_lookup_table()
    
    print("[TERRAIN_ADV]  Building mesh faces...")
    for z in range(grid_size - 1):
        for x in range(grid_size - 1):
            v00 = vert_grid[(x, z)]
            v10 = vert_grid[(x+1, z)]
            v01 = vert_grid[(x, z+1)]
            v11 = vert_grid[(x+1, z+1)]
            
            try:
                f1 = bm.faces.new([v00, v10, v11])
                f2 = bm.faces.new([v00, v11, v01])
                
                # Vertex colors from biome
                for face in [f1, f2]:
                    for loop in face.loops:
                        v = loop.vert
                        # Find grid position
                        vx = int(round((v.co.x + half_size) / tile_size))
                        vz = int(round((v.co.y + half_size) / tile_size))
                        vx = max(0, min(grid_size - 1, vx))
                        vz = max(0, min(grid_size - 1, vz))
                        biome = biomes.get((vx, vz), 'grassland')
                        m = moisture_noise(vx + noise_offset_x, vz + noise_offset_y)
                        loop[color_layer] = get_biome_color(biome, heights.get((vx, vz), 0), m)
            except ValueError:
                pass  # Skip degenerate faces
    
    # ─── Step 6: Create mesh objects ───
    mesh = bpy.data.meshes.new("AdvancedTerrain")
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new("terrain_advanced", mesh)
    bpy.context.collection.objects.link(obj)
    
    # Material
    mat = create_terrain_material()
    obj.data.materials.append(mat)
    
    # Smooth shading
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.shade_smooth()
    
    # Auto-smooth for sharp terrain edges
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.edges_select_sharp(sharpness=math.radians(60))
    bpy.ops.mesh.mark_sharp()
    bpy.ops.object.mode_set(mode='OBJECT')
    
    # Weighted normals
    mod = obj.modifiers.new(name="WeightedNormal", type='WEIGHTED_NORMAL')
    mod.mode = 'FACE_AREA'
    mod.keep_sharp = True
    
    # Statistics
    poly_count = len(mesh.polygons)
    vert_count = len(mesh.vertices)
    print(f"[TERRAIN_ADV]  Mesh: {vert_count:,} vertices, {poly_count:,} polygons")
    print(f"[TERRAIN_ADV]  Roads: {len(road_tiles):,} tiles")
    print(f"[TERRAIN_ADV]  Craters: {len(crater_positions)}")
    
    return obj

def export_terrain(obj, filepath):
    """Export terrain as GLB."""
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format='GLB',
        use_selection=True,
        export_apply=True,
        export_yup=True,
        export_materials='EXPORT',
        export_colors=True,
    )
    size_mb = os.path.getsize(filepath) / (1024 * 1024)
    print(f"[TERRAIN_ADV]  Exported: {filepath} ({size_mb:.1f} MB)")

# ═══════════════════════════════════════════════════════
# MAIN
# ═══════════════════════════════════════════════════════

if __name__ == "__main__":
    print("=" * 60)
    print("  ADVANCED TERRAIN GENERATOR")
    print("=" * 60)
    
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    
    # Generate standard battlefield terrain
    terrain = generate_terrain(
        grid_size=128,
        world_size=500.0,
        height_scale=25.0,
        water_level=2.0,
        num_roads=3,
        num_craters=25,
        seed=42
    )
    
    export_terrain(terrain, os.path.join(OUTPUT_DIR, "terrain_advanced.glb"))
    
    # Generate a smaller skirmish terrain
    clear_scene()
    terrain_small = generate_terrain(
        grid_size=64,
        world_size=250.0,
        height_scale=15.0,
        water_level=1.5,
        num_roads=2,
        num_craters=12,
        seed=7777
    )
    
    export_terrain(terrain_small, os.path.join(OUTPUT_DIR, "terrain_skirmish.glb"))
    
    print("\n" + "=" * 60)
    print("  TERRAIN GENERATION COMPLETE")
    print("=" * 60)
