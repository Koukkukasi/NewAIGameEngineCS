"""
Terrain Generator for Tank Game — High-quality Blender terrain mesh with real slopes.
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/terrain_generator.py

Produces: src/Games/TankGame/Assets/Models/terrain_battlefield.glb
The mesh has a noise-displaced top surface with visible rolling hills,
multi-biome vertex coloring, vertical side walls, and a flat bottom.
"""

import bpy
import bmesh
import math
import os

# ═══════════════════════════════════════════════════════
# CONFIGURATION
# ═══════════════════════════════════════════════════════

TERRAIN_SIZE = 4000.0    # 4km x 4km battlefield
SUBDIVISIONS = 200       # 200x200 grid — 20m per tile
TILE_SIZE = TERRAIN_SIZE / SUBDIVISIONS  # 20m per tile
BOTTOM_Y = -40.0         # Bottom of terrain slab

# 4-octave height parameters
HEIGHT_SCALE_BROAD  = 15.0   # Major rolling hills
HEIGHT_SCALE_MEDIUM = 6.0    # Medium ridges
HEIGHT_SCALE_FINE   = 2.5    # Undulations
HEIGHT_SCALE_MICRO  = 1.0    # Micro-detail

FREQ_BROAD  = 0.0004
FREQ_MEDIUM = 0.0012
FREQ_FINE   = 0.003
FREQ_MICRO  = 0.008

# Directional ridge parameters (NW-SE aligned)
RIDGE_STRENGTH = 8.0
RIDGE_FREQ = 0.0008
RIDGE_ANGLE = math.radians(135)  # NW-SE direction

# Output
SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")
OUTPUT_FILE = os.path.join(OUTPUT_DIR, "terrain_battlefield.glb")


# ═══════════════════════════════════════════════════════
# NOISE — deterministic hash-based coherent noise (matches C#)
# ═══════════════════════════════════════════════════════

def _hash(ix, iz):
    n = ix * 374761393 + iz * 668265263
    n = (n ^ (n >> 13)) * 1274126177
    n = n & 0x7FFFFFFF
    return n / 0x7FFFFFFF * 2.0 - 1.0

def smooth_noise(x, z):
    ix = math.floor(x)
    iz = math.floor(z)
    fx = x - ix
    fz = z - iz
    sx = fx * fx * (3.0 - 2.0 * fx)
    sz = fz * fz * (3.0 - 2.0 * fz)
    n00 = _hash(int(ix), int(iz))
    n10 = _hash(int(ix) + 1, int(iz))
    n01 = _hash(int(ix), int(iz) + 1)
    n11 = _hash(int(ix) + 1, int(iz) + 1)
    n0 = n00 + (n10 - n00) * sx
    n1 = n01 + (n11 - n01) * sx
    return n0 + (n1 - n0) * sz

def terrain_height(wx, wz):
    """Compute terrain height at world position. Must match C# exactly."""
    h = 0.0
    # 4 octaves of noise
    h += smooth_noise(wx * FREQ_BROAD,  wz * FREQ_BROAD)  * HEIGHT_SCALE_BROAD
    h += smooth_noise(wx * FREQ_MEDIUM, wz * FREQ_MEDIUM) * HEIGHT_SCALE_MEDIUM
    h += smooth_noise(wx * FREQ_FINE,   wz * FREQ_FINE)   * HEIGHT_SCALE_FINE
    h += smooth_noise(wx * FREQ_MICRO,  wz * FREQ_MICRO)  * HEIGHT_SCALE_MICRO

    # Directional ridge (NW-SE aligned)
    ridge_x = wx * math.cos(RIDGE_ANGLE) + wz * math.sin(RIDGE_ANGLE)
    ridge_val = smooth_noise(ridge_x * RIDGE_FREQ, 0.5)
    # Sharpen into ridgeline shape
    ridge_val = abs(ridge_val)
    h += ridge_val * RIDGE_STRENGTH

    return h


# ═══════════════════════════════════════════════════════
# COLOR — multi-biome vertex coloring
# ═══════════════════════════════════════════════════════

def compute_slope(top_verts, gz, gx, N):
    """Estimate slope magnitude from neighboring vertices (0 = flat, 1 = steep)."""
    v = top_verts[gz][gx]
    # Sample neighbors
    heights = []
    for dz, dx in [(-1, 0), (1, 0), (0, -1), (0, 1)]:
        nz, nx = gz + dz, gx + dx
        if 0 <= nz < N and 0 <= nx < N:
            heights.append(top_verts[nz][nx].co.y)
    if not heights:
        return 0.0
    avg_diff = sum(abs(h - v.co.y) for h in heights) / len(heights)
    return min(1.0, avg_diff / 5.0)  # Normalize: 5m diff = max slope


def height_to_color(h, slope, wx, wz):
    """Multi-biome vertex color based on height, slope, and position noise."""
    # Height normalization: terrain ranges roughly -25 to +25
    h_norm = max(0.0, min(1.0, (h + 25.0) / 50.0))

    # Base color interpolation: valley green → midslope gold → ridge tan
    if h_norm < 0.35:
        # Valley — lush green
        t = h_norm / 0.35
        r = 0.18 + t * 0.12
        g = 0.42 + t * 0.08
        b = 0.10 + t * 0.04
    elif h_norm < 0.65:
        # Mid-slope — transition to dry gold/straw
        t = (h_norm - 0.35) / 0.30
        r = 0.30 + t * 0.25
        g = 0.50 + t * (-0.05)
        b = 0.14 + t * (-0.02)
    else:
        # Ridge top — sandy tan, exposed earth
        t = (h_norm - 0.65) / 0.35
        r = 0.55 + t * 0.10
        g = 0.45 + t * (-0.05)
        b = 0.12 + t * 0.08

    # Steep slopes: darken toward exposed brown soil
    if slope > 0.3:
        slope_factor = min(1.0, (slope - 0.3) / 0.5)
        r = r * (1.0 - slope_factor * 0.4) + 0.28 * slope_factor
        g = g * (1.0 - slope_factor * 0.5) + 0.20 * slope_factor
        b = b * (1.0 - slope_factor * 0.3) + 0.10 * slope_factor

    # Noise-driven patches: burnt earth and mud spots
    patch_noise = smooth_noise(wx * 0.006, wz * 0.006)
    if patch_noise > 0.6:
        # Burnt earth patch
        burn_t = (patch_noise - 0.6) / 0.4
        r = r * (1.0 - burn_t * 0.5) + 0.20 * burn_t
        g = g * (1.0 - burn_t * 0.6) + 0.15 * burn_t
        b = b * (1.0 - burn_t * 0.4) + 0.08 * burn_t
    elif patch_noise < -0.5:
        # Mud/darker patch
        mud_t = (-0.5 - patch_noise) / 0.5
        r = r * (1.0 - mud_t * 0.3) + 0.22 * mud_t
        g = g * (1.0 - mud_t * 0.2) + 0.25 * mud_t
        b = b * (1.0 - mud_t * 0.2) + 0.12 * mud_t

    # Slight randomized variation to break uniformity
    detail = smooth_noise(wx * 0.02, wz * 0.02) * 0.04
    r = max(0.0, min(1.0, r + detail))
    g = max(0.0, min(1.0, g + detail * 0.8))
    b = max(0.0, min(1.0, b + detail * 0.5))

    return (r, g, b, 1.0)


# ═══════════════════════════════════════════════════════
# MESH GENERATION — THICK terrain with sides and bottom
# ═══════════════════════════════════════════════════════

def generate_terrain():
    print(f"[TERRAIN] Generating {SUBDIVISIONS}x{SUBDIVISIONS} terrain mesh...")
    print(f"[TERRAIN] Size: {TERRAIN_SIZE}m x {TERRAIN_SIZE}m, Tile: {TILE_SIZE}m")
    print(f"[TERRAIN] Height: ±{HEIGHT_SCALE_BROAD + HEIGHT_SCALE_MEDIUM + HEIGHT_SCALE_FINE + HEIGHT_SCALE_MICRO + RIDGE_STRENGTH}m")

    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()

    mesh = bpy.data.meshes.new("TerrainMesh")
    obj = bpy.data.objects.new("Terrain", mesh)
    bpy.context.collection.objects.link(obj)

    bm = bmesh.new()
    half = TERRAIN_SIZE / 2.0
    N = SUBDIVISIONS + 1  # Number of vertices per edge

    # === TOP SURFACE — displaced by noise ===
    top_verts = []
    min_h, max_h = float('inf'), float('-inf')
    for gz in range(N):
        row = []
        for gx in range(N):
            wx = -half + gx * TILE_SIZE
            wz = -half + gz * TILE_SIZE
            h = terrain_height(wx, wz)
            min_h = min(min_h, h)
            max_h = max(max_h, h)
            v = bm.verts.new((wx, h, wz))
            row.append(v)
        top_verts.append(row)

    print(f"[TERRAIN] Height range: {min_h:.2f} to {max_h:.2f} (delta: {max_h - min_h:.2f}m)")
    bm.verts.ensure_lookup_table()

    # === BOTTOM SURFACE — flat at BOTTOM_Y ===
    bot_verts = []
    for gz in range(N):
        row = []
        for gx in range(N):
            wx = -half + gx * TILE_SIZE
            wz = -half + gz * TILE_SIZE
            v = bm.verts.new((wx, BOTTOM_Y, wz))
            row.append(v)
        bot_verts.append(row)

    bm.verts.ensure_lookup_table()

    # === TOP FACES with multi-biome vertex colors ===
    color_layer = bm.loops.layers.color.new("Col")
    for gz in range(SUBDIVISIONS):
        for gx in range(SUBDIVISIONS):
            v00 = top_verts[gz][gx]
            v10 = top_verts[gz][gx + 1]
            v01 = top_verts[gz + 1][gx]
            v11 = top_verts[gz + 1][gx + 1]
            try:
                face = bm.faces.new([v00, v10, v11, v01])
                for loop in face.loops:
                    co = loop.vert.co
                    vgz = min(gz if loop.vert == v00 or loop.vert == v10 else gz + 1, N - 1)
                    vgx = min(gx if loop.vert == v00 or loop.vert == v01 else gx + 1, N - 1)
                    slope = compute_slope(top_verts, vgz, vgx, N)
                    loop[color_layer] = height_to_color(co.y, slope, co.x, co.z)
            except:
                pass

    # === BOTTOM FACES (reversed winding) ===
    dirt_color = (0.16, 0.13, 0.08, 1.0)
    for gz in range(SUBDIVISIONS):
        for gx in range(SUBDIVISIONS):
            v00 = bot_verts[gz][gx]
            v10 = bot_verts[gz][gx + 1]
            v01 = bot_verts[gz + 1][gx]
            v11 = bot_verts[gz + 1][gx + 1]
            try:
                face = bm.faces.new([v01, v11, v10, v00])
                for loop in face.loops:
                    loop[color_layer] = dirt_color
            except:
                pass

    # === SIDE WALLS ===
    side_color = (0.20, 0.17, 0.12, 1.0)

    # Front edge (gz = SUBDIVISIONS)
    for gx in range(SUBDIVISIONS):
        t0 = top_verts[SUBDIVISIONS][gx]
        t1 = top_verts[SUBDIVISIONS][gx + 1]
        b0 = bot_verts[SUBDIVISIONS][gx]
        b1 = bot_verts[SUBDIVISIONS][gx + 1]
        try:
            face = bm.faces.new([t0, t1, b1, b0])
            for loop in face.loops:
                loop[color_layer] = side_color
        except:
            pass

    # Back edge (gz = 0)
    for gx in range(SUBDIVISIONS):
        t0 = top_verts[0][gx]
        t1 = top_verts[0][gx + 1]
        b0 = bot_verts[0][gx]
        b1 = bot_verts[0][gx + 1]
        try:
            face = bm.faces.new([b0, b1, t1, t0])
            for loop in face.loops:
                loop[color_layer] = side_color
        except:
            pass

    # Left edge (gx = 0)
    for gz in range(SUBDIVISIONS):
        t0 = top_verts[gz][0]
        t1 = top_verts[gz + 1][0]
        b0 = bot_verts[gz][0]
        b1 = bot_verts[gz + 1][0]
        try:
            face = bm.faces.new([b0, t0, t1, b1])
            for loop in face.loops:
                loop[color_layer] = side_color
        except:
            pass

    # Right edge (gx = SUBDIVISIONS)
    for gz in range(SUBDIVISIONS):
        t0 = top_verts[gz][SUBDIVISIONS]
        t1 = top_verts[gz + 1][SUBDIVISIONS]
        b0 = bot_verts[gz][SUBDIVISIONS]
        b1 = bot_verts[gz + 1][SUBDIVISIONS]
        try:
            face = bm.faces.new([t0, b0, b1, t1])
            for loop in face.loops:
                loop[color_layer] = side_color
        except:
            pass

    bm.faces.ensure_lookup_table()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    # === MATERIAL with vertex colors ===
    mat = bpy.data.materials.new("TerrainMaterial")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    for node in nodes:
        nodes.remove(node)

    output_node = nodes.new('ShaderNodeOutputMaterial')
    output_node.location = (400, 0)
    bsdf_node = nodes.new('ShaderNodeBsdfPrincipled')
    bsdf_node.location = (0, 0)
    bsdf_node.inputs['Roughness'].default_value = 0.9
    bsdf_node.inputs['Specular IOR Level'].default_value = 0.1
    vcol_node = nodes.new('ShaderNodeVertexColor')
    vcol_node.location = (-300, 0)
    vcol_node.layer_name = "Col"
    links.new(vcol_node.outputs['Color'], bsdf_node.inputs['Base Color'])
    links.new(bsdf_node.outputs['BSDF'], output_node.inputs['Surface'])
    obj.data.materials.append(mat)

    # Triangulate
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.quads_convert_to_tris()
    bpy.ops.object.mode_set(mode='OBJECT')

    vert_count = len(obj.data.vertices)
    tri_count = len(obj.data.polygons)
    print(f"[TERRAIN] Generated: {vert_count:,} vertices, {tri_count:,} triangles")
    return obj


def export_terrain():
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=OUTPUT_FILE,
        export_format='GLB',
        use_selection=False,
        export_apply=True,
        export_yup=True,
        export_materials='EXPORT',
    )
    file_size = os.path.getsize(OUTPUT_FILE) / 1024
    print(f"[TERRAIN] Exported: {OUTPUT_FILE}")
    print(f"[TERRAIN] File size: {file_size:.1f} KB")


if __name__ == "__main__":
    print("=" * 60)
    print("  TERRAIN GENERATOR — Kursk Battlefield (v2 — High Quality)")
    print("=" * 60)
    generate_terrain()
    export_terrain()
    print("[TERRAIN] ✅ Done!")
