"""SBD Dauntless Dive Bomber — Written by Claude Opus 4.6 for Blender 5.0"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

OUTPUT_PATH = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\aircraft_bomber_v8.glb"

# === Clear Scene ===
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# === Materials (Blender 5.0 — NO blend_method/shadow_method) ===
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

mat_body    = make_mat("Fuselage",    (0.32, 0.35, 0.40), 0.4, 0.55)
mat_cowl    = make_mat("Cowling",     (0.10, 0.10, 0.13), 0.7, 0.35)
mat_canopy  = make_mat("Canopy",     (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5)
mat_prop    = make_mat("Propeller",  (0.08, 0.06, 0.04), 0.2, 0.70)
mat_gear    = make_mat("LandingGear",(0.05, 0.05, 0.05), 0.3, 0.80)
mat_bomb    = make_mat("Ordnance",   (0.22, 0.25, 0.18), 0.2, 0.70)

def assign_mat(obj, mat):
    if obj and obj.type == 'MESH' and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

# === Geometry Helpers ===
def lathe_body(profile, segments=24, name="Body"):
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
            a, b = ri*segments+si, ri*segments+sn
            c, d = (ri+1)*segments+sn, (ri+1)*segments+si
            faces.append((a, b, c, d))
    tc = len(verts); verts.append((0, profile[0][0], 0))
    nc = len(verts); verts.append((0, profile[-1][0], 0))
    for si in range(segments):
        sn = (si+1) % segments
        faces.append((tc, sn, si))
        faces.append((nc, (rings-1)*segments+si, (rings-1)*segments+sn))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def make_wing(root_chord, tip_chord, span, thickness=0.12,
              dihedral=0, sweep=0, segments=8, name="Wing"):
    verts, faces = [], []
    n_prof = 12
    for i in range(segments + 1):
        t = i / segments
        chord = root_chord + t * (tip_chord - root_chord)
        x_off = t * span
        y_sw = t * span * math.tan(math.radians(sweep))
        z_dih = t * span * math.sin(math.radians(dihedral))
        th = chord * thickness
        for j in range(n_prof):
            angle = 2 * math.pi * j / n_prof
            px = chord * (0.5 - 0.5 * math.cos(angle))
            pz = th * math.sin(angle) * (0.6 if angle < math.pi else 0.4)
            verts.append((x_off, y_sw + px - chord/2, z_dih + pz))
        if i > 0:
            for j in range(n_prof):
                jn = (j+1) % n_prof
                base, curr = (i-1)*n_prof, i*n_prof
                faces.append((base+j, base+jn, curr+jn, curr+j))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def make_cyl(loc, radius, depth, segs=12, name="Cyl"):
    bpy.ops.mesh.primitive_cylinder_add(radius=radius, depth=depth, vertices=segs, location=loc)
    obj = bpy.context.active_object; obj.name = name; return obj

def make_cone(loc, r1, r2, depth, segs=12, name="Cone"):
    bpy.ops.mesh.primitive_cone_add(radius1=r1, radius2=r2, depth=depth, vertices=segs, location=loc)
    obj = bpy.context.active_object; obj.name = name; return obj

# ============================================================
# BUILD SBD DAUNTLESS
# Key: ENORMOUS straight wings, tandem greenhouse canopy,
#      fixed landing gear with fairings, centerline bomb
# ============================================================
all_parts = []

L = 10.09; hy = L/2
cowl_R = 0.55  # Wright R-1820 Cyclone (1.17m diameter)
max_R = 0.62   # Thinner than fighter/torpedo bomber

# 1. FUSELAGE
fuse_profile = [
    (-hy,        0.04),
    (-hy + 0.6,  max_R * 0.25),
    (-hy + 1.5,  max_R * 0.50),
    (-hy + 2.5,  max_R * 0.80),
    (-1.5,       max_R * 0.95),
    (-0.5,       max_R),
    (0.5,        max_R * 0.95),
    (1.5,        cowl_R * 1.05),
    (2.5,        cowl_R),
    (hy - 0.8,   cowl_R),
    (hy - 0.3,   cowl_R * 0.80),
    (hy,         cowl_R * 0.45),
]
fuse = lathe_body(fuse_profile, 24, "Fuselage")
assign_mat(fuse, mat_body)
all_parts.append(fuse)

# 2. SPINNER + PROPELLER
spinner = make_cone((0, hy+0.2, 0), cowl_R*0.45, 0.02, 0.45, 12, "Spinner")
spinner.rotation_euler.x = math.radians(90)
assign_mat(spinner, mat_cowl)
all_parts.append(spinner)

hub = make_cyl((0, hy+0.45, 0), 0.12, 0.25, 10, "PropHub")
hub.rotation_euler.x = math.radians(90)
assign_mat(hub, mat_prop)
all_parts.append(hub)

prop_R = 1.56  # 3.12m diameter
for i in range(3):
    angle = 2 * math.pi * i / 3
    bpy.ops.mesh.primitive_cube_add(size=1)
    blade = bpy.context.active_object
    blade.name = f"PropBlade{i}"
    blade.scale = (0.025, 0.12, prop_R * 0.85)
    blade.location = (0, hy+0.45, 0)
    blade.rotation_euler = (0, angle, math.radians(25))
    assign_mat(blade, mat_prop)
    all_parts.append(blade)

# 3. HUGE STRAIGHT WINGS — wingspan 12.65m, bigger than fuselage!
half_span = 6.325
root_chord = 2.8
tip_chord = 1.2

for side, sign in [("R", 1), ("L", -1)]:
    w = make_wing(root_chord, tip_chord, half_span,
                  thickness=0.14, dihedral=3, name=f"Wing_{side}")
    w.location = (0, -0.2, -0.15)
    w.scale.x = sign
    assign_mat(w, mat_body)
    all_parts.append(w)

# 4. LONG TANDEM GREENHOUSE CANOPY (pilot + rear gunner)
bpy.ops.mesh.primitive_uv_sphere_add(segments=18, ring_count=9,
                                      radius=1.0, location=(0, -0.8, max_R*0.75))
canopy = bpy.context.active_object
canopy.name = "Canopy"
canopy.scale = (0.32, 1.40, 0.28)  # Long, narrow greenhouse
bpy.context.view_layer.objects.active = canopy
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(canopy.data)
bm.verts.ensure_lookup_table()
to_del = [v for v in bm.verts if v.co.z < 0]
if to_del: bmesh.ops.delete(bm, geom=to_del, context='VERTS')
bmesh.update_edit_mesh(canopy.data)
bpy.ops.object.mode_set(mode='OBJECT')
mod = canopy.modifiers.new("Solidify", 'SOLIDIFY')
mod.thickness = 0.04
assign_mat(canopy, mat_canopy)
all_parts.append(canopy)

# 5. TAIL SURFACES
for side, sign in [("R", 1), ("L", -1)]:
    hs = make_wing(1.3, 0.65, 1.8, thickness=0.06, name=f"HorizStab_{side}")
    hs.location = (0, -hy+0.7, 0.1)
    hs.scale.x = sign
    assign_mat(hs, mat_body)
    all_parts.append(hs)

vs = make_wing(1.6, 0.9, 2.2, thickness=0.05, name="VertStab")
vs.location = (0, -hy+0.8, 0)
vs.rotation_euler.y = math.radians(90)
assign_mat(vs, mat_body)
all_parts.append(vs)

# 6. FIXED LANDING GEAR with fairings (SBD distinctive feature!)
for side, sign in [("R", 1), ("L", -1)]:
    # Main strut
    strut = make_cyl((sign*1.8, 0.0, -1.0), 0.06, 1.2, 8, f"GearStrut_{side}")
    strut.rotation_euler.x = math.radians(8)
    assign_mat(strut, mat_gear)
    all_parts.append(strut)
    # Wheel
    wheel = make_cyl((sign*1.8, 0.0, -1.55), 0.28, 0.14, 12, f"GearWheel_{side}")
    wheel.rotation_euler.y = math.radians(90)
    assign_mat(wheel, mat_gear)
    all_parts.append(wheel)
    # Teardrop fairing (SBD signature!)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=6,
                                          radius=0.35, location=(sign*1.8, 0.0, -1.55))
    fairing = bpy.context.active_object
    fairing.name = f"WheelFairing_{side}"
    fairing.scale = (0.5, 1.2, 0.8)
    assign_mat(fairing, mat_gear)
    all_parts.append(fairing)

# Tail wheel
tw = make_cyl((0, -hy+0.3, -0.45), 0.10, 0.07, 8, "TailWheel")
tw.rotation_euler.y = math.radians(90)
assign_mat(tw, mat_gear)
all_parts.append(tw)

# 7. CENTERLINE BOMB (500lb under fuselage)
bomb_body = make_cyl((0, 0.3, -max_R - 0.25), 0.12, 1.2, 10, "BombBody")
bomb_body.rotation_euler.x = math.radians(90)
assign_mat(bomb_body, mat_bomb)
all_parts.append(bomb_body)

bomb_nose = make_cone((0, 0.95, -max_R - 0.25), 0.12, 0.01, 0.25, 10, "BombNose")
bomb_nose.rotation_euler.x = math.radians(90)
assign_mat(bomb_nose, mat_bomb)
all_parts.append(bomb_nose)

# Bomb fins
for i in range(4):
    ang = math.radians(45 + 90 * i)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, -0.35, -max_R - 0.25))
    fin = bpy.context.active_object
    fin.name = f"BombFin{i}"
    fin.scale = (0.15, 0.12, 0.02)
    fin.rotation_euler.y = ang
    assign_mat(fin, mat_bomb)
    all_parts.append(fin)

# === Subdivision Surface ===
for obj in all_parts:
    if obj and obj.type == 'MESH':
        mod = obj.modifiers.new("Subsurf", 'SUBSURF')
        mod.levels = 1; mod.render_levels = 2

# === Join All ===
bpy.ops.object.select_all(action='DESELECT')
for o in all_parts:
    if o:
        try: o.select_set(True)
        except: pass
bpy.context.view_layer.objects.active = fuse
bpy.ops.object.join()
final = bpy.context.active_object
final.name = "SBD_Dauntless"

bpy.ops.object.convert(target='MESH')
bpy.ops.object.shade_smooth()
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')

# === Export GLB ===
bpy.ops.object.select_all(action='DESELECT')
final.select_set(True)
bpy.context.view_layer.objects.active = final
bpy.ops.export_scene.gltf(
    filepath=OUTPUT_PATH, export_format='GLB', use_selection=True,
    export_apply=True, export_normals=True, export_materials='EXPORT',
    export_draco_mesh_compression_enable=False)
print(f"SCULPTOR_EXPORT_OK: {OUTPUT_PATH}")
print(f"VERTICES: {len(final.data.vertices)}")
print(f"FACES: {len(final.data.polygons)}")
print(f"MATERIALS: {len(final.data.materials)}")
