import bpy, bmesh, math, os
from mathutils import Vector, Matrix

OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"
INPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"

# --- Clear Scene ---
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# --- Materials ---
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
            # Blender 5.0 removed blend_method/shadow_method — just set Alpha
            try:
            except AttributeError:
                pass  # Blender 5.0+
    return mat

mat_fuselage = make_mat("Fuselage_BlueGrey", (0.30, 0.33, 0.38), 0.4, 0.55)
mat_cowling = make_mat("Cowling_DarkGunmetal", (0.12, 0.12, 0.15), 0.7, 0.35)
mat_canopy = make_mat("Canopy_GlassBlue", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5)
mat_prop = make_mat("Propeller_DarkWood", (0.08, 0.06, 0.04), 0.2, 0.70)
mat_gear = make_mat("LandingGear_MatteBlack", (0.05, 0.05, 0.05), 0.3, 0.80)
mat_guns = make_mat("MachineGuns_Metal", (0.15, 0.15, 0.15), 0.9, 0.2)


# --- Import Existing Model ---
print(f"Importing GLB from: {INPUT_PATH}")
bpy.ops.import_scene.gltf(filepath=INPUT_PATH)

# Find the imported object (assuming it's the only mesh or named predictably)
obj = None
for o in bpy.context.scene.objects:
    if o.type == 'MESH':
        obj = o
        break

if not obj:
    print("Error: No mesh object found after import.")
    exit()

obj.name = "F4U_Corsair_Sculpted"
print(f"Imported object: {obj.name}")

# Ensure object is selected and active for operations
bpy.context.view_layer.objects.active = obj
obj.select_set(True)

# --- Apply initial transformations if any are unapplied (important for bmesh ops) ---
# This is crucial for consistent vertex coordinates in local space
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# --- Enter Edit Mode and get BMesh ---
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(obj.data)
bm.verts.ensure_lookup_table()
bm.edges.ensure_lookup_table()
bm.faces.ensure_lookup_table()

# --- Proportions and Silhouette Adjustment ---
# Dimensions: Length: 10.26m, Wingspan: 12.5m, Max fuselage radius: 0.72m

# Determine current length (Y-span) and center
min_y = min(v.co.y for v in bm.verts)
max_y = max(v.co.y for v in bm.verts)
current_length = max_y - min_y

# Scale model to target length (10.26m)
if current_length > 0 and abs(current_length - 10.26) > 0.01: # Only scale if significantly off
    scale_factor = 10.26 / current_length
    print(f"Scaling model by {scale_factor} to match length 10.26m")
    bmesh.ops.scale(bm, verts=bm.verts, vec=Vector((scale_factor, scale_factor, scale_factor)))
    # Update min/max Y after scaling
    min_y = min(v.co.y for v in bm.verts)
    max_y = max(v.co.y for v in bm.verts)
    current_length = max_y - min_y

# Recenter model along Y-axis to (0,0,0) for easier calculations
center_y_offset = (min_y + max_y) / 2.0
bmesh.ops.translate(bm, verts=bm.verts, vec=Vector((0, -center_y_offset, 0)))
min_y -= center_y_offset
max_y -= center_y_offset

# Calculate more accurate fuselage center Z for pivot points and reference
# Filter for central fuselage verts (not wings, tail, or gear)
central_fuselage_verts = [v for v in bm.verts if abs(v.co.x) < 0.7 and v.co.y > (min_y + current_length * 0.3) and v.co.y < (max_y - current_length * 0.3) and v.co.z > -0.5]
if central_fuselage_verts:
    fuselage_center_z = sum(v.co.z for v in central_fuselage_verts) / len(central_fuselage_verts)
else:
    fuselage_center_z = 0.0 # Fallback

# 1. Fuselage Reshaping (Sleek cigar, long nose)
# Max fuselage radius: 0.72m (diameter 1.44m)
# Engine cowl radius: 0.68m (diameter 1.36m)

main_fuselage_verts = [v for v in bm.verts if abs(v.co.x) < 0.75 and v.co.y > (min_y + 0.5) and v.co.y < (max_y - 0.5)]

current_max_fuselage_radius = 0.0
for v in main_fuselage_verts:
    current_max_fuselage_radius = max(current_max_fuselage_radius, math.sqrt(v.co.x**2 + v.co.z**2))

if current_max_fuselage_radius > 0:
    radius_scale_factor = 0.72 / current_max_fuselage_radius
    if radius_scale_factor > 1.0: # Only scale up if too small
        for v in main_fuselage_verts:
            y_norm = (v.co.y - min_y) / current_length
            scale_amount = 1.0 + (radius_scale_factor - 1.0) * (math.sin(y_norm * math.pi) ** 0.5) # Peak at middle, taper at ends
            v.co.x *= scale_amount
            v.co.z *= scale_amount

# Taper tail more aggressively
tail_cone_verts = [v for v in bm.verts if abs(v.co.x) < 0.5 and v.co.y < (min_y + current_length * 0.2)]
for v in tail_cone_verts:
    y_norm_tail = (v.co.y - min_y) / (current_length * 0.2) if current_length * 0.2 > 0 else 0
    taper_x = 0.3 + y_norm_tail * 0.7 # Taper from 0.3 to 1.0
    taper_z = 0.3 + y_norm_tail * 0.7
    v.co.x *= taper_x
    v.co.z *= taper_z

# Long nose section (40% of fuselage)
# The previous model had a relatively short nose. Let's explicitly stretch it.
nose_stretch_start_y = max_y - current_length * 0.45
nose_stretch_end_y = max_y - current_length * 0.05 

nose_verts_to_stretch = [v for v in bm.verts if v.co.y > nose_stretch_start_y and v.co.y < nose_stretch_end_y and abs(v.co.x) < 0.75]

if nose_verts_to_stretch:
    current_nose_segment_length = max(v.co.y for v in nose_verts_to_stretch) - min(v.co.y for v in nose_verts_to_stretch)
    target_nose_segment_length = current_nose_segment_length * 1.15 # Extend by 15%
    
    if current_nose_segment_length > 0:
        stretch_factor_y = target_nose_segment_length / current_nose_segment_length
        bmesh.ops.scale(bm, verts=nose_verts_to_stretch,
                        vec=Vector((1, stretch_factor_y, 1)),
                        space=Matrix.Translation(Vector((0, nose_stretch_start_y, 0))))

# Ensure engine cowl radius is 0.68m (diameter 1.36m)
cowl_verts = [v for v in bm.verts if v.co.y > (max_y - current_length * 0.1) and abs(v.co.x) < 0.75]
current_cowl_radius = max(math.sqrt(v.co.x**2 + v.co.z**2) for v in cowl_verts) if cowl_verts else 1.0
if current_cowl_radius > 0 and abs(current_cowl_radius - 0.68) > 0.01:
    cowl_scale_factor = 0.68 / current_cowl_radius
    bmesh.ops.scale(bm, verts=cowl_verts, vec=Vector((cowl_scale_factor, 1, cowl_scale_factor)),
                    space=Matrix.Translation(Vector((0, max_y, 0)))) # Pivot at the very tip


# 2. Inverted Gull Wing (CRITICAL)
# Inner wings angle DOWN -3°, outer angle UP (relative to horizontal)
# Wingspan: 12.5m (semi-span 6.25m)

wing_root_y = min_y + current_length * 0.4 # Approximate Y-position where wings attach
wing_verts = [v for v in bm.verts if abs(v.co.x) > 0.5 and v.co.y > (wing_root_y - 1.0) and v.co.y < (wing_root_y + 1.0)]

if not wing_verts:
    print("Warning: No distinct wing vertices found for gull wing modification.")
else:
    current_semi_span = max(abs(v.co.x) for v in wing_verts) if wing_verts else 1.0

    if current_semi_span > 0 and abs(current_semi_span - 6.25) > 0.01:
        wing_span_scale = 6.25 / current_semi_span
        for v in wing_verts:
            v.co.x *= wing_span_scale
    
    current_semi_span = max(abs(v.co.x) for v in wing_verts)

    crank_x_coord = current_semi_span * 0.5 # At 50% of semi-span

    wing_root_avg_z = fuselage_center_z # Use fuselage center Z as a baseline for wing attachment

    inner_angle = math.radians(-3.0)
    outer_angle = math.radians(5.0)

    for side_sign in [1, -1]: # Right (1), Left (-1)
        inner_wing_section_verts = [v for v in wing_verts if (side_sign * v.co.x > 0.7) and (side_sign * v.co.x < crank_x_coord)]
        outer_wing_section_verts = [v for v in wing_verts if (side_sign * v.co.x >= crank_x_coord)]

        inner_pivot = Vector((0, wing_root_y, wing_root_avg_z))
        if inner_wing_section_verts:
            bmesh.ops.rotate(bm, verts=inner_wing_section_verts, cent=inner_pivot, matrix=Matrix.Rotation(inner_angle, 4, 'Y'))
        
        crank_point_verts_after_inner_rot = [v for v in inner_wing_section_verts if abs(v.co.x - side_sign * crank_x_coord) < 0.2]
        if crank_point_verts_after_inner_rot:
            crank_avg_z = sum(v.co.z for v in crank_point_verts_after_inner_rot) / len(crank_point_verts_after_inner_rot)
        else:
            crank_avg_z = wing_root_avg_z + side_sign * crank_x_coord * math.tan(inner_angle) # Estimate
        
        outer_pivot = Vector((side_sign * crank_x_coord, wing_root_y, crank_avg_z))
        
        if outer_wing_section_verts:
            bmesh.ops.rotate(bm, verts=outer_wing_section_verts, cent=outer_pivot, matrix=Matrix.Rotation(outer_angle, 4, 'Y'))

# 3. Bubble Canopy Adjustment (set far back on spine)
canopy_verts = [v for v in bm.verts if v.co.z > (fuselage_center_z + 0.6) and abs(v.co.x) < 0.5 and v.co.y > (min_y + current_length * 0.2) and v.co.y < (max_y - current_length * 0.2)]
shift_amount = current_length * 0.05 # Shift by 5% of total length

if canopy_verts:
    canopy_min_y = min(v.co.y for v in canopy_verts)
    canopy_max_y = max(v.co.y for v in canopy_verts)
    canopy_center_y = (canopy_min_y + canopy_max_y) / 2.0
    canopy_center_z = sum(v.co.z for v in canopy_verts) / len(canopy_verts)

    bmesh.ops.translate(bm, verts=canopy_verts, vec=Vector((0, -shift_amount, 0)))

    scale_pivot = Vector((0, canopy_center_y - shift_amount, canopy_center_z))
    bmesh.ops.scale(bm, verts=canopy_verts, vec=Vector((1.1, 1.05, 1.1)), space=Matrix.Translation(scale_pivot))


# 4. Tail surfaces (distinctive F4U shape)
tail_tip_y = min_y + current_length * 0.02
tail_start_y = min_y + current_length * 0.25

# Vertical Stabilizer
vert_stab_verts = [v for v in bm.verts if v.co.y < tail_start_y and abs(v.co.x) < 0.5 and v.co.z > (fuselage_center_z + 0.3)]
if vert_stab_verts:
    v_min_y = min(v.co.y for v in vert_stab_verts)
    v_max_y = max(v.co.y for v in vert_stab_verts)
    v_min_z = min(v.co.z for v in vert_stab_verts)
    v_max_z = max(v.co.z for v in vert_stab_verts)

    for v in vert_stab_verts:
        y_norm = (v.co.y - v_min_y) / (v_max_y - v_min_y) if (v_max_y - v_min_y) > 0 else 0
        z_norm = (v.co.z - v_min_z) / (v_max_z - v_min_z) if (v_max_z - v_min_z) > 0 else 0

        if z_norm > 0.7:
            taper_factor = 1.0 - (z_norm - 0.7) * 2.0
            v.co.x *= max(0.2, taper_factor)

        if y_norm > 0.5:
            v.co.y -= (1 - y_norm) * 0.1 * z_norm

# Horizontal Stabilizers
horiz_stab_verts = [v for v in bm.verts if v.co.y < tail_start_y and abs(v.co.x) > 0.5 and v.co.z < (fuselage_center_z + 0.3) and v.co.z > (fuselage_center_z - 0.5)]
if horiz_stab_verts:
    h_min_y = min(v.co.y for v in horiz_stab_verts)
    h_max_y = max(v.co.y for v in horiz_stab_verts)
    h_max_x_abs = max(abs(v.co.x) for v in horiz_stab_verts) if horiz_stab_verts else 1.0

    for v in horiz_stab_verts:
        y_norm = (v.co.y - h_min_y) / (h_max_y - h_min_y) if (h_max_y - h_min_y) > 0 else 0
        x_norm_abs = abs(v.co.x) / h_max_x_abs if h_max_x_abs > 0 else 0

        v.co.y -= x_norm_abs * 0.15

        if x_norm_abs > 0.7:
            taper_factor = 1.0 - (x_norm_abs - 0.7) * 2.0
            v.co.z *= max(0.3, taper_factor)


# 5. Propeller (Large 3-blade prop, 4.06m diameter)
prop_verts = [v for v in bm.verts if v.co.y > max_y - 0.2 and abs(v.co.x) < 2.5 and abs(v.co.z) < 2.5]
if prop_verts:
    current_prop_radius = max(math.sqrt(v.co.x**2 + v.co.z**2) for v in prop_verts) if prop_verts else 1.0
    if current_prop_radius > 0 and abs(current_prop_radius - 2.03) > 0.01:
        prop_scale = 2.03 / current_prop_radius
        bmesh.ops.scale(bm, verts=prop_verts, vec=Vector((prop_scale, 1, prop_scale)),
                        space=Matrix.Translation(Vector((0, max_y, 0))))

# 6. Landing Gear (Main Retractable, Tail Hook)
gear_verts = [v for v in bm.verts if v.co.z < (fuselage_center_z - 0.5) and abs(v.co.x) > 0.5 and v.co.y > (wing_root_y - 1.0) and v.co.y < (wing_root_y + 1.0)]

if gear_verts:
    bmesh.ops.scale(bm, verts=gear_verts, vec=Vector((1.2, 1, 1.2)))

# Add a basic tail hook
hook_bm = bmesh.new()
bmesh.ops.create_cone(hook_bm, cap_ends=True, radius1=0.1, radius2=0.03, depth=0.6, segments=8,
                      matrix=Matrix.Translation(Vector((0, min_y - 0.1, fuselage_center_z - 0.3))) @ Matrix.Rotation(math.radians(90), 4, 'X'))
bmesh.ops.join_meshes(bm, meshes=[hook_bm])
hook_bm.free()


# 7. Machine Guns (6x .50 cal Browning M2 Machine Guns)
gun_placement_y = wing_root_y + 0.2
gun_barrel_length = 0.3
gun_barrel_radius = 0.02

for side_sign in [1, -1]:
    for i in range(3):
        gun_x = side_sign * (crank_x_coord - 0.2 + i * 0.2)
        
        gun_bm = bmesh.new()
        bmesh.ops.create_cone(gun_bm, cap_ends=True, radius1=gun_barrel_radius*2, radius2=gun_barrel_radius*1.5, depth=gun_barrel_length, segments=6,
                              matrix=Matrix.Translation(Vector((gun_x, gun_placement_y, fuselage_center_z + 0.1))) @ Matrix.Rotation(math.radians(-90), 4, 'X'))
        bmesh.ops.join_meshes(bm, meshes=[gun_bm])
        gun_bm.free()


# --- Exit Edit Mode and update mesh ---
bmesh.update_edit_mesh(obj.data)
bm.free()
bpy.ops.object.mode_set(mode='OBJECT')

# --- Assign Materials ---
obj.data.materials.clear()
obj.data.materials.append(mat_fuselage)
obj.data.materials.append(mat_cowling)
obj.data.materials.append(mat_canopy)
obj.data.materials.append(mat_prop)
obj.data.materials.append(mat_gear)
obj.data.materials.append(mat_guns)

for face in obj.data.polygons:
    face_center = face.center
    
    if face_center.z > (fuselage_center_z + 0.6) and abs(face_center.x) < 0.6 and \
       face_center.y > (max_y - current_length * 0.45 - shift_amount) and \
       face_center.y < (max_y - current_length * 0.15 - shift_amount):
        face.material_index = 2
    elif face_center.y > (max_y - current_length * 0.15):
        face.material_index = 1
    elif face_center.y > (max_y - 0.2) and math.sqrt(face_center.x**2 + face_center.z**2) > 0.5:
        face.material_index = 3
    elif face_center.z < (fuselage_center_z - 0.4) and abs(face_center.x) > 0.3:
        face.material_index = 4
    elif face_center.y < (min_y + 0.1) and face_center.z < (fuselage_center_z - 0.2) and abs(face_center.x) < 0.2:
        face.material_index = 4
    elif abs(face_center.x) > (crank_x_coord - 0.3) and abs(face_center.x) < (crank_x_coord + 0.7) and \
         face_center.y > (gun_placement_y - 0.1) and face_center.y < (gun_placement_y + 0.1) and \
         face_center.z > (fuselage_center_z) and face_center.z < (fuselage_center_z + 0.2):
        face.material_index = 5
    else:
        face.material_index = 0


# --- Finalize ---
bpy.ops.object.shade_smooth()

bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')

bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# --- Export GLB ---
bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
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
print(f"VERTICES: {len(obj.data.vertices)}")
print(f"FACES: {len(obj.data.polygons)}")
print(f"MATERIALS: {len(obj.data.materials)}")