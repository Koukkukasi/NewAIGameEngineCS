import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# --- Configuration ---
OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_bomber_v8.glb"
INPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_bomber_v8.glb"

# --- Clear Scene ---
# Clear existing objects, meshes, and materials to ensure a clean slate
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# --- Materials ---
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
            # Blender 5.0 removed blend_method/shadow_method, just setting Alpha is sufficient.
            try:
                mat.blend_method = 'BLEND'
            except AttributeError:
                pass
            try:
                mat.shadow_method = 'HASHED'
            except AttributeError:
                pass
    return mat

def assign_material(obj, mat):
    """Assign a material to an object, clearing existing ones."""
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

# Define materials based on WW2 aircraft palette
mat_body = make_mat("Fuselage", (0.30, 0.33, 0.38), 0.4, 0.55) # Blue-grey
mat_cowl = make_mat("Cowling", (0.12, 0.12, 0.15), 0.7, 0.35) # Dark gunmetal
mat_canopy = make_mat("Canopy", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5) # Glass blue
mat_prop = make_mat("Propeller", (0.08, 0.06, 0.04), 0.2, 0.70) # Dark wood
mat_prop_tip = make_mat("PropellerTip", (0.80, 0.70, 0.10), 0.1, 0.50) # Yellow tip
mat_gear = make_mat("LandingGear", (0.05, 0.05, 0.05), 0.3, 0.80) # Matt black
mat_ordnance = make_mat("Ordnance", (0.22, 0.25, 0.18), 0.2, 0.70) # Olive drab

# --- Helper functions for geometry creation ---

def create_lathe_body(profile_points, segments=24, name="Body"):
    """
    Creates a body of revolution around the Y axis from a list of (y, radius) points.
    Y-coordinates should be ordered from tail to nose.
    """
    verts = []
    faces = []
    rings = len(profile_points)
    
    for ri, (y_pos, r) in enumerate(profile_points):
        r = max(r, 0.001) # Ensure radius is not zero
        for si in range(segments):
            angle = 2 * math.pi * si / segments
            verts.append((math.cos(angle) * r, y_pos, math.sin(angle) * r))
    
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            a = ri * segments + si
            b = ri * segments + sn
            c = (ri + 1) * segments + sn
            d = (ri + 1) * segments + si
            faces.append((a, b, c, d))
    
    # End caps
    tail_center_idx = len(verts)
    verts.append((0, profile_points[0][0], 0))
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((tail_center_idx, sn, si))
    
    nose_center_idx = len(verts)
    verts.append((0, profile_points[-1][0], 0))
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((nose_center_idx, (rings-1)*segments + si, (rings-1)*segments + sn))
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def add_cone(x, y, z, radius1, radius2, height, segments=12, name="Cone"):
    """Adds a cone primitive to the scene."""
    bpy.ops.mesh.primitive_cone_add(
        radius1=radius1, radius2=radius2, depth=height,
        vertices=segments, location=(x, y, z))
    obj = bpy.context.active_object
    obj.name = name
    return obj

def add_propeller(x, y, z, radius, blades=3, hub_radius=0.12, name="Propeller"):
    """Creates a propeller with hub and multiple blades."""
    all_prop_parts = []

    # Hub
    bpy.ops.mesh.primitive_cylinder_add(
        radius=hub_radius, depth=0.2, vertices=16,
        location=(x, y, z))
    hub = bpy.context.active_object
    hub.name = f"{name}_Hub"
    all_prop_parts.append(hub)

    blade_length = radius - hub_radius
    blade_width_root = hub_radius * 1.5
    blade_width_tip = blade_length * 0.1
    blade_thickness = 0.05

    # Create a single blade using bmesh
    bm = bmesh.new()
    verts_profile = [
        (0, -blade_width_root/2, 0),
        (blade_length, -blade_width_tip/2, 0),
        (blade_length, blade_width_tip/2, 0),
        (0, blade_width_root/2, 0)
    ]
    v_bm = [bm.verts.new(Vector(v)) for v in verts_profile]
    bm.faces.new(v_bm)

    face = bm.faces[0]
    extrude_res = bmesh.ops.extrude_face_region(bm, geom=[face])
    new_faces = [f for f in extrude_res['geom'] if isinstance(f, bmesh.types.BMFace) and f != face]
    new_verts = [v for v in extrude_res['geom'] if isinstance(v, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=new_verts, vec=(0, 0, blade_thickness))

    for v in bm.verts:
        if v.co.x > blade_length * 0.5:
            twist_factor = (v.co.x - blade_length * 0.5) / (blade_length * 0.5)
            twist_angle = math.radians(10) * twist_factor
            rot_matrix = Matrix.Rotation(twist_angle, 4, 'X')
            v.co = rot_matrix @ v.co

    blade_mesh_data = bpy.data.meshes.new(f"{name}_Blade_BaseMesh")
    bm.to_mesh(blade_mesh_data)
    bm.free()

    for i in range(blades):
        blade_obj = bpy.data.objects.new(f"{name}_Blade_{i}", blade_mesh_data)
        bpy.context.collection.objects.link(blade_obj)
        blade_obj.location = (x, y, z)
        blade_obj.rotation_euler.y = math.radians(90) # Blade points outwards
        blade_obj.rotation_euler.x = 2 * math.pi * i / blades # Distribute blades
        all_prop_parts.append(blade_obj)
        
    bpy.ops.object.select_all(action='DESELECT')
    for part in all_prop_parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = hub
    bpy.ops.object.join()
    
    prop_final_obj = bpy.context.active_object
    prop_final_obj.name = name
    assign_material(prop_final_obj, mat_prop)
    
    return prop_final_obj

def create_wing_half(span_half, root_chord, tip_chord, thickness=0.12,
                     sweep_angle=0, dihedral=0, segments=8, name="HalfWing"):
    """Create one half of a wing, from root (X=0) to tip (X=span_half)."""
    bm = bmesh.new()
    n_profile_points = 16
    profile_coords = []
    for i in range(n_profile_points):
        angle = 2 * math.pi * i / n_profile_points
        px = 0.5 - 0.5 * math.cos(angle)
        pz = math.sin(angle) * 0.5
        profile_coords.append(Vector((px, 0, pz)))

    root_verts = []
    for p_co in profile_coords:
        v = bm.verts.new(Vector((0, p_co.x * root_chord - root_chord/2, p_co.z * root_chord * thickness)))
        root_verts.append(v)
    bmesh.ops.contextual_create(bm, geom=root_verts, create_faces=True)

    current_face = bm.faces[-1]
    
    for i in range(1, segments + 1):
        t = i / segments
        current_chord = root_chord + t * (tip_chord - root_chord)
        
        seg_x_offset = t * span_half
        seg_y_offset = t * span_half * math.tan(math.radians(sweep_angle))
        seg_z_offset = t * span_half * math.sin(math.radians(dihedral))
        
        ret = bmesh.ops.extrude_face_region(bm, geom=[current_face])
        new_face = [f for f in ret['geom'] if isinstance(f, bmesh.types.BMFace)][0]
        new_verts = [v for v in ret['geom'] if isinstance(v, bmesh.types.BMVert)]
        
        prev_chord = root_chord + ( (i-1) / segments ) * (tip_chord - root_chord)
        scale_factor_chord = current_chord / prev_chord if prev_chord > 0 else 1
        bmesh.ops.scale(bm, verts=new_verts, vec=(1, scale_factor_chord, scale_factor_chord), space=Matrix.Translation(new_face.calc_center_median()))
        
        prev_seg_x = ((i-1)/segments) * span_half
        prev_seg_y = ((i-1)/segments) * span_half * math.tan(math.radians(sweep_angle))
        prev_seg_z = ((i-1)/segments) * span_half * math.sin(math.radians(dihedral))
        translate_vec = Vector((seg_x_offset - prev_seg_x, seg_y_offset - prev_seg_y, seg_z_offset - prev_seg_z))
        bmesh.ops.translate(bm, verts=new_verts, vec=translate_vec)
        
        current_face = new_face

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR') # Cursor at (0,0,0) by default
    obj.select_set(False)
    
    return obj

def add_wing(x, y, z, full_span, root_chord, tip_chord, thickness, sweep, dihedral, side='right', name_prefix="Wing"):
    """Adds a full wing (either left or right half) to the scene."""
    span_half = full_span / 2
    wing_obj = create_wing_half(span_half, root_chord, tip_chord, thickness, sweep, dihedral, name=f"{name_prefix}_{side}")
    
    if side == 'left':
        wing_obj.location.x = x - span_half
        wing_obj.scale.x = -1 # Mirror for left side
    else: # right
        wing_obj.location.x = x + span_half
    
    wing_obj.location.y = y
    wing_obj.location.z = z
    
    return wing_obj

def add_canopy(x, y, z, length, width, height, style='bubble', name="Canopy"):
    """Creates a canopy object (bubble or greenhouse style)."""
    bm = bmesh.new()

    if style == 'bubble':
        bmesh.ops.create_uvsphere(bm, segments=16, ring_count=8, diameter=1.0)
        bmesh.ops.scale(bm, verts=bm.verts, vec=(width / 2, length / 2, height / 2))
        bmesh.ops.translate(bm, verts=bm.verts, vec=(x, y, z))
        
        verts_to_delete = [v for v in bm.verts if v.co.z < z - height * 0.2]
        bmesh.ops.delete(bm, geom=verts_to_delete, context='VERTS')
        
    elif style == 'greenhouse':
        verts = [
            (x - width/2, y - length/2, z),
            (x + width/2, y - length/2, z),
            (x + width/2, y + length/2, z),
            (x - width/2, y + length/2, z),
            (x - width/2, y - length/2, z + height),
            (x + width/2, y - length/2, z + height),
            (x + width/2, y + length/2, z + height),
            (x - width/2, y + length/2, z + height)
        ]
        faces = [
            (0, 1, 2, 3), # Bottom
            (4, 7, 6, 5), # Top
            (0, 4, 5, 1), # Front
            (1, 5, 6, 2), # Right
            (2, 6, 7, 3), # Back
            (3, 7, 4, 0)  # Left
        ]
        
        temp_mesh = bpy.data.meshes.new("TempBox")
        temp_mesh.from_pydata(verts, [], faces)
        temp_obj = bpy.data.objects.new("TempObj", temp_mesh)
        bpy.context.collection.objects.link(temp_obj)
        
        bm.from_mesh(temp_obj.data)
        bpy.data.objects.remove(temp_obj, do_unlink=True)

        top_face = [f for f in bm.faces if f.normal.z > 0.9][0]
        ret = bmesh.ops.inset_region(bm, faces=[top_face], thickness=0.03)
        inner_face = [f for f in ret['faces'] if f != top_face][0]
        
        ret = bmesh.ops.extrude_face_region(bm, geom=[inner_face])
        new_verts = [v for v in ret['geom'] if isinstance(v, bmesh.types.BMVert)]
        bmesh.ops.translate(bm, verts=new_verts, vec=(0,0,0.05))
        
        for v in bm.verts:
            if v.co.z > z + height * 0.9:
                v.co.x *= 0.8
                v.co.z += 0.05 * math.sin((v.co.y - (y - length/2)) / length * math.pi)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def add_fuselage_part(x, y, z, length, radius, nose_taper=1.0, tail_taper=1.0, segments=12, rings=8, name="FuselagePart"):
    """Creates a basic fuselage-like shape (cylinder with tapered ends) using lathe body."""
    profile = []
    for i in range(rings):
        t = i / (rings - 1)
        current_y = y - length/2 + t * length
        current_r = radius
        if t < 0.5: # Nose taper
            current_r *= (t * 2 * (1 - nose_taper) + nose_taper)
        else: # Tail taper
            current_r *= ((1 - t) * 2 * (1 - tail_taper) + tail_taper)
        profile.append((current_y, current_r))
    
    obj = create_lathe_body(profile, segments, name)
    obj.location = (x, 0, z) # create_lathe_body handles Y pos internally
    return obj

def add_tail_surface(x, y, z, span, chord, thickness, vertical=False, name="TailSurface"):
    """Creates a simple rectangular tail surface."""
    bm = bmesh.new()

    verts = [
        (-span/2, -chord/2, 0),
        (span/2, -chord/2, 0),
        (span/2, chord/2, 0),
        (-span/2, chord/2, 0)
    ]
    faces = [(0, 1, 2, 3)]
    
    mesh = bpy.data.meshes.new("TempPlane")
    mesh.from_pydata(verts, [], faces)
    temp_obj = bpy.data.objects.new("TempObj", mesh)
    bpy.context.collection.objects.link(temp_obj)
    
    bm.from_mesh(temp_obj.data)
    bpy.data.objects.remove(temp_obj, do_unlink=True)

    face = bm.faces[0]
    bmesh.ops.extrude_face_region(bm, geom=[face])
    new_verts = [v for v in bm.verts if v.co.z != 0]
    bmesh.ops.translate(bm, verts=new_verts, vec=(0,0,thickness))

    mesh_final = bpy.data.meshes.new(name)
    bm.to_mesh(mesh_final)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh_final)
    bpy.context.collection.objects.link(obj)
    
    obj.location = (x, y, z)
    if vertical:
        obj.rotation_euler.x = math.radians(90)
        obj.location.z += span/2 # Lift by half its vertical dimension (original span)
    
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def add_cyl(x, y, z, radius, height, segments=6, name="Cylinder"):
    """Adds a cylinder primitive to the scene."""
    bpy.ops.mesh.primitive_cylinder_add(
        radius=radius, depth=height, vertices=segments,
        location=(x, y, z))
    obj = bpy.context.active_object
    obj.name = name
    return obj

# --- Main Script ---

# 1. Import the existing model
bpy.ops.import_scene.gltf(filepath=INPUT_PATH)

# Find the imported object(s)
imported_objects = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
main_obj = None

# Try to find the main object, assuming it's the largest or named similarly
for obj in imported_objects:
    if "bomber" in obj.name.lower() or "aircraft" in obj.name.lower():
        main_obj = obj
        break
if not main_obj and imported_objects: # Fallback to first mesh object if no specific name found
    main_obj = imported_objects[0]

if not main_obj:
    print("Error: No mesh object found after import!")
    # Critical failure: cannot proceed without an imported object to modify.
    # The prompt expects an existing model to be imported.
    exit()

print(f"Imported object identified for modification: {main_obj.name}")

# Separate the imported object into loose parts to identify and remove old components.
# This assumes the previous iteration's model was a joined object of distinct parts.
bpy.context.view_layer.objects.active = main_obj
main_obj.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.separate(type='LOOSE')
bpy.ops.object.mode_set(mode='OBJECT')

all_current_objects = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']

# Identify the fuselage (usually the longest part) and collect other parts for deletion
fuselage_obj = None
other_parts_to_delete = []
max_length_y = -1

for obj in all_current_objects:
    if "bomber" in obj.name.lower() or "aircraft" in obj.name.lower() or obj.name.startswith("Cylinder"): # Include old cylinders
        if obj.dimensions.y > max_length_y:
            if fuselage_obj: other_parts_to_delete.append(fuselage_obj) # Add previous longest to delete list
            fuselage_obj = obj
            max_length_y = obj.dimensions.y
        else:
            other_parts_to_delete.append(obj)
    else: # Any other newly separated objects that aren't the main fuselage
        other_parts_to_delete.append(obj)

# Ensure fuselage_obj is set, even if it's the only object (no separation occurred)
if not fuselage_obj and all_current_objects:
    fuselage_obj = all_current_objects[0]
    other_parts_to_delete = [obj for obj in all_current_objects if obj != fuselage_obj]

print(f"Main fuselage identified: {fuselage_obj.name}")
print(f"Deleting previous components: {[o.name for o in other_parts_to_delete]}")

# Delete old components
bpy.ops.object.select_all(action='DESELECT')
for obj_to_delete in other_parts_to_delete:
    obj_to_delete.select_set(True)
if other_parts_to_delete:
    bpy.ops.object.delete()

# --- Fuselage Reshaping ---
# Modify the remaining fuselage_obj to match SBD Dauntless profile
bpy.context.view_layer.objects.active = fuselage_obj
fuselage_obj.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(fuselage_obj.data)

# Get current length and position of the fuselage
min_y = min(v.co.y for v in bm.verts)
max_y = max(v.co.y for v in bm.verts)
current_length = max_y - min_y

# Blueprint Dimensions
L = 10.09  # Target Length
W = 12.65  # Target Wingspan
H = 4.14   # Target Height
cowl_R = 0.55
max_R = 0.62
prop_D = 3.12

# Scale fuselage to target length if significantly different
if abs(current_length - L) > 0.1: # Allow small discrepancies
    scale_y_factor = L / current_length
    bmesh.ops.scale(bm, verts=bm.verts, vec=(1, scale_y_factor, 1), space=Matrix.Translation((0, min_y + current_length/2, 0)))
    print(f"Scaled fuselage Y by {scale_y_factor}")
    min_y = min(v.co.y for v in bm.verts) # Recalculate after scaling
    max_y = max(v.co.y for v in bm.verts)

# Define SBD fuselage profile (Y-coordinate from tail to nose, and target radius)
# These Y-coordinates are relative to the full target length (0 at tail, L at nose)
# Then mapped to the actual min_y, max_y of the existing mesh.
sbd_profile_relative = [
    (0.0, 0.05),                                # Tail tip
    (0.1 * L, 0.3),                             # Start of tail taper
    (0.3 * L, 0.5),                             # Mid-fuselage before wings
    (0.5 * L, max_R),                           # Max radius at wing root/center
    (0.7 * L, max_R),                           # Main cockpit area
    (0.8 * L, cowl_R),                          # Start of engine cowl taper
    (0.9 * L, cowl_R),                          # Engine cowl constant radius
    (1.0 * L, cowl_R * 0.7)                     # Nose tip / spinner base
]

def get_target_radius_for_y(y_coord, profile_points_rel, mesh_min_y, mesh_max_y, target_total_len):
    """Interpolates target radius for a given Y-coordinate on the existing mesh."""
    # Normalize y_coord to 0-1 range based on existing mesh's Y extent
    normalized_y_mesh = (y_coord - mesh_min_y) / (mesh_max_y - mesh_min_y)
    
    # Map this normalized Y to the target profile's relative Y range (0 to target_total_len)
    target_y_profile = normalized_y_mesh * target_total_len

    # Find the two closest profile points in the relative profile
    if target_y_profile <= profile_points_rel[0][0]: return profile_points_rel[0][1]
    if target_y_profile >= profile_points_rel[-1][0]: return profile_points_rel[-1][1]

    for i in range(len(profile_points_rel) - 1):
        y1, r1 = profile_points_rel[i]
        y2, r2 = profile_points_rel[i+1]
        if y1 <= target_y_profile <= y2:
            factor = (target_y_profile - y1) / (y2 - y1)
            return r1 + factor * (r2 - r1)
    return profile_points_rel[-1][1]

# Reshape the fuselage by adjusting X and Z coordinates based on target profile
for v in bm.verts:
    current_r_xz = math.sqrt(v.co.x**2 + v.co.z**2)
    if current_r_xz < 0.001: continue # Avoid division by zero for central verts
    
    target_r = get_target_radius_for_y(v.co.y, sbd_profile_relative, min_y, max_y, L)
    
    scale_factor = target_r / current_r_xz
    v.co.x *= scale_factor
    v.co.z *= scale_factor

bmesh.update_edit_mesh(fuselage_obj.data)
bpy.ops.object.mode_set(mode='OBJECT')

all_objects_to_join = [fuselage_obj] # Start with the modified fuselage

# --- Add new components based on SBD Dauntless blueprint ---

# Propeller + Spinner (positioned at the nose of the fuselage)
prop_y_pos = max_y # Front-most point of the fuselage

# Spinner
spinner = add_cone(0, prop_y_pos + 0.08, 0, cowl_R * 0.35, 0.03, 0.3, 12, name="Spinner")
all_objects_to_join.append(spinner)
assign_material(spinner, mat_cowl)

# Propeller blades (3 blades, 3.12m diameter)
propeller = add_propeller(0, prop_y_pos + 0.30, 0, radius=prop_D / 2, blades=3, hub_radius=cowl_R * 0.12, name="Propeller")
all_objects_to_join.append(propeller)
assign_material(propeller, mat_prop) # Propeller tips could be separate if needed

# HUGE straight wings (wingspan EXCEEDS fuselage length: 12.65m)
wing_attach_y = (min_y + max_y) / 2 # Attach roughly at mid-fuselage
wing_attach_z = -0.12 # Slightly below fuselage centerline for mid-wing configuration
wing_root_chord = 2.8
wing_tip_chord = 1.4
wing_thickness_ratio = 0.14
wing_dihedral = 4.0 # 4 degrees positive dihedral

# Right wing
right_wing = add_wing(0, wing_attach_y, wing_attach_z,
                      full_span=W, root_chord=wing_root_chord, tip_chord=wing_tip_chord,
                      thickness=wing_thickness_ratio, sweep=0.0, dihedral=wing_dihedral,
                      side='right', name_prefix="MainWing")
all_objects_to_join.append(right_wing)
assign_material(right_wing, mat_body)

# Left wing
left_wing = add_wing(0, wing_attach_y, wing_attach_z,
                     full_span=W, root_chord=wing_root_chord, tip_chord=wing_tip_chord,
                     thickness=wing_thickness_ratio, sweep=0.0, dihedral=wing_dihedral,
                     side='left', name_prefix="MainWing")
all_objects_to_join.append(left_wing)
assign_material(left_wing, mat_body)

# Long tandem greenhouse canopy (pilot + rear gunner)
# SBD cockpit starts roughly mid-fuselage and extends forward/back
cockpit_center_y = min_y + 0.6 * L # Roughly 60% along the fuselage from the tail

# Pilot canopy (front section)
pilot_canopy = add_canopy(0, cockpit_center_y + 0.5, max_R * 0.72, length=1.2, width=0.55, height=0.38, style='bubble', name="PilotCanopy")
all_objects_to_join.append(pilot_canopy)
assign_material(pilot_canopy, mat_canopy)

# Rear gunner canopy (rear section, greenhouse style)
gunner_canopy = add_canopy(0, cockpit_center_y - 0.8, max_R * 0.65, length=2.0, width=0.50, height=0.32, style='greenhouse', name="GunnerCanopy")
all_objects_to_join.append(gunner_canopy)
assign_material(gunner_canopy, mat_canopy)

# Centerline bomb slung under fuselage
bomb_y_pos = wing_attach_y # Under the wing area
bomb_z_pos = wing_attach_z - 0.4 # Below the wing
center_bomb = add_fuselage_part(0, bomb_y_pos, bomb_z_pos, length=1.2, radius=0.14,
                                 nose_taper=0.7, tail_taper=0.5, segments=12, rings=8, name="CenterBomb")
all_objects_to_join.append(center_bomb)
assign_material(center_bomb, mat_ordnance)

# Tail surfaces
tail_y_position = min_y + 0.15 * L # Near the tail end of the fuselage (15% from tail tip)

# Vertical stabilizer (rudder)
rudder_span = 1.8 # Vertical height
rudder_chord = 1.0 # Length along Y
rudder = add_tail_surface(0, tail_y_position, 0.05, span=rudder_span, chord=rudder_chord,
                          thickness=0.03, vertical=True, name="Rudder")
rudder.location.z += (H - rudder_span)/2 + 0.1 # Adjust height to be roughly correct for SBD
all_objects_to_join.append(rudder)
assign_material(rudder, mat_body)

# Horizontal stabilizers (elevators)
elev_full_span = 3.8 # Total span of both horizontal stabilizers
elev_chord = 1.2
for s in [1, -1]: # Right and Left
    elevator_half = add_tail_surface(s * elev_full_span/4, tail_y_position - 0.03, 0.02,
                                     span=elev_full_span/2, chord=elev_chord,
                                     thickness=0.03, vertical=False, name=f"Elevator_{'R' if s==1 else 'L'}")
    all_objects_to_join.append(elevator_half)
    assign_material(elevator_half, mat_body)

# PROMINENT fixed landing gear with teardrop wheel fairings
gear_x_offset = W/4 # Roughly halfway along the half-span
gear_y_offset = wing_attach_y + 0.6 # Slightly forward of wing attachment
gear_z_offset = wing_attach_z - 0.35 # Attachment point below wing

for s in [-1, 1]: # Left and Right gear
    # Main strut
    strut_height = 0.55
    strut = add_cyl(s * gear_x_offset, gear_y_offset, gear_z_offset, 0.05, strut_height, 6, name=f"GearStrut_{'L' if s==-1 else 'R'}")
    strut.rotation_euler.x = math.radians(15) # Slight forward angle
    strut.location.z -= strut_height / 2 # Adjust origin to top of cylinder
    all_objects_to_join.append(strut)
    assign_material(strut, mat_gear)

    # Wheel fairing (teardrop shape)
    fairing_length = 0.65
    fairing_radius = 0.14
    fairing_z_offset = gear_z_offset - strut_height - fairing_radius # Position below strut
    fairing = add_fuselage_part(s * gear_x_offset, gear_y_offset, fairing_z_offset,
                           length=fairing_length, radius=fairing_radius, nose_taper=0.4, tail_taper=0.7,
                           segments=8, rings=6, name=f"WheelFairing_{'L' if s==-1 else 'R'}")
    fairing.rotation_euler.x = math.radians(90) # Orient vertically
    all_objects_to_join.append(fairing)
    assign_material(fairing, mat_gear)

    # Wheel
    wheel_radius = 0.25
    wheel_thickness = 0.15
    wheel_z_offset = fairing_z_offset # Align with fairing
    wheel = add_cyl(s * gear_x_offset, gear_y_offset, wheel_z_offset,
                    wheel_radius, wheel_thickness, 16, name=f"Wheel_{'L' if s==-1 else 'R'}")
    wheel.rotation_euler.x = math.radians(90) # Lay flat
    all_objects_to_join.append(wheel)
    assign_material(wheel, mat_gear)

# --- Join & Finalize ---
bpy.ops.object.select_all(action='DESELECT')
for o in all_objects_to_join:
    if o: o.select_set(True)

bpy.context.view_layer.objects.active = fuselage_obj # Set active to the main fuselage for joining
bpy.ops.object.join()
final_obj = bpy.context.active_object
final_obj.name = "SBD_Dauntless"

# Smooth shading
bpy.ops.object.shade_smooth()

# UV unwrap
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')

# Apply transforms (location, rotation, scale)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# --- Export GLB ---
bpy.ops.object.select_all(action='DESELECT')
final_obj.select_set(True)
bpy.context.view_layer.objects.active = final_obj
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
print(f"VERTICES: {len(final_obj.data.vertices)}")
print(f"FACES: {len(final_obj.data.polygons)}")
print(f"MATERIALS: {len(final_obj.data.materials)}")