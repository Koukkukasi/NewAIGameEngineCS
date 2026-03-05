import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# --- Configuration ---
# CRITICAL: Ensure these paths are correct for your environment.
# The script will import from INPUT_PATH and export back to OUTPUT_PATH.
INPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"
OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"

# Blueprint Dimensions for F4U Corsair
L = 10.26  # Length (m)
W = 12.5   # Wingspan (m)
H = 4.9    # Height (m) - for reference, not directly sculpted
cowl_R = 0.685 # Engine cowl radius (half of 1.37m diameter)
max_R = 0.72   # Max fuselage radius
prop_R = 2.03  # Propeller radius (half of 4.06m diameter)

# F4U Specific Angles for Inverted Gull Wing
# Inner wing angles DOWN 3 degrees relative to the horizontal plane of the fuselage.
INNER_WING_DIHEDRAL = math.radians(3.0) 
# Outer wing angles UP relative to the horizontal.
OUTER_WING_DIHEDRAL = math.radians(9.0) # Angle up from horizontal

# Material Definitions
AIRCRAFT_MATERIALS = {
    'fuselage':  {'color': (0.30, 0.33, 0.38), 'metallic': 0.4, 'roughness': 0.55},  # Blue-grey
    'cowling':   {'color': (0.12, 0.12, 0.15), 'metallic': 0.7, 'roughness': 0.35},  # Dark gunmetal
    'canopy':    {'color': (0.50, 0.70, 0.85), 'metallic': 0.1, 'roughness': 0.15, 'alpha': 0.5},  # Glass blue
    'prop':      {'color': (0.08, 0.06, 0.04), 'metallic': 0.2, 'roughness': 0.70},  # Dark wood
    'prop_tip':  {'color': (0.80, 0.70, 0.10), 'metallic': 0.1, 'roughness': 0.50},  # Yellow tip
    'gear':      {'color': (0.05, 0.05, 0.05), 'metallic': 0.3, 'roughness': 0.80},  # Matt black
    'guns':      {'color': (0.05, 0.05, 0.05), 'metallic': 0.8, 'roughness': 0.30},  # Gunmetal
    'tail_hook': {'color': (0.05, 0.05, 0.05), 'metallic': 0.8, 'roughness': 0.30},  # Dark metal
}

# --- Utility Functions ---
def clear_scene():
    """Clears all objects, meshes, and materials from the current Blender scene."""
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for m in bpy.data.meshes:
        if m.users == 0: bpy.data.meshes.remove(m)
    for m in bpy.data.materials:
        if m.users == 0: bpy.data.materials.remove(m)

def make_pbr_material(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    """Creates a PBR material with the given properties."""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
            # Blender 5.0 removed blend_method/shadow_method, rely on alpha input
            try:
                mat.blend_method = 'BLEND'
                mat.shadow_method = 'HASHED'
            except AttributeError:
                pass # Blender 5.0+ compatibility
    return mat

def assign_material_to_faces(obj, mat, face_indices):
    """Assigns a material to specific faces of an object."""
    if not obj or not mat: return
    # Add material slot if not present
    if mat.name not in [slot.material.name for slot in obj.material_slots if slot.material]:
        obj.data.materials.append(mat)
    
    mat_idx = list(obj.data.materials).index(mat)
    for fi in face_indices:
        if fi < len(obj.data.polygons):
            obj.data.polygons[fi].material_index = mat_idx

def create_cylinder(name, radius, depth, location, rotation=(0,0,0), segments=16):
    """Creates a cylinder object."""
    bpy.ops.mesh.primitive_cylinder_add(
        radius=radius, depth=depth, enter_editmode=False, align='WORLD',
        location=location, rotation=rotation, vertices=segments)
    obj = bpy.context.active_object
    obj.name = name
    bpy.ops.object.shade_smooth()
    return obj

def create_cone(name, radius1, radius2, depth, location, rotation=(0,0,0), segments=16):
    """Creates a cone object."""
    bpy.ops.mesh.primitive_cone_add(
        radius1=radius1, radius2=radius2, depth=depth, enter_editmode=False, align='WORLD',
        location=location, rotation=rotation, vertices=segments)
    obj = bpy.context.active_object
    obj.name = name
    bpy.ops.object.shade_smooth()
    return obj

def create_propeller_blade(radius, hub_radius, thickness):
    """Creates a single propeller blade mesh."""
    # Create a simple rectangular plane as a base
    verts = [
        (0, hub_radius, -thickness/2), (0, hub_radius, thickness/2), # Root
        (0, radius, -thickness/4), (0, radius, thickness/4)         # Tip
    ]
    faces = [(0,1,3,2)]
    
    mesh = bpy.data.meshes.new("PropBladeMesh")
    mesh.from_pydata(verts, [], faces)
    
    bm = bmesh.new()
    bm.from_mesh(mesh)
    
    # Deform to a blade shape (taper, twist, slight airfoil)
    for v in bm.verts:
        t = (v.co.y - hub_radius) / (radius - hub_radius) # Normalized position along blade
        
        # Taper width
        taper_factor = 1.0 - t * 0.6 # Tip is 40% of root width
        v.co.z *= taper_factor
        
        # Twist along Y axis
        twist_angle = math.radians(t * 25) # 25 degrees twist from root to tip
        rot_mat = Matrix.Rotation(twist_angle, 4, 'Y')
        v.co = rot_mat @ v.co
        
        # Simple airfoil curve (bend X slightly)
        v.co.x += math.sin(t * math.pi) * thickness * 0.5 # Max bend in middle

    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new("PropellerBlade", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.ops.object.shade_smooth()
    return obj

def create_propeller_assembly(x, y, z, radius=prop_R, blades=3, hub_radius=0.18, thickness=0.08):
    """Creates a complete propeller assembly with hub and blades."""
    prop_objects = []
    
    # Central hub
    hub = create_cylinder("PropellerHub", hub_radius, 0.2, (x, y, z), rotation=(math.pi/2,0,0))
    prop_objects.append(hub)
    
    # Blades
    for i in range(blades):
        blade = create_propeller_blade(radius, hub_radius, thickness)
        
        # Position blade relative to hub
        blade.location = (x, y, z)
        
        # Rotate blade around Y axis to spread out
        angle = 2 * math.pi * i / blades
        blade.rotation_euler.y = angle # Orient blade along Y initially, then rotate around Y for spread
        
        # Apply a slight pitch to the blade (rotation around X)
        blade.rotation_euler.x = math.radians(10) 
        
        prop_objects.append(blade)
        
    # Join all propeller parts
    bpy.ops.object.select_all(action='DESELECT')
    for obj in prop_objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = prop_objects[0]
    bpy.ops.object.join()
    
    final_prop = bpy.context.active_object
    final_prop.name = "PropellerAssembly"
    return final_prop

# --- Main Sculpting Function ---
def sculpt_corsair():
    clear_scene()

    # 1. Import the existing model
    print(f"Importing GLB from: {INPUT_PATH}")
    bpy.ops.import_scene.gltf(filepath=INPUT_PATH)

    # Find the main imported mesh object. Assume it's the first selected mesh.
    imported_objects = [obj for obj in bpy.context.selected_objects if obj.type == 'MESH']
    
    if not imported_objects:
        print("Error: No mesh objects found after import. Exiting.")
        return
    
    main_obj = imported_objects[0]
    main_obj.name = "F4U_Corsair_Body" # Rename for clarity

    print(f"Found main object: {main_obj.name}")

    # Ensure the object is selected and active for operations
    bpy.ops.object.select_all(action='DESELECT')
    main_obj.select_set(True)
    bpy.context.view_layer.objects.active = main_obj

    # Apply any existing transforms and set origin to geometry center
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')

    # Calculate current dimensions for scaling
    bbox_min = main_obj.bound_box[0]
    bbox_max = main_obj.bound_box[6]
    current_length = bbox_max[1] - bbox_min[1] # Y-axis
    current_wingspan = bbox_max[0] - bbox_min[0] # X-axis
    
    print(f"Initial model dimensions: Length={current_length:.2f}m, Wingspan={current_wingspan:.2f}m")

    # --- Scale to Blueprint Dimensions (primarily length) ---
    scale_factor_y = L / current_length
    main_obj.scale *= scale_factor_y
    bpy.ops.object.transform_apply(scale=True)
    bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS') # Recenter after scaling

    # Recalculate dimensions after scaling
    bbox_min = main_obj.bound_box[0]
    bbox_max = main_obj.bound_box[6]
    min_y_global = bbox_min[1]
    max_y_global = bbox_max[1]
    current_length = max_y_global - min_y_global
    print(f"Scaled model length: {current_length:.2f}m")

    # --- Enter Edit Mode for BMesh Operations ---
    bpy.ops.object.mode_set(mode='EDIT')
    bm = bmesh.from_edit_mesh(main_obj.data)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    # --- Reshape Fuselage (Longer Nose, Tapered Tail) ---
    # F4U has a long nose (approx 40% of length is engine section) and a slender tail.
    
    # Extend nose forward
    nose_stretch_amount = L * 0.15 # Extend by 15% of total length
    nose_verts = [v for v in bm.verts if v.co.y > max_y_global - L * 0.35] # Front 35% of the fuselage
    if nose_verts:
        bmesh.ops.translate(bm, verts=nose_verts, vec=(0, nose_stretch_amount, 0))
        # Taper the very front of the nose slightly more
        front_tip_verts = [v for v in nose_verts if v.co.y > max_y_global + nose_stretch_amount - L * 0.1]
        if front_tip_verts:
            bmesh.ops.scale(bm, verts=front_tip_verts, vec=(0.9, 1.0, 0.9), 
                            space=Matrix.Translation((0, max_y_global + nose_stretch_amount, 0)))

    # Taper tail more aggressively
    tail_taper_start_y = min_y_global + L * 0.3 # Start tapering from ~30% from tail
    tail_verts = [v for v in bm.verts if v.co.y < tail_taper_start_y]
    if tail_verts:
        # Scale towards the center (0,0,0) or a point behind the plane
        bmesh.ops.scale(bm, verts=tail_verts, vec=(0.7, 1.0, 0.7), 
                        space=Matrix.Translation((0, min_y_global - L*0.1, 0)))

    # --- Inverted Gull Wing Modification ---
    # Define approximate X coordinates for wing sections.
    WING_ROOT_X = max_R * 1.0 # Where wing starts from fuselage
    X_INNER_BEND_POINT = W / 2 * 0.35 # Approx. 35% of half-wingspan from center (6.25m * 0.35 = ~2.18m)
    X_WING_TIP = W / 2 # Half wingspan (6.25m)

    # Subdivide wings to get enough geometry for smooth bends
    wing_faces = [f for f in bm.faces if any(abs(v.co.x) > WING_ROOT_X * 0.7 for v in f.verts) and \
                                         any(v.co.y > min_y_global + L*0.1 and v.co.y < max_y_global - L*0.1 for v in f.verts)]
    if wing_faces:
        bmesh.ops.subdivide_edges(bm, edges=[e for f in wing_faces for e in f.edges], cuts=3)
        bmesh.ops.subdivide_faces(bm, faces=wing_faces, cuts=1) # Add more cuts for smoother bend
        bm.verts.ensure_lookup_table() # Update lookup table after subdivision

    # Apply rotations for gull wing shape
    for side_sign in [-1, 1]: # -1 for left wing, 1 for right wing
        # Inner wing section: Bend downwards (-3 degrees)
        inner_wing_verts = [v for v in bm.verts if side_sign * v.co.x > WING_ROOT_X and \
                                                    side_sign * v.co.x < X_INNER_BEND_POINT + 0.5 and \
                                                    abs(v.co.z) < H/2 and \
                                                    v.co.y > min_y_global + L*0.1 and v.co.y < max_y_global - L*0.1]
        
        if inner_wing_verts:
            pivot_x = side_sign * WING_ROOT_X
            pivot_y = 0.0 
            pivot_z = 0.0 
            
            # Rotate downwards: For right wing (side_sign=1), rotate by -angle around Y. For left wing (side_sign=-1), rotate by +angle around Y.
            rot_mat_inner = Matrix.Translation(Vector((pivot_x, pivot_y, pivot_z))) @ \
                            Matrix.Rotation(INNER_WING_DIHEDRAL * -side_sign, 4, 'Y') @ \
                            Matrix.Translation(Vector((-pivot_x, -pivot_y, -pivot_z)))
                            
            for v in inner_wing_verts:
                v.co = rot_mat_inner @ v.co

        # Outer wing section: Bend upwards (+9 degrees from horizontal)
        outer_wing_verts = [v for v in bm.verts if side_sign * v.co.x >= X_INNER_BEND_POINT - 0.2 and \
                                                    side_sign * v.co.x < X_WING_TIP + 0.5 and \
                                                    abs(v.co.z) < H/2 and \
                                                    v.co.y > min_y_global + L*0.1 and v.co.y < max_y_global - L*0.1]
        
        if outer_wing_verts:
            pivot_x = side_sign * (X_INNER_BEND_POINT - 0.1) # Pivot slightly before the outer section
            pivot_y = 0.0 
            pivot_z = 0.0 
            
            # Rotate upwards: For right wing (side_sign=1), rotate by +angle around Y. For left wing (side_sign=-1), rotate by -angle around Y.
            rot_mat_outer = Matrix.Translation(Vector((pivot_x, pivot_y, pivot_z))) @ \
                            Matrix.Rotation(OUTER_WING_DIHEDRAL * side_sign, 4, 'Y') @ \
                            Matrix.Translation(Vector((-pivot_x, -pivot_y, -pivot_z)))
            
            for v in outer_wing_verts:
                v.co = rot_mat_outer @ v.co

    # --- Refine Tail Surfaces ---
    # Vertical stabilizer: taller, more defined.
    vertical_tail_verts = [v for v in bm.verts if v.co.y < min_y_global + L * 0.2 and v.co.z > max_R * 0.5]
    if vertical_tail_verts:
        bmesh.ops.scale(bm, verts=vertical_tail_verts, vec=(0.7, 1.0, 1.3), 
                        space=Matrix.Translation((0, min_y_global + L * 0.1, max_R * 0.8)))
        bmesh.ops.translate(bm, verts=vertical_tail_verts, vec=(0, 0.0, 0.1))

    # Horizontal stabilizers: wider, flatter.
    horizontal_tail_verts = [v for v in bm.verts if v.co.y < min_y_global + L * 0.2 and abs(v.co.z) < max_R * 0.5 and abs(v.co.x) > max_R * 0.8]
    if horizontal_tail_verts:
        bmesh.ops.scale(bm, verts=horizontal_tail_verts, vec=(1.3, 1.0, 0.4), 
                        space=Matrix.Translation((0, min_y_global + L * 0.1, 0)))
    
    # --- Canopy Refinement ---
    # Identify canopy faces based on Z position and Y range.
    canopy_faces_indices = [f.index for f in bm.faces if all(v.co.z > max_R * 0.7 for v in f.verts) and \
                                                         all(v.co.y < max_y_global - L * 0.3 and v.co.y > min_y_global + L * 0.4 for v in f.verts) and \
                                                         all(abs(v.co.x) < max_R * 0.8 for v in f.verts)]

    # --- Update BMesh and Exit Edit Mode ---
    bmesh.update_edit_mesh(main_obj.data)
    bm.free()
    bpy.ops.object.mode_set(mode='OBJECT')

    # --- Add Landing Gear (Wheels) ---
    wheel_radius = 0.4
    wheel_thickness = 0.2
    
    gear_y_pos = -L * 0.05 # Slightly behind the center of the plane
    gear_x_pos = X_INNER_BEND_POINT * 0.8 # In the inner wing section, closer to bend
    gear_z_pos = -0.8 # Below the wing

    wheel_L = create_cylinder("LeftWheel", wheel_radius, wheel_thickness, 
                              (gear_x_pos, gear_y_pos, gear_z_pos), 
                              rotation=(0, math.pi/2, 0)) 
    wheel_R = create_cylinder("RightWheel", wheel_radius, wheel_thickness, 
                              (-gear_x_pos, gear_y_pos, gear_z_pos), 
                              rotation=(0, math.pi/2, 0))
    
    tail_wheel_radius = 0.15
    tail_wheel_thickness = 0.08
    tail_wheel_y_pos = min_y_global + L * 0.1 # Near the end of the tapered tail
    tail_wheel_z_pos = -0.3
    tail_wheel = create_cylinder("TailWheel", tail_wheel_radius, tail_wheel_thickness,
                                 (0, tail_wheel_y_pos, tail_wheel_z_pos),
                                 rotation=(0, math.pi/2, 0))

    # --- Add 6x .50 cal Browning M2 Machine Guns ---
    gun_barrel_radius = 0.03
    gun_barrel_length = 0.3
    gun_spacing = 0.2 # Spacing between guns
    
    gun_y_offset = max_y_global - L * 0.4 # Position along Y, slightly back from front of wing
    gun_z_offset_base = 0.05 # Base Z offset from wing center
    
    for side_sign in [-1, 1]:
        for i in range(3):
            # Place guns in the outer wing section, accounting for dihedral
            gun_x_base = side_sign * (X_INNER_BEND_POINT + (X_WING_TIP - X_INNER_BEND_POINT) * 0.4 + (i - 1) * gun_spacing)
            
            # Approximate Z offset due to outer wing dihedral
            dihedral_z_offset = abs(gun_x_base - side_sign * X_INNER_BEND_POINT) * math.tan(OUTER_WING_DIHEDRAL) * side_sign
            
            gun = create_cylinder(f"Gun_{'L' if side_sign == -1 else 'R'}_{i+1}", gun_barrel_radius, gun_barrel_length,
                                    (gun_x_base, gun_y_offset, gun_z_offset_base + dihedral_z_offset),
                                    rotation=(math.pi/2, 0, 0)) # Point forward along Y
            
            # Rotate slightly downwards for gun angle (relative to wing)
            bpy.ops.object.select_all(action='DESELECT')
            gun.select_set(True)
            bpy.context.view_layer.objects.active = gun
            bpy.ops.transform.rotate(value=math.radians(-5), orient_axis='X', orient_type='LOCAL') 
            bpy.ops.object.transform_apply(rotation=True)

    # --- Add Tail Hook ---
    hook_y = min_y_global - 0.2 # Slightly behind the tail tip
    hook_z = -0.2 # Below the fuselage
    hook_length = 0.5
    hook_radius = 0.05
    tail_hook = create_cylinder("TailHook", hook_radius, hook_length,
                                (0, hook_y, hook_z),
                                rotation=(math.pi/2, 0, 0)) # Point along Y
    # Bend the hook
    bpy.ops.object.select_all(action='DESELECT')
    tail_hook.select_set(True)
    bpy.context.view_layer.objects.active = tail_hook
    bpy.ops.object.mode_set(mode='EDIT')
    bm_hook = bmesh.from_edit_mesh(tail_hook.data)
    bm_hook.verts.ensure_lookup_table()
    
    # Select front half of the hook
    hook_front_verts = [v for v in bm_hook.verts if v.co.y > -hook_length/4]
    if hook_front_verts:
        bmesh.ops.rotate(bm_hook, verts=hook_front_verts, cent=(0,0,0), matrix=Matrix.Rotation(math.radians(-30), 4, 'X'))
    
    bmesh.update_edit_mesh(tail_hook.data)
    bm_hook.free()
    bpy.ops.object.mode_set(mode='OBJECT')

    # --- Add Propeller and Spinner ---
    spinner_y = max_y_global + nose_stretch_amount + 0.1 # Just in front of the extended fuselage nose
    spinner = create_cone("Spinner", cowl_R * 0.4, 0.03, 0.45, (0, spinner_y, 0), rotation=(0, math.pi/2, 0))
    propeller = create_propeller_assembly(0, spinner_y + 0.2, 0, radius=prop_R, blades=3, hub_radius=0.18, thickness=0.08)

    # --- Materials ---
    # Create materials using the defined palette
    mat_fuselage = make_pbr_material(**AIRCRAFT_MATERIALS['fuselage'])
    mat_cowling = make_pbr_material(**AIRCRAFT_MATERIALS['cowling'])
    mat_canopy = make_pbr_material(**AIRCRAFT_MATERIALS['canopy'])
    mat_prop = make_pbr_material(**AIRCRAFT_MATERIALS['prop'])
    mat_gear = make_pbr_material(**AIRCRAFT_MATERIALS['gear'])
    mat_guns = make_pbr_material(**AIRCRAFT_MATERIALS['guns'])
    mat_tail_hook = make_pbr_material(**AIRCRAFT_MATERIALS['tail_hook'])

    # Assign materials to main_obj
    main_obj.data.materials.clear()
    main_obj.data.materials.append(mat_fuselage) # Default material for the body

    # Assign cowling material to front faces of fuselage
    assign_material_to_faces(main_obj, mat_cowling, cowling_faces_indices)
    # Assign canopy material to canopy faces
    assign_material_to_faces(main_obj, mat_canopy, canopy_faces_indices)

    # Assign materials to newly created objects
    assign_material_to_faces(spinner, mat_cowling, range(len(spinner.data.polygons)))
    assign_material_to_faces(propeller, mat_prop, range(len(propeller.data.polygons)))
    assign_material_to_faces(wheel_L, mat_gear, range(len(wheel_L.data.polygons)))
    assign_material_to_faces(wheel_R, mat_gear, range(len(wheel_R.data.polygons)))
    assign_material_to_faces(tail_wheel, mat_gear, range(len(tail_wheel.data.polygons)))
    assign_material_to_faces(tail_hook, mat_tail_hook, range(len(tail_hook.data.polygons)))

    for obj in bpy.data.objects:
        if "Gun_" in obj.name: # Guns might have L or R in name
            assign_material_to_faces(obj, mat_guns, range(len(obj.data.polygons)))

    # --- Join all objects into one final mesh ---
    all_objects = [main_obj, spinner, propeller, wheel_L, wheel_R, tail_wheel, tail_hook]
    for obj in bpy.data.objects: 
        if "Gun_" in obj.name: # Guns might have L or R in name
            all_objects.append(obj)

    bpy.ops.object.select_all(action='DESELECT')
    valid_objects = [o for o in all_objects if o and o.type == 'MESH']

    if not valid_objects:
        print("Error: No valid objects to join. Export aborted.")
        return

    for o in valid_objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = valid_objects[0] # Set active object for join
    bpy.ops.object.join()
    
    final_obj = bpy.context.active_object
    final_obj.name = "F4U_Corsair_Final"

    # --- Finalize Model ---
    bpy.ops.object.shade_smooth()

    # UV unwrap
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')

    # Apply all transforms one last time and set origin
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')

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

# Run the sculpting process
if __name__ == "__main__":
    sculpt_corsair()