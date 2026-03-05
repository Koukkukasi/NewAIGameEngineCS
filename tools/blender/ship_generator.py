"""
V3 Ship Generator — WW2 Blueprint-Accurate Naval Models
All geometry via bmesh/from_pydata (no bpy.ops primitives)
Multi-material zones: hull/deck/superstructure/waterline/funnels
Turrets baked into GLB | Propellers & Rudders | Bridge windows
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

def create_procedural_texture(name, type='plank', color1=(0.4, 0.3, 0.2), color2=(0.3, 0.2, 0.1), size=512):
    """V24: Create a tileable procedural texture image for GLB export"""
    if name in bpy.data.images:
        return bpy.data.images[name]
    
    img = bpy.data.images.new(name, width=size, height=size, alpha=False)
    pixels = [0.0] * (size * size * 4)
    
    for y in range(size):
        for x in range(size):
            idx = (y * size + x) * 4
            if type == 'plank':
                # Vertical wood planks
                is_gap = (x % (size // 8)) < 2
                c = color2 if is_gap else color1
                # Add some grain noise
                import random
                noise = random.uniform(0.95, 1.05)
                pixels[idx:idx+3] = [c[0]*noise, c[1]*noise, c[2]*noise]
            elif type == 'plate':
                # Steel plates with rivets
                is_edge = (x % (size // 4)) < 4 or (y % (size // 4)) < 4
                is_rivet = (x % (size // 8)) < 12 and (y % (size // 8)) < 12 and not is_edge
                c = color2 if is_rivet else (color2 if is_edge else color1)
                pixels[idx:idx+3] = [c[0], c[1], c[2]]
            pixels[idx+3] = 1.0
            
    img.pixels = pixels
    img.pack()
    return img

def create_material(name, base_color, metallic=0.4, roughness=0.65, texture_type=None):
    """PBR material with procedural texture support"""
    # Force-recreate materials to pick up color changes
    if name in bpy.data.materials:
        bpy.data.materials.remove(bpy.data.materials[name])
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    tree = mat.node_tree
    nodes.clear()
    
    node_bsdf = nodes.new(type='ShaderNodeBsdfPrincipled')
    node_output = nodes.new(type='ShaderNodeOutputMaterial')
    tree.links.new(node_bsdf.outputs['BSDF'], node_output.inputs['Surface'])
    
    if texture_type:
        tex_name = f"tex_{name}"
        c1 = base_color[:3]
        c2 = [c*0.7 for c in c1]
        img = create_procedural_texture(tex_name, type=texture_type, color1=c1, color2=c2)
        
        node_tex = nodes.new(type='ShaderNodeTexImage')
        node_tex.image = img
        tree.links.new(node_tex.outputs['Color'], node_bsdf.inputs['Base Color'])
        
        # Add mapping for tiling
        node_coord = nodes.new(type='ShaderNodeTexCoord')
        node_mapping = nodes.new(type='ShaderNodeMapping')
        node_mapping.inputs['Scale'].default_value = (4, 4, 1) if texture_type == 'plank' else (2, 2, 1)
        tree.links.new(node_coord.outputs['UV'], node_mapping.inputs['Vector'])
        tree.links.new(node_mapping.outputs['Vector'], node_tex.inputs['Vector'])
    else:
        node_bsdf.inputs['Base Color'].default_value = base_color
        
    node_bsdf.inputs['Roughness'].default_value = roughness
    node_bsdf.inputs['Metallic'].default_value = metallic
    return mat

def join_objects(objs, name):
    if not objs:
        return None
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    # Apply all transforms (rotation, scale) before joining
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    # CRITICAL: Apply all modifiers and ensure UVs exist
    for o in objs:
        bpy.context.view_layer.objects.active = o
        # Ensure UV map exists for joining
        if not o.data.uv_layers:
            o.data.uv_layers.new(name="UVMap")
        for mod in list(o.modifiers):
            try:
                bpy.ops.object.modifier_apply(modifier=mod.name)
            except:
                try: o.modifiers.remove(mod)
                except: pass
    # Re-select all for join
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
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

def add_beveled_box(cx, cy, cz, sx, sy, sz, bevel_width=0.3, bevel_segs=3):
    """Create box with Bevel modifier for rounded edges — use for superstructure"""
    obj = add_box(cx, cy, cz, sx, sy, sz)
    mod = obj.modifiers.new(name="Bevel", type='BEVEL')
    mod.width = min(bevel_width, min(sx, sy, sz) * 0.4)  # Clamp to avoid over-beveling
    mod.segments = bevel_segs
    mod.limit_method = 'ANGLE'
    mod.angle_limit = math.radians(60)
    return obj

def add_cyl(cx, cy, cz, radius, height, segs=64):
    """V13: Increased segments to 64 for smooth curves"""
    verts = []
    faces = []
    hz = height / 2
    for ring in range(2):
        z = cz - hz + ring * height
        for i in range(segs):
            a = 2 * math.pi * i / segs
            verts.append((cx + math.cos(a)*radius, cy + math.sin(a)*radius, z))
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
    mesh = bpy.data.meshes.new("Cyl")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = _link(mesh, "Cyl")
    # V13: Explicitly set mesh to smooth shading immediately
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def add_cyl_y(cx, cy, cz, radius, length, segs=64, elev_deg=0):
    """V13: Smooth Y-axis cylinder for barrels/torpedoes"""
    verts = []
    faces = []
    hy = length / 2
    elev = math.radians(elev_deg)
    cos_e = math.cos(elev)
    sin_e = math.sin(elev)
    for ring in range(2):
        y_local = -hy + ring * length
        y_world = cy + y_local * cos_e
        z_world = cz + y_local * sin_e
        for i in range(segs):
            a = 2 * math.pi * i / segs
            dx = math.cos(a) * radius
            dz = math.sin(a) * radius
            verts.append((cx + dx, y_world - dz * sin_e, z_world + dz * cos_e))
    bi = len(verts); verts.append((cx, cy - hy * cos_e, cz - hy * sin_e))
    ti = len(verts); verts.append((cx, cy + hy * cos_e, cz + hy * sin_e))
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
    obj = _link(mesh, "CylY")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def add_cone(cx, cy, cz, r1, r2, height, segs=64):
    """V13: Smooth cone for funnel caps and masts"""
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
    obj = _link(mesh, "Cone")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

def add_cone_y(cx, cy, cz, r_front, r_back, length, segs=24):
    """Y-axis cone: r_front at cy+length/2, r_back at cy-length/2.
    Used for aircraft cowling-to-fuselage transitions."""
    verts = []
    faces = []
    hy = length / 2
    for ring, r in enumerate([r_back, r_front]):
        y = cy - hy + ring * length
        for i in range(segs):
            a = 2 * math.pi * i / segs
            verts.append((cx + math.cos(a)*r, y, cz + math.sin(a)*r))
    bi = len(verts); verts.append((cx, cy - hy, cz))
    ti = len(verts); verts.append((cx, cy + hy, cz))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((i, j, segs+j, segs+i))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((bi, j, i))
    for i in range(segs):
        j = (i+1) % segs
        faces.append((ti, segs+i, segs+j))
    mesh = bpy.data.meshes.new("ConeY")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = _link(mesh, "ConeY")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

# ============================================================
#  AIRCRAFT-SPECIFIC PRIMITIVES — Smooth curved geometry
# ============================================================

def add_fuselage(cx, cy, cz, length, radius, nose_taper=0.3, tail_taper=0.5, segs=24, rings=12):
    """Create a streamlined fuselage along Y-axis.
    nose_taper/tail_taper: 0=blunt, 1=sharp point.
    Generates smooth cross-section rings with varying radius."""
    verts = []
    faces = []
    hy = length / 2

    # Generate cross-section rings along Y axis
    for ri in range(rings + 1):
        t = ri / rings  # 0..1 along length
        y = cy - hy + t * length

        # Radius profile: bulges in middle, tapers at nose/tail
        if t < 0.3:
            # Nose section — taper from point to full radius
            nt = t / 0.3
            r = radius * (1.0 - nose_taper + nose_taper * math.sin(nt * math.pi / 2))
        elif t > 0.7:
            # Tail section — taper from full radius to point
            tt = (t - 0.7) / 0.3
            r = radius * (1.0 - tail_taper * math.sin(tt * math.pi / 2))
        else:
            r = radius

        r = max(r, 0.01)  # Prevent zero radius

        for si in range(segs):
            a = 2 * math.pi * si / segs
            verts.append((cx + math.cos(a) * r, y, cz + math.sin(a) * r))

    # Side faces between rings
    for ri in range(rings):
        for si in range(segs):
            sn = (si + 1) % segs
            a = ri * segs + si
            b = ri * segs + sn
            c = (ri + 1) * segs + sn
            d = (ri + 1) * segs + si
            faces.append((a, b, c, d))

    # Cap nose and tail
    nose_center = len(verts)
    verts.append((cx, cy - hy, cz))
    tail_center = len(verts)
    verts.append((cx, cy + hy, cz))
    for si in range(segs):
        sn = (si + 1) % segs
        faces.append((nose_center, sn, si))
        faces.append((tail_center, rings * segs + si, rings * segs + sn))

    mesh = bpy.data.meshes.new("Fuselage")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = _link(mesh, "Fuselage")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj


def add_wing(cx, cy, cz, span, root_chord, tip_chord=None, thickness=0.08,
             sweep=0.0, dihedral=0.0, side='right'):
    """Create a wing panel. span=half-wingspan.
    root_chord/tip_chord=length at root/tip. thickness=fraction of chord.
    sweep=angle in degrees. dihedral=angle in degrees. side='right'/'left'."""
    if tip_chord is None:
        tip_chord = root_chord * 0.6

    sweep_rad = math.radians(sweep)
    dih_rad = math.radians(dihedral)
    sign = 1 if side == 'right' else -1

    verts = []
    faces = []
    n_span = 6  # spanwise sections

    for i in range(n_span + 1):
        t = i / n_span
        x_off = cx + sign * t * span
        z_off = cz + t * span * math.sin(dih_rad)
        y_off = cy + t * span * math.sin(sweep_rad)
        chord = root_chord + t * (tip_chord - root_chord)
        th = chord * thickness

        # Airfoil cross-section (simplified 6-point)
        # Leading edge, top surface, trailing edge, bottom surface
        pts = [
            (x_off, y_off + chord / 2, z_off),                    # Leading edge
            (x_off, y_off + chord / 4, z_off + th / 2),           # Top front
            (x_off, y_off - chord / 4, z_off + th / 3),           # Top rear
            (x_off, y_off - chord / 2, z_off),                    # Trailing edge
            (x_off, y_off - chord / 4, z_off - th / 3),           # Bottom rear
            (x_off, y_off + chord / 4, z_off - th / 2),           # Bottom front
        ]
        base = len(verts)
        verts.extend(pts)

        if i > 0:
            prev_base = base - 6
            n_pts = 6
            for j in range(n_pts):
                jn = (j + 1) % n_pts
                faces.append((prev_base + j, prev_base + jn,
                              base + jn, base + j))

    # Cap root and tip
    root_base = 0
    tip_base = n_span * 6
    faces.append((root_base, root_base + 1, root_base + 2, root_base + 3))
    faces.append((root_base, root_base + 3, root_base + 4, root_base + 5))
    faces.append((tip_base, tip_base + 1, tip_base + 2, tip_base + 3))
    faces.append((tip_base, tip_base + 3, tip_base + 4, tip_base + 5))

    mesh = bpy.data.meshes.new("Wing")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = _link(mesh, "Wing")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj


def add_propeller(cx, cy, cz, radius, blades=3, hub_radius=0.15):
    """Create a propeller with twisted blades at (cx,cy,cz).
    Propeller disc faces along Y-axis."""
    verts = []
    faces = []

    # Hub (short cylinder)
    hub_len = hub_radius * 2
    hub_segs = 12
    for ring in range(2):
        y = cy - hub_len / 2 + ring * hub_len
        for i in range(hub_segs):
            a = 2 * math.pi * i / hub_segs
            verts.append((cx + math.cos(a) * hub_radius, y, cz + math.sin(a) * hub_radius))
    for i in range(hub_segs):
        j = (i + 1) % hub_segs
        faces.append((i, j, hub_segs + j, hub_segs + i))

    # Blades
    for b in range(blades):
        blade_angle = 2 * math.pi * b / blades
        cos_b = math.cos(blade_angle)
        sin_b = math.sin(blade_angle)

        # Blade profile: 4 sections from hub to tip
        n_sections = 5
        blade_width = radius * 0.12
        for s in range(n_sections):
            t = s / (n_sections - 1)
            r = hub_radius + t * (radius - hub_radius)
            w = blade_width * (1.0 - 0.5 * t)  # Narrower at tip
            twist = 0.3 * (1.0 - t)  # More twist at root

            # Blade position
            bx = cx + cos_b * r
            bz = cz + sin_b * r
            # Leading/trailing edge offsets (twisted)
            dy_lead = w * math.cos(twist)
            dz_lead = w * math.sin(twist)

            base = len(verts)
            verts.append((bx, cy + dy_lead, bz + dz_lead))   # Leading edge
            verts.append((bx, cy - dy_lead, bz - dz_lead))   # Trailing edge

            if s > 0:
                prev = base - 2
                faces.append((prev, prev + 1, base + 1, base))

    mesh = bpy.data.meshes.new("Propeller")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = _link(mesh, "Propeller")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj


def add_canopy(cx, cy, cz, length, width, height, style='bubble'):
    """Create a canopy shape. style='bubble' or 'greenhouse'.
    Sits on top of fuselage, curved top surface."""
    verts = []
    faces = []
    hy = length / 2
    n_long = 8  # lengthwise sections
    n_circ = 8  # circumferential (half-circle, top only)

    for li in range(n_long + 1):
        t = li / n_long
        y = cy - hy + t * length

        # Width/height profile along length
        if style == 'bubble':
            profile = math.sin(t * math.pi)  # Bulges in middle
        else:  # greenhouse
            profile = 1.0 if 0.1 < t < 0.9 else math.sin(t * math.pi) * 3

        w = width / 2 * max(profile, 0.1)
        h = height * max(profile, 0.1)

        for ci in range(n_circ + 1):
            a = math.pi * ci / n_circ  # 0 to PI (half circle, top side)
            x = cx + math.cos(a) * w
            z = cz + math.sin(a) * h
            verts.append((x, y, z))

    # Side faces
    stride = n_circ + 1
    for li in range(n_long):
        for ci in range(n_circ):
            a = li * stride + ci
            b = a + 1
            c = (li + 1) * stride + ci + 1
            d = (li + 1) * stride + ci
            faces.append((a, b, c, d))

    # Bottom face (flat base)
    for li in range(n_long):
        a = li * stride
        b = li * stride + n_circ
        c = (li + 1) * stride + n_circ
        d = (li + 1) * stride
        faces.append((a, d, c, b))

    mesh = bpy.data.meshes.new("Canopy")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = _link(mesh, "Canopy")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj


def add_tail_surface(cx, cy, cz, span, chord, thickness=0.04, vertical=False):
    """Create a tail stabilizer/rudder surface.
    vertical=True makes it a vertical fin, False for horizontal stabilizer."""
    verts = []
    faces = []
    th = chord * thickness
    n_span = 4

    for i in range(n_span + 1):
        t = i / n_span
        if vertical:
            x_off = cx
            z_off = cz + t * span
            y_off = cy
        else:
            x_off = cx + t * span
            z_off = cz
            y_off = cy

        c = chord * (1.0 - 0.3 * t)  # Taper
        h = th * (1.0 - 0.5 * t)

        # 4-point cross section
        base = len(verts)
        if vertical:
            verts.append((x_off, y_off + c / 2, z_off))          # Leading
            verts.append((x_off + h / 2, y_off, z_off))          # Right
            verts.append((x_off, y_off - c / 2, z_off))          # Trailing
            verts.append((x_off - h / 2, y_off, z_off))          # Left
        else:
            verts.append((x_off, y_off + c / 2, z_off))          # Leading
            verts.append((x_off, y_off, z_off + h / 2))          # Top
            verts.append((x_off, y_off - c / 2, z_off))          # Trailing
            verts.append((x_off, y_off, z_off - h / 2))          # Bottom

        if i > 0:
            prev = base - 4
            for j in range(4):
                jn = (j + 1) % 4
                faces.append((prev + j, prev + jn, base + jn, base + j))

    mesh = bpy.data.meshes.new("TailSurface")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = _link(mesh, "TailSurface")
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj


# ============================================================
#  POST-PROCESSING — Shading, UV, Normals
# ============================================================
def finalize_model(obj):
    """V25: Sharp Geometric Shading — flat faces with auto-smooth for curves only"""
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    # 1. FLAT SHADING BASE — every face gets its own normals (crisp edges)
    bpy.ops.object.shade_flat()
    
    # 2. Auto-smooth ONLY truly curved surfaces (hull curves, cylinders)
    # 25° = only edges between nearly-coplanar faces get smoothed
    try:
        if hasattr(obj.data, "use_auto_smooth"):
            obj.data.use_auto_smooth = True
            obj.data.auto_smooth_angle = math.radians(25)
        
        # Smooth By Angle modifier — tight angle for sharp geometry
        mod = obj.modifiers.new(name="SmoothByAngle", type='SMOOTH_BY_ANGLE')
        mod.angle = math.radians(25)
    except:
        pass

    # 3. UV Unwrap
    try:
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.01)
        bpy.ops.object.mode_set(mode='OBJECT')
    except:
        bpy.ops.object.mode_set(mode='OBJECT')


def get_sheer_at_y(y, length, ship_type):
    """V14: Calculate deck sheer (upward curve) at any longitudinal position y"""
    if ship_type == 'submarine':
        return 0.0
    
    t = (y / length) + 0.5  # 0=stern, 1=bow
    params = HULL_PARAMS.get(ship_type, HULL_PARAMS['destroyer'])
    sheer_bow = params['sheer_bow']
    sheer_stern = params['sheer_stern']
    
    if t > 0.8:
        return sheer_bow * ((t - 0.8) / 0.2) ** 1.5
    elif t < 0.15:
        return sheer_stern * ((0.15 - t) / 0.15) ** 1.5
    return 0.0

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
        sheer = get_sheer_at_y(y, length, ship_type)

        # ── Width profile per ship type ──
        if ship_type == 'battleship':
            # Bismarck: smooth rounded bow, widest at midships
            if t > 0.82:
                bow_t = (t - 0.82) / 0.18
                w_wl = beam * (1.0 - bow_t ** 2.5) * max(0.05, 1.0 - bow_t ** 3.5)
            elif t < 0.10:
                w_wl = beam * (0.55 + 0.45 * (t / 0.10))
            else:
                mid_t = abs(t - 0.50) / 0.50
                w_wl = beam * (1.0 - 0.03 * mid_t * mid_t)
        elif ship_type == 'cruiser':
            # Hipper: smooth rounded bow, moderate taper
            if t > 0.75:
                bow_t = (t - 0.75) / 0.25
                w_wl = beam * (1.0 - bow_t ** 2.5) * max(0.05, 1.0 - bow_t ** 3.5)
            elif t < 0.08:
                w_wl = beam * (0.30 + 0.70 * (t / 0.08))
            else:
                mid_t = abs(t - 0.48) / 0.48
                w_wl = beam * (1.0 - 0.04 * mid_t * mid_t)
        elif ship_type == 'destroyer':
            # Fletcher: flush deck, smooth rounded bow
            if t > 0.65:
                bow_t = (t - 0.65) / 0.35
                w_wl = beam * (1.0 - bow_t ** 2.2) * max(0.05, 1.0 - bow_t ** 3.0)
            elif t < 0.07:
                w_wl = beam * (0.30 + 0.70 * (t / 0.07))
            else:
                w_wl = beam
        elif ship_type == 'torpedo_boat':
            # S-100: fine rounded bow
            if t > 0.45:
                bow_t = (t - 0.45) / 0.55
                w_wl = beam * (1.0 - bow_t ** 2.0) * max(0.04, 1.0 - bow_t ** 2.5)
            elif t < 0.08:
                w_wl = beam * (0.30 + 0.70 * (t / 0.08))
            else:
                w_wl = beam
        elif ship_type == 'carrier':
            # Essex: wide amidships, BLUNT bow (no spike!)
            if t > 0.90:
                bow_t = (t - 0.90) / 0.10
                # Carrier: aggressive clipper bow (V19)
                w_wl = beam * (1.0 - bow_t ** 2.0) * max(0.04, 1.0 - bow_t ** 2.5) 
            elif t < 0.06:
                w_wl = beam * (0.60 + 0.40 * (t / 0.06))
            else:
                w_wl = beam
        elif is_sub:
            # Type VIIC: Extreme Asymmetry (V21)
            if t > 0.5:
                # Bow: Blunt 3.5 Power
                bow_t = (t - 0.5) / 0.5
                w_wl = beam * (1.0 - bow_t ** 3.5) ** 0.5
            else:
                # Stern: Needle 1.1 Power
                stern_t = (0.5 - t) / 0.5
                w_wl = beam * (1.0 - stern_t ** 1.1) ** 0.5
            w_wl = max(w_wl, beam * 0.1)
        else:
            w_wl = beam * 0.8

        # Safety: clamp minimum hull width — V18: No huge wedges (0.05m floor for all)
        min_width = 0.05
        w_wl = max(w_wl, min_width)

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

        # Close bow (cap the last ring) — V17: Zero-area convergence for knife-edge stem
        bow_ring = verts_grid[segments]
        bx = bow_ring[0].co.x # use centerline
        by = bow_ring[0].co.y
        bz = sum(v.co.z for v in bow_ring) / len(bow_ring)
        center_bow = bm.verts.new((0, by, bz)) 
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
    """V15 turret — Rescaled for historical accuracy (Bismarck blueprints).
    Reducing width by 50% and height/barrels for sleek profile.
    """
    objs = []
    # V15: Corrected scaling (using radius where radius is expected)
    t_w = w * 0.12 * scale        # turret half-width (sleeker)
    t_l = w * 0.22 * scale        # turret depth (slightly longer)
    t_h = 3.2 * scale             # housing height (lower profile)
    barbette_r = t_w * 0.95       # Barbette matches turret width
    barbette_h = 2.0 * scale if not elevated else 4.5 * scale

    # Barbette (armored cylinder)
    sheer_off = get_sheer_at_y(y_pos, l, ship_type)
    o = add_cyl(0, y_pos, sheer_off + barbette_h/2, barbette_r, barbette_h, 64)
    o.name = "Turret_barbette"; objs.append(o)
    turret_z = sheer_off + barbette_h + t_h/2

    # Main housing — beveled box
    # V15: add_beveled_box sx argument is half-extent
    o = add_beveled_box(0, y_pos, turret_z, t_w, t_l/2, t_h/2, bevel_width=0.3*scale, bevel_segs=3)
    o.name = "Turret_housing"; objs.append(o)
    
    # Curved front armor plate
    front_y = y_pos + t_l * 0.45
    o = add_cyl(0, front_y, turret_z, t_w * 0.95, t_h * 0.9, 32)
    o.name = "Turret_armor"; objs.append(o)
    
    # Rear bustle
    o = add_beveled_box(0, y_pos - t_l*0.42, turret_z + t_h*0.05,
                                t_w*0.9, t_l*0.15, t_h*0.4, bevel_width=0.2*scale)
    o.name = "Turret_bustle"; objs.append(o)
    
    # Roof plate
    o = add_box(0, y_pos, turret_z + t_h*0.45, t_w*0.95, t_l*0.48, t_h*0.05)
    o.name = "Turret_roof"; objs.append(o)

    # Gun barrels — V16: COMPACT HEAVY GUNS (12m vs 18m)
    barrel_len = 12.0 * scale * (l / 251.0)
    barrel_r = 0.42 * scale        
    spacing = t_w * 0.7
    gn_z = turret_z + t_h * 0.02
    for b in range(barrels):
        x_off = (b - (barrels-1)/2.0) * spacing
        # Main barrel
        o = add_cyl_y(x_off, y_pos + t_l*0.45 + barrel_len/2, gn_z,
                              barrel_r, barrel_len, 32, elev_deg=5)
        o.name = "Gun_barrel"; objs.append(o)
        # Blast bag
        o = add_cyl_y(x_off, y_pos + t_l*0.42, gn_z,
                              barrel_r*1.8, barrel_len*0.10, 16, elev_deg=5)
        o.name = "Gun_blastbag"; objs.append(o)
    return objs

def create_aa_tub(x, y, z, beam):
    objs = []
    o = add_cyl(x, y, z, beam*0.04, beam*0.02, 8)
    o.name = "Gun_aa_tub"; objs.append(o)
    for s in [-1, 1]:
        o = add_cyl_y(x + s*beam*0.015, y + beam*0.03, z + beam*0.01, beam*0.004, beam*0.06, 6, elev_deg=15)
        o.name = "Gun_aa_barrel"; objs.append(o)
    return objs

def create_casemate_gun(x, y, z, beam, facing):
    objs = []
    o = add_box(x, y, z, beam*0.04, beam*0.03, beam*0.03)
    o.name = "Gun_casemate"; objs.append(o)
    # Barrel pointing forward (Y-axis) - Shortened
    o = add_cyl_y(x + facing*beam*0.02, y + beam*0.04, z, beam*0.005, beam*0.05, 6, elev_deg=10)
    o.name = "Gun_casemate_barrel"; objs.append(o)
    return objs

def create_mast(x, y, base_z, beam, height, tripod=True):
    objs = []
    # Main pole (thicker for visibility)
    pole_r = beam * 0.025
    o = add_cyl(x, y, base_z + height/2, pole_r, height, 8)
    o.name = "Mast_pole"; objs.append(o)
    if tripod:
        pass
    # Top platform (small disk)
    o = add_cyl(x, y, base_z + height, beam*0.03, 0.3, 8)
    o.name = "Mast_platform"; objs.append(o)
    return objs

def create_funnel(x, y, base_z, radius, height, beam, rake=-5):
    objs = []
    # Base housing
    o = add_box(x, y, base_z, beam*0.3, beam*0.15, base_z*0.8)
    o.name = "Funnel_base"; objs.append(o)
    # Main stack (tapered)
    o = add_cone(x, y, base_z + height/2, radius*1.1, radius*0.85, height, 16)
    o.name = "Funnel_stack"; objs.append(o)
    # Cap ring
    o = add_cyl(x, y, base_z + height, radius*1.0, beam*0.02, 16)
    o.name = "Funnel_cap"; objs.append(o)
    # Steam pipe inside
    o = add_cyl(x, y, base_z + height*1.02, radius*0.5, height*0.08, 8)
    o.name = "Funnel_pipe"; objs.append(o)
    return objs


# ============================================================
#  BATTLESHIP — Bismarck-class (V3 — ABSOLUTE BLUEPRINT HEIGHTS)
#  Real: L=251m, B=36m, Draft=9.3m
#  Bridge top ~19m above deck, foremast ~30m, funnels ~17m
#  4×twin 38cm SK C/34 turrets (~7m above deck)
# ============================================================
def build_battleship(l, w, h):
    """V12 Bismarck — AAA+ Master Grade Geometry Overhaul.
    Features: 12-layer pagoda bridge, integrated armored belts, detailed secondary batteries,
    refined catapult machinery, tripod masts with rigging, and triple screw propulsion.
    """
    objs = []
    dh_z = 2.0  
    dh_h = 4.8  # Taller, more imposing deckhouse
    
    # ═══════════════════════════════════════════════════════════
    # HULL & ARMOR BELT — Integrated geometric protection
    # ═══════════════════════════════════════════════════════════
    # Main armor belt (protruding strakes along the waterline)
    for s in [-1, 1]:
        objs.append(add_beveled_box(s*w*0.49, 0, 1.6, w*0.015, l*0.38, 3.8, bevel_width=0.2))
        # Torpedo bulges (subtle curved geometry)
        objs.append(add_cone(s*w*0.46, 0, 0.5, w*0.03, w*0.025, 2.5, 12))

    # ═══════════════════════════════════════════════════════════
    # CONTINUOUS DECKHOUSE — Multi-tiered central core
    # ═══════════════════════════════════════════════════════════
    # Layer 1: Main Deckhouse (Bismarck signature long block)
    objs.append(add_beveled_box(0, l*0.12, dh_z + 1.25, w*0.44, l*0.28, 2.5, bevel_width=0.4))
    # Layer 2: Upper Deckhouse (narrower, for secondary batteries)
    objs.append(add_beveled_box(0, l*0.05, dh_z + 3.75, w*0.35, l*0.20, 2.5, bevel_width=0.35))
    
    # ── Forward Breakwater (V-shaped deflection) ──
    objs.append(add_beveled_box(0, l*0.36, dh_z + 0.8, w*0.38, l*0.004, 1.8, bevel_width=0.1))

    # ═══════════════════════════════════════════════════════════
    # MAIN BATTERIES — Anton, Bruno, Caesar, Dora
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(l*0.43, l, w, h, 2, 1.05, False, 'battleship') # Anton
    objs += create_turret(l*0.32, l, w, h, 2, 1.05, True, 'battleship')  # Bruno (superfiring)
    objs += create_turret(-l*0.32, l, w, h, 2, 1.05, True, 'battleship') # Caesar
    objs += create_turret(-l*0.43, l, w, h, 2, 1.05, False, 'battleship') # Dora

    # ═══════════════════════════════════════════════════════════
    # BRIDGE TOWER — 12-Tier Pagoda Mast (Master Grade)
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.16
    base_z = dh_z + dh_h

    # V21: Integrated Monolithic Tower (Eliminates tiered pyramid look)
    tower_h = 10.5
    objs.append(add_cone(bx, by, base_z + tower_h/2, w*0.14, w*0.10, tower_h, 8))
    
    # Bridge details (Integrated)
    objs.append(add_beveled_box(bx, by + l*0.012, base_z + tower_h*0.8, w*0.18, l*0.02, 1.5, bevel_width=0.2))
    objs.append(add_box(bx, by + l*0.022, base_z + tower_h*0.8, w*0.20, l*0.002, 0.6)) # Windows
    
    # Foretop Rangefinder
    objs.append(add_cyl(bx, by, base_z + tower_h + 1.2, w*0.045, 1.5, 12))
    
    # ── V12 Foremast (Complex Tripod) ──
    objs += create_mast(bx, by - l*0.012, base_z + 11.0, w, 12.0, tripod=True)
    # Searchlight platform on mast
    objs.append(add_cyl(bx, by - l*0.012, base_z + 16.0, w*0.05, 0.4, 12))

    # ═══════════════════════════════════════════════════════════
    # FUNNELS — High-detail raked stacks
    # ═══════════════════════════════════════════════════════════
    # Forward Funnel (Tall, 12m)
    objs += create_funnel(0, l*0.06, base_z - 1.0, w*0.11, 13.0, w, rake=-3)
    objs.append(add_cone(0, l*0.06, base_z + 12.0, w*0.11, w*0.13, 1.8, 20)) # Cap
    # Aft Funnel (Shorter, 10m)
    objs += create_funnel(0, -l*0.06, base_z - 1.5, w*0.10, 11.0, w, rake=-3)
    objs.append(add_cone(0, -l*0.06, base_z + 9.5, w*0.10, w*0.12, 1.5, 20))

    # ═══════════════════════════════════════════════════════════
    # CATAPULT & CRANES — Industrial detail
    # ═══════════════════════════════════════════════════════════
    cat_y = -l*0.002
    # Twin catapult launch tracks
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, cat_y, base_z + 0.2, w*0.015, l*0.07, 0.4))
    # Aircraft crane (Port side, detailed boom)
    objs.append(add_cyl(-w*0.32, cat_y, base_z + 3.0, w*0.015, 6.0, 10))
    objs.append(add_beveled_box(-w*0.32, cat_y + l*0.02, base_z + 6.0, w*0.006, l*0.05, 0.3, bevel_width=0.1))

    # ═══════════════════════════════════════════════════════════
    # SECONDARY ARMAMENT — 15cm Twin Casemates
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.08, 0.0, -0.08, -0.16]:
            objs += create_casemate_gun(s*w*0.43, l*yf, dh_z + 2.5, w, s)

    # ═══════════════════════════════════════════════════════════
    # AA BATTERIES — High-density detail
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.12, 0.04, -0.04, -0.12]:
            objs += create_aa_tub(s*w*0.32, l*yf, dh_z + dh_h + 0.8, w)

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — V12 Triple Screw & Dual Rudders
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 0, 1]:
        sx = s * w * 0.20
        objs.append(add_cyl_y(sx, -l*0.48, -3.5, w*0.02, l*0.08, 12))
        for b in range(3):
            angle = b * (2 * 3.14159 / 3)
            objs.append(add_box(sx + math.cos(angle)*w*0.07, -l*0.51, -3.5 + math.sin(angle)*w*0.07, w*0.01, w*0.05, w*0.02))
    # Massive dual rudders
    for s in [-1, 1]:
        objs.append(add_beveled_box(s*w*0.12, -l*0.49, -4.5, w*0.005, l*0.03, 4.0, bevel_width=0.1))

    return objs


# ============================================================
#  CRUISER — Admiral Hipper-class (V6 — TOP-DOWN VISIBLE)
#  205m × 21.3m — proportions optimized for game camera view
# ============================================================
def build_cruiser(l, w, h):
    """V6 Admiral Hipper — wide superstructure proportions for top-down
    game view. Deckhouse at 70% beam, funnels at 25%, bridge at 55%."""
    objs = []
    dh_z = 1.5   # deck height above waterline
    dh_h = 4.0   # deckhouse height

    # ═══════════════════════════════════════════════════════════
    # CONTINUOUS DECKHOUSE — 70% beam, covers most of midship deck
    # ═══════════════════════════════════════════════════════════
    # Forward deckhouse (between Bruno turret and bridge)
    objs.append(add_beveled_box(0, l*0.22, dh_z + dh_h/2, w*0.52, l*0.07, dh_h, bevel_width=0.5))
    # Central deckhouse (bridge base to funnel — widest section)
    objs.append(add_beveled_box(0, l*0.04, dh_z + dh_h/2, w*0.55, l*0.18, dh_h, bevel_width=0.5))
    # Aft deckhouse (funnel to aft turrets)
    objs.append(add_beveled_box(0, -l*0.16, dh_z + dh_h/2, w*0.48, l*0.08, dh_h, bevel_width=0.5))

    # Breakwater on forward deck (full beam width)
    objs.append(add_beveled_box(0, l*0.33, dh_z + 0.8, w*0.55, l*0.005, 1.5, bevel_width=0.15))

    # ═══════════════════════════════════════════════════════════
    # FORWARD TURRETS (2×twin 20.3cm) — prominent barbettes
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(l*0.42, l, w, h, 2, 0.90, False, 'cruiser')
    objs += create_turret(l*0.30, l, w, h, 2, 0.90, True, 'cruiser')

    # ═══════════════════════════════════════════════════════════
    # BRIDGE TOWER — 55% beam, very visible from above
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.16
    base_z = dh_z + dh_h

    # Armored conning tower
    objs.append(add_cyl(bx, by, base_z + 3.0, w*0.12, 6.0, 24))

    # V21: Integrated Cruiser Tower (Monolithic)
    tower_h = 9.0
    objs.append(add_cone(bx, by, base_z + tower_h/2, w*0.24, w*0.18, tower_h, 8))
    
    # Bridge Deck (Integrated)
    objs.append(add_beveled_box(bx, by, base_z + tower_h, w*0.35, l*0.03, 1.2, bevel_width=0.2))
    objs.append(add_cyl(bx, by, base_z + tower_h + 1.0, w*0.08, 1.5, 16))

    # ── Foremast ──
    fm_base = base_z + 10.5
    objs += create_mast(bx, by - l*0.01, fm_base, w, 10.0)
    # Radar platform (wide — visible from above)
    objs.append(add_box(bx, by - l*0.01, fm_base + 5.0, w*0.12, l*0.004, 0.4))

    # ═══════════════════════════════════════════════════════════
    # FUNNEL — Single LARGE funnel (25% beam — highly visible)
    # ═══════════════════════════════════════════════════════════
    objs += create_funnel(0, l*0.02, base_z - 1.0, w*0.20, 11.0, w, rake=-7)
    objs.append(add_cone(0, l*0.02, base_z + 10.5, w*0.20, w*0.24, 1.5, 16))
    # Funnel platform (wide base around funnel)
    objs.append(add_cyl(0, l*0.02, base_z + 0.2, w*0.28, 0.5, 20))

    # ═══════════════════════════════════════════════════════════
    # AIRCRAFT CATAPULT (between funnel and aft — wide platform)
    # ═══════════════════════════════════════════════════════════
    cat_y = -l*0.08
    objs.append(add_beveled_box(0, cat_y, dh_z + dh_h + 0.6, w*0.45, l*0.09, 1.2, bevel_width=0.25))
    # Catapult rails
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, cat_y, dh_z + dh_h + 1.5, w*0.012, l*0.07, 0.3))
    # Crane (port side — tall)
    objs.append(add_cyl(-w*0.35, cat_y, dh_z + dh_h + 4.0, w*0.015, 7.0, 8))
    objs.append(add_box(-w*0.35, cat_y, dh_z + dh_h + 7.5, w*0.006, l*0.04, 0.3))

    # ═══════════════════════════════════════════════════════════
    # AFT SUPERSTRUCTURE — 45% beam
    # ═══════════════════════════════════════════════════════════
    ax, ay = 0, -l*0.24
    objs.append(add_beveled_box(ax, ay, base_z + 1.2, w*0.40, l*0.035, 2.4, bevel_width=0.22))
    objs.append(add_beveled_box(ax, ay, base_z + 3.5, w*0.30, l*0.030, 2.2, bevel_width=0.18))
    objs.append(add_cyl(ax, ay, base_z + 5.5, w*0.07, 2.0, 12))
    # ── Mainmast ──
    objs += create_mast(ax, ay, base_z + 7.0, w, 8.0, tripod=False)

    # ═══════════════════════════════════════════════════════════
    # AFT TURRETS (2×twin 20.3cm)
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(-l*0.32, l, w, h, 2, 0.90, True, 'cruiser')
    objs += create_turret(-l*0.42, l, w, h, 2, 0.90, False, 'cruiser')

    # ═══════════════════════════════════════════════════════════
    # SECONDARY ARMAMENT — casemate guns visible along hull sides
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.10, 0.02, -0.06, -0.14]:
            objs += create_casemate_gun(s*w*0.42, l*yf, dh_z + 2.0, w, s)

    # ═══════════════════════════════════════════════════════════
    # AA BATTERIES — WIDE platforms visible from above
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.06, -0.02, -0.12]:
            # AA tub on wide sponson
            objs.append(add_cyl(s*w*0.45, l*yf, dh_z + dh_h + 0.3, w*0.08, 0.4, 12))
            objs += create_aa_tub(s*w*0.45, l*yf, dh_z + dh_h + 0.8, w)

    # ═══════════════════════════════════════════════════════════
    # TORPEDO TUBES — triple mounts on wide platforms
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        tx = s * w * 0.38
        ty = -l*0.04
        objs.append(add_cyl(tx, ty, dh_z + dh_h + 0.3, w*0.06, 0.4, 12))
        for i in range(3):
            offset = (i - 1) * w * 0.04
            objs.append(add_cyl_y(tx + offset, ty, dh_z + dh_h + 0.6, w*0.015, l*0.06, 8, elev_deg=0))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS — visible from above
    # ═══════════════════════════════════════════════════════════
    # Armor belt
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.48, 0, 1.0, w*0.012, l*0.35, 3.5))

    # Anchor gear (bow)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.10, l*0.44, 1.2, w*0.010, 1.2, 6))

    # Bollards
    for s in [-1, 1]:
        for yf in [0.30, 0.15, -0.10, -0.30]:
            objs.append(add_cyl(s*w*0.42, l*yf, dh_z + 0.2, w*0.008, 0.6, 6))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Twin screw
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        shaft_x = s * w * 0.16
        objs.append(add_cyl_y(shaft_x, -l*0.47, -2.0, w*0.015, l*0.06, 8))
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = shaft_x + math.cos(angle) * w * 0.06
            bz = -2.0 + math.sin(angle) * w * 0.06
            objs.append(add_box(bx, -l*0.49, bz, w*0.010, w*0.04, w*0.015))
    objs.append(add_box(0, -l*0.48, -2.5, w*0.004, l*0.022, 3.5))

    return objs


# ============================================================
#  DESTROYER — Fletcher-class (V5 — AAA+ QUALITY)
#  114.8m × 12.1m, bridge ~10m, funnels ~8m, mast ~16m
#  USN workhorse destroyer — flush-deck, 5×5"/38 mounts
# ============================================================
def build_destroyer(l, w, h):
    """V5 Fletcher-class — AAA+ rewrite with continuous deckhouse,
    beveled bridge, detailed torpedo mounts, depth charge throwers."""
    objs = []
    dh_z = 1.0   # deck height above waterline (lower freeboard than cruiser)
    dh_h = 3.0   # deckhouse height

    # ═══════════════════════════════════════════════════════════
    # CONTINUOUS DECKHOUSE — Fletcher central superstructure
    # ═══════════════════════════════════════════════════════════
    # Forward section (bridge area)
    objs.append(add_beveled_box(0, l*0.18, dh_z + dh_h/2, w*0.34, l*0.06, dh_h, bevel_width=0.3))
    # Central section (between funnels)
    objs.append(add_beveled_box(0, l*0.02, dh_z + dh_h/2, w*0.30, l*0.08, dh_h, bevel_width=0.3))
    # Aft section (between funnel 2 and aft mount)
    objs.append(add_beveled_box(0, -l*0.14, dh_z + dh_h/2, w*0.28, l*0.05, dh_h, bevel_width=0.3))

    # ═══════════════════════════════════════════════════════════
    # FORWARD TURRETS — 5"/38 Mk30 mounts #51 & #52
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(l*0.42, l, w, h, 1, 0.55, False, 'destroyer')
    objs += create_turret(l*0.32, l, w, h, 1, 0.55, True, 'destroyer')

    # ═══════════════════════════════════════════════════════════
    # BRIDGE — Fletcher compact angular bridge with wings
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.20
    base_z = dh_z + dh_h

    # Armored pilothouse core
    objs.append(add_cyl(bx, by, base_z + 1.5, w*0.06, 3.0, 20))

    # Level 1: Chart house (base)
    objs.append(add_beveled_box(bx, by, base_z + 0.8, w*0.26, l*0.030, 1.6, bevel_width=0.2))
    # Wing bridges (open platforms extending outboard)
    for s in [-1, 1]:
        objs.append(add_beveled_box(bx + s*w*0.24, by, base_z + 0.6, w*0.06, l*0.018, 1.2, bevel_width=0.1))

    # Level 2: Navigation bridge
    objs.append(add_beveled_box(bx, by, base_z + 2.5, w*0.22, l*0.026, 1.8, bevel_width=0.18))
    # Level 3: Fire control station
    objs.append(add_beveled_box(bx, by, base_z + 4.0, w*0.16, l*0.020, 1.0, bevel_width=0.14))
    # Mk37 fire control director (cylinder with rounded top)
    objs.append(add_cyl(bx, by, base_z + 5.0, w*0.05, 1.2, 16))
    # Mk4 radar dish on top (small disk)
    objs.append(add_cyl(bx, by, base_z + 5.8, w*0.04, 0.3, 12))

    # Bridge windows
    objs.append(add_box(bx, by + l*0.012, base_z + 2.5, w*0.21, l*0.002, 0.6))

    # ── Foremast (tall tripod — tallest structure) ──
    fm_base = base_z + 5.5
    fm_h = 8.0
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)
    # SG radar platform
    objs.append(add_cyl(bx, by - l*0.01, fm_base + fm_h*0.7, w*0.03, 0.4, 10))

    # ═══════════════════════════════════════════════════════════
    # FUNNELS — Two thin raked funnels (Fletcher signature)
    # ═══════════════════════════════════════════════════════════
    # Funnel 1 (forward, taller)
    objs += create_funnel(0, l*0.08, base_z - 0.5, w*0.075, 6.5, w, rake=-6)
    objs.append(add_cone(0, l*0.08, base_z + 6.3, w*0.075, w*0.09, 0.8, 12))
    # Funnel 2 (aft, slightly shorter)
    objs += create_funnel(0, -l*0.03, base_z - 0.8, w*0.065, 5.5, w, rake=-6)
    objs.append(add_cone(0, -l*0.03, base_z + 5.0, w*0.065, w*0.08, 0.8, 12))

    # ═══════════════════════════════════════════════════════════
    # TORPEDO MOUNTS — 2× quintuple Mk14 (detailed)
    # ═══════════════════════════════════════════════════════════
    for yf in [0.01, -0.09]:
        ty = l * yf
        # Mount base (rotating platform)
        objs.append(add_cyl(0, ty, dh_z + dh_h + 0.3, w*0.06, 0.4, 16))
        # Shield/housing
        objs.append(add_beveled_box(0, ty, dh_z + dh_h + 0.8, w*0.10, l*0.015, 0.8, bevel_width=0.08))
        # Five torpedo tubes
        for i in range(5):
            offset = (i - 2) * w * 0.035
            objs.append(add_cyl_y(offset, ty, dh_z + dh_h + 0.8, w*0.012, l*0.055, 8, elev_deg=0))

    # ═══════════════════════════════════════════════════════════
    # AFT TURRETS — 5"/38 mounts #53, #54, #55
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(-l*0.24, l, w, h, 1, 0.55, True, 'destroyer')
    objs += create_turret(-l*0.32, l, w, h, 1, 0.55, False, 'destroyer')
    objs += create_turret(-l*0.42, l, w, h, 1, 0.55, False, 'destroyer')

    # ── Mainmast (pole) ──
    objs += create_mast(0, -l*0.16, base_z + 3.0, w, 5.0, tripod=False)

    # ═══════════════════════════════════════════════════════════
    # AA BATTERIES — 40mm Bofors twins, 20mm Oerlikons
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.08, -0.01, -0.12]:
            objs += create_aa_tub(s*w*0.34, l*yf, dh_z + dh_h + 0.5, w)
    # 20mm singles along deck edge
    for s in [-1, 1]:
        for yf in [0.14, -0.06, -0.20]:
            objs.append(add_cyl(s*w*0.38, l*yf, dh_z + dh_h + 0.3, w*0.008, 0.6, 8))

    # ═══════════════════════════════════════════════════════════
    # DEPTH CHARGES — stern racks + K-gun throwers
    # ═══════════════════════════════════════════════════════════
    # Stern racks (2 tracks)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, -l*0.44, dh_z + 0.3, w*0.04, l*0.04, 0.6))
        # Depth charges on rack
        for i in range(4):
            objs.append(add_cyl(s*w*0.08, -l*0.42 - i*l*0.015, dh_z + 0.7, w*0.015, 0.2, 8))
    # K-gun depth charge throwers (pairs along hull sides)
    for s in [-1, 1]:
        for yf in [-0.28, -0.34]:
            objs.append(add_cyl(s*w*0.35, l*yf, dh_z + 0.5, w*0.018, 0.8, 8))
            objs.append(add_cyl_y(s*w*0.35, l*yf, dh_z + 1.0, w*0.010, w*0.06, 6, elev_deg=45))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS
    # ═══════════════════════════════════════════════════════════
    # Splinter shields (beveled panels along deck edge)
    for s in [-1, 1]:
        for yf in [0.15, 0.05, -0.05, -0.15, -0.25]:
            objs.append(add_beveled_box(s*w*0.40, l*yf, dh_z + 0.6, w*0.006, l*0.035, 1.0, bevel_width=0.05))

    # Life raft racks (pairs amidships)
    for s in [-1, 1]:
        objs.append(add_beveled_box(s*w*0.30, l*0.02, dh_z + dh_h + 0.3, w*0.05, l*0.018, 0.4, bevel_width=0.05))
        objs.append(add_beveled_box(s*w*0.30, -l*0.06, dh_z + dh_h + 0.3, w*0.05, l*0.018, 0.4, bevel_width=0.05))

    # Smoke generators (stern)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.15, -l*0.40, dh_z + 0.3, w*0.020, 0.5, 8))

    # Deck ventilators
    for vx_f, vy_f in [(0.08, 0.10), (-0.08, 0.10), (0.10, -0.06), (-0.10, -0.06)]:
        objs.append(add_cyl(w*vx_f, l*vy_f, dh_z + dh_h + 0.2, w*0.008, 0.7, 6))
        objs.append(add_cone(w*vx_f, l*vy_f, dh_z + dh_h + 0.7, w*0.014, w*0.008, 0.3, 6))

    # Anchor gear
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.08, l*0.44, 0.8, w*0.006, 0.8, 6))
        objs.append(add_box(s*w*0.08, l*0.46, 0.3, w*0.010, l*0.004, 0.25))

    # Bollards
    for s in [-1, 1]:
        for yf in [0.30, 0.15, 0.0, -0.15, -0.30]:
            objs.append(add_cyl(s*w*0.38, l*yf, dh_z + 0.15, w*0.005, 0.4, 6))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Twin screw, single rudder
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        shaft_x = s * w * 0.14
        objs.append(add_cyl_y(shaft_x, -l*0.47, -1.5, w*0.010, l*0.04, 8))
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = shaft_x + math.cos(angle) * w * 0.04
            bz = -1.5 + math.sin(angle) * w * 0.04
            objs.append(add_box(bx, -l*0.49, bz, w*0.006, w*0.028, w*0.010))
    objs.append(add_box(0, -l*0.48, -1.5, w*0.003, l*0.015, 2.5))

    return objs


# ============================================================
#  TORPEDO BOAT — S-100 Schnellboot (V5 — AAA+ QUALITY)
#  35m × 5.1m, 2×533mm bow torpedoes, 40kts
#  Low-profile, high-speed attack craft with armored bridge
# ============================================================
def build_torpedo_boat(l, w, h):
    """V5 S-100 Schnellboot — AAA+ rewrite with armored bridge (Kalotte),
    detailed engine room, torpedo tube doors, weapon mounts."""
    objs = []
    dk_z = 0.3  # very low deck above waterline

    # ═══════════════════════════════════════════════════════════
    # ARMORED BRIDGE (KALOTTE) — Distinctive rounded cab
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.12
    # Main bridge housing (beveled for rounded look)
    objs.append(add_beveled_box(bx, by, dk_z + 0.8, w*0.36, l*0.055, 1.5, bevel_width=0.25))
    # Bridge roof (slightly wider, flat top)
    objs.append(add_beveled_box(bx, by, dk_z + 1.65, w*0.32, l*0.05, 0.2, bevel_width=0.15))
    # Windscreen (forward-facing glass strip)
    objs.append(add_box(bx, by + l*0.035, dk_z + 1.5, w*0.28, l*0.003, 0.4))
    # Side windows
    for s in [-1, 1]:
        objs.append(add_box(bx + s*w*0.34, by, dk_z + 1.5, l*0.003, l*0.020, 0.3))
    # Compass binnacle on bridge roof
    objs.append(add_cyl(bx, by + l*0.01, dk_z + 1.9, w*0.015, 0.3, 8))

    # ── Short mast with antenna ──
    objs.append(add_cyl(bx, by, dk_z + 2.5, w*0.008, 2.5, 6))
    # Radar antenna (small bar)
    objs.append(add_box(bx, by, dk_z + 4.5, w*0.08, l*0.002, 0.15))

    # ═══════════════════════════════════════════════════════════
    # ENGINE ROOM — Three Daimler-Benz diesel engine housings
    # ═══════════════════════════════════════════════════════════
    # Engine room hatches (3 pairs along centerline)
    for i in range(3):
        ey = -l*0.02 - i*l*0.07
        objs.append(add_beveled_box(0, ey, dk_z + 0.4, w*0.25, l*0.025, 0.5, bevel_width=0.08))
        # Exhaust vents (small stacks beside each hatch)
        for s in [-1, 1]:
            objs.append(add_cyl(s*w*0.18, ey, dk_z + 0.5, w*0.020, 0.6, 8))

    # Main exhaust stacks (3, one per engine — low profile)
    for i in range(3):
        ey = -l*0.04 - i*l*0.07
        objs.append(add_cyl(0, ey, dk_z + 0.8, w*0.04, 0.8, 10))
        objs.append(add_cone(0, ey, dk_z + 1.35, w*0.045, w*0.035, 0.3, 8))

    # ═══════════════════════════════════════════════════════════
    # TORPEDO TUBES — 2× 533mm bow-mounted (S-boat signature)
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        tx = s * w * 0.15
        ty = l * 0.30
        # Tube body — V18: Rescaled for 533mm (0.032 beam fraction)
        objs.append(add_cyl_y(tx, ty, dk_z + 0.15, w*0.032, l*0.14, 10, elev_deg=2))
        # Tube door (front cap)
        objs.append(add_cyl(tx, ty + l*0.07, dk_z + 0.15, w*0.034, 0.05, 10))
        # Tube support cradle
        objs.append(add_box(tx, ty - l*0.02, dk_z + 0.05, w*0.03, l*0.04, 0.08))

    # ═══════════════════════════════════════════════════════════
    # BOW GUN — 2cm Flak 30/38 with gun shield
    # ═══════════════════════════════════════════════════════════
    # Gun platform
    objs.append(add_cyl(0, l*0.38, dk_z + 0.35, w*0.04, 0.3, 10))
    # Gun shield (semicircular)
    objs.append(add_beveled_box(0, l*0.39, dk_z + 0.65, w*0.06, l*0.005, 0.5, bevel_width=0.06))
    # Barrel
    objs.append(add_cyl_y(0, l*0.40, dk_z + 0.7, w*0.007, l*0.04, 6, elev_deg=10))

    # ═══════════════════════════════════════════════════════════
    # STERN GUN — 2cm Flak with armored tub
    # ═══════════════════════════════════════════════════════════
    # Gun tub (armored ring)
    objs.append(add_cyl(0, -l*0.28, dk_z + 0.25, w*0.065, 0.4, 12))
    # Gun platform
    objs.append(add_cyl(0, -l*0.28, dk_z + 0.50, w*0.04, 0.15, 10))
    # Barrel
    objs.append(add_cyl_y(0, -l*0.26, dk_z + 0.60, w*0.008, l*0.04, 6, elev_deg=12))

    # ═══════════════════════════════════════════════════════════
    # DEPTH CHARGES & MINE RAILS
    # ═══════════════════════════════════════════════════════════
    # Depth charge racks (stern)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.10, -l*0.40, dk_z + 0.15, w*0.04, l*0.03, 0.3))
        # Charges loaded
        for i in range(3):
            objs.append(add_cyl(s*w*0.10, -l*0.38 - i*l*0.012, dk_z + 0.35, w*0.012, 0.15, 8))

    # Mine rails (optional — thin tracks along stern quarters)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.25, -l*0.30, dk_z + 0.08, w*0.008, l*0.12, 0.08))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS — cleats, fenders, navigation lights
    # ═══════════════════════════════════════════════════════════
    # Mooring cleats
    for s in [-1, 1]:
        for yf in [0.25, 0.05, -0.15, -0.35]:
            objs.append(add_cyl(s*w*0.38, l*yf, dk_z + 0.08, w*0.005, 0.2, 6))

    # Navigation lights (port red, starboard green — small cylinders)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.36, l*0.18, dk_z + 1.0, w*0.008, 0.15, 6))

    # Stern light
    objs.append(add_cyl(0, -l*0.46, dk_z + 0.3, w*0.006, 0.2, 6))

    # Boarding ladder (starboard side)
    objs.append(add_box(w*0.38, l*0.0, dk_z - 0.3, w*0.005, l*0.008, 0.8))

    # Bow fairlead (towing)
    objs.append(add_cyl(0, l*0.46, dk_z + 0.15, w*0.015, 0.2, 8))

    # Propeller guards / rudders (3 props, 2 rudders)
    for s in [-1, 0, 1]:
        sx = s * w * 0.12
        objs.append(add_cyl_y(sx, -l*0.47, dk_z - 0.3, w*0.008, l*0.03, 6, elev_deg=0))
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, -l*0.48, dk_z - 0.2, 0.05, l*0.008, 0.6))

    return objs


# ============================================================
#  SUBMARINE — Type VIIC U-boat (V5 — AAA+ QUALITY)
#  67.1m × 6.2m, 4 bow + 1 stern torpedo tubes
#  Most famous submarine class — 703 built
# ============================================================
def build_submarine(l, w, h):
    """V5 Type VIIC U-boat — AAA+ rewrite with beveled conning tower,
    Wintergarten AA platform, snorkel, multiple periscopes, net cutter."""
    objs = []

    # ═══════════════════════════════════════════════════════════
    # CONNING TOWER (SAIL) — Beveled for streamlined look
    # ═══════════════════════════════════════════════════════════
    sail_w = w * 0.38
    sail_l = l * 0.055
    sail_h = 4.5
    sail_h = 4.8
    # sail centered even further forward for Type VII (V21)
    sail_pos_y = l * 0.14 
    # Main tower body — taller, more streamlined (V20)
    objs.append(add_beveled_box(0, sail_pos_y, sail_h/2, sail_w, sail_l, sail_h, bevel_width=0.4))

    # Bridge cockpit
    objs.append(add_beveled_box(0, sail_pos_y, sail_h + 0.15, sail_w*0.90, sail_l*0.85, 0.3, bevel_width=0.12))
    # Coaming
    for s in [-1, 1]:
        objs.append(add_box(s*sail_w*0.85, sail_pos_y, sail_h + 0.4, sail_w*0.04, sail_l*0.75, 0.5))
    objs.append(add_box(0, sail_pos_y + sail_l*0.7, sail_h + 0.4, sail_w*0.75, sail_l*0.04, 0.5))
    objs.append(add_box(0, sail_pos_y - sail_l*0.7, sail_h + 0.4, sail_w*0.75, sail_l*0.04, 0.5))
 
    # Wind deflector
    objs.append(add_beveled_box(0, sail_pos_y + sail_l*0.45, sail_h*0.7, sail_w*0.55, sail_l*0.12, sail_h*0.55, bevel_width=0.15))

    # Base fairing (hydrodynamic blending into hull)
    objs.append(add_beveled_box(0, sail_pos_y, 0.15, sail_w*1.25, sail_l*1.35, 0.25, bevel_width=0.15))
    # Forward fairing extension
    objs.append(add_beveled_box(0, sail_pos_y + sail_l*0.8, 0.25, sail_w*0.60, sail_l*0.5, 0.4, bevel_width=0.1))
 
    # ═══════════════════════════════════════════════════════════
    # PERISCOPES & MASTS (from tower top)
    # ═══════════════════════════════════════════════════════════
    # Attack periscope (forward, tall)
    objs.append(add_cyl(0, sail_pos_y + l*0.01, sail_h + 1.5, w*0.010, 3.0, 6))
    # Sky periscope (aft, shorter)
    objs.append(add_cyl(w*0.04, sail_pos_y - l*0.01, sail_h + 1.0, w*0.007, 2.0, 6))
    # Radio antenna mast
    objs.append(add_cyl(-w*0.04, sail_pos_y, sail_h + 2.0, w*0.005, 4.0, 6))
    # Radar detection antenna (FuMO)
    objs.append(add_box(0, sail_pos_y + l*0.02, sail_h + 3.5, w*0.06, l*0.002, 0.3))
    # Snorkel mast
    objs.append(add_cyl(w*0.06, sail_pos_y - l*0.02, sail_h + 1.2, w*0.012, 2.5, 6))
    objs.append(add_box(w*0.06, sail_pos_y - l*0.02, sail_h + 2.6, w*0.018, w*0.010, 0.3))

    # ═══════════════════════════════════════════════════════════
    # WINTERGARTEN — Aft AA platform (expanded 1943+)
    # ═══════════════════════════════════════════════════════════
    wg_y = l*0.03
    # Lower Wintergarten platform
    objs.append(add_beveled_box(0, wg_y, sail_h*0.45, sail_w*1.3, sail_l*0.55, 0.15, bevel_width=0.1))
    # Upper Wintergarten (bandstand — raised)
    objs.append(add_beveled_box(0, wg_y - sail_l*0.3, sail_h*0.55, sail_w*1.1, sail_l*0.35, 0.15, bevel_width=0.08))
    # 2cm Flak twin mount on upper platform
    objs.append(add_cyl(0, wg_y - sail_l*0.3, sail_h*0.6 + 0.1, w*0.025, 0.2, 8))
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*w*0.02, wg_y - sail_l*0.4, sail_h*0.6 + 0.2, w*0.006, l*0.025, 6, elev_deg=20))
    # Splinter shields around Wintergarten
    for s in [-1, 1]:
        objs.append(add_box(s*sail_w*1.2, wg_y, sail_h*0.5, sail_w*0.03, sail_l*0.5, 0.8))

    # ═══════════════════════════════════════════════════════════
    # DECK GUN — 8.8cm SK C/35 (forward deck)
    # ═══════════════════════════════════════════════════════════
    # Gun mount pedestal
    objs.append(add_cyl(0, l*0.18, 0.25, w*0.045, 0.25, 10))
    # Gun shield (semicircular)
    objs.append(add_beveled_box(0, l*0.19, 0.55, w*0.06, l*0.004, 0.4, bevel_width=0.05))
    # Barrel
    objs.append(add_cyl_y(0, l*0.20, 0.55, w*0.010, l*0.05, 8, elev_deg=8))
    # Ammo ready locker
    objs.append(add_beveled_box(0, l*0.15, 0.15, w*0.04, l*0.01, 0.25, bevel_width=0.03))

    # ═══════════════════════════════════════════════════════════
    # TORPEDO TUBES & LOADING HATCH
    # ═══════════════════════════════════════════════════════════
    # Bow torpedo tubes (4 — flush with hull nose)
    for xo in [-0.08, -0.03, 0.03, 0.08]:
        objs.append(add_cyl_y(w*xo, l*0.48, 0, w*0.025, w*0.05, 8, elev_deg=0))
        # Tube door cap
        objs.append(add_cyl(w*xo, l*0.49, 0, w*0.028, 0.03, 8))

    # Stern torpedo tube (1)
    objs.append(add_cyl_y(0, -l*0.48, 0, w*0.025, w*0.05, 8, elev_deg=0))
    objs.append(add_cyl(0, -l*0.49, 0, w*0.028, 0.03, 8))

    # Torpedo loading hatch (forward deck)
    objs.append(add_cyl(0, l*0.25, 0.08, w*0.06, 0.1, 12))
    objs.append(add_beveled_box(0, l*0.25, 0.15, w*0.07, l*0.008, 0.06, bevel_width=0.02))

    # ═══════════════════════════════════════════════════════════
    # DIVING PLANES & RUDDER
    # ═══════════════════════════════════════════════════════════
    # Forward diving planes (wide, thin)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.55, l*0.22, 0, w*0.38, l*0.022, 0.18))

    # Aft diving planes (cruciform with rudder)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.48, -l*0.44, 0, w*0.32, l*0.018, 0.15))
    # Vertical rudder
    objs.append(add_box(0, -l*0.47, 0, 0.12, l*0.022, 1.4))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Twin screws
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        sx = s * w * 0.12
        objs.append(add_cyl_y(sx, -l*0.47, -0.1, w*0.035, l*0.04, 8, elev_deg=0))
        # 3-blade propellers
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = sx + math.cos(angle) * w * 0.05
            bz = -0.1 + math.sin(angle) * w * 0.05
            objs.append(add_box(bx, -l*0.49, bz, w*0.006, w*0.025, w*0.015))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS
    # ═══════════════════════════════════════════════════════════
    # Net cutter (bow — V-shaped deflector)
    objs.append(add_box(w*0.05, l*0.46, 0.3, w*0.003, l*0.015, 0.5))
    objs.append(add_box(-w*0.05, l*0.46, 0.3, w*0.003, l*0.015, 0.5))

    # Limber holes / free-flooding slots (hull sides)
    for s in [-1, 1]:
        for yf in [0.20, 0.10, 0.00, -0.10, -0.20, -0.30]:
            objs.append(add_box(s*w*0.48, l*yf, 0.0, w*0.015, l*0.025, 0.12))

    # Saddle tank bulge indicators (slight bumps along hull)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.46, 0, -0.3, w*0.02, l*0.25, 0.3))

    # Ballast tank vents (pairs along deck)
    for yf in [0.30, 0.15, -0.10, -0.25]:
        for s in [-1, 1]:
            objs.append(add_cyl(s*w*0.25, l*yf, 0.06, w*0.012, 0.08, 6))

    # Deck gratings (wooden slat walkway)
    for i in range(8):
        yf = -0.28 + i * 0.08
        objs.append(add_box(0, l*yf, 0.04, w*0.28, l*0.004, 0.04))

    # Tow cleat / capstan (bow and stern)
    objs.append(add_cyl(0, l*0.46, 0.15, w*0.018, 0.25, 8))
    objs.append(add_cyl(0, -l*0.46, 0.15, w*0.018, 0.25, 8))

    # Deck scuppers
    for s in [-1, 1]:
        for yf in [0.12, -0.08, -0.20]:
            objs.append(add_box(s*w*0.35, l*yf, 0.02, w*0.01, l*0.003, 0.05))

    return objs


# ============================================================
#  CARRIER — Essex-class (V7 Mid-Poly)
#  265.8m, WL beam 28.3m, flight deck beam ~45m
#  Detailed flight deck with clear runway for aircraft operations
# ============================================================
def build_carrier(l, w, h):
    """V13 Essex-class — AAA+ Master Grade Geometry Overhaul.
    Features: High-fidelity island superstructure, integrated funnel, deck-edge elevator,
    and accurately placed 5"/38 DP turrets and AA batteries.
    """
    import math
    objs = []
    marking_objs = []
    
    deck_w = w * 1.5
    fd_h = h * 1.15  # Flight deck height relative to hull
    
    # --- FLIGHT DECK GEOMETRY (Essex-class Profile) ---
    dw = deck_w * 0.5
    dl = l * 0.49
    # Refined deck shape with hurricane bow and rounded stern
    deck_verts_2d = [
        (0, dl),                         # Bow Tip
        (-dw * 0.6, dl * 0.95),          # Bow Port
        (-dw * 0.95, dl * 0.8),          # Forward Port
        (-dw, dl * 0.4),                 # Mid Port
        (-dw, -dl * 0.75),               # Aft Port
        (-dw * 0.7, -dl * 0.98),         # Stern Port
        (dw * 0.7, -dl * 0.98),          # Stern Starboard
        (dw, -dl * 0.75),                # Aft Starboard
        (dw, dl * 0.4),                  # Mid Starboard
        (dw * 0.95, dl * 0.8),           # Forward Starboard
        (dw * 0.6, dl * 0.95),           # Bow Starboard
    ]
    
    verts = []
    faces = []
    n = len(deck_verts_2d)
    for (vx, vy) in deck_verts_2d: verts.append((vx, vy, fd_h))
    for (vx, vy) in deck_verts_2d: verts.append((vx, vy, fd_h - 1.5)) # Thick armored deck
    
    faces.append(list(range(n))) # Top
    faces.append(list(range(2*n-1, n-1, -1))) # Bottom
    for i in range(n):
        j = (i + 1) % n
        faces.append([i, j, j + n, i + n]) # Sides
        
    mesh = bpy.data.meshes.new("FlightDeck")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    deck_obj = bpy.data.objects.new("FlightDeck", mesh)
    bpy.context.collection.objects.link(deck_obj)
    objs.append(deck_obj)

    # --- ISLAND SUPERSTRUCTURE (Starboard Side) ---
    # Positioned approx 1/3 from bow
    ix = dw * 0.78
    iy = l * 0.08
    
    # Tier 1: Main Deckhouse Base
    objs.append(add_beveled_box(ix, iy, fd_h + 2.5, dw*0.12, l*0.12, 5.0, bevel_width=0.4))
    
    # Tier 2: Navigation & Command Bridge
    objs.append(add_beveled_box(ix - 0.5, iy + 4.0, fd_h + 7.0, dw*0.10, l*0.06, 4.0, bevel_width=0.3))
    
    # Tier 3: Signal Bridge & Fire Control
    objs.append(add_beveled_box(ix - 1.0, iy + 6.0, fd_h + 10.5, dw*0.07, l*0.03, 3.0, bevel_width=0.2))
    
    # Wing Bridges (Port/Starboard overhangs)
    objs.append(add_box(ix - dw*0.12, iy + 8.0, fd_h + 6.5, dw*0.06, 1.5, 0.4))
    objs.append(add_box(ix + dw*0.08, iy + 5.0, fd_h + 6.5, dw*0.04, 2.0, 0.4))

    # Integrated Funnel (Raked)
    fx, fy = ix + 1.2, iy - 6.0
    objs += create_funnel(fx, fy, fd_h + 5.0, dw*0.08, 14.0, w, rake=-10)
    
    # Mast Structure
    objs += create_mast(ix, iy - 2.0, fd_h + 10.0, w, 22.0, tripod=True)
    # Radar Arrays (SK and SC)
    objs.append(add_box(ix, iy - 2.0, fd_h + 28.0, 5.0, 0.4, 4.0)) # SK Radar
    objs.append(add_box(ix, iy + 4.0, fd_h + 18.0, 3.0, 0.3, 2.0)) # SC Radar
    # Rangefinders
    objs.append(add_cyl(ix - 1.5, iy + 10.0, fd_h + 12.0, 1.4, 1.2, 16))

    # --- ARMAMENT: 5"/38 Twin Turrets (Starboard) ---
    # Placed on sponsons forward and aft of the island
    turret_y_positions = [iy + l*0.14, iy + l*0.09, iy - l*0.11, iy - l*0.16]
    for ty in turret_y_positions:
        # Barbettes
        bx = ix - 2.5
        objs.append(add_cyl(bx, ty, fd_h - 1.0, 3.8, 2.5, 32))
        # Turrets (using default builder)
        objs += create_turret(ty, l, w, fd_h + 1.5, 2, 0.8, False, 'bb')

    # --- ELEVATORS ---
    # 1. Forward Center
    objs.append(add_box(0, l*0.28, fd_h - 0.2, dw*0.45, 9.0, 0.4))
    # 2. Aft Center
    objs.append(add_box(0, -l*0.25, fd_h - 0.2, dw*0.45, 9.0, 0.4))
    # 3. Deck-Edge Elevator (Port Side)
    objs.append(add_beveled_box(-dw - 3.5, l*0.05, fd_h - 0.5, 6.0, 10.0, 0.8, bevel_width=0.3))
    # Support trusses for deck-edge elevator
    for i in [-1, 0, 1]:
        objs.append(add_cyl(-dw, l*0.05 + i*7.0, fd_h - 6.0, 0.6, 10.0, 8))

    # --- AA GALLERIES & SPONSONS ---
    # Distributed along the hull edges
    aa_positions = [
        (dw + 2.0, l*0.4), (dw + 2.0, l*0.25), (dw + 2.0, -l*0.35), (dw + 2.0, -l*0.45), # Starboard
        (-dw - 2.0, l*0.42), (-dw - 2.0, l*0.2), (-dw - 2.0, -l*0.15), (-dw - 2.0, -l*0.4) # Port
    ]
    for (ax, ay) in aa_positions:
        objs += create_aa_tub(ax, ay, fd_h - 2.5, w*0.15)
        # Sponson support
        objs.append(add_cone(ax * 0.8, ay, fd_h - 6.0, 0.5, 2.5, 4.0))

    # --- DECK DETAILS & CRANE ---
    # Main Aircraft Crane (Aft of Island)
    cx, cy = ix + 1.5, iy - 18.0
    objs.append(add_cyl(cx, cy, fd_h, 1.8, 3.0, 16)) # Crane base
    objs.append(add_cyl_y(cx, cy, fd_h + 3.0, 0.5, 15.0, elev_deg=35)) # Main Boom
    
    # Catapults (Port and Starboard bow)
    for sx in [-dw*0.3, dw*0.3]:
        marking_objs.append(add_box(sx, l*0.4, fd_h + 0.02, 0.8, l*0.1, 0.05))

    # --- DECK MARKINGS ---
    # Centerline dashed marking
    for i in range(25):
        my = l * 0.48 - (i * l * 0.04)
        marking_objs.append(add_box(0, my, fd_h + 0.05, 0.6, l*0.015, 0.01))
    
    # Elevator borders
    marking_objs.append(add_box(0, l*0.28, fd_h + 0.03, dw*0.48, 9.4, 0.01))
    marking_objs.append(add_box(0, -l*0.25, fd_h + 0.03, dw*0.48, 9.4, 0.01))
    
    # Landing "V" and Stern markings
    marking_objs.append(add_box(0, -dl + 5.0, fd_h + 0.05, dw*0.8, 0.5, 0.01))
    
    # Bow Number "9" (Simplified)
    marking_objs.append(add_box(0, l*0.45, fd_h + 0.05, 2.0, 3.0, 0.02))

    return objs, marking_objs
# ============================================================
#  BOMBER — TBF Avenger (V7 Mid-Poly)
#  12.2m × 16.5m wingspan × 5.0m height
#  Target: ~3,000–5,000 vertices for mid-poly fidelity
# ============================================================
def create_aircraft(aircraft_type):
    objs = []
    # TBF Avenger dimensions: 12.2m length, 16.5m wingspan, 5.0m height
    l, w, h = 12.2, 16.5, 5.0
    
    # ── FUSELAGE & TORPEDO BAY ────────────────────────────
    # Main streamlined body
    fuse_z = h * 0.1
    fuse_r = w * 0.075
    objs.append(add_fuselage(0, 0, fuse_z, l * 0.9, fuse_r, nose_taper=0.15, tail_taper=0.85))
    
    # Deep internal torpedo bay (lower bulge)
    objs.append(add_beveled_box(0, l * 0.08, fuse_z - h * 0.12, fuse_r * 0.9, l * 0.45, h * 0.2, 0.4))
    
    # ── ENGINE & COWLING ──────────────────────────────────
    cowl_y = l * 0.42
    cowl_r = fuse_r * 1.05
    # Main Cowling
    objs.append(add_cyl_y(0, cowl_y, fuse_z, cowl_r, l * 0.12, 32))
    # Cowl lip (tapered front)
    objs.append(add_cyl_y(0, cowl_y + l * 0.06, fuse_z, cowl_r * 0.85, l * 0.03, 32))
    
    # Propeller
    objs.append(add_propeller(0, cowl_y + l * 0.08, fuse_z, w * 0.11, blades=3, hub_radius=0.15))
    
    # ── COCKPIT CANOPY (Greenhouse) ───────────────────────
    canopy_y = l * 0.15
    canopy_z = fuse_z + fuse_r * 0.7
    objs.append(add_canopy(0, canopy_y, canopy_z, l * 0.38, fuse_r * 1.1, h * 0.15, style='greenhouse'))
    
    # Dorsal Turret (Ball turret at the rear of the canopy)
    turret_y = -l * 0.05
    turret_z = fuse_z + fuse_r * 0.8
    objs.append(add_cyl(0, turret_y, turret_z, fuse_r * 0.45, h * 0.12, 24))
    # Turret Machine Gun
    objs.append(add_cyl_y(0, turret_y - l * 0.05, turret_z + h * 0.08, 0.04, l * 0.08, 8))

    # ── WINGS (Mid-wing monoplane) ────────────────────────
    wing_z = fuse_z - h * 0.02
    wing_root_y = l * 0.08
    # Left and Right wings with dihedral and sweep
    objs.append(add_wing(fuse_r * 0.8, wing_root_y, wing_z, w * 0.45, l * 0.28, l * 0.14, thickness=0.12, sweep=3, dihedral=5, side='right'))
    objs.append(add_wing(-fuse_r * 0.8, wing_root_y, wing_z, w * 0.45, l * 0.28, l * 0.14, thickness=0.12, sweep=3, dihedral=5, side='left'))
    
    # Wing hinge lines (for folding wings)
    for s in [-1, 1]:
        objs.append(add_box(s * w * 0.22, wing_root_y - l * 0.02, wing_z, w * 0.005, l * 0.25, h * 0.05))

    # ── TAIL SECTION ──────────────────────────────────────
    tail_y = -l * 0.45
    # Vertical Stabilizer (Large and angular)
    objs.append(add_tail_surface(0, tail_y, fuse_z + h * 0.15, h * 0.55, l * 0.22, thickness=0.05, vertical=True))
    # Horizontal Stabilizers
    objs.append(add_tail_surface(0, tail_y + l * 0.05, fuse_z + h * 0.05, w * 0.22, l * 0.18, thickness=0.04, vertical=False))

    # ── DETAILS ───────────────────────────────────────────
    # Tail wheel
    objs.append(add_cyl(0, tail_y + l * 0.1, fuse_z - h * 0.2, 0.15, 0.3, 12))
    # Arresting Hook
    objs.append(add_cyl_y(0, tail_y + l * 0.05, fuse_z - h * 0.15, 0.03, l * 0.15, 6))
    # Antenna Mast
    objs.append(add_cyl(0, l * 0.25, canopy_z + h * 0.15, 0.04, h * 0.15, 8))
    # Exhaust stacks
    for s in [-1, 1]:
        objs.append(add_cyl_y(s * cowl_r * 0.8, cowl_y - l * 0.1, fuse_z - fuse_r * 0.7, 0.08, l * 0.12, 8))
    # Pitot tube
    objs.append(add_cyl_y(w * 0.48, l * 0.05, wing_z, 0.02, l * 0.05, 6))

    # ── JOIN & FINALIZE ───────────────────────────────────
    aircraft = join_objects(objs, f"TBF_Avenger")
    # Navy Dark Blue-Grey Paint Scheme
    mat = create_material("US_Navy_Blue", (0.18, 0.24, 0.32, 1.0), metallic=0.1, roughness=0.7)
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
    
    # Dimensions based on specs
    l, w, h = 12.2, 16.5, 4.6
    fuse_z = 2.4
    fuse_r = 1.15
    
    # ── FUSELAGE ────────────────────────────────────────
    # Main robust barrel-shaped fuselage
    objs.append(add_fuselage(0, 0.2, fuse_z, l * 0.9, fuse_r, nose_taper=0.15, tail_taper=0.85))
    
    # Engine Cowling (Radial)
    cowl_y = l * 0.42
    cowl_r = fuse_r * 1.05
    objs.append(add_cyl_y(0, cowl_y - 0.4, fuse_z, cowl_r, 1.0, 32))
    objs.append(add_cone(0, cowl_y + 0.1, fuse_z, cowl_r, cowl_r * 0.85, 0.2, 32)) # Front lip
    
    # Cowl Flaps
    for i in range(16):
        angle = i * (2 * _math.pi / 16)
        fx = _math.cos(angle) * cowl_r
        fz = fuse_z + _math.sin(angle) * cowl_r
        objs.append(add_box(fx, cowl_y - 0.85, fz, 0.05, 0.2, 0.3))

    # ── PROPULSION ──────────────────────────────────────
    objs.append(add_propeller(0, cowl_y + 0.2, fuse_z, 1.85, blades=3, hub_radius=0.25))
    # Spinner
    objs.append(add_cone(0, cowl_y + 0.2, fuse_z, 0.25, 0.05, 0.4, 16))

    # ── CANOPY & TURRET ─────────────────────────────────
    # Long greenhouse canopy
    objs.append(add_canopy(0, 1.2, fuse_z + fuse_r * 0.65, 4.2, 0.95, 0.75, style='greenhouse'))
    
    # Dorsal Ball Turret
    turret_y = -1.5
    objs.append(add_cyl(0, turret_y, fuse_z + fuse_r * 0.5, 0.65, 0.6, 24))
    objs.append(add_beveled_box(0, turret_y, fuse_z + fuse_r * 1.0, 0.5, 0.5, 0.4, 0.2)) # Glass top
    objs.append(add_cyl_y(0.2, turret_y + 0.3, fuse_z + fuse_r * 0.9, 0.04, 1.2, 8)) # Gun barrel

    # ── WINGS ───────────────────────────────────────────
    wing_root_y = 0.4
    wing_span = w * 0.5
    # Inner wing sections (roots)
    objs.append(add_wing(fuse_r * 0.8, wing_root_y, fuse_z - 0.3, wing_span * 0.3, 3.2, 3.0, thickness=0.14, side='right'))
    objs.append(add_wing(-fuse_r * 0.8, wing_root_y, fuse_z - 0.3, wing_span * 0.3, 3.2, 3.0, thickness=0.14, side='left'))
    
    # Outer wing sections with dihedral and sweep
    objs.append(add_wing(fuse_r * 0.8 + wing_span * 0.3, wing_root_y - 0.1, fuse_z - 0.3, wing_span * 0.7, 3.0, 1.6, sweep=3, dihedral=6, side='right'))
    objs.append(add_wing(-fuse_r * 0.8 - wing_span * 0.3, wing_root_y - 0.1, fuse_z - 0.3, wing_span * 0.7, 3.0, 1.6, sweep=3, dihedral=6, side='left'))

    # ── LANDING GEAR (Robust Fixed Variant) ─────────────
    for s in [-1, 1]:
        gx = s * 2.2
        gy = wing_root_y + 0.8
        gz = fuse_z - 1.2
        # Strut fairing (large spat)
        objs.append(add_beveled_box(gx, gy, gz + 0.4, 0.25, 0.8, 0.8, 0.2))
        # Wheel spat/fairing
        objs.append(add_beveled_box(gx, gy + 0.1, gz - 0.4, 0.35, 1.1, 0.6, 0.3))
        # Wheel itself
        objs.append(add_cyl_y(gx, gy + 0.1, gz - 0.4, 0.45, 0.3, 16, elev_deg=90))

    # ── TAIL SECTION ────────────────────────────────────
    tail_y = -l * 0.45
    # Vertical Stabilizer (Tall and angular)
    objs.append(add_tail_surface(0, tail_y, fuse_z + 1.2, 2.6, 2.4, thickness=0.08, vertical=True))
    # Horizontal Stabilizers
    objs.append(add_tail_surface(0, tail_y + 0.2, fuse_z + 0.3, 3.2, 1.8, thickness=0.06, vertical=False))
    
    # Tailhook (Stowed)
    objs.append(add_cyl_y(0, tail_y - 0.2, fuse_z - 0.5, 0.04, 1.5, 8))

    # ── TORPEDO (External Mount) ────────────────────────
    torp_y = 0.5
    torp_z = fuse_z - fuse_r - 0.2
    torp_r = 0.28
    torp_len = 5.2
    
    # Mounting rack/bay doors (open)
    objs.append(add_beveled_box(0, torp_y, fuse_z - fuse_r * 0.7, 0.7, 2.5, 0.3, 0.1))
    
    # Torpedo Body
    objs.append(add_cyl_y(0, torp_y, torp_z, torp_r, torp_len * 0.7, 24))
    objs.append(add_cone(0, torp_y + torp_len * 0.4, torp_z, torp_r, 0.1, 0.6, 20)) # Nose
    objs.append(add_cone(0, torp_y - torp_len * 0.4, torp_z, torp_r, 0.05, 0.8, 20)) # Tail cone
    
    # Torpedo Fins and Props
    for i in range(4):
        angle = i * (_math.pi / 2)
        tx = _math.cos(angle) * 0.4
        tz = torp_z + _math.sin(angle) * 0.4
        objs.append(add_box(tx * 0.5, torp_y - torp_len * 0.48, tz, 0.02, 0.4, 0.5 if i%2==0 else 0.02))
        if i%2!=0: objs.append(add_box(0, torp_y - torp_len * 0.48, tz * 1.0, 0.5, 0.4, 0.02))

    # ── FINALIZATION ────────────────────────────────────
    aircraft = join_objects(objs, "TBF_Avenger_Elite")
    mat = create_material("USN_SeaBlue", (0.12, 0.18, 0.28, 1.0), metallic=0.1, roughness=0.5)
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
    l, w, h = 10.2, 12.5, 4.9
    fuse_z = h * 0.45
    fuse_r = 1.06

    # ── FUSELAGE ──
    # Main streamlined body
    objs.append(add_fuselage(0, 0, fuse_z, l, fuse_r, nose_taper=0.15, tail_taper=0.85, segs=32))
    
    # Engine Cowling - Distinctive circular front with lip
    objs.append(add_cyl_y(0, l*0.46, fuse_z, fuse_r * 1.02, l*0.12, 64))
    # Cowl Flaps (Open position detail)
    for i in range(12):
        angle = i * (_math.pi * 2 / 12)
        objs.append(add_beveled_box(_math.cos(angle)*fuse_r, l*0.35, fuse_z + _math.sin(angle)*fuse_r, 0.15, 0.05, 0.3, 0.02))

    # ── ENGINE (R-2800 Double Wasp) ──
    objs.append(add_cyl_y(0, l*0.48, fuse_z, fuse_r*0.25, 0.2, 16)) # Gearbox
    for i in range(9):
        angle = i * (_math.pi * 2 / 9)
        objs.append(add_cyl_y(_math.cos(angle)*fuse_r*0.7, l*0.44, fuse_z + _math.sin(angle)*fuse_r*0.7, 0.15, 0.15, 12))
        angle2 = (i + 0.5) * (_math.pi * 2 / 9)
        objs.append(add_cyl_y(_math.cos(angle2)*fuse_r*0.7, l*0.40, fuse_z + _math.sin(angle2)*fuse_r*0.7, 0.15, 0.15, 12))

    # ── PROPELLER (4m Hamilton Standard) ──
    objs.append(add_propeller(0, l*0.52, fuse_z, 2.0, blades=3, hub_radius=0.25))
    objs.append(add_cone(0, l*0.52, fuse_z, 0.26, 0.05, 0.4, 24)) # Spinner

    # ── INVERTED GULL WING ──
    wing_y = l * 0.12
    root_chord = 2.7
    elbow_chord = 2.4
    tip_chord = 1.3
    
    inner_span = 1.6
    inner_dihedral = -35
    inner_dx = inner_span * _math.cos(_math.radians(inner_dihedral))
    inner_dz = inner_span * _math.sin(_math.radians(inner_dihedral))
    
    for s_val, side_str in [(-1, 'left'), (1, 'right')]:
        # 1. Inner Wing (Anhedral - Downward)
        objs.append(add_wing(s_val*0.8, wing_y, fuse_z - 0.2, inner_span, root_chord, elbow_chord, thickness=0.15, dihedral=inner_dihedral, side=side_str))
        
        # 2. Outer Wing (Dihedral - Upward)
        outer_x = s_val * (0.8 + inner_dx)
        outer_z = (fuse_z - 0.2) + inner_dz
        objs.append(add_wing(outer_x, wing_y, outer_z, (w/2 - 0.8 - inner_dx), elbow_chord, tip_chord, thickness=0.1, dihedral=9, side=side_str))
        
        # 3. Oil Cooler Intakes (Leading edge of inner wing)
        objs.append(add_beveled_box(s_val*1.3, wing_y + root_chord*0.48, fuse_z - 0.6, 0.4, 0.15, 0.25, 0.05))
        
        # 4. Weapons (6x .50 cal)
        for i in range(3):
            gun_x = outer_x + s_val * (1.2 + i*0.25)
            gun_z = outer_z + (1.2 + i*0.25) * _math.tan(_math.radians(9))
            objs.append(add_cyl_y(gun_x, wing_y + 1.2, gun_z, 0.03, 0.4, 8))

    # ── COCKPIT & CANOPY ──
    objs.append(add_canopy(0, -l*0.05, fuse_z + fuse_r*0.8, 1.8, 0.9, 0.65, style='bubble'))
    # Internal headrest/armor plate
    objs.append(add_beveled_box(0, -l*0.12, fuse_z + fuse_r*1.1, 0.3, 0.05, 0.4, 0.05))

    # ── TAIL SECTION ──
    # Vertical Stabilizer
    objs.append(add_tail_surface(0, -l*0.42, fuse_z + 0.6, 1.9, 1.6, vertical=True))
    # Horizontal Stabilizers
    for s_val in [-1, 1]:
        objs.append(add_tail_surface(s_val*0.3, -l*0.44, fuse_z + 0.1, 2.4, 1.3, vertical=False))

    # ── MILITARY GEAR ──
    # Tailhook (Stowed)
    objs.append(add_cyl_y(0, -l*0.46, fuse_z - 0.4, 0.05, 0.8, 8, elev_deg=-12))
    # Antenna Mast
    objs.append(add_cyl(0.08, l*0.12, fuse_z + fuse_r*1.0, 0.03, 0.7, 8))
    # Exhaust Stacks (Side of cowl)
    for s_val in [-1, 1]:
        for i in range(3):
            objs.append(add_cyl_y(s_val*fuse_r*0.95, l*0.32 - i*0.1, fuse_z - 0.3, 0.06, 0.25, 8, elev_deg=-15))
    
    # Drop Tank (Centerline)
    objs.append(add_fuselage(0, l*0.15, fuse_z - fuse_r*1.1, 2.5, 0.4, nose_taper=0.4, tail_taper=0.6))

    # Materials
    aircraft = join_objects(objs, "F4U_Corsair")
    mat = create_material("Sea_Blue_Gloss", (0.01, 0.03, 0.12, 1.0), metallic=0.2, roughness=0.15)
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
#  MAIN BUILDER (V3 — Multi-Material WW2 Color Zones)
# ============================================================
def create_ship(ship_type, output_path):
    clear_scene()

    # GAME-SCALE dimensions — REALISTIC NAVAL PROPORTIONS (Slender ~8:1 ratio)
    config = {
        'battleship':   (251, 36, 45),   # Bismarck-class
        'cruiser':      (205, 21, 35),   # Admiral Hipper-class (Slimmed from 24 to 21 for speed)
        'destroyer':    (115, 14, 25),   # Fletcher-class
        'torpedo_boat': ( 35,  7,  8),   # S-100 Schnellboot
        'submarine':    ( 67,  8, 12),   # Type VIIC U-boat
        'carrier':      (265, 38, 40),   # Essex-class
    }

    l, w, h = config.get(ship_type, (50, 10, 5))

    # ═══════════════════════════════════════════════════════════
    # STEP 1: Create hull
    # ═══════════════════════════════════════════════════════════
    hull_obj = create_hull(l, w, h * 1.0, ship_type)

    # ═══════════════════════════════════════════════════════════
    # STEP 2: Build superstructure
    # ═══════════════════════════════════════════════════════════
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

    # ═══════════════════════════════════════════════════════════
    # STEP 3: Create DECK PLANKING overlay (visible teak/steel deck)
    # ═══════════════════════════════════════════════════════════
    deck_objs = []
    if ship_type != 'submarine':  # Subs don't have exposed decks
        fb = HULL_PARAMS.get(ship_type, {}).get('freeboard', 0)
        # Deck plating -- full-length slab at freeboard height
        deck_len = l * 0.92  # Cover nearly full hull from bow to stern
        deck_beam = w * 0.85  # Wide deck coverage
        deck_thick = 0.2
        d = add_box(0, 0, fb + deck_thick/2, deck_beam/2, deck_len/2, deck_thick)
        deck_objs.append(d)

    # ═══════════════════════════════════════════════════════════
    # STEP 4: WATERLINE BOOT-TOPPING (V16: REMOVED FOR CLEAN LOOK)
    # ═══════════════════════════════════════════════════════════
    waterline_objs = []

    # ═══════════════════════════════════════════════════════════
    # STEP 5: Join & Apply Materials (V3 Multi-Material System)
    # ═══════════════════════════════════════════════════════════

    # --- WW2 Color Schemes (EXTREME CONTRAST for top-down visibility) ---
    hull_colors = {
        'battleship':   (0.32, 0.32, 0.34, 1.0),  # Medium grey steel
        'cruiser':      (0.34, 0.34, 0.36, 1.0),
        'destroyer':    (0.36, 0.36, 0.38, 1.0),
        'torpedo_boat': (0.28, 0.30, 0.28, 1.0),
        'submarine':    (0.14, 0.14, 0.16, 1.0),
        'carrier':      (0.30, 0.30, 0.32, 1.0),
    }
    superstructure_colors = {
        'battleship':   (0.55, 0.55, 0.55, 1.0),  # Neutral grey (no warm bias)
        'cruiser':      (0.56, 0.56, 0.56, 1.0),
        'destroyer':    (0.58, 0.58, 0.58, 1.0),
        'torpedo_boat': (0.48, 0.48, 0.48, 1.0),
        'submarine':    (0.32, 0.32, 0.32, 1.0),
        'carrier':      (0.52, 0.52, 0.52, 1.0),
    }
    deck_colors = {
        'battleship':   (0.58, 0.42, 0.22, 1.0),  # Rich warm teak
        'cruiser':      (0.55, 0.40, 0.20, 1.0),
        'destroyer':    (0.48, 0.40, 0.30, 1.0),
        'torpedo_boat': (0.52, 0.40, 0.22, 1.0),
        'submarine':    (0.20, 0.18, 0.16, 1.0),
        'carrier':      (0.45, 0.45, 0.45, 1.0),  # Neutral grey flight deck
    }
    turret_colors = {
        'battleship':   (0.18, 0.18, 0.22, 1.0),  # VERY dark blue-steel
        'cruiser':      (0.20, 0.20, 0.24, 1.0),
        'destroyer':    (0.22, 0.22, 0.26, 1.0),
        'torpedo_boat': (0.16, 0.16, 0.20, 1.0),
        'submarine':    (0.12, 0.12, 0.16, 1.0),
        'carrier':      (0.18, 0.18, 0.22, 1.0),
    }
    funnel_colors = {
        'battleship':   (0.08, 0.06, 0.05, 1.0),  # Near-black soot
        'cruiser':      (0.10, 0.08, 0.06, 1.0),
        'destroyer':    (0.12, 0.10, 0.08, 1.0),
        'torpedo_boat': (0.07, 0.06, 0.05, 1.0),
        'submarine':    (0.05, 0.05, 0.04, 1.0),
        'carrier':      (0.09, 0.07, 0.06, 1.0),
    }
    gun_colors = {
        'battleship':   (0.06, 0.06, 0.08, 1.0),  # Black gun steel
        'cruiser':      (0.08, 0.08, 0.10, 1.0),
        'destroyer':    (0.10, 0.10, 0.12, 1.0),
        'torpedo_boat': (0.05, 0.05, 0.06, 1.0),
        'submarine':    (0.04, 0.04, 0.05, 1.0),
        'carrier':      (0.07, 0.07, 0.09, 1.0),
    }
    waterline_color = (0.50, 0.14, 0.08, 1.0)      # Deep rust red

    # --- Create materials (v3 = force new materials, bypass cache) ---
    hull_mat = create_material(f"{ship_type}_hull_v3", hull_colors.get(ship_type, (0.3, 0.3, 0.3, 1.0)), 0.6, 0.5)
    super_mat = create_material(f"{ship_type}_super_v3", superstructure_colors.get(ship_type, (0.4, 0.4, 0.4, 1.0)), 0.3, 0.6)
    deck_tex = 'plank' if ship_type in ['battleship', 'cruiser', 'torpedo_boat'] else None
    deck_mat = create_material(f"{ship_type}_deck_v3", deck_colors.get(ship_type, (0.25, 0.2, 0.15, 1.0)), 0.1, 0.75, texture_type=deck_tex)
    turret_mat = create_material(f"{ship_type}_turret_v3", turret_colors.get(ship_type, (0.18, 0.18, 0.22, 1.0)), 0.7, 0.4)
    funnel_mat = create_material(f"{ship_type}_funnel_v3", funnel_colors.get(ship_type, (0.08, 0.06, 0.05, 1.0)), 0.5, 0.5)
    gun_mat = create_material(f"{ship_type}_gun_v3", gun_colors.get(ship_type, (0.06, 0.06, 0.08, 1.0)), 0.8, 0.3)
    wl_mat = create_material(f"{ship_type}_waterline_v3", waterline_color, 0.30, 0.70)

    # --- Join hull (hull material) ---
    hull_obj.data.materials.clear()
    hull_obj.data.materials.append(hull_mat)

    # --- Sort detail objects by component type ---
    turret_objs = [o for o in detail_objs if o.name.startswith("Turret_")]
    funnel_objs = [o for o in detail_objs if o.name.startswith("Funnel_")]
    gun_objs = [o for o in detail_objs if o.name.startswith("Gun_")]
    mast_objs = [o for o in detail_objs if o.name.startswith("Mast_")]
    # Everything else is generic superstructure
    tagged_names = {"Turret_", "Funnel_", "Gun_", "Mast_"}
    struct_objs = [o for o in detail_objs if not any(o.name.startswith(t) for t in tagged_names)]

    # For carrier, separate flight deck objects
    if ship_type == 'carrier':
        fd_objs = [o for o in struct_objs if "FlightDeck" in o.name]
        struct_objs = [o for o in struct_objs if "FlightDeck" not in o.name]
        deck_objs += fd_objs

    # --- Join each component group with its own material ---
    def _join_with_mat(objs_list, name, mat):
        if not objs_list:
            return None
        mesh = join_objects(objs_list, name)
        if mesh:
            mesh.data.materials.clear()
            mesh.data.materials.append(mat)
            mesh.parent = hull_obj
        return mesh

    turret_mesh = _join_with_mat(turret_objs, f"turrets_{ship_type}", turret_mat)
    funnel_mesh = _join_with_mat(funnel_objs, f"funnels_{ship_type}", funnel_mat)
    gun_mesh = _join_with_mat(gun_objs, f"guns_{ship_type}", gun_mat)
    mast_mesh = _join_with_mat(mast_objs, f"masts_{ship_type}", hull_mat)  # Masts use hull grey (not bright white super)
    super_mesh = _join_with_mat(struct_objs, f"super_{ship_type}", super_mat)

    # --- Join deck planking (deck material) ---
    deck_mesh = None
    if deck_objs:
        deck_mesh = join_objects(deck_objs, f"deck_{ship_type}")
        if deck_mesh:
            deck_mesh.data.materials.clear()
            deck_mesh.data.materials.append(deck_mat)
            deck_mesh.parent = hull_obj

    # --- Join waterline boot-topping (red material) ---
    wl_mesh = None
    if waterline_objs:
        wl_mesh = join_objects(waterline_objs, f"waterline_{ship_type}")
        if wl_mesh:
            wl_mesh.data.materials.clear()
            wl_mesh.data.materials.append(wl_mat)
            wl_mesh.parent = hull_obj

    # --- White runway markings (carrier only) ---
    markings_mesh = None
    if marking_objs:
        markings_mesh = join_objects(marking_objs, f"markings_{ship_type}")
        white_mat = create_material("runway_white", (0.9, 0.9, 0.85, 1.0), 0.1, 0.8)
        if markings_mesh:
            markings_mesh.data.materials.clear()
            markings_mesh.data.materials.append(white_mat)
            markings_mesh.parent = hull_obj

    # --- V27: JOINED MULTI-SLOT MESH (For reliable loading) ---
    all_parts = [super_mesh, turret_mesh, funnel_mesh, gun_mesh, mast_mesh, deck_mesh, wl_mesh, markings_mesh]
    
    # ═══════════════════════════════════════════════════════════
    # STEP 6: Master Grade Final Join & Export
    # ═══════════════════════════════════════════════════════════
    bpy.ops.object.select_all(action='DESELECT')
    
    # 1. Apply transforms to EVERYTHING first (Crucial for correct join)
    for obj in [hull_obj] + [p for p in all_parts if p]:
        if obj:
            obj.select_set(True)
            for child in obj.children_recursive:
                child.select_set(True)
    
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    
    # 2. Explicitly Join all major part meshes into the hull
    bpy.ops.object.select_all(action='DESELECT')
    hull_obj.select_set(True)
    bpy.context.view_layer.objects.active = hull_obj
    
    for part in all_parts:
        if part: part.select_set(True)
    
    # Also select any loose children of the hull (turrets, masts, etc.)
    for child in hull_obj.children_recursive:
        child.select_set(True)
        
    bpy.ops.object.join()
    
    # 3. Finalize the composite mesh
    finalize_model(hull_obj)

    file_path = os.path.join(output_path, f"ship_{ship_type}_v24.glb")
    bpy.ops.object.select_all(action='DESELECT')
    hull_obj.select_set(True)
    bpy.context.view_layer.objects.active = hull_obj

    # CRITICAL: Rotate for game coordinates
    hull_obj.rotation_euler[2] = math.pi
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
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=file_path,
            export_format='GLB',
            use_selection=True,
            export_normals=True,
        )
    print(f"✅ Exported Master Grade Joined {ship_type} to {file_path}")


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
