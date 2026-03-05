"""F4U Corsair — Written by Claude Opus 4.6 for Blender 5.0"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

OUTPUT_PATH = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\aircraft_fighter_v8.glb"

# === Clear Scene ===
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# === Materials (Blender 5.0 compatible — NO blend_method/shadow_method) ===
def make_mat(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
    return mat

mat_body    = make_mat("Fuselage",    (0.30, 0.33, 0.38), 0.4, 0.55)
mat_cowl    = make_mat("Cowling",     (0.12, 0.12, 0.15), 0.7, 0.35)
mat_canopy  = make_mat("Canopy",     (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5)
mat_prop    = make_mat("Propeller",  (0.08, 0.06, 0.04), 0.2, 0.70)
mat_gear    = make_mat("LandingGear",(0.05, 0.05, 0.05), 0.3, 0.80)
mat_gun     = make_mat("GunMetal",   (0.15, 0.15, 0.15), 0.8, 0.2)

def assign_mat(obj, mat):
    if obj and obj.type == 'MESH' and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

# === Geometry Helpers ===
def lathe_body(profile, segments=24, name="Body"):
    """Body of revolution from (y, radius) profile points."""
    verts, faces = [], []
    rings = len(profile)
    for y_pos, r in profile:
        r = max(r, 0.001)
        for si in range(segments):
            a = 2 * math.pi * si / segments
            verts.append((math.cos(a) * r, y_pos, math.sin(a) * r))
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            a = ri * segments + si
            b = ri * segments + sn
            c = (ri + 1) * segments + sn
            d = (ri + 1) * segments + si
            faces.append((a, b, c, d))
    # End caps
    tc = len(verts); verts.append((0, profile[0][0], 0))
    nc = len(verts); verts.append((0, profile[-1][0], 0))
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((tc, sn, si))
        faces.append((nc, (rings-1)*segments + si, (rings-1)*segments + sn))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def make_wing(root_chord, tip_chord, span, thickness=0.12,
              dihedral=0, sweep=0, segments=8, name="Wing"):
    """Airfoil wing using from_pydata (Blender 5.0 safe)."""
    verts, faces = [], []
    n_prof = 12
    for i in range(segments + 1):
        t = i / segments
        chord = root_chord + t * (tip_chord - root_chord)
        x_off = t * span
        y_sw  = t * span * math.tan(math.radians(sweep))
        z_dih = t * span * math.sin(math.radians(dihedral))
        th = chord * thickness
        for j in range(n_prof):
            angle = 2 * math.pi * j / n_prof
            if angle < math.pi:
                px = chord * (0.5 - 0.5 * math.cos(angle))
                pz = th * math.sin(angle) * 0.6
            else:
                px = chord * (0.5 - 0.5 * math.cos(angle))
                pz = th * math.sin(angle) * 0.4
            verts.append((x_off, y_sw + px - chord/2, z_dih + pz))
        if i > 0:
            for j in range(n_prof):
                jn = (j + 1) % n_prof
                base = (i - 1) * n_prof
                curr = i * n_prof
                faces.append((base + j, base + jn, curr + jn, curr + j))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def make_cylinder(loc, radius, depth, segs=16, name="Cyl"):
    """Blender 5.0 safe cylinder using bpy.ops."""
    bpy.ops.mesh.primitive_cylinder_add(
        radius=radius, depth=depth, vertices=segs, location=loc)
    obj = bpy.context.active_object
    obj.name = name
    return obj

def make_cone(loc, r1, r2, depth, segs=16, name="Cone"):
    """Blender 5.0 safe cone using bpy.ops."""
    bpy.ops.mesh.primitive_cone_add(
        radius1=r1, radius2=r2, depth=depth, vertices=segs, location=loc)
    obj = bpy.context.active_object
    obj.name = name
    return obj

# ============================================================
# BUILD F4U CORSAIR
# ============================================================
all_parts = []

# --- Dimensions ---
L = 10.26       # Total length
hy = L / 2      # Half-length
cowl_R = 0.685  # Engine cowling radius (R-2800: 1.37m diameter)
max_R = 0.72    # Max fuselage radius

# 1. FUSELAGE — lathe body with realistic cross-section
fuse_profile = [
    (-hy,         0.05),           # Tail tip
    (-hy + 0.8,   max_R * 0.30),   # Tail taper
    (-hy + 1.8,   max_R * 0.55),   # Mid tail
    (-hy + 3.0,   max_R * 0.85),   # Rear fuselage
    (-1.5,        max_R * 0.95),   # Behind cockpit
    (-0.3,        max_R),          # Cockpit area (widest)
    (0.8,         max_R * 0.95),   # Forward of cockpit
    (2.0,         cowl_R * 1.05),  # Fuselage-cowling transition
    (3.0,         cowl_R),         # Engine cowling start
    (hy - 0.8,    cowl_R),         # Cowling main section
    (hy - 0.3,    cowl_R * 0.85),  # Cowling taper
    (hy,          cowl_R * 0.50),  # Nose/spinner area
]
fuse = lathe_body(fuse_profile, 28, "Fuselage")
assign_mat(fuse, mat_body)
all_parts.append(fuse)

# 2. SPINNER + PROPELLER
spinner = make_cone((0, hy + 0.25, 0), cowl_R * 0.50, 0.03, 0.55, 14, "Spinner")
spinner.rotation_euler.x = math.radians(90)
assign_mat(spinner, mat_cowl)
all_parts.append(spinner)

# Propeller hub
hub = make_cylinder((0, hy + 0.50, 0), 0.15, 0.30, 12, "PropHub")
hub.rotation_euler.x = math.radians(90)
assign_mat(hub, mat_prop)
all_parts.append(hub)

# 3 Propeller blades (4.06m diameter → 2.03m radius)
prop_R = 2.03
for i in range(3):
    angle = 2 * math.pi * i / 3
    bpy.ops.mesh.primitive_cube_add(size=1)
    blade = bpy.context.active_object
    blade.name = f"PropBlade{i}"
    blade.scale = (0.03, 0.15, prop_R * 0.9)
    blade.location = (0, hy + 0.50, 0)
    blade.rotation_euler = (0, angle, math.radians(25))
    assign_mat(blade, mat_prop)
    all_parts.append(blade)

# 3. INVERTED GULL WINGS — THE signature feature
# Inner wing: angles DOWN -5°, Outer wing: angles UP +5°
inner_span = 2.5
outer_span = 3.75
root_chord = 2.5
mid_chord = 1.8
tip_chord = 0.9

# Right inner wing (dihedral DOWN)
r_inner = make_wing(root_chord, mid_chord, inner_span,
                    thickness=0.14, dihedral=-5, name="R_InnerWing")
r_inner.location = (0, 0.2, -0.25)
assign_mat(r_inner, mat_body)
all_parts.append(r_inner)

# Right outer wing (dihedral UP)
r_outer = make_wing(mid_chord, tip_chord, outer_span,
                    thickness=0.12, dihedral=5, name="R_OuterWing")
# Position at inner wing tip
r_outer.location = (inner_span, 0.2,
                    -inner_span * math.sin(math.radians(5)) - 0.25)
assign_mat(r_outer, mat_body)
all_parts.append(r_outer)

# Left inner wing (mirror)
l_inner = make_wing(root_chord, mid_chord, inner_span,
                    thickness=0.14, dihedral=-5, name="L_InnerWing")
l_inner.location = (0, 0.2, -0.25)
l_inner.scale.x = -1
assign_mat(l_inner, mat_body)
all_parts.append(l_inner)

# Left outer wing (mirror)
l_outer = make_wing(mid_chord, tip_chord, outer_span,
                    thickness=0.12, dihedral=5, name="L_OuterWing")
l_outer.location = (-inner_span, 0.2,
                    -inner_span * math.sin(math.radians(5)) - 0.25)
l_outer.scale.x = -1
assign_mat(l_outer, mat_body)
all_parts.append(l_outer)

# 4. CANOPY — bubble canopy offset rearward
bpy.ops.mesh.primitive_uv_sphere_add(segments=20, ring_count=10,
                                      radius=1.0, location=(0, -0.5, max_R * 0.8))
canopy = bpy.context.active_object
canopy.name = "Canopy"
canopy.scale = (0.35, 0.90, 0.30)
# Cut bottom half
bpy.context.view_layer.objects.active = canopy
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(canopy.data)
bm.verts.ensure_lookup_table()
to_del = [v for v in bm.verts if v.co.z < 0]
if to_del:
    bmesh.ops.delete(bm, geom=to_del, context='VERTS')
bmesh.update_edit_mesh(canopy.data)
bpy.ops.object.mode_set(mode='OBJECT')
# Solidify for glass thickness
mod = canopy.modifiers.new("Solidify", 'SOLIDIFY')
mod.thickness = 0.04
assign_mat(canopy, mat_canopy)
all_parts.append(canopy)

# 5. HORIZONTAL STABILIZER
for side, sign in [("R", 1), ("L", -1)]:
    hs = make_wing(1.2, 0.6, 1.5, thickness=0.06, name=f"HorizStab_{side}")
    hs.location = (0, -hy + 0.8, 0)
    hs.scale.x = sign
    assign_mat(hs, mat_body)
    all_parts.append(hs)

# 6. VERTICAL STABILIZER
vs = make_wing(1.5, 0.8, 2.0, thickness=0.05, name="VertStab")
vs.location = (0, -hy + 0.9, 0)
vs.rotation_euler.y = math.radians(90)
assign_mat(vs, mat_body)
all_parts.append(vs)

# 7. LANDING GEAR
for side, sign in [("R", 1), ("L", -1)]:
    # Strut
    strut = make_cylinder((sign * 2.0, -0.5, -1.2), 0.06, 1.0, 8, f"GearStrut_{side}")
    strut.rotation_euler.x = math.radians(10)
    assign_mat(strut, mat_gear)
    all_parts.append(strut)
    # Wheel
    wheel = make_cylinder((sign * 2.0, -0.5, -1.7), 0.25, 0.15, 12, f"GearWheel_{side}")
    wheel.rotation_euler.y = math.radians(90)
    assign_mat(wheel, mat_gear)
    all_parts.append(wheel)

# Tail wheel
tw = make_cylinder((0, -hy + 0.3, -0.5), 0.12, 0.08, 10, "TailWheel")
tw.rotation_euler.y = math.radians(90)
assign_mat(tw, mat_gear)
all_parts.append(tw)

# 8. WING GUNS (6x .50 cal — 3 per wing)
for side, sign in [("R", 1), ("L", -1)]:
    for g in range(3):
        gx = sign * (inner_span + 0.5 + g * 0.4)
        gun = make_cylinder((gx, 0.5, -0.15), 0.025, 0.35, 6, f"Gun_{side}{g}")
        gun.rotation_euler.x = math.radians(90)
        assign_mat(gun, mat_gun)
        all_parts.append(gun)

# === Apply Subdivision Surface ===
for obj in all_parts:
    if obj and obj.type == 'MESH':
        mod = obj.modifiers.new("Subsurf", 'SUBSURF')
        mod.levels = 1
        mod.render_levels = 2

# === Join All ===
bpy.ops.object.select_all(action='DESELECT')
for o in all_parts:
    if o:
        try: o.select_set(True)
        except: pass
bpy.context.view_layer.objects.active = fuse
bpy.ops.object.join()
final = bpy.context.active_object
final.name = "F4U_Corsair"

# Apply modifiers
bpy.ops.object.convert(target='MESH')
bpy.ops.object.shade_smooth()

# Apply transforms
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# UV unwrap
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')

# === Export GLB ===
bpy.ops.object.select_all(action='DESELECT')
final.select_set(True)
bpy.context.view_layer.objects.active = final
bpy.ops.export_scene.gltf(
    filepath=OUTPUT_PATH,
    export_format='GLB',
    use_selection=True,
    export_apply=True,
    export_normals=True,
    export_materials='EXPORT',
    export_draco_mesh_compression_enable=False,
)
print(f"SCULPTOR_EXPORT_OK: {OUTPUT_PATH}")
print(f"VERTICES: {len(final.data.vertices)}")
print(f"FACES: {len(final.data.polygons)}")
print(f"MATERIALS: {len(final.data.materials)}")
