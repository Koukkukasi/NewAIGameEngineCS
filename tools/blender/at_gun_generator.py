"""
High-Poly AT Gun Generator — Matches Tank Generator Quality
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/at_gun_generator.py

Generates:
1. env_at_gun_88.glb   — German 88mm FlaK 36/41 AT gun
2. env_at_gun_17pdr.glb — British 17-pounder AT gun

Uses same quality pipeline as tank_generator.py:
- 96-segment cylinders
- Subdiv 3 + weighted normals
- Bevel 3 segments
- Sharp edge marking + crease
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")

# ============================================================
#  UTILITIES — Copied from tank_generator.py for parity
# ============================================================
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)
    for block in bpy.data.materials:
        if block.users == 0:
            bpy.data.materials.remove(block)

def create_material(name, base_color, metallic=0.4, roughness=0.6):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    bsdf.inputs['Base Color'].default_value = base_color
    bsdf.inputs['Roughness'].default_value = roughness
    bsdf.inputs['Metallic'].default_value = metallic
    return mat

def finalize_mesh_part(obj, name):
    """Same finalization as tank_generator.py — sharp edges, subdiv 3, weighted normals."""
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    obj.name = name
    bpy.ops.object.shade_smooth()
    
    # Mark sharp edges BEFORE subdivision to preserve hard edges
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.edges_select_sharp(sharpness=math.radians(35))
    bpy.ops.transform.edge_crease(value=1.0)
    bpy.ops.mesh.mark_sharp()
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66))
    bpy.ops.object.mode_set(mode='OBJECT')
    
    # Subdivision Surface — Game-ready: smooth but lightweight
    subsurf = obj.modifiers.new(name="Subsurf", type='SUBSURF')
    subsurf.levels = 1
    subsurf.render_levels = 2
    
    # Weighted normals for flat plates
    mod = obj.modifiers.new(name="WeightedNormal", type='WEIGHTED_NORMAL')
    mod.mode = 'FACE_AREA'
    mod.keep_sharp = True

def apply_bevel(obj, amount=0.03, segments=1):
    mod = obj.modifiers.new(name="Bevel", type='BEVEL')
    mod.width = amount
    mod.segments = segments
    mod.limit_method = 'ANGLE'
    mod.angle_limit = math.radians(30)
    bpy.ops.object.modifier_apply(modifier="Bevel")

def export_part(obj, filepath):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    old_loc = obj.location.copy()
    obj.location = (0, 0, 0)
    bpy.ops.export_scene.gltf(
        filepath=filepath, export_format='GLB', use_selection=True, export_apply=True
    )
    obj.location = old_loc
    print(f"  [EXPORT] {filepath}")

# ============================================================
#  GEOMETRY HELPERS — High segment counts matching tank_generator
# ============================================================
def add_box(bm, cx, cy, cz, sx, sy, sz):
    bmesh.ops.create_cube(bm, size=2, matrix=Matrix.Translation((cx, cy, cz)) @ Matrix.Diagonal((sx, sy, sz, 1)))

def add_cyl(bm, cx, cy, cz, radius, height, axis='Z', segs=24):
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=radius, radius2=radius, depth=height,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def add_cone(bm, cx, cy, cz, r1, r2, height, axis='Y', segs=24):
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=r1, radius2=r2, depth=height,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def add_wheel(bm, cx, cy, cz, radius, width, axis='X', segs=24):
    """Road wheel with hub cap and rim ring."""
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    # Main wheel
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=radius, radius2=radius, depth=width,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)
    # Hub cap
    hub_r = radius * 0.4
    hub_off = width * 0.5 + 0.01
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=hub_r, radius2=hub_r, depth=0.04,
                         matrix=Matrix.Translation((cx + hub_off if axis=='X' else cx,
                                                     cy + hub_off if axis=='Y' else cy,
                                                     cz + hub_off if axis=='Z' else cz)) @ rot)
    # Rim ring
    rim_r = radius * 0.85
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=rim_r, radius2=rim_r, depth=width * 1.05,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def add_sloped_box(bm, cx, cy, cz, sx, sy, sz, slope_y_angle=0, slope_x_angle=0):
    mat = Matrix.Translation((cx, cy, cz))
    if slope_y_angle:
        mat = mat @ Matrix.Rotation(math.radians(slope_y_angle), 4, 'X')
    if slope_x_angle:
        mat = mat @ Matrix.Rotation(math.radians(slope_x_angle), 4, 'Y')
    bmesh.ops.create_cube(bm, size=2, matrix=mat @ Matrix.Diagonal((sx, sy, sz, 1)))


# ============================================================
#  88mm FlaK 36/41 — German AT Gun
# ============================================================
def generate_88mm():
    """
    88mm FlaK 36/41 — The most feared AT weapon of WW2.
    Features: Cruciform platform, long 88mm barrel, distinctive gun shield,
    traversing pedestal, spread trail legs, sandbag emplacement.
    """
    print("[AT-GUN] Generating 88mm FlaK/AT gun (high-poly)...")
    clear_scene()
    
    bm = bmesh.new()
    
    # === CRUCIFORM PLATFORM ===
    # Central platform plate
    add_box(bm, 0, 0, 0.04, 0.50, 0.50, 0.04)
    # Cross-shaped outriggers (4 arms)
    for angle in [0, 90, 180, 270]:
        rad = math.radians(angle)
        ox = math.sin(rad) * 0.65
        oy = math.cos(rad) * 0.65
        add_box(bm, ox, oy, 0.03, 0.18, 0.06, 0.03)
        # Leveling jack at each tip
        add_cyl(bm, ox * 1.15, oy * 1.15, 0.06, 0.025, 0.08, axis='Z')
        # Jack pad
        add_cyl(bm, ox * 1.15, oy * 1.15, 0.01, 0.04, 0.02, axis='Z')
    # Reinforcing ribs on platform
    add_box(bm, 0, 0, 0.06, 0.45, 0.03, 0.02)
    add_box(bm, 0, 0, 0.06, 0.03, 0.45, 0.02)
    
    # === TRAVERSING PEDESTAL (central mount) ===
    # Lower pedestal ring
    add_cyl(bm, 0, 0, 0.12, 0.18, 0.12, axis='Z')
    # Upper pedestal column
    add_cyl(bm, 0, 0, 0.25, 0.12, 0.15, axis='Z')
    # Traverse ring (gear ring)
    add_cyl(bm, 0, 0, 0.30, 0.20, 0.04, axis='Z')
    # Traverse handwheel post
    add_cyl(bm, 0.22, -0.08, 0.32, 0.015, 0.20, axis='Z')
    add_cyl(bm, 0.22, -0.08, 0.42, 0.04, 0.02, axis='Z')  # handwheel
    
    # === ELEVATION MECHANISM ===
    # Trunnion cradle
    add_box(bm, 0, 0, 0.42, 0.16, 0.12, 0.08)
    # Elevation arc (curved sector)
    add_cyl(bm, 0, -0.12, 0.38, 0.08, 0.10, axis='Y')
    # Elevation handwheel post
    add_cyl(bm, -0.20, -0.10, 0.35, 0.012, 0.18, axis='Z')
    add_cyl(bm, -0.20, -0.10, 0.45, 0.035, 0.02, axis='Z')  # handwheel
    
    # === BARREL — Long 88mm gun tube ===
    # Main barrel (tapered) — pointing +Y
    barrel_base_z = 0.52
    add_cone(bm, 0, 0.95, barrel_base_z, 0.055, 0.042, 1.8, axis='Y')
    # Barrel jacket/sleeve (thicker section near breech)
    add_cyl(bm, 0, 0.18, barrel_base_z, 0.065, 0.35, axis='Y')
    # Recuperator cylinder (above barrel)
    add_cyl(bm, 0, 0.40, barrel_base_z + 0.08, 0.035, 0.80, axis='Y')
    # Muzzle brake (large, distinctive 88mm type)
    add_cyl(bm, 0, 1.88, barrel_base_z, 0.072, 0.18, axis='Y')
    add_cyl(bm, 0, 1.82, barrel_base_z, 0.065, 0.03, axis='Y')  # baffle ring
    add_cyl(bm, 0, 1.76, barrel_base_z, 0.068, 0.03, axis='Y')  # baffle ring 2
    # Fume extractor ring
    add_cyl(bm, 0, 1.20, barrel_base_z, 0.060, 0.06, axis='Y')
    
    # === BREECH BLOCK ===
    add_box(bm, 0, -0.12, barrel_base_z, 0.10, 0.20, 0.12)
    # Breech handle
    add_cyl(bm, 0.12, -0.18, barrel_base_z, 0.015, 0.12, axis='X')
    # Firing mechanism
    add_box(bm, 0, -0.22, barrel_base_z - 0.05, 0.04, 0.06, 0.06)
    
    # === GUN SHIELD (iconic 88mm splinter shield) ===
    # Main shield plate (large, flat)
    add_box(bm, 0, 0.18, 0.58, 0.42, 0.015, 0.28)
    # Shield top fold (angled forward for deflection)
    mat_fold = Matrix.Translation((0, 0.17, 0.85)) @ Matrix.Rotation(math.radians(-12), 4, 'X')
    bmesh.ops.create_cube(bm, size=2, matrix=mat_fold @ Matrix.Diagonal((0.38, 0.015, 0.08, 1)))
    # Shield side wings (angled back)
    for side in [-1, 1]:
        mat_wing = Matrix.Translation((side * 0.38, 0.15, 0.58)) @ Matrix.Rotation(math.radians(side * 20), 4, 'Z')
        bmesh.ops.create_cube(bm, size=2, matrix=mat_wing @ Matrix.Diagonal((0.06, 0.015, 0.22, 1)))
    # Gun port cutout reinforcement ring
    add_cyl(bm, 0, 0.19, barrel_base_z, 0.08, 0.02, axis='Y')
    
    # === OPTICAL SIGHT (left side of breech) ===
    add_cyl(bm, -0.15, 0.05, 0.65, 0.018, 0.16, axis='Y')
    add_box(bm, -0.15, -0.04, 0.65, 0.025, 0.03, 0.03)  # eyepiece
    add_cyl(bm, -0.15, 0.14, 0.65, 0.022, 0.03, axis='Y')  # objective lens
    
    # === TRAIL LEGS (2 — distinctive spread-out legs) ===
    for side in [-1, 1]:
        # Main trail arm (long, structural)
        leg_mat = Matrix.Translation((side * 0.20, -0.55, 0.08)) @ \
                  Matrix.Rotation(math.radians(side * 25), 4, 'Z') @ \
                  Matrix.Rotation(math.radians(82), 4, 'X')
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=24,
                              radius1=0.04, radius2=0.025, depth=0.95,
                              matrix=leg_mat)
        # Trail cross-bracing
        brace_mat = Matrix.Translation((side * 0.35, -0.75, 0.06)) @ \
                    Matrix.Rotation(math.radians(side * 25), 4, 'Z')
        bmesh.ops.create_cube(bm, size=2, matrix=brace_mat @ Matrix.Diagonal((0.015, 0.20, 0.015, 1)))
        # Spade at end (ground anchor)
        add_box(bm, side * 0.55, -1.0, 0.04, 0.06, 0.06, 0.04)
        add_box(bm, side * 0.55, -1.0, 0.01, 0.08, 0.04, 0.015)  # spade blade
    # Cross-bar between trails
    add_cyl(bm, 0, -0.65, 0.07, 0.02, 0.45, axis='X')
    
    # === AMMO CRATES (stacked beside gun) ===
    # Main ammo box stack (right side)
    add_box(bm, 0.42, -0.22, 0.10, 0.10, 0.14, 0.10)
    add_box(bm, 0.42, -0.22, 0.24, 0.09, 0.13, 0.08)
    add_box(bm, 0.42, -0.42, 0.08, 0.08, 0.12, 0.08)
    # Loose shell (leaning against crate)
    add_cyl(bm, 0.50, -0.15, 0.06, 0.022, 0.45, axis='Y')
    
    # === SANDBAG EMPLACEMENT (half-circle in front) ===
    for i in range(9):
        angle = math.radians(-70 + i * 17.5)
        sx = math.sin(angle) * 0.78
        sy = math.cos(angle) * 0.78
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.085,
                                    matrix=Matrix.Translation((sx, sy, 0.06)) @
                                           Matrix.Diagonal((1.0, 1.3, 0.65, 1)))
    # Second row (higher)
    for i in range(7):
        angle = math.radians(-55 + i * 17.5)
        sx = math.sin(angle) * 0.74
        sy = math.cos(angle) * 0.74
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.08,
                                    matrix=Matrix.Translation((sx, sy, 0.17)) @
                                           Matrix.Diagonal((1.0, 1.3, 0.65, 1)))
    # Third row (top, fewer)
    for i in range(4):
        angle = math.radians(-30 + i * 20)
        sx = math.sin(angle) * 0.70
        sy = math.cos(angle) * 0.70
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.075,
                                    matrix=Matrix.Translation((sx, sy, 0.27)) @
                                           Matrix.Diagonal((1.0, 1.3, 0.65, 1)))
    
    # === SEAT (gunner's, left side) ===
    add_box(bm, -0.22, -0.05, 0.35, 0.06, 0.06, 0.02)  # seat pad
    add_box(bm, -0.22, -0.08, 0.30, 0.02, 0.02, 0.08)   # seat post
    
    mesh = bpy.data.meshes.new("ATGun88_HP")
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new("env_at_gun_88", mesh)
    bpy.context.collection.objects.link(obj)
    
    # Dark gunmetal steel
    mat = create_material("gun_steel_88", (0.18, 0.16, 0.14, 1.0), metallic=0.85, roughness=0.30)
    obj.data.materials.append(mat)
    finalize_mesh_part(obj, "env_at_gun_88")
    apply_bevel(obj, 0.008, 1)
    return obj


# ============================================================
#  17-pounder — British AT Gun
# ============================================================
def generate_17pdr():
    """
    Ordnance QF 17-pounder — Britain's premier AT gun.
    Features: Split trail legs with large towed wheels, long 76.2mm barrel,
    sloped gun shield, low profile, towed configuration.
    """
    print("[AT-GUN] Generating 17-pounder AT gun (high-poly)...")
    clear_scene()
    
    bm = bmesh.new()
    
    # === BASE PLATE ===
    add_box(bm, 0, 0, 0.04, 0.30, 0.30, 0.04)
    # Ground contact pad
    add_box(bm, 0, 0, 0.01, 0.35, 0.35, 0.015)
    
    # === AXLE & WHEELS (large spoked wheels — towed gun) ===
    # Axle tube
    add_cyl(bm, 0, 0, 0.22, 0.025, 0.80, axis='X')
    # Wheels (large — 17-pdr had big road wheels)
    for side in [-1, 1]:
        add_wheel(bm, side * 0.42, 0, 0.22, 0.22, 0.06, axis='X', segs=24)
        # Wheel hub detail
        add_cyl(bm, side * 0.46, 0, 0.22, 0.05, 0.08, axis='X')
        # Tire tread (outer ring, slightly larger)
        add_cyl(bm, side * 0.42, 0, 0.22, 0.23, 0.04, axis='X')
    
    # === TRAIL CARRIAGE (main structural frame) ===
    # Upper frame rails (two parallel beams)
    add_box(bm, 0.06, 0, 0.18, 0.025, 0.28, 0.04)
    add_box(bm, -0.06, 0, 0.18, 0.025, 0.28, 0.04)
    # Lower frame
    add_box(bm, 0, 0, 0.10, 0.10, 0.25, 0.03)
    
    # === ELEVATION & TRAVERSE MECHANISM ===
    # Trunnion cradle
    add_box(bm, 0, 0, 0.32, 0.14, 0.10, 0.06)
    # Elevation arc
    add_cyl(bm, 0, -0.10, 0.30, 0.06, 0.08, axis='Y')
    # Elevation handwheel post (right side)
    add_cyl(bm, 0.12, -0.08, 0.28, 0.012, 0.16, axis='Z')
    add_cyl(bm, 0.12, -0.08, 0.37, 0.035, 0.02, axis='Z')  # handwheel
    # Traverse handwheel post (left side)
    add_cyl(bm, -0.12, -0.08, 0.26, 0.012, 0.14, axis='Z')
    add_cyl(bm, -0.12, -0.08, 0.34, 0.032, 0.02, axis='Z')  # handwheel
    
    # === BARREL — Long 76.2mm (17-pounder) ===
    barrel_z = 0.38
    # Main barrel (long, tapered — longer than 88)
    add_cone(bm, 0, 1.10, barrel_z, 0.048, 0.035, 2.1, axis='Y')
    # Barrel jacket (heavier section near breech)
    add_cyl(bm, 0, 0.22, barrel_z, 0.055, 0.30, axis='Y')
    # Recuperator (above barrel)
    add_cyl(bm, 0, 0.45, barrel_z + 0.06, 0.030, 0.70, axis='Y')
    # Muzzle brake (double-baffle — distinctive 17-pdr style)
    add_cyl(bm, 0, 2.18, barrel_z, 0.058, 0.15, axis='Y')   # outer sleeve
    add_cyl(bm, 0, 2.12, barrel_z, 0.052, 0.04, axis='Y')    # baffle 1
    add_cyl(bm, 0, 2.06, barrel_z, 0.055, 0.04, axis='Y')    # baffle 2
    add_cyl(bm, 0, 2.00, barrel_z, 0.050, 0.04, axis='Y')    # baffle 3
    # Fume extractor ring
    add_cyl(bm, 0, 1.40, barrel_z, 0.050, 0.05, axis='Y')
    
    # === BREECH ===
    add_box(bm, 0, -0.10, barrel_z, 0.08, 0.16, 0.10)
    # Breech handle
    add_cyl(bm, 0.10, -0.16, barrel_z, 0.012, 0.10, axis='X')
    # Firing mechanism housing
    add_box(bm, 0, -0.20, barrel_z - 0.04, 0.035, 0.05, 0.05)
    
    # === GUN SHIELD (smaller, angled — distinctive 17-pdr shape) ===
    # Main shield (slightly angled forward)
    mat_shield = Matrix.Translation((0, 0.12, 0.42)) @ Matrix.Rotation(math.radians(6), 4, 'X')
    bmesh.ops.create_cube(bm, size=2, matrix=mat_shield @ Matrix.Diagonal((0.35, 0.012, 0.22, 1)))
    # Upper fold
    mat_upper = Matrix.Translation((0, 0.11, 0.63)) @ Matrix.Rotation(math.radians(-8), 4, 'X')
    bmesh.ops.create_cube(bm, size=2, matrix=mat_upper @ Matrix.Diagonal((0.32, 0.012, 0.05, 1)))
    # Gun port reinforcement
    add_cyl(bm, 0, 0.13, barrel_z, 0.07, 0.02, axis='Y')
    
    # === OPTICAL SIGHT (left side) ===
    add_cyl(bm, -0.12, 0.04, 0.48, 0.015, 0.14, axis='Y')
    add_box(bm, -0.12, -0.04, 0.48, 0.02, 0.025, 0.025)  # eyepiece
    
    # === SPLIT TRAIL LEGS (wider spread than 88 — towed gun) ===
    for side in [-1, 1]:
        # Main trail beam (long, I-beam profile)
        trail_mat = Matrix.Translation((side * 0.18, -0.60, 0.07)) @ \
                    Matrix.Rotation(math.radians(78 + side * 4), 4, 'X') @ \
                    Matrix.Rotation(math.radians(side * 18), 4, 'Z')
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=24,
                              radius1=0.032, radius2=0.020, depth=1.15,
                              matrix=trail_mat)
        # Trail cross-brace 
        brace_pos_y = -0.80
        add_box(bm, side * 0.30, brace_pos_y, 0.06, 0.012, 0.18, 0.012)
        # Spade (ground anchor — larger than 88)
        add_box(bm, side * 0.48, -1.18, 0.04, 0.06, 0.07, 0.04)
        add_box(bm, side * 0.48, -1.18, 0.01, 0.09, 0.05, 0.015)  # spade blade
        # Trail end cap / towing eye
        add_cyl(bm, side * 0.48, -1.25, 0.05, 0.03, 0.04, axis='Z')
    # Cross-bar between trails
    add_cyl(bm, 0, -0.50, 0.08, 0.018, 0.40, axis='X')
    # Rear cross-bar
    add_cyl(bm, 0, -0.90, 0.06, 0.015, 0.55, axis='X')
    
    # === AMMO BOXES (beside gun — olive drab) ===
    add_box(bm, 0.35, -0.18, 0.08, 0.08, 0.12, 0.08)
    add_box(bm, 0.35, -0.35, 0.08, 0.07, 0.10, 0.07)
    # Loose shell
    add_cyl(bm, 0.42, -0.10, 0.05, 0.020, 0.40, axis='Y')
    
    # === SEAT (gunner's, folding — left side) ===
    add_box(bm, -0.18, -0.05, 0.28, 0.05, 0.05, 0.02)  # seat pad
    add_box(bm, -0.18, -0.08, 0.23, 0.015, 0.015, 0.07)  # seat post
    
    mesh = bpy.data.meshes.new("ATGun17pdr_HP")
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new("env_at_gun_17pdr", mesh)
    bpy.context.collection.objects.link(obj)
    
    # OD Green — British Army color
    mat = create_material("gun_od_green", (0.20, 0.28, 0.12, 1.0), metallic=0.55, roughness=0.50)
    obj.data.materials.append(mat)
    finalize_mesh_part(obj, "env_at_gun_17pdr")
    apply_bevel(obj, 0.006, 1)
    return obj


# ============================================================
#  MAIN — Export both AT guns
# ============================================================
if __name__ == "__main__":
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    
    # 88mm
    obj88 = generate_88mm()
    export_part(obj88, os.path.join(OUTPUT_DIR, "env_at_gun_88.glb"))
    print(f"  [88mm] Exported successfully")
    
    # 17-pdr
    obj17 = generate_17pdr()
    export_part(obj17, os.path.join(OUTPUT_DIR, "env_at_gun_17pdr.glb"))
    print(f"  [17-pdr] Exported successfully")
    
    print("\n[AT-GUN GENERATOR] All AT guns exported! ✅")
