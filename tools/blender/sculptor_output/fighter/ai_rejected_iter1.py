import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# Path for GLB export
OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"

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
    return mat

def assign_material(obj, mat):
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

mat_fuselage = make_mat("Fuselage", (0.30, 0.33, 0.38), 0.4, 0.55) # Blue-grey
mat_cowl = make_mat("Cowling", (0.12, 0.12, 0.15), 0.7, 0.35)    # Dark gunmetal
mat_canopy = make_mat("Canopy", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5) # Glass blue
mat_prop = make_mat("Propeller", (0.08, 0.06, 0.04), 0.2, 0.70)  # Dark wood
mat_gear = make_mat("LandingGear", (0.05, 0.05, 0.05), 0.3, 0.80) # Matt black
mat_gun = make_mat("Gun", (0.1, 0.1, 0.1), 0.8, 0.2)             # Gunmetal
mat_tire = make_mat("Tire", (0.05, 0.05, 0.05), 0.0, 0.9)        # Black rubber
mat_rim = make_mat("Rim", (0.6, 0.6, 0.6), 0.8, 0.3)             # Silver metal

# --- Helper Functions ---

def create_lathe_body(x, y, z, profile_points, segments=32, name="Body"):
    """
    profile_points: list of (y, radius) tuples from tail to nose.
    Creates a body of revolution around the Y axis.
    """
    verts = []
    faces = []
    rings = len(profile_points)
    for y_pos, r in profile_points:
        r = max(r, 0.001) # Ensure radius is never zero
        for si in range(segments):
            angle = 2 * math.pi * si / segments
            verts.append((x + math.cos(angle) * r, y + y_pos, z + math.sin(angle) * r))
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            a = ri * segments + si
            b = ri * segments + sn
            c = (ri + 1) * segments + sn
            d = (ri + 1) * segments + si
            faces.append((a, b, c, d))
    # End caps
    tail_c = len(verts); verts.append((x, y + profile_points[0][0], z))
    nose_c = len(verts); verts.append((x, y + profile_points[-1][0], z))
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((tail_c, (si + 1) % segments, si)) # Tail cap
        faces.append((nose_c, (rings-1)*segments + si, (rings-1)*segments + sn)) # Nose cap
    
    mesh = bpy.data.meshes.new(name + "_Mesh")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def create_gull_wing(attach_x, attach_y, attach_z, half_span, inner_span_ratio, inner_dihedral, outer_dihedral,
                      root_chord, inner_tip_chord, outer_tip_chord, sweep_angle_radians, thickness, segments=10, name="Wing"):
    all_verts = []
    all_faces = []
    n_profile = 12 # points around the airfoil for better shape
    
    # --- Inner Wing Segment (Right Side) ---
    inner_span_len = half_span * inner_span_ratio
    
    # Starting point of the inner wing (root)
    inner_base_x = attach_x
    inner_base_y = attach_y
    inner_base_z = attach_z

    verts_inner = []
    for i in range(segments + 1):
        t = i / segments # Parameter along span (0 to 1)
        chord = root_chord + t * (inner_tip_chord - root_chord)
        
        # Calculate position for the current cross-section
        x_span = t * inner_span_len
        y_sweep_offset = t * inner_span_len * math.tan(sweep_angle_radians)
        z_dihedral_offset = t * inner_span_len * math.tan(math.radians(inner_dihedral))
        
        for j in range(n_profile):
            angle = 2 * math.pi * j / n_profile
            px = chord * (0.5 - 0.5 * math.cos(angle)) # X-coord along chord (relative to leading edge)
            pz = thickness * chord * (0.5 * math.sin(angle) + 0.05 * (1 - math.cos(angle))) # Z-coord (relative thickness, slight camber)
            
            verts_inner.append((inner_base_x + x_span, 
                                inner_base_y + y_sweep_offset + px - chord/2, 
                                inner_base_z + z_dihedral_offset + pz))

    # Add inner wing verts and faces
    offset = len(all_verts)
    all_verts.extend(verts_inner)
    for i in range(segments):
        for j in range(n_profile):
            jn = (j + 1) % n_profile
            base_ring = i * n_profile
            curr_ring = (i + 1) * n_profile
            all_faces.append((offset + base_ring + j, offset + base_ring + jn, 
                              offset + curr_ring + jn, offset + curr_ring + j))

    # Get the end position of the inner wing (for outer wing start)
    inner_end_x = verts_inner[segments * n_profile][0]
    inner_end_y = verts_inner[segments * n_profile][1]
    inner_end_z = verts_inner[segments * n_profile][2]
    
    # --- Outer Wing Segment (Right Side) ---
    outer_span_len = half_span * (1 - inner_span_ratio)
    
    verts_outer = []
    for i in range(segments + 1):
        t = i / segments # Parameter along outer span (0 to 1)
        chord = inner_tip_chord + t * (outer_tip_chord - inner_tip_chord)
        
        x_span = t * outer_span_len
        y_sweep_offset = t * outer_span_len * math.tan(sweep_angle_radians)
        z_dihedral_offset = t * outer_span_len * math.tan(math.radians(outer_dihedral))
        
        for j in range(n_profile):
            angle = 2 * math.pi * j / n_profile
            px = chord * (0.5 - 0.5 * math.cos(angle))
            pz = thickness * chord * (0.5 * math.sin(angle) + 0.05 * (1 - math.cos(angle)))
            
            verts_outer.append((inner_end_x + x_span, 
                                inner_end_y + y_sweep_offset + px - chord/2, 
                                inner_end_z + z_dihedral_offset + pz))

    # Add outer wing verts and faces
    offset = len(all_verts)
    all_verts.extend(verts_outer)
    for i in range(segments):
        for j in range(n_profile):
            jn = (j + 1) % n_profile
            base_ring = i * n_profile
            curr_ring = (i + 1) * n_profile
            all_faces.append((offset + base_ring + j, offset + base_ring + jn, 
                              offset + curr_ring + jn, offset + curr_ring + j))

    wing_mesh = bpy.data.meshes.new(name + "_Mesh")
    wing_mesh.from_pydata(all_verts, [], all_faces)
    wing_mesh.update()
    obj = bpy.data.objects.new(name, wing_mesh)
    bpy.context.collection.objects.link(obj)
    for p in wing_mesh.polygons: p.use_smooth = True
    return obj

def add_propeller(x, y, z, radius=2.03, blades=3, hub_radius=0.18, name="Propeller"):
    all_prop_parts = []
    
    # Hub
    bpy.ops.mesh.primitive_cylinder_add(
        radius=hub_radius, depth=0.3, enter_editmode=False,
        location=(x, y, z), rotation=(math.radians(90),0,0)) # Align with Y-axis
    hub_obj = bpy.context.active_object
    hub_obj.name = "PropHub"
    all_prop_parts.append(hub_obj)
    
    blade_length = radius - hub_radius * 0.8
    blade_root_width = 0.35
    blade_tip_width = 0.1
    blade_thickness = 0.04
    
    for i in range(blades):
        bpy.ops.mesh.primitive_cube_add(
            size=1, enter_editmode=False, location=(x, y, z))
        blade_obj = bpy.context.active_object
        blade_obj.name = f"PropBlade_{i}"
        
        # Scale the cube into a blade shape
        blade_obj.scale.x = blade_thickness
        blade_obj.scale.y = blade_length
        blade_obj.scale.z = blade_root_width
        
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        
        # Taper the blade along its length (local Y axis)
        bpy.ops.object.mode_set(mode='EDIT')
        bm = bmesh.from_edit_mesh(blade_obj.data)
        for v in bm.verts:
            if v.co.y > 0:
                taper_factor = v.co.y / blade_length
                current_width = blade_root_width * (1 - taper_factor) + blade_tip_width * taper_factor
                v.co.z *= (current_width / blade_root_width)
                v.co.x *= (1 - taper_factor * 0.5) # Slight thickness taper
        bpy.ops.object.mode_set(mode='OBJECT')
        
        # Position and rotate the blade
        blade_obj.location.y += blade_length / 2 + hub_radius * 0.8 # Move along Y axis (local)
        blade_obj.rotation_euler.x = math.radians(90) # Orient blade to point 'up' (Z axis)
        blade_obj.rotation_euler.y = math.radians(10) # Initial pitch angle
        blade_obj.rotation_euler.z = 2 * math.pi * i / blades # Fan out
        
        all_prop_parts.append(blade_obj)
    
    # Join all parts for easier material assignment
    bpy.ops.object.select_all(action='DESELECT')
    for obj in all_prop_parts:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = all_prop_parts[0]
    bpy.ops.object.join()
    final_prop_obj = bpy.context.active_object
    final_prop_obj.name = name
    
    return final_prop_obj

def add_bubble_canopy(x, y, z, length, width, height, segments=16, rings=8, name="Canopy"):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, segments=segments, rings=rings, diameter=1.0) # Create a sphere
    
    # Remove bottom half
    for face in list(bm.faces):
        if face.calc_center_median().z < 0:
            bm.faces.remove(face)
    
    # Scale and position
    for v in bm.verts:
        v.co.x *= width / 2
        v.co.y *= length / 2
        v.co.z *= height
        v.co.x += x
        v.co.y += y
        v.co.z += z
        
    canopy_mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(canopy_mesh)
    bm.free()
    
    canopy_obj = bpy.data.objects.new(name, canopy_mesh)
    bpy.context.collection.objects.link(canopy_obj)
    return canopy_obj

def add_rounded_vertical_tail(x, y, z, height, chord_root, chord_tip, thickness, name="VerticalTail"):
    bm = bmesh.new()
    
    # Define profile points for one side (along Y-Z plane)
    profile = [
        Vector((0, -chord_root/2, 0)),
        Vector((0, chord_root/2 * 0.8, 0)), # Trailing edge base
        Vector((0, chord_tip/2 * 0.5, height * 0.8)),
        Vector((0, 0, height)), # Top point
        Vector((0, -chord_tip/2 * 0.5, height * 0.8)),
    ]
    
    profile_verts_bm = []
    for p_vec in profile:
        profile_verts_bm.append(bm.verts.new(p_vec))
    
    bm.faces.new(profile_verts_bm)
    
    tail_mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(tail_mesh)
    bm.free()
    
    tail_obj = bpy.data.objects.new(name, tail_mesh)
    bpy.context.collection.objects.link(tail_obj)
    
    tail_obj.location = (x, y, z)
    
    mod = tail_obj.modifiers.new("Solidify", 'SOLIDIFY')
    mod.thickness = thickness
    mod.offset = 0 # Center the thickness
    
    return tail_obj

def add_horizontal_tail(x, y, z, span, root_chord, tip_chord, thickness, name="HorizontalTail"):
    bm = bmesh.new()
    n_profile = 10 # More points for smoother airfoil
    segments = 4 # Along the span

    half_span = span / 2
    
    for i in range(segments + 1):
        t = i / segments
        current_chord = root_chord + t * (tip_chord - root_chord)
        
        x_pos = t * half_span
        y_pos_le = -current_chord / 2 # Leading edge
        
        for j in range(n_profile):
            angle = 2 * math.pi * j / n_profile
            px = current_chord * (0.5 - 0.5 * math.cos(angle)) # X-coord along chord (relative to leading edge)
            pz = thickness * current_chord * (0.5 * math.sin(angle)) # Z-coord (relative thickness)
            
            bm.verts.new(Vector((x + x_pos, y + y_pos_le + px, z + pz)))
    
    verts_per_ring = n_profile
    for i in range(segments):
        for j in range(verts_per_ring):
            v1 = i * verts_per_ring + j
            v2 = i * verts_per_ring + (j + 1) % verts_per_ring
            v3 = (i + 1) * verts_per_ring + (j + 1) % verts_per_ring
            v4 = (i + 1) * verts_per_ring + j
            
            bm.faces.new([bm.verts[v] for v in [v1