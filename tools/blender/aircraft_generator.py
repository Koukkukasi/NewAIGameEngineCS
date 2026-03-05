"""
WW2 Aircraft Generator V2 — High-Quality Models Using Ship Generator Primitives
Generates 3 aircraft types as separate GLB files:
  1. Fighter (F4U Corsair) — inverted gull wing, bubble canopy
  2. Dive Bomber (SBD Dauntless) — straight wing, dive brakes, tandem cockpit
  3. Torpedo Bomber (TBF Avenger) — big fuselage, folding wings, torpedo

Uses the superior smooth-geometry primitives from ship_generator.py:
  add_fuselage, add_wing, add_propeller, add_canopy, add_tail_surface

Run with: blender --background --python aircraft_generator.py
"""
import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector

# ============================================================
#  IMPORT SHIP GENERATOR PRIMITIVES
# ============================================================
# Add the script directory to path so we can import ship_generator
script_dir = os.path.dirname(os.path.abspath(__file__))
if script_dir not in sys.path:
    sys.path.insert(0, script_dir)

from ship_generator import (
    add_fuselage, add_wing, add_propeller, add_canopy, add_tail_surface,
    add_box, add_cyl, add_cyl_y, add_cone, add_cone_y, add_beveled_box
)

def add_lathe_y(cx, cy, cz, profile, segs=24):
    """
    profile: list of (y_offset, radius) tuples relative to cy.
    MUST be ordered from most negative Y (tail) to most positive Y (nose).
    """
    verts = []
    faces = []
    rings = len(profile)
    for y_loc, r in profile:
        y = cy + y_loc
        r = max(r, 0.001)
        for si in range(segs):
            a = 2 * math.pi * si / segs
            verts.append((cx + math.cos(a)*r, y, cz + math.sin(a)*r))
            
    for ri in range(rings - 1):
        for si in range(segs):
            sn = (si + 1) % segs
            a = ri * segs + si
            b = ri * segs + sn
            c = (ri + 1) * segs + sn
            d = (ri + 1) * segs + si
            faces.append((a, b, c, d))
            
    # Cap tail (index 0) and nose (index rings-1)
    tail_c = len(verts); verts.append((cx, cy + profile[0][0], cz))
    nose_c = len(verts); verts.append((cx, cy + profile[-1][0], cz))
    
    for si in range(segs):
        sn = (si + 1) % segs
        faces.append((tail_c, sn, si))
        faces.append((nose_c, (rings-1)*segs + si, (rings-1)*segs + sn))
        
    mesh = bpy.data.meshes.new("LatheY")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("LatheY", mesh)
    bpy.context.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj

# ============================================================
#  LOCAL UTILITIES
# ============================================================
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)
    for mat in bpy.data.materials:
        if mat.users == 0:
            bpy.data.materials.remove(mat)

def _link(mesh, name):
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj

def create_material(name, base_color, metallic=0.3, roughness=0.6):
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
        bsdf.inputs['Base Color'].default_value = base_color
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
    return mat

def join_objects(objs, name):
    valid = [o for o in objs if o is not None]
    if not valid:
        return None
    bpy.ops.object.select_all(action='DESELECT')
    for o in valid:
        o.select_set(True)
    bpy.context.view_layer.objects.active = valid[0]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.ops.object.join()
    valid[0].name = name
    return valid[0]

def assign_material(obj, mat):
    """Assign material to an object."""
    if obj and mat:
        if len(obj.data.materials) > 0:
            obj.data.materials[0] = mat
        else:
            obj.data.materials.append(mat)

def finalize_model(obj):
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.shade_smooth()
    try:
        obj.data.use_auto_smooth = True
        obj.data.auto_smooth_angle = math.radians(40)
    except:
        pass
    try:
        mod = obj.modifiers.new(name="WeightedNormal", type='WEIGHTED_NORMAL')
        mod.mode = 'FACE_AREA'
        mod.weight = 50
        mod.keep_sharp = True
    except:
        pass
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


# ============================================================
#  FIGHTER -- F4U Corsair
#  Reference: L=10.26m, W=12.50m, H=4.90m
#  Key shape: BIG blunt radial engine cowling (R-2800, ~1.34m dia),
#  then fuselage narrows behind cockpit. Inverted gull wing.
# ============================================================
def build_fighter():
    """F4U Corsair: SLEEK cigar-shaped body, compact wings, fast silhouette."""
    objs = []
    L = 10.26
    hy = L / 2
    cowl_R = 0.68     # Tight cowling
    max_R = 0.72      # Sleek — thinnest of all three
    
    # Sleek cigar-shaped fuselage with long nose
    profile = [
        (-hy, 0.05),
        (-hy + 1.5, max_R * 0.35),
        (-hy + 3.0, max_R * 0.70),
        (-0.5, max_R),             # Thickest at cockpit
        (1.5, max_R * 0.90),
        (hy - 1.8, cowl_R),        # Long engine section
        (hy - 0.2, cowl_R * 0.95),
        (hy, cowl_R * 0.75),
    ]
    objs.append(add_lathe_y(0, 0, 0, profile, segs=28))

    # Spinner + Propeller (largest prop of the three — 4m)
    objs.append(add_cone(0, hy + 0.10, 0, cowl_R * 0.40, 0.03, 0.45, 14))
    objs.append(add_propeller(0, hy + 0.50, 0, radius=2.03, blades=3, hub_radius=0.18))

    # Wings: moderate span, slight downward dihedral
    for side in ['right', 'left']:
        objs.append(add_wing(0, 0.3, -0.18, span=6.25, root_chord=2.0,
                             tip_chord=0.9, sweep=0.4, thickness=0.12, dihedral=-3.0, side=side))

    # Small tail
    tail_y = -hy + 0.8
    for s in [1, -1]:
        objs.append(add_tail_surface(0, tail_y, 0.04, span=s * 1.8, chord=0.8, thickness=0.03, vertical=False))
    objs.append(add_tail_surface(0, tail_y + 0.1, 0.18, span=0.7, chord=0.9, thickness=0.03, vertical=True))

    # Bubble canopy
    objs.append(add_canopy(0, -0.5, max_R * 0.78, length=1.8, width=0.72, height=0.50))

    return objs


# ============================================================
#  DIVE BOMBER -- SBD Dauntless
#  Reference: L=10.09m, W=12.65m, H=4.14m
#  Key shape: Tight cowling (R-1820, ~1.17m dia), long greenhouse
#  canopy, straight wide wings, fixed landing gear.
# ============================================================
def build_dive_bomber():
    """SBD Dauntless: SHORT stubby body, ENORMOUS wide straight wings.
    The wings should visually dominate — wingspan > fuselage length."""
    objs = []
    L = 10.09
    hy = L / 2
    W = 12.65
    cowl_R = 0.55     # Compact cowling
    max_R = 0.62      # Thin body makes wings look even bigger

    # Short stubby fuselage
    profile = [
        (-hy, 0.05),
        (-hy + 1.5, max_R * 0.50),
        (-0.5, max_R * 0.95),
        (0.5, max_R),
        (hy - 1.0, cowl_R),
        (hy - 0.2, cowl_R * 0.90),
        (hy, cowl_R * 0.70),
    ]
    objs.append(add_lathe_y(0, 0, 0, profile, segs=24))

    # Spinner + Propeller (smallest)
    objs.append(add_cone(0, hy + 0.08, 0, cowl_R * 0.35, 0.03, 0.3, 12))
    objs.append(add_propeller(0, hy + 0.30, 0, radius=1.56, blades=3, hub_radius=0.12))

    # HUGE straight wings — the defining visual feature
    half_span = W / 2  # 6.3m per side — much wider than fuselage is long
    for side in ['right', 'left']:
        objs.append(add_wing(0, 0.3, -0.12,
                             span=half_span, root_chord=2.8,
                             tip_chord=1.4, thickness=0.14,
                             sweep=0.0, dihedral=4.0, side=side))

    # Long tandem canopy (pilot + rear gunner)
    objs.append(add_canopy(0, 0.2, max_R * 0.72, length=1.2, width=0.55, height=0.38, style='bubble'))
    objs.append(add_canopy(0, -1.0, max_R * 0.65, length=2.0, width=0.50, height=0.32, style='greenhouse'))

    # Centerline bomb
    objs.append(add_fuselage(0, 0.2, -0.60, length=1.2, radius=0.14,
                             nose_taper=0.7, tail_taper=0.5, segs=12, rings=8))

    # Small tail
    tail_y = -hy + 0.8
    objs.append(add_tail_surface(0, tail_y, 0.05, span=0.6, chord=0.7,
                                 thickness=0.03, vertical=True))
    for s in [1, -1]:
        objs.append(add_tail_surface(0, tail_y - 0.03, 0.02,
                                     span=s * 1.5, chord=0.6,
                                     thickness=0.03, vertical=False))

    # PROMINENT fixed landing gear (visually distinct feature)
    for s in [-1, 1]:
        objs.append(add_cyl(s*0.8, 0.6, -0.35, 0.05, 0.55, 6))  # Thick struts
        objs.append(add_fuselage(s*0.8, 0.6, -0.75, length=0.65, radius=0.14,
                                 nose_taper=0.4, tail_taper=0.7, segs=8, rings=6))  # Big wheel fairings

    return objs


# ============================================================
#  TORPEDO BOMBER -- TBF Avenger
#  Reference: L=12.48m, W=16.51m, H=4.70m
#  Key shape: Big blunt cowling (R-2600, ~1.38m dia), deep fuselage,
#  dorsal ball turret, torpedo under belly, folding wings.
# ============================================================
def build_torpedo_bomber():
    """TBF Avenger: FAT deep body, longest of all three, visible turret + torpedo."""
    objs = []
    L = 12.48
    hy = L / 2
    W = 16.51
    cowl_R = 0.78     # Big blunt cowling
    max_R = 1.10      # Noticeably fatter than fighter (0.72) or dive bomber (0.62)

    # Deep fat fuselage — "pregnant" torpedo bay shape
    profile = [
        (-hy, 0.05),
        (-hy + 2.0, max_R * 0.40),
        (-2.5, max_R * 0.70),
        (-0.5, max_R * 0.95),
        (0.5, max_R),              # Widest — torpedo bay
        (2.5, max_R * 0.88),
        (hy - 1.5, cowl_R),
        (hy - 0.2, cowl_R * 0.95),
        (hy, cowl_R * 0.75),
    ]
    objs.append(add_lathe_y(0, 0, 0, profile, segs=30))

    # Spinner + Propeller
    objs.append(add_cone(0, hy + 0.12, 0, cowl_R * 0.35, 0.04, 0.4, 14))
    objs.append(add_propeller(0, hy + 0.50, 0, radius=1.95, blades=3, hub_radius=0.18))

    # Huge wings (widest span of all 3 — 16.5m)
    half_span = W / 2
    for side in ['right', 'left']:
        objs.append(add_wing(0, 0.6, -0.15,
                             span=half_span, root_chord=3.0,
                             tip_chord=1.3, thickness=0.16,
                             sweep=1.5, dihedral=3.0, side=side))

    # Long greenhouse canopy (3-seat)
    objs.append(add_canopy(0, 0.2, max_R * 0.68, length=1.8, width=0.72, height=0.48, style='bubble'))
    objs.append(add_canopy(0, -1.2, max_R * 0.60, length=2.2, width=0.66, height=0.40, style='greenhouse'))

    # BIG dorsal turret — unique identifying feature
    objs.append(add_cyl(0, -2.2, max_R * 0.65, 0.40, 0.22, 14))
    objs.append(add_cone(0, -2.2, max_R * 0.87, 0.40, 0.06, 0.30, 14))

    # Torpedo slung under belly — clearly visible
    objs.append(add_fuselage(0, 0.3, -max_R - 0.15, length=4.5, radius=0.24,
                             nose_taper=0.55, tail_taper=0.35, segs=14, rings=8))

    # Tail
    tail_y = -hy + 1.0
    objs.append(add_tail_surface(0, tail_y, 0.10, span=0.9, chord=1.0,
                                 thickness=0.04, vertical=True))
    for s in [1, -1]:
        objs.append(add_tail_surface(0, tail_y - 0.05, 0.05,
                                     span=s * 2.0, chord=0.9,
                                     thickness=0.03, vertical=False))

    return objs

# ============================================================
#  EXPORT ALL AIRCRAFT
# ============================================================
def main():
    output_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                              '..', '..', 'src', 'Games', 'MaritimeGame', 'Assets', 'Models')
    os.makedirs(output_dir, exist_ok=True)

    aircraft_types = [
        ("aircraft_fighter_v8", build_fighter),
        ("aircraft_bomber_v8", build_dive_bomber),
        ("aircraft_torpedo_bomber_v8", build_torpedo_bomber),
    ]

    for name, builder in aircraft_types:
        clear_scene()

        # Create materials AFTER clear_scene (Blender 5.0 removes unreferenced materials)
        mat = create_material("aircraft_body", (1.0, 1.0, 1.0, 1.0), metallic=0.35, roughness=0.55)
        print(f"\n{'='*60}")
        print(f"  Building: {name}")
        print(f"{'='*60}")

        parts = builder()
        aircraft = join_objects(parts, name)

        if aircraft:
            # Apply main material
            assign_material(aircraft, mat)

            # Finalize (smooth shading, normals, UVs)
            finalize_model(aircraft)

            # Stats
            vert_count = len(aircraft.data.vertices)
            face_count = len(aircraft.data.polygons)
            print(f"  Vertices: {vert_count}, Faces: {face_count}")

            # Export GLB
            filepath = os.path.join(output_dir, f"{name}.glb")
            bpy.ops.object.select_all(action='DESELECT')
            aircraft.select_set(True)
            bpy.context.view_layer.objects.active = aircraft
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
            print(f"  ✅ Exported: {filepath}")

    print(f"\n✅ All 3 aircraft models exported to: {output_dir}")

if __name__ == "__main__":
    main()
