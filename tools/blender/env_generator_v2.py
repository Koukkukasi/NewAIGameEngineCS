"""
Environment Model Generator v2 — 10x Better Battlefield Assets
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/env_generator_v2.py

Multi-material, fractal noise, weathering, enhanced geometry.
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
# MATERIAL PALETTE — Realistic battlefield colors
# ═══════════════════════════════════════════════════════

PALETTE = {
    # Stone / Concrete
    "stone_light":   (0.72, 0.68, 0.58, 1.0),
    "stone_dark":    (0.45, 0.42, 0.35, 1.0),
    "concrete":      (0.58, 0.56, 0.52, 1.0),
    "concrete_old":  (0.48, 0.46, 0.40, 1.0),
    "mortar":        (0.65, 0.62, 0.55, 1.0),
    # Wood
    "wood_beam":     (0.38, 0.25, 0.12, 1.0),
    "wood_plank":    (0.45, 0.33, 0.18, 1.0),
    "wood_dark":     (0.22, 0.14, 0.07, 1.0),
    "wood_charred":  (0.10, 0.08, 0.05, 1.0),
    # Metal
    "steel_clean":   (0.42, 0.40, 0.38, 1.0),
    "steel_rust":    (0.55, 0.30, 0.12, 1.0),
    "iron_dark":     (0.18, 0.16, 0.14, 1.0),
    "burnt_metal":   (0.12, 0.10, 0.08, 1.0),
    # Earth / Nature
    "dirt":          (0.38, 0.30, 0.18, 1.0),
    "mud":           (0.28, 0.22, 0.14, 1.0),
    "sand":          (0.62, 0.55, 0.38, 1.0),
    "sandbag":       (0.52, 0.46, 0.33, 1.0),
    # Foliage
    "leaf_green":    (0.10, 0.45, 0.06, 1.0),
    "leaf_dark":     (0.06, 0.30, 0.04, 1.0),
    "pine_green":    (0.05, 0.28, 0.04, 1.0),
    "bark_oak":      (0.30, 0.20, 0.08, 1.0),
    "bark_pine":     (0.35, 0.22, 0.10, 1.0),
    "bark_birch":    (0.82, 0.78, 0.72, 1.0),
    "root_earth":    (0.32, 0.24, 0.14, 1.0),
    # Misc
    "glass_broken":  (0.45, 0.52, 0.55, 1.0),
    "tile_clay":     (0.60, 0.35, 0.18, 1.0),
    "tile_broken":   (0.50, 0.30, 0.15, 1.0),
    "rubble":        (0.50, 0.45, 0.38, 1.0),
}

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

def make_mat(name, color, metallic=0.0, roughness=0.85):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs['Base Color'].default_value = color
    bsdf.inputs['Roughness'].default_value = roughness
    bsdf.inputs['Metallic'].default_value = metallic
    return mat

def make_palette_mat(key, metallic=0.0, roughness=0.85):
    return make_mat(key, PALETTE[key], metallic, roughness)

def add_box(bm, cx, cy, cz, sx, sy, sz):
    bmesh.ops.create_cube(bm, size=2, matrix=Matrix.Translation((cx, cy, cz)) @ Matrix.Diagonal((sx, sy, sz, 1)))

def add_cyl(bm, cx, cy, cz, radius, height, axis='Z', segs=32):
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=radius, radius2=radius, depth=height,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def fractal_displace(bm, octaves=4, base_scale=3.0, strength=0.05, seed=0):
    """Multi-octave fractal noise displacement for organic surfaces."""
    bm.verts.ensure_lookup_table()
    seed_vec = Vector((seed * 1.3, seed * 0.7, seed * 2.1))
    for v in bm.verts:
        total = 0.0
        amp = 1.0
        freq = base_scale
        for _ in range(octaves):
            total += noise.noise(v.co * freq + seed_vec) * amp
            amp *= 0.5
            freq *= 2.0
        v.co += v.normal * total * strength

def weather_edges(bm, intensity=0.3, seed=0):
    """Erode sharp edges by chamfering random edges — worn/damaged look."""
    bm.edges.ensure_lookup_table()
    rng = random.Random(seed)
    edges_to_bevel = []
    for e in bm.edges:
        if not e.smooth and rng.random() < intensity:
            edges_to_bevel.append(e)
    if edges_to_bevel:
        try:
            bmesh.ops.bevel(bm, geom=edges_to_bevel, offset=0.005, segments=1,
                           affect='EDGES')
        except:
            pass  # Some edge configs can't be beveled

def assign_materials_by_height(obj, materials, thresholds):
    """Assign materials based on vertex Z height. materials and thresholds are parallel lists."""
    mesh = obj.data
    for m in materials:
        if m.name not in [ms.name for ms in mesh.materials]:
            mesh.materials.append(m)
    mat_indices = {m.name: i for i, m in enumerate(mesh.materials)}
    
    for poly in mesh.polygons:
        avg_z = sum(mesh.vertices[vi].co.z for vi in poly.vertices) / len(poly.vertices)
        chosen = materials[0]
        for m, thresh in zip(materials, thresholds):
            if avg_z >= thresh:
                chosen = m
        poly.material_index = mat_indices.get(chosen.name, 0)

def assign_material_to_faces(bm, mat_index, z_min=-999, z_max=999, normal_bias=None):
    """Assign material index to faces matching criteria."""
    bm.faces.ensure_lookup_table()
    for f in bm.faces:
        center_z = sum(v.co.z for v in f.verts) / len(f.verts)
        if z_min <= center_z <= z_max:
            if normal_bias is None or f.normal.dot(normal_bias) > 0.3:
                f.material_index = mat_index

def finalize_and_join(objects, subdiv=1, bevel_amt=0.005, bevel_segs=2):
    """Join multiple objects, apply smooth shading, subdivision, weighted normals."""
    if not objects:
        return None
    
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    
    obj = bpy.context.active_object
    bpy.ops.object.shade_smooth()
    
    # UV project
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66))
    bpy.ops.object.mode_set(mode='OBJECT')
    
    # Bevel
    if bevel_amt > 0:
        mod = obj.modifiers.new("Bevel", 'BEVEL')
        mod.width = bevel_amt
        mod.segments = bevel_segs
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(30)
        bpy.ops.object.modifier_apply(modifier="Bevel")
    
    # Subdivision
    if subdiv > 0:
        mod = obj.modifiers.new("Subsurf", 'SUBSURF')
        mod.levels = subdiv
        mod.render_levels = subdiv + 1
    
    # Weighted normals
    mod = obj.modifiers.new("WNormal", 'WEIGHTED_NORMAL')
    mod.mode = 'FACE_AREA'
    mod.keep_sharp = True
    
    return obj

def build_mesh_object(name, bm, materials):
    """Convert bmesh to object with multiple materials."""
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for m in materials:
        obj.data.materials.append(m)
    return obj

def export_model(name, filepath):
    bpy.ops.export_scene.gltf(
        filepath=filepath, export_format='GLB',
        use_selection=False, export_apply=True, export_yup=True,
        export_materials='EXPORT'
    )
    size_kb = os.path.getsize(filepath) / 1024
    verts = sum(len(o.data.vertices) for o in bpy.data.objects if o.type == 'MESH')
    print(f"  [EXPORT] {name}: {size_kb:.0f} KB, {verts} verts")


# ═══════════════════════════════════════════════════════
# 1. RUINED BUILDING — Multi-material, detailed
# ═══════════════════════════════════════════════════════

def generate_ruined_building():
    """Ruined village building — stone walls, wooden beams, clay tile debris, rubble."""
    print("[ENV] Generating ruined building v2 (multi-mat)...")
    clear_scene()
    
    mat_stone = make_palette_mat("stone_light", roughness=0.92)
    mat_stone_d = make_palette_mat("stone_dark", roughness=0.90)
    mat_wood = make_palette_mat("wood_beam", roughness=0.88)
    mat_tile = make_palette_mat("tile_clay", roughness=0.85)
    mat_rubble = make_palette_mat("rubble", roughness=0.95)
    all_mats = [mat_stone, mat_stone_d, mat_wood, mat_tile, mat_rubble]
    
    bm = bmesh.new()
    
    wall_h, wall_w, wall_d, wall_t = 1.2, 1.2, 1.4, 0.07
    
    # Front wall with door + window openings
    # Left section
    add_box(bm, -wall_w*0.32, wall_d/2, wall_h*0.5, wall_w*0.18, wall_t, wall_h*0.5)
    # Right section
    add_box(bm, wall_w*0.32, wall_d/2, wall_h*0.5, wall_w*0.18, wall_t, wall_h*0.5)
    # Top lintel over door
    add_box(bm, 0, wall_d/2, wall_h*0.78, wall_w*0.20, wall_t*1.3, wall_h*0.06)
    # Window frame (left of door)
    add_box(bm, -wall_w*0.32, wall_d/2, wall_h*0.62, 0.08, wall_t*1.5, 0.10)
    add_box(bm, -wall_w*0.32, wall_d/2, wall_h*0.62, 0.02, wall_t*1.5, 0.14)  # Cross bar
    
    # Back wall — partial collapse, two segments at different heights
    add_box(bm, -wall_w*0.18, -wall_d/2, wall_h*0.55, wall_w*0.32, wall_t, wall_h*0.55)
    add_box(bm, wall_w*0.30, -wall_d/2, wall_h*0.25, wall_w*0.18, wall_t, wall_h*0.25)
    # Jagged top — small irregular blocks
    for i in range(5):
        jx = -wall_w*0.3 + i*0.12
        jh = 0.03 + random.random()*0.04
        add_box(bm, jx, -wall_d/2, wall_h*0.55 + wall_h*0.55 + jh, 0.05, wall_t, jh)
    
    # Left wall (full height, with window)
    add_box(bm, -wall_w/2, 0, wall_h*0.55, wall_t, wall_d/2, wall_h*0.55)
    # Window cutout frame
    add_box(bm, -wall_w/2, wall_d*0.08, wall_h*0.58, wall_t*1.4, 0.13, 0.12)
    add_box(bm, -wall_w/2, wall_d*0.08, wall_h*0.58, wall_t*1.4, 0.02, 0.16)  # Cross
    
    # Right wall (damaged — variable height)
    add_box(bm, wall_w/2, -wall_d*0.05, wall_h*0.38, wall_t, wall_d*0.42, wall_h*0.38)
    add_box(bm, wall_w/2, wall_d*0.28, wall_h*0.28, wall_t, wall_d*0.14, wall_h*0.28)
    
    # Floor slab with cracks (subdivided)
    add_box(bm, 0, 0, 0.02, wall_w*0.48, wall_d*0.48, 0.025)
    
    # Assign stone material to walls (index 0)
    assign_material_to_faces(bm, 0)
    
    # Collapsed roof piece (tilted) — wood material
    mat_rot = Matrix.Translation((wall_w*0.12, -wall_d*0.08, wall_h*0.28)) @ \
              Matrix.Rotation(math.radians(22), 4, 'Y') @ \
              Matrix.Rotation(math.radians(-8), 4, 'X')
    bmesh.ops.create_cube(bm, size=2, matrix=mat_rot @ Matrix.Diagonal((wall_w*0.28, wall_d*0.22, 0.025, 1)))
    assign_material_to_faces(bm, 2, z_min=wall_h*0.15, z_max=wall_h*0.45)
    
    # Exposed wooden beams (in broken walls)
    for beam_y in [-wall_d*0.3, wall_d*0.15]:
        mat_b = Matrix.Translation((0, beam_y, wall_h*0.65)) @ Matrix.Rotation(math.radians(3), 4, 'Z')
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=6,
                              radius1=0.022, radius2=0.018, depth=wall_w*0.6,
                              matrix=mat_b @ Matrix.Rotation(math.pi/2, 4, 'Y'))
    assign_material_to_faces(bm, 2, z_min=wall_h*0.6, z_max=wall_h*0.72)
    
    # Chimney remnant with brick detail
    add_box(bm, -wall_w*0.38, -wall_d*0.38, wall_h*0.6, 0.07, 0.07, wall_h*0.6)
    # Chimney cap
    add_box(bm, -wall_w*0.38, -wall_d*0.38, wall_h*1.22, 0.09, 0.09, 0.02)
    
    # Rubble pile (more detailed — varied sizes)
    for i in range(12):
        rx = (i * 0.14 - 0.6) * wall_w * 0.35 + random.uniform(-0.02, 0.02)
        rz = (i * 0.09 - 0.25) * wall_d * 0.25 + random.uniform(-0.02, 0.02)
        ry = i * 0.012 + 0.02
        rs = 0.03 + (i % 4) * 0.025 + random.uniform(0, 0.02)
        add_box(bm, rx, rz, ry, rs, rs*0.7, rs*0.45)
    assign_material_to_faces(bm, 4, z_min=-0.01, z_max=0.12)
    
    # Fallen tile shards (on ground near walls)
    for i in range(6):
        tx = random.uniform(-wall_w*0.4, wall_w*0.4)
        ty = random.uniform(-wall_d*0.3, wall_d*0.3)
        mat_t = Matrix.Translation((tx, ty, 0.01 + i*0.005)) @ \
                Matrix.Rotation(random.uniform(0, math.pi), 4, 'Z')
        bmesh.ops.create_cube(bm, size=2, matrix=mat_t @ Matrix.Diagonal((0.05, 0.04, 0.005, 1)))
    assign_material_to_faces(bm, 3, z_min=-0.01, z_max=0.06)
    
    # Weathering
    fractal_displace(bm, octaves=3, base_scale=6.0, strength=0.012, seed=42)
    weather_edges(bm, intensity=0.2, seed=42)
    
    obj = build_mesh_object("env_building_ruined", bm, all_mats)
    finalize_and_join([obj], subdiv=2, bevel_amt=0.006)
    return obj


def generate_ruined_building_v2():
    """Second building variant — L-shaped, more destroyed, exposed interior."""
    print("[ENV] Generating ruined building v2 (L-shape)...")
    clear_scene()
    
    mat_stone = make_palette_mat("stone_dark", roughness=0.92)
    mat_wood = make_palette_mat("wood_dark", roughness=0.88)
    mat_rubble = make_palette_mat("rubble", roughness=0.95)
    mat_tile = make_palette_mat("tile_broken", roughness=0.90)
    all_mats = [mat_stone, mat_wood, mat_rubble, mat_tile]
    
    bm = bmesh.new()
    
    # L-shaped walls
    add_box(bm, -0.35, 0, 0.40, 0.22, 0.55, 0.40)   # Wall section 1 (tall)
    add_box(bm, 0.18, -0.32, 0.28, 0.38, 0.18, 0.28)  # Wall section 2 (shorter)
    add_box(bm, -0.35, -0.55, 0.30, 0.045, 0.045, 0.30)  # Corner post
    # Interior wall stub
    add_box(bm, 0, 0.15, 0.18, 0.08, 0.35, 0.18)
    assign_material_to_faces(bm, 0)
    
    # Collapsed beams
    for angle, pos in [(15, (0.1, 0.12, 0.18)), (-8, (-0.15, -0.2, 0.12))]:
        mat_b = Matrix.Translation(pos) @ Matrix.Rotation(math.radians(angle), 4, 'Z')
        bmesh.ops.create_cube(bm, size=2, matrix=mat_b @ Matrix.Diagonal((0.025, 0.35, 0.025, 1)))
    # Broken door frame
    add_box(bm, -0.35, 0.3, 0.20, 0.025, 0.03, 0.20)
    add_box(bm, -0.35, 0.38, 0.20, 0.025, 0.03, 0.20)
    add_box(bm, -0.35, 0.34, 0.38, 0.025, 0.06, 0.025)
    assign_material_to_faces(bm, 1, z_min=0.08, z_max=0.42)
    
    # Foundation blocks
    add_box(bm, 0, 0, 0.035, 0.52, 0.58, 0.035)
    
    # Rubble pile
    for i in range(10):
        rx = (i * 0.2 - 0.5) * 0.5 + random.uniform(-0.03, 0.03)
        rz = (i * 0.17 - 0.35) * 0.4 + random.uniform(-0.03, 0.03)
        rs = 0.04 + (i%3)*0.03
        add_box(bm, rx, rz, 0.03 + i*0.008, rs, rs*0.7, rs*0.4)
    assign_material_to_faces(bm, 2, z_min=-0.01, z_max=0.13)
    
    # Scattered tiles
    for i in range(4):
        tx, ty = random.uniform(-0.3, 0.3), random.uniform(-0.2, 0.2)
        bmesh.ops.create_cube(bm, size=2,
            matrix=Matrix.Translation((tx, ty, 0.01)) @ Matrix.Rotation(random.uniform(0, 3), 4, 'Z') @
                   Matrix.Diagonal((0.04, 0.03, 0.004, 1)))
    assign_material_to_faces(bm, 3, z_min=-0.01, z_max=0.04)
    
    fractal_displace(bm, octaves=3, base_scale=5.0, strength=0.010, seed=77)
    weather_edges(bm, intensity=0.25, seed=77)
    
    obj = build_mesh_object("env_building_ruined_v2", bm, all_mats)
    finalize_and_join([obj], subdiv=2, bevel_amt=0.005)
    return obj


# ═══════════════════════════════════════════════════════
# 2. TREES — Multi-material, better branching
# ═══════════════════════════════════════════════════════

def _add_branch(bm, origin, direction, length, radius, depth, max_depth, segs=10):
    """Recursive L-system inspired branch generation."""
    end = origin + direction * length
    mat = Matrix.Translation((origin + end) * 0.5)
    
    # Orient cylinder along direction
    up = Vector((0, 0, 1))
    axis = up.cross(direction)
    if axis.length > 0.001:
        angle = up.angle(direction)
        mat = mat @ Matrix.Rotation(angle, 4, axis.normalized())
    
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                          radius1=radius, radius2=radius*0.6, depth=length,
                          matrix=mat)
    
    if depth < max_depth:
        # Fork into 2-3 sub-branches
        num_branches = 2 if depth == max_depth - 1 else 3
        for i in range(num_branches):
            spread = 0.4 + depth * 0.15
            new_dir = direction.copy()
            new_dir.x += (random.random() - 0.5) * spread
            new_dir.y += (random.random() - 0.5) * spread
            new_dir.z += random.random() * 0.2
            new_dir.normalize()
            _add_branch(bm, end, new_dir, length * 0.6, radius * 0.5,
                       depth + 1, max_depth, max(6, segs - 2))


def generate_tree_oak():
    """Deciduous oak tree — bark trunk + green canopy, 3-level branches, root flares."""
    print("[ENV] Generating enhanced oak tree...")
    clear_scene()
    
    mat_bark = make_palette_mat("bark_oak", roughness=0.95)
    mat_leaf = make_palette_mat("leaf_green", roughness=0.82)
    mat_root = make_palette_mat("root_earth", roughness=0.90)
    
    # --- Trunk with L-system branches ---
    bm_trunk = bmesh.new()
    
    # Main trunk
    bmesh.ops.create_cone(bm_trunk, cap_ends=True, cap_tris=False, segments=14,
                          radius1=0.09, radius2=0.045, depth=0.75,
                          matrix=Matrix.Translation((0, 0, 0.375)))
    
    # 3 main fork branches (recursive, 2 levels deep)
    random.seed(42)
    for angle, tilt in [(0, 28), (130, 32), (250, 25)]:
        direction = Vector((
            math.sin(math.radians(angle)) * math.sin(math.radians(tilt)),
            math.cos(math.radians(angle)) * math.sin(math.radians(tilt)),
            math.cos(math.radians(tilt))
        ))
        _add_branch(bm_trunk, Vector((0, 0, 0.6)), direction, 0.35, 0.03, 0, 2, 8)
    
    # Sub-branches
    for angle, tilt in [(50, 48), (170, 52), (290, 42), (85, 58), (210, 38)]:
        direction = Vector((
            math.sin(math.radians(angle)) * math.sin(math.radians(tilt)),
            math.cos(math.radians(angle)) * math.sin(math.radians(tilt)),
            math.cos(math.radians(tilt))
        ))
        _add_branch(bm_trunk, Vector((0, 0, 0.55)), direction, 0.22, 0.015, 1, 2, 6)
    
    # Root flares (6 instead of 4, with earth material region)
    for angle in range(0, 360, 60):
        mat_r = Matrix.Rotation(math.radians(angle), 4, 'Z') @ \
                Matrix.Rotation(math.radians(68), 4, 'X')
        bmesh.ops.create_cone(bm_trunk, cap_ends=True, cap_tris=False, segments=6,
                              radius1=0.055, radius2=0.02, depth=0.16,
                              matrix=mat_r @ Matrix.Translation((0, 0, 0.08)))
    
    fractal_displace(bm_trunk, octaves=3, base_scale=8.0, strength=0.008, seed=11)
    assign_material_to_faces(bm_trunk, 0)  # All bark initially
    assign_material_to_faces(bm_trunk, 2, z_min=-0.1, z_max=0.05)  # Roots = earth
    
    mesh_trunk = bpy.data.meshes.new("OakTrunk")
    bm_trunk.to_mesh(mesh_trunk)
    bm_trunk.free()
    obj_trunk = bpy.data.objects.new("trunk", mesh_trunk)
    bpy.context.collection.objects.link(obj_trunk)
    for m in [mat_bark, mat_leaf, mat_root]:
        obj_trunk.data.materials.append(m)
    
    # --- Canopy — 9 overlapping icospheres with fractal displacement ---
    canopy_data = [
        (0,     0,     0.88, 0.36),   # Central large
        (0.14,  0.10,  0.98, 0.26),
        (-0.12, 0.14,  0.92, 0.24),
        (0.10, -0.12,  0.80, 0.22),
        (-0.10,-0.08,  0.95, 0.20),
        (0.18, -0.06,  0.90, 0.18),
        (-0.15, 0.06,  0.84, 0.22),
        (0.05,  0.18,  0.96, 0.16),
        (-0.05,-0.16,  0.86, 0.18),
    ]
    
    bm_canopy = bmesh.new()
    for cx, cy, cz, cr in canopy_data:
        bmesh.ops.create_icosphere(bm_canopy, subdivisions=3, radius=cr,
                                   matrix=Matrix.Translation((cx, cy, cz)))
    
    fractal_displace(bm_canopy, octaves=4, base_scale=5.0, strength=0.04, seed=33)
    assign_material_to_faces(bm_canopy, 1)  # All leaves
    
    mesh_canopy = bpy.data.meshes.new("OakCanopy")
    bm_canopy.to_mesh(mesh_canopy)
    bm_canopy.free()
    obj_canopy = bpy.data.objects.new("canopy", mesh_canopy)
    bpy.context.collection.objects.link(obj_canopy)
    for m in [mat_bark, mat_leaf, mat_root]:
        obj_canopy.data.materials.append(m)
    
    result = finalize_and_join([obj_trunk, obj_canopy], subdiv=1, bevel_amt=0.003)
    return result


def generate_tree_pine():
    """Pine conifer — dark bark, layered green foliage cones, exposed trunk top."""
    print("[ENV] Generating enhanced pine tree...")
    clear_scene()
    
    mat_bark = make_palette_mat("bark_pine", roughness=0.92)
    mat_foliage = make_palette_mat("pine_green", roughness=0.86)
    
    bm = bmesh.new()
    
    # Trunk — tall tapered
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=12,
                          radius1=0.065, radius2=0.028, depth=1.1,
                          matrix=Matrix.Translation((0, 0, 0.55)))
    assign_material_to_faces(bm, 0)
    
    # 8 foliage layers (more than before, with slight random offset)
    random.seed(55)
    layers = [
        (0.28, 0.38, 0.22),
        (0.40, 0.33, 0.20),
        (0.52, 0.28, 0.18),
        (0.62, 0.24, 0.16),
        (0.72, 0.20, 0.14),
        (0.80, 0.16, 0.12),
        (0.88, 0.11, 0.10),
        (0.94, 0.06, 0.08),
    ]
    for z, r, h in layers:
        ox = random.uniform(-0.01, 0.01)
        oy = random.uniform(-0.01, 0.01)
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=10,
                              radius1=r, radius2=r*0.12, depth=h,
                              matrix=Matrix.Translation((ox, oy, z)))
    assign_material_to_faces(bm, 1, z_min=0.2)
    
    fractal_displace(bm, octaves=3, base_scale=7.0, strength=0.015, seed=55)
    
    obj = build_mesh_object("env_tree_pine", bm, [mat_bark, mat_foliage])
    finalize_and_join([obj], subdiv=2, bevel_amt=0.002)
    return obj


# ═══════════════════════════════════════════════════════
# 3. BOULDER — Multi-octave fractal, strata effect
# ═══════════════════════════════════════════════════════

def generate_boulder():
    """Natural rock — 5-octave fractal noise, flattened base, sediment strata."""
    print("[ENV] Generating enhanced boulder...")
    clear_scene()
    
    mat_rock = make_palette_mat("stone_dark", roughness=0.95, metallic=0.02)
    mat_moss = make_palette_mat("leaf_dark", roughness=0.90)
    mat_dirt = make_palette_mat("dirt", roughness=0.92)
    
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=5, radius=0.5,
                                matrix=Matrix.Translation((0, 0, 0.25)))
    
    # Flatten bottom
    bm.verts.ensure_lookup_table()
    for v in bm.verts:
        if v.co.z < 0.05: v.co.z = 0.0
    
    # Squash for boulder shape
    for v in bm.verts:
        v.co.z *= 0.55
    
    # 5-octave fractal noise for rocky surface
    fractal_displace(bm, octaves=5, base_scale=4.0, strength=0.06, seed=7)
    
    # Strata effect — horizontal ridges
    bm.verts.ensure_lookup_table()
    for v in bm.verts:
        strata = math.sin(v.co.z * 25.0) * 0.008
        v.co += v.normal * strata
    
    # Material assignment: moss on top, dirt at base, rock elsewhere
    assign_material_to_faces(bm, 0)  # Base: rock
    assign_material_to_faces(bm, 1, z_min=0.22, normal_bias=Vector((0, 0, 1)))  # Moss on top
    assign_material_to_faces(bm, 2, z_min=-0.01, z_max=0.03)  # Dirt at base
    
    obj = build_mesh_object("env_boulder", bm, [mat_rock, mat_moss, mat_dirt])
    finalize_and_join([obj], subdiv=1, bevel_amt=0)
    return obj


# ═══════════════════════════════════════════════════════
# 4. VEHICLE WRECK — Multi-material, detailed damage
# ═══════════════════════════════════════════════════════

def generate_wreck():
    """Destroyed vehicle — burnt hull, rust patches, charred wood, buckled panels."""
    print("[ENV] Generating enhanced wreck...")
    clear_scene()
    
    mat_hull = make_palette_mat("burnt_metal", metallic=0.6, roughness=0.45)
    mat_rust = make_palette_mat("steel_rust", metallic=0.4, roughness=0.70)
    mat_char = make_palette_mat("wood_charred", roughness=0.90)
    mat_steel = make_palette_mat("iron_dark", metallic=0.7, roughness=0.40)
    all_mats = [mat_hull, mat_rust, mat_char, mat_steel]
    
    bm = bmesh.new()
    
    # Main chassis
    add_box(bm, 0, 0, 0.13, 0.38, 0.75, 0.13)
    
    # Buckled hull plates (tilted, deformed)
    for side, tilt in [(0.22, 18), (-0.20, -14)]:
        m = Matrix.Translation((side, 0.12, 0.24)) @ Matrix.Rotation(math.radians(tilt), 4, 'Y')
        bmesh.ops.create_cube(bm, size=2, matrix=m @ Matrix.Diagonal((0.03, 0.42, 0.16, 1)))
    assign_material_to_faces(bm, 0)
    
    # Engine block
    add_box(bm, 0, -0.38, 0.20, 0.22, 0.22, 0.10)
    # Turret ring
    add_cyl(bm, 0, 0.12, 0.27, 0.20, 0.07, 'Z', 18)
    assign_material_to_faces(bm, 3, z_min=0.15, z_max=0.35)
    
    # Road wheels (4 per side)
    for side in [-0.35, 0.35]:
        for yi, yoff in enumerate([-0.4, -0.15, 0.1, 0.35]):
            add_cyl(bm, side, yoff, 0.08, 0.09, 0.04, 'X', 14)
    
    # Loose track segments
    add_box(bm, -0.18, 0.55, 0.04, 0.07, 0.22, 0.02)
    add_box(bm, 0.25, -0.50, 0.03, 0.06, 0.15, 0.02)
    assign_material_to_faces(bm, 1, z_min=-0.01, z_max=0.12)  # Rust on lower parts
    
    # Exhaust pipe sticking up
    m_pipe = Matrix.Translation((0.12, -0.55, 0.22)) @ Matrix.Rotation(math.radians(28), 4, 'X')
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=8,
                          radius1=0.035, radius2=0.028, depth=0.35, matrix=m_pipe)
    
    # Charred interior wood details
    for i in range(3):
        bx = random.uniform(-0.2, 0.2)
        by = random.uniform(-0.3, 0.3)
        add_box(bm, bx, by, 0.15, 0.04, 0.08, 0.02)
    assign_material_to_faces(bm, 2, z_min=0.12, z_max=0.20)
    
    fractal_displace(bm, octaves=3, base_scale=5.0, strength=0.015, seed=99)
    weather_edges(bm, intensity=0.35, seed=99)
    
    obj = build_mesh_object("env_wreck", bm, all_mats)
    finalize_and_join([obj], subdiv=2, bevel_amt=0.008)
    return obj


# ═══════════════════════════════════════════════════════
# 5. DRAGON'S TEETH — Concrete obstacles
# ═══════════════════════════════════════════════════════

def generate_dragons_teeth():
    """Anti-tank obstacles — 5 pyramids, concrete + dirt staining."""
    print("[ENV] Generating enhanced dragon's teeth...")
    clear_scene()
    
    mat_concrete = make_palette_mat("concrete", roughness=0.95)
    mat_old = make_palette_mat("concrete_old", roughness=0.92)
    mat_dirt = make_palette_mat("dirt", roughness=0.90)
    
    bm = bmesh.new()
    
    # 5 teeth in staggered pattern (more than original 3)
    positions = [(-0.35, 0), (-0.12, 0.1), (0.12, -0.05), (0.35, 0.1), (0, -0.15)]
    for i, (py, pz) in enumerate(positions):
        h = 0.42 + (i % 3) * 0.08
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=4,
                              radius1=0.22, radius2=0.04, depth=h,
                              matrix=Matrix.Translation((0, py, h/2)) @
                                     Matrix.Rotation(math.radians(45 + i*8), 4, 'Z'))
    
    # Base slab
    add_box(bm, 0, 0, 0.03, 0.5, 0.6, 0.04)
    
    assign_material_to_faces(bm, 0)  # Clean concrete
    assign_material_to_faces(bm, 1, z_min=0.25)  # Weathered tops
    assign_material_to_faces(bm, 2, z_min=-0.01, z_max=0.06)  # Dirt at base
    
    fractal_displace(bm, octaves=3, base_scale=6.0, strength=0.008, seed=55)
    weather_edges(bm, intensity=0.3, seed=55)
    
    obj = build_mesh_object("env_dragons_teeth", bm, [mat_concrete, mat_old, mat_dirt])
    finalize_and_join([obj], subdiv=1, bevel_amt=0.004)
    return obj


# ═══════════════════════════════════════════════════════
# 6. HEDGEROW — Dense bocage with woody stems
# ═══════════════════════════════════════════════════════

def generate_hedgerow():
    """Dense bocage hedgerow — multi-material foliage + woody stems + earth."""
    print("[ENV] Generating enhanced hedgerow...")
    clear_scene()
    
    mat_leaf = make_palette_mat("leaf_green", roughness=0.86)
    mat_leaf_d = make_palette_mat("leaf_dark", roughness=0.88)
    mat_wood = make_palette_mat("wood_beam", roughness=0.90)
    mat_earth = make_palette_mat("root_earth", roughness=0.92)
    
    bm = bmesh.new()
    
    # 9 overlapping spheroids for thick hedge shape
    positions = [
        (0, -0.42, 0.22, 0.20, 0.27),
        (0, -0.18, 0.28, 0.24, 0.32),
        (0,  0.08, 0.24, 0.22, 0.30),
        (0,  0.32, 0.22, 0.20, 0.27),
        (0, -0.30, 0.38, 0.16, 0.20),
        (0, -0.02, 0.40, 0.18, 0.22),
        (0,  0.22, 0.36, 0.17, 0.21),
        (0, -0.10, 0.15, 0.15, 0.18),  # Lower fill
        (0,  0.15, 0.15, 0.14, 0.17),
    ]
    
    for cx, cy, cz, r, h in positions:
        bmesh.ops.create_icosphere(bm, subdivisions=3, radius=r,
                                    matrix=Matrix.Translation((cx, cy, cz)) @
                                           Matrix.Diagonal((0.55, 1.0, h/r, 1)))
    assign_material_to_faces(bm, 0)  # Light green
    assign_material_to_faces(bm, 1, z_min=0.30)  # Dark green on top
    
    # Woody stems visible at base (more of them)
    for y in [-0.35, -0.15, 0.0, 0.12, 0.28]:
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=6,
                              radius1=0.022, radius2=0.008, depth=0.22,
                              matrix=Matrix.Translation((0, y, 0.11)))
    assign_material_to_faces(bm, 2, z_min=-0.01, z_max=0.12)
    
    # Earth mound at base
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.15,
                                matrix=Matrix.Translation((0, 0, 0.02)) @
                                       Matrix.Diagonal((0.4, 1.2, 0.15, 1)))
    assign_material_to_faces(bm, 3, z_min=-0.05, z_max=0.06)
    
    fractal_displace(bm, octaves=4, base_scale=8.0, strength=0.03, seed=22)
    
    obj = build_mesh_object("env_hedgerow", bm, [mat_leaf, mat_leaf_d, mat_wood, mat_earth])
    finalize_and_join([obj], subdiv=1, bevel_amt=0)
    return obj


# ═══════════════════════════════════════════════════════
# 7. SANDBAG WALL — Fabric + dirt materials
# ═══════════════════════════════════════════════════════

def generate_sandbag_wall():
    """Stacked sandbag wall — fabric texture, dirt filling, 4 rows."""
    print("[ENV] Generating enhanced sandbag wall...")
    clear_scene()
    
    mat_bag = make_palette_mat("sandbag", roughness=0.92)
    mat_dirt = make_palette_mat("dirt", roughness=0.90)
    
    bm = bmesh.new()
    
    bag_w, bag_h, bag_d = 0.13, 0.065, 0.09
    rows, bags_per_row = 4, 7
    
    for row in range(rows):
        offset = bag_w * 0.5 if row % 2 else 0
        for col in range(bags_per_row):
            bx = -bag_w * bags_per_row / 2 + col * bag_w + offset + bag_w/2
            bz = row * bag_h + bag_h/2
            # Squished sphere for that sandbag bulge
            bmesh.ops.create_icosphere(bm, subdivisions=2, radius=bag_w*0.45,
                                        matrix=Matrix.Translation((bx, 0, bz)) @
                                               Matrix.Diagonal((1.0, bag_d/bag_w*0.9, bag_h/bag_w*0.82, 1)))
    
    assign_material_to_faces(bm, 0)  # Sandbag fabric
    assign_material_to_faces(bm, 1, z_min=-0.01, z_max=bag_h*0.5)  # Dirt at base
    
    fractal_displace(bm, octaves=2, base_scale=15.0, strength=0.003, seed=44)
    
    obj = build_mesh_object("env_sandbag_wall", bm, [mat_bag, mat_dirt])
    finalize_and_join([obj], subdiv=1, bevel_amt=0)
    return obj


# ═══════════════════════════════════════════════════════
# 8. ROAD BARRIER — Wood + metal + sandbags
# ═══════════════════════════════════════════════════════

def generate_road_barrier():
    """Wooden checkpoint barrier — multi-material posts, crossbar, sandbags."""
    print("[ENV] Generating enhanced road barrier...")
    clear_scene()
    
    mat_wood = make_palette_mat("wood_plank", roughness=0.88)
    mat_metal = make_palette_mat("steel_clean", metallic=0.6, roughness=0.50)
    mat_bag = make_palette_mat("sandbag", roughness=0.92)
    
    bm = bmesh.new()
    
    # Two posts (wooden)
    add_cyl(bm, -0.42, 0, 0.32, 0.035, 0.64, 'Z', 10)
    add_cyl(bm, 0.42, 0, 0.32, 0.035, 0.64, 'Z', 10)
    assign_material_to_faces(bm, 0)
    
    # Metal crossbar
    add_cyl(bm, 0, 0, 0.48, 0.022, 0.90, 'X', 10)
    # Metal diagonal brace
    m_brace = Matrix.Translation((0.22, 0, 0.32)) @ Matrix.Rotation(math.radians(38), 4, 'Y')
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=8,
                          radius1=0.016, radius2=0.016, depth=0.42,
                          matrix=m_brace @ Matrix.Rotation(math.pi/2, 4, 'Y'))
    assign_material_to_faces(bm, 1, z_min=0.25, z_max=0.55)
    
    # Base sandbags (3 stacks for stability)
    for side in [-0.42, 0, 0.42]:
        for row in range(2):
            bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.065,
                                        matrix=Matrix.Translation((side, 0, row*0.065 + 0.03)) @
                                               Matrix.Diagonal((1.0, 1.2, 0.7, 1)))
    assign_material_to_faces(bm, 2, z_min=-0.01, z_max=0.12)
    
    fractal_displace(bm, octaves=2, base_scale=6.0, strength=0.004, seed=33)
    
    obj = build_mesh_object("env_road_barrier", bm, [mat_wood, mat_metal, mat_bag])
    finalize_and_join([obj], subdiv=1, bevel_amt=0.003)
    return obj


# ═══════════════════════════════════════════════════════
# 9. 88MM AT GUN — Enhanced detail
# ═══════════════════════════════════════════════════════

def generate_at_gun():
    """88mm FlaK/AT gun — gun steel + sandbag ring, enhanced geometry."""
    print("[ENV] Generating enhanced 88mm AT gun...")
    clear_scene()
    
    mat_steel = make_palette_mat("iron_dark", metallic=0.8, roughness=0.35)
    mat_bag = make_palette_mat("sandbag", roughness=0.92)
    mat_wood = make_palette_mat("wood_beam", roughness=0.88)
    
    bm = bmesh.new()
    
    # Gun platform (cruciform)
    add_box(bm, 0, 0, 0.03, 0.42, 0.42, 0.03)
    for dx, dy in [(0.52, 0), (-0.52, 0), (0, 0.52), (0, -0.52)]:
        add_box(bm, dx, dy, 0.02, 0.16, 0.04, 0.02)
    
    # Long 88mm barrel (tapered)
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=18,
                          radius1=0.042, radius2=0.032, depth=1.9,
                          matrix=Matrix.Translation((0, 0.95, 0.52)) @
                                 Matrix.Rotation(math.radians(5), 4, 'X'))
    # Muzzle brake
    add_cyl(bm, 0, 1.85, 0.54, 0.058, 0.16, 'Y', 14)
    # Barrel jacket
    add_cyl(bm, 0, 0.28, 0.50, 0.058, 0.32, 'Y', 14)
    
    # Breech block
    add_box(bm, 0, -0.05, 0.50, 0.09, 0.16, 0.11)
    
    # Gun shield
    add_box(bm, 0, 0.16, 0.57, 0.37, 0.013, 0.24)
    m_fold = Matrix.Translation((0, 0.15, 0.80)) @ Matrix.Rotation(math.radians(-15), 4, 'X')
    bmesh.ops.create_cube(bm, size=2, matrix=m_fold @ Matrix.Diagonal((0.34, 0.013, 0.065, 1)))
    
    # Traversing ring + pedestal
    add_cyl(bm, 0, 0, 0.16, 0.13, 0.12, 'Z', 18)
    add_cyl(bm, 0, 0, 0.27, 0.09, 0.22, 'Z', 14)
    
    # Trail legs
    for side in [-1, 1]:
        ang = side * 35
        m_leg = Matrix.Rotation(math.radians(ang), 4, 'Z')
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=6,
                              radius1=0.032, radius2=0.022, depth=0.85,
                              matrix=m_leg @ Matrix.Translation((side*0.32, -0.42, 0.06)) @
                                     Matrix.Rotation(math.radians(85), 4, 'X'))
        bmesh.ops.create_cube(bm, size=2,
                              matrix=m_leg @ Matrix.Translation((side*0.52, -0.82, 0.03)) @
                                     Matrix.Diagonal((0.05, 0.04, 0.03, 1)))
    
    # Gun sight
    add_cyl(bm, -0.13, 0.05, 0.64, 0.016, 0.13, 'Y', 8)
    
    assign_material_to_faces(bm, 0)  # All steel
    
    # Ammo crates (wood)
    add_box(bm, 0.37, -0.22, 0.08, 0.09, 0.13, 0.08)
    add_box(bm, 0.37, -0.22, 0.20, 0.08, 0.12, 0.06)
    assign_material_to_faces(bm, 2, z_min=0.04, z_max=0.28,
                             normal_bias=Vector((1, 0, 0)))
    
    # Sandbag ring
    for i in range(8):
        angle = math.radians(-70 + i * 20)
        sx, sy = math.sin(angle) * 0.68, math.cos(angle) * 0.68
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.072,
                                    matrix=Matrix.Translation((sx, sy, 0.05)) @
                                           Matrix.Diagonal((1.0, 1.2, 0.7, 1)))
    for i in range(6):
        angle = math.radians(-50 + i * 20)
        sx, sy = math.sin(angle) * 0.65, math.cos(angle) * 0.65
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.068,
                                    matrix=Matrix.Translation((sx, sy, 0.15)) @
                                           Matrix.Diagonal((1.0, 1.2, 0.7, 1)))
    assign_material_to_faces(bm, 1, z_min=-0.01, z_max=0.22,
                             normal_bias=Vector((0, 1, 0)))
    
    fractal_displace(bm, octaves=2, base_scale=6.0, strength=0.005, seed=88)
    
    obj = build_mesh_object("env_at_gun_88", bm, [mat_steel, mat_bag, mat_wood])
    finalize_and_join([obj], subdiv=2, bevel_amt=0.006)
    return obj


# ═══════════════════════════════════════════════════════
# 10. 17-POUNDER AT GUN — British, enhanced
# ═══════════════════════════════════════════════════════

def generate_at_gun_17pdr():
    """British 17-pounder AT gun — OD green steel, split trail, towed wheels."""
    print("[ENV] Generating enhanced 17-pounder AT gun...")
    clear_scene()
    
    mat_steel = make_mat("gun_od_green", (0.20, 0.28, 0.12, 1.0), metallic=0.5, roughness=0.55)
    mat_wood = make_palette_mat("wood_plank", roughness=0.88)
    mat_bag = make_palette_mat("sandbag", roughness=0.92)
    
    bm = bmesh.new()
    
    # Base plate
    add_box(bm, 0, 0, 0.04, 0.27, 0.27, 0.04)
    
    # Long barrel (76.2mm)
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=18,
                          radius1=0.037, radius2=0.027, depth=2.1,
                          matrix=Matrix.Translation((0, 1.05, 0.37)) @
                                 Matrix.Rotation(math.radians(3), 4, 'X'))
    # Double-baffle muzzle brake
    add_cyl(bm, 0, 2.08, 0.38, 0.048, 0.13, 'Y', 12)
    add_cyl(bm, 0, 1.98, 0.38, 0.044, 0.04, 'Y', 12)
    # Barrel jacket
    add_cyl(bm, 0, 0.22, 0.36, 0.044, 0.27, 'Y', 12)
    
    # Breech
    add_box(bm, 0, -0.08, 0.36, 0.065, 0.13, 0.09)
    
    # Gun shield (angled)
    m_sh = Matrix.Translation((0, 0.11, 0.40)) @ Matrix.Rotation(math.radians(8), 4, 'X')
    bmesh.ops.create_cube(bm, size=2, matrix=m_sh @ Matrix.Diagonal((0.30, 0.012, 0.20, 1)))
    
    # Wheels (large spoked)
    for side in [-1, 1]:
        add_cyl(bm, side * 0.34, 0, 0.16, 0.16, 0.045, 'X', 18)
        add_cyl(bm, side * 0.36, 0, 0.16, 0.042, 0.065, 'X', 10)
    add_cyl(bm, 0, 0, 0.16, 0.022, 0.70, 'X', 10)
    
    # Split trail legs
    for side in [-1, 1]:
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=6,
                              radius1=0.027, radius2=0.016, depth=1.05,
                              matrix=Matrix.Translation((side*0.27, -0.52, 0.05)) @
                                     Matrix.Rotation(math.radians(80 + side*5), 4, 'X') @
                                     Matrix.Rotation(math.radians(side*16), 4, 'Z'))
        add_box(bm, side*0.42, -1.05, 0.03, 0.04, 0.06, 0.03)
    
    # Elevation mechanism
    add_cyl(bm, 0, 0, 0.30, 0.052, 0.065, 'Y', 12)
    
    assign_material_to_faces(bm, 0)  # All OD green
    
    # Ammo boxes (wood)
    add_box(bm, 0.32, -0.16, 0.06, 0.065, 0.11, 0.065)
    add_box(bm, 0.32, -0.32, 0.06, 0.065, 0.09, 0.065)
    assign_material_to_faces(bm, 1, z_min=0.02, z_max=0.15,
                             normal_bias=Vector((1, 0, 0)))
    
    fractal_displace(bm, octaves=2, base_scale=5.0, strength=0.004, seed=17)
    
    obj = build_mesh_object("env_at_gun_17pdr", bm, [mat_steel, mat_wood, mat_bag])
    finalize_and_join([obj], subdiv=2, bevel_amt=0.005)
    return obj


# ═══════════════════════════════════════════════════════
# MAIN — Export all models
# ═══════════════════════════════════════════════════════

if __name__ == "__main__":
    print("=" * 60)
    print("  ENVIRONMENT MODEL GENERATOR v2 — 10x Better")
    print("=" * 60)
    
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    
    generators = [
        ("env_building_ruined",    generate_ruined_building),
        ("env_building_ruined_v2", generate_ruined_building_v2),
        ("env_tree_oak",           generate_tree_oak),
        ("env_tree_pine",          generate_tree_pine),
        ("env_boulder",            generate_boulder),
        ("env_wreck",              generate_wreck),
        ("env_dragons_teeth",      generate_dragons_teeth),
        ("env_hedgerow",           generate_hedgerow),
        ("env_sandbag_wall",       generate_sandbag_wall),
        ("env_road_barrier",       generate_road_barrier),
        ("env_at_gun_88",          generate_at_gun),
        ("env_at_gun_17pdr",       generate_at_gun_17pdr),
    ]
    
    success = 0
    for name, gen_func in generators:
        try:
            gen_func()
            filepath = os.path.join(OUTPUT_DIR, f"{name}.glb")
            export_model(name, filepath)
            success += 1
        except Exception as e:
            print(f"  [ERROR] {name}: {e}")
            import traceback
            traceback.print_exc()
    
    print(f"\n[ENV] ✅ Generated {success}/{len(generators)} environment models!")
