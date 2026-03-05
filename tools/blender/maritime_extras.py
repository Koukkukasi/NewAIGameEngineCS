"""
═══════════════════════════════════════════════════════════════
  Maritime Extras — LOD meshes, damage states, wake/foam,
  projectile models, and pipeline validation utilities.
  
  Usage:
    blender --background --python maritime_extras.py
    blender --background --python maritime_extras.py -- --lod-only
    blender --background --python maritime_extras.py -- --damage-only
    blender --background --python maritime_extras.py -- --effects-only
    blender --background --python maritime_extras.py -- --validate
═══════════════════════════════════════════════════════════════
"""
import sys
import os
import time
import math

script_dir = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, script_dir)

import bpy
import bmesh

from ship_generator import (
    clear_scene, create_material, create_hull, join_objects,
    finalize_model, add_box, add_cyl, add_cyl_y, add_cone,
    HULL_PARAMS,
)

OUTPUT_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
VERSION = 8

# ═══════════════════════════════════════════════════════════════
#  POLY COUNT BUDGETS — Pipeline validation
# ═══════════════════════════════════════════════════════════════
POLY_BUDGETS = {
    'ship':        8000,   # Full detail ship hull + superstructure
    'ship_lod':    1500,   # LOD simplified hull
    'ship_damage': 6000,   # Damaged variant
    'aircraft':    5000,   # Aircraft model
    'projectile':  500,    # Torpedo/shell
    'wake':        200,    # Flat wake mesh
}


# ════════════════════════════════════════════════════════════
#  EXPORT HELPERS
# ════════════════════════════════════════════════════════════

def export_glb(obj, filepath, children=None):
    """Export object (and optional children) as GLB"""
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    if children:
        for child in children:
            child.select_set(True)
    bpy.context.view_layer.objects.active = obj

    # Apply rotation for game coordinate alignment
    obj.rotation_euler[2] = math.pi
    bpy.ops.object.transform_apply(rotation=True)

    try:
        bpy.ops.export_scene.gltf(
            filepath=filepath, export_format='GLB',
            use_selection=True, export_apply=True,
            export_normals=True, export_colors=False,
            export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=filepath, export_format='GLB',
            use_selection=True, export_normals=True,
        )
    print(f"  ✅ Exported: {os.path.basename(filepath)}")


def count_polys(obj):
    """Count total polygon faces for an object"""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    eval_obj = obj.evaluated_get(depsgraph)
    total = len(eval_obj.data.polygons)
    for child in obj.children:
        eval_child = child.evaluated_get(depsgraph)
        if hasattr(eval_child.data, 'polygons'):
            total += len(eval_child.data.polygons)
    return total


# ════════════════════════════════════════════════════════════
#  1. LOW-POLY LOD SHIP MESHES
#     Hull-only, no turrets/masts/superstructure, low segments
# ════════════════════════════════════════════════════════════

# Simplified dimensions per ship type (same proportions, hull only)
LOD_CONFIGS = {
    'battleship':   (251, 36, 45),
    'cruiser':      (205, 24, 35),
    'destroyer':    (115, 14, 25),
    'torpedo_boat': ( 35,  7,  8),
    'submarine':    ( 67,  8, 12),
    'carrier':      (265, 38, 40),
}

# Ship PBR colors (same as full-detail ships)
SHIP_COLORS = {
    'battleship':   ((0.15, 0.15, 0.18, 1.0), 0.45, 0.65),
    'cruiser':      ((0.18, 0.20, 0.22, 1.0), 0.40, 0.60),
    'destroyer':    ((0.22, 0.24, 0.26, 1.0), 0.35, 0.55),
    'torpedo_boat': ((0.25, 0.28, 0.26, 1.0), 0.30, 0.50),
    'submarine':    ((0.10, 0.10, 0.13, 1.0), 0.50, 0.70),
    'carrier':      ((0.16, 0.16, 0.20, 1.0), 0.40, 0.60),
}


def create_lod_hull(ship_type):
    """Create ultra-simple hull-only mesh for distant LOD"""
    clear_scene()
    l, w, h = LOD_CONFIGS[ship_type]

    objs = []

    if ship_type == 'submarine':
        # Cigar shape — just a cylinder
        objs.append(add_cyl_y(0, 0, 0, w * 0.45, l * 0.9, 12))
        objs.append(add_cone(0, l * 0.45, 0, w * 0.45, w * 0.1, l * 0.12, 8))  # Bow
        # Tiny conning tower
        objs.append(add_box(0, l * 0.05, h * 0.18, w * 0.2, l * 0.05, h * 0.15))
    elif ship_type == 'carrier':
        # Flat-top rectangle + angled bow
        objs.append(add_box(0, 0, h * 0.15, w * 0.55, l * 0.45, h * 0.12))  # Hull
        objs.append(add_box(0, 0, h * 0.28, w * 0.55, l * 0.42, h * 0.03))  # Flight deck
        objs.append(add_box(w * 0.35, -l * 0.05, h * 0.38, w * 0.08, l * 0.08, h * 0.08))  # Island
    else:
        # Generic warship LOD: tapered box hull + bridge block
        beam_half = w * 0.5
        # Main hull body
        objs.append(add_box(0, 0, h * 0.1, beam_half, l * 0.4, h * 0.12))
        # Bow taper
        objs.append(add_cone(0, l * 0.42, h * 0.1, beam_half, beam_half * 0.15, l * 0.12, 6))
        # Stern
        objs.append(add_box(0, -l * 0.42, h * 0.08, beam_half * 0.7, l * 0.06, h * 0.10))
        # Bridge block (single box)
        bridge_h = {'battleship': 0.10, 'cruiser': 0.08, 'destroyer': 0.06, 'torpedo_boat': 0.04}
        bh = bridge_h.get(ship_type, 0.06)
        objs.append(add_box(0, l * 0.05, h * 0.25, beam_half * 0.3, l * 0.06, h * bh))

    ship = join_objects(objs, f"lod_{ship_type}")

    # Apply material
    color, metallic, roughness = SHIP_COLORS.get(ship_type, ((0.2, 0.2, 0.2, 1.0), 0.4, 0.6))
    mat = create_material(f"{ship_type}_lod_mat", color, metallic, roughness)
    if ship.data.materials:
        ship.data.materials[0] = mat
    else:
        ship.data.materials.append(mat)

    finalize_model(ship)
    return ship


def build_all_lod():
    """Generate LOD meshes for all 6 ship types"""
    print("\n" + "═" * 60)
    print("  📐 BUILDING LOW-POLY LOD MESHES")
    print("═" * 60)

    results = []
    for ship_type in LOD_CONFIGS:
        start = time.time()
        try:
            ship = create_lod_hull(ship_type)
            polys = count_polys(ship)
            filepath = os.path.join(OUTPUT_DIR, f"ship_{ship_type}_lod_v{VERSION}.glb")
            export_glb(ship, filepath)
            elapsed = time.time() - start
            budget = POLY_BUDGETS['ship_lod']
            status = "✅" if polys <= budget else f"⚠️ OVER BUDGET ({polys}/{budget})"
            results.append((f"{ship_type}_lod", True, f"{elapsed:.1f}s {polys} polys {status}"))
        except Exception as ex:
            results.append((f"{ship_type}_lod", False, str(ex)))
            print(f"  ❌ {ship_type}_lod FAILED: {ex}")

    return results


# ════════════════════════════════════════════════════════════
#  2. CARRIER FLIGHT DECK DETAIL
#     Catapult rails, arresting wire grooves, painted lines
# ════════════════════════════════════════════════════════════

def create_carrier_deck_overlay():
    """Create carrier deck detail overlay (catapults, wires, markings)"""
    clear_scene()
    # Carrier dims: 265m long, 38m beam, flight deck ~45m wide
    l, w = 265, 45
    objs = []
    marking_objs = []

    # ── CATAPULT RAILS (2 bow catapults) ──
    cat_mat = create_material("catapult_steel", (0.30, 0.30, 0.32, 1.0), 0.6, 0.5)
    for s in [-1, 1]:
        # Rail track (thin elevated rail)
        rail = add_box(s * w * 0.15, l * 0.30, 0.15, 0.3, l * 0.25, 0.08)
        rail.data.materials.append(cat_mat)
        objs.append(rail)
        # Shuttle block
        shuttle = add_box(s * w * 0.15, l * 0.35, 0.25, 0.5, 1.0, 0.15)
        shuttle.data.materials.append(cat_mat)
        objs.append(shuttle)
        # Catapult track groove
        groove = add_box(s * w * 0.15, l * 0.30, 0.05, 0.15, l * 0.25, 0.05)
        groove.data.materials.append(cat_mat)
        objs.append(groove)

    # ── ARRESTING WIRES (4 wires across stern) ──
    wire_mat = create_material("arrest_wire", (0.20, 0.20, 0.22, 1.0), 0.7, 0.4)
    for i in range(4):
        wire_y = -l * 0.35 + i * 4.0  # 4m spacing between wires
        wire = add_box(0, wire_y, 0.12, w * 0.35, 0.08, 0.04)
        wire.data.materials.append(wire_mat)
        objs.append(wire)
        # Wire mount posts (both sides)
        for s in [-1, 1]:
            post = add_cyl(s * w * 0.36, wire_y, 0.20, 0.12, 0.25, 8)
            post.data.materials.append(wire_mat)
            objs.append(post)

    # ── PAINTED DECK MARKINGS ──
    white_mat = create_material("deck_white", (0.90, 0.90, 0.85, 1.0), 0.1, 0.8)
    yellow_mat = create_material("deck_yellow", (0.85, 0.75, 0.15, 1.0), 0.1, 0.75)

    # Center line (white dashed)
    for i in range(20):
        dash_y = -l * 0.38 + i * (l * 0.038)
        dash = add_box(0, dash_y, 0.08, 0.25, l * 0.015, 0.02)
        dash.data.materials.append(white_mat)
        marking_objs.append(dash)

    # "SPAES" parking lines (yellow diagonal)
    for i in range(6):
        park_y = -l * 0.15 + i * 12
        for s in [-1, 1]:
            park = add_box(s * w * 0.25, park_y, 0.08, 0.15, 4.0, 0.02)
            park.data.materials.append(yellow_mat)
            marking_objs.append(park)

    # Threshold markings (bold white bars at stern)
    for stripe in range(5):
        bar = add_box((stripe - 2) * 3.0, -l * 0.40, 0.08, 1.0, 4.0, 0.02)
        bar.data.materials.append(white_mat)
        marking_objs.append(bar)

    # Angled deck marking (port side landing area boundary — yellow)
    for i in range(15):
        ang_y = -l * 0.38 + i * (l * 0.04)
        ang_x = -w * 0.10 - i * 0.8  # Angled to port
        ang = add_box(ang_x, ang_y, 0.08, 0.20, l * 0.016, 0.02)
        ang.data.materials.append(yellow_mat)
        marking_objs.append(ang)

    # ── JET BLAST DEFLECTORS (2, behind catapults) ──
    jbd_mat = create_material("jbd_steel", (0.25, 0.25, 0.28, 1.0), 0.5, 0.55)
    for s in [-1, 1]:
        jbd = add_box(s * w * 0.15, l * 0.15, 1.5, 3.0, 0.3, 2.5)
        jbd.data.materials.append(jbd_mat)
        objs.append(jbd)

    # Join all
    deck_detail = join_objects(objs + marking_objs, "carrier_deck_detail")
    finalize_model(deck_detail)
    return deck_detail


# ════════════════════════════════════════════════════════════
#  3. SHIP DAMAGE STATE MODELS
#     Broken mast, hull breach, listing geometry
# ════════════════════════════════════════════════════════════

def create_damaged_ship(ship_type):
    """Create a damaged variant with broken mast, hull breach, and debris"""
    clear_scene()
    l, w, h = LOD_CONFIGS[ship_type]

    objs = []
    # Base hull (slightly deformed — lower on one side for list effect)
    hull = create_hull(l, w, h * 0.9, ship_type)
    hull.location.z = -h * 0.05  # Ship sits lower (flooding)

    # ── HULL BREACH (starboard side, midships) ──
    breach_mat = create_material("breach_dark", (0.05, 0.05, 0.05, 1.0), 0.2, 0.9)
    # Hole silhouette (dark box recessed into hull)
    breach = add_box(w * 0.48, l * 0.02, h * 0.05, w * 0.08, l * 0.06, h * 0.08)
    breach.data.materials.append(breach_mat)
    objs.append(breach)
    # Torn metal edges around breach
    for s in [-1, 1]:
        edge = add_box(w * 0.50, l * 0.02 + s * l * 0.065, h * 0.05,
                       w * 0.04, l * 0.01, h * 0.09)
        objs.append(edge)

    # ── BROKEN MAST (tilted, snapped) ──
    if ship_type not in ['submarine', 'torpedo_boat']:
        mast_base_z = h * 0.35
        # Mast stump (lower portion still standing)
        stump = add_cyl(0, l * 0.12, mast_base_z + h * 0.08, w * 0.02, h * 0.16, 8)
        objs.append(stump)
        # Fallen mast section (draped over starboard side)
        fallen = add_cyl_y(w * 0.15, l * 0.10, mast_base_z + h * 0.15,
                          w * 0.015, h * 0.25, 8, elev_deg=-35)
        objs.append(fallen)
        # Rigging debris (tangled wires)
        for i in range(3):
            wire = add_cyl_y(w * 0.08 + i * w * 0.04, l * 0.12 - i * l * 0.02,
                            mast_base_z + h * 0.06, w * 0.003, h * 0.12, 4)
            objs.append(wire)

    # ── FIRE / SMOKE STACK (blackened funnel) ──
    if ship_type in ['battleship', 'cruiser', 'destroyer']:
        smoke_mat = create_material("soot_black", (0.08, 0.08, 0.06, 1.0), 0.15, 0.85)
        # Damaged funnel (tilted and scorched)
        funnel = add_cyl(0, -l * 0.02, h * 0.28, w * 0.08, h * 0.15, 12)
        funnel.data.materials.append(smoke_mat)
        funnel.rotation_euler[0] = math.radians(12)  # Tilted forward
        objs.append(funnel)

    # ── FLOODING WATERLINE (raised, ship sits lower) ──
    water_mat = create_material("flood_water", (0.08, 0.15, 0.22, 0.7), 0.1, 0.3)
    # Water surface around hull (slightly higher than normal waterline)
    flood = add_box(0, 0, h * 0.02, w * 0.55, l * 0.48, 0.3)
    flood.data.materials.append(water_mat)
    objs.append(flood)

    # ── DEBRIS SCATTERED ──
    import random
    random.seed(hash(ship_type))
    for _ in range(8):
        dx = random.uniform(-w * 0.4, w * 0.4)
        dy = random.uniform(-l * 0.3, l * 0.3)
        debris_size = random.uniform(w * 0.01, w * 0.04)
        debris = add_box(dx, dy, h * 0.02, debris_size, debris_size * 1.5, debris_size * 0.3)
        objs.append(debris)

    # Join with hull
    all_objs = [hull] + objs
    damaged = join_objects(all_objs, f"damaged_{ship_type}")

    # Dark scorched material
    color, metallic, roughness = SHIP_COLORS.get(ship_type, ((0.2, 0.2, 0.2, 1.0), 0.4, 0.6))
    # Darken the base color for damaged look
    dark_color = (color[0] * 0.6, color[1] * 0.5, color[2] * 0.5, 1.0)
    mat = create_material(f"{ship_type}_damaged_mat", dark_color, metallic * 0.7, roughness * 1.2)
    if damaged.data.materials:
        damaged.data.materials[0] = mat
    else:
        damaged.data.materials.append(mat)

    finalize_model(damaged)
    return damaged


def build_all_damage():
    """Generate damaged variants for all combat ship types"""
    print("\n" + "═" * 60)
    print("  🔥 BUILDING DAMAGE STATE MODELS")
    print("═" * 60)

    results = []
    damage_types = ['battleship', 'cruiser', 'destroyer', 'carrier']  # Skip TB and sub
    for ship_type in damage_types:
        start = time.time()
        try:
            ship = create_damaged_ship(ship_type)
            polys = count_polys(ship)
            filepath = os.path.join(OUTPUT_DIR, f"ship_{ship_type}_damaged_v{VERSION}.glb")
            export_glb(ship, filepath)
            elapsed = time.time() - start
            results.append((f"{ship_type}_damaged", True, f"{elapsed:.1f}s {polys} polys"))
        except Exception as ex:
            results.append((f"{ship_type}_damaged", False, str(ex)))
            print(f"  ❌ {ship_type}_damaged FAILED: {ex}")

    return results


# ════════════════════════════════════════════════════════════
#  4. WAKE / FOAM DECAL MESHES
#     Flat textured planes for bow wave and stern wake
# ════════════════════════════════════════════════════════════

def create_wake_bow():
    """Create V-shaped bow wave mesh"""
    clear_scene()
    objs = []

    wake_mat = create_material("bow_wake", (0.85, 0.92, 0.95, 0.6), 0.05, 0.25)

    # V-shaped bow wave — two angled flat planes
    for s in [-1, 1]:
        # Main wave arm (angled out from bow)
        wave = add_box(s * 8, -5, 0.1, 2.0, 15.0, 0.08)
        wave.rotation_euler[2] = s * math.radians(25)  # Angle outward
        wave.data.materials.append(wake_mat)
        objs.append(wave)
        # Foam crest (white)
        foam_mat = create_material(f"foam_crest_{s}", (0.95, 0.97, 1.0, 0.8), 0.05, 0.3)
        foam = add_box(s * 6, -3, 0.18, 1.0, 12.0, 0.05)
        foam.rotation_euler[2] = s * math.radians(25)
        foam.data.materials.append(foam_mat)
        objs.append(foam)

    # Bow contact splash
    splash = add_cyl(0, 2, 0.15, 3.0, 0.12, 16)
    splash.data.materials.append(wake_mat)
    objs.append(splash)

    wake = join_objects(objs, "wake_bow")
    finalize_model(wake)
    return wake


def create_wake_stern():
    """Create stern wake trail mesh (long churning water behind ship)"""
    clear_scene()
    objs = []

    wake_mat = create_material("stern_wake", (0.75, 0.85, 0.90, 0.5), 0.05, 0.30)
    foam_mat = create_material("stern_foam", (0.90, 0.94, 0.98, 0.7), 0.05, 0.25)

    # Main wake trail (gets wider toward stern, fading)
    trail_sections = 8
    for i in range(trail_sections):
        y = -i * 20 - 5       # Behind ship
        width = 4 + i * 2.5   # Expanding wake
        alpha = 0.7 - i * 0.08
        trail = add_box(0, y, 0.05, width, 10, 0.06)
        mat = create_material(f"wake_trail_{i}", (0.80, 0.88, 0.92, alpha), 0.05, 0.30)
        trail.data.materials.append(mat)
        objs.append(trail)

    # Propeller wash (central churning)
    for i in range(4):
        churn = add_cyl(0, -i * 12 - 3, 0.10, 2.5 + i * 0.5, 0.10, 12)
        churn.data.materials.append(foam_mat)
        objs.append(churn)

    wake = join_objects(objs, "wake_stern")
    finalize_model(wake)
    return wake


def build_all_wakes():
    """Generate bow and stern wake meshes"""
    print("\n" + "═" * 60)
    print("  🌊 BUILDING WAKE / FOAM MESHES")
    print("═" * 60)

    results = []

    # Bow wave
    try:
        start = time.time()
        bow = create_wake_bow()
        filepath = os.path.join(OUTPUT_DIR, f"wake_bow_v{VERSION}.glb")
        export_glb(bow, filepath)
        results.append(('wake_bow', True, f"{time.time()-start:.1f}s"))
    except Exception as ex:
        results.append(('wake_bow', False, str(ex)))

    # Stern wake
    try:
        start = time.time()
        stern = create_wake_stern()
        filepath = os.path.join(OUTPUT_DIR, f"wake_stern_v{VERSION}.glb")
        export_glb(stern, filepath)
        results.append(('wake_stern', True, f"{time.time()-start:.1f}s"))
    except Exception as ex:
        results.append(('wake_stern', False, str(ex)))

    # Carrier deck detail
    try:
        start = time.time()
        deck = create_carrier_deck_overlay()
        filepath = os.path.join(OUTPUT_DIR, f"carrier_deck_detail_v{VERSION}.glb")
        export_glb(deck, filepath)
        results.append(('carrier_deck', True, f"{time.time()-start:.1f}s"))
    except Exception as ex:
        results.append(('carrier_deck', False, str(ex)))

    return results


# ════════════════════════════════════════════════════════════
#  5. TORPEDO & SHELL PROJECTILE MODELS
# ════════════════════════════════════════════════════════════

def create_torpedo():
    """
    Mark 14 torpedo — 6.25m long, 533mm (21") diameter
    Cigar body + 4 tail fins + contra-rotating propellers
    """
    clear_scene()
    objs = []

    torp_r = 0.267   # 533mm / 2
    torp_l = 6.25

    # ── MAIN BODY (cylinder sections) ──
    # Warhead (nose cone)
    objs.append(add_cone(0, torp_l * 0.45, 0, torp_r, torp_r * 0.15, torp_l * 0.12, 16))
    # Forward body
    objs.append(add_cyl_y(0, torp_l * 0.20, 0, torp_r, torp_l * 0.40, 16))
    # Mid body
    objs.append(add_cyl_y(0, -torp_l * 0.10, 0, torp_r * 0.98, torp_l * 0.22, 16))
    # Aft body (slight taper)
    objs.append(add_cyl_y(0, -torp_l * 0.30, 0, torp_r * 0.90, torp_l * 0.18, 16))
    # Tail section
    objs.append(add_cyl_y(0, -torp_l * 0.42, 0, torp_r * 0.75, torp_l * 0.08, 12))

    # ── TAIL FINS (cruciform — 4 fins) ──
    fin_l = torp_l * 0.08
    fin_h = torp_r * 1.8
    fin_t = torp_r * 0.06
    for s in [-1, 1]:
        # Horizontal fins
        objs.append(add_box(s * fin_h * 0.5, -torp_l * 0.45, 0,
                           fin_h * 0.5, fin_l, fin_t))
        # Vertical fins
        objs.append(add_box(0, -torp_l * 0.45, s * fin_h * 0.5,
                           fin_t, fin_l, fin_h * 0.5))

    # ── PROPELLERS (contra-rotating pair) ──
    prop_y = -torp_l * 0.48
    for pair_offset, direction in [(0.02, 1), (-0.02, -1)]:
        # Hub
        objs.append(add_cyl_y(0, prop_y + pair_offset, 0, torp_r * 0.15, torp_r * 0.08, 8))
        # 2 blades per prop
        for b in range(2):
            angle = b * math.pi + (0 if direction > 0 else math.pi * 0.5)
            bx = math.cos(angle) * torp_r * 0.6
            bz = math.sin(angle) * torp_r * 0.6
            objs.append(add_box(bx, prop_y + pair_offset, bz,
                               torp_r * 0.35, torp_r * 0.05, torp_r * 0.08))

    # ── DEPTH MECHANISM (external band) ──
    objs.append(add_cyl_y(0, torp_l * 0.05, 0, torp_r * 1.02, torp_r * 0.05, 16))
    objs.append(add_cyl_y(0, -torp_l * 0.15, 0, torp_r * 1.02, torp_r * 0.05, 16))

    torpedo = join_objects(objs, "projectile_torpedo")
    mat = create_material("torpedo_mat", (0.12, 0.14, 0.12, 1.0), 0.5, 0.6)
    if torpedo.data.materials:
        torpedo.data.materials[0] = mat
    else:
        torpedo.data.materials.append(mat)
    finalize_model(torpedo)
    return torpedo


def create_shell():
    """
    Naval AP shell — ~1.5m long, 380mm (~15") diameter
    Pointed nose, driving band, boat-tail base
    """
    clear_scene()
    objs = []

    shell_r = 0.19   # 380mm / 2
    shell_l = 1.5

    # ── OGIVE NOSE (pointed) ──
    objs.append(add_cone(0, shell_l * 0.40, 0, shell_r * 0.6, shell_r * 0.05, shell_l * 0.20, 16))
    # Windscreen (sharp point)
    objs.append(add_cone(0, shell_l * 0.48, 0, shell_r * 0.08, 0.005, shell_l * 0.05, 8))

    # ── MAIN BODY (cylindrical) ──
    objs.append(add_cyl_y(0, shell_l * 0.08, 0, shell_r, shell_l * 0.50, 16))

    # ── DRIVING BAND (copper ring) ──
    band_mat = create_material("driving_band", (0.72, 0.45, 0.15, 1.0), 0.6, 0.4)
    band = add_cyl_y(0, -shell_l * 0.12, 0, shell_r * 1.04, shell_l * 0.03, 16)
    band.data.materials.append(band_mat)
    objs.append(band)

    # ── BOAT-TAIL (tapered base) ──
    objs.append(add_cone(0, -shell_l * 0.28, 0, shell_r, shell_r * 0.7, shell_l * 0.15, 12))
    # Base plug
    objs.append(add_cyl_y(0, -shell_l * 0.38, 0, shell_r * 0.65, shell_l * 0.04, 12))

    shell = join_objects(objs, "projectile_shell")
    mat = create_material("shell_mat", (0.18, 0.18, 0.16, 1.0), 0.55, 0.55)
    if shell.data.materials:
        shell.data.materials[0] = mat
    else:
        shell.data.materials.append(mat)
    finalize_model(shell)
    return shell


def build_all_projectiles():
    """Generate torpedo and shell models"""
    print("\n" + "═" * 60)
    print("  💣 BUILDING PROJECTILE MODELS")
    print("═" * 60)

    results = []

    # Torpedo
    try:
        start = time.time()
        torp = create_torpedo()
        polys = count_polys(torp)
        filepath = os.path.join(OUTPUT_DIR, f"projectile_torpedo_v{VERSION}.glb")
        export_glb(torp, filepath)
        results.append(('torpedo', True, f"{time.time()-start:.1f}s {polys} polys"))
    except Exception as ex:
        results.append(('torpedo', False, str(ex)))
        print(f"  ❌ torpedo FAILED: {ex}")

    # Shell
    try:
        start = time.time()
        sh = create_shell()
        polys = count_polys(sh)
        filepath = os.path.join(OUTPUT_DIR, f"projectile_shell_v{VERSION}.glb")
        export_glb(sh, filepath)
        results.append(('shell', True, f"{time.time()-start:.1f}s {polys} polys"))
    except Exception as ex:
        results.append(('shell', False, str(ex)))
        print(f"  ❌ shell FAILED: {ex}")

    return results


# ════════════════════════════════════════════════════════════
#  PIPELINE VALIDATION
#  Poly count checking + batch render previews
# ════════════════════════════════════════════════════════════

def validate_models():
    """Scan existing GLBs and report poly counts vs budgets"""
    print("\n" + "═" * 60)
    print("  🔍 PIPELINE VALIDATION — Poly Count Audit")
    print("═" * 60)

    import glob
    glb_files = sorted(glob.glob(os.path.join(OUTPUT_DIR, "*.glb")))
    results = []

    for glb_path in glb_files:
        basename = os.path.basename(glb_path)
        try:
            clear_scene()
            bpy.ops.import_scene.gltf(filepath=glb_path)

            total_polys = 0
            total_verts = 0
            for obj in bpy.context.scene.objects:
                if obj.type == 'MESH':
                    total_polys += len(obj.data.polygons)
                    total_verts += len(obj.data.vertices)

            # Determine budget category
            if '_lod' in basename:
                budget = POLY_BUDGETS['ship_lod']
                category = 'LOD'
            elif 'projectile' in basename:
                budget = POLY_BUDGETS['projectile']
                category = 'PROJ'
            elif 'wake' in basename:
                budget = POLY_BUDGETS['wake']
                category = 'WAKE'
            elif 'aircraft' in basename:
                budget = POLY_BUDGETS['aircraft']
                category = 'AIR'
            elif 'ship' in basename:
                budget = POLY_BUDGETS['ship']
                category = 'SHIP'
            else:
                budget = 10000
                category = 'OTHER'

            status = "✅" if total_polys <= budget else "⚠️ OVER"
            print(f"  {status} [{category:>5}] {basename:<45} {total_polys:>6} polys / {budget:>6} budget  ({total_verts} verts)")
            results.append((basename, total_polys, budget, total_polys <= budget))

        except Exception as ex:
            print(f"  ❌ {basename}: Failed to import — {ex}")
            results.append((basename, -1, 0, False))

    # Summary
    total = len(results)
    within_budget = sum(1 for _, _, _, ok in results if ok)
    over_budget = total - within_budget
    print(f"\n  📊 {total} models scanned: {within_budget} within budget, {over_budget} over budget")

    return results


def render_preview(obj, filepath):
    """Render a quick thumbnail of an object (256x256)"""
    # Set up camera
    cam_data = bpy.data.cameras.new("preview_cam")
    cam_data.lens = 50
    cam_obj = bpy.data.objects.new("preview_cam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    bpy.context.scene.camera = cam_obj

    # Position camera to frame the object
    bbox = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    center = sum(bbox, Vector()) / 8
    size = max((bbox[6] - bbox[0]).length, 1.0)
    cam_obj.location = center + Vector((size * 0.8, -size * 1.2, size * 0.6))
    direction = center - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()

    # Render settings
    bpy.context.scene.render.resolution_x = 256
    bpy.context.scene.render.resolution_y = 256
    bpy.context.scene.render.engine = 'BLENDER_EEVEE_NEXT' if bpy.app.version >= (4, 0, 0) else 'BLENDER_EEVEE'
    bpy.context.scene.render.filepath = filepath
    bpy.context.scene.render.image_settings.file_format = 'PNG'

    # Light
    light_data = bpy.data.lights.new("preview_light", 'SUN')
    light_data.energy = 3
    light_obj = bpy.data.objects.new("preview_light", light_data)
    light_obj.rotation_euler = (math.radians(45), 0, math.radians(30))
    bpy.context.collection.objects.link(light_obj)

    bpy.ops.render.render(write_still=True)
    print(f"  📸 Preview: {os.path.basename(filepath)}")

    # Cleanup
    bpy.data.objects.remove(cam_obj)
    bpy.data.objects.remove(light_obj)
    bpy.data.cameras.remove(cam_data)
    bpy.data.lights.remove(light_data)


def render_all_previews():
    """Generate thumbnail previews for all GLBs"""
    import glob

    print("\n" + "═" * 60)
    print("  📸 RENDERING MODEL PREVIEWS")
    print("═" * 60)

    preview_dir = os.path.join(OUTPUT_DIR, "previews")
    os.makedirs(preview_dir, exist_ok=True)

    glb_files = sorted(glob.glob(os.path.join(OUTPUT_DIR, "*.glb")))
    results = []
    from mathutils import Vector

    for glb_path in glb_files:
        basename = os.path.splitext(os.path.basename(glb_path))[0]
        try:
            clear_scene()
            bpy.ops.import_scene.gltf(filepath=glb_path)

            # Find the main object
            main_obj = None
            for obj in bpy.context.scene.objects:
                if obj.type == 'MESH':
                    main_obj = obj
                    break

            if main_obj:
                preview_path = os.path.join(preview_dir, f"{basename}.png")
                render_preview(main_obj, preview_path)
                results.append((basename, True, preview_path))
            else:
                results.append((basename, False, "No mesh found"))
        except Exception as ex:
            results.append((basename, False, str(ex)))
            print(f"  ❌ {basename}: {ex}")

    print(f"\n  📊 {len(results)} previews generated in {preview_dir}")
    return results


# ════════════════════════════════════════════════════════════
#  MAIN
# ════════════════════════════════════════════════════════════

def print_summary(all_results, total_elapsed):
    print("\n" + "═" * 60)
    print("  📊 MARITIME EXTRAS BUILD SUMMARY")
    print("═" * 60)

    total = len(all_results)
    passed = sum(1 for _, ok, _ in all_results if ok)
    failed = total - passed

    for name, ok, info in all_results:
        status = "✅" if ok else "❌"
        print(f"  {status} {name:<25} {info}")

    print(f"\n  Total: {total} | Passed: {passed} | Failed: {failed}")
    print(f"  ⏱️  Time: {total_elapsed:.1f}s")
    print("═" * 60)


def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)

    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []

    do_lod = do_damage = do_effects = do_validate = do_preview = True

    if '--lod-only' in argv:
        do_damage = do_effects = do_validate = do_preview = False
    elif '--damage-only' in argv:
        do_lod = do_effects = do_validate = do_preview = False
    elif '--effects-only' in argv:
        do_lod = do_damage = do_validate = do_preview = False
    elif '--validate' in argv:
        do_lod = do_damage = do_effects = do_preview = False
    elif '--preview' in argv:
        do_lod = do_damage = do_effects = do_validate = False

    print("\n" + "═" * 60)
    print(f"  🏗️  MARITIME EXTRAS PIPELINE v{VERSION}")
    print(f"  Output: {OUTPUT_DIR}")
    print("═" * 60)

    total_start = time.time()
    all_results = []

    if do_lod:
        all_results.extend(build_all_lod())
    if do_damage:
        all_results.extend(build_all_damage())
    if do_effects:
        all_results.extend(build_all_wakes())
        all_results.extend(build_all_projectiles())
    if do_validate:
        validate_models()
    if do_preview:
        render_all_previews()

    print_summary(all_results, time.time() - total_start)


if __name__ == '__main__':
    main()
