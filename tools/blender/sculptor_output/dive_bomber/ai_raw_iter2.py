import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# Define the output path for the GLB model
OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_bomber_v8.glb"
INPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_bomber_v8.glb"

# --- Clear Scene ---
# Select all objects and delete them
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False, confirm=False)

# Clean up any orphaned data
for block in bpy.data.meshes:
    if block.users == 0: bpy.data.meshes.remove(block)
for block in bpy.data.materials:
    if block.users == 0: bpy.data.materials.remove(block)
for block in bpy.data.collections:
    if block.users == 0: bpy.data.collections.remove(block)

# --- Import Existing Model ---
print(f"Importing existing model from: {INPUT_PATH}")
bpy.ops.import_scene.gltf(filepath=INPUT_PATH)

# Find the imported object. It's usually the only one left after clearing.
main_obj = None
for obj in bpy.context.scene.objects:
    if obj.type == 'MESH':
        main_obj = obj
        break

if not main_obj:
    print("Error: No mesh object found after import. Creating a fallback cube.")
    bpy.ops.mesh.primitive_cube_add(size=2)
    main_obj = bpy.context.active_object
    main_obj.name = "Fallback_Cube"

print(f"Imported object name: {main_obj.name}")

# Ensure the imported object is selected and active
bpy.ops.object.select_all(action='DESELECT')
main_obj.select_set(True)
bpy.context.view_layer.objects.active = main_obj

# Apply any existing transforms to avoid issues
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# --- Materials ---
# NOTE: Blender 5.0 removed mat.blend_method and mat.shadow_method.
# Transparency is handled by setting alpha on the Principled BSDF node.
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

mat_fuselage = make_mat("Fuselage_BlueGrey", (0.30, 0.33, 0.38), 0.4, 0.55)
mat_cowling = make_mat("Cowling_DarkGunmetal", (0.12, 0.12, 0.15), 0.7, 0.35)
mat_canopy = make_mat("Canopy_GlassBlue", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5)
mat_prop = make_mat("Propeller_DarkWood", (0.08, 0.06, 0.04), 0.2, 0.70)
mat_prop_tip = make_mat("PropellerTip_Yellow", (0.80, 0.70, 0.10), 0.1, 0.50)
mat_gear = make_mat("LandingGear_Black", (0.05, 0.05, 0.05), 0.3, 0.80)
mat_ordnance = make_mat("Ordnance_OliveDrab", (0.22, 0.25, 0.18), 0.2, 0.70)

# --- Helper Functions for Geometry Creation ---

def create_lathe_body(profile_points, segments=24, name="Body"):
    """
    profile_points: list of (y, radius) tuples from tail to nose.
    Creates a body of revolution around the Y axis.
    """
    verts = []
    faces = []
    rings = len(profile_points)
    
    # Generate vertices for each ring
    for y_pos, r in profile_points:
        r = max(r, 0.001) # Avoid zero radius
        for si in range(segments):
            angle = 2 * math.pi * si / segments
            verts.append((math.cos(angle) * r, y_pos, math.sin(angle) * r))
            
    # Generate faces connecting rings
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            a = ri * segments + si
            b = ri * segments + sn
            c = (ri + 1) * segments + sn
            d = (ri + 1) * segments + si
            faces.append((a, b, c, d))
            
    # End caps (triangulated)
    # Tail cap (first profile point)
    if profile_points[0][1] > 0: # Only cap if radius > 0
        tail_c = len(verts); verts.append((0, profile_points[0][0], 0))
        for si in range(segments):
            sn = (si + 1) % segments
            faces.append((tail_c, si, sn)) # Correct winding for cap
            
    # Nose cap (last profile point)
    if profile_points[-1][1] > 0: # Only cap if radius > 0
        nose_c = len(verts); verts.append((0, profile_points[-1][0], 0))
        for si in range(segments):
            sn = (si + 1) % segments
            faces.append((nose_c, (rings-1)*segments + sn, (rings-1)*segments + si)) # Correct winding
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def create_wing(root_chord, tip_chord, span, thickness=0.12,
                sweep_angle=0, dihedral=0, segments=8, name="Wing"):
    """Create a wing with NACA-style airfoil cross-section."""
    bm = bmesh.new()
    
    n_profile = 12  # points around the airfoil
    
    # Create the root profile (along Y for chord, Z for thickness)
    bm_verts = []
    for j in range(n_profile):
        angle = 2 * math.pi * j / n_profile
        x_norm = (0.5 - 0.5 * math.cos(angle)) # Normalized x from 0 to 1 for airfoil
        thickness_dist = 5 * thickness * (0.2980 * math.sqrt(x_norm) - 0.1260 * x_norm - 0.3516 * x_norm**2 + 0.2843 * x_norm**3 - 0.1015 * x_norm**4)
        
        py = x_norm - 0.5 # Chord along Y, centered from -0.5 to 0.5
        pz = thickness_dist # Thickness along Z
        
        if j < n_profile / 2: # Upper surface
            bm_verts.append(bm.verts.new((0, py * root_chord, pz * root_chord)))
        else: # Lower surface
            bm_verts.append(bm.verts.new((0, py * root_chord, -pz * root_chord)))
            
    # Create the first edge loop from the profile verts
    edges = []
    for i in range(len(bm_verts)):
        edges.append(bm.edges.new((bm_verts[i], bm_verts[(i+1)%len(bm_verts)])))
    
    # Extrude the edge loop along X (span)
    # The 'geom' from extrude_edge_only contains the new verts/edges,
    # but also the original edges. We need to work with the *new* geometry.
    
    # Start with the initial profile edges
    current_edges = edges
    
    for i in range(segments):
        t = (i + 1) / segments
        current_chord = root_chord + t * (tip_chord - root_chord)
        
        # Calculate position and scale for the next cross-section
        x_pos = span * t
        y_sweep_offset = span * t * math.tan(math.radians(sweep_angle))
        z_dihedral_offset = span * t * math.sin(math.radians(dihedral))
        
        # Extrude the current edge loop to create the next segment
        extrusion_result = bmesh.ops.extrude_edge_only(bm, edges=current_edges)
        new_verts = [v for v in extrusion_result['geom'] if isinstance(v, bmesh.types.BMVert)]
        current_edges = [e for e in extrusion_result['geom'] if isinstance(e, bmesh.types.BMEdge)] # Update for next iteration
        
        # Calculate scaling origin (center of the previous segment's extrusion)
        # For simplicity, scale relative to local origin, then translate.
        scale_factor_y = current_chord / root_chord
        
        # Scale and translate the new vertices
        bmesh.ops.scale(bm, verts=new_verts, vec=(1.0, scale_factor_y, scale_factor_y))
        bmesh.ops.translate(bm, verts=new_verts, vec=(x_pos, y_sweep_offset, z_dihedral_offset))
        
    # Convert to Blender mesh
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def create_propeller_blades(x, y, z, radius=1.56, blades=3, hub_radius=0.12, name="Propeller"):
    all_blade_objs = []
    blade_length = radius - hub_radius
    
    for i in range(blades):
        bm_blade = bmesh.new()
        
        # Blade root profile relative to (0,0,0) - will be transformed later
        blade_width_root = 0.2
        blade_thickness_root = 0.05
        
        verts_profile = [
            bm_blade.verts.new((0, 0, blade_thickness_root / 2)),
            bm_blade.verts.new((0, 0, -blade_thickness_root / 2)),
            bm_blade.verts.new((0, blade_width_root, -blade_thickness_root / 4)),
            bm_blade.verts.new((0, blade_width_root, blade_thickness_root / 4))
        ]
        face_root = bm_blade.faces.new((verts_profile[0], verts_profile[1], verts_profile[2], verts_profile[3]))
        
        current_face = face_root
        extrude_segments = 5
        
        for k in range(extrude_segments):
            res = bmesh.ops.extrude_face_region(bm_blade, geom=[current_face])
            new_face = [f for f in res['geom'] if isinstance(f, bmesh.types.BMFace)][0]
            new_verts = [v for v in res['geom'] if isinstance(v, bmesh.types.BMVert)]
            
            t = (k + 1) / extrude_segments
            
            # Translate along blade axis (local Y)
            bmesh.ops.translate(bm_blade, verts=new_verts, vec=(0, blade_length / extrude_segments, 0))
            
            # Scale for taper (thinner towards tip)
            scale_factor = 1.0 - t * 0.7 # Taper to 30% of original width
            center_y = new_face.calc_center_median().y
            bmesh.ops.scale(bm_blade, verts=new_verts, vec=(scale_factor, 1.0, scale_factor), 
                            space=Matrix.Translation((0, center_y, 0)))
            
            # Twist
            twist_angle = math.radians(t * 45) # 45 degrees twist total
            bmesh.ops.rotate(bm_blade, verts=new_verts, cent=Vector((0, center_y, 0)), matrix=Matrix.Rotation(twist_angle, 4, 'Y'))
            
            current_face = new_face
            
        mesh_blade = bpy.data.meshes.new(f"{name}_Blade_{i}_Mesh")
        bm_blade.to_mesh(mesh_blade)
        bm_blade.free()
        
        obj_blade = bpy.data.objects.new(f"{name}_Blade_{i}", mesh_blade)
        bpy.context.collection.objects.link(obj_blade)
        
        # Position and rotate each blade
        obj_blade.location = (x, y, z)
        obj_blade.location.y += hub_radius # Offset blade along Y so it starts from the hub
        
        # Rotate around Z for placement
        obj_blade.rotation_euler.z = math.radians(i * (360 / blades)) 
        obj_blade.rotation_euler.x = math.radians(10) # Slight forward pitch
        
        assign_material(obj_blade, mat_prop)
        
        # Add yellow tip as a separate geometry, then join
        tip_offset_y_local = hub_radius + blade_length * 0.95
        tip_width = blade_width_root * 0.3
        tip_height = blade_thickness_root * 0.5
        tip_length_segment = blade_length * 0.08
        
        bm_tip = bmesh.new()
        bmesh.ops.create_cube(bm_tip, size=1.0)
        bmesh.ops.scale(bm_tip, verts=bm_tip.verts, vec=(tip_width, tip_length_segment, tip_height))
        
        mesh_tip = bpy.data.meshes.new(f"BladeTip_{i}_Mesh")
        bm_tip.to_mesh(mesh_tip)
        bm_tip.free()
        
        tip_obj = bpy.data.objects.new(f"BladeTip_{i}", mesh_tip)
        bpy.context.collection.objects.link(tip_obj)
        
        # Position tip relative to the blade's end and apply blade's transforms
        tip_obj.location = (x, y + tip_offset_y_local, z)
        tip_obj.rotation_euler.z = obj_blade.rotation_euler.z
        tip_obj.rotation_euler.x = obj_blade.rotation_euler.x
        
        assign_material(tip_obj, mat_prop_tip)
        
        # Join tip to blade
        bpy.ops.object.select_all(action='DESELECT')
        obj_blade.select_set(True)
        tip_obj.select_set(True)
        bpy.context.view_layer.objects.active = obj_blade
        bpy.ops.object.join()
        
        all_blade_objs.append(obj_blade)
        
    # Join all blades into a single propeller object
    bpy.ops.object.select_all(action='DESELECT')
    for obj in all_blade_objs:
        obj.select_set(True)
    
    if all_blade_objs:
        bpy.context.view_layer.objects.active = all_blade_objs[0]
        bpy.ops.object.join()
        final_propeller_obj = bpy.context.active_object
        final_propeller_obj.name = name
        for p in final_propeller_obj.data.polygons: p.use_smooth = True
        return final_propeller_obj
    return None

def create_cone(x, y, z, r1, r2, h, segments, name="Cone"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, diameter1=r1*2, diameter2=r2*2, depth=h, segments=segments)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = (x, y, z)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def create_cylinder(x, y, z, radius, height, segments, name="Cylinder"):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, diameter1=radius*2, diameter2=radius*2, depth=height, segments=segments)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = (x, y, z)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def create_box(x, y, z, dx, dy, dz, name="Box"):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, verts=bm.verts, vec=(dx, dy, dz))
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = (x, y, z)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def assign_material(obj, mat):
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)


# --- Sculpting the Imported Model ---
# 1. Global Scale Adjustment
# SBD Length: 10.09m (Y-axis is length)
bbox_dims = main_obj.dimensions
current_length = bbox_dims.y 
if current_length == 0:
    current_length = 6.0 # Fallback if dimensions are zero or weird
    print("Warning: Bounding box length is zero, assuming 6m for initial scaling.")

target_length = 10.09
scale_factor = target_length / current_length
main_obj.scale = (scale_factor, scale_factor, scale_factor)
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
print(f"Scaled main object from {current_length:.2f}m to {target_length:.2f}m with factor {scale_factor:.2f}")

# Store all new objects to be joined later
newly_created_objects = []

# --- 1. Fuselage Reshaping (replacing the generic imported one) ---
# Y-axis = nose (+Y) to tail (-Y)
L = 10.09
hy = L / 2 # Half length
cowl_R = 0.55
max_R = 0.62

# Profile from tail (-hy) to nose (+hy)
fuselage_profile = [
    (-hy, 0.05),                  # Tail tip
    (-hy + 0.5, max_R * 0.4),     # Tail taper start
    (-hy + 1.5, max_R * 0.6),     # Mid-tail
    (-2.0, max_R * 0.8),          # Rear fuselage
    (-0.5, max_R),                # Max radius around cockpit area
    (1.0, max_R * 0.95),          # Forward fuselage
    (hy - 1.5, cowl_R * 1.1),     # Before cowling taper
    (hy - 0.5, cowl_R),           # Cowling start
    (hy - 0.1, cowl_R * 0.9),     # Cowling end (slightly tapered)
    (hy, cowl_R * 0.7)            # Small opening for prop shaft
]
fuselage_obj = create_lathe_body(fuselage_profile, segments=32, name="SBD_Fuselage")
newly_created_objects.append(fuselage_obj)
assign_material(fuselage_obj, mat_fuselage)

# --- 2. Engine Cowling and Propeller ---
prop_y_pos = hy + 0.15 # Slightly forward of the fuselage end
prop_radius = 3.12 / 2 # 1.56m

spinner_obj = create_cone(0, prop_y_pos, 0, cowl_R * 0.6, 0.03, 0.25, 16, name="SBD_Spinner")
newly_created_objects.append(spinner_obj)
assign_material(spinner_obj, mat_cowling)

propeller_obj = create_propeller_blades(0, prop_y_pos + 0.1, 0, radius=prop_radius, blades=3, hub_radius=cowl_R * 0.35, name="SBD_Propeller")
if propeller_obj:
    newly_created_objects.append(propeller_obj)


# --- 3. HUGE straight wings ---
wing_y_pos = 0.0 # Wings are typically centered on fuselage Y axis for SBD
wing_z_pos = -0.12 # Slightly below fuselage centerline for mid-wing position

half_span = 12.65 / 2
root_chord = 2.8
tip_chord = 1.4
wing_thickness_ratio = 0.12 # 12% thickness

# Right wing
wing_right = create_wing(root_chord=root_chord, tip_chord=tip_chord, span=half_span,
                         thickness=wing_thickness_ratio, sweep_angle=0, dihedral=4.0,
                         segments=10, name="SBD_Wing_Right")
wing_right.location = (max_R * 0.8, wing_y_pos, wing_z_pos) # Attach to side of fuselage
newly_created_objects.append(wing_right)
assign_material(wing_right, mat_fuselage)

# Left wing (mirror the right wing)
wing_left = create_wing(root_chord=root_chord, tip_chord=tip_chord, span=half_span,
                        thickness=wing_thickness_ratio, sweep_angle=0, dihedral=4.0,
                        segments=10, name="SBD_Wing_Left")
wing_left.location = (-max_R * 0.8, wing_y_pos, wing_z_pos) # Attach to side of fuselage
wing_left.scale.x = -1 # Mirror
bpy.context.view_layer.objects.active = wing_left
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True) # Apply scale
newly_created_objects.append(wing_left)
assign_material(wing_left, mat_fuselage)


# --- 4. Long tandem greenhouse canopy (pilot + rear gunner) ---
canopy_length = 2.5
canopy_width = 0.6
canopy_height = 0.4
canopy_y_offset = -0.5 # Start slightly behind fuselage center
canopy_z_offset = max_R * 0.7 # On top of fuselage

bm_canopy_profile = bmesh.new()
# Create a cross-section
profile_verts = [
    bm_canopy_profile.verts.new((-canopy_width/2, 0, 0)),
    bm_canopy_profile.verts.new((-canopy_width/2 * 0.8, 0, canopy_height * 0.5)),
    bm_canopy_profile.verts.new((-canopy_width/2 * 0.3, 0, canopy_height)),
    bm_canopy_profile.verts.new((canopy_width/2 * 0.3, 0, canopy_height)),
    bm_canopy_profile.verts.new((canopy_width/2 * 0.8, 0, canopy_height * 0.5)),
    bm_canopy_profile.verts.new((canopy_width/2, 0, 0))
]
# Create edges to form a loop
edges = []
for i in range(len(profile_verts)):
    edges.append(bm_canopy_profile.edges.new((profile_verts[i], profile_verts[(i+1)%len(profile_verts)])))

# Extrude the profile along Y axis
geom = bmesh.ops.extrude_edge_only(bm_canopy_profile, edges=edges)['geom']
extrude_verts = [v for v in geom if isinstance(v, bmesh.types.BMVert)]
bmesh.ops.translate(bm_canopy_profile, verts=extrude_verts, vec=(0, canopy_length, 0))

mesh_canopy = bpy.data.meshes.new("SBD_Canopy_Mesh")
bm_canopy_profile.to_mesh(mesh_canopy)
bm_canopy_profile.free()
canopy_obj = bpy.data.objects.new("SBD_Canopy", mesh_canopy)
bpy.context.collection.objects.link(canopy_obj)
canopy_obj.location = (0, -canopy_length/2 + canopy_y_offset, max_R * 0.7 + canopy_height/2)
newly_created_objects.append(canopy_obj)
assign_material(canopy_obj, mat_canopy)
bpy.ops.object.select_all(action='DESELECT')
canopy_obj.select_set(True)
bpy.ops.object.shade_smooth() # Smooth the canopy


# --- 5. Tail surfaces ---
tail_y = -L/2 + 0.8

# Vertical Stabilizer
vert_span = 1.8 # Estimated from reference
vert_root_chord = 1.8
vert_tip_chord = 0.8
vert_thickness_ratio = 0.08

vert_stab = create_wing(root_chord=vert_root_chord, tip_chord=vert_tip_chord, span=vert_span,
                        thickness=vert_thickness_ratio, sweep_angle=20, dihedral=0,
                        segments=4, name="SBD_VertStab")
vert_stab.location = (0, tail_y + vert_root_chord/2, max_R * 0.7 + vert_span/2) # Position top of fuselage
vert_stab.rotation_euler.x = math.radians(90) # Rotate to be vertical
newly_created_objects.append(vert_stab)
assign_material(vert_stab, mat_fuselage)

# Horizontal Stabilizers
horiz_span = 3.8 # Estimated from reference
horiz_root_chord = 1.4
horiz_tip_chord = 0.7
horiz_thickness_ratio = 0.08
horiz_z_offset = max_R * 0.6 # Below vertical stab base

horiz_stab_right = create_wing(root_chord=horiz_root_chord, tip_chord=horiz_tip_chord, span=horiz_span/2,
                               thickness=horiz_thickness_ratio, sweep_angle=10, dihedral=5,
                               segments=4, name="SBD_HorizStab_Right")
horiz_stab_right.location = (horiz_span/4, tail_y + horiz_root_chord/2, horiz_z_offset)
newly_created_objects.append(horiz_stab_right)
assign_material(horiz_stab_right, mat_fuselage)

horiz_stab_left = create_wing(root_chord=horiz_root_chord, tip_chord=horiz_tip_chord, span=horiz_span/2,
                              thickness=horiz_thickness_ratio, sweep_angle=10, dihedral=5,
                              segments=4, name="SBD_HorizStab_Left")
horiz_stab_left.location = (-horiz_span/4, tail_y + horiz_root_chord/2, horiz_z_offset)
horiz_stab_left.scale.x = -1 # Mirror
bpy.context.view_layer.objects.active = horiz_stab_left
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
newly_created_objects.append(horiz_stab_left)
assign_material(horiz_stab_left, mat_fuselage)


# --- 6. PROMINENT fixed landing gear with teardrop wheel fairings ---
gear_x_offset = max_R * 1.5 # Out from fuselage
gear_y_pos = 0.5 # Slightly forward of wing root
gear_z_offset = -0.8 # Below wing

wheel_radius = 0.4
strut_radius = 0.08
fairing_length = 1.0
fairing_radius = 0.25

for side in [-1, 1]:
    # Main strut
    strut_obj = create_cylinder(side * gear_x_offset, gear_y_pos, gear_z_offset + wheel_radius + 0.3,
                                strut_radius, 0.6, 8, name=f"SBD_MainStrut_{'L' if side == -1 else 'R'}")
    strut_obj.rotation_euler.x = math.radians(10) # Slight angle
    newly_created_objects.append(strut_obj)
    assign_material(strut_obj, mat_gear)

    # Wheel
    wheel_obj = create_cylinder(side * gear_x_offset, gear_y_pos + 0.05, gear_z_offset + wheel_radius,
                                wheel_radius, 0.2, 16, name=f"SBD_Wheel_{'L' if side == -1 else 'R'}")
    wheel_obj.rotation_euler.x = math.radians(90) # Rotate to be flat
    newly_created_objects.append(wheel_obj)
    assign_material(wheel_obj, mat_gear)

    # Teardrop Wheel Fairing (fuselage-like shape)
    fairing_profile = [
        (-fairing_length/2, 0.03),
        (-fairing_length/2 * 0.7, fairing_radius * 0.5),
        (0, fairing_radius),
        (fairing_length/2 * 0.7, fairing_radius * 0.5),
        (fairing_length/2, 0.03)
    ]
    fairing_obj = create_lathe_body(fairing_profile, segments=16, name=f"SBD_WheelFairing_{'L' if side == -1 else 'R'}")
    fairing_obj.location = (side * gear_x_offset, gear_y_pos + 0.05, gear_z_offset + wheel_radius)
    fairing_obj.rotation_euler.z = math.radians(90) # Rotate to enclose wheel
    newly_created_objects.append(fairing_obj)
    assign_material(fairing_obj, mat_fuselage) # Fairings usually match fuselage color


# Tail wheel (simple)
tail_wheel_y = -L/2 + 0.2
tail_wheel_radius = 0.15
tail_wheel_obj = create_cylinder(0, tail_wheel_y, -max_R * 0.8,
                                 tail_wheel_radius, 0.1, 8, name="SBD_TailWheel")
tail_wheel_obj.rotation_euler.x = math.radians(90)
newly_created_objects.append(tail_wheel_obj)
assign_material(tail_wheel_obj, mat_gear)

# Arresting Hook (simple cylinder)
hook_length = 0.8
hook_radius = 0.03
hook_y_pos = -L/2 + 0.05
hook_z_pos = -max_R * 0.8
hook_obj = create_cylinder(0, hook_y_pos, hook_z_pos, hook_radius, hook_length, 6, name="SBD_ArrestingHook")
hook_obj.rotation_euler.x = math.radians(90) # Point downwards
hook_obj.location.z -= hook_length / 2 # Adjust pivot
newly_created_objects.append(hook_obj)
assign_material(hook_obj, mat_gear)


# --- 7. Centerline bomb slung under fuselage ---
bomb_length = 1.2
bomb_radius = 0.14
bomb_y_pos = 0.2 # Roughly under wing root
bomb_z_pos = -max_R * 1.5 # Well below fuselage

# Use a fuselage-like profile for the bomb
bomb_profile = [
    (-bomb_length/2, 0.01),
    (-bomb_length/2 * 0.8, bomb_radius * 0.5),
    (0, bomb_radius),
    (bomb_length/2 * 0.8, bomb_radius * 0.5),
    (bomb_length/2, 0.01)
]
bomb_obj = create_lathe_body(bomb_profile, segments=16, name="SBD_CenterlineBomb")
bomb_obj.location = (0, bomb_y_pos, bomb_z_pos)
newly_created_objects.append(bomb_obj)
assign_material(bomb_obj, mat_ordnance)


# --- Join all newly created objects and the existing main_obj ---
all_objects_to_join = [main_obj] + newly_created_objects

bpy.ops.object.select_all(action='DESELECT')
for o in all_objects_to_join:
    if o: o.select_set(True)

# Set the first object (likely the fuselage or the imported mesh) as active for joining
if all_objects_to_join:
    bpy.context.view_layer.objects.active = all_objects_to_join[0]
    bpy.ops.object.join()
    final_obj = bpy.context.active_object
    final_obj.name = "SBD_Dauntless_Model"

    # Smooth shading
    bpy.ops.object.shade_smooth()

    # Apply all transforms one last time
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # UV unwrap
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')

    # Apply Subdivision Surface modifier for overall smoothing
    subdiv_mod = final_obj.modifiers.new("Subsurf", 'SUBSURF')
    subdiv_mod.levels = 1
    subdiv_mod.render_levels = 2

    # --- Export GLB ---
    bpy.ops.object.select_all(action='DESELECT')
    final_obj.select_set(True)
    bpy.context.view_layer.objects.active = final_obj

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
    print(f"VERTICES: {len(final_obj.data.vertices)}")
    print(f"FACES: {len(final_obj.data.polygons)}")
    print(f"MATERIALS: {len(final_obj.data.materials)}")
else:
    print("Error: No objects to join or export.")