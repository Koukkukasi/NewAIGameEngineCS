"""
WW2 Aircraft Generator V9 — Distinctive & Recognizable
=======================================================
Generates 3 VISUALLY DISTINCT aircraft as GLB files from blueprint specs:
  1. Fighter (F4U Corsair)         — inverted gull wing, very long nose, sleek
  2. Dive Bomber (SBD Dauntless)   — wide straight wings, fixed gear, stubby
  3. Torpedo Bomber (TBF Avenger)  — fat deep belly, dorsal turret, torpedo

Each aircraft uses MULTIPLE MATERIALS for visual clarity:
  - Fuselage:  blue-grey metallic
  - Cowling:   dark gunmetal (contrasts nose)
  - Canopy:    glass blue translucent
  - Wings:     slightly different blue-grey
  - Prop:      dark brown wood
  - Ordnance:  olive drab / dark
  - Markings:  white accents

Blueprint sources:
  - F4U-1D Corsair: L=10.26m, W=12.50m, H=4.90m, R-2800 radial
  - SBD Dauntless:  L=10.09m, W=12.65m, H=4.14m, R-1820 radial
  - TBF-1 Avenger:  L=12.48m, W=16.51m, H=4.70m, R-2600 radial

Run with: blender --background --python generate_aircraft_v9.py
"""

import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix

# ============================================================
#  UTILITIES
# ============================================================

def clear_scene():
    """Remove all objects and orphan data."""
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)
    for mat in bpy.data.materials:
        if mat.users == 0:
            bpy.data.materials.remove(mat)

def create_material(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    """Create PBR material. color is (R,G,B) or (R,G,B,A)."""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    try:
        mat.use_nodes = True
    except:
        pass
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    if bsdf:
        if len(color) == 3:
            color = (*color, alpha)
        bsdf.inputs['Base Color'].default_value = color
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
    return mat

def assign_mat(obj, mat):
    """Assign material to object, replacing slot 0."""
    if obj is None or mat is None:
        return
    if len(obj.data.materials) > 0:
        obj.data.materials[0] = mat
    else:
        obj.data.materials.append(mat)

def smooth_shade(obj):
    """Apply smooth shading to object."""
    if obj is None:
        return
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.shade_smooth()
    obj.select_set(False)

def make_lathe(cx, cy, cz, profile, segs=24, name="Lathe"):
    """
    Create a lathe/revolution surface along local Y axis.
    profile: list of (y_offset, radius) tuples ordered tail-to-nose.
    For non-circular cross sections, use asymmetric_lathe instead.
    """
    verts = []
    faces = []
    rings = len(profile)
    for y_off, r in profile:
        y = cy + y_off
        r = max(r, 0.001)
        for si in range(segs):
            a = 2 * math.pi * si / segs
            verts.append((cx + math.cos(a) * r, y, cz + math.sin(a) * r))

    for ri in range(rings - 1):
        for si in range(segs):
            sn = (si + 1) % segs
            a = ri * segs + si
            b = ri * segs + sn
            c = (ri + 1) * segs + sn
            d = (ri + 1) * segs + si
            faces.append((a, b, c, d))

    # End caps
    tail_c = len(verts)
    verts.append((cx, cy + profile[0][0], cz))
    nose_c = len(verts)
    verts.append((cx, cy + profile[-1][0], cz))
    for si in range(segs):
        sn = (si + 1) % segs
        faces.append((tail_c, sn, si))
        faces.append((nose_c, (rings - 1) * segs + si, (rings - 1) * segs + sn))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def make_egg_lathe(cx, cy, cz, profile, segs=24, width_scale=1.0, depth_scale=1.0, name="EggLathe"):
    """
    Create an egg-shaped (non-circular) lathe. width_scale affects X, depth_scale affects Z.
    This creates the characteristic non-round WW2 fuselage cross-sections.
    """
    verts = []
    faces = []
    rings = len(profile)
    for y_off, r in profile:
        y = cy + y_off
        r = max(r, 0.001)
        for si in range(segs):
            a = 2 * math.pi * si / segs
            # Egg shape: wider than tall, flatter on bottom
            cos_a = math.cos(a)
            sin_a = math.sin(a)
            rx = r * width_scale
            rz_top = r * depth_scale
            rz_bot = r * depth_scale * 1.15  # Slightly deeper below center
            rz = rz_top if sin_a >= 0 else rz_bot
            verts.append((cx + cos_a * rx, y, cz + sin_a * rz))

    for ri in range(rings - 1):
        for si in range(segs):
            sn = (si + 1) % segs
            a = ri * segs + si
            b = ri * segs + sn
            c = (ri + 1) * segs + sn
            d = (ri + 1) * segs + si
            faces.append((a, b, c, d))

    tail_c = len(verts)
    verts.append((cx, cy + profile[0][0], cz))
    nose_c = len(verts)
    verts.append((cx, cy + profile[-1][0], cz))
    for si in range(segs):
        sn = (si + 1) % segs
        faces.append((tail_c, sn, si))
        faces.append((nose_c, (rings - 1) * segs + si, (rings - 1) * segs + sn))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def make_wing(root_pos, span, root_chord, tip_chord, thickness,
              sweep=0.0, dihedral=0.0, twist=0.0, side='right', name="Wing"):
    """
    Create a wing with proper airfoil-like cross section.
    root_pos: (x,y,z), span along X axis, chord along Y axis.
    """
    x0, y0, z0 = root_pos
    sign = 1.0 if side == 'right' else -1.0
    dih_rad = math.radians(dihedral) * sign
    tw_rad = math.radians(twist)

    t_root = thickness * root_chord
    t_tip = thickness * tip_chord

    # Airfoil points per chord station (10 points around airfoil)
    def airfoil_pts(chord, t, y_center, x_off, z_off):
        pts = []
        n = 16  # More points for smoother airfoil
        for i in range(n):
            frac = i / (n - 1)  # 0=LE, 1=TE
            # NACA-like thickness distribution
            x_c = frac
            if frac < 0.3:
                yt = t * (2.969 * math.sqrt(max(x_c, 0.001)) - 1.26 * x_c) / 2.0
            else:
                yt = t * (0.2969 * (1 - x_c) ** 1.5 + 0.1 * (1 - x_c)) / 0.5
            yt = max(yt, 0.005)
            y_pos = y_center + (0.5 - frac) * chord  # LE at front
            pts.append((x_off, y_pos, z_off + yt))  # upper
            pts.append((x_off, y_pos, z_off - yt * 0.8))  # lower (thinner)
        return pts

    verts = []
    faces = []
    n_span = 16  # More stations along span for smoother wing
    pts_per_station = 32  # 16 upper + 16 lower

    for si in range(n_span):
        frac = si / (n_span - 1)
        chord = root_chord + (tip_chord - root_chord) * frac
        t = t_root + (t_tip - t_root) * frac
        x_off = x0 + sign * frac * span
        y_off = y0 + frac * sweep
        z_off = z0 + frac * span * math.sin(dih_rad)
        pts = airfoil_pts(chord, t, y_off, x_off, z_off)
        verts.extend(pts)

    # Connect stations
    for si in range(n_span - 1):
        base = si * pts_per_station
        next_base = (si + 1) * pts_per_station
        for pi in range(pts_per_station):
            pn = (pi + 1) % pts_per_station
            a = base + pi
            b = base + pn
            c = next_base + pn
            d = next_base + pi
            faces.append((a, b, c, d))

    # Tip cap
    tip_base = (n_span - 1) * pts_per_station
    tip_center = len(verts)
    tc = verts[tip_base]
    avg_x = sum(v[0] for v in verts[tip_base:tip_base + pts_per_station]) / pts_per_station
    avg_y = sum(v[1] for v in verts[tip_base:tip_base + pts_per_station]) / pts_per_station
    avg_z = sum(v[2] for v in verts[tip_base:tip_base + pts_per_station]) / pts_per_station
    verts.append((avg_x, avg_y, avg_z))
    for pi in range(pts_per_station):
        pn = (pi + 1) % pts_per_station
        faces.append((tip_center, tip_base + pi, tip_base + pn))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def make_propeller(cx, cy, cz, radius, blades=3, blade_width=0.18, name="Propeller"):
    """Create a multi-blade propeller with wide paddle blades."""
    verts = []
    faces = []
    for b in range(blades):
        angle = 2 * math.pi * b / blades
        sin_a = math.sin(angle)
        cos_a = math.cos(angle)
        pitch = math.radians(25)

        r0 = 0.08
        r1 = radius

        # 8 sections per blade for smoother shape
        blade_sections = [r0 + (r1 - r0) * (i / 7) for i in range(8)]
        for ri, r in enumerate(blade_sections):
            w = blade_width * (1.0 - 0.25 * (ri / 7))  # Wider at root
            twist = pitch * (1.0 - 0.5 * (ri / 7))  # Less pitch at tip
            dx = cos_a * r
            dz = sin_a * r
            # Perpendicular to blade span for width
            px = -sin_a * w * math.cos(twist)
            pz = cos_a * w * math.cos(twist)
            py_up = w * math.sin(twist)
            vi = len(verts)
            verts.append((cx + dx + px, cy + py_up, cz + dz + pz))
            verts.append((cx + dx - px, cy - py_up, cz + dz - pz))

        # Connect blade sections
        base = len(verts) - 16  # 8 sections * 2 verts
        for si in range(7):  # 8 sections = 7 connections
            a = base + si * 2
            b = base + si * 2 + 1
            c = base + (si + 1) * 2 + 1
            d = base + (si + 1) * 2
            faces.append((a, d, c, b))

    # Hub (denser)
    hub_segs = 20
    hub_r = 0.12
    hub_len = 0.15
    hub_base = len(verts)
    for si in range(hub_segs):
        ang = 2 * math.pi * si / hub_segs
        verts.append((cx + math.cos(ang) * hub_r, cy - hub_len / 2, cz + math.sin(ang) * hub_r))
        verts.append((cx + math.cos(ang) * hub_r, cy + hub_len / 2, cz + math.sin(ang) * hub_r))
    for si in range(hub_segs):
        sn = (si + 1) % hub_segs
        a = hub_base + si * 2
        b = hub_base + si * 2 + 1
        c = hub_base + sn * 2 + 1
        d = hub_base + sn * 2
        faces.append((a, b, c, d))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def make_canopy(cx, cy, cz, length, width, height, style='bubble', name="Canopy"):
    """Create canopy: 'bubble' = rounded dome, 'greenhouse' = faceted multi-pane."""
    segs = 16
    rings = 8
    verts = []
    faces = []
    
    for ri in range(rings + 1):
        v = ri / rings  # 0=base, 1=top
        for si in range(segs):
            u = si / segs
            angle = u * 2 * math.pi
            
            if style == 'bubble':
                # Hemisphere
                r = width / 2 * math.cos(v * math.pi / 2)
                h = height * math.sin(v * math.pi / 2)
            else:
                # Greenhouse: more angular, taller proportionally
                r = width / 2 * max(1.0 - v * 0.8, 0.1)
                h = height * v
            
            x = cx + math.cos(angle) * r
            y = cy + math.sin(angle) * (length / 2) * max(1.0 - v * 0.3, 0.5)
            z = cz + h
            verts.append((x, y, z))
    
    for ri in range(rings):
        for si in range(segs):
            sn = (si + 1) % segs
            a = ri * segs + si
            b = ri * segs + sn
            c = (ri + 1) * segs + sn
            d = (ri + 1) * segs + si
            faces.append((a, b, c, d))
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def make_cylinder(cx, cy, cz, radius, height, segs=12, name="Cylinder"):
    """Simple cylinder along Z axis."""
    bpy.ops.mesh.primitive_cylinder_add(
        radius=radius, depth=height, vertices=segs,
        location=(cx, cy, cz)
    )
    obj = bpy.context.active_object
    obj.name = name
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj

def make_cone(cx, cy, cz, r1, r2, height, segs=12, name="Cone"):
    """Create a cone/truncated cone."""
    bpy.ops.mesh.primitive_cone_add(
        radius1=r1, radius2=r2, depth=height, vertices=segs,
        location=(cx, cy, cz)
    )
    obj = bpy.context.active_object
    obj.name = name
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj

def make_tail_surface(pos, span, chord, thickness=0.03, vertical=False, name="Tail"):
    """Create a tail surface (horizontal stabilizer or vertical fin)."""
    x0, y0, z0 = pos
    t = thickness * chord
    
    verts = []
    faces = []
    
    if vertical:
        # Vertical fin: extends upward in Z
        corners = [
            (x0, y0 + chord/2, z0),           # root LE
            (x0, y0 - chord/2, z0),            # root TE
            (x0, y0 - chord/4, z0 + span),     # tip TE (swept)
            (x0, y0 + chord/4, z0 + span),     # tip LE
        ]
        for c in corners:
            verts.append((c[0] + t/2, c[1], c[2]))  # right side
            verts.append((c[0] - t/2, c[1], c[2]))  # left side
    else:
        # Horizontal: extends along X
        sign = 1.0 if span > 0 else -1.0
        abs_span = abs(span)
        corners = [
            (x0, y0 + chord/2, z0),              # root LE
            (x0, y0 - chord/2, z0),               # root TE
            (x0 + sign * abs_span, y0 - chord/4, z0),  # tip TE
            (x0 + sign * abs_span, y0 + chord/4, z0),  # tip LE
        ]
        for c in corners:
            verts.append((c[0], c[1], c[2] + t/2))  # upper
            verts.append((c[0], c[1], c[2] - t/2))  # lower
    
    # Make faces connecting the 8 vertices (4 corners × 2 sides)
    faces = [
        (0, 2, 4, 6),   # one side
        (1, 7, 5, 3),   # other side
        (0, 1, 3, 2),   # root edge
        (4, 5, 7, 6),   # tip edge
        (0, 6, 7, 1),   # leading edge
        (2, 3, 5, 4),   # trailing edge
    ]
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj

def make_box(cx, cy, cz, sx, sy, sz, name="Box"):
    """Simple box."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=(cx, cy, cz), scale=(sx, sy, sz))
    obj = bpy.context.active_object
    obj.name = name
    return obj

def finalize_and_export(parts, materials_map, name, output_dir):
    """Join parts, apply materials, finalize, and export."""
    valid = [o for o in parts if o is not None]
    if not valid:
        print(f"  ERROR: No parts to join for {name}")
        return

    # Apply materials to parts BEFORE joining
    for obj, mat_name in materials_map:
        if obj is not None and mat_name in bpy.data.materials:
            assign_mat(obj, bpy.data.materials[mat_name])

    # Smooth shade all parts
    for obj in valid:
        smooth_shade(obj)

    # Select and join
    bpy.ops.object.select_all(action='DESELECT')
    for o in valid:
        o.select_set(True)
    bpy.context.view_layer.objects.active = valid[0]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.ops.object.join()
    
    result = bpy.context.active_object
    result.name = name

    # UV project
    try:
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
        bpy.ops.object.mode_set(mode='OBJECT')
    except:
        try:
            bpy.ops.object.mode_set(mode='OBJECT')
        except:
            pass

    # Stats
    vert_count = len(result.data.vertices)
    face_count = len(result.data.polygons)
    mat_count = len(result.data.materials)
    print(f"  VERTICES: {vert_count}")
    print(f"  FACES: {face_count}")
    print(f"  MATERIALS: {mat_count}")

    # Export GLB
    filepath = os.path.join(output_dir, f"{name}.glb")
    bpy.ops.object.select_all(action='DESELECT')
    result.select_set(True)
    bpy.context.view_layer.objects.active = result
    try:
        bpy.ops.export_scene.gltf(
            filepath=filepath, export_format='GLB',
            use_selection=True, export_apply=True,
            export_normals=True,
            export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=filepath, export_format='GLB',
            use_selection=True, export_normals=True,
        )
    
    print(f"  ✅ Exported: {filepath}")
    return result


# ============================================================
#  SHARED MATERIALS
# ============================================================
def create_all_materials():
    """Create the shared material palette."""
    create_material("fuselage",   (0.30, 0.33, 0.38), metallic=0.45, roughness=0.50)
    create_material("cowling",    (0.10, 0.10, 0.13), metallic=0.60, roughness=0.35)
    create_material("canopy",     (0.50, 0.70, 0.85), metallic=0.05, roughness=0.15, alpha=0.5)
    create_material("wing",       (0.28, 0.32, 0.40), metallic=0.40, roughness=0.55)
    create_material("prop",       (0.12, 0.08, 0.05), metallic=0.10, roughness=0.80)
    create_material("tail",       (0.33, 0.35, 0.38), metallic=0.35, roughness=0.55)
    create_material("ordnance",   (0.15, 0.18, 0.12), metallic=0.20, roughness=0.70)
    create_material("gear",       (0.08, 0.08, 0.08), metallic=0.50, roughness=0.40)
    create_material("marking",    (0.90, 0.90, 0.85), metallic=0.05, roughness=0.80)
    create_material("turret",     (0.18, 0.20, 0.22), metallic=0.55, roughness=0.40)
    create_material("torpedo",    (0.20, 0.22, 0.15), metallic=0.30, roughness=0.60)


# ============================================================
#  FIGHTER — F4U CORSAIR
#  Blueprint: L=10.26m, W=12.50m, H=4.90m
#  Key: INVERTED GULL WING, very long nose (45% of length),
#        massive R-2800 cowling, 4m propeller, bubble canopy
# ============================================================
def build_fighter():
    """F4U Corsair — the gull-winged fighter."""
    parts = []
    mat_map = []
    
    L = 10.26   # length
    W = 12.50   # wingspan
    hy = L / 2
    cowl_R = 0.68   # R-2800 is 1.34m diameter
    max_R = 0.65    # Sleek fuselage — thinnest of all three
    
    # --- FUSELAGE ---
    # Very long nose section (45% is engine), sleek cigar shape
    profile = [
        (-hy,         0.04),     # tail tip
        (-hy + 0.8,   0.18),    # tail cone
        (-hy + 1.8,   max_R * 0.40),
        (-hy + 3.0,   max_R * 0.65),
        (-hy + 4.0,   max_R * 0.80),  # cockpit area
        (-0.8,        max_R * 0.95),
        (-0.2,        max_R),          # max width at cockpit
        (0.5,         max_R * 0.95),
        (1.5,         max_R * 0.85),
        (2.5,         cowl_R + 0.05),  # transition to cowl
        (3.2,         cowl_R),
        (hy - 1.0,    cowl_R),         # long straight cowl section
        (hy - 0.3,    cowl_R * 0.92),
        (hy,          cowl_R * 0.70),   # cowl lip
    ]
    fuse = make_lathe(0, 0, 0, profile, segs=40, name="F_Fuselage")
    parts.append(fuse)
    mat_map.append((fuse, "fuselage"))
    
    # --- COWLING (separate material for contrast) ---
    cowl_profile = [
        (2.3,         cowl_R + 0.02),
        (3.0,         cowl_R + 0.03),
        (hy - 1.2,    cowl_R + 0.03),
        (hy - 0.5,    cowl_R + 0.01),
        (hy - 0.1,    cowl_R * 0.93),
        (hy + 0.05,   cowl_R * 0.72),
    ]
    cowl = make_lathe(0, 0, 0, cowl_profile, segs=40, name="F_Cowling")
    parts.append(cowl)
    mat_map.append((cowl, "cowling"))
    
    # --- SPINNER + PROPELLER ---
    # Largest prop of all three: 4m diameter (2m radius)
    spinner = make_cone(0, hy + 0.25, 0, cowl_R * 0.38, 0.04, 0.50, 14, "F_Spinner")
    # Rotate spinner to point along Y
    spinner.rotation_euler = (math.radians(90), 0, 0)
    parts.append(spinner)
    mat_map.append((spinner, "cowling"))
    
    prop = make_propeller(0, hy + 0.55, 0, radius=2.0, blades=3, blade_width=0.22, name="F_Prop")
    parts.append(prop)
    mat_map.append((prop, "prop"))
    
    # --- INVERTED GULL WING (the defining feature!) ---
    # Inner wing angles DOWN 7°, then outer wing angles UP 3°
    for side in ['right', 'left']:
        sign = 1.0 if side == 'right' else -1.0
        
        # Inner wing: short, angled DOWN (gull dip) — 1.8m span
        inner = make_wing(
            root_pos=(0, 0.3, -0.10),
            span=1.8, root_chord=2.2, tip_chord=1.8,
            thickness=0.14, sweep=0.2, dihedral=-7.0,
            side=side, name=f"F_InnerWing_{side}"
        )
        parts.append(inner)
        mat_map.append((inner, "wing"))
        
        # Outer wing: long, angled UP — 4.45m span
        outer_x = sign * 1.8
        outer_z = -0.10 - 1.8 * math.sin(math.radians(7))  # Drop from inner section
        outer = make_wing(
            root_pos=(outer_x, 0.2, outer_z),
            span=4.45, root_chord=1.8, tip_chord=0.8,
            thickness=0.12, sweep=0.5, dihedral=3.0,
            side=side, name=f"F_OuterWing_{side}"
        )
        parts.append(outer)
        mat_map.append((outer, "wing"))
    
    # --- TAIL SURFACES ---
    tail_y = -hy + 0.8
    # Vertical stabilizer — tall
    vfin = make_tail_surface((0, tail_y + 0.3, 0.20), span=1.5, chord=1.2,
                              thickness=0.04, vertical=True, name="F_VTail")
    parts.append(vfin)
    mat_map.append((vfin, "tail"))
    
    # Horizontal stabilizers
    for sign in [1.0, -1.0]:
        htail = make_tail_surface((0, tail_y, 0.08), span=sign * 2.0, chord=0.9,
                                   thickness=0.03, vertical=False, name=f"F_HTail_{sign}")
        parts.append(htail)
        mat_map.append((htail, "tail"))
    
    # --- BUBBLE CANOPY ---
    canopy = make_canopy(0, -0.3, max_R * 0.80, length=1.6, width=0.68, height=0.48,
                          style='bubble', name="F_Canopy")
    parts.append(canopy)
    mat_map.append((canopy, "canopy"))
    
    # --- WING GUNS (6x .50 cal Browning M2) ---
    for side_sign in [1.0, -1.0]:
        for gi, gun_x_off in enumerate([2.0, 2.8, 3.6]):
            gun = make_cylinder(
                side_sign * gun_x_off, 0.8, -0.20 - gun_x_off * math.sin(math.radians(3)),
                0.02, 0.6, 6, f"F_Gun_{side_sign}_{gi}"
            )
            gun.rotation_euler = (math.radians(90), 0, 0)
            parts.append(gun)
            mat_map.append((gun, "gear"))
    
    # --- TAIL HOOK ---
    hook = make_cylinder(0, -hy + 0.3, -0.12, 0.02, 0.5, 6, "F_TailHook")
    hook.rotation_euler = (math.radians(70), 0, 0)
    parts.append(hook)
    mat_map.append((hook, "gear"))
    
    # --- ENGINE EXHAUST STACKS (6 per side, visible detail) ---
    for side_s in [-1.0, 1.0]:
        for ei in range(6):
            ey = 2.5 + ei * 0.35
            ex = side_s * (cowl_R + 0.03)
            exhaust = make_cylinder(ex, ey, 0, 0.025, 0.12, 8, f"F_Exhaust_{side_s}_{ei}")
            exhaust.rotation_euler = (0, 0, math.radians(side_s * 90))
            parts.append(exhaust)
            mat_map.append((exhaust, "cowling"))
    
    # --- COWL FLAPS (ring of detail around cowl lip) ---
    for ci in range(12):
        ang = 2 * math.pi * ci / 12
        fx = math.cos(ang) * cowl_R * 0.88
        fz = math.sin(ang) * cowl_R * 0.88
        flap = make_box(fx, hy - 0.15, fz, 0.06, 0.12, 0.03, f"F_CowlFlap_{ci}")
        parts.append(flap)
        mat_map.append((flap, "cowling"))
    
    return parts, mat_map


# ============================================================
#  DIVE BOMBER — SBD DAUNTLESS
#  Blueprint: L=10.09m, W=12.65m, H=4.14m
#  Key: WIDE STRAIGHT WINGS (wingspan > length!), tandem greenhouse
#       canopy, fixed landing gear with big wheel fairings,
#       centerline bomb rack, perforated dive flaps
# ============================================================
def build_dive_bomber():
    """SBD Dauntless — the wide-winged dive bomber with fixed gear."""
    parts = []
    mat_map = []
    
    L = 10.09
    W = 12.65   # Wider than it is long!
    hy = L / 2
    cowl_R = 0.55   # R-1820 is 1.17m diameter
    max_R = 0.58    # Compact body to emphasize wing dominance
    
    # --- FUSELAGE ---
    # Short, rounded body
    profile = [
        (-hy,         0.04),
        (-hy + 0.7,   0.16),
        (-hy + 1.5,   max_R * 0.45),
        (-hy + 2.5,   max_R * 0.75),
        (-1.0,        max_R * 0.90),
        (-0.3,        max_R),          # Max width
        (0.5,         max_R * 0.95),
        (1.5,         max_R * 0.85),
        (2.5,         cowl_R + 0.02),
        (hy - 1.0,    cowl_R),
        (hy - 0.3,    cowl_R * 0.90),
        (hy,          cowl_R * 0.65),
    ]
    fuse = make_lathe(0, 0, 0, profile, segs=36, name="D_Fuselage")
    parts.append(fuse)
    mat_map.append((fuse, "fuselage"))
    
    # --- COWLING ---
    cowl_profile = [
        (2.2,         cowl_R + 0.02),
        (3.0,         cowl_R + 0.03),
        (hy - 0.8,    cowl_R + 0.02),
        (hy - 0.2,    cowl_R * 0.92),
        (hy + 0.05,   cowl_R * 0.68),
    ]
    cowl = make_lathe(0, 0, 0, cowl_profile, segs=36, name="D_Cowling")
    parts.append(cowl)
    mat_map.append((cowl, "cowling"))
    
    # --- SPINNER + PROPELLER ---
    spinner = make_cone(0, hy + 0.18, 0, cowl_R * 0.32, 0.03, 0.36, 12, "D_Spinner")
    spinner.rotation_euler = (math.radians(90), 0, 0)
    parts.append(spinner)
    mat_map.append((spinner, "cowling"))
    
    prop = make_propeller(0, hy + 0.38, 0, radius=1.56, blades=3, blade_width=0.16, name="D_Prop")
    parts.append(prop)
    mat_map.append((prop, "prop"))
    
    # --- WIDE STRAIGHT WINGS (the defining feature!) ---
    # Wing span is WIDER than fuselage length — 6.3m per side
    half_span = W / 2
    for side in ['right', 'left']:
        wing = make_wing(
            root_pos=(0, 0.2, -0.08),
            span=half_span, root_chord=2.6, tip_chord=1.3,
            thickness=0.14, sweep=0.0, dihedral=5.0,
            side=side, name=f"D_Wing_{side}"
        )
        parts.append(wing)
        mat_map.append((wing, "wing"))
    
    # --- TANDEM GREENHOUSE CANOPY (pilot + rear gunner) ---
    # Pilot canopy (forward, slightly raised)
    pilot_canopy = make_canopy(0, 0.3, max_R * 0.75, length=1.1, width=0.55,
                                height=0.40, style='bubble', name="D_PilotCanopy")
    parts.append(pilot_canopy)
    mat_map.append((pilot_canopy, "canopy"))
    
    # Rear gunner canopy (greenhouse style, longer)
    gunner_canopy = make_canopy(0, -1.2, max_R * 0.68, length=1.8, width=0.50,
                                 height=0.35, style='greenhouse', name="D_GunnerCanopy")
    parts.append(gunner_canopy)
    mat_map.append((gunner_canopy, "canopy"))
    
    # --- CENTERLINE BOMB (1000lb under fuselage) ---
    bomb = make_lathe(0, 0.2, -max_R - 0.20, [
        (-0.7, 0.03), (-0.4, 0.12), (0.0, 0.15), (0.3, 0.13), (0.6, 0.04), (0.7, 0.02)
    ], segs=10, name="D_Bomb")
    parts.append(bomb)
    mat_map.append((bomb, "ordnance"))
    
    # Bomb rack / sway brace
    rack = make_box(0, 0.2, -max_R - 0.05, 0.04, 0.4, 0.12, "D_BombRack")
    parts.append(rack)
    mat_map.append((rack, "gear"))
    
    # --- FIXED LANDING GEAR WITH WHEEL FAIRINGS ---
    # This is a major visual identifier for the Dauntless
    for sign in [-1.0, 1.0]:
        # Landing gear strut (thick, visible)
        strut = make_cylinder(sign * 0.75, 0.8, -0.30, 0.04, 0.60, 8, f"D_GearStrut_{sign}")
        strut.rotation_euler = (math.radians(15), 0, math.radians(sign * 5))
        parts.append(strut)
        mat_map.append((strut, "gear"))
        
        # Big wheel fairing (ovoid shape — very distinctive)
        fairing = make_lathe(sign * 0.80, 0.80, -0.78, [
            (-0.30, 0.02), (-0.20, 0.10), (-0.05, 0.16), (0.10, 0.14), (0.25, 0.06), (0.30, 0.02)
        ], segs=10, name=f"D_WheelFairing_{sign}")
        parts.append(fairing)
        mat_map.append((fairing, "fuselage"))
    
    # --- TAIL SURFACES ---
    tail_y = -hy + 0.8
    # Large rounded vertical fin
    vfin = make_tail_surface((0, tail_y + 0.2, 0.15), span=1.2, chord=1.0,
                              thickness=0.04, vertical=True, name="D_VTail")
    parts.append(vfin)
    mat_map.append((vfin, "tail"))
    
    for sign in [1.0, -1.0]:
        htail = make_tail_surface((0, tail_y, 0.04), span=sign * 1.8, chord=0.7,
                                   thickness=0.03, vertical=False, name=f"D_HTail_{sign}")
        parts.append(htail)
        mat_map.append((htail, "tail"))
    
    # --- OIL COOLER SCOOP (under cowling) ---
    scoop = make_box(0, 2.5, -cowl_R - 0.08, 0.15, 0.4, 0.10, "D_OilCooler")
    parts.append(scoop)
    mat_map.append((scoop, "cowling"))
    
    # --- ARRESTING HOOK ---
    hook = make_cylinder(0, -hy + 0.3, -0.10, 0.02, 0.45, 6, "D_TailHook")
    hook.rotation_euler = (math.radians(70), 0, 0)
    parts.append(hook)
    mat_map.append((hook, "gear"))
    
    # --- PERFORATED DIVE BRAKE PANELS (unique to Dauntless!) ---
    for side_s in [-1.0, 1.0]:
        for di in range(4):
            dy = -0.5 + di * 0.4
            brake = make_box(side_s * (3.0 + di * 0.8), dy, -0.15, 0.02, 0.35, 0.18, f"D_DiveBrake_{side_s}_{di}")
            parts.append(brake)
            mat_map.append((brake, "gear"))
    
    # --- ENGINE EXHAUST STACKS ---
    for side_s in [-1.0, 1.0]:
        for ei in range(5):
            ey = 2.8 + ei * 0.30
            ex = side_s * (cowl_R + 0.03)
            exhaust = make_cylinder(ex, ey, 0, 0.022, 0.10, 8, f"D_Exhaust_{side_s}_{ei}")
            exhaust.rotation_euler = (0, 0, math.radians(side_s * 90))
            parts.append(exhaust)
            mat_map.append((exhaust, "cowling"))
    
    # --- TAIL WHEEL ---
    tailwheel = make_cylinder(0, -hy + 0.2, -0.12, 0.05, 0.04, 8, "D_TailWheel")
    tailwheel.rotation_euler = (math.radians(90), 0, 0)
    parts.append(tailwheel)
    mat_map.append((tailwheel, "gear"))
    
    return parts, mat_map


# ============================================================
#  TORPEDO BOMBER — TBF AVENGER
#  Blueprint: L=12.48m, W=16.51m, H=4.70m
#  Key: FAT DEEP FUSELAGE with torpedo bay belly bulge,
#       dorsal ball turret, Mk 13 torpedo slung underneath,
#       largest of all three, folding wings
# ============================================================
def build_torpedo_bomber():
    """TBF Avenger — the fat torpedo bomber with turret."""
    parts = []
    mat_map = []
    
    L = 12.48   # Longest aircraft
    W = 16.51   # Widest wingspan
    hy = L / 2
    cowl_R = 0.72   # R-2600 is 1.38m diameter
    max_R = 1.05    # FAT — 50% wider than fighter!
    
    # --- FUSELAGE ---
    # Deep egg-shaped fuselage — the "pregnant belly" torpedo bay
    profile = [
        (-hy,         0.04),
        (-hy + 1.0,   0.20),
        (-hy + 2.0,   max_R * 0.40),
        (-hy + 3.5,   max_R * 0.65),
        (-2.0,        max_R * 0.82),
        (-0.8,        max_R * 0.95),
        (0.0,         max_R),          # Widest — torpedo bay
        (0.8,         max_R * 0.98),
        (1.8,         max_R * 0.88),
        (3.0,         max_R * 0.75),
        (4.0,         cowl_R + 0.05),
        (hy - 1.5,    cowl_R),
        (hy - 0.5,    cowl_R * 0.95),
        (hy,          cowl_R * 0.72),
    ]
    fuse = make_egg_lathe(0, 0, 0, profile, segs=40,
                           width_scale=0.95, depth_scale=1.10,
                           name="T_Fuselage")
    parts.append(fuse)
    mat_map.append((fuse, "fuselage"))
    
    # --- COWLING ---
    cowl_profile = [
        (3.5,         cowl_R + 0.02),
        (4.2,         cowl_R + 0.04),
        (hy - 1.2,    cowl_R + 0.03),
        (hy - 0.3,    cowl_R * 0.96),
        (hy + 0.05,   cowl_R * 0.74),
    ]
    cowl = make_lathe(0, 0, 0, cowl_profile, segs=40, name="T_Cowling")
    parts.append(cowl)
    mat_map.append((cowl, "cowling"))
    
    # --- SPINNER + PROPELLER ---
    spinner = make_cone(0, hy + 0.22, 0, cowl_R * 0.35, 0.04, 0.45, 14, "T_Spinner")
    spinner.rotation_euler = (math.radians(90), 0, 0)
    parts.append(spinner)
    mat_map.append((spinner, "cowling"))
    
    prop = make_propeller(0, hy + 0.50, 0, radius=1.95, blades=3, blade_width=0.20, name="T_Prop")
    parts.append(prop)
    mat_map.append((prop, "prop"))
    
    # --- WINGS (widest span — 16.5m, with fold line visible) ---
    half_span = W / 2
    for side in ['right', 'left']:
        sign = 1.0 if side == 'right' else -1.0
        
        # Inner wing (to fold line ~3.5m)
        inner = make_wing(
            root_pos=(0, 0.5, -0.12),
            span=3.5, root_chord=3.2, tip_chord=2.4,
            thickness=0.16, sweep=1.0, dihedral=2.0,
            side=side, name=f"T_InnerWing_{side}"
        )
        parts.append(inner)
        mat_map.append((inner, "wing"))
        
        # Outer wing (fold line to tip)
        outer_span = half_span - 3.5
        outer_x = sign * 3.5
        outer = make_wing(
            root_pos=(outer_x, 0.4, -0.12 + 3.5 * math.sin(math.radians(2))),
            span=outer_span, root_chord=2.4, tip_chord=1.1,
            thickness=0.14, sweep=1.5, dihedral=3.0,
            side=side, name=f"T_OuterWing_{side}"
        )
        parts.append(outer)
        mat_map.append((outer, "wing"))
        
        # Wing fold hinge line (visible strip)
        hinge = make_box(sign * 3.5, 0.4, -0.05, 0.06, 2.4, 0.04, f"T_Hinge_{side}")
        parts.append(hinge)
        mat_map.append((hinge, "gear"))
    
    # --- GREENHOUSE CANOPY (3-seat: pilot, bombardier, radio operator) ---
    pilot_canopy = make_canopy(0, 0.5, max_R * 0.62, length=1.6, width=0.72,
                                height=0.50, style='bubble', name="T_PilotCanopy")
    parts.append(pilot_canopy)
    mat_map.append((pilot_canopy, "canopy"))
    
    observer_canopy = make_canopy(0, -1.0, max_R * 0.55, length=2.0, width=0.66,
                                   height=0.42, style='greenhouse', name="T_ObserverCanopy")
    parts.append(observer_canopy)
    mat_map.append((observer_canopy, "canopy"))
    
    # --- DORSAL BALL TURRET (unique visual identifier!) ---
    # Turret base ring
    turret_base = make_cylinder(0, -2.5, max_R * 0.55, 0.40, 0.15, 16, "T_TurretBase")
    turret_base.rotation_euler = (math.radians(90), 0, 0)
    parts.append(turret_base)
    mat_map.append((turret_base, "turret"))
    
    # Turret dome (hemisphere)
    turret_dome = make_canopy(0, -2.5, max_R * 0.63, length=0.65, width=0.70,
                               height=0.35, style='bubble', name="T_TurretDome")
    parts.append(turret_dome)
    mat_map.append((turret_dome, "turret"))
    
    # Turret gun barrel (.50 cal)
    gun = make_cylinder(0, -2.5, max_R * 0.95, 0.025, 0.60, 6, "T_TurretGun")
    parts.append(gun)
    mat_map.append((gun, "gear"))
    
    # --- MK 13 AERIAL TORPEDO (slung under belly — huge visual feature) ---
    torpedo = make_lathe(0, 0.0, -max_R - 0.22, [
        (-2.2, 0.02),   # tail
        (-1.8, 0.08),
        (-1.2, 0.18),
        (-0.5, 0.23),   # warhead body
        (0.3,  0.23),
        (1.0,  0.22),
        (1.8,  0.15),
        (2.1,  0.06),
        (2.2,  0.02),   # nose
    ], segs=12, name="T_Torpedo")
    parts.append(torpedo)
    mat_map.append((torpedo, "torpedo"))
    
    # Torpedo fins (4 tail fins)
    for ang in [0, 90, 180, 270]:
        for fin_angle in [ang]:
            fin_r = math.radians(fin_angle)
            fx = math.cos(fin_r) * 0.18
            fz = math.sin(fin_r) * 0.18
            fin = make_box(fx, -2.0, -max_R - 0.22 + fz, 0.12, 0.20, 0.02, f"T_TorpFin_{ang}")
            if ang in [0, 180]:
                fin.rotation_euler = (0, 0, math.radians(90))
            parts.append(fin)
            mat_map.append((fin, "torpedo"))
    
    # Torpedo rack
    for sign in [-1.0, 1.0]:
        rack = make_cylinder(sign * 0.15, 0.0, -max_R - 0.05, 0.02, 0.18, 6, f"T_TorpRack_{sign}")
        parts.append(rack)
        mat_map.append((rack, "gear"))
    
    # --- TAIL SURFACES ---
    tail_y = -hy + 1.0
    # Tallest vertical fin of all three
    vfin = make_tail_surface((0, tail_y + 0.3, 0.15), span=1.8, chord=1.3,
                              thickness=0.05, vertical=True, name="T_VTail")
    parts.append(vfin)
    mat_map.append((vfin, "tail"))
    
    for sign in [1.0, -1.0]:
        htail = make_tail_surface((0, tail_y, 0.06), span=sign * 2.4, chord=1.0,
                                   thickness=0.03, vertical=False, name=f"T_HTail_{sign}")
        parts.append(htail)
        mat_map.append((htail, "tail"))
    
    # --- RETRACTABLE LANDING GEAR (partially visible) ---
    for sign in [-1.0, 1.0]:
        gear = make_cylinder(sign * 1.2, 1.5, -0.50, 0.035, 0.45, 8, f"T_Gear_{sign}")
        gear.rotation_euler = (math.radians(10), 0, 0)
        parts.append(gear)
        mat_map.append((gear, "gear"))
    
    # --- WING GUNS (.50 cal, one per wing) ---
    for sign in [-1.0, 1.0]:
        gun = make_cylinder(sign * 3.0, 1.0, -0.18, 0.02, 0.55, 6, f"T_WingGun_{sign}")
        gun.rotation_euler = (math.radians(90), 0, 0)
        parts.append(gun)
        mat_map.append((gun, "gear"))
    
    # --- ENGINE EXHAUST STACKS (7 per side — 14 cylinder engine) ---
    for side_s in [-1.0, 1.0]:
        for ei in range(7):
            ey = 4.0 + ei * 0.30
            ex = side_s * (cowl_R + 0.03)
            exhaust = make_cylinder(ex, ey, 0, 0.025, 0.13, 8, f"T_Exhaust_{side_s}_{ei}")
            exhaust.rotation_euler = (0, 0, math.radians(side_s * 90))
            parts.append(exhaust)
            mat_map.append((exhaust, "cowling"))
    
    # --- ANTENNA MAST ---
    mast = make_cylinder(0, -1.5, max_R * 0.90, 0.01, 0.50, 4, "T_Mast")
    parts.append(mast)
    mat_map.append((mast, "gear"))
    
    # --- BELLY FAIRING (torpedo bay doors) ---
    fairing = make_box(0, 0.0, -max_R - 0.05, 0.50, 2.5, 0.04, "T_BellyFairing")
    parts.append(fairing)
    mat_map.append((fairing, "fuselage"))
    
    return parts, mat_map


# ============================================================
#  MAIN — EXPORT ALL 3 AIRCRAFT
# ============================================================
def main():
    output_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                              '..', '..', 'src', 'Games', 'MaritimeGame', 'Assets', 'Models')
    os.makedirs(output_dir, exist_ok=True)
    
    aircraft = [
        ("aircraft_fighter_v8", build_fighter),
        ("aircraft_bomber_v8", build_dive_bomber),
        ("aircraft_torpedo_bomber_v8", build_torpedo_bomber),
    ]
    
    for name, builder in aircraft:
        clear_scene()
        create_all_materials()
        
        print(f"\n{'='*60}")
        print(f"  Building: {name}")
        print(f"{'='*60}")
        
        parts, mat_map = builder()
        finalize_and_export(parts, mat_map, name, output_dir)
    
    print(f"\n✅ All 3 aircraft models exported to: {output_dir}")
    print("SCULPTOR_EXPORT_OK")

if __name__ == "__main__":
    main()
