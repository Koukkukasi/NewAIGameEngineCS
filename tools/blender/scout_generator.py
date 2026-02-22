"""
Scout Vehicle Generator — Kubelwagen (Axis) & Willys Jeep (Allied)
Generates hull, turret (empty/MG), and track (wheels+axles) GLBs
matching the tank_generator.py part-based export pattern.
"""
import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

# ============================================================
#  UTILITIES (same as tank_generator.py)
# ============================================================
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0: bpy.data.meshes.remove(block)
    for block in bpy.data.materials:
        if block.users == 0: bpy.data.materials.remove(block)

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
    return create_material(name, (0.08, 0.07, 0.06, 1.0), metallic=0.7, roughness=0.4)

def finalize_mesh_part(obj, name):
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    obj.name = name
    bpy.ops.object.shade_smooth()
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.edges_select_sharp(sharpness=math.radians(35))
    bpy.ops.transform.edge_crease(value=1.0)
    bpy.ops.mesh.mark_sharp()
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66))
    bpy.ops.object.mode_set(mode='OBJECT')
    subsurf = obj.modifiers.new(name="Subsurf", type='SUBSURF')
    subsurf.levels = 1
    subsurf.render_levels = 2
    mod = obj.modifiers.new(name="WeightedNormal", type='WEIGHTED_NORMAL')
    mod.mode = 'FACE_AREA'
    mod.keep_sharp = True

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

def add_solid_box(bm, cx, cy, cz, sx, sy, sz):
    bmesh.ops.create_cube(bm, size=2, matrix=Matrix.Translation((cx, cy, cz)) @ Matrix.Diagonal((sx, sy, sz, 1)))

def add_solid_cyl(bm, cx, cy, cz, radius, height, axis='Z', segs=24):
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=radius, radius2=radius, depth=height,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)

def add_wheel(bm, cx, cy, cz, radius, width, axis='X', segs=24):
    rot = Matrix.Identity(4)
    if axis == 'X': rot = Matrix.Rotation(math.pi/2, 4, 'Y')
    elif axis == 'Y': rot = Matrix.Rotation(math.pi/2, 4, 'X')
    # Tire
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=radius, radius2=radius, depth=width,
                         matrix=Matrix.Translation((cx, cy, cz)) @ rot)
    # Hub cap
    hub_r = radius * 0.45
    hub_offset = width * 0.5 + 0.01
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                         radius1=hub_r, radius2=hub_r, depth=0.04,
                         matrix=Matrix.Translation((cx + hub_offset if axis=='X' else cx,
                                                     cy + hub_offset if axis=='Y' else cy,
                                                     cz + hub_offset if axis=='Z' else cz)) @ rot)

def add_sloped_box(bm, cx, cy, cz, sx, sy, sz, slope_y_angle=0):
    mat = Matrix.Translation((cx, cy, cz))
    if slope_y_angle:
        mat = mat @ Matrix.Rotation(math.radians(slope_y_angle), 4, 'X')
    bmesh.ops.create_cube(bm, size=2, matrix=mat @ Matrix.Diagonal((sx, sy, sz, 1)))

# ============================================================
#  SCOUT VEHICLE SPECS
# ============================================================
SCOUT_SPECS = {
    'kubelwagen': {
        'name': "Kubelwagen",
        'l': 3.7, 'w': 1.6, 'h': 0.9,
        'wheel_r': 0.28, 'wheelbase': 2.4, 'track_width': 1.28,
        'color': (0.62, 0.52, 0.28, 1.0),  # Desert tan
    },
    'willys_jeep': {
        'name': "Willys Jeep",
        'l': 3.3, 'w': 1.6, 'h': 1.0,
        'wheel_r': 0.30, 'wheelbase': 2.0, 'track_width': 1.24,
        'color': (0.25, 0.35, 0.15, 1.0),  # Olive drab
    },
}

def build_kubelwagen_hull(bm, s):
    """VW Kubelwagen — rear-engined, open-top, angular body."""
    l, w, h = s['l'], s['w'], s['h']
    hl, hw = l/2, w/2

    # Floor pan (flat)
    add_solid_box(bm, 0, 0, 0.15, hw*0.85, hl*0.90, 0.05)
    # Main body tub (open-top box)
    add_solid_box(bm, 0, 0, h*0.35, hw*0.80, hl*0.85, h*0.20)
    # Side panels (thin walls rising up)
    add_solid_box(bm, hw*0.78, 0, h*0.55, 0.04, hl*0.80, h*0.15)
    add_solid_box(bm, -hw*0.78, 0, h*0.55, 0.04, hl*0.80, h*0.15)
    # Hood/engine cover (sloped front)
    add_sloped_box(bm, 0, hl*0.60, h*0.28, hw*0.65, hl*0.25, 0.08, slope_y_angle=-10)
    # Rear engine cover (raised)
    add_solid_box(bm, 0, -hl*0.65, h*0.42, hw*0.60, hl*0.20, 0.10)
    # Front fenders (rounded)
    add_solid_box(bm, hw*0.70, hl*0.60, h*0.25, 0.15, 0.30, 0.06)
    add_solid_box(bm, -hw*0.70, hl*0.60, h*0.25, 0.15, 0.30, 0.06)
    # Rear fenders
    add_solid_box(bm, hw*0.70, -hl*0.55, h*0.25, 0.15, 0.28, 0.06)
    add_solid_box(bm, -hw*0.70, -hl*0.55, h*0.25, 0.15, 0.28, 0.06)
    # Windshield frame (folding, upright)
    add_solid_box(bm, 0, hl*0.38, h*0.72, hw*0.65, 0.02, h*0.15)
    # Windshield posts
    add_solid_box(bm, hw*0.62, hl*0.38, h*0.65, 0.03, 0.03, h*0.20)
    add_solid_box(bm, -hw*0.62, hl*0.38, h*0.65, 0.03, 0.03, h*0.20)
    # Dashboard
    add_solid_box(bm, 0, hl*0.30, h*0.50, hw*0.55, 0.06, 0.10)
    # Steering column
    add_solid_cyl(bm, -hw*0.20, hl*0.25, h*0.55, 0.02, 0.25, axis='Y')
    # Steering wheel
    add_solid_cyl(bm, -hw*0.20, hl*0.15, h*0.62, 0.08, 0.02, axis='Y')
    # Seats (2 front, bench rear)
    add_solid_box(bm, hw*0.25, hl*0.10, h*0.42, 0.15, 0.18, 0.08)
    add_solid_box(bm, -hw*0.25, hl*0.10, h*0.42, 0.15, 0.18, 0.08)
    add_solid_box(bm, 0, -hl*0.15, h*0.42, hw*0.45, 0.18, 0.08)
    # Seat backs
    add_solid_box(bm, hw*0.25, hl*0.22, h*0.55, 0.14, 0.03, 0.10)
    add_solid_box(bm, -hw*0.25, hl*0.22, h*0.55, 0.14, 0.03, 0.10)
    add_solid_box(bm, 0, -hl*0.05, h*0.55, hw*0.40, 0.03, 0.10)
    # Spare tire (rear)
    add_solid_cyl(bm, 0, -hl*0.88, h*0.45, 0.22, 0.08, axis='Y')
    # Headlamps
    add_solid_cyl(bm, hw*0.55, hl*0.82, h*0.35, 0.05, 0.05, axis='Y')
    add_solid_cyl(bm, -hw*0.55, hl*0.82, h*0.35, 0.05, 0.05, axis='Y')
    # Bumper (front)
    add_solid_box(bm, 0, hl*0.92, h*0.18, hw*0.70, 0.04, 0.05)
    # Bumper (rear)
    add_solid_box(bm, 0, -hl*0.92, h*0.18, hw*0.70, 0.04, 0.05)
    # Running boards
    add_solid_box(bm, hw*0.85, 0, h*0.12, 0.08, hl*0.40, 0.02)
    add_solid_box(bm, -hw*0.85, 0, h*0.12, 0.08, hl*0.40, 0.02)

def build_willys_jeep_hull(bm, s):
    """Willys MB Jeep — boxy, open-top, utilitarian."""
    l, w, h = s['l'], s['w'], s['h']
    hl, hw = l/2, w/2

    # Floor pan
    add_solid_box(bm, 0, 0, 0.18, hw*0.88, hl*0.88, 0.06)
    # Main body tub (boxier than Kubel)
    add_solid_box(bm, 0, -hl*0.10, h*0.38, hw*0.82, hl*0.75, h*0.18)
    # Side panels
    add_solid_box(bm, hw*0.80, -hl*0.10, h*0.56, 0.04, hl*0.70, h*0.12)
    add_solid_box(bm, -hw*0.80, -hl*0.10, h*0.56, 0.04, hl*0.70, h*0.12)
    # Hood — flat, long, signature Jeep look
    add_solid_box(bm, 0, hl*0.55, h*0.38, hw*0.60, hl*0.30, 0.12)
    # Grille (iconic 7-slot)
    add_solid_box(bm, 0, hl*0.88, h*0.38, hw*0.55, 0.04, h*0.18)
    # Headlamps (round, on grille sides)
    add_solid_cyl(bm, hw*0.42, hl*0.90, h*0.42, 0.07, 0.06, axis='Y')
    add_solid_cyl(bm, -hw*0.42, hl*0.90, h*0.42, 0.07, 0.06, axis='Y')
    # Front fenders (flat-top, signature Jeep)
    add_solid_box(bm, hw*0.72, hl*0.55, h*0.32, 0.16, 0.32, 0.06)
    add_solid_box(bm, -hw*0.72, hl*0.55, h*0.32, 0.16, 0.32, 0.06)
    # Rear fenders
    add_solid_box(bm, hw*0.72, -hl*0.50, h*0.32, 0.16, 0.30, 0.06)
    add_solid_box(bm, -hw*0.72, -hl*0.50, h*0.32, 0.16, 0.30, 0.06)
    # Windshield (fold-flat, upright)
    add_solid_box(bm, 0, hl*0.25, h*0.78, hw*0.68, 0.02, h*0.18)
    # Windshield posts
    add_solid_box(bm, hw*0.65, hl*0.25, h*0.70, 0.03, 0.03, h*0.25)
    add_solid_box(bm, -hw*0.65, hl*0.25, h*0.70, 0.03, 0.03, h*0.25)
    # Dashboard
    add_solid_box(bm, 0, hl*0.18, h*0.52, hw*0.60, 0.06, 0.10)
    # Steering column and wheel
    add_solid_cyl(bm, -hw*0.20, hl*0.12, h*0.58, 0.02, 0.20, axis='Y')
    add_solid_cyl(bm, -hw*0.20, hl*0.05, h*0.66, 0.08, 0.02, axis='Y')
    # Front seats (bucket)
    add_solid_box(bm, hw*0.25, -hl*0.02, h*0.45, 0.15, 0.16, 0.08)
    add_solid_box(bm, -hw*0.25, -hl*0.02, h*0.45, 0.15, 0.16, 0.08)
    # Rear bench
    add_solid_box(bm, 0, -hl*0.28, h*0.45, hw*0.50, 0.18, 0.08)
    # Seat backs
    add_solid_box(bm, hw*0.25, hl*0.10, h*0.58, 0.14, 0.03, 0.10)
    add_solid_box(bm, -hw*0.25, hl*0.10, h*0.58, 0.14, 0.03, 0.10)
    add_solid_box(bm, 0, -hl*0.15, h*0.58, hw*0.45, 0.03, 0.10)
    # Jerry can (rear right)
    add_solid_box(bm, hw*0.55, -hl*0.65, h*0.52, 0.10, 0.08, 0.14)
    # Shovel (rear left, horizontal)
    add_solid_cyl(bm, -hw*0.60, -hl*0.55, h*0.52, 0.02, 0.50, axis='Y')
    # Axe handle
    add_solid_cyl(bm, -hw*0.55, -hl*0.60, h*0.58, 0.02, 0.40, axis='Y')
    # Spare tire (rear, upright)
    add_solid_cyl(bm, 0, -hl*0.90, h*0.48, 0.25, 0.08, axis='Y')
    # Front bumper with tow loops
    add_solid_box(bm, 0, hl*0.93, h*0.22, hw*0.75, 0.05, 0.06)
    # Rear bumper
    add_solid_box(bm, 0, -hl*0.93, h*0.22, hw*0.75, 0.05, 0.06)
    # Running boards
    add_solid_box(bm, hw*0.88, hl*0.05, h*0.15, 0.08, hl*0.35, 0.02)
    add_solid_box(bm, -hw*0.88, hl*0.05, h*0.15, 0.08, hl*0.35, 0.02)
    # Antenna (tall whip, rear right)
    add_solid_cyl(bm, hw*0.50, -hl*0.70, h*0.80, 0.01, 0.80, axis='Z')
    # Blackout driving lamp (front left)
    add_solid_cyl(bm, -hw*0.30, hl*0.85, h*0.50, 0.03, 0.04, axis='Y')
    # MG mount post (center)
    add_solid_cyl(bm, 0, -hl*0.05, h*0.70, 0.03, 0.25, axis='Z')

def build_scout_wheels(bm, s):
    """4 wheels + axles for a scout vehicle."""
    wb = s['wheelbase']
    tw = s['track_width']
    wr = s['wheel_r']
    ww = 0.10  # wheel width

    # 4 wheels
    for y_sign in [1, -1]:  # front, rear
        for x_sign in [1, -1]:  # left, right
            wy = y_sign * wb / 2
            wx = x_sign * tw / 2
            add_wheel(bm, wx, wy, wr, wr, ww, axis='X', segs=20)

    # Front axle
    add_solid_cyl(bm, 0, wb/2, wr, 0.03, tw*0.85, axis='X')
    # Rear axle
    add_solid_cyl(bm, 0, -wb/2, wr, 0.03, tw*0.85, axis='X')

    # Leaf springs (front and rear)
    for y_sign in [1, -1]:
        wy = y_sign * wb / 2
        add_solid_box(bm, 0, wy, wr - 0.08, 0.04, tw*0.30, 0.02)

def create_scout_parts(scout_id, output_dir):
    s = SCOUT_SPECS[scout_id]
    color = s['color']
    print(f"\n[SCOUT-BUILDER] {s['name']}")

    # HULL
    clear_scene()
    mat = create_material(f"mat_{scout_id}", color)
    bm = bmesh.new()
    if scout_id == 'kubelwagen':
        build_kubelwagen_hull(bm, s)
    else:
        build_willys_jeep_hull(bm, s)
    bmesh.ops.rotate(bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.pi, 3, 'Z'), verts=bm.verts)
    mesh = bpy.data.meshes.new(f"{scout_id}_hull")
    bm.to_mesh(mesh); bm.free()
    obj = bpy.data.objects.new(f"tank_{scout_id}_hull", mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    finalize_mesh_part(obj, f"tank_{scout_id}_hull")
    export_part(obj, os.path.join(output_dir, f"tank_{scout_id}_hull.glb"))

    # TURRET (small empty/MG mount — exported for compatibility)
    clear_scene()
    mat = create_material(f"mat_{scout_id}_turret", color)
    bm = bmesh.new()
    # Small MG turret ring
    add_solid_cyl(bm, 0, 0, 0.15, 0.12, 0.10, axis='Z')
    # MG barrel
    add_solid_cyl(bm, 0, 0.40, 0.18, 0.015, 0.60, axis='Y')
    bmesh.ops.rotate(bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.pi, 3, 'Z'), verts=bm.verts)
    mesh = bpy.data.meshes.new(f"{scout_id}_turret")
    bm.to_mesh(mesh); bm.free()
    obj = bpy.data.objects.new(f"tank_{scout_id}_turret", mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    finalize_mesh_part(obj, f"tank_{scout_id}_turret")
    export_part(obj, os.path.join(output_dir, f"tank_{scout_id}_turret.glb"))

    # TRACK (wheels + axles — named "track" for compatibility)
    clear_scene()
    track_mat = create_track_material(f"track_{scout_id}")
    bm = bmesh.new()
    build_scout_wheels(bm, s)
    bmesh.ops.rotate(bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.pi, 3, 'Z'), verts=bm.verts)
    mesh = bpy.data.meshes.new(f"{scout_id}_track")
    bm.to_mesh(mesh); bm.free()
    obj = bpy.data.objects.new(f"tank_{scout_id}_track", mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(track_mat)
    finalize_mesh_part(obj, f"tank_{scout_id}_track")
    export_part(obj, os.path.join(output_dir, f"tank_{scout_id}_track.glb"))

if __name__ == "__main__":
    out_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\TankGame\Assets\Models"
    os.makedirs(out_dir, exist_ok=True)
    for sid in SCOUT_SPECS:
        create_scout_parts(sid, out_dir)
    print("\n[DONE] All scout vehicles generated!")
