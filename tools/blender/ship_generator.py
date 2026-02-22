"""
V2 Ship Generator — 100% Blueprint-Accurate WW2 Naval Models
All geometry via bmesh/from_pydata (no bpy.ops primitives)
Smooth shading + Weighted Normals + Auto UV + PBR Materials + Draco GLB
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector

# ============================================================
#  UTILITIES — Direct mesh creation (no bpy.ops)
# ============================================================
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)

def create_material(name, base_color, metallic=0.4, roughness=0.65):
    """PBR material with proper metallic/roughness for naval steel"""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    bsdf.inputs['Base Color'].default_value = base_color
    bsdf.inputs['Roughness'].default_value = roughness
    bsdf.inputs['Metallic'].default_value = metallic
    return mat

def join_objects(objs, name):
    if not objs:
        return None
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    # Apply all transforms (rotation, scale) before joining
    # This bakes rotated barrels, funnels etc. into vertex positions
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.ops.object.join()
    objs[0].name = name
    return objs[0]

# ── Fast primitives via from_pydata ──────────────────────────
def _link(mesh, name):
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj

def add_box(cx, cy, cz, sx, sy, sz):
    """Create box centered at (cx,cy,cz) with half-extents (sx,sy,sz)"""
    verts = [
        (cx-sx, cy-sy, cz-sz), (cx+sx, cy-sy, cz-sz),
        (cx+sx, cy+sy, cz-sz), (cx-sx, cy+sy, cz-sz),
        (cx-sx, cy-sy, cz+sz), (cx+sx, cy-sy, cz+sz),
        (cx+sx, cy+sy, cz+sz), (cx-sx, cy+sy, cz+sz),
    ]
    faces = [
        (0,1,2,3), (4,7,6,5), (0,4,5,1),
        (1,5,6,2), (2,6,7,3), (3,7,4,0),
    ]
    mesh = bpy.data.meshes.new("Box")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    return _link(mesh, "Box")

def add_cyl(cx, cy, cz, radius, height, segs=32):
    """Create cylinder centered at (cx,cy,cz) along Z axis"""
    verts = []
    faces = []
    hz = height / 2
    # Bottom + top rings
    for ring in range(2):
        z = cz - hz + ring * height
        for i in range(segs):
            a = 2 * math.pi * i / segs
            verts.append((cx + math.cos(a)*radius, cy + math.sin(a)*radius, z))
    # Bottom cap center, top cap center
    bi = len(verts)
    verts.append((cx, cy, cz - hz))
    ti = len(verts)
    verts.append((cx, cy, cz + hz))
    # Side faces
    for i in range(segs):
        j = (i+1) % segs
        faces.append((i, j, segs+j, segs+i))
    # Bottom cap
    for i in range(segs):
        j = (i+1) % segs
        faces.append((bi, j, i))
    # Top cap
    for i in range(segs):
        j = (i+1) % segs
        faces.append((ti, segs+i, segs+j))
    mesh = bpy.data.meshes.new("Cyl")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    return _link(mesh, "Cyl")

def add_cyl_y(cx, cy, cz, radius, length, segs=32, elev_deg=0):
    """Create cylinder along Y axis (for barrels/torpedoes).
    Optional elev_deg tilts the barrel upward.
    Vertices baked — no rotation_euler needed."""
    verts = []
    faces = []
    hy = length / 2
    elev = math.radians(elev_deg)
    cos_e = math.cos(elev)
    sin_e = math.sin(elev)
    for ring in range(2):
        y_local = -hy + ring * length
        # Apply elevation rotation (around X axis)
        y_world = cy + y_local * cos_e
        z_world = cz + y_local * sin_e
        for i in range(segs):
            a = 2 * math.pi * i / segs
            verts.append((cx + math.cos(a)*radius, y_world + math.sin(a)*radius * sin_e, z_world + math.sin(a)*radius * cos_e))
    # Adjust: the ring vertices should circle around the barrel axis, not the Z axis
    # Recalculate properly: barrel axis is along Y (tilted by elevation)
    verts = []
    for ring in range(2):
        y_local = -hy + ring * length
        y_world = cy + y_local * cos_e
        z_world = cz + y_local * sin_e
        for i in range(segs):
            a = 2 * math.pi * i / segs
            # Circle in XZ plane perpendicular to barrel axis
            dx = math.cos(a) * radius
            dz = math.sin(a) * radius
            # Rotate dz component by elevation
            verts.append((cx + dx, y_world - dz * sin_e, z_world + dz * cos_e))
    bi = len(verts)
    verts.append((cx, cy - hy * cos_e, cz - hy * sin_e))  # rear cap center
    ti = len(verts)
    verts.append((cx, cy + hy * cos_e, cz + hy * sin_e))  # front cap center
    for i in range(segs):
        j = (i+1) % segs
        faces.append((i, j, segs+j, segs+i))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((bi, j, i))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((ti, segs+i, segs+j))
    mesh = bpy.data.meshes.new("CylY")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    return _link(mesh, "CylY")

def add_cone(cx, cy, cz, r1, r2, height, segs=20):
    """Create truncated cone (r1=bottom, r2=top) centered at (cx,cy,cz)"""
    verts = []
    faces = []
    hz = height / 2
    for ring, r in enumerate([r1, r2]):
        z = cz - hz + ring * height
        for i in range(segs):
            a = 2 * math.pi * i / segs
            verts.append((cx + math.cos(a)*r, cy + math.sin(a)*r, z))
    bi = len(verts); verts.append((cx, cy, cz - hz))
    ti = len(verts); verts.append((cx, cy, cz + hz))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((i, j, segs+j, segs+i))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((bi, j, i))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((ti, segs+i, segs+j))
    mesh = bpy.data.meshes.new("Cone")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    return _link(mesh, "Cone")


# ============================================================
#  POST-PROCESSING — Shading, UV, Normals
# ============================================================
def finalize_model(obj):
    """Apply smooth shading, weighted normals, UV unwrap"""
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    # Smooth shading
    bpy.ops.object.shade_smooth()

    # Auto smooth by angle (sharp edges > 35°)
    # Blender 5.0: use modifier approach
    try:
        mod = obj.modifiers.new(name="SmoothByAngle", type='NODES')
        # Fallback: if modifier isn't available, use mesh auto_smooth
        obj.modifiers.remove(mod)
        obj.data.use_auto_smooth = True
        obj.data.auto_smooth_angle = math.radians(35)
    except:
        try:
            obj.data.use_auto_smooth = True
            obj.data.auto_smooth_angle = math.radians(35)
        except:
            pass  # Blender version may handle this differently

    # Weighted normals for flat steel surfaces
    try:
        mod = obj.modifiers.new(name="WeightedNormal", type='WEIGHTED_NORMAL')
        mod.mode = 'FACE_AREA'
        mod.weight = 50
        mod.keep_sharp = True
    except:
        pass

    # UV unwrap
    try:
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(
            angle_limit=math.radians(66),
            island_margin=0.02,
            correct_aspect=True
        )
        bpy.ops.object.mode_set(mode='OBJECT')
    except:
        try:
            bpy.ops.object.mode_set(mode='OBJECT')
        except:
            pass


# ============================================================
#  HULL GENERATION — V4: Proper naval architecture
#  Features: bow flare, clipper bow, stern shape, freeboard,
#            sheer line, tumblehome, per-class waterline profiles
# ============================================================

# Per-class hull parameters: (bow_rake, bow_flare, stern_type, freeboard, sheer_bow, sheer_stern, tumblehome)
HULL_PARAMS = {
    'battleship':   {'bow_rake': 22, 'bow_flare': 1.55, 'stern': 'cruiser',  'freeboard': 12.0, 'sheer_bow': 8.0, 'sheer_stern': 4.0, 'tumblehome': 0.10},
    'cruiser':      {'bow_rake': 28, 'bow_flare': 1.60, 'stern': 'cruiser',  'freeboard': 9.0,  'sheer_bow': 7.0, 'sheer_stern': 3.5, 'tumblehome': 0.08},
    'destroyer':    {'bow_rake': 32, 'bow_flare': 1.65, 'stern': 'transom',  'freeboard': 6.0,  'sheer_bow': 6.0, 'sheer_stern': 3.0, 'tumblehome': 0.05},
    'torpedo_boat': {'bow_rake': 24, 'bow_flare': 1.45, 'stern': 'transom',  'freeboard': 2.0,  'sheer_bow': 2.5, 'sheer_stern': 1.2, 'tumblehome': 0.00},
    'carrier':      {'bow_rake': 25, 'bow_flare': 1.40, 'stern': 'cruiser',  'freeboard': 14.0, 'sheer_bow': 7.0, 'sheer_stern': 3.0, 'tumblehome': 0.06},
    'submarine':    {'bow_rake': 0,  'bow_flare': 1.00, 'stern': 'torpedo',  'freeboard': 0,    'sheer_bow': 0,   'sheer_stern': 0,   'tumblehome': 0.00},
}

def create_hull(length, beam, draft, ship_type):
    bm = bmesh.new()
    segments = 98  # High-quality hull (~25K target per ship)
    radial = 50    # Very smooth cross-section curves
    is_sub = (ship_type == 'submarine')
    params = HULL_PARAMS.get(ship_type, HULL_PARAMS['destroyer'])

    freeboard = params['freeboard']
    sheer_bow = params['sheer_bow']
    sheer_stern = params['sheer_stern']
    bow_flare = params['bow_flare']
    tumblehome_factor = params['tumblehome']
    bow_rake = params['bow_rake']

    verts_grid = []
    for i in range(segments + 1):
        t = i / segments  # 0=stern, 1=bow
        y = (t - 0.5) * length

        # ── Bow rake: shift forward sections upward and forward ──
        bow_shift_y = 0
        if not is_sub and t > 0.92:
            rake_t = (t - 0.92) / 0.08
            bow_shift_y = rake_t * bow_rake * 0.3  # slight forward lean

        # ── Sheer line: deck height variation ──
        if not is_sub:
            if t > 0.8:
                sheer = sheer_bow * ((t - 0.8) / 0.2) ** 1.5
            elif t < 0.15:
                sheer = sheer_stern * ((0.15 - t) / 0.15) ** 1.5
            else:
                sheer = 0
        else:
            sheer = 0

        # ── Width profile per ship type ──
        if ship_type == 'battleship':
            # Bismarck: symmetric cigar, widest at midships
            if t > 0.88:
                w_wl = beam * (1.0 - ((t - 0.88) / 0.12) ** 1.5)
            elif t < 0.10:
                w_wl = beam * (0.55 + 0.45 * (t / 0.10))
            else:
                # Slight widening at midships
                mid_t = abs(t - 0.50) / 0.50
                w_wl = beam * (1.0 - 0.03 * mid_t * mid_t)
        elif ship_type == 'cruiser':
            # Hipper: narrower, more pronounced taper
            if t > 0.80:
                w_wl = beam * (1.0 - ((t - 0.80) / 0.20) ** 1.7)
            elif t < 0.08:
                w_wl = beam * (0.30 + 0.70 * (t / 0.08))
            else:
                mid_t = abs(t - 0.48) / 0.48
                w_wl = beam * (1.0 - 0.04 * mid_t * mid_t)
        elif ship_type == 'destroyer':
            # Fletcher: flush deck, fine entry
            if t > 0.68:
                w_wl = beam * (1.0 - ((t - 0.68) / 0.32) ** 2.0)
            elif t < 0.07:
                w_wl = beam * (0.30 + 0.70 * (t / 0.07))
            else:
                w_wl = beam
        elif ship_type == 'torpedo_boat':
            # S-100: very fine bow, round bottom
            if t > 0.50:
                w_wl = beam * (1.0 - ((t - 0.50) / 0.50) ** 2.5)
            elif t < 0.08:
                w_wl = beam * (0.30 + 0.70 * (t / 0.08))
            else:
                w_wl = beam
        elif ship_type == 'carrier':
            # Essex: wide amidships, BLUNT bow (no spike!)
            if t > 0.90:
                bow_t = (t - 0.90) / 0.10
                w_wl = beam * (1.0 - bow_t * 0.55)  # Never below 45% beam at bow tip
            elif t < 0.06:
                w_wl = beam * (0.60 + 0.40 * (t / 0.06))
            else:
                w_wl = beam
        elif is_sub:
            # Type VIIC: cigar shape
            w_wl = beam * math.sin(max(t * math.pi, 0.01)) ** 0.55
        else:
            w_wl = beam * 0.8

        # Safety: clamp minimum hull width to avoid degenerate spikes
        w_wl = max(w_wl, beam * 0.25)

        hw_wl = w_wl / 2  # half-width at waterline

        ring = []
        if is_sub:
            # Full cylinder cross-section
            total_pts = radial * 2
            for j in range(total_pts + 1):
                theta = (j / total_pts) * 2 * math.pi
                vx = math.cos(theta) * hw_wl
                vz = math.sin(theta) * hw_wl
                ring.append(bm.verts.new((vx, y, vz)))
        else:
            # ── V4 hull cross-section ──
            # Build from keel (bottom) up port side, across deck, down starboard
            # Points: keel → bilge → waterline → freeboard top (with flare/tumblehome)

            # Bow flare: above-waterline beam is wider at bow
            if t > 0.75:
                local_flare = 1.0 + (bow_flare - 1.0) * ((t - 0.75) / 0.25) ** 0.8
            else:
                local_flare = 1.0

            # Tumblehome: above-waterline beam narrows slightly
            local_tumblehome = tumblehome_factor

            # Half-width at deck level (considering flare and tumblehome)
            hw_deck = hw_wl * local_flare * (1.0 - local_tumblehome)

            deck_z = sheer  # deck height at this station

            # Stern shape adjustments
            if params['stern'] == 'transom' and t < 0.04:
                # Transom: stern doesn't close to a point, stays ~60% width
                stern_factor = 0.60 + 0.40 * (t / 0.04)
                hw_wl *= stern_factor
                hw_deck *= stern_factor
            elif params['stern'] == 'cruiser' and t < 0.06:
                # Cruiser stern: gentle rounding
                stern_factor = 0.35 + 0.65 * (t / 0.06) ** 0.7
                hw_wl *= stern_factor
                hw_deck *= stern_factor

            # Build cross-section: starboard side bottom-to-top, then port side top-to-bottom
            cross_pts = []

            # Number of points for underwater hull
            n_under = radial
            # Number of points for freeboard (above waterline)
            n_free = max(3, radial // 4) if freeboard > 0 else 0

            # --- Starboard side, keel to waterline ---
            for j in range(n_under + 1):
                frac = j / n_under  # 0=keel center, 1=waterline edge

                # Base shape: elliptical cross-section
                theta = frac * math.pi / 2
                vx = math.sin(theta) * hw_wl
                vz = -math.cos(theta) * draft

                # Bilge turn: flatten bottom
                bilge_region = 1.0 - frac  # 1 at keel, 0 at waterline
                if bilge_region > 0.5:
                    vz *= 0.85  # flatten keel area

                cross_pts.append((vx, vz))

            # --- Starboard freeboard: waterline to deck edge ---
            if n_free > 0:
                for j in range(1, n_free + 1):
                    frac = j / n_free  # 0=waterline, 1=deck edge
                    # Interpolate width from waterline to deck
                    vx = hw_wl + (hw_deck - hw_wl) * frac
                    vz = frac * (deck_z + freeboard)
                    cross_pts.append((vx, vz))

            # Now mirror for port side (reverse order, negate x)
            # Full ring: starboard bottom-to-top, then port top-to-bottom
            full_ring = []
            # Port side (negative x), top to bottom
            for vx, vz in reversed(cross_pts):
                full_ring.append((-vx, vz))
            # Starboard side (positive x), bottom to top (skip keel center to avoid duplicate)
            for vx, vz in cross_pts[1:]:
                full_ring.append((vx, vz))

            for vx, vz in full_ring:
                ring.append(bm.verts.new((vx, y + bow_shift_y, vz)))

        verts_grid.append(ring)

    # Connect rings with quad faces
    ring_size = len(verts_grid[0])
    for i in range(segments):
        for j in range(ring_size - 1):
            v1, v2 = verts_grid[i][j], verts_grid[i][j + 1]
            v3, v4 = verts_grid[i + 1][j + 1], verts_grid[i + 1][j]
            bm.faces.new((v1, v2, v3, v4))

    # Close the hull ends
    if not is_sub:
        # Close deck (connect port-deck-edge to starboard-deck-edge across each segment)
        # The deck edges are the top of the freeboard on each side
        for i in range(segments):
            # Port deck edge is first point, starboard deck edge is last point
            p1, s1 = verts_grid[i][0], verts_grid[i][ring_size - 1]
            p2, s2 = verts_grid[i + 1][0], verts_grid[i + 1][ring_size - 1]
            bm.faces.new((p1, p2, s2, s1))

        # Close stern (cap the first ring) — use ring centroid, NOT centerline point
        stern_ring = verts_grid[0]
        sx = sum(v.co.x for v in stern_ring) / len(stern_ring)
        sy = sum(v.co.y for v in stern_ring) / len(stern_ring)
        sz = sum(v.co.z for v in stern_ring) / len(stern_ring)
        center_stern = bm.verts.new((sx, sy, sz))
        for j in range(ring_size - 1):
            bm.faces.new((center_stern, stern_ring[j], stern_ring[j + 1]))

        # Close bow (cap the last ring) — use ring centroid, NOT centerline point
        bow_ring = verts_grid[segments]
        bx = sum(v.co.x for v in bow_ring) / len(bow_ring)
        by = sum(v.co.y for v in bow_ring) / len(bow_ring)
        bz = sum(v.co.z for v in bow_ring) / len(bow_ring)
        center_bow = bm.verts.new((bx, by, bz))
        for j in range(ring_size - 1):
            bm.faces.new((center_bow, bow_ring[j + 1], bow_ring[j]))

    bm.normal_update()
    mesh = bpy.data.meshes.new(f"Hull_{ship_type}")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(f"Hull_{ship_type}", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


# ============================================================
#  SHARED COMPONENTS (V3 — absolute blueprint dimensions)
# ============================================================
def create_turret(y_pos, l, w, h, barrels, scale, elevated, ship_type):
    """V3 turret with ABSOLUTE heights for visual prominence.
    Real Bismarck turret: housing ~4m tall, barbette ~3m, barrel ~18m
    """
    objs = []
    # Absolute turret dimensions (meters) scaled by ship class
    t_w = w * 0.15 * scale        # turret half-width (Was 0.19 -> 30% max beam - much narrower)
    t_l = w * 0.20 * scale        # turret depth (fore-aft)
    t_h = 4.5 * scale             # housing height
    barbette_r = t_w * 0.85
    barbette_h = 3.0 * scale if not elevated else 5.5 * scale

    # Barbette (armored cylinder)
    objs.append(add_cyl(0, y_pos, barbette_h/2, barbette_r, barbette_h, 24))
    turret_z = barbette_h + t_h/2

    # Main housing (armored box)
    objs.append(add_box(0, y_pos, turret_z, t_w*2, t_l, t_h))
    # Sloped front armor plate
    objs.append(add_box(0, y_pos + t_l*0.45, turret_z + t_h*0.3, t_w*1.8, t_l*0.15, t_h*0.7))
    # Rear bustle
    objs.append(add_box(0, y_pos - t_l*0.40, turret_z + t_h*0.1, t_w*1.85, t_l*0.20, t_h*0.6))
    # Roof plate
    objs.append(add_box(0, y_pos, turret_z + t_h*0.48, t_w*1.95, t_l*0.95, t_h*0.08))

    # Rangefinders REMOVED per user request ("ridiculously big")

    # Gun barrels — RESTORED REALISTIC LENGTH (was shortened to 8.0)
    barrel_len = 18.0 * scale * (l / 251.0)   # proportional to ship length
    barrel_r = 0.22 * scale                   # 0.22m radius -> 44cm (17 inch) guns (thinner than 0.4!)
    spacing = t_w * 0.6
    gn_z = turret_z + t_h * 0.05
    for b in range(barrels):
        x_off = (b - (barrels-1)/2.0) * spacing
        # Main barrel (Y-axis oriented, 2° elevation)
        objs.append(add_cyl_y(x_off, y_pos + t_l*0.4 + barrel_len/2, gn_z, barrel_r, barrel_len, 8, elev_deg=2))
        # Blast bag (thicker section at barrel root)
        objs.append(add_cyl_y(x_off, y_pos + t_l*0.38, gn_z, barrel_r*2.2, barrel_len*0.12, 8, elev_deg=2))
    return objs

def create_aa_tub(x, y, z, beam):
    objs = []
    objs.append(add_cyl(x, y, z, beam*0.04, beam*0.02, 8))
    for s in [-1, 1]:
        objs.append(add_cyl_y(x + s*beam*0.015, y + beam*0.03, z + beam*0.01, beam*0.004, beam*0.06, 6, elev_deg=15))
    return objs

def create_casemate_gun(x, y, z, beam, facing):
    objs = []
    objs.append(add_box(x, y, z, beam*0.04, beam*0.03, beam*0.03))
    # Barrel pointing forward (Y-axis) - Shortened
    objs.append(add_cyl_y(x + facing*beam*0.02, y + beam*0.04, z, beam*0.005, beam*0.05, 6, elev_deg=10))
    return objs

def create_mast(x, y, base_z, beam, height, tripod=True):
    objs = []
    # Main pole (thicker for visibility — 3× original)
    pole_r = beam * 0.025
    objs.append(add_cyl(x, y, base_z + height/2, pole_r, height, 8))
    if tripod:
        # Tripod legs REMOVED — created visible "spikes" from all angles
        pass
    # Crosstrees REMOVED — they created visible "spikes" from top-down view
    # ct_w = beam * 0.3
    # ct_thick = max(beam*0.012, 0.3)
    # objs.append(add_box(x, y, base_z + height*0.5, ct_w, ct_thick, ct_thick))
    # objs.append(add_box(x, y, base_z + height*0.75, ct_w*0.7, ct_thick, ct_thick))
    # Top platform (small disk)
    objs.append(add_cyl(x, y, base_z + height, beam*0.03, 0.3, 8))
    return objs

def create_funnel(x, y, base_z, radius, height, beam, rake=-5):
    objs = []
    # Base housing
    objs.append(add_box(x, y, base_z, beam*0.3, beam*0.15, base_z*0.8))
    # Main stack (tapered — wider at base, narrower at top)
    objs.append(add_cone(x, y, base_z + height/2, radius*1.1, radius*0.85, height, 16))
    # Cap ring
    objs.append(add_cyl(x, y, base_z + height, radius*1.0, beam*0.02, 16))
    # Steam pipe inside
    objs.append(add_cyl(x, y, base_z + height*1.02, radius*0.5, height*0.08, 8))
    return objs


# ============================================================
#  BATTLESHIP — Bismarck-class (V3 — ABSOLUTE BLUEPRINT HEIGHTS)
#  Real: L=251m, B=36m, Draft=9.3m
#  Bridge top ~19m above deck, foremast ~30m, funnels ~17m
#  4×twin 38cm SK C/34 turrets (~7m above deck)
# ============================================================
def build_battleship(l, w, h):
    objs = []

    # ── Forecastle deck (raised bow, 2m step) ──
    # ── Forecastle deck (raised bow, 2m step) ──
    # objs.append(add_box(0, l*0.32, 1.0, w*0.90, l*0.34, 2.0)) # REMOVED: Obscures V4 hull
    # Quarterdeck (aft section, flush)
    # objs.append(add_box(0, -l*0.22, 0.3, w*0.85, l*0.26, 0.6)) # REMOVED: Obscures V4 hull

    # ── Forward turrets — NOW SPAWNED AS SEPARATE ENTITIES ──
    # objs += create_turret(l*0.42, l, w, h, 2, 1.0, False, 'battleship')
    # objs += create_turret(l*0.30, l, w, h, 2, 1.0, True, 'battleship')

    # ── Bridge / conning tower (ABSOLUTE: 19m above deck) ──
    bx, by = 0, l*0.15  # 15% forward of amidships
    # Armored conning tower core (0 to 8m)
    objs.append(add_cyl(bx, by, 4.0, w*0.12, 8.0, 12))
    # Level 1: Compass platform (8-10m)
    objs.append(add_box(bx, by, 9.0, w*0.45, l*0.045, 2.0))
    # Level 2: Admiral's bridge (10-12m)
    objs.append(add_box(bx, by, 11.0, w*0.40, l*0.04, 2.0))
    # Level 3: Navigation bridge (12-14.5m)
    objs.append(add_box(bx, by, 13.25, w*0.35, l*0.038, 2.5))
    # Level 4: Signal deck (14.5-16m)
    objs.append(add_box(bx, by, 15.25, w*0.28, l*0.035, 1.5))
    # Level 5: Spotting top (16-17.5m)
    objs.append(add_box(bx, by, 16.75, w*0.22, l*0.03, 1.5))
    # Fire control director (17.5-19m)
    objs.append(add_cyl(bx, by, 18.25, w*0.08, 1.5, 8))
    # Rangefinder bar REMOVED — created huge "spike" visible from top-down
    # objs.append(add_box(bx, by, 18.0, w*0.40, l*0.012, 0.6))

    # ── Foremast (ABSOLUTE: top at ~30m) ──
    fm_base = 19.0  # starts at bridge top
    fm_h = 12.0     # 12m mast → top at 31m
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)
    # Radar platform at top
    objs.append(add_cyl(bx, by, fm_base + fm_h*0.85, w*0.05, 1.0, 8))
    # Yard arm REMOVED — created horizontal "spike"
    # objs.append(add_box(bx, by - l*0.01, fm_base + fm_h*0.5, w*0.15, w*0.006, w*0.006))

    # ── Funnel 1 (forward, ABSOLUTE: top at ~18m) ──
    objs += create_funnel(0, l*0.03, 4.0, w*0.12, 14.0, w)

    # ── Funnel 2 (aft, ABSOLUTE: top at ~15m) ──
    objs += create_funnel(0, -l*0.07, 3.5, w*0.11, 12.0, w)

    # ── Midships boat storage area ──
    objs.append(add_box(0, -l*0.02, 1.5, w*0.50, l*0.08, 3.0))
    # Crane/davits REMOVED — spike
    # objs.append(add_box(0, -l*0.02, 3.5, w*0.08, l*0.10, 0.5))

    # ── Aft superstructure (ABSOLUTE: top at ~13m) ──
    ax, ay = 0, -l*0.20
    # Base structure (0-7m)
    objs.append(add_box(ax, ay, 3.5, w*0.25, l*0.04, 7.0))
    # Platform (7-9m)
    objs.append(add_box(ax, ay, 8.0, w*0.32, l*0.04, 2.0))
    # Upper level (9-11m)
    objs.append(add_box(ax, ay, 10.0, w*0.22, l*0.03, 2.0))
    # Aft fire control (11-13m)
    objs.append(add_cyl(ax, ay, 12.0, w*0.06, 2.0, 8))
    # Aft rangefinder bar REMOVED — spike
    # objs.append(add_box(ax, ay, 11.5, w*0.30, l*0.01, 0.6))

    # ── Mainmast (ABSOLUTE: top at ~25m) ──
    mm_base = 13.0
    mm_h = 12.0  # top at 25m
    objs += create_mast(ax, ay, mm_base, w, mm_h)

    # ── Aft turrets — NOW SPAWNED AS SEPARATE ENTITIES ──
    # objs += create_turret(-l*0.30, l, w, h, 2, 1.0, True, 'battleship')
    # objs += create_turret(-l*0.42, l, w, h, 2, 1.0, False, 'battleship')

    # ── AA batteries (RESTORED — using smooth cylinders, not spiky boxes) ──
    for s in [-1, 1]:
        for yf in [0.06, -0.02, -0.10]:
            objs += create_aa_tub(s*w*0.32, l*yf, 3.0, w)

    # ── Armor belt strakes (smooth flush panels, NOT protruding) ──
    for s in [-1, 1]:
        for i in range(5):
            yf = -0.30 + i * 0.15
            objs.append(add_box(s*w*0.47, l*yf, 2.0, w*0.015, l*0.07, 4.0))

    # ── Deck ventilators (mushroom-top cowls) ──
    vent_positions = [(0.12, 0.08), (-0.12, 0.08), (0.15, -0.12), (-0.15, -0.12),
                      (0.10, -0.25), (-0.10, -0.25)]
    for vx_f, vy_f in vent_positions:
        objs.append(add_cyl(w*vx_f, l*vy_f, 1.0, w*0.015, 1.5, 8))
        objs.append(add_cone(w*vx_f, l*vy_f, 1.9, w*0.025, w*0.015, 0.5, 8))

    # ── Bollards (pairs along deck edge) ──
    for s in [-1, 1]:
        for yf in [0.30, 0.20, 0.10, -0.05, -0.15, -0.30]:
            objs.append(add_cyl(s*w*0.40, l*yf, 0.4, w*0.008, 0.8, 6))

    # ── Anchor chains (bow) ──
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.15, l*0.42, 0.5, w*0.006, 1.0, 6))
        objs.append(add_box(s*w*0.15, l*0.44, 0.15, w*0.02, l*0.01, 0.3))

    return objs


# ============================================================
#  CRUISER — Admiral Hipper-class (V3 — ABSOLUTE HEIGHTS)
#  205m × 21.3m, bridge ~14m, funnel ~13m, mast ~22m
# ============================================================
def build_cruiser(l, w, h):
    objs = []

    # Forecastle
    # Forecastle
    # objs.append(add_box(0, l*0.35, 0.8, w*0.88, l*0.28, 1.6)) # REMOVED: Obscures V4 hull

    # Forward turrets — NOW SPAWNED AS SEPARATE ENTITIES
    # objs += create_turret(l*0.42, l, w, h, 2, 0.85, False, 'cruiser')
    # objs += create_turret(l*0.30, l, w, h, 2, 0.85, True, 'cruiser')

    # Bridge tower (Hipper: tall, angular)
    bx, by = 0, l*0.16
    objs.append(add_box(bx, by, 3.5, w*0.30, l*0.04, 7.0))
    objs.append(add_box(bx, by, 7.5, w*0.40, l*0.045, 1.5))
    objs.append(add_box(bx, by, 9.0, w*0.32, l*0.04, 1.5))
    objs.append(add_box(bx, by, 11.0, w*0.24, l*0.03, 2.0))
    objs.append(add_cyl(bx, by, 13.0, w*0.07, 1.5, 8))
    objs.append(add_box(bx, by, 12.5, w*0.30, l*0.01, 0.5))

    # Foremast (tripod)
    fm_base = 14.0
    fm_h = 8.0
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)

    # Single large funnel (Hipper's massive raked stack)
    objs += create_funnel(0, l*0.0, 3.0, w*0.12, 10.0, w, rake=-7)

    # Aircraft catapult area
    objs.append(add_box(0, -l*0.10, 1.0, w*0.40, l*0.10, 1.5))
    objs.append(add_box(0, -l*0.10, 2.5, w*0.06, l*0.12, 0.3))

    # Aft superstructure
    ax, ay = 0, -l*0.22
    objs.append(add_box(ax, ay, 2.5, w*0.22, l*0.035, 5.0))
    objs.append(add_box(ax, ay, 5.5, w*0.28, l*0.035, 1.5))
    objs.append(add_cyl(ax, ay, 7.5, w*0.06, 1.5, 8))

    # Mainmast (pole)
    mm_base = 8.5
    objs += create_mast(ax, ay, mm_base, w, 7.0, tripod=False)

    # Aft turrets — NOW SPAWNED AS SEPARATE ENTITIES
    # objs += create_turret(-l*0.32, l, w, h, 2, 0.85, True, 'cruiser')
    # objs += create_turret(-l*0.42, l, w, h, 2, 0.85, False, 'cruiser')

    # AA batteries
    for s in [-1, 1]:
        for yf in [0.05, -0.05, -0.15]:
            objs += create_aa_tub(s*w*0.38, l*yf, 2.5, w)

    # Torpedo tubes (Y-axis baked)
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*w*0.25, -l*0.05, 1.5, w*0.025, l*0.06, 8, elev_deg=0))

    # ── Armor belt strakes ──
    for s in [-1, 1]:
        for i in range(4):
            yf = -0.25 + i * 0.14
            objs.append(add_box(s*w*0.46, l*yf, 1.5, w*0.012, l*0.06, 3.0))

    # ── Deck ventilators ──
    for vx_f, vy_f in [(0.10, 0.05), (-0.10, 0.05), (0.12, -0.15), (-0.12, -0.15)]:
        objs.append(add_cyl(w*vx_f, l*vy_f, 0.8, w*0.012, 1.2, 8))
        objs.append(add_cone(w*vx_f, l*vy_f, 1.5, w*0.020, w*0.012, 0.4, 8))

    # ── Bollards ──
    for s in [-1, 1]:
        for yf in [0.25, 0.15, 0.05, -0.10, -0.20]:
            objs.append(add_cyl(s*w*0.38, l*yf, 0.3, w*0.007, 0.6, 6))

    return objs


# ============================================================
#  DESTROYER — Fletcher-class (V3 — ABSOLUTE HEIGHTS)
#  114.8m × 12m, bridge ~10m, funnels ~8m, mast ~16m
# ============================================================
def build_destroyer(l, w, h):
    objs = []

    # Flush-deck forecastle
    # Flush-deck forecastle
    # objs.append(add_box(0, l*0.38, 0.5, w*0.85, l*0.22, 1.0)) # REMOVED: Obscures V4 hull

    # Forward turrets — NOW SPAWNED AS SEPARATE ENTITIES
    # objs += create_turret(l*0.42, l, w, h, 1, 0.55, False, 'destroyer')
    # objs += create_turret(l*0.32, l, w, h, 1, 0.55, True, 'destroyer')

    # Bridge (Fletcher: angular, compact)
    bx, by = 0, l*0.20
    objs.append(add_box(bx, by, 2.5, w*0.28, l*0.04, 5.0))
    objs.append(add_box(bx, by, 5.5, w*0.35, l*0.045, 1.5))
    objs.append(add_box(bx, by, 7.0, w*0.25, l*0.035, 1.5))
    objs.append(add_cyl(bx, by, 8.5, w*0.06, 1.5, 8))

    # Foremast (tall tripod)
    fm_base = 9.5
    fm_h = 7.0
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)

    # Funnel 1 (fwd)
    objs += create_funnel(0, l*0.06, 2.0, w*0.08, 7.0, w, rake=-6)

    # Funnel 2 (aft)
    objs += create_funnel(0, -l*0.04, 1.8, w*0.07, 6.0, w, rake=-6)

    # Torpedo tubes (2× quintuple, Y-axis baked)
    for yf in [0.0, -0.10]:
        objs.append(add_cyl_y(0, l*yf, 1.5, w*0.04, l*0.06, 8, elev_deg=0))
        for s in [-1, 1]:
            objs.append(add_cyl_y(s*w*0.08, l*yf, 1.5, w*0.015, l*0.07, 6, elev_deg=0))

    # Aft deckhouse
    objs.append(add_box(0, -l*0.18, 2.0, w*0.22, l*0.04, 4.0))

    # Aft turrets — NOW SPAWNED AS SEPARATE ENTITIES
    # objs += create_turret(-l*0.24, l, w, h, 1, 0.55, True, 'destroyer')
    # objs += create_turret(-l*0.32, l, w, h, 1, 0.55, False, 'destroyer')
    # objs += create_turret(-l*0.42, l, w, h, 1, 0.55, False, 'destroyer')

    # Mainmast (pole)
    objs += create_mast(0, -l*0.18, 6.0, w, 5.0, tripod=False)

    # AA guns
    for s in [-1, 1]:
        for yf in [0.08, -0.02, -0.14]:
            objs += create_aa_tub(s*w*0.35, l*yf, 2.0, w)

    # Depth charge racks (small boxes instead of rotated cylinders)
    for i in range(3):
        objs.append(add_box(0, -l*0.44 + i*w*0.05, 0.5, w*0.05, w*0.04, w*0.04))

    # ── Splinter shields (thin panels along deck edges) ──
    for s in [-1, 1]:
        for yf in [0.15, 0.05, -0.05, -0.15, -0.25]:
            objs.append(add_box(s*w*0.42, l*yf, 0.8, w*0.008, l*0.04, 1.2))

    # ── Deck ventilators ──
    for vx_f, vy_f in [(0.08, 0.10), (-0.08, 0.10), (0.10, -0.08), (-0.10, -0.08)]:
        objs.append(add_cyl(w*vx_f, l*vy_f, 0.6, w*0.010, 0.8, 6))
        objs.append(add_cone(w*vx_f, l*vy_f, 1.1, w*0.016, w*0.010, 0.3, 6))

    # ── Life raft racks (pairs amidships) ──
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.30, l*0.02, 1.0, w*0.06, l*0.02, 0.5))
        objs.append(add_box(s*w*0.30, -l*0.06, 1.0, w*0.06, l*0.02, 0.5))

    # ── Bollards ──
    for s in [-1, 1]:
        for yf in [0.30, 0.15, 0.0, -0.15, -0.30]:
            objs.append(add_cyl(s*w*0.38, l*yf, 0.2, w*0.006, 0.5, 6))

    return objs


# ============================================================
#  TORPEDO BOAT — S-100 Schnellboot (V2)
#  35m × 5.1m, 2×533mm bow torpedoes
# ============================================================
def build_torpedo_boat(l, w, h):
    objs = []

    # Low bridge (wheelhouse) — absolute: 1.5m above deck
    objs.append(add_box(0, l*0.12, 0.75, w*0.40, l*0.06, 1.5))
    objs.append(add_box(0, l*0.12, 1.6, w*0.30, l*0.04, 0.4))
    # Windscreen
    objs.append(add_box(0, l*0.12 + l*0.04, 1.8, w*0.28, l*0.003, 0.3))

    # Mast (short) — absolute: 2.5m
    objs.append(add_cyl(0, l*0.12, 2.5, w*0.01, 2.0, 6))

    # Funnel (small) — absolute: 1.2m
    objs.append(add_cyl(0, -l*0.02, 1.0, w*0.06, 1.2, 8))

    # Forward torpedo tubes (Y-axis baked)
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*w*0.15, l*0.30, 0.2, w*0.05, l*0.15, 8, elev_deg=2))

    # Bow gun — 0.5m above deck
    objs.append(add_cyl(0, l*0.38, 0.4, w*0.04, 0.3, 8))
    objs.append(add_cyl_y(0, l*0.40, 0.7, w*0.008, l*0.04, 6, elev_deg=10))

    # Stern gun
    objs.append(add_cyl(0, -l*0.30, 0.3, w*0.05, 0.2, 8))
    objs.append(add_cyl_y(0, -l*0.28, 0.5, w*0.01, l*0.04, 6, elev_deg=15))

    # Depth charges (small boxes)
    for i in range(3):
        objs.append(add_box(0, -l*0.40 + i*w*0.08, 0.1, w*0.05, w*0.04, w*0.04))

    # ── Fuel drums (stowed on deck) ──
    objs.append(add_cyl(w*0.20, -l*0.10, 0.2, w*0.07, 0.5, 8))
    objs.append(add_cyl(-w*0.20, -l*0.10, 0.2, w*0.07, 0.5, 8))

    # ── Cleats/bollards ──
    for s in [-1, 1]:
        for yf in [0.20, 0.0, -0.20]:
            objs.append(add_cyl(s*w*0.35, l*yf, 0.1, w*0.005, 0.3, 6))

    # ── Engine vents ──
    objs.append(add_cyl(w*0.10, -l*0.05, 0.3, w*0.03, 0.4, 6))
    objs.append(add_cyl(-w*0.10, -l*0.05, 0.3, w*0.03, 0.4, 6))

    return objs


# ============================================================
#  SUBMARINE — Type VIIC U-boat (V2)
#  67.1m × 6.2m, 4 bow + 1 stern torpedo tubes
# ============================================================
def build_submarine(l, w, h):
    objs = []

    # Conning tower (Wintergarten) — absolute: 4m above hull
    sail_w = w * 0.40
    sail_l = l * 0.06
    sail_h = 4.0
    objs.append(add_box(0, l*0.06, sail_h/2, sail_w, sail_l, sail_h))
    # Bridge fairing
    objs.append(add_box(0, l*0.06, sail_h + 0.2, sail_w*0.85, sail_l*0.8, 0.4))
    # Wind deflector
    objs.append(add_box(0, l*0.06 + sail_l*0.5, sail_h*0.7, sail_w*0.5, sail_l*0.15, sail_h*0.6))
    # Base fairing
    objs.append(add_box(0, l*0.06, 0.2, sail_w*1.3, sail_l*1.4, 0.3))

    # Periscopes — absolute: 7m above hull
    objs.append(add_cyl(0, l*0.07, sail_h + 1.5, w*0.012, 3.0, 6))
    objs.append(add_cyl(w*0.04, l*0.05, sail_h + 1.0, w*0.008, 2.0, 6))

    # AA platform (Wintergarten)
    objs.append(add_box(0, l*0.03, sail_h*0.5, sail_w*1.3, sail_l*0.6, 0.15))
    objs.append(add_cyl_y(0, l*0.02, sail_h*0.55, w*0.02, 0.5, 6, elev_deg=20))

    # Deck gun (8.8cm)
    objs.append(add_cyl(0, l*0.18, 0.3, w*0.05, 0.3, 8))
    objs.append(add_cyl_y(0, l*0.20, 0.6, w*0.012, l*0.05, 8, elev_deg=8))

    # Bow torpedo tubes (4, Y-axis baked)
    for xo in [-0.10, -0.03, 0.03, 0.10]:
        objs.append(add_cyl_y(w*xo, l*0.48, 0, w*0.03, w*0.06, 8, elev_deg=0))

    # Stern torpedo tube
    objs.append(add_cyl_y(0, -l*0.48, 0, w*0.03, w*0.06, 8, elev_deg=0))

    # Forward diving planes
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.55, l*0.22, 0, w*0.40, l*0.025, 0.2))

    # Aft diving planes + rudder
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.48, -l*0.44, 0, w*0.35, l*0.02, 0.18))
    objs.append(add_box(0, -l*0.48, 0, 0.15, l*0.025, 1.5))

    # Propeller shafts (Y-axis baked)
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*w*0.12, -l*0.47, -0.1, w*0.04, l*0.05, 8, elev_deg=0))

    # ── Limber holes / free-flooding slots (hull side detail) ──
    for s in [-1, 1]:
        for yf in [0.15, 0.00, -0.15, -0.30]:
            objs.append(add_box(s*w*0.48, l*yf, 0.0, w*0.02, l*0.03, 0.15))

    # ── Deck grating (wooden deck strips on sub deck) ──
    for i in range(6):
        yf = -0.20 + i * 0.08
        objs.append(add_box(0, l*yf, 0.05, w*0.30, l*0.005, 0.05))

    # ── Tow cleat (bow and stern) ──
    objs.append(add_cyl(0, l*0.46, 0.2, w*0.02, 0.3, 6))
    objs.append(add_cyl(0, -l*0.46, 0.2, w*0.02, 0.3, 6))

    return objs


# ============================================================
#  CARRIER — Essex-class (V7 Mid-Poly)
#  265.8m, WL beam 28.3m, flight deck beam ~45m
#  Detailed flight deck with clear runway for aircraft operations
# ============================================================
def build_carrier(l, w, h):
    objs = []
    deck_w = w * 1.35  # Flight deck wider than hull waterline beam (~45m vs 38m)
    fd_h = 1.5  # Flight deck thickness (absolute)

    # ── FLIGHT DECK — REALISTIC SHAPED PLATFORM ──────────────
    # Essex-class flight deck shape: tapered bow, angled deck, wider stern
    # Built as an extruded polygon instead of a simple box
    dw = deck_w * 0.95  # Half-width of deck at widest point
    dl = l * 0.46       # Half-length of deck

    # Deck outline vertices (top-down, Y=forward, X=starboard positive)
    # Going clockwise from bow tip
    deck_verts_2d = [
        # BOW — tapered to a point
        (0,              dl),             # Bow tip (centerline)
        (dw * 0.35,      dl * 0.88),      # Bow starboard shoulder
        # STARBOARD EDGE — straight with island cutout area
        (dw * 0.85,      dl * 0.65),      # Forward starboard
        (dw,             dl * 0.30),      # Widening to full beam
        (dw,            -dl * 0.60),      # Main starboard edge
        (dw * 0.95,     -dl * 0.85),      # Stern starboard taper
        (dw * 0.85,     -dl),             # Stern starboard corner
        # STERN — wide, slightly rounded
        (-dw * 0.90,    -dl),             # Stern port corner (wider for angled deck)
        (-dw * 0.95,    -dl * 0.85),      # Port stern
        # PORT EDGE — wider overhang for angled landing area
        (-dw * 1.05,    -dl * 0.50),      # Angled deck overhang (port, aft)
        (-dw * 1.05,    -dl * 0.15),      # Angled deck overhang (port, mid)
        (-dw * 0.95,     dl * 0.20),      # Port forward
        (-dw * 0.70,     dl * 0.55),      # Port bow taper
        (-dw * 0.35,     dl * 0.88),      # Bow port shoulder
    ]

    # Create flight deck as extruded polygon
    verts = []
    faces = []
    n = len(deck_verts_2d)

    # Top face vertices
    for (x, y) in deck_verts_2d:
        verts.append((x, y, fd_h))
    # Bottom face vertices
    for (x, y) in deck_verts_2d:
        verts.append((x, y, -0.5))

    # Top face
    faces.append(list(range(n)))
    # Bottom face (reversed winding)
    faces.append(list(range(2*n-1, n-1, -1)))
    # Side faces
    for i in range(n):
        j = (i + 1) % n
        faces.append([i, j, j + n, i + n])

    mesh = bpy.data.meshes.new("FlightDeck")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    deck_obj = bpy.data.objects.new("FlightDeck", mesh)
    bpy.context.collection.objects.link(deck_obj)
    objs.append(deck_obj)


    # ── ISLAND SUPERSTRUCTURE (Starboard) ─────────────────────
    ix = deck_w * 0.42  # Island X position (starboard side)
    iy = -l * 0.02      # Slightly aft of center

    # Island base — operations level (0-5m above flight deck)
    island_base = fd_h
    objs.append(add_box(ix, iy, island_base + 2.5, deck_w * 0.11, l * 0.065, 5.0))

    # Navigation bridge — windows level (5-8m)
    objs.append(add_box(ix - deck_w*0.01, iy + l*0.005, island_base + 6.5, 
                        deck_w * 0.09, l * 0.05, 3.0))
    # Bridge wings (port/starboard extensions)
    for bw_s in [-1, 1]:
        objs.append(add_box(ix + bw_s * deck_w * 0.08, iy + l*0.005, island_base + 7.0,
                           deck_w * 0.025, l * 0.02, 1.0))

    # Flag bridge (8-10m)
    objs.append(add_box(ix, iy - l*0.005, island_base + 9.0, deck_w * 0.07, l * 0.04, 2.0))

    # Primary director / fire control (10-12m)
    objs.append(add_box(ix, iy, island_base + 11.0, deck_w * 0.05, l * 0.03, 2.0))

    # ── ISLAND FUNNEL — Raked outboard ──────────────────────
    funnel_x = ix + deck_w * 0.04
    funnel_y = iy - l * 0.035
    funnel_base = island_base + 6.0
    # Main funnel (raked slightly outward for smoke clearance)
    objs.append(add_cyl(funnel_x, funnel_y, funnel_base + 4.5, deck_w * 0.04, 9.0, 12))
    # Funnel cap
    objs.append(add_cone(funnel_x, funnel_y, funnel_base + 9.5, deck_w * 0.045, deck_w * 0.035, 2.0, 10))

    # ── ISLAND MAST + RADAR ──────────────────────────────────
    mast_base = island_base + 12.0
    # Tripod mast
    objs.append(add_cyl(ix, iy, mast_base + 5.0, deck_w * 0.008, 10.0, 6))
    # Mast cross-trees
    objs.append(add_box(ix, iy, mast_base + 8.0, deck_w * 0.04, l * 0.003, 0.3))
    # SK-2 radar dish (large disk)
    objs.append(add_cyl(ix, iy, mast_base + 9.5, deck_w * 0.035, 0.8, 12))
    # YE homing beacon
    objs.append(add_cyl(ix, iy, mast_base + 10.5, deck_w * 0.01, 1.5, 6))
    # Yardarms
    for ya_s in [-1, 1]:
        objs.append(add_box(ix + ya_s * deck_w * 0.05, iy, mast_base + 7.0,
                           deck_w * 0.002, l * 0.001, 0.2))

    # Secondary mast (aft of island)
    objs.append(add_cyl(ix - deck_w*0.02, iy - l*0.04, mast_base + 3.0, deck_w * 0.006, 6.0, 6))
    # SC radar on aft mast
    objs.append(add_box(ix - deck_w*0.02, iy - l*0.04, mast_base + 6.5, deck_w * 0.025, deck_w * 0.015, 0.5))

    # ── AA GUN GALLERIES (Bofors 40mm quad mounts) ──────────
    # Sponson-mounted BELOW deck edge — no Z-fighting with flight deck
    aa_positions = [
        # (y_fraction, side) — port=-1, starboard=+1
        (0.38, -1), (0.38, 1),
        (0.28, -1), (0.28, 1),
        (0.18, -1),
        (0.08, -1), (0.08, 1),
        (-0.02, -1),
        (-0.12, -1), (-0.12, 1),
        (-0.22, -1), (-0.22, 1),
        (-0.32, -1), (-0.32, 1),
        (-0.40, -1), (-0.40, 1),
    ]

    for y_frac, side in aa_positions:
        gun_x = side * deck_w * 0.50   # At sponson edge (outside deck)
        gun_y = l * y_frac
        gun_z = -2.0  # Below deck level (on sponsons — no overlap)

        # Gun sponson platform
        objs.append(add_box(gun_x, gun_y, gun_z, deck_w * 0.05, l * 0.015, 0.8))
        # Bofors quad mount tub
        objs.append(add_cyl(gun_x, gun_y, gun_z + 1.0, deck_w * 0.028, 1.5, 8))

    # ── WHITE RUNWAY MARKINGS (returned separately for white material) ──
    # Raised ridges ABOVE deck — must stay WITHIN the single deck box
    # Deck box spans: Y from -deck_len/2 to +deck_len/2 = -l*0.46 to l*0.46
    markings = []
    mk_z = fd_h + 2.5  # Well above deck surface
    mk_h = 0.8         # Ridge height

    # CENTERLINE — main runway stripe (stays within deck bounds)
    markings.append(add_box(0, 0, mk_z, deck_w * 0.015, l * 0.35, mk_h))

    # Landing area boundary lines (port and starboard)
    for offset in [-0.15, 0.15]:
        markings.append(add_box(deck_w * offset, -l * 0.06, mk_z,
                               deck_w * 0.010, l * 0.18, mk_h))

    # Arresting wire markers (4 cross-deck lines at stern)
    for i in range(4):
        wire_y = -l * (0.15 + i * 0.035)
        markings.append(add_box(0, wire_y, mk_z, deck_w * 0.30, l * 0.003, mk_h))

    return objs, markings


# ============================================================
#  BOMBER — TBF Avenger (V7 Mid-Poly)
#  12.2m × 16.5m wingspan × 5.0m height
#  Target: ~3,000–5,000 vertices for mid-poly fidelity
# ============================================================
def create_aircraft(aircraft_type):
    objs = []
    # Real-world dimensions (meters) — at Scale 1.0 these match game units
    # TBF Avenger: 12.2m long, 16.5m wingspan, 5.0m tall
    if aircraft_type == 'bomber':
        l, w, h = 12.2, 16.5, 5.0
    else:
        l, w, h = 9, 11, 2.5

    fuse_r = w * 0.075   # fuselage radius ~1.24m
    fuse_z = h * 0.40    # fuselage center height

    # ── FUSELAGE — multi-section for proper taper ──────────
    # Forward fuselage (cockpit area → engine firewall)
    objs.append(add_cyl_y(0, l*0.18, fuse_z, fuse_r*1.02, l*0.16, 48))
    # Main fuselage (widest section)
    objs.append(add_cyl_y(0, l*0.02, fuse_z, fuse_r, l*0.28, 48))
    # Mid-aft fuselage (begins taper)
    objs.append(add_cyl_y(0, -l*0.18, fuse_z*1.02, fuse_r*0.88, l*0.20, 48))
    # Aft fuselage (narrow taper toward tail)
    objs.append(add_cyl_y(0, -l*0.34, fuse_z*1.05, fuse_r*0.65, l*0.16, 36))
    # Tail boom (thinnest section)
    objs.append(add_cyl_y(0, -l*0.46, fuse_z*1.08, fuse_r*0.42, l*0.12, 24))
    # Dorsal spine (fairing from canopy to tail)
    objs.append(add_box(0, -l*0.20, fuse_z + fuse_r*0.75, fuse_r*0.35, l*0.35, fuse_r*0.40))

    # ── ENGINE COWLING — radial engine detail ──────────────
    cowl_y = l * 0.30
    cowl_r = fuse_r * 1.12
    # Main cowl ring
    objs.append(add_cyl_y(0, cowl_y, fuse_z, cowl_r, l*0.08, 48))
    # Cowl lip (slightly wider ring at front)
    objs.append(add_cyl_y(0, cowl_y + l*0.045, fuse_z, cowl_r*1.06, l*0.015, 48))
    # Cylinder head bumps (9-cylinder radial — small bumps around cowl)
    import math as _math
    for i in range(9):
        angle = i * (2 * _math.pi / 9)
        bx = _math.cos(angle) * cowl_r * 0.85
        bz = fuse_z + _math.sin(angle) * cowl_r * 0.85
        objs.append(add_cyl_y(bx, cowl_y - l*0.01, bz, fuse_r*0.08, l*0.04, 8))

    # Exhaust collector ring (both sides)
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*cowl_r*0.7, cowl_y - l*0.02, fuse_z - fuse_r*0.3,
                              fuse_r*0.05, l*0.06, 8))
        # Individual exhaust stacks (3 per side)
        for j in range(3):
            objs.append(add_cyl_y(s*cowl_r*(0.55 + j*0.15), cowl_y - l*0.04, 
                                  fuse_z - fuse_r*(0.2 + j*0.12),
                                  fuse_r*0.03, l*0.03, 6))

    # ── PROPELLER — 3-blade Hamilton Standard ─────────────
    prop_y = l * 0.385
    # Spinner (pointed cone)
    objs.append(add_cone(0, prop_y + l*0.02, fuse_z, fuse_r*0.25, fuse_r*0.05, l*0.06, 16))
    # Prop hub
    objs.append(add_cyl_y(0, prop_y, fuse_z, fuse_r*0.18, l*0.025, 16))
    # 3 blades — tapered boxes at 120° apart
    blade_len = w * 0.28   # ~4.6m blade (prop diameter ~3m radius)
    blade_w = l * 0.025
    blade_t = h * 0.012
    for i in range(3):
        angle = i * (2 * _math.pi / 3)
        bx = _math.cos(angle) * blade_len * 0.5
        bz = fuse_z + _math.sin(angle) * blade_len * 0.5
        # Each blade as two tapered sections for twist
        objs.append(add_box(bx*0.5, prop_y + l*0.01, fuse_z + (bz - fuse_z)*0.5,
                           blade_len*0.28, blade_w, blade_t*1.4))
        objs.append(add_box(bx, prop_y + l*0.005, bz,
                           blade_len*0.24, blade_w*0.75, blade_t))

    # ── WINGS — tapered with control surfaces ─────────────
    wing_z = h * 0.34
    wing_thick = h * 0.035   # airfoil thickness
    # Center section (constant chord, thicker)
    center_span = w * 0.15
    center_chord = l * 0.22
    objs.append(add_box(0, l*0.08, wing_z, center_span, center_chord, wing_thick*1.3))
    # Wing root fairings
    for s in [-1, 1]:
        objs.append(add_box(s*center_span*0.95, l*0.08, wing_z - wing_thick*0.3,
                           center_span*0.12, center_chord*0.8, wing_thick*0.8))

    # Outer wing panels (tapered — 3 sections per side for smooth taper)
    for s in [-1, 1]:
        # Inner panel
        span1 = w * 0.12
        objs.append(add_box(s*(center_span + span1*0.5), l*0.07, wing_z,
                           span1, center_chord*0.92, wing_thick*1.1))
        # Mid panel
        span2 = w * 0.10
        objs.append(add_box(s*(center_span + span1 + span2*0.5), l*0.06, wing_z,
                           span2, center_chord*0.80, wing_thick*0.90))
        # Outer panel (tapers)
        span3 = w * 0.10
        objs.append(add_box(s*(center_span + span1 + span2 + span3*0.5), l*0.05, wing_z,
                           span3, center_chord*0.60, wing_thick*0.65))
        # Wingtip (rounded cap)
        objs.append(add_cyl(s*(center_span + span1 + span2 + span3), l*0.05, wing_z,
                           center_chord*0.25, wing_thick*0.6, 12))
        # Aileron (trailing edge of outer panel)
        objs.append(add_box(s*(center_span + span1 + span2*0.5), l*0.07 - center_chord*0.42, wing_z - wing_thick*0.15,
                           span2 + span3*0.5, center_chord*0.15, wing_thick*0.3))
        # Flap (trailing edge of inner panel)
        objs.append(add_box(s*(center_span + span1*0.5), l*0.07 - center_chord*0.42, wing_z - wing_thick*0.1,
                           span1, center_chord*0.18, wing_thick*0.35))
        # Wing fold line (visible hinge bump)
        objs.append(add_box(s*(center_span + span1 - span1*0.05), l*0.07, wing_z + wing_thick*0.5,
                           span1*0.05, center_chord*0.65, wing_thick*0.2))
        # Landing gear housing bump (under inner wing)
        objs.append(add_box(s*(center_span + span1*0.35), l*0.12, wing_z - wing_thick*0.6,
                           span1*0.30, center_chord*0.30, wing_thick*0.8))

    # ── COCKPIT CANOPY — greenhouse style ─────────────────
    # Windscreen (angled front)
    objs.append(add_box(0, l*0.22, fuse_z + fuse_r*0.75, fuse_r*0.65, l*0.03, fuse_r*0.55))
    # Main canopy sections (pilot, gunner, radioman)
    for i, (cy, cr) in enumerate([
        (l*0.15, fuse_r*0.75),   # pilot section
        (l*0.08, fuse_r*0.72),   # mid section
        (l*0.01, fuse_r*0.68),   # gunner section
        (-l*0.05, fuse_r*0.55),  # rear taper
    ]):
        objs.append(add_cyl_y(0, cy, fuse_z + fuse_r*0.55, cr*0.78, l*0.065, 16))
    # Canopy frame rails (visible framing)
    for s in [-1, 1]:
        objs.append(add_box(s*fuse_r*0.50, l*0.08, fuse_z + fuse_r*0.95,
                           fuse_r*0.04, l*0.25, fuse_r*0.04))
    # Turret ring (dorsal gunner position)
    objs.append(add_cyl(0, -l*0.04, fuse_z + fuse_r*0.90, fuse_r*0.45, fuse_r*0.15, 24))
    # MG barrel (rear-facing)
    objs.append(add_cyl_y(0, -l*0.08, fuse_z + fuse_r*1.05, fuse_r*0.03, l*0.08, 8))

    # ── TAIL EMPENNAGE ────────────────────────────────────
    tail_y = -l * 0.46
    tail_z = fuse_z * 1.10

    # Horizontal stabilizer (tapered)
    hstab_span = w * 0.18
    hstab_chord = l * 0.12
    hstab_t = h * 0.015
    objs.append(add_box(0, tail_y, tail_z, hstab_span, hstab_chord, hstab_t))
    # Stabilizer taper tips
    for s in [-1, 1]:
        objs.append(add_box(s*hstab_span*0.85, tail_y + hstab_chord*0.05, tail_z,
                           hstab_span*0.20, hstab_chord*0.65, hstab_t*0.7))
    # Elevators (hinged trailing edge)
    objs.append(add_box(0, tail_y - hstab_chord*0.42, tail_z - hstab_t*0.2,
                       hstab_span*0.90, hstab_chord*0.22, hstab_t*0.7))

    # Vertical stabilizer (tall, tapered)
    vstab_h = h * 0.38
    vstab_chord = l * 0.16
    vstab_t = w * 0.015
    objs.append(add_box(0, tail_y - l*0.02, tail_z + vstab_h*0.5, vstab_t, vstab_chord, vstab_h))
    # Vertical stab taper (narrower at top)
    objs.append(add_box(0, tail_y, tail_z + vstab_h*0.85, vstab_t*0.8, vstab_chord*0.55, vstab_h*0.25))
    # Rudder (hinged trailing portion)
    objs.append(add_box(0, tail_y - vstab_chord*0.40, tail_z + vstab_h*0.45,
                       vstab_t*0.6, vstab_chord*0.20, vstab_h*0.85))
    # Dorsal fin fillet
    objs.append(add_box(0, tail_y + vstab_chord*0.15, tail_z - vstab_h*0.05,
                       vstab_t*1.5, vstab_chord*0.30, vstab_h*0.20))
    # Tailhook (for carrier landing)
    objs.append(add_cyl_y(0, tail_y - l*0.03, tail_z - h*0.10, fuse_r*0.03, l*0.10, 6))

    # ── LANDING GEAR (retracted — doors visible) ──────────
    # Main gear doors (under wings, closed)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, l*0.12, wing_z - wing_thick*1.2,
                           w*0.04, l*0.10, wing_thick*0.15))
    # Tail wheel fairing
    objs.append(add_box(0, -l*0.42, fuse_z*0.60, fuse_r*0.15, l*0.04, fuse_r*0.20))

    # ── TORPEDO / BOMB (slung under fuselage) ─────────────
    torp_r = fuse_r * 0.28
    torp_len = l * 0.42
    # Main torpedo body
    objs.append(add_cyl_y(0, l*0.02, h*0.13, torp_r, torp_len, 16))
    # Torpedo nose (rounded)
    objs.append(add_cone(0, l*0.02 + torp_len*0.52, h*0.13, torp_r, torp_r*0.15, torp_len*0.08, 12))
    # Torpedo tail fins
    for s in [-1, 1]:
        objs.append(add_box(s*torp_r*1.8, l*0.02 - torp_len*0.45, h*0.13,
                           torp_r*1.2, torp_len*0.06, torp_r*0.25))
        objs.append(add_box(0, l*0.02 - torp_len*0.45, h*0.13 + s*torp_r*1.5,
                           torp_r*0.25, torp_len*0.06, torp_r*1.0))
    # Bomb rack / pylon
    objs.append(add_box(0, l*0.02, h*0.22, fuse_r*0.08, torp_len*0.20, h*0.06))

    # ── WING-MOUNTED GUN FAIRINGS ─────────────────────────
    for s in [-1, 1]:
        # .50 cal gun blisters (2 per wing, in outer panel)
        gun_span = center_span + w*0.12 + w*0.06
        objs.append(add_cyl_y(s*gun_span, l*0.12, wing_z + wing_thick*0.3,
                             fuse_r*0.025, l*0.08, 8))
        objs.append(add_cyl_y(s*(gun_span + w*0.03), l*0.12, wing_z + wing_thick*0.3,
                             fuse_r*0.025, l*0.08, 8))

    # ── ANTENNA WIRE MAST ─────────────────────────────────
    objs.append(add_cyl(0, l*0.00, fuse_z + fuse_r*1.30, fuse_r*0.015, fuse_r*0.50, 6))

    # ── JOIN & FINALIZE ───────────────────────────────────
    aircraft = join_objects(objs, f"aircraft_{aircraft_type}")
    mat = create_material("Aircraft_Mat", (0.35, 0.40, 0.35, 1.0), metallic=0.3, roughness=0.7)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
    finalize_model(aircraft)
    return aircraft


# ============================================================
#  TORPEDO BOMBER — Douglas TBD Devastator style (Mid-Poly)
#  10.2m × 15.2m wingspan × 4.6m height
#  Sleeker, low-wing with prominent torpedo
# ============================================================
def create_torpedo_bomber():
    import math as _math
    objs = []
    l, w, h = 10.2, 15.2, 4.6  # Real-world meters

    fuse_r = w * 0.065   # fuselage radius — slightly slimmer
    fuse_z = h * 0.38    # fuselage center height

    # ── FUSELAGE — smooth tapered cylinder sections ──────
    objs.append(add_cyl_y(0, l*0.20, fuse_z, fuse_r*0.95, l*0.14, 48))  # nose
    objs.append(add_cyl_y(0, l*0.04, fuse_z, fuse_r, l*0.26, 48))       # main
    objs.append(add_cyl_y(0, -l*0.16, fuse_z*1.02, fuse_r*0.85, l*0.18, 48))  # mid-aft
    objs.append(add_cyl_y(0, -l*0.32, fuse_z*1.04, fuse_r*0.60, l*0.15, 36))  # aft
    objs.append(add_cyl_y(0, -l*0.44, fuse_z*1.06, fuse_r*0.38, l*0.10, 24))  # tail boom

    # ── ENGINE COWLING — radial ──────────────────────────
    cowl_y = l * 0.32
    cowl_r = fuse_r * 1.10
    objs.append(add_cyl_y(0, cowl_y, fuse_z, cowl_r, l*0.07, 48))
    objs.append(add_cyl_y(0, cowl_y + l*0.04, fuse_z, cowl_r*1.05, l*0.012, 48))
    for i in range(7):
        angle = i * (2 * _math.pi / 7)
        bx = _math.cos(angle) * cowl_r * 0.80
        bz = fuse_z + _math.sin(angle) * cowl_r * 0.80
        objs.append(add_cyl_y(bx, cowl_y, bz, fuse_r*0.07, l*0.035, 8))

    # ── PROPELLER — 3-blade ─────────────────────────────
    prop_y = l * 0.38
    objs.append(add_cone(0, prop_y + l*0.015, fuse_z, fuse_r*0.22, fuse_r*0.04, l*0.05, 16))
    objs.append(add_cyl_y(0, prop_y, fuse_z, fuse_r*0.16, l*0.02, 16))
    blade_len = w * 0.25
    blade_w = l * 0.020
    blade_t = h * 0.010
    for i in range(3):
        angle = i * (2 * _math.pi / 3)
        bx = _math.cos(angle) * blade_len * 0.5
        bz = fuse_z + _math.sin(angle) * blade_len * 0.5
        objs.append(add_box(bx*0.5, prop_y, fuse_z + (bz - fuse_z)*0.5,
                           blade_len*0.26, blade_w, blade_t*1.3))
        objs.append(add_box(bx, prop_y, bz,
                           blade_len*0.22, blade_w*0.7, blade_t))

    # ── LOW WINGS — tapered panels ──────────────────────
    wing_z = h * 0.28  # Lower wing mount
    wing_thick = h * 0.030
    center_span = w * 0.14
    center_chord = l * 0.20

    objs.append(add_box(0, l*0.06, wing_z, center_span, center_chord, wing_thick*1.2))

    for s in [-1, 1]:
        span1 = w * 0.13
        objs.append(add_box(s*(center_span + span1*0.5), l*0.055, wing_z,
                           span1, center_chord*0.90, wing_thick*1.0))
        span2 = w * 0.11
        objs.append(add_box(s*(center_span + span1 + span2*0.5), l*0.05, wing_z,
                           span2, center_chord*0.75, wing_thick*0.80))
        span3 = w * 0.09
        objs.append(add_box(s*(center_span + span1 + span2 + span3*0.5), l*0.045, wing_z,
                           span3, center_chord*0.55, wing_thick*0.55))
        objs.append(add_cyl(s*(center_span + span1 + span2 + span3), l*0.045, wing_z,
                           center_chord*0.20, wing_thick*0.5, 12))

    # ── COCKPIT CANOPY — open style ─────────────────────
    objs.append(add_box(0, l*0.20, fuse_z + fuse_r*0.70, fuse_r*0.60, l*0.025, fuse_r*0.50))
    for cy, cr in [(l*0.14, fuse_r*0.70), (l*0.08, fuse_r*0.68), (l*0.02, fuse_r*0.60)]:
        objs.append(add_cyl_y(0, cy, fuse_z + fuse_r*0.50, cr*0.75, l*0.055, 16))
    objs.append(add_cyl(0, -l*0.02, fuse_z + fuse_r*0.85, fuse_r*0.40, fuse_r*0.12, 24))

    # ── TAIL EMPENNAGE ──────────────────────────────────
    tail_y = -l * 0.44
    tail_z = fuse_z * 1.08
    hstab_span = w * 0.16
    hstab_chord = l * 0.10
    hstab_t = h * 0.012
    objs.append(add_box(0, tail_y, tail_z, hstab_span, hstab_chord, hstab_t))
    for s in [-1, 1]:
        objs.append(add_box(s*hstab_span*0.82, tail_y + hstab_chord*0.04, tail_z,
                           hstab_span*0.18, hstab_chord*0.60, hstab_t*0.7))
    vstab_h = h * 0.35
    vstab_chord = l * 0.14
    vstab_t = w * 0.012
    objs.append(add_box(0, tail_y - l*0.015, tail_z + vstab_h*0.5, vstab_t, vstab_chord, vstab_h))
    objs.append(add_box(0, tail_y, tail_z + vstab_h*0.82, vstab_t*0.8, vstab_chord*0.50, vstab_h*0.22))

    # ── TORPEDO — prominent, slung under fuselage ───────
    torp_r = fuse_r * 0.35
    torp_len = l * 0.50   # Longer torpedo
    objs.append(add_cyl_y(0, l*0.00, h*0.10, torp_r, torp_len, 16))
    objs.append(add_cone(0, torp_len*0.52, h*0.10, torp_r, torp_r*0.10, torp_len*0.10, 12))
    # Torpedo tail fins (cruciform)
    for s in [-1, 1]:
        objs.append(add_box(s*torp_r*2.0, -torp_len*0.45, h*0.10,
                           torp_r*1.3, torp_len*0.05, torp_r*0.20))
        objs.append(add_box(0, -torp_len*0.45, h*0.10 + s*torp_r*1.8,
                           torp_r*0.20, torp_len*0.05, torp_r*1.1))
    # Bomb rack
    objs.append(add_box(0, l*0.00, h*0.18, fuse_r*0.06, torp_len*0.18, h*0.05))

    # ── LANDING GEAR DOORS ──────────────────────────────
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.07, l*0.10, wing_z - wing_thick*1.0,
                           w*0.035, l*0.08, wing_thick*0.12))
    objs.append(add_box(0, -l*0.40, fuse_z*0.58, fuse_r*0.12, l*0.035, fuse_r*0.16))

    # ── JOIN & FINALIZE ───────────────────────────────────
    aircraft = join_objects(objs, "aircraft_torpedo_bomber")
    mat = create_material("TorpBomber_Mat", (0.30, 0.35, 0.28, 1.0), metallic=0.3, roughness=0.7)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
    finalize_model(aircraft)
    return aircraft


# ============================================================
#  F4U CORSAIR FIGHTER — ~9,000 polygons
#  10.2m long × 12.5m wingspan × 4.9m height
#  Signature: Inverted gull wing (cranked W-shape)
#  3-blade prop, bubble canopy, tail hook
# ============================================================
def create_corsair():
    import math as _math
    objs = []
    l, w, h = 10.2, 12.5, 4.9  # Real-world meters (1:1 scale)

    fuse_r = w * 0.085   # fuselage radius ~1.06m (Corsair had a big radial engine)
    fuse_z = h * 0.38    # fuselage center height

    # ── FUSELAGE — 6 sections for smooth taper (high seg count for 9k target) ──
    # Nose/engine section (widest — big R-2800 radial)
    objs.append(add_cyl_y(0, l*0.22, fuse_z, fuse_r*1.10, l*0.10, 64))
    # Forward fuselage (behind engine)
    objs.append(add_cyl_y(0, l*0.12, fuse_z, fuse_r*1.05, l*0.14, 64))
    # Cockpit section
    objs.append(add_cyl_y(0, l*0.00, fuse_z, fuse_r*0.98, l*0.18, 64))
    # Mid fuselage (behind cockpit)
    objs.append(add_cyl_y(0, -l*0.14, fuse_z*1.01, fuse_r*0.88, l*0.16, 48))
    # Aft fuselage (taper)
    objs.append(add_cyl_y(0, -l*0.28, fuse_z*1.03, fuse_r*0.65, l*0.14, 48))
    # Tail boom (thin)
    objs.append(add_cyl_y(0, -l*0.40, fuse_z*1.05, fuse_r*0.42, l*0.12, 32))
    # Tail cone
    objs.append(add_cyl_y(0, -l*0.48, fuse_z*1.06, fuse_r*0.28, l*0.06, 24))
    # Dorsal spine fairing (raised turtledeck behind canopy)
    objs.append(add_box(0, -l*0.16, fuse_z + fuse_r*0.68, fuse_r*0.40, l*0.30, fuse_r*0.45))

    # ── ENGINE COWLING — Pratt & Whitney R-2800 radial ──────
    cowl_y = l * 0.30
    cowl_r = fuse_r * 1.18  # Slightly wider than fuselage
    # Main cowl
    objs.append(add_cyl_y(0, cowl_y, fuse_z, cowl_r, l*0.08, 64))
    # Cowl lip ring
    objs.append(add_cyl_y(0, cowl_y + l*0.045, fuse_z, cowl_r*1.06, l*0.015, 64))
    # Reduction gear housing (front)
    objs.append(add_cyl_y(0, cowl_y + l*0.06, fuse_z, cowl_r*0.70, l*0.03, 48))
    # Cylinder heads (18-cylinder twin-row radial)
    for i in range(18):
        angle = i * (2 * _math.pi / 18)
        bx = _math.cos(angle) * cowl_r * 0.82
        bz = fuse_z + _math.sin(angle) * cowl_r * 0.82
        objs.append(add_cyl_y(bx, cowl_y - l*0.01, bz, fuse_r*0.055, l*0.035, 8))
    # Exhaust stacks (collector pipes, both sides)
    for s in [-1, 1]:
        for j in range(4):
            objs.append(add_cyl_y(s*cowl_r*(0.50 + j*0.12), cowl_y - l*0.04,
                                  fuse_z - fuse_r*(0.15 + j*0.10),
                                  fuse_r*0.028, l*0.04, 6))

    # ── PROPELLER — 3-blade Hamilton Standard (massive 4m diameter) ──
    prop_y = l * 0.40
    # Spinner (conical)
    objs.append(add_cone(0, prop_y + l*0.025, fuse_z, fuse_r*0.30, fuse_r*0.06, l*0.07, 24))
    # Prop hub
    objs.append(add_cyl_y(0, prop_y, fuse_z, fuse_r*0.22, l*0.025, 24))
    # 3 blades — wide, tapered paddle blades
    blade_len = w * 0.32   # ~4.0m prop diameter
    blade_w = l * 0.028
    blade_t = h * 0.014
    for i in range(3):
        angle = i * (2 * _math.pi / 3)
        bx = _math.cos(angle) * blade_len * 0.5
        bz = fuse_z + _math.sin(angle) * blade_len * 0.5
        # Inner blade section (wider)
        objs.append(add_box(bx*0.4, prop_y + l*0.012, fuse_z + (bz - fuse_z)*0.4,
                           blade_len*0.22, blade_w*1.3, blade_t*1.6))
        # Mid blade section
        objs.append(add_box(bx*0.75, prop_y + l*0.008, fuse_z + (bz - fuse_z)*0.75,
                           blade_len*0.20, blade_w, blade_t*1.2))
        # Outer blade section (tapers)
        objs.append(add_box(bx, prop_y + l*0.005, bz,
                           blade_len*0.16, blade_w*0.70, blade_t*0.8))

    # ── INVERTED GULL WING — Signature Corsair cranked W-shape ──────
    # The key feature: wing goes DOWN from root, then back UP
    wing_z = h * 0.36
    wing_thick = h * 0.032

    # Center section (through fuselage)
    center_span = w * 0.10
    center_chord = l * 0.24
    objs.append(add_box(0, l*0.06, wing_z, center_span, center_chord, wing_thick*1.4))

    for s in [-1, 1]:
        # SECTION 1: Inner wing — ANGLED DOWNWARD (the "gull" dihedral)
        # This is the defining visual feature of the Corsair
        inner_span = w * 0.10
        inner_drop = h * 0.08   # Drop ~0.4m below wing root
        inner_z = wing_z - inner_drop  # Lower than root
        objs.append(add_box(s*(center_span + inner_span*0.5), l*0.055, inner_z,
                           inner_span, center_chord*0.95, wing_thick*1.3))
        # Fillet between center and inner (smooth the angle)
        objs.append(add_box(s*(center_span*0.8), l*0.06, wing_z - inner_drop*0.3,
                           center_span*0.25, center_chord*0.85, wing_thick*1.2))

        # SECTION 2: Mid wing — ANGLED UPWARD (the "recovery" from the dip)
        mid_span = w * 0.12
        mid_z = inner_z + h * 0.04  # Rising back up
        objs.append(add_box(s*(center_span + inner_span + mid_span*0.5), l*0.05, mid_z,
                           mid_span, center_chord*0.82, wing_thick*1.0))
        # Wing fold hinge line (visible bump)
        objs.append(add_box(s*(center_span + inner_span + mid_span*0.1), l*0.05, mid_z + wing_thick*0.5,
                           mid_span*0.06, center_chord*0.60, wing_thick*0.25))

        # SECTION 3: Outer wing — continues upward, moderate dihedral
        outer_span = w * 0.12
        outer_z = mid_z + h * 0.06  # Higher than mid
        objs.append(add_box(s*(center_span + inner_span + mid_span + outer_span*0.5), l*0.045, outer_z,
                           outer_span, center_chord*0.65, wing_thick*0.75))

        # SECTION 4: Wingtip — tapers
        tip_span = w * 0.06
        tip_z = outer_z + h * 0.03
        objs.append(add_box(s*(center_span + inner_span + mid_span + outer_span + tip_span*0.5), l*0.04, tip_z,
                           tip_span, center_chord*0.42, wing_thick*0.50))
        # Rounded wingtip cap
        objs.append(add_cyl(s*(center_span + inner_span + mid_span + outer_span + tip_span), l*0.04, tip_z,
                           center_chord*0.18, wing_thick*0.45, 12))

        # Aileron (trailing edge of outer panels)
        objs.append(add_box(s*(center_span + inner_span + mid_span + outer_span*0.5),
                           l*0.045 - center_chord*0.35, outer_z - wing_thick*0.2,
                           outer_span + tip_span*0.5, center_chord*0.12, wing_thick*0.3))

        # Flap (trailing edge of inner/mid panels)
        objs.append(add_box(s*(center_span + inner_span*0.5),
                           l*0.055 - center_chord*0.42, inner_z - wing_thick*0.15,
                           inner_span, center_chord*0.16, wing_thick*0.35))

        # Landing gear housing (in the inner wing — Corsair's gear folded backward into the wing)
        objs.append(add_box(s*(center_span + inner_span*0.4), l*0.10, inner_z - wing_thick*0.7,
                           inner_span*0.30, center_chord*0.28, wing_thick*0.9))
        # Gear door lines
        objs.append(add_box(s*(center_span + inner_span*0.4), l*0.10, inner_z - wing_thick*1.3,
                           inner_span*0.22, center_chord*0.22, wing_thick*0.12))

        # .50 cal gun blisters (3 per wing, in outer panel leading edge)
        for g in range(3):
            gun_x = s*(center_span + inner_span + mid_span*0.3 + g*mid_span*0.25)
            objs.append(add_cyl_y(gun_x, l*0.10, mid_z + wing_thick*0.3,
                                 fuse_r*0.020, l*0.10, 8))

    # ── COCKPIT CANOPY — Corsair "birdcage" to bubble transition ──
    # Windscreen (V-shaped, angled)
    objs.append(add_box(0, l*0.16, fuse_z + fuse_r*0.72, fuse_r*0.58, l*0.025, fuse_r*0.52))
    # Main canopy sections (3 panels)
    for cy, cr in [
        (l*0.10, fuse_r*0.72),   # Front section
        (l*0.04, fuse_r*0.70),   # Mid section (pilot)
        (-l*0.02, fuse_r*0.62),  # Rear section
    ]:
        objs.append(add_cyl_y(0, cy, fuse_z + fuse_r*0.52, cr*0.75, l*0.065, 24))
    # Canopy frame rails
    for s in [-1, 1]:
        objs.append(add_box(s*fuse_r*0.48, l*0.06, fuse_z + fuse_r*0.88,
                           fuse_r*0.035, l*0.22, fuse_r*0.035))
    # Headrest / armored glass (rear)
    objs.append(add_box(0, -l*0.05, fuse_z + fuse_r*0.72, fuse_r*0.45, l*0.015, fuse_r*0.40))

    # ── TAIL EMPENNAGE ─────────────────────────────────────
    tail_y = -l * 0.46
    tail_z = fuse_z * 1.08

    # Horizontal stabilizer (larger, tapered)
    hstab_span = w * 0.20
    hstab_chord = l * 0.13
    hstab_t = h * 0.014
    objs.append(add_box(0, tail_y, tail_z, hstab_span, hstab_chord, hstab_t))
    for s in [-1, 1]:
        objs.append(add_box(s*hstab_span*0.85, tail_y + hstab_chord*0.04, tail_z,
                           hstab_span*0.20, hstab_chord*0.58, hstab_t*0.7))
    # Elevators
    objs.append(add_box(0, tail_y - hstab_chord*0.42, tail_z - hstab_t*0.2,
                       hstab_span*0.88, hstab_chord*0.20, hstab_t*0.7))

    # Vertical stabilizer (tall, distinctive Corsair shape)
    vstab_h = h * 0.40
    vstab_chord = l * 0.17
    vstab_t = w * 0.014
    objs.append(add_box(0, tail_y - l*0.02, tail_z + vstab_h*0.5, vstab_t, vstab_chord, vstab_h))
    # Taper at top
    objs.append(add_box(0, tail_y, tail_z + vstab_h*0.85, vstab_t*0.8, vstab_chord*0.52, vstab_h*0.25))
    # Rudder
    objs.append(add_box(0, tail_y - vstab_chord*0.42, tail_z + vstab_h*0.45,
                       vstab_t*0.6, vstab_chord*0.18, vstab_h*0.85))
    # Dorsal fin fillet
    objs.append(add_box(0, tail_y + vstab_chord*0.15, tail_z - vstab_h*0.05,
                       vstab_t*1.5, vstab_chord*0.28, vstab_h*0.18))

    # Tailhook (for carrier ops — iconic Corsair feature)
    objs.append(add_cyl_y(0, tail_y - l*0.02, tail_z - h*0.12, fuse_r*0.025, l*0.12, 6))

    # ── BELLY DETAILS ──────────────────────────────────────
    # Oil cooler intake (belly scoop)
    objs.append(add_box(0, l*0.08, fuse_z - fuse_r*0.90, fuse_r*0.35, l*0.06, fuse_r*0.18))
    # Belly drop tank / bomb hardpoint
    objs.append(add_box(0, l*0.02, fuse_z - fuse_r*0.95, fuse_r*0.12, l*0.04, fuse_r*0.10))

    # ── ANTENNA MAST ───────────────────────────────────────
    objs.append(add_cyl(0, -l*0.02, fuse_z + fuse_r*1.20, fuse_r*0.012, fuse_r*0.45, 6))

    # ── JOIN & FINALIZE ────────────────────────────────────
    aircraft = join_objects(objs, "aircraft_corsair")
    mat = create_material("Corsair_Mat", (0.18, 0.22, 0.32, 1.0), metallic=0.35, roughness=0.60)  # Navy blue-grey
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
    finalize_model(aircraft)
    return aircraft


# ============================================================
#  ATOLL WITH AIRFIELD — Tropical island base (~800×600m)
#  Ring-shaped coral atoll with lagoon, runway, hangars,
#  control tower, palm trees
# ============================================================
def create_atoll(output_path):
    clear_scene()
    import math as _math

    objs_terrain = []    # Sand/terrain pieces
    objs_runway = []     # Runway surface
    objs_buildings = []  # Hangars, tower
    objs_vegetation = [] # Palm trees

    # ── ATOLL DIMENSIONS ──────────────────────────────────
    # Outer ring: ~800m × 600m ellipse
    # Inner lagoon: ~400m × 250m
    # Ring width: ~150-200m (enough for an airfield)
    outer_rx, outer_rz = 400, 300   # Outer ellipse radii
    inner_rx, inner_rz = 200, 120   # Inner lagoon radii
    atoll_height = 3.0              # Meters above sea level
    beach_slope = 8.0               # Gentle beach width

    # ── ATOLL TERRAIN — Extruded ring polygon ──────────────
    # Build as a thick ring mesh (top face + sides + inner slope)
    ring_segs = 96
    verts = []
    faces = []

    # Generate 4 rings of vertices: outer_top, outer_bottom, inner_top, inner_bottom
    for i in range(ring_segs):
        angle = i * 2 * _math.pi / ring_segs
        cos_a = _math.cos(angle)
        sin_a = _math.sin(angle)

        # Outer edge (with beach extension)
        ox = cos_a * (outer_rx + beach_slope)
        oz = sin_a * (outer_rz + beach_slope)
        verts.append((ox, oz, -1.0))   # Outer bottom (below waterline)
        verts.append((ox, oz, 0.5))    # Outer beach (just above water)

        # Outer top (main island surface)
        otx = cos_a * outer_rx
        otz = sin_a * outer_rz
        verts.append((otx, otz, atoll_height))  # Outer top

        # Inner top (lagoon edge)
        itx = cos_a * inner_rx
        itz = sin_a * inner_rz
        verts.append((itx, itz, atoll_height * 0.5))  # Inner edge (lower)

        # Inner bottom (lagoon floor)
        verts.append((itx, itz, -2.0))  # Lagoon bottom

    # Build faces between rings
    stride = 5  # 5 verts per segment
    for i in range(ring_segs):
        j = (i + 1) % ring_segs
        for k in range(4):
            v0 = i * stride + k
            v1 = i * stride + k + 1
            v2 = j * stride + k + 1
            v3 = j * stride + k
            faces.append([v0, v3, v2, v1])

    mesh = bpy.data.meshes.new("AtollTerrain")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    terrain_obj = bpy.data.objects.new("AtollTerrain", mesh)
    bpy.context.collection.objects.link(terrain_obj)
    objs_terrain.append(terrain_obj)

    # Top surface fill (flat cap for the island ring) — approximate with quads
    # North section (where the runway goes): wider, flatter
    objs_terrain.append(add_box(0, outer_rz*0.55, atoll_height*0.48,
                                outer_rx*0.70, outer_rz*0.35, atoll_height*0.5))
    # South section
    objs_terrain.append(add_box(0, -outer_rz*0.55, atoll_height*0.48,
                                outer_rx*0.60, outer_rz*0.30, atoll_height*0.5))
    # East section
    objs_terrain.append(add_box(outer_rx*0.60, 0, atoll_height*0.48,
                                outer_rx*0.25, outer_rz*0.55, atoll_height*0.5))
    # West section
    objs_terrain.append(add_box(-outer_rx*0.60, 0, atoll_height*0.48,
                                outer_rx*0.25, outer_rz*0.55, atoll_height*0.5))

    # ── LAGOON WATER ──────────────────────────────────────
    # Flat disc inside the ring
    lagoon = add_box(0, 0, -0.5, inner_rx*0.95, inner_rz*0.90, 0.3)
    objs_terrain.append(lagoon)

    # ── RUNWAY — 400m × 30m, along the north arm (Y-axis) ──
    runway_len = 400
    runway_w = 30
    runway_y = outer_rz * 0.55  # North side of atoll
    runway_z = atoll_height + 0.15  # Slightly above terrain

    # Main runway surface
    objs_runway.append(add_box(0, runway_y, runway_z, runway_w/2, runway_len/2, 0.3))

    # Runway markings: center line
    objs_runway.append(add_box(0, runway_y, runway_z + 0.2, 0.5, runway_len*0.45, 0.15))
    # Threshold markings (both ends)
    for end_s in [-1, 1]:
        for stripe in range(4):
            objs_runway.append(add_box((stripe - 1.5)*4.0, runway_y + end_s*runway_len*0.45,
                                      runway_z + 0.2, 1.2, 8.0, 0.15))
    # Taxiway (connecting runway to hangars)
    objs_runway.append(add_box(runway_w*0.6 + 8, runway_y - 40, runway_z - 0.1,
                               8, 50, 0.25))

    # ── HANGARS — 2 Quonset hut style ──────────────────────
    hangar_x = runway_w*0.6 + 25  # East of runway
    for hi in range(2):
        hy = runway_y - 20 - hi * 60  # Spaced along runway
        # Hangar body (half-cylinder approximated by squashed box)
        objs_buildings.append(add_box(hangar_x, hy, atoll_height + 5.0, 15, 25, 10))
        # Arched roof (cylinder half on top)
        objs_buildings.append(add_cyl_y(hangar_x, hy, atoll_height + 10.5, 16, 26, 16, elev_deg=0))
        # Hangar doors (front face, slightly recessed dark opening)
        objs_buildings.append(add_box(hangar_x, hy + 25.5, atoll_height + 4.5, 12, 0.5, 9))

    # ── CONTROL TOWER ─────────────────────────────────────
    tower_x = hangar_x + 35
    tower_y = runway_y - 50
    # Tower base
    objs_buildings.append(add_box(tower_x, tower_y, atoll_height + 4, 5, 5, 8))
    # Tower cab (observation level)
    objs_buildings.append(add_box(tower_x, tower_y, atoll_height + 10, 7, 7, 4))
    # Tower roof
    objs_buildings.append(add_box(tower_x, tower_y, atoll_height + 12.5, 8, 8, 1))
    # Antenna mast
    objs_buildings.append(add_cyl(tower_x, tower_y, atoll_height + 16, 0.3, 7, 6))
    # Radar dish
    objs_buildings.append(add_cyl(tower_x, tower_y, atoll_height + 19, 2.5, 0.8, 12))

    # ── FUEL STORAGE ──────────────────────────────────────
    for fi in range(3):
        fx = hangar_x + 30 + fi * 10
        fy = runway_y + 30
        objs_buildings.append(add_cyl(fx, fy, atoll_height + 4, 4, 8, 12))
        # Tank cap
        objs_buildings.append(add_cone(fx, fy, atoll_height + 8.5, 4.2, 0.5, 2, 12))

    # ── REVETMENTS (aircraft parking bays) ────────────────
    for ri in range(4):
        rx = -(runway_w*0.6 + 20)   # West of runway
        ry = runway_y - 10 - ri * 35
        # U-shaped blast wall
        objs_buildings.append(add_box(rx, ry, atoll_height + 1.5, 1, 12, 3))         # Back wall
        objs_buildings.append(add_box(rx - 10, ry, atoll_height + 1.2, 8, 1, 2.5))   # Left wing wall
        objs_buildings.append(add_box(rx + 10, ry, atoll_height + 1.2, 8, 1, 2.5))   # Right wing wall

    # ── PALM TREES — Clusters around the atoll ────────────
    palm_positions = [
        (-outer_rx*0.4, -outer_rz*0.5), (outer_rx*0.3, -outer_rz*0.6),
        (-outer_rx*0.7, outer_rz*0.1), (outer_rx*0.75, outer_rz*0.0),
        (-outer_rx*0.5, outer_rz*0.4), (outer_rx*0.5, outer_rz*0.4),
        (-outer_rx*0.2, -outer_rz*0.7), (outer_rx*0.1, -outer_rz*0.75),
        (-outer_rx*0.65, -outer_rz*0.25), (outer_rx*0.65, -outer_rz*0.3),
        (-outer_rx*0.35, outer_rz*0.65), (outer_rx*0.40, outer_rz*0.60),
        # Extra trees near beach edges
        (-outer_rx*0.85, outer_rz*0.15), (outer_rx*0.85, -outer_rz*0.15),
        (0, -outer_rz*0.85), (-outer_rx*0.15, -outer_rz*0.82),
    ]

    for px, py in palm_positions:
        trunk_h = 8 + (hash((int(px), int(py))) % 5)  # 8-12m tall
        lean_x = (hash((int(px*7), int(py*3))) % 5 - 2) * 0.15  # Slight lean
        # Trunk (tapered cylinder)
        objs_vegetation.append(add_cone(px + lean_x, py, atoll_height + trunk_h/2,
                                       0.35, 0.20, trunk_h, 8))
        # Crown (cluster of frond approximations — splayed cones)
        crown_z = atoll_height + trunk_h + 1
        for fi in range(6):
            fa = fi * _math.pi / 3  # 60° apart
            frond_x = px + lean_x + _math.cos(fa) * 3.5
            frond_y = py + _math.sin(fa) * 3.5
            objs_vegetation.append(add_box(frond_x, frond_y, crown_z - 0.5,
                                          1.0, 3.5, 0.15))
        # Central crown sphere
        objs_vegetation.append(add_cyl(px + lean_x, py, crown_z, 1.8, 2.0, 8))

    # ── MATERIALS ─────────────────────────────────────────
    sand_mat = create_material("atoll_sand", (0.82, 0.72, 0.52, 1.0), 0.05, 0.85)
    runway_mat = create_material("atoll_runway", (0.25, 0.25, 0.28, 1.0), 0.15, 0.75)
    building_mat = create_material("atoll_building", (0.55, 0.55, 0.50, 1.0), 0.3, 0.65)
    vegetation_mat = create_material("atoll_vegetation", (0.15, 0.40, 0.12, 1.0), 0.05, 0.80)
    lagoon_mat = create_material("atoll_lagoon", (0.10, 0.45, 0.55, 1.0), 0.1, 0.40)

    # Join terrain
    # Separate lagoon for different material
    lagoon_obj = objs_terrain.pop()  # Last item is the lagoon
    terrain = join_objects(objs_terrain, "atoll_terrain")
    if terrain.data.materials:
        terrain.data.materials[0] = sand_mat
    else:
        terrain.data.materials.append(sand_mat)

    # Lagoon
    if lagoon_obj.data.materials:
        lagoon_obj.data.materials[0] = lagoon_mat
    else:
        lagoon_obj.data.materials.append(lagoon_mat)
    lagoon_obj.parent = terrain

    # Join runway
    runway = join_objects(objs_runway, "atoll_runway")
    if runway.data.materials:
        runway.data.materials[0] = runway_mat
    else:
        runway.data.materials.append(runway_mat)
    runway.parent = terrain

    # Join buildings
    buildings = join_objects(objs_buildings, "atoll_buildings")
    if buildings.data.materials:
        buildings.data.materials[0] = building_mat
    else:
        buildings.data.materials.append(building_mat)
    buildings.parent = terrain

    # Join vegetation
    vegetation = join_objects(objs_vegetation, "atoll_vegetation")
    if vegetation.data.materials:
        vegetation.data.materials[0] = vegetation_mat
    else:
        vegetation.data.materials.append(vegetation_mat)
    vegetation.parent = terrain

    # Finalize
    finalize_model(terrain)

    # Export
    file_path = os.path.join(output_path, "atoll_airfield.glb")
    bpy.ops.object.select_all(action='DESELECT')
    terrain.select_set(True)
    lagoon_obj.select_set(True)
    runway.select_set(True)
    buildings.select_set(True)
    vegetation.select_set(True)
    bpy.context.view_layer.objects.active = terrain

    try:
        bpy.ops.export_scene.gltf(
            filepath=file_path,
            export_format='GLB',
            use_selection=True,
            export_apply=True,
            export_normals=True,
            export_colors=False,
            export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=file_path,
            export_format='GLB',
            use_selection=True,
            export_normals=True,
        )
    print(f"✅ Exported atoll_airfield to {file_path}")


# ============================================================
#  MAIN BUILDER (V2 — with post-processing)
# ============================================================
def create_ship(ship_type, output_path):
    clear_scene()

    # GAME-SCALE dimensions — REALISTIC NAVAL PROPORTIONS (Slender ~8:1 ratio)
    # Real ratios (length/beam ~ 8-9) look elegant. "Stubby" game scale (4:1) looked blocky.
    config = {
        'battleship':   (251, 36, 45),   # Real: 36m beam, 9-15m draft/freeboard. Reduced width from 65 to 36.
        'cruiser':      (205, 24, 35),   # Real: 21m beam. Reduced width from 48 to 24.
        'destroyer':    (115, 14, 25),   # Real: 12m beam. Reduced width from 30 to 14.
        'torpedo_boat': ( 35,  7,  8),   # Real: 5m beam. Reduced width from 12 to 7.
        'submarine':    ( 67,  8, 12),   # Real: 6m beam. Reduced width from 16 to 8.
        'carrier':      (265, 38, 40),   # Real: 33-45m beam. Reduced width from 65 to 38.
    }

    l, w, h = config.get(ship_type, (50, 10, 5))

    # Create hull
    hull_obj = create_hull(l, w, h * 1.0, ship_type)  # Full draft for visible hull depth

    # Build superstructure
    builders = {
        'battleship': build_battleship,
        'cruiser': build_cruiser,
        'destroyer': build_destroyer,
        'torpedo_boat': build_torpedo_boat,
        'submarine': build_submarine,
        'carrier': build_carrier,
    }
    detail_objs = builders.get(ship_type, build_destroyer)(l, w, h)

    # Handle builders that return (objs, markings) tuple (e.g. carrier)
    marking_objs = []
    if isinstance(detail_objs, tuple):
        detail_objs, marking_objs = detail_objs

    # Offset superstructure up by freeboard (hull now extends above waterline)
    deck_z = HULL_PARAMS.get(ship_type, {}).get('freeboard', 0)
    if deck_z > 0:
        for obj in detail_objs:
            obj.location.z += deck_z
        for obj in marking_objs:
            obj.location.z += deck_z

    all_objs = [hull_obj] + detail_objs
    final_ship = join_objects(all_objs, f"ship_{ship_type}")

    # PBR Materials (ship-specific)
    colors = {
        'battleship':   ((0.15, 0.15, 0.18, 1.0), 0.45, 0.65),  # Bismarck dark gray
        'cruiser':      ((0.18, 0.20, 0.22, 1.0), 0.40, 0.60),  # Hipper medium gray
        'destroyer':    ((0.22, 0.24, 0.26, 1.0), 0.35, 0.55),  # Fletcher haze gray
        'torpedo_boat': ((0.25, 0.28, 0.26, 1.0), 0.30, 0.50),  # S-boot olive gray
        'submarine':    ((0.10, 0.10, 0.13, 1.0), 0.50, 0.70),  # U-boat dark
        'carrier':      ((0.16, 0.16, 0.20, 1.0), 0.40, 0.60),  # Essex navy blue
    }
    color, metallic, roughness = colors.get(ship_type, ((0.2, 0.2, 0.2, 1.0), 0.4, 0.6))
    mat = create_material(f"{ship_type}_mat", color, metallic, roughness)
    if final_ship.data.materials:
        final_ship.data.materials[0] = mat
    else:
        final_ship.data.materials.append(mat)

    # White runway markings — separate mesh with white material
    markings_mesh = None
    if marking_objs:
        markings_mesh = join_objects(marking_objs, f"markings_{ship_type}")
        white_mat = create_material("runway_white", (0.9, 0.9, 0.85, 1.0), 0.1, 0.8)
        if markings_mesh.data.materials:
            markings_mesh.data.materials[0] = white_mat
        else:
            markings_mesh.data.materials.append(white_mat)
        markings_mesh.parent = final_ship

    # V2: Post-processing (smooth shading, weighted normals, UV unwrap)
    finalize_model(final_ship)

    # V2: Export with Draco compression + normals
    file_path = os.path.join(output_path, f"ship_{ship_type}_v8.glb")
    bpy.ops.object.select_all(action='DESELECT')
    final_ship.select_set(True)
    if markings_mesh:
        markings_mesh.select_set(True)
    bpy.context.view_layer.objects.active = final_ship

    # CRITICAL: Rotate 180° around Z (Blender up axis) so bow (+Y in Blender)
    # maps to +Z in GLB (game forward = Vector3.UnitZ).
    # Blender +Y → GLB -Z, so we flip to -Y → GLB +Z.
    final_ship.rotation_euler[2] = math.pi
    bpy.ops.object.transform_apply(rotation=True)

    try:
        bpy.ops.export_scene.gltf(
            filepath=file_path,
            export_format='GLB',
            use_selection=True,
            export_apply=True,
            export_normals=True,
            export_colors=False,
            export_draco_mesh_compression_enable=False,
            export_draco_mesh_compression_level=6,
        )
    except:
        # Fallback without Draco if not available
        bpy.ops.export_scene.gltf(
            filepath=file_path,
            export_format='GLB',
            use_selection=True,
            export_normals=True,
        )
    print(f"✅ Exported {ship_type} to {file_path}")


# ============================================================
#  GENERIC AIRCRAFT EXPORTER
# ============================================================
def export_aircraft(aircraft_obj, filepath):
    bpy.ops.object.select_all(action='DESELECT')
    aircraft_obj.select_set(True)
    bpy.context.view_layer.objects.active = aircraft_obj
    try:
        bpy.ops.export_scene.gltf(
            filepath=filepath,
            export_format='GLB',
            use_selection=True,
            export_apply=True,
            export_normals=True,
            export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=filepath,
            export_format='GLB',
            use_selection=True,
            export_normals=True,
        )
    print(f"✅ Exported {filepath}")


# ============================================================
#  ENTRY POINT
# ============================================================
if __name__ == "__main__":
    output_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
    os.makedirs(output_dir, exist_ok=True)

    for ship_type in ['battleship', 'cruiser', 'destroyer', 'torpedo_boat', 'submarine', 'carrier']:
        create_ship(ship_type, output_dir)

    # TBF Avenger bomber
    clear_scene()
    ac = create_aircraft('bomber')
    export_aircraft(ac, os.path.join(output_dir, "aircraft_bomber_v6.glb"))

    # F4U Corsair fighter
    clear_scene()
    corsair = create_corsair()
    export_aircraft(corsair, os.path.join(output_dir, "aircraft_corsair.glb"))

    # Torpedo bomber
    clear_scene()
    torp_bomber = create_torpedo_bomber()
    export_aircraft(torp_bomber, os.path.join(output_dir, "aircraft_torpedo_bomber_v7.glb"))

    # Atoll with airfield
    create_atoll(output_dir)
