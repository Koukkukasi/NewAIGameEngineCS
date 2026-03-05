import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# --- Configuration ---
OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_bomber_v8.glb"
INPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_bomber_v8.glb"

# --- Utility Functions ---
def make_mat(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    """Create a PBR material with specified properties."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
            # Blender 5.0 removed blend_method/shadow_method, Alpha input is sufficient
    return mat

def create_lathe_body_bmesh(bm, profile_points, segments=24, start_vert_idx=0):
    """
    Adds a body of revolution around the Y axis to an existing BMesh.
    profile_points: list of (y, radius) tuples from tail to nose.
    Returns lists of newly created verts and faces.
    """
    new_verts = []
    new_faces = []
    rings = len(profile_points)

    # Create vertices
    for y_pos, r in profile_points:
        r = max(r, 0.001) # Ensure radius is never zero
        for si in range(segments):
            angle = 2 * math.pi * si / segments
            v = bm.verts.new((math.cos(angle) * r, y_pos, math.sin(angle) * r))
            new_verts.append(v)
    
    # Create faces (quads)
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            v_idx_a = ri * segments + si
            v_idx_b = ri * segments + sn
            v_idx_c = (ri + 1) * segments + sn
            v_idx_d = (ri + 1) * segments + si
            try:
                face = bm.faces.new((new_verts[v_idx_a], new_verts[v_idx_b], new_verts[v_idx_c], new_verts[v_idx_d]))
                new_faces.append(face)
            except ValueError: # Face already exists or invalid
                pass

    # Create end caps (triangular fans)
    # Tail cap
    if profile_points[0][1] > 0.001:
        tail_center_v = bm.verts.new((0, profile_points[0][0], 0))
        new_verts.append(tail_center_v)
        for si in range(segments):
            v1 = new_verts[si]
            v2 = new_verts[(si + 1) % segments]
            try:
                face = bm.faces.new((tail_center_v, v2, v1))
                new_faces.append(face)
            except ValueError: pass

    # Nose cap
    if profile_points[-1][1] > 0.001:
        nose_center_v = bm.verts.new((0, profile_points[-1][0], 0))
        new_verts.append(nose_center_v)
        for si in range(segments):
            v1 = new_verts[(rings-1)*segments + si]
            v2 = new_verts[(rings-1)*segments + (si + 1) % segments]
            try:
                face = bm.faces.new((nose_center_v, v1, v2))
                new_faces.append(face)
            except ValueError: pass
            
    return new_verts, new_faces

def create_wing_object(root_chord, tip_chord, span, thickness=0.12,
                       sweep_angle=0, dihedral=0, segments=8, name="Wing"):
    """Create a wing object with NACA-style airfoil cross-section."""
    verts = []
    faces = []
    n_profile = 12  # points around the airfoil
    
    for i in range(segments + 1):
        t = i / segments
        chord = root_chord + t * (tip_chord - root_chord)
        
        # X-offset is along the span, Y-offset is chord-wise
        x_span_pos = t * span
        y_sweep = t * span * math.tan(math.radians(sweep_angle))
        z_dih = t * span * math.sin(math.radians(dihedral))
        th = chord * thickness
        
        # Airfoil profile (simplified NACA)
        for j in range(n_profile):
            angle = 2 * math.pi * j / n_profile
            px = chord * (0.5 - 0.5 * math.cos(angle)) # Chord-wise position
            pz = th * math.sin(angle) * (0.6 if angle < math.pi else 0.4) # Thickness (camber)
            
            verts.append((x_span_pos, y_sweep + px - chord/2, z_dih + pz))
        
        if i > 0:
            for j in range(n_profile):
                jn = (j + 1) % n_profile
                base = (i - 1) * n_profile
                curr = i * n_profile
                faces.append((base + j, base + jn, curr + jn, curr + j))
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def add_primitive_object(type, name, location=(0,0,0), rotation=(0,0,0), scale=(1,1,1), **kwargs):
    """Helper to add basic primitives and set properties."""
    bpy.ops.object.select_all(action='DESELECT')
    if type == 'CYLINDER':
        bpy.ops.mesh.primitive_cylinder_add(
            radius=kwargs.get('radius', 1), depth=kwargs.get('depth', 2),
            vertices=kwargs.get('segments', 12), location=location, rotation=rotation)
    elif type == 'CONE':
        bpy.ops.mesh.primitive_cone_add(
            radius1=kwargs.get('radius1', 1), radius2=kwargs.get('radius2', 0),
            depth=kwargs.get('depth', 2), vertices=kwargs.get('segments', 12),
            location=location, rotation=rotation)
    elif type == 'CUBE':
        bpy.ops.mesh.primitive_cube_add(size=kwargs.get('size', 2), location=location)
    elif type == 'SPHERE':
        bpy.ops.mesh.primitive_uv_sphere_add(
            radius=kwargs.get('radius', 1), segments=kwargs.get('segments', 16),
            ring_count=kwargs.get('ring_count', 8), location=location)
    
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = scale
    for p in obj.data.polygons: p.use_smooth = True
    return obj

# --- Main Script ---

# 1. Clear scene
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# 2. Import existing model
print(f"Importing GLB from: {INPUT_PATH}")
bpy.ops.import_scene.gltf(filepath=INPUT_PATH)

# Get the imported object. Assuming it's the only mesh object in the scene.
main_obj = None
for obj in bpy.context.scene.objects:
    if obj.type == 'MESH':
        main_obj = obj
        break

if not main_obj:
    print("Error: No mesh object found after import. Exiting.")
    exit()

main_obj.name = "SBD_Dauntless_Base"
print(f"Found and renamed imported object: {main_obj.name}")

# Clear any existing materials on the imported object to re-apply
main_obj.data.materials.clear()

# --- Materials ---
mat_fuselage = make_mat("SBD_Fuselage", (0.30, 0.33, 0.38), 0.4, 0.55) # Blue-grey
mat_cowling = make_mat("SBD_Cowling", (0.12, 0.12, 0.15), 0.7, 0.35)  # Dark gunmetal
mat_canopy_glass = make_mat("SBD_CanopyGlass", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.3) # Translucent glass
mat_prop = make_mat("SBD_Propeller", (0.08, 0.06, 0.04), 0.2, 0.70)   # Dark wood
mat_prop_tip = make_mat("SBD_PropellerTip", (0.80, 0.70, 0.10), 0.1, 0.50) # Yellow tip
mat_gear = make_mat("SBD_LandingGear", (0.05, 0.05, 0.05), 0.3, 0.80) # Matt black
mat_ordnance = make_mat("SBD_Ordnance", (0.22, 0.25, 0.18), 0.2, 0.70) # Olive drab

# Add all materials to the main object's material slots
all_materials = [mat_fuselage, mat_cowling, mat_canopy_glass, mat_prop, mat_prop_tip, mat_gear, mat_ordnance]
for mat in all_materials:
    if mat.name not in [s.material.name for s in main_obj.material_slots if s.material]:
        main_obj.data.materials.append(mat)

# Get material indices
idx_fuselage = main_obj.data.materials.find(mat_fuselage.name)
idx_cowling = main_obj.data.materials.find(mat_cowling.name)
idx_canopy_glass = main_obj.data.materials.find(mat_canopy_glass.name)
idx_prop = main_obj.data.materials.find(mat_prop.name)
idx_prop_tip = main_obj.data.materials.find(mat_prop_tip.name)
idx_gear = main_obj.data.materials.find(mat_gear.name)
idx_ordnance = main_obj.data.materials.find(mat_ordnance.name)

# Apply transforms to main_obj so we work in local space (important before bmesh operations)
bpy.context.view_layer.objects.active = main_obj
main_obj.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# --- Dimensions (from blueprint) ---
L = 10.09  # Length
W = 12.65  # Wingspan
engine_D = 1.17 # Engine diameter
prop_D = 3.12   # Propeller diameter
max_fuselage_R = 0.62 # Max fuselage radius (thin body)
cowl_R = 0.55   # Engine cowl radius (compact)

# --- Use BMesh to modify the existing mesh ---
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(main_obj.data)

# Clear ALL existing geometry from the imported model.
# The existing model is a basic placeholder. It's easier to rebuild accurate SBD geometry
# within the context of the imported object than to sculpt the generic base.
bmesh.ops.delete(bm, geom=bm.verts[:], do_merge=False)

# Store new geometry for material assignment
fuselage_faces = []
cowling_faces = []
canopy_faces = []
propeller_faces = []
gear_faces = []
ordnance_faces = []
detail_faces = []

# 1. Fuselage - Use the SBD's distinct profile (lathe body)
half_L = L / 2
fuselage_profile = [
    (-half_L, 0.05),                              # Tail tip (radius 0.05 to ensure cap)
    (-half_L + 1.0, max_fuselage_R * 0.4),        # Tapered tail start
    (-half_L + 2.5, max_fuselage_R * 0.8),        # Max fuselage behind cockpit
    (half_L - 3.0, max_fuselage_R * 0.95),        # Main fuselage, cockpit area
    (half_L - 1.5, cowl_R * 1.05),                # Transition to cowl
    (half_L - 0.5, cowl_R),                       # Cowl start
    (half_L, cowl_R * 0.7),                       # Cowl front, before spinner (radius 0.7 of cowl_R)
]
fuselage_verts, current_fuselage_faces = create_lathe_body_bmesh(bm, fuselage_profile, segments=24)
fuselage_faces.extend(current_fuselage_faces)

# Assign cowling material to the very front faces of the fuselage
segments = 24
rings = len(fuselage_profile)
# Faces for the last two rings belong to the cowling
for i in range(segments):
    if (rings - 2) * segments + i < len(current_fuselage_faces):
        cowling_faces.append(current_fuselage_faces[(rings - 2) * segments + i])
    if (rings - 1) * segments + i < len(current_fuselage_faces):
        cowling_faces.append(current_fuselage_faces[(rings - 1) * segments + i])

# 2. Engine Spinner (front of the cowling)
spinner_obj = add_primitive_object('CONE', "PropSpinner",
                                   location=(0, half_L + 0.08, 0),
                                   rotation=(math.pi/2, 0, 0), # Aligned along Y
                                   radius1=cowl_R * 0.35, radius2=0.03, depth=0.3, segments=12)
bpy.ops.object.select_all(action='DESELECT')
spinner_obj.select_set(True)
bpy.context.view_layer.objects.active = main_obj # Set main_obj as active to join
bpy.ops.object.join()
# Re-get bm after join
bmesh.update_edit_mesh(main_obj.data) # Update mesh data if necessary
bm = bmesh.from_edit_mesh(main_obj.data)
# No specific face assignment for spinner, it'll be part of the main mesh now
# (can't easily select its faces after join without knowing indices)
# Better: assign materials to newly created objects *before* joining.

# Re-do spinner/prop creation as separate objects, then join and assign materials.
# This approach is cleaner for material assignment.
bpy.ops.object.mode_set(mode='OBJECT') # Exit edit mode to create new objects

# 2. Engine Spinner and Propeller
all_additional_objects = []

spinner_obj = add_primitive_object('CONE', "PropSpinner",
                                   location=(0, half_L + 0.08, 0),
                                   rotation=(math.pi/2, 0, 0), # Aligned along Y
                                   radius1=cowl_R * 0.35, radius2=0.03, depth=0.3, segments=12)
spinner_obj.data.materials.append(mat_cowling)
all_additional_objects.append(spinner_obj)

propeller_radius = prop_D / 2
propeller_y_pos = half_L + 0.30
prop_blade_length = propeller_radius - (cowl_R * 0.35) # Length from spinner base
prop_blade_width = 0.2
prop_blade_thickness = 0.04
prop_blade_offset_y = 0.1 # Offset from Y axis for blade base

for i in range(3): # 3-blade propeller
    angle = 2 * math.pi * i / 3
    blade_obj = add_primitive_object('CUBE', f"PropBlade{i+1}", size=1.0)
    
    # Scale and position blade
    blade_obj.scale = (prop_blade_thickness, prop_blade_length, prop_blade_width / 2) # X, Y, Z
    blade_obj.location = (0, propeller_y_pos + prop_blade_length/2, 0)
    blade_obj.rotation_euler = (0, angle, 0) # Rotate around Y-axis
    
    # Apply rotation for correct local axes before moving for pitch
    bpy.context.view_layer.objects.active = blade_obj
    blade_obj.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    
    # Add slight pitch to the blade
    blade_obj.rotation_euler.x = math.radians(15) # Pitch
    
    # Material assignment for blade and tip
    blade_obj.data.materials.append(mat_prop)
    if mat_prop_tip.name not in [s.material.name for s in blade_obj.material_slots if s.material]:
        blade_obj.data.materials.append(mat_prop_tip)
    idx_tip = blade_obj.data.materials.find(mat_prop_tip.name)
    
    bpy.ops.object.mode_set(mode='EDIT')
    bm_blade = bmesh.from_edit_mesh(blade_obj.data)
    # Select faces at the tip (e.g., top 10% of blade length)
    tip_faces = [f for f in bm_blade.faces if f.calc_center_median().y > propeller_y_pos + prop_blade_length * 0.8]
    for f in tip_faces:
        f.material_index = idx_tip
    bmesh.update_edit_mesh(blade_obj.data)
    bpy.ops.object.mode_set(mode='OBJECT')
    
    all_additional_objects.append(blade_obj)

# 3. HUGE straight wings — the defining visual feature
wing_root_chord = 2.8
wing_tip_chord = 1.4
wing_thickness_ratio = 0.14 # 14% thickness
wing_dihedral = 4.0 # degrees
wing_y_pos = 0.3
wing_z_pos = -0.12 # Slightly below fuselage center
wing_span_each = (W / 2) - (max_fuselage_R * 0.8) # Account for fuselage width at root

left_wing_obj = create_wing_object(wing_root_chord, wing_tip_chord, wing_span_each,
                                   wing_thickness_ratio, sweep_angle=0, dihedral=wing_dihedral, segments=12, name="LeftWing")
left_wing_obj.location = (-wing_span_each - max_fuselage_R * 0.8, wing_y_pos, wing_z_pos)
left_wing_obj.rotation_euler.z = math.pi # Flip for left side
left_wing_obj.data.materials.append(mat_fuselage)
all_additional_objects.append(left_wing_obj)

right_wing_obj = create_wing_object(wing_root_chord, wing_tip_chord, wing_span_each,
                                    wing_thickness_ratio, sweep_angle=0, dihedral=wing_dihedral, segments=12, name="RightWing")
right_wing_obj.location = (wing_span_each + max_fuselage_R * 0.8, wing_y_pos, wing_z_pos)
right_wing_obj.data.materials.append(mat_fuselage)
all_additional_objects.append(right_wing_obj)

# 4. Long tandem greenhouse canopy (pilot + rear gunner)
canopy_width = 0.55
canopy_height = 0.38
fuselage_top_z = max_fuselage_R * 0.9 # Approx top of fuselage

# Pilot canopy (front section)
pilot_canopy_verts = [
    (canopy_width/2, half_L - 3.0, fuselage_top_z),
    (-canopy_width/2, half_L - 3.0, fuselage_top_z),
    (-canopy_width/2, half_L - 1.0, fuselage_top_z),
    (canopy_width/2, half_L - 1.0, fuselage_top_z),
    (canopy_width/2 * 0.8, half_L - 3.0, fuselage_top_z + canopy_height),
    (-canopy_width/2 * 0.8, half_L - 3.0, fuselage_top_z + canopy_height),
    (-canopy_width/2 * 0.8, half_L - 1.0, fuselage_top_z + canopy_height),
    (canopy_width/2 * 0.8, half_L - 1.0, fuselage_top_z + canopy_height),
]
pilot_canopy_faces = [
    (0,1,2,3), (0,4,5,1), (1,5,6,2), (2,6,7,3), (3,7,4,0), (4,7,6,5)
]
pilot_canopy_mesh = bpy.data.meshes.new("PilotCanopyMesh")
pilot_canopy_mesh.from_pydata(pilot_canopy_verts, [], pilot_canopy_faces)
pilot_canopy_obj = bpy.data.objects.new("PilotCanopy", pilot_canopy_mesh)
bpy.context.collection.objects.link(pilot_canopy_obj)
pilot_canopy_obj.data.materials.append(mat_canopy_glass)
for p in pilot_canopy_obj.data.polygons: p.use_smooth = True
all_additional_objects.append(pilot_canopy_obj)

# Rear gunner canopy (longer, extending backwards)
gunner_canopy_verts = [
    (canopy_width/2, half_L - 4.5, fuselage_top_z - 0.05), # Start further back
    (-canopy_width/2, half_L - 4.5, fuselage_top_z - 0.05),
    (-canopy_width/2, half_L - 1.0, fuselage_top_z - 0.05), # Extends to pilot canopy
    (canopy_width/2, half_L - 1.0, fuselage_top_z - 0.05),
    (canopy_width/2 * 0.8, half_L - 4.5, fuselage_top_z - 0.05 + canopy_height * 0.8),
    (-canopy_width/2 * 0.8, half_L - 4.5, fuselage_top_z - 0.05 + canopy_height * 0.8),
    (-canopy_width/2 * 0.8, half_L - 1.0, fuselage_top_z - 0.05 + canopy_height * 0.8),
    (canopy_width/2 * 0.8, half_L - 1.0, fuselage_top_z - 0.05 + canopy_height * 0.8),
]
gunner_canopy_faces = [
    (0,1,2,3), (0,4,5,1), (1,5,6,2), (2,6,7,3), (3,7,4,0), (4,7,6,5)
]
gunner_canopy_mesh = bpy.data.meshes.new("GunnerCanopyMesh")
gunner_canopy_mesh.from_pydata(gunner_canopy_verts, [], gunner_canopy_faces)
gunner_canopy_obj = bpy.data.objects.new("RearGunnerCanopy", gunner_canopy_mesh)
bpy.context.collection.objects.link(gunner_canopy_obj)
gunner_canopy_obj.data.materials.append(mat_canopy_glass)
for p in gunner_canopy_obj.data.polygons: p.use_smooth = True
all_additional_objects.append(gunner_canopy_obj)


# 5. Tail surfaces
tail_y_pos = -half_L + 0.8 # Towards the rear
tail_fin_z = 0.05
tail_fin_span = 0.6 # Vertical span
tail_fin_chord = 0.7
tail_fin_thickness = 0.03

# Vertical Stabilizer
vert_stab_obj = create_wing_object(tail_fin_chord, tail_fin_chord * 0.6, tail_fin_span,
                                   tail_fin_thickness, sweep_angle=10, dihedral=0, segments=4, name="VerticalStabilizer")
vert_stab_obj.rotation_euler.x = math.pi / 2 # Rotate to be vertical
vert_stab_obj.location = (0, tail_y_pos, tail_fin_z + tail_fin_span/2) # Centered at base of fin
vert_stab_obj.data.materials.append(mat_fuselage)
all_additional_objects.append(vert_stab_obj)

# Horizontal Stabilizers (both sides)
horiz_stab_span = 1.5 # Half span
horiz_stab_chord = 0.6
horiz_stab_thickness = 0.03
for s_mult in [-1, 1]:
    horiz_stab_obj = create_wing_object(horiz_stab_chord, horiz_stab_chord * 0.8, horiz_stab_span,
                                        horiz_stab_thickness, sweep_angle=5, dihedral=0, segments=4, name=f"HorizontalStabilizer_{s_mult}")
    horiz_stab_obj.location = (s_mult * (horiz_stab_span / 2 + 0.1), tail_y_pos - 0.03, tail_fin_z + 0.02)
    if s_mult == -1: # Flip for left side
        horiz_stab_obj.rotation_euler.z = math.pi
    horiz_stab_obj.data.materials.append(mat_fuselage)
    all_additional_objects.append(horiz_stab_obj)

# 6. PROMINENT fixed landing gear with teardrop wheel fairings
gear_x_offset = 0.8 # X position of landing gear strut
gear_y_pos = 0.6 # Y position (slightly forward of wing)
gear_z_pos_base = -0.35 # Z position for strut attachment point
strut_radius = 0.05
strut_height = 0.55
wheel_radius = 0.3 # Approx
wheel_thickness = 0.15

for side_mult in [-1, 1]:
    strut_obj = add_primitive_object('CYLINDER', f"GearStrut_{side_mult}",
                                     location=(side_mult * gear_x_offset, gear_y_pos, gear_z_pos_base - strut_height/2),
                                     rotation=(math.pi/2, 0, 0), # Aligned along Y
                                     radius=strut_radius, depth=strut_height, segments=8)
    strut_obj.data.materials.append(mat_gear)
    all_additional_objects.append(strut_obj)

    wheel_obj = add_primitive_object('CYLINDER', f"Wheel_{side_mult}",
                                     location=(side_mult * gear_x_offset, gear_y_pos + 0.05, gear_z_pos_base - strut_height - wheel_radius + 0.05),
                                     rotation=(0, math.pi/2, 0), # Aligned along X (wheel axis)
                                     radius=wheel_radius, depth=wheel_thickness, segments=16)
    wheel_obj.data.materials.append(mat_gear)
    all_additional_objects.append(wheel_obj)

    # Teardrop wheel fairings (simplified as a stretched capsule)
    fairing_length = 0.65
    fairing_radius_x = 0.14
    fairing_radius_z = 0.18 # Slightly wider vertically
    
    # Create a capsule using bmesh
    bm_fairing = bmesh.new()
    bmesh.ops.create_uvsphere(bm_fairing, u_segments=16, v_segments=8, radius=1.0) # Create a sphere
    
    # Stretch it into a capsule shape along Y
    bmesh.ops.scale(bm_fairing, verts=bm_fairing.verts, vec=(fairing_radius_x, fairing_length / 2, fairing_radius_z))
    
    fairing_mesh = bpy.data.meshes.new(f"Fairing_{side_mult}_Mesh")
    bm_fairing.to_mesh(fairing_mesh)
    bm_fairing.free()
    
    fairing_obj = bpy.data.objects.new(f"WheelFairing_{side_mult}", fairing_mesh)
    bpy.context.collection.objects.link(fairing_obj)
    
    # Position the fairing to cover the wheel
    fairing_obj.location = (side_mult * gear_x_offset, gear_y_pos + 0.05, gear_z_pos_base - strut_height - wheel_radius + 0.05)
    fairing_obj.rotation_euler.x = math.pi/2 # Align along Y
    fairing_obj.data.materials.append(mat_fuselage) # Fairings are usually body color
    all_additional_objects.append(fairing_obj)

# 7. Centerline bomb
bomb_length = 1.2
bomb_radius = 0.14
bomb_y_pos = 0.2
bomb_z_pos = -max_fuselage_R - bomb_radius - 0.1 # Below fuselage

bomb_body_obj = add_primitive_object('CYLINDER', "CenterlineBombBody",
                                     location=(0, bomb_y_pos, bomb_z_pos),
                                     rotation=(math.pi/2, 0, 0), # Aligned along Y
                                     radius=bomb_radius, depth=bomb_length, segments=12)
bomb_body_obj.data.materials.append(mat_ordnance)
all_additional_objects.append(bomb_body_obj)

bomb_nose_obj = add_primitive_object('CONE', "BombNose",
                                     location=(0, bomb_y_pos + bomb_length/2, bomb_z_pos),
                                     rotation=(math.pi/2, 0, 0), # Point forward
                                     radius1=bomb_radius, radius2=0.01, depth=bomb_radius * 0.8, segments=12)
bomb_nose_obj.data.materials.append(mat_ordnance)
all_additional_objects.append(bomb_nose_obj)

bomb_tail_obj = add_primitive_object('CONE', "BombTail",
                                     location=(0, bomb_y_pos - bomb_length/2, bomb_z_pos),
                                     rotation=(-math.pi/2, 0, 0), # Point backward
                                     radius1=bomb_radius, radius2=0.01, depth=bomb_radius * 0.8, segments=12)
bomb_tail_obj.data.materials.append(mat_ordnance)
all_additional_objects.append(bomb_tail_obj)

# Bomb fins
fin_width = 0.2
fin_height = 0.3
fin_thickness = 0.02
for i in range(4):
    fin_angle = 2 * math.pi * i / 4
    fin_obj = add_primitive_object('CUBE', f"BombFin{i}", size=1.0)
    fin_obj.scale = (fin_thickness, fin_width, fin_height)
    fin_obj.location = (0, bomb_y_pos - bomb_length/2 - bomb_radius*0.4, bomb_z_pos)
    fin_obj.rotation_euler = (0, 0, fin_angle)
    fin_obj.data.materials.append(mat_ordnance)
    all_additional_objects.append(fin_obj)

# 8. Additional details
# Carburetor air intake (top of fuselage, behind prop)
intake_width = 0.3
intake_length = 0.5
intake_height = 0.15
intake_y_pos = half_L - 1.5
intake_z_pos = max_fuselage_R * 0.95 + intake_height/2 + 0.05 # On top of fuselage
intake_obj = add_primitive_object('CUBE', "CarbIntake", size=1.0,
                                  scale=(intake_width, intake_length, intake_height),
                                  location=(0, intake_y_pos, intake_z_pos))
intake_obj.data.materials.append(mat_fuselage)
all_additional_objects.append(intake_obj)

# Oil cooler scoop (under fuselage, behind prop)
scoop_width = 0.4
scoop_length = 0.6
scoop_height = 0.2
scoop_y_pos = half_L - 1.2
scoop_z_pos = -max_fuselage_R * 0.95 - scoop_height/2 - 0.05 # Below fuselage
scoop_obj = add_primitive_object('CUBE', "OilCoolerScoop", size=1.0,
                                 scale=(scoop_width, scoop_length, scoop_height),
                                 location=(0, scoop_y_pos, scoop_z_pos))
scoop_obj.data.materials.append(mat_fuselage)
all_additional_objects.append(scoop_obj)

# Antenna mast (on top of fuselage, mid-rear)
antenna_y_pos = -half_L + 2.0
antenna_z_pos = max_fuselage_R * 0.95 + 0.1 # On top
antenna_height = 0.8
antenna_radius = 0.02
antenna_obj = add_primitive_object('CYLINDER', "AntennaMast",
                                   location=(0, antenna_y_pos, antenna_z_pos + antenna_height/2),
                                   radius=antenna_radius, depth=antenna_height, segments=6,
                                   rotation=(math.pi/2, 0, 0)) # Aligned along Y
antenna_obj.data.materials.append(mat_gear) # Dark color
all_additional_objects.append(antenna_obj)

# Pitot tube (on wing, usually right wing)
pitot_y_pos = 1.0 # Forward of wing leading edge (relative to wing root)
pitot_x_pos = W/2 * 0.7 # Outboard on right wing
pitot_z_pos = wing_z_pos # Wing level
pitot_length = 0.4
pitot_radius = 0.01
pitot_obj = add_primitive_object('CYLINDER', "PitotTube",
                                 location=(pitot_x_pos, pitot_y_pos, pitot_z_pos),
                                 radius=pitot_radius, depth=pitot_length, segments=6,
                                 rotation=(math.pi/2, math.pi/2, 0)) # Point forward along Y
pitot_obj.data.materials.append(mat_gear)
all_additional_objects.append(pitot_obj)

# Rear gunner twin .30 cal machine guns (simple cylinders)
gun_length = 0.8
gun_radius = 0.03
gun_y_pos = half_L - 4.5 - 0.5 # Behind gunner canopy
gun_z_pos = fuselage_top_z + canopy_height * 0.6 # From top of canopy
gun_x_offset = 0.1 # Twin guns
for side_mult in [-1, 1]:
    gun_obj = add_primitive_object('CYLINDER', f"RearGun_{side_mult}",
                                   location=(side_mult * gun_x_offset, gun_y_pos, gun_z_pos),
                                   radius=gun_radius, depth=gun_length, segments=8,
                                   rotation=(math.pi/2, 0, 0)) # Point backwards along Y
    gun_obj.data.materials.append(mat_gear)
    all_additional_objects.append(gun_obj)

# Arresting hook (tail)
hook_y_pos = -half_L + 0.2
hook_z_pos = -0.1 # Below tail
hook_length = 0.5
hook_thickness = 0.05
hook_obj = add_primitive_object('CUBE', "ArrestingHook", size=1.0,
                                scale=(hook_thickness, hook_length, hook_thickness),
                                location=(0, hook_y_pos - hook_length/2, hook_z_pos))
hook_obj.data.materials.append(mat_gear)
all_additional_objects.append(hook_obj)

# Re-enter edit mode to assign materials to fuselage parts created with bmesh
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(main_obj.data) # Get updated BMesh

# Assign materials to fuselage and cowling faces
for f in fuselage_faces:
    f.material_index = idx_fuselage
for f in cowling_faces:
    f.material_index = idx_cowling

bmesh.update_edit_mesh(main_obj.data)
bpy.ops.object.mode_set(mode='OBJECT')

# Join all newly created parts to the main_obj
bpy.ops.object.select_all(action='DESELECT')
main_obj.select_set(True)
bpy.context.view_layer.objects.active = main_obj

for obj_to_join in all_additional_objects:
    if obj_to_join:
        obj_to_join.select_set(True)

bpy.ops.object.join()

# Finalize the main object
final_obj = bpy.context.active_object
final_obj.name = "SBD_Dauntless_Final"

# Add Subdivision Surface modifier for smoothing
mod = final_obj.modifiers.new("Subsurf", 'SUBSURF')
mod.levels = 1
mod.render_levels = 2

# Apply all modifiers (Subsurf)
bpy.context.view_layer.objects.active = final_obj
final_obj.select_set(True)
bpy.ops.object.modifier_apply(modifier="Subsurf")

# Smooth shading
bpy.ops.object.shade_smooth()

# UV unwrap
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')

# Apply transforms (important for GLB export)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# Export GLB
print(f"Exporting GLB to: {OUTPUT_PATH}")
bpy.ops.export_scene.gltf(
    filepath=OUTPUT_PATH,
    export_format='GLB',
    use_selection=True,
    export_apply=True,
    export_normals=True,
    export_materials='EXPORT',
    export_draco_mesh_compression_enable=False,
)
print("SCULPTOR_EXPORT_OK")
print(f"VERTICES: {len(final_obj.data.vertices)}")
print(f"FACES: {len(final_obj.data.polygons)}")
print(f"MATERIALS: {len(final_obj.data.materials)}")