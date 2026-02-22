"""
WW2 Tank Generator V5.0 — High-Detail Part-Based Export
Upgraded: Doubled segments (48), weld seam lines, rivet strips, tow cables,
hollow barrel tips, and enhanced armor plate detail.
Exports separate GLB files for Hull, Turret, and Tracks to support ECS hierarchy.
Fixed Coordinate System: Z-Up, Y-Forward, X-Right.
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

# ============================================================
#  UTILITIES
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

def create_track_material(name):
    """Dark rubber/steel track material."""
    return create_material(name, (0.08, 0.07, 0.06, 1.0), metallic=0.7, roughness=0.4)

def create_gun_material(name):
    """Dark metallic gun barrel material."""
    return create_material(name, (0.15, 0.14, 0.13, 1.0), metallic=0.85, roughness=0.25)

def finalize_mesh_part(obj, name):
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    obj.name = name
    bpy.ops.object.shade_smooth()
    
    # Mark sharp edges BEFORE subdivision to preserve armor plate look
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
    subsurf.levels = 2
    subsurf.render_levels = 3
    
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
#  GEOMETRY HELPERS
# ============================================================
def add_solid_box(bm, cx, cy, cz, sx, sy, sz):
    bmesh.ops.create_cube(bm, size=2, matrix=Matrix.Translation((cx, cy, cz)) @ Matrix.Diagonal((sx, sy, sz, 1)))

def add_solid_cyl(bm, cx, cy, cz, radius, height, axis='Z', segs=48):
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, 
                         radius1=radius, radius2=radius, depth=height,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def add_wheel(bm, cx, cy, cz, radius, width, axis='X', segs=48):
    """Road wheel with hub cap and rim ring for realistic appearance."""
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    # Tire (main wheel body)
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=radius, radius2=radius, depth=width,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)
    # Hub cap (smaller cylinder on face, raised)
    hub_r = radius * 0.45
    hub_offset = width * 0.5 + 0.01
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=hub_r, radius2=hub_r, depth=0.04,
                         matrix=Matrix.Translation((cx + hub_offset if axis=='X' else cx,
                                                     cy + hub_offset if axis=='Y' else cy,
                                                     cz + hub_offset if axis=='Z' else cz)) @ rot)
    # Rim ring (torus-like, larger rim edge)
    rim_r = radius * 0.85
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=rim_r, radius2=rim_r, depth=width * 1.08,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def add_sloped_box(bm, cx, cy, cz, sx, sy, sz, slope_y_angle=0, slope_x_angle=0):
    """Create a box and rotate it for sloped armor plates."""
    mat = Matrix.Translation((cx, cy, cz))
    if slope_y_angle:
        mat = mat @ Matrix.Rotation(math.radians(slope_y_angle), 4, 'X')
    if slope_x_angle:
        mat = mat @ Matrix.Rotation(math.radians(slope_x_angle), 4, 'Y')
    bmesh.ops.create_cube(bm, size=2, matrix=mat @ Matrix.Diagonal((sx, sy, sz, 1)))

# ============================================================
#  V5.0 DETAIL FUNCTIONS — Weld Seams, Rivets, Tow Cables
# ============================================================
import random as _rng

def add_weld_seam(bm, start, end, width=0.008, height=0.005):
    """Add a raised weld seam line between two 3D points."""
    sx, sy, sz = start
    ex, ey, ez = end
    dx, dy, dz = ex - sx, ey - sy, ez - sz
    length = math.sqrt(dx*dx + dy*dy + dz*dz)
    if length < 0.001: return
    cx, cy, cz = (sx+ex)/2, (sy+ey)/2, (sz+ez)/2
    # Determine rotation axis
    angle_y = math.atan2(dx, dy)
    angle_x = math.atan2(dz, math.sqrt(dx*dx + dy*dy))
    mat = (Matrix.Translation((cx, cy, cz)) @
           Matrix.Rotation(angle_y, 4, 'Z') @
           Matrix.Rotation(-angle_x, 4, 'X'))
    bmesh.ops.create_cube(bm, size=2, matrix=mat @ Matrix.Diagonal((width, length/2, height, 1)))

def add_rivet_strip(bm, start, end, count=8, radius=0.006):
    """Add a row of small rivet dots between two points."""
    sx, sy, sz = start
    ex, ey, ez = end
    for i in range(count):
        t = (i + 0.5) / count
        px = sx + (ex - sx) * t
        py = sy + (ey - sy) * t
        pz = sz + (ez - sz) * t
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=radius,
                                   matrix=Matrix.Translation((px, py, pz)))

def add_tow_cable(bm, attach_l, attach_r, sag=0.04, radius=0.008, segs=12):
    """Add a thin draped cable between two attachment points."""
    sx, sy, sz = attach_l
    ex, ey, ez = attach_r
    pts = []
    for i in range(segs + 1):
        t = i / segs
        px = sx + (ex - sx) * t
        py = sy + (ey - sy) * t
        # Catenary sag
        sagv = -sag * (4 * t * (1 - t))
        pz = sz + (ez - sz) * t + sagv
        pts.append((px, py, pz))
    # Build as chain of small cylinders
    for i in range(len(pts) - 1):
        p0, p1 = pts[i], pts[i+1]
        cx, cy, cz = (p0[0]+p1[0])/2, (p0[1]+p1[1])/2, (p0[2]+p1[2])/2
        dx, dy, dz = p1[0]-p0[0], p1[1]-p0[1], p1[2]-p0[2]
        seg_len = math.sqrt(dx*dx + dy*dy + dz*dz)
        if seg_len < 0.001: continue
        angle_z = math.atan2(dx, dy)
        angle_x = math.atan2(dz, math.sqrt(dx*dx + dy*dy))
        mat = (Matrix.Translation((cx, cy, cz)) @
               Matrix.Rotation(angle_z, 4, 'Z') @
               Matrix.Rotation(-angle_x, 4, 'X'))
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=8,
                             radius1=radius, radius2=radius, depth=seg_len,
                             matrix=mat)

def add_hollow_barrel_tip(bm, cx, cy, cz, outer_r, inner_r, depth=0.06, axis='Y', segs=48):
    """Add a hollow barrel bore at the muzzle end."""
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    # Outer ring
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=outer_r, radius2=outer_r, depth=depth,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)
    # Inner bore (will be part of mesh, not boolean)
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=inner_r, radius2=inner_r, depth=depth * 2,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def add_hull_details_v5(bm, s):
    """V5 hull details: weld seams along plate joins, rivet strips, tow hooks."""
    l, w, h = s['l'], s['w'], s['h']
    hl, hw = l/2, w/2
    hf = s.get('hull_floor', h * 0.25)
    
    # Weld seams along major armor plate joins
    # Front glacis horizontal weld
    add_weld_seam(bm, (-hw, hl*0.6, h*0.6), (hw, hl*0.6, h*0.6))
    # Side plate vertical welds
    for x_sign in [-1, 1]:
        x = hw * x_sign * 0.98
        add_weld_seam(bm, (x, -hl*0.3, hf), (x, -hl*0.3, h*0.7))
        add_weld_seam(bm, (x, hl*0.3, hf), (x, hl*0.3, h*0.7))
    
    # Rivet strips on side plates
    for x_sign in [-1, 1]:
        x = hw * x_sign * 0.99
        add_rivet_strip(bm, (x, -hl*0.4, h*0.5), (x, hl*0.4, h*0.5), count=10)
    
    # Tow cable on front glacis
    cable_z = h * 0.35
    add_tow_cable(bm, (-hw*0.7, hl*0.9, cable_z), (hw*0.7, hl*0.9, cable_z), sag=0.03)
    
    # Rear tow hooks (small cylinders)
    for x_off in [-hw*0.5, hw*0.5]:
        add_solid_cyl(bm, x_off, -hl*0.95, h*0.3, 0.015, 0.03, axis='Y')

def add_detailed_hull(bm, s):
    """Build hull geometry. Each tank has UNIQUE construction.
    Hull sits ABOVE the track line (hull_floor > 0) so wheels are visible."""
    name = s['name']
    l, w, h = s['l'], s['w'], s['h']
    hl, hw = l/2, w/2
    
    # Hull floor sits above ground — THIS is why wheels were invisible before
    hf = s.get('hull_floor', h * 0.25)  # floor height above ground
    
    if name == "Tiger I":
        # TIGER: Boxy hull with CLEAR lower tub + upper sponson overhang
        # Lower tub (narrower, sits between tracks)
        add_solid_box(bm, 0, 0, hf + h*0.15, hw*0.60, hl*0.95, h*0.15)
        # Upper sponson (WIDER — overhangs tracks)
        add_solid_box(bm, 0, 0, hf + h*0.50, hw*0.95, hl*0.90, h*0.25)
        # Engine deck (rear 40%) — raised grilles
        add_solid_box(bm, 0, -hl*0.35, hf + h*0.72, hw*0.80, hl*0.40, 0.08)
        # Front vertical glacis plate (Tiger had no slope!)
        add_solid_box(bm, 0, hl*0.88, hf + h*0.40, hw*0.70, 0.15, h*0.35)
        # Exhaust pipes (rear)
        add_solid_cyl(bm, hw*0.55, -hl*0.80, hf + h*0.82, 0.10, 1.0, axis='Y')
        add_solid_cyl(bm, -hw*0.55, -hl*0.80, hf + h*0.82, 0.10, 1.0, axis='Y')
        # Driver/radio plates (front)
        add_solid_box(bm, hw*0.35, hl*0.80, hf + h*0.55, 0.15, 0.15, 0.12)
        add_solid_box(bm, -hw*0.35, hl*0.80, hf + h*0.55, 0.15, 0.15, 0.12)
        # === DETAILS ===
        # Commander's hatch (circular, rear-right of deck)
        add_solid_cyl(bm, hw*0.40, -hl*0.10, hf + h*0.78, 0.22, 0.04, axis='Z')
        # Loader's hatch (rear-left)
        add_solid_cyl(bm, -hw*0.40, -hl*0.10, hf + h*0.78, 0.22, 0.04, axis='Z')
        # Periscope blocks on hatches
        add_solid_box(bm, hw*0.40, -hl*0.05, hf + h*0.82, 0.06, 0.06, 0.04)
        add_solid_box(bm, -hw*0.40, -hl*0.05, hf + h*0.82, 0.06, 0.06, 0.04)
        # Engine grille mesh (recessed on deck)
        add_solid_box(bm, hw*0.25, -hl*0.50, hf + h*0.72, 0.28, 0.25, 0.02)
        add_solid_box(bm, -hw*0.25, -hl*0.50, hf + h*0.72, 0.28, 0.25, 0.02)
        # Tow hooks (front)
        add_solid_cyl(bm, hw*0.50, hl*0.95, hf + h*0.15, 0.04, 0.10, axis='X')
        add_solid_cyl(bm, -hw*0.50, hl*0.95, hf + h*0.15, 0.04, 0.10, axis='X')
        # Tow hooks (rear)
        add_solid_cyl(bm, hw*0.50, -hl*0.95, hf + h*0.15, 0.04, 0.10, axis='X')
        add_solid_cyl(bm, -hw*0.50, -hl*0.95, hf + h*0.15, 0.04, 0.10, axis='X')
        # Tool rack (left sponson — picks and shovels)
        add_solid_box(bm, -hw*0.92, hl*0.20, hf + h*0.65, 0.04, 0.50, 0.06)
        add_solid_cyl(bm, -hw*0.96, hl*0.10, hf + h*0.65, 0.02, 1.0, axis='Y')
        # Track links (spare, on glacis front)
        add_solid_box(bm, 0, hl*0.92, hf + h*0.55, hw*0.30, 0.08, 0.12)
        # S-mine launchers (on sponson edges)
        add_solid_cyl(bm, hw*0.90, hl*0.35, hf + h*0.75, 0.05, 0.15, axis='Z')
        add_solid_cyl(bm, -hw*0.90, hl*0.35, hf + h*0.75, 0.05, 0.15, axis='Z')
        # Headlamp (front-left)
        add_solid_cyl(bm, -hw*0.55, hl*0.92, hf + h*0.60, 0.06, 0.06, axis='Y')
        # Antenna mount (rear right)
        add_solid_cyl(bm, hw*0.60, -hl*0.65, hf + h*0.78, 0.02, 0.40, axis='Z')
        
    elif name == "Panther":
        # PANTHER: Sloped glacis, sloped sides, long hull
        # Lower hull tub
        add_solid_box(bm, 0, -hl*0.05, hf + h*0.12, hw*0.55, hl*0.90, h*0.12)
        # Upper hull body
        add_solid_box(bm, 0, -hl*0.15, hf + h*0.48, hw*0.80, hl*0.65, h*0.22)
        # SLOPED GLACIS — 55° = THE Panther signature
        add_sloped_box(bm, 0, hl*0.50, hf + h*0.38, hw*0.75, hl*0.30, h*0.20, slope_y_angle=-35)
        # Lower glacis nose
        add_sloped_box(bm, 0, hl*0.80, hf + h*0.10, hw*0.55, hl*0.12, h*0.18, slope_y_angle=-55)
        # Engine deck
        add_solid_box(bm, 0, -hl*0.50, hf + h*0.62, hw*0.75, hl*0.35, 0.06)
        # Side sponsons
        add_solid_box(bm, hw*0.90, -hl*0.05, hf + h*0.32, 0.06, hl*0.75, h*0.20)
        add_solid_box(bm, -hw*0.90, -hl*0.05, hf + h*0.32, 0.06, hl*0.75, h*0.20)
        # Exhaust grilles
        add_solid_box(bm, hw*0.40, -hl*0.85, hf + h*0.58, 0.30, 0.12, 0.10)
        add_solid_box(bm, -hw*0.40, -hl*0.85, hf + h*0.58, 0.30, 0.12, 0.10)
        # === DETAILS ===
        # Commander's cupola ring (raised)
        add_solid_cyl(bm, hw*0.35, -hl*0.15, hf + h*0.72, 0.22, 0.06, axis='Z')
        # Loader's hatch
        add_solid_cyl(bm, -hw*0.35, -hl*0.15, hf + h*0.72, 0.20, 0.04, axis='Z')
        # Periscope blocks (3 on front deck)
        add_solid_box(bm, 0, hl*0.30, hf + h*0.72, 0.06, 0.06, 0.05)
        add_solid_box(bm, hw*0.20, hl*0.25, hf + h*0.72, 0.06, 0.06, 0.05)
        add_solid_box(bm, -hw*0.20, hl*0.25, hf + h*0.72, 0.06, 0.06, 0.05)
        # Engine air intakes (raised boxes on rear deck)
        add_solid_box(bm, hw*0.30, -hl*0.55, hf + h*0.68, 0.20, 0.18, 0.06)
        add_solid_box(bm, -hw*0.30, -hl*0.55, hf + h*0.68, 0.20, 0.18, 0.06)
        # Tool rack (shovel and axe on hull side)
        add_solid_cyl(bm, hw*0.88, hl*0.10, hf + h*0.55, 0.02, 0.80, axis='Y')
        add_solid_cyl(bm, hw*0.88, -hl*0.30, hf + h*0.55, 0.02, 0.50, axis='Y')
        # Spare track links (on glacis)
        add_solid_box(bm, 0, hl*0.65, hf + h*0.50, hw*0.25, 0.06, 0.10)
        # Tow hooks (front)
        add_solid_cyl(bm, hw*0.40, hl*0.95, hf + h*0.12, 0.04, 0.10, axis='X')
        add_solid_cyl(bm, -hw*0.40, hl*0.95, hf + h*0.12, 0.04, 0.10, axis='X')
        # Headlamp
        add_solid_cyl(bm, -hw*0.50, hl*0.70, hf + h*0.55, 0.06, 0.06, axis='Y')
        # Zimmerit paste strips (texture bumps on upper hull sides)
        for i in range(6):
            ypos = hl*-0.35 + i * hl*0.15
            add_solid_box(bm, hw*0.82, ypos, hf + h*0.45, 0.02, 0.05, h*0.15)
            add_solid_box(bm, -hw*0.82, ypos, hf + h*0.45, 0.02, 0.05, h*0.15)
        
    elif name in ("M4 Sherman", "Sherman Firefly"):
        # SHERMAN: TALLEST WW2 tank
        add_solid_box(bm, 0, -l*0.05, hf + h*0.32, hw*0.82, hl*0.85, h*0.32)
        # Upper hull step
        add_solid_box(bm, 0, hl*0.15, hf + h*0.62, hw*0.78, hl*0.55, h*0.14)
        # Front glacis (47° sloped)
        add_sloped_box(bm, 0, hl*0.72, hf + h*0.40, hw*0.72, 0.22, h*0.28, slope_y_angle=-30)
        # Rear hull
        add_solid_box(bm, 0, -hl*0.88, hf + h*0.32, hw*0.65, 0.12, h*0.22)
        # Sponson shelves
        add_solid_box(bm, 0, 0, hf + h*0.04, hw, hl*0.88, 0.05)
        # FRONT TRANSMISSION HOUSING
        add_solid_box(bm, 0, hl*0.88, hf + h*0.08, hw*0.42, 0.35, h*0.20)
        # Hull MG ball mount
        add_solid_cyl(bm, hw*0.45, hl*0.80, hf + h*0.58, 0.10, 0.12, axis='Y')
        # === DETAILS ===
        # Commander's hatch (top of turret basket area)
        add_solid_cyl(bm, hw*0.30, -hl*0.05, hf + h*0.78, 0.20, 0.04, axis='Z')
        # Loader's hatch
        add_solid_cyl(bm, -hw*0.30, -hl*0.05, hf + h*0.78, 0.18, 0.04, axis='Z')
        # Ventilator dome (center hull top)
        add_solid_cyl(bm, 0, hl*0.05, hf + h*0.80, 0.12, 0.06, axis='Z')
        # VVSS bogie housing details (3 per side)
        for i in range(3):
            ypos = hl*0.50 - i * hl*0.40
            add_solid_box(bm, hw*0.92, ypos, hf - 0.02, 0.08, 0.20, 0.12)
            add_solid_box(bm, -hw*0.92, ypos, hf - 0.02, 0.08, 0.20, 0.12)
        # Sand shields / fender returns
        add_solid_box(bm, hw*0.95, 0, hf + h*0.08, 0.03, hl*0.80, 0.08)
        add_solid_box(bm, -hw*0.95, 0, hf + h*0.08, 0.03, hl*0.80, 0.08)
        # Tow hooks
        add_solid_cyl(bm, hw*0.30, hl*0.95, hf + h*0.05, 0.04, 0.10, axis='X')
        add_solid_cyl(bm, -hw*0.30, hl*0.95, hf + h*0.05, 0.04, 0.10, axis='X')
        # Pioneer tools (right sponson)
        add_solid_cyl(bm, hw*0.92, hl*0.10, hf + h*0.15, 0.02, 0.80, axis='Y')  # shovel
        add_solid_cyl(bm, hw*0.92, -hl*0.30, hf + h*0.15, 0.02, 0.50, axis='Y')  # pick
        # Headlamps (both sides of front)
        add_solid_cyl(bm, hw*0.50, hl*0.85, hf + h*0.55, 0.06, 0.06, axis='Y')
        add_solid_cyl(bm, -hw*0.50, hl*0.85, hf + h*0.55, 0.06, 0.06, axis='Y')
        # Spare track links (on glacis front)
        add_solid_box(bm, 0, hl*0.80, hf + h*0.50, hw*0.25, 0.06, 0.10)
        # Antenna mount (rear right)
        add_solid_cyl(bm, hw*0.55, -hl*0.70, hf + h*0.78, 0.02, 0.50, axis='Z')
        # Engine exhaust muffler (rear left, horizontal)
        add_solid_cyl(bm, -hw*0.40, -hl*0.80, hf + h*0.55, 0.08, 0.60, axis='Y')
        if name == "Sherman Firefly":
            # Firefly: counterweight box on turret rear
            add_solid_box(bm, 0, -hl*0.15, hf + h*0.82, 0.35, 0.25, 0.15)
        
    elif name == "T-34/85":
        # T-34: WEDGE-shaped hull — LOW profile, extreme 60° glacis
        add_solid_box(bm, 0, -hl*0.10, hf + h*0.15, hw*0.55, hl*0.88, h*0.15)
        add_solid_box(bm, 0, -hl*0.15, hf + h*0.42, hw*0.72, hl*0.62, h*0.12)
        # SLOPED GLACIS — 60°
        add_sloped_box(bm, 0, hl*0.42, hf + h*0.32, hw*0.65, hl*0.32, h*0.15, slope_y_angle=-40)
        add_sloped_box(bm, 0, hl*0.78, hf + h*0.05, hw*0.48, hl*0.15, h*0.18, slope_y_angle=-60)
        # Engine deck
        add_solid_box(bm, 0, -hl*0.48, hf + h*0.52, hw*0.62, hl*0.35, 0.05)
        # EXTERNAL FUEL TANKS (large!)
        add_solid_cyl(bm, hw*0.82, -hl*0.22, hf + h*0.35, 0.20, 1.2, axis='Y')
        add_solid_cyl(bm, -hw*0.82, -hl*0.22, hf + h*0.35, 0.20, 1.2, axis='Y')
        # === DETAILS ===
        # Driver's hatch (front left)
        add_solid_cyl(bm, -hw*0.30, hl*0.35, hf + h*0.52, 0.18, 0.05, axis='Z')
        # Driver's periscope
        add_solid_box(bm, -hw*0.30, hl*0.42, hf + h*0.55, 0.04, 0.04, 0.04)
        # Fuel tank mounting bands (straps)
        add_solid_box(bm, hw*0.82, -hl*0.05, hf + h*0.35, 0.22, 0.02, 0.22)
        add_solid_box(bm, hw*0.82, -hl*0.40, hf + h*0.35, 0.22, 0.02, 0.22)
        add_solid_box(bm, -hw*0.82, -hl*0.05, hf + h*0.35, 0.22, 0.02, 0.22)
        add_solid_box(bm, -hw*0.82, -hl*0.40, hf + h*0.35, 0.22, 0.02, 0.22)
        # Engine deck grilles/air intakes
        add_solid_box(bm, hw*0.25, -hl*0.45, hf + h*0.55, 0.18, 0.22, 0.03)
        add_solid_box(bm, -hw*0.25, -hl*0.45, hf + h*0.55, 0.18, 0.22, 0.03)
        # Exhaust outlets (rear, twin)
        add_solid_cyl(bm, hw*0.30, -hl*0.85, hf + h*0.40, 0.06, 0.25, axis='Y')
        add_solid_cyl(bm, -hw*0.30, -hl*0.85, hf + h*0.40, 0.06, 0.25, axis='Y')
        # Tow hooks
        add_solid_cyl(bm, hw*0.35, hl*0.92, hf + h*0.08, 0.04, 0.08, axis='X')
        add_solid_cyl(bm, -hw*0.35, hl*0.92, hf + h*0.08, 0.04, 0.08, axis='X')
        # Pioneer tools (hull right side)
        add_solid_cyl(bm, hw*0.75, hl*0.05, hf + h*0.50, 0.02, 0.70, axis='Y')
        # Headlamp (front right)
        add_solid_cyl(bm, hw*0.45, hl*0.50, hf + h*0.48, 0.05, 0.05, axis='Y')
        # Horn / siren (hull top)
        add_solid_cyl(bm, hw*0.15, hl*0.30, hf + h*0.55, 0.04, 0.08, axis='Z')
    
    elif name == "Panzer IV":
        # PZIV: Boxy hull with Schürzen
        add_solid_box(bm, 0, 0, hf + h*0.3, hw*0.8, hl*0.95, h*0.3)
        add_solid_box(bm, 0, hl*0.05, hf + h*0.6, hw*0.75, hl*0.65, h*0.12)
        # Schürzen
        add_solid_box(bm, hw*0.95, -hl*0.05, hf + h*0.2, 0.02, hl*0.7, h*0.25)
        add_solid_box(bm, -hw*0.95, -hl*0.05, hf + h*0.2, 0.02, hl*0.7, h*0.25)
        add_solid_box(bm, 0, hl*0.9, hf + h*0.35, hw*0.7, 0.1, h*0.25)
        # === DETAILS ===
        # Commander's cupola (raised drum)
        add_solid_cyl(bm, hw*0.30, -hl*0.10, hf + h*0.75, 0.20, 0.08, axis='Z')
        # Loader's rectangular hatch
        add_solid_box(bm, -hw*0.30, -hl*0.10, hf + h*0.73, 0.18, 0.15, 0.03)
        # Periscope blocks
        add_solid_box(bm, hw*0.30, -hl*0.02, hf + h*0.80, 0.05, 0.05, 0.04)
        # Engine grilles
        add_solid_box(bm, hw*0.25, -hl*0.55, hf + h*0.68, 0.22, 0.20, 0.03)
        add_solid_box(bm, -hw*0.25, -hl*0.55, hf + h*0.68, 0.22, 0.20, 0.03)
        # Exhaust (right side, horizontal muffler)
        add_solid_cyl(bm, hw*0.75, -hl*0.60, hf + h*0.55, 0.06, 0.80, axis='Y')
        # Pioneer tools
        add_solid_cyl(bm, -hw*0.82, hl*0.15, hf + h*0.50, 0.02, 0.70, axis='Y')
        # Headlamp
        add_solid_cyl(bm, -hw*0.55, hl*0.88, hf + h*0.55, 0.05, 0.05, axis='Y')
        # Smoke candles (rear)
        for i in range(3):
            add_solid_cyl(bm, hw*0.4 - i*hw*0.25, -hl*0.92, hf + h*0.40, 0.03, 0.12, axis='Y')
        # Antenna mount
        add_solid_cyl(bm, hw*0.50, -hl*0.55, hf + h*0.72, 0.02, 0.35, axis='Z')
    
    elif name == "Panzer III":
        # PZIII: Smaller, compact hull — DISTINCT from PzIV
        # Lower hull tub (narrower than PzIV)
        add_solid_box(bm, 0, 0, hf + h*0.25, hw*0.72, hl*0.92, h*0.25)
        # Upper superstructure — STEPPED and narrower than PzIV (distinctive feature)
        add_solid_box(bm, 0, hl*0.05, hf + h*0.52, hw*0.62, hl*0.65, h*0.12)
        # Front nose plate (angled, shorter than PzIV)
        add_sloped_box(bm, 0, hl*0.78, hf + h*0.35, hw*0.55, 0.12, h*0.18, slope_y_angle=-15)
        # Rear engine deck (lower profile than PzIV)
        add_solid_box(bm, 0, -hl*0.45, hf + h*0.58, hw*0.58, hl*0.35, 0.05)
        # Side sponson shelves (thinner than PzIV — no Schürzen!)
        add_solid_box(bm, 0, 0, hf + h*0.04, hw*0.88, hl*0.85, 0.04)
        # === DISTINCTIVE DETAILS ===
        # Commander's cupola — LARGER and more prominent than PzIV (8-sided, raised)
        add_solid_cyl(bm, hw*0.28, -hl*0.10, hf + h*0.68, 0.22, 0.10, axis='Z')
        # Cupola vision slits ring
        add_solid_cyl(bm, hw*0.28, -hl*0.10, hf + h*0.72, 0.24, 0.03, axis='Z')
        # Driver's visor (front left — distinctive folding armored plate)
        add_solid_box(bm, -hw*0.30, hl*0.72, hf + h*0.50, 0.14, 0.05, 0.08)
        # Radio operator visor (front right)
        add_solid_box(bm, hw*0.30, hl*0.72, hf + h*0.50, 0.14, 0.05, 0.08)
        # Hull MG ball mount (front right — distinctive sphere)
        add_solid_cyl(bm, hw*0.35, hl*0.80, hf + h*0.38, 0.08, 0.10, axis='Y')
        # PISTOL PORTS — 3 per side (PzIII signature — PzIV didn't have these!)
        for i in range(3):
            ypos = hl*0.30 - i * hl*0.30
            add_solid_cyl(bm, hw*0.64, ypos, hf + h*0.42, 0.04, 0.06, axis='X')
            add_solid_cyl(bm, -hw*0.64, ypos, hf + h*0.42, 0.04, 0.06, axis='X')
        # Engine grilles (slightly different pattern from PzIV)
        add_solid_box(bm, hw*0.20, -hl*0.48, hf + h*0.60, 0.16, 0.22, 0.03)
        add_solid_box(bm, -hw*0.20, -hl*0.48, hf + h*0.60, 0.16, 0.22, 0.03)
        # Engine louvers (rear — horizontal slats, PzIII distinctive)
        add_solid_box(bm, 0, -hl*0.88, hf + h*0.42, hw*0.50, 0.06, h*0.18)
        # Exhaust (rear — single horizontal muffler, different placement from PzIV)
        add_solid_cyl(bm, hw*0.60, -hl*0.65, hf + h*0.45, 0.06, 0.55, axis='Y')
        # Pioneer tools (left hull side — shovel)
        add_solid_cyl(bm, -hw*0.75, hl*0.10, hf + h*0.42, 0.02, 0.65, axis='Y')
        # Jack block (rear right)
        add_solid_box(bm, hw*0.55, -hl*0.82, hf + h*0.55, 0.10, 0.08, 0.06)
        # Headlamp (front left)
        add_solid_cyl(bm, -hw*0.48, hl*0.85, hf + h*0.48, 0.06, 0.06, axis='Y')
        # Antenna mount (rear right — shorter than PzIV)
        add_solid_cyl(bm, hw*0.45, -hl*0.50, hf + h*0.62, 0.02, 0.25, axis='Z')
        # Tow hooks (front)
        add_solid_cyl(bm, hw*0.38, hl*0.92, hf + h*0.12, 0.04, 0.08, axis='X')
        add_solid_cyl(bm, -hw*0.38, hl*0.92, hf + h*0.12, 0.04, 0.08, axis='X')
        # Tow cable (draped on front glacis)
        add_solid_cyl(bm, 0, hl*0.85, hf + h*0.28, 0.02, w*0.50, axis='X')
        
    elif name == "StuG III":
        # STUG: LOW casemate assault gun — no turret
        add_solid_box(bm, 0, 0, hf + h*0.22, hw*0.82, hl*0.95, h*0.22)
        # Casemate superstructure
        add_solid_box(bm, 0, hl*0.10, hf + h*0.48, hw*0.68, hl*0.52, h*0.15)
        # Sloped casemate front
        add_sloped_box(bm, 0, hl*0.62, hf + h*0.42, hw*0.52, 0.18, h*0.18, slope_y_angle=-20)
        # GUN — 75mm StuK 40 (hull-mounted, MUST be visible!)
        add_solid_cyl(bm, 0, hl*0.65, hf + h*0.42, 0.06, 3.8, axis='Y')
        # Muzzle brake
        add_solid_cyl(bm, 0, hl*0.65 + 1.9, hf + h*0.42, 0.12, 0.4, axis='Y')
        # Gun mantlet
        add_solid_box(bm, 0, hl*0.78, hf + h*0.42, 0.28, 0.08, 0.22)
        # Schürzen
        add_solid_box(bm, hw*0.88, -hl*0.05, hf + h*0.15, 0.03, hl*0.65, h*0.22)
        add_solid_box(bm, -hw*0.88, -hl*0.05, hf + h*0.15, 0.03, hl*0.65, h*0.22)
        # Rear stowage
        add_solid_box(bm, 0, -hl*0.82, hf + h*0.52, hw*0.55, 0.15, 0.12)
        # === DETAILS ===
        # Commander's periscope (raised on casemate roof)
        add_solid_cyl(bm, hw*0.25, -hl*0.05, hf + h*0.62, 0.08, 0.12, axis='Z')
        # Loader's hatch
        add_solid_box(bm, -hw*0.25, -hl*0.12, hf + h*0.60, 0.18, 0.15, 0.03)
        # Remote MG mount (on roof)
        add_solid_cyl(bm, hw*0.10, hl*0.20, hf + h*0.62, 0.04, 0.10, axis='Z')
        add_solid_cyl(bm, hw*0.10, hl*0.20, hf + h*0.68, 0.02, 0.30, axis='Y')
        # Engine grilles
        add_solid_box(bm, hw*0.25, -hl*0.55, hf + h*0.48, 0.18, 0.20, 0.03)
        add_solid_box(bm, -hw*0.25, -hl*0.55, hf + h*0.48, 0.18, 0.20, 0.03)
        # Exhaust
        add_solid_cyl(bm, hw*0.60, -hl*0.65, hf + h*0.40, 0.06, 0.50, axis='Y')
        # Pioneer tools (on casemate side)
        add_solid_cyl(bm, hw*0.70, hl*0.05, hf + h*0.50, 0.02, 0.60, axis='Y')
        # Headlamp
        add_solid_cyl(bm, -hw*0.45, hl*0.80, hf + h*0.40, 0.05, 0.05, axis='Y')
        # Log (anti-ditch, on rear hull)
        add_solid_cyl(bm, 0, -hl*0.90, hf + h*0.35, 0.08, w*0.75, axis='X')
    
    elif name == "Churchill":
        # CHURCHILL: VERY long hull, high track sponsons
        add_solid_box(bm, 0, 0, hf + h*0.3, hw*0.6, hl*0.95, h*0.3)
        add_solid_box(bm, 0, 0, hf + h*0.6, hw*0.7, hl*0.85, h*0.15)
        # Track sponsons (high)
        add_solid_box(bm, hw*0.85, 0, hf + h*0.35, 0.15, hl*0.9, h*0.35)
        add_solid_box(bm, -hw*0.85, 0, hf + h*0.35, 0.15, hl*0.9, h*0.35)
        # Side escape doors
        add_solid_box(bm, hw*0.71, hl*0.1, hf + h*0.4, 0.05, 0.4, 0.3)
        add_solid_box(bm, -hw*0.71, hl*0.1, hf + h*0.4, 0.05, 0.4, 0.3)
        # Engine deck
        add_solid_box(bm, 0, -hl*0.35, hf + h*0.65, hw*0.55, hl*0.35, 0.04)
        # === DETAILS ===
        # Commander's cupola
        add_solid_cyl(bm, hw*0.30, -hl*0.20, hf + h*0.78, 0.18, 0.08, axis='Z')
        # Loader's hatch
        add_solid_cyl(bm, -hw*0.30, -hl*0.20, hf + h*0.78, 0.16, 0.04, axis='Z')
        # Periscope blocks (on hull top)
        add_solid_box(bm, 0, hl*0.30, hf + h*0.78, 0.05, 0.05, 0.04)
        add_solid_box(bm, hw*0.20, hl*0.25, hf + h*0.78, 0.05, 0.05, 0.04)
        # Engine grilles (long, matching long hull)
        add_solid_box(bm, hw*0.20, -hl*0.50, hf + h*0.68, 0.20, 0.30, 0.03)
        add_solid_box(bm, -hw*0.20, -hl*0.50, hf + h*0.68, 0.20, 0.30, 0.03)
        # Exhaust (right side, tall vertical stack)
        add_solid_cyl(bm, hw*0.55, -hl*0.60, hf + h*0.60, 0.06, 0.40, axis='Z')
        # Track tension adjustment (front/rear of each sponson)
        add_solid_cyl(bm, hw*0.85, hl*0.90, hf + h*0.35, 0.10, 0.08, axis='X')
        add_solid_cyl(bm, -hw*0.85, hl*0.90, hf + h*0.35, 0.10, 0.08, axis='X')
        add_solid_cyl(bm, hw*0.85, -hl*0.90, hf + h*0.35, 0.10, 0.08, axis='X')
        add_solid_cyl(bm, -hw*0.85, -hl*0.90, hf + h*0.35, 0.10, 0.08, axis='X')
        # Pioneer tools (on track sponson)
        add_solid_cyl(bm, hw*0.90, hl*0.30, hf + h*0.55, 0.02, 0.80, axis='Y')
        # Tow hooks (front and rear)
        add_solid_cyl(bm, hw*0.30, hl*0.95, hf + h*0.15, 0.04, 0.10, axis='X')
        add_solid_cyl(bm, -hw*0.30, hl*0.95, hf + h*0.15, 0.04, 0.10, axis='X')
        # Headlamp
        add_solid_cyl(bm, -hw*0.50, hl*0.92, hf + h*0.55, 0.06, 0.06, axis='Y')
    
    elif name == "Cromwell":
        # CROMWELL: Low, wide hull, Christie suspension
        add_solid_box(bm, 0, 0, hf + h*0.3, hw*0.85, hl*0.95, h*0.3)
        add_solid_box(bm, 0, hl*0.05, hf + h*0.55, hw*0.75, hl*0.6, h*0.1)
        add_solid_box(bm, 0, 0, hf + h*0.05, hw, hl*0.85, 0.04)
        add_solid_box(bm, 0, hl*0.85, hf + h*0.35, hw*0.7, 0.1, h*0.2)
        # === DETAILS ===
        # Commander's cupola
        add_solid_cyl(bm, hw*0.30, -hl*0.10, hf + h*0.68, 0.18, 0.08, axis='Z')
        # Loader's hatch
        add_solid_box(bm, -hw*0.30, -hl*0.10, hf + h*0.66, 0.16, 0.14, 0.03)
        # Engine grilles (rear)
        add_solid_box(bm, hw*0.22, -hl*0.55, hf + h*0.62, 0.22, 0.22, 0.03)
        add_solid_box(bm, -hw*0.22, -hl*0.55, hf + h*0.62, 0.22, 0.22, 0.03)
        # Exhaust (left side, horizontal)
        add_solid_cyl(bm, -hw*0.70, -hl*0.50, hf + h*0.45, 0.06, 0.70, axis='Y')
        # Pioneer tools
        add_solid_cyl(bm, hw*0.85, hl*0.10, hf + h*0.45, 0.02, 0.60, axis='Y')
        # Headlamp
        add_solid_cyl(bm, -hw*0.55, hl*0.88, hf + h*0.50, 0.05, 0.05, axis='Y')
        # Antenna mount
        add_solid_cyl(bm, hw*0.50, -hl*0.50, hf + h*0.66, 0.02, 0.30, axis='Z')
        # Tow hooks
        add_solid_cyl(bm, hw*0.35, hl*0.95, hf + h*0.10, 0.04, 0.08, axis='X')
        add_solid_cyl(bm, -hw*0.35, hl*0.95, hf + h*0.10, 0.04, 0.08, axis='X')

    elif name == "Kübelwagen":
        # VW KÜBELWAGEN: Light recon car — bucket body, open top
        # Lower body tub (narrow, rounded-ish)
        add_solid_box(bm, 0, 0, hf + h*0.20, hw*0.85, hl*0.92, h*0.20)
        # Upper body sides (open-topped car — sides only, lower than tank)
        add_solid_box(bm, hw*0.82, 0, hf + h*0.42, 0.05, hl*0.85, h*0.18)
        add_solid_box(bm, -hw*0.82, 0, hf + h*0.42, 0.05, hl*0.85, h*0.18)
        # Hood / engine cover (front, sloped down)
        add_sloped_box(bm, 0, hl*0.60, hf + h*0.32, hw*0.65, hl*0.30, h*0.12, slope_y_angle=-15)
        # Folded windshield frame
        add_solid_box(bm, 0, hl*0.35, hf + h*0.55, hw*0.72, 0.03, h*0.15)
        # Windshield supports (thin vertical posts)
        add_solid_cyl(bm, hw*0.65, hl*0.35, hf + h*0.48, 0.015, h*0.28, axis='Z')
        add_solid_cyl(bm, -hw*0.65, hl*0.35, hf + h*0.48, 0.015, h*0.28, axis='Z')
        # Rear deck (flat cargo area)
        add_solid_box(bm, 0, -hl*0.55, hf + h*0.32, hw*0.75, hl*0.35, h*0.06)
        # Rear engine cover (raised bump — rear-engine car)
        add_solid_box(bm, 0, -hl*0.75, hf + h*0.38, hw*0.50, hl*0.18, h*0.12)
        # Fenders (front, curved over wheels)
        add_solid_cyl(bm, hw*0.55, hl*0.72, hf + h*0.12, 0.22, 0.14, axis='X')
        add_solid_cyl(bm, -hw*0.55, hl*0.72, hf + h*0.12, 0.22, 0.14, axis='X')
        # Fenders (rear)
        add_solid_cyl(bm, hw*0.55, -hl*0.72, hf + h*0.12, 0.20, 0.14, axis='X')
        add_solid_cyl(bm, -hw*0.55, -hl*0.72, hf + h*0.12, 0.20, 0.14, axis='X')
        # Running boards (side step)
        add_solid_box(bm, hw*0.78, 0, hf + h*0.02, 0.10, hl*0.40, 0.02)
        add_solid_box(bm, -hw*0.78, 0, hf + h*0.02, 0.10, hl*0.40, 0.02)
        # Headlamps (small, on front fenders)
        add_solid_cyl(bm, hw*0.45, hl*0.88, hf + h*0.28, 0.05, 0.05, axis='Y')
        add_solid_cyl(bm, -hw*0.45, hl*0.88, hf + h*0.28, 0.05, 0.05, axis='Y')
        # Spare tire (mounted on rear slope)
        add_solid_cyl(bm, 0, -hl*0.92, hf + h*0.30, 0.18, 0.08, axis='Y')
        # Steering wheel (interior hint)
        add_solid_cyl(bm, -hw*0.25, hl*0.25, hf + h*0.42, 0.08, 0.02, axis='X')
        # Antenna (thin mast)
        add_solid_cyl(bm, hw*0.40, -hl*0.50, hf + h*0.55, 0.012, 0.60, axis='Z')

    elif name == "Willys Jeep":
        # WILLYS MB JEEP: Iconic flat-front, boxy, open-top scout
        # Main body tub
        add_solid_box(bm, 0, 0, hf + h*0.22, hw*0.88, hl*0.90, h*0.22)
        # Upper body sides
        add_solid_box(bm, hw*0.85, 0, hf + h*0.42, 0.04, hl*0.82, h*0.16)
        add_solid_box(bm, -hw*0.85, 0, hf + h*0.42, 0.04, hl*0.82, h*0.16)
        # Hood (long, flat — iconic Willys shape)
        add_solid_box(bm, 0, hl*0.50, hf + h*0.38, hw*0.62, hl*0.38, h*0.12)
        # Flat front grille (THE Willys signature — flat vertical face)
        add_solid_box(bm, 0, hl*0.88, hf + h*0.28, hw*0.58, 0.04, h*0.22)
        # Grille slats (7 vertical slots — iconic)
        for i in range(7):
            gx = -hw*0.42 + i * hw*0.14
            add_solid_box(bm, gx, hl*0.90, hf + h*0.28, 0.015, 0.02, h*0.16)
        # Windshield (can fold flat — shown upright)
        add_solid_box(bm, 0, hl*0.30, hf + h*0.58, hw*0.72, 0.03, h*0.18)
        # Windshield frame posts
        add_solid_cyl(bm, hw*0.68, hl*0.30, hf + h*0.50, 0.015, h*0.30, axis='Z')
        add_solid_cyl(bm, -hw*0.68, hl*0.30, hf + h*0.50, 0.015, h*0.30, axis='Z')
        # Roll bar (rear safety bar)
        add_solid_cyl(bm, hw*0.65, -hl*0.35, hf + h*0.50, 0.020, h*0.30, axis='Z')
        add_solid_cyl(bm, -hw*0.65, -hl*0.35, hf + h*0.50, 0.020, h*0.30, axis='Z')
        add_solid_cyl(bm, 0, -hl*0.35, hf + h*0.65, 0.020, w*0.55, axis='X')
        # Rear flat cargo bed
        add_solid_box(bm, 0, -hl*0.60, hf + h*0.30, hw*0.75, hl*0.28, h*0.05)
        # Fenders (front, flared)
        add_solid_cyl(bm, hw*0.58, hl*0.65, hf + h*0.12, 0.22, 0.15, axis='X')
        add_solid_cyl(bm, -hw*0.58, hl*0.65, hf + h*0.12, 0.22, 0.15, axis='X')
        # Fenders (rear)
        add_solid_cyl(bm, hw*0.58, -hl*0.65, hf + h*0.12, 0.20, 0.14, axis='X')
        add_solid_cyl(bm, -hw*0.58, -hl*0.65, hf + h*0.12, 0.20, 0.14, axis='X')
        # Headlamps (on grille face — round, classic)
        add_solid_cyl(bm, hw*0.38, hl*0.92, hf + h*0.38, 0.06, 0.06, axis='Y')
        add_solid_cyl(bm, -hw*0.38, hl*0.92, hf + h*0.38, 0.06, 0.06, axis='Y')
        # Spare tire (mounted on rear)
        add_solid_cyl(bm, 0, -hl*0.92, hf + h*0.32, 0.20, 0.08, axis='Y')
        # Jerry can (right side)
        add_solid_box(bm, hw*0.82, -hl*0.30, hf + h*0.38, 0.06, 0.10, 0.14)
        # Shovel (left side)
        add_solid_cyl(bm, -hw*0.82, -hl*0.10, hf + h*0.38, 0.015, 0.50, axis='Y')
        # Antenna (whip — tall thin mast)
        add_solid_cyl(bm, hw*0.50, -hl*0.45, hf + h*0.60, 0.010, 0.70, axis='Z')
        # Steering column hint
        add_solid_cyl(bm, -hw*0.20, hl*0.22, hf + h*0.42, 0.06, 0.02, axis='X')

    # Common: Hatches (on top deck) — skip for open-top scout vehicles
    if name not in ("Kübelwagen", "Willys Jeep"):
        add_solid_box(bm, hw*0.3, hl*0.5, hf + h*0.75, 0.2, 0.15, 0.04)
        add_solid_box(bm, -hw*0.3, hl*0.5, hf + h*0.75, 0.2, 0.15, 0.04)

    # V5.0: Add weld seams, rivet strips, and tow cable — skip for scout vehicles
    if name not in ("Kübelwagen", "Willys Jeep"):
        add_hull_details_v5(bm, s)

def add_detailed_turret(bm, s):
    tt = s.get('turret_type', 'hex')
    tw, tl, th = s['turret'][0], s['turret'][1], s['turret'][2]
    
    if tt == 'rounded':
        # T-34 Loaf
        add_solid_cyl(bm, 0, 0, th/2, tw/2, th, axis='Z', segs=32)
        bmesh.ops.scale(bm, vec=Vector((1.0, 1.3, 0.8)), verts=bm.verts)
        # Cupola
        add_solid_cyl(bm, tw*0.25, -tl*0.1, th, tw*0.25, th*0.35, axis='Z', segs=32)
        
    elif tt == 'cast':
        # Sherman
        add_solid_cyl(bm, 0, 0, th/2, tw/2, th, axis='Z', segs=32)
        add_solid_box(bm, 0, 0, th/2, tw*0.45, tl/2, th/2)
        add_solid_cyl(bm, tw*0.35, -tl*0.35, th, th*0.3, th*0.3, axis='Z', segs=32)

    else: # hex/boxy
        # Tiger/Panther
        if s['name'] == "Tiger I":
            # Horseshoe turret
            add_solid_cyl(bm, 0, -0.2, th/2, tw/2, th, axis='Z', segs=32)
            add_solid_box(bm, 0, 0.2, th/2, tw/2, tl/2-0.2, th/2)
        else:
            add_solid_cyl(bm, 0, 0, th/2, tw/2, th, axis='Z', segs=32)
        
        # Mantlet
        add_solid_box(bm, 0, tl/2 + 0.1, th/2, tw*0.45, 0.35, th*0.45)
        # Cupola
        add_solid_cyl(bm, -tw*0.3, -tl*0.3, th, th*0.3, th*0.45, axis='Z', segs=24)

    # Gun Barrel & Muzzle Brake
    gr, gl = s['gun']
    add_solid_cyl(bm, 0, tl/2+gl/2, th*0.5, gr, gl, axis='Y', segs=16)
    bm.verts.ensure_lookup_table()
    for v in bm.verts:
        if v.co.y > tl/2 + 0.2:
            pr = (v.co.y - (tl/2)) / gl
            v.co.x *= (1.0 - pr * 0.45); v.co.z = (th*0.5) + (v.co.z - (th*0.5)) * (1.0 - pr * 0.45)
    add_solid_cyl(bm, 0, tl/2+gl, th*0.5, gr*2.2, 0.5, axis='Y', segs=16) # Buffer muzzle brake

TANK_SPECS = {
    # hull_floor LOWERED to expose wheels. Heights adjusted per reference images.
    # Colors: SATURATED historical camouflage colors
    'tiger_i':  {'name':"Tiger I",'l':6.3,'w':3.7,'h':1.6,'hull_floor':0.55,'color':(0.65,0.55,0.30,1.0),'glacis':10,'casemate':False,'turret_type':'hex','turret':(2.8,2.6,1.2,0,0.3),'gun':(0.08,5.0),'suspension':'interleaved','num_wheels':8},
    'panther':  {'name':"Panther",'l':6.9,'w':3.4,'h':1.5,'hull_floor':0.50,'color':(0.60,0.50,0.25,1.0),'glacis':55,'casemate':False,'turret_type':'hex','turret':(2.0,2.3,0.9,-0.2,0.3),'gun':(0.06,5.8),'suspension':'interleaved','num_wheels':8},
    'panzeriv': {'name':"Panzer IV",'l':5.9,'w':2.9,'h':1.3,'hull_floor':0.45,'color':(0.62,0.52,0.28,1.0),'glacis':15,'casemate':False,'turret_type':'hex','turret':(1.9,2.0,0.85,0,0.2),'gun':(0.06,3.8),'suspension':'leaf_spring','num_wheels':8},
    'panzeriii':{'name':"Panzer III",'l':5.4,'w':2.9,'h':1.2,'hull_floor':0.40,'color':(0.50,0.45,0.30,1.0),'glacis':15,'casemate':False,'turret_type':'hex','turret':(1.6,1.7,0.75,0,0.2),'gun':(0.05,2.8),'suspension':'leaf_spring','num_wheels':6},
    'stugiii':  {'name':"StuG III",'l':5.4,'w':2.9,'h':1.0,'hull_floor':0.40,'color':(0.55,0.48,0.28,1.0),'glacis':30,'casemate':True,'turret':(2.3,2.6,0.6,0.5,0),'gun':(0.06,3.8),'suspension':'leaf_spring','num_wheels':6},
    'churchill': {'name':"Churchill",'l':7.4,'w':3.3,'h':1.4,'hull_floor':0.45,'color':(0.25,0.35,0.18,1.0),'glacis':0,'casemate':False,'turret_type':'hex','turret':(2.0,2.0,0.9,-0.4,0.3),'gun':(0.06,3.2),'suspension':'coil_spring','num_wheels':11},
    't34_85':   {'name':"T-34/85",'l':6.1,'w':3.0,'h':1.1,'hull_floor':0.50,'color':(0.22,0.38,0.12,1.0),'glacis':60,'casemate':False,'turret_type':'rounded','turret':(2.0,2.2,0.8,0.4,0.2),'gun':(0.06,4.5),'suspension':'christie','num_wheels':5},
    'sherman':  {'name':"M4 Sherman",'l':5.8,'w':2.6,'h':2.0,'hull_floor':0.50,'color':(0.28,0.38,0.18,1.0),'glacis':47,'casemate':False,'turret_type':'cast','turret':(1.9,2.1,1.1,0,0.3),'gun':(0.06,3.2),'suspension':'vvss','num_wheels':6},
    'firefly':  {'name':"Sherman Firefly",'l':5.9,'w':2.6,'h':2.0,'hull_floor':0.50,'color':(0.25,0.35,0.15,1.0),'glacis':47,'casemate':False,'turret_type':'cast','turret':(1.9,2.4,1.1,0,0.3),'gun':(0.05,6.0),'suspension':'vvss','num_wheels':6},
    'cromwell': {'name':"Cromwell",'l':6.4,'w':3.0,'h':1.2,'hull_floor':0.45,'color':(0.30,0.38,0.20,1.0),'glacis':20,'casemate':False,'turret_type':'hex','turret':(1.9,2.0,0.85,0,0.2),'gun':(0.05,3.5),'suspension':'christie','num_wheels':5},
    # === SCOUT VEHICLES ===
    'kubelwagen': {'name':"Kübelwagen",'l':3.7,'w':1.6,'h':0.9,'hull_floor':0.25,'color':(0.60,0.52,0.30,1.0),'glacis':0,'casemate':True,'turret':(0,0,0,0,0),'gun':(0.01,0.1),'suspension':'car_wheels','num_wheels':4},
    'willys_jeep':{'name':"Willys Jeep",'l':3.3,'w':1.6,'h':0.9,'hull_floor':0.25,'color':(0.28,0.38,0.18,1.0),'glacis':0,'casemate':True,'turret':(0,0,0,0,0),'gun':(0.01,0.1),'suspension':'car_wheels','num_wheels':4},
}

def create_tank_parts(tank_id, output_dir):
    s = TANK_SPECS[tank_id]
    color = s['color']
    print(f"\n[PART-BUILDER] {s['name']}")
    # HULL
    clear_scene(); mat = create_material(f"mat_{tank_id}", color); bm = bmesh.new()
    add_detailed_hull(bm, s)
    bmesh.ops.rotate(bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.pi, 3, 'Z'), verts=bm.verts)
    mesh = bpy.data.meshes.new(f"{tank_id}_hull"); bm.to_mesh(mesh); bm.free()
    obj = bpy.data.objects.new(f"tank_{tank_id}_hull", mesh); bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat); finalize_mesh_part(obj, f"tank_{tank_id}_hull"); apply_bevel(obj, 0.04, 1)
    export_part(obj, os.path.join(output_dir, f"tank_{tank_id}_hull.glb"))
    # TURRET
    if not s['casemate']:
        clear_scene(); mat = create_material(f"mat_{tank_id}", color); bm = bmesh.new()
        add_detailed_turret(bm, s)
        bmesh.ops.rotate(bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.pi, 3, 'Z'), verts=bm.verts)
        mesh = bpy.data.meshes.new(f"{tank_id}_turret"); bm.to_mesh(mesh); bm.free()
        obj = bpy.data.objects.new(f"tank_{tank_id}_turret", mesh); bpy.context.collection.objects.link(obj)
        obj.data.materials.append(mat); finalize_mesh_part(obj, f"tank_{tank_id}_turret"); apply_bevel(obj, 0.03, 1)
        export_part(obj, os.path.join(output_dir, f"tank_{tank_id}_turret.glb"))
    # TRACK / WHEELS
    clear_scene()
    track_mat = create_track_material(f"track_{tank_id}")
    bm = bmesh.new()
    
    suspension = s.get('suspension', 'leaf_spring')
    
    if suspension == 'car_wheels':
        # === CAR WHEELS for scout vehicles ===
        wheel_r = s['h'] * 0.35
        wheel_w = s['w'] * 0.12
        wheel_z = wheel_r  # Wheels sit on ground
        wb = s['l'] * 0.65  # Wheelbase
        track_w = s['w'] * 0.42  # Track width
        # 4 wheels
        add_wheel(bm,  track_w,  wb/2, wheel_z, wheel_r, wheel_w, axis='X', segs=24)  # Front-right
        add_wheel(bm, -track_w,  wb/2, wheel_z, wheel_r, wheel_w, axis='X', segs=24)  # Front-left
        add_wheel(bm,  track_w, -wb/2, wheel_z, wheel_r, wheel_w, axis='X', segs=24)  # Rear-right
        add_wheel(bm, -track_w, -wb/2, wheel_z, wheel_r, wheel_w, axis='X', segs=24)  # Rear-left
        # Axles (connecting wheels)
        axle_r = 0.02
        add_solid_cyl(bm, 0,  wb/2, wheel_z, axle_r, track_w*2.2, axis='X', segs=8)
        add_solid_cyl(bm, 0, -wb/2, wheel_z, axle_r, track_w*2.2, axis='X', segs=8)
        # Leaf springs (under body, between axles)
        add_solid_box(bm,  track_w*0.6, 0, wheel_z*0.8, 0.03, wb*0.45, 0.02)
        add_solid_box(bm, -track_w*0.6, 0, wheel_z*0.8, 0.03, wb*0.45, 0.02)
    else:
        # === TRACKED SUSPENSION for tanks ===
        tw_track = s['w'] * 0.22
        belt_h = s['h'] * 0.12
        hull_h = s['h']
        wheel_center_z = hull_h * 0.35
        num_wheels = s.get('num_wheels', 6)
        wheel_r = hull_h * 0.32
        span = s['l'] * 0.78
        
        top_track_z = wheel_center_z + wheel_r + belt_h * 0.3
        add_solid_box(bm, 0, 0, top_track_z, tw_track/2, s['l']/2*0.92, belt_h * 0.3)
        bot_track_z = wheel_center_z - wheel_r - belt_h * 0.3
        add_solid_box(bm, 0, 0, max(bot_track_z, 0.02), tw_track/2, s['l']/2*0.90, belt_h * 0.3)
        add_solid_box(bm, 0, s['l']/2*0.90, wheel_center_z, tw_track/2, belt_h*0.4, wheel_r)
        add_solid_box(bm, 0, -s['l']/2*0.90, wheel_center_z, tw_track/2, belt_h*0.4, wheel_r)
        
        fender_z = top_track_z + belt_h * 0.5
        add_solid_box(bm, 0, 0, fender_z, tw_track*0.65, s['l']/2*0.95, 0.03)
        
        if suspension == 'interleaved':
            for i in range(num_wheels):
                wy = -span/2 + (i/(num_wheels-1)) * span
                add_wheel(bm, 0, wy, wheel_center_z, wheel_r, tw_track*0.85, axis='X', segs=24)
                if i < num_wheels - 1:
                    wy2 = wy + span/(num_wheels-1) * 0.5
                    add_wheel(bm, 0, wy2, wheel_center_z, wheel_r*0.92, tw_track*0.6, axis='X', segs=24)
        elif suspension == 'vvss':
            num_bogies = 3
            bogie_span = span * 0.8
            bogie_r = wheel_r * 0.75
            for i in range(num_bogies):
                by = -bogie_span/2 + (i/(num_bogies-1)) * bogie_span
                add_wheel(bm, 0, by - 0.28, wheel_center_z, bogie_r, tw_track*0.9, axis='X', segs=24)
                add_wheel(bm, 0, by + 0.28, wheel_center_z, bogie_r, tw_track*0.9, axis='X', segs=24)
                add_solid_box(bm, 0, by, wheel_center_z + bogie_r*0.7, tw_track*0.3, 0.55, 0.08)
        elif suspension == 'christie':
            for i in range(num_wheels):
                wy = -span/2 + (i/(num_wheels-1)) * span
                add_wheel(bm, 0, wy, wheel_center_z, wheel_r*1.15, tw_track*1.0, axis='X', segs=24)
        elif suspension == 'coil_spring':
            for i in range(num_wheels):
                wy = -span/2 + (i/(num_wheels-1)) * span
                add_wheel(bm, 0, wy, wheel_center_z, wheel_r*0.65, tw_track*0.9, axis='X', segs=24)
        else:
            num_pairs = num_wheels // 2
            for i in range(num_pairs):
                py = -span/2 + (i/(num_pairs-1)) * span
                add_wheel(bm, 0, py - 0.22, wheel_center_z, wheel_r*0.78, tw_track*0.9, axis='X', segs=24)
                add_wheel(bm, 0, py + 0.22, wheel_center_z, wheel_r*0.78, tw_track*0.9, axis='X', segs=24)
        
        sprocket_z = wheel_center_z + wheel_r * 0.3
        sprocket_r = wheel_r * 0.9
        add_wheel(bm, 0, s['l']/2*0.88, sprocket_z, sprocket_r, tw_track*1.0, axis='X', segs=24)
        add_wheel(bm, 0, -s['l']/2*0.88, sprocket_z, sprocket_r, tw_track*1.0, axis='X', segs=24)
        for i in range(4):
            ry = -span*0.4 + i * span*0.27
            rr_z = top_track_z + 0.03
            add_solid_cyl(bm, 0, ry, rr_z, wheel_r*0.22, tw_track*0.7, axis='X', segs=16)
    
    bmesh.ops.rotate(bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.pi, 3, 'Z'), verts=bm.verts)
    mesh = bpy.data.meshes.new(f"{tank_id}_track"); bm.to_mesh(mesh); bm.free()
    obj = bpy.data.objects.new(f"tank_{tank_id}_track", mesh); bpy.context.collection.objects.link(obj)
    obj.data.materials.append(track_mat); finalize_mesh_part(obj, f"tank_{tank_id}_track"); apply_bevel(obj, 0.015, 1)
    export_part(obj, os.path.join(output_dir, f"tank_{tank_id}_track.glb"))

if __name__ == "__main__":
    out_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\TankGame\Assets\Models"
    os.makedirs(out_dir, exist_ok=True)
    for t_id in TANK_SPECS: create_tank_parts(t_id, out_dir)
