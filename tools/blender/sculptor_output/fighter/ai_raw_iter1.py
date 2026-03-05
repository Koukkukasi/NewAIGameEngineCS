import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# --- Configuration ---
OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"
IMPORT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"

# --- Clear Scene ---
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# --- Materials ---
# NOTE: Do NOT use mat.blend_method or mat.shadow_method — REMOVED in Blender 5.0!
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
            # For transparency, Blender 5.0+ handles it via BSDF Alpha
    return mat

mat_fuselage = make_mat("F4U_Fuselage", (0.30, 0.33, 0.38), 0.4, 0.55) # Blue-grey
mat_cowling = make_mat("F4U_Cowling", (0.12, 0.12, 0.15), 0.7, 0.35) # Dark gunmetal
mat_canopy = make_mat("F4U_Canopy", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5) # Translucent glass blue
mat_propeller = make_mat("F4U_Propeller", (0.08, 0.06, 0.04), 0.2, 0.70) # Dark wood
mat_prop_tip = make_mat("F4U_PropellerTip", (0.80, 0.70, 0.10), 0.1, 0.50) # Yellow tip
mat_gear = make_mat("F4U_LandingGear", (0.05, 0.05, 0.05), 0.3, 0.80) # Matte black
mat_guns = make_mat("F4U_Guns", (0.1, 0.1, 0.1), 0.9, 0.2) # Shiny dark metal

# Assign material to entire object (utility for new primitives)
def assign_material(obj, mat):
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

# Assign material to specific faces (for existing mesh parts)
def assign_material_to_faces(obj, mat, face_indices):
    if not obj or not mat: return
    if mat.name not in [slot.material.name for slot in obj.material_slots if slot.material]:
        obj.data.materials.append(mat)
    mat_idx = list(obj.data.materials).index(mat)
    for fi in face_indices:
        if fi < len(obj.data.polygons):
            obj.data.polygons[fi].material_index = mat_idx

# --- Helper functions for adding simple primitives (for new details) ---
def create_cylinder(name, radius, depth, location=(0,0,0), rotation=(0,0,0), scale=(1,1,1)):
    bpy.ops.mesh.primitive_cylinder_add(
        radius=radius, depth=depth, enter_editmode=False,
        location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = Vector(scale)
    return obj

def create_cube(name, size, location=(0,0,0), rotation=(0,0,0), scale=(1,1,1)):
    bpy.ops.mesh.primitive_cube_add(
        size=size, enter_editmode=False,
        location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = Vector(scale)
    return obj

def create_cone(name, radius1, radius2, depth, location=(0,0,0), rotation=(0,0,0), scale=(1,1,1)):
    bpy.ops.mesh.primitive_cone_add(
        radius1=radius1, radius2=radius2, depth=depth, enter_editmode=False,
        location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = Vector(scale)
    return obj

# --- Import Existing Model ---
print(f"Importing GLB from: {IMPORT_PATH}")
bpy.ops.import_scene.gltf(filepath=IMPORT_PATH)

# Get the imported object(s)
imported_objects_raw = [obj for obj in bpy.context.scene.objects if obj.name.startswith("aircraft_fighter_v8")]
if not imported_objects_raw:
    print("Error: Could not find imported object(s). Exiting.")
    exit()

# Join all parts of the imported model into a single object for easier editing
bpy.ops.object.select_all(action='DESELECT')
for obj in imported_objects_raw:
    obj.select_set(True)
bpy.context.view_layer.objects.active = imported_objects_raw[0]
bpy.ops.object.join()
imported_plane = bpy.context.active_object
imported_plane.name = "F4U_Corsair_Base"

print(f"Imported and joined object: {imported_plane.name}")

# --- Proportional Scaling ---
bpy.ops.object.select_all(action='DESELECT')
imported_plane.select_set(True)
bpy.context.view_layer.objects.active = imported_plane

# Ensure origin is at geometry center for reliable scaling
bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')

bbox = imported_plane.bound_box
min_vec = Vector(bbox[0])
max_vec = Vector(bbox[6])
current_length = max_vec.y - min_vec.y # Assuming Y is length axis
current_wingspan = max_vec.x - min_vec.x # Assuming X is wingspan axis

target_length = 10.26
target_wingspan = 12.5 # Will be adjusted by gull wing

scale_factor_y = target_length / current_length
imported_plane.scale *= scale_factor_y
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True) # Apply scale

# Recalculate dimensions after applying scale
bbox = imported_plane.bound_box
min_vec = Vector(bbox[0])
max_vec = Vector(bbox[6])
current_length = max_vec.y - min_vec.y
current_wingspan = max_vec.x - min_vec.x
current_height = max_vec.z - min_vec.z

print(f"Scaled length: {current_length:.2f}m, Scaled wingspan: {current_wingspan:.2f}m")

# --- Enter Edit Mode for BMesh operations ---
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(imported_plane.data)
bm.verts.ensure_lookup_table()
bm.faces.ensure_lookup_table()

# --- 1. Reshape Fuselage (Sleek cigar-shaped body with long nose) ---
# Assuming nose is +Y, tail is -Y.
# The current model is somewhat cylindrical, needs more taper.
# Max fuselage radius: 0.72m -> diameter 1.44m
# Engine cowl radius: 0.68m -> diameter 1.36m

# Approximate Y-coordinates for fuselage sections
nose_y_tip = max_vec.y # Frontmost point
tail_y_tip = min_vec.y # Rearmost point
fuselage_center_y = (nose_y_tip + tail_y_tip) / 2

# Long nose section: 40% of fuselage length
engine_section_length = target_length * 0.4
engine_start_y = nose_y_tip - engine_section_length

# Taper nose and tail
for v in bm.verts:
    # Nose taper
    if v.co.y > engine_start_y:
        t = (v.co.y - engine_start_y) / (nose_y_tip - engine_start_y) # 0 at engine_start_y, 1 at nose_tip
        scale_factor = 1.0 - (t * 0.3) # Taper to 70% of current diameter at tip
        v.co.x *= scale_factor
        v.co.z *= scale_factor
    # Tail taper (rear ~2m)
    elif v.co.y < tail_y_tip + 2.0:
        t = (v.co.y - tail_y_tip) / 2.0 # 0 at tail_tip, 1 at 2m from tip
        scale_factor = 0.4 + (t * 0.6) # Taper from 40% at tip to 100% at 2m from tip
        v.co.x *= scale_factor
        v.co.z *= scale_factor

# --- 2. Inverted Gull Wing (CRITICAL!) ---
# Rotate inner wing sections down (-3 deg), outer wing sections up (+5 deg).
# Approximate wing root X-position: 0.8m
# Approximate elbow X-position: 1.5m
# Approximate wing Y-position (chord line): fuselage_center_y - 0.5 (slightly back from center)
# Approximate wing Z-position (vertical offset): -0.18 (below fuselage centerline)

wing_y_pos = fuselage_center_y - 0.5
wing_z_pos = -0.18

wing_root_x = 0.8
elbow_x = 1.5

# Define rotation pivots and angles
pivot_inner_left_co = Vector((-wing_root_x, wing_y_pos, wing_z_pos))
pivot_inner_right_co = Vector((wing_root_x, wing_y_pos, wing_z_pos))
pivot_outer_left_co = Vector((-elbow_x, wing_y_pos, wing_z_pos))
pivot_outer_right_co = Vector((elbow_x, wing_y_pos, wing_z_pos))

angle_inner_rad = math.radians(-3) # Downwards around wing's longitudinal (X) axis
angle_outer_rad = math.radians(5)  # Upwards around wing's longitudinal (X) axis

# Collect vertex indices for each section using coordinates
vg_inner_left_indices = []
vg_outer_left_indices = []
vg_inner_right_indices = []
vg_outer_right_indices = []

for v in bm.verts:
    # Check if vertex is within the general Y-range of the wing
    if abs(v.co.y - wing_y_pos) < imported_plane.dimensions.y / 4: # Roughly 1/4 of length
        if v.co.x < 0: # Left wing
            if v.co.x > -elbow_x: # Inner section
                vg_inner_left_indices.append(v.index)
            else: # Outer section
                vg_outer_left_indices.append(v.index)
        else: # Right wing
            if v.co.x < elbow_x: # Inner section
                vg_inner_right_indices.append(v.index)
            else: # Outer section
                vg_outer_right_indices.append(v.index)

# Apply transformations to vertex coordinates
for v_idx in vg_inner_left_indices:
    v = bm.verts[v_idx]
    translated_v = v.co - pivot_inner_left_co
    rotated_v = Matrix.Rotation(angle_inner_rad, 4, 'X') @ translated_v
    v.co = rotated_v + pivot_inner_left_co
for v_idx in vg_outer_left_indices:
    v = bm.verts[v_idx]
    translated_v = v.co - pivot_outer_left_co
    rotated_v = Matrix.Rotation(angle_outer_rad, 4, 'X') @ translated_v
    v.co = rotated_v + pivot_outer_left_co
for v_idx in vg_inner_right_indices:
    v = bm.verts[v_idx]
    translated_v = v.co - pivot_inner_right_co
    rotated_v = Matrix.Rotation(angle_inner_rad, 4, 'X') @ translated_v
    v.co = rotated_v + pivot_inner_right_co
for v_idx in vg_outer_right_indices:
    v = bm.verts[v_idx]
    translated_v = v.co - pivot_outer_right_co
    rotated_v = Matrix.Rotation(angle_outer_rad, 4, 'X') @ translated_v
    v.co = rotated_v + pivot_outer_right_co

# Update mesh data with new vertex coordinates
bmesh.update_edit_mesh(imported_plane.data)
bpy.ops.object.mode_set(mode='OBJECT') # Exit edit mode temporarily
imported_plane.data.update()
imported_plane.data.calc_normals_split()

all_objects = [imported_plane] # Start list of objects to be joined

# --- 3. Canopy Adjustment ---
# The canopy is likely a distinct part of the main mesh now after joining.
# Find canopy faces based on Z and Y position, and assign material.
canopy_face_indices = []
# Approximate canopy dimensions from reference: length=1.8, width=0.72, height=0.50
canopy_y_center = fuselage_center_y + 0.5 # Set slightly forward of fuselage center
canopy_z_base = max_vec.z * 0.25 # On top spine

bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(imported_plane.data)
bm.faces.ensure_lookup_table()

for i, face in enumerate(bm.faces):
    center = face.calc_center_median()
    # Check if face is within the canopy's expected bounds
    if center.z > canopy_z_base - 0.1 and center.z < canopy_z_base + 0.6 and \
       center.y > canopy_y_center - 1.0 and center.y < canopy_y_center + 1.0 and \
       abs(center.x) < 0.5: # Limit width
        canopy_face_indices.append(i)

if canopy_face_indices:
    assign_material_to_faces(imported_plane, mat_canopy, canopy_face_indices)
else:
    print("Could not identify canopy section in main mesh. Skipping canopy material assignment.")

bmesh.update_edit_mesh(imported_plane.data)
bpy.ops.object.mode_set(mode='OBJECT') # Exit edit mode

# --- 4. Landing Gear ---
new_gear_parts = []

# Main Landing Gear
gear_x_offset = elbow_x * 0.7 # Inboard from elbow
gear_y_pos = wing_y_pos + 0.5 # Slightly forward of wing center
gear_z_pos = wing_z_pos - 0.7 # Below wing

# Strut (simplified)
strut_length = 1.0
strut_radius = 0.08
for side_mult in [-1, 1]:
    strut = create_cylinder(f"MLG_Strut_{'L' if side_mult == -1 else 'R'}",
                            radius=strut_radius, depth=strut_length,
                            location=(side_mult * gear_x_offset, gear_y_pos, gear_z_pos - strut_length/2),
                            rotation=(math.radians(90), 0, 0)) # Vertical
    assign_material(strut, mat_gear)
    new_gear_parts.append(strut)

    # Wheel
    wheel_radius = 0.4
    wheel_thickness = 0.15
    wheel = create_cylinder(f"MLG_Wheel_{'L' if side_mult == -1 else 'R'}",
                            radius=wheel_radius, depth=wheel_thickness,
                            location=(side_mult * gear_x_offset, gear_y_pos + 0.05, gear_z_pos - strut_length - wheel_radius + 0.1),
                            rotation=(0, math.radians(90), 0)) # Flat
    assign_material(wheel, mat_gear)
    new_gear_parts.append(wheel)

# Tail Wheel
tail_wheel_y = tail_y_tip + 0.5
tail_wheel_z = min_vec.z - 0.3
tail_wheel = create_cylinder("Tail_Wheel", radius=0.15, depth=0.08,
                             location=(0, tail_wheel_y, tail_wheel_z),
                             rotation=(0, math.radians(90), 0))
assign_material(tail_wheel, mat_gear)
new_gear_parts.append(tail_wheel)

# Tail Hook
tail_hook_y = tail_y_tip - 0.2
tail_hook_z = tail_wheel_z - 0.2
tail_hook_obj = create_cube("Tail_Hook", size=0.1,
                            location=(0, tail_hook_y, tail_hook_z),
                            scale=(1, 2, 1)) # Longer
tail_hook_obj.rotation_euler.x = math.radians(45) # Angle downwards
assign_material(tail_hook_obj, mat_gear)
new_gear_parts.append(tail_hook_obj)

all_objects.extend(new_gear_parts)

# --- 5. Guns (6x .50 cal Browning M2 Machine Guns) ---
gun_pos_y = wing_y_pos + 0.3 # Slightly forward on wing
gun_base_z = wing_z_pos # On the wing profile
gun_spacing_x = 0.5 # Spacing between guns
gun_barrel_length = 0.6
gun_barrel_radius = 0.03

gun_parts = []
for side_mult in [-1, 1]:
    for i in range(3):
        gun_x = side_mult * (elbow_x + 0.5 + (i * gun_spacing_x)) # Outboard from elbow
        gun_barrel = create_cylinder(f"Gun_{'L' if side_mult == -1 else 'R'}_{i+1}",
                                     radius=gun_barrel_radius, depth=gun_barrel_length,
                                     location=(gun_x, gun_pos_y + gun_barrel_length/2, gun_base_z), # Position tip forward
                                     rotation=(math.radians(90), 0, 0)) # Points along Y
        assign_material(gun_barrel, mat_guns)
        gun_parts.append(gun_barrel)

all_objects.extend(gun_parts)

# --- 6. Propeller Adjustments ---
prop_obj = None
spinner_obj = None

# Search for existing propeller and spinner components
for obj in bpy.context.scene.objects:
    if "propeller" in obj.name.lower() or "prop" in obj.name.lower():
        prop_obj = obj
    elif "spinner" in obj.name.lower() or "cone" in obj.name.lower():
        spinner_obj = obj

# If no prop_obj found, create a generic one
if not prop_obj:
    print("No existing propeller found, creating a default 3-blade propeller.")
    prop_diameter = 4.06
    prop_radius = prop_diameter / 2
    # Create a simple 3-blade prop (more complex than simple primitives, so simplified)
    # For a full implementation, create actual blades. For now, a cylinder for hub and 3 simple blades.
    prop_hub = create_cylinder("F4U_Prop_Hub", radius=0.18, depth=0.2,
                               location=(0, nose_y_tip + 0.1, 0), rotation=(math.radians(90),0,0))
    assign_material(prop_hub, mat_propeller)
    all_objects.append(prop_hub)

    for i in range(3):
        angle = math.radians(i * 120)
        blade_x = math.cos(angle) * (prop_radius / 2)
        blade_z = math.sin(angle) * (prop_radius / 2)
        blade = create_cube(f"F4U_Prop_Blade_{i+1}", size=1,
                            location=(blade_x, nose_y_tip + 0.1, blade_z),
                            scale=(0.1, prop_radius, 0.02))
        blade.rotation_euler.y = angle # Rotate blade around Y
        blade.rotation_euler.z = math.radians(90) # Orient blade flat
        assign_material(blade, mat_propeller)
        all_objects.append(blade)
    prop_obj = prop_hub # Use hub as main prop reference for now

if prop_obj:
    prop_diameter = 4.06
    current_prop_dimensions = prop_obj.dimensions
    # Assuming prop is oriented along Y, so length is Y dimension
    current_prop_diameter = current_prop_dimensions.x if current_prop_dimensions.x > current_prop_dimensions.z else current_prop_dimensions.z
    scale_factor_prop = prop_diameter / current_prop_diameter
    prop_obj.scale *= scale_factor_prop
    prop_obj.location.y = nose_y_tip + 0.2 # Position slightly forward of nose tip
    assign_material(prop_obj, mat_propeller)
    # If there are separate blades, they should also be scaled and moved, but that's complex without knowing their names.
    # For now, we assume the initial join included prop blades, and they are transformed with prop_obj.

if not spinner_obj: # Create a spinner if none found
    spinner_radius_base = 0.68 * 0.8 # 80% of cowl radius
    spinner_length = 0.45
    temp_spinner = create_cone("F4U_Spinner", radius1=spinner_radius_base, radius2=0.03, depth=spinner_length,
                                 location=(0, nose_y_tip + spinner_length/2, 0),
                                 rotation=(math.radians(90), 0, 0)) # Cone points along Y
    assign_material(temp_spinner, mat_cowling)
    all_objects.append(temp_spinner)
else:
    spinner_obj.location.y = nose_y_tip + spinner_obj.dimensions.y/2
    assign_material(spinner_obj, mat_cowling)
    all_objects.append(spinner_obj) # Ensure spinner is in the list to be joined

# --- 7. Tail Surfaces (Trim Tabs) ---
trim_tab_length = 0.3
trim_tab_width = 0.05
trim_tab_height = 0.02
trim_parts = []

# Horizontal stabilizer trim tabs
# Approx horizontal stab Y-range: tail_y_tip + 0.8 to tail_y_tip + 1.8
# Approx horizontal stab X-span: +/- 1.8m
for side_x in [-1, 1]:
    tab_y = tail_y_tip + 1.2 # Mid-section of horizontal stab
    tab_x = side_x * 1.5 # Position along horizontal stab
    tab_z = min_vec.z + 0.1 # On top surface
    tab = create_cube(f"Horiz_Trim_Tab_{'L' if side_x == -1 else 'R'}", size=1,
                      location=(tab_x, tab_y, tab_z),
                      scale=(trim_tab_width, trim_tab_length, trim_tab_height))
    tab.rotation_euler.x = math.radians(-5) # Slight angle
    assign_material(tab, mat_fuselage)
    trim_parts.append(tab)

# Vertical stabilizer trim tab
vert_tab_y = tail_y_tip + 1.5 # Mid-section of vertical stab
vert_tab_z = max_vec.z * 0.4 # High on vert stab
vert_tab = create_cube("Vert_Trim_Tab", size=1,
                       location=(0, vert_tab_y, vert_tab_z),
                       scale=(trim_tab_width, trim_tab_length * 0.5, trim_tab_height))
vert_tab.rotation_euler.z = math.radians(-5) # Slight angle
assign_material(vert_tab, mat_fuselage)
trim_parts.append(vert_tab)

all_objects.extend(trim_parts)

# --- Join All Objects & Finalize ---
bpy.ops.object.select_all(action='DESELECT')
for o in all_objects:
    if o: o.select_set(True)

# Set active object to the main plane for joining
bpy.context.view_layer.objects.active = imported_plane

bpy.ops.object.join()
final = bpy.context.active_object
final.name = "F4U_Corsair_Sculpted"

# Smooth shading
bpy.ops.object.shade_smooth()

# Apply all transforms (location, rotation, scale) - CRITICAL before export
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# UV unwrap
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')

# --- Export GLB ---
bpy.ops.object.select_all(action='DESELECT')
final.select_set(True)
bpy.context.view_layer.objects.active = final
bpy.ops.export_scene.gltf(
    filepath=OUTPUT_PATH,
    export_format='GLB',
    use_selection=True,
    export_apply=True,     # Apply modifiers
    export_normals=True,
    export_materials='EXPORT',
    export_draco_mesh_compression_enable=False,
)
print(f"SCULPTOR_EXPORT_OK: {OUTPUT_PATH}")
print(f"VERTICES: {len(final.data.vertices)}")
print(f"FACES: {len(final.data.polygons)}")
print(f"MATERIALS: {len(final.data.materials)}")