import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# --- Output Path ---
OUTPUT_PATH = r"C:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models\aircraft_fighter_v8.glb"

# --- Clear Scene ---
def clear_scene():
    """Clears all objects, meshes, and materials from the scene."""
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0: bpy.data.meshes.remove(block)
    for mat in bpy.data.materials:
        if mat.users == 0: bpy.data.materials.remove(mat)

# --- Materials ---
def make_mat(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    """Creates a PBR material with specified properties."""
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
    """Assigns a material to an object."""
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

# --- Mesh Creation Helpers ---

def create_lathe_body(profile_points, segments=32, name="Body"):
    """
    Creates a body of revolution around the Y axis from a list of (y, radius) points.
    profile_points: list of (y, radius) tuples from tail to nose.
    """
    bm = bmesh.new()
    verts_rings = [] # List of lists of verts for each ring
    
    # Create rings of vertices
    for y_pos, r in profile_points:
        r = max(r, 0.001) # Ensure radius is not zero
        ring_verts = []
        for si in range(segments):
            angle = 2 * math.pi * si / segments
            v = bm.verts.new(Vector((math.cos(angle) * r, y_pos, math.sin(angle) * r)))
            ring_verts.append(v)
        verts_rings.append(ring_verts)

    # Create faces between rings
    for ri in range(len(verts_rings) - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            bm.faces.new((verts_rings[ri][si], verts_rings[ri][sn], verts_rings[ri+1][sn], verts_rings[ri+1][si]))
    
    # End caps (tail and nose)
    if profile_points[0][1] > 0.001: # Tail cap if radius is significant
        tail_center_v = bm.verts.new(Vector((0, profile_points[0][0], 0)))
        for si in range(segments):
            sn = (si + 1) % segments
            bm.faces.new((tail_center_v, verts_rings[0][sn], verts_rings[0][si]))
    
    if profile_points[-1][1] > 0.001: # Nose cap if radius is significant
        nose_center_v = bm.verts.new(Vector((0, profile_points[-1][0], 0)))
        for si in range(segments):
            sn = (si + 1) % segments
            bm.faces.new((nose_center_v, verts_rings[-1][si], verts_rings[-1][sn]))
    
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def add_cone(x, y, z, r1, r2, h, segments, name="Cone"):
    """Creates a cone or frustum along the Y-axis."""
    bm = bmesh.new()
    
    # Base circle
    base_verts = []
    for i in range(segments):
        angle = 2 * math.pi * i / segments
        v = bm.verts.new(Vector((r1 * math.cos(angle), y, r1 * math.sin(angle))))
        base_verts.append(v)
    
    # Top circle
    top_verts = []
    for i in range(segments):
        angle = 2 * math.pi * i / segments
        v = bm.verts.new(Vector((r2 * math.cos(angle), y + h, r2 * math.sin(angle))))
        top_verts.append(v)
    
    # Faces connecting base and top
    for i in range(segments):
        next_i = (i + 1) % segments
        bm.faces.new((base_verts[i], base_verts[next_i], top_verts[next_i], top_verts[i]))
    
    # Base cap
    if r1 > 0:
        base_center = bm.verts.new(Vector((0, y, 0)))
        for i in range(segments):
            next_i = (i + 1) % segments
            bm.faces.new((base_center, base_verts[next_i], base_verts[i]))
            
    # Top cap
    if r2 > 0:
        top_center = bm.verts.new(Vector((0, y + h, 0)))
        for i in range(segments):
            next_i = (i + 1) % segments
            bm.faces.new((top_center, top_verts[i], top_verts[next_i]))
            
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def add_propeller(x, y, z, radius, blades=3, hub_radius=0.1, name="Propeller"):
    """Creates a multi-bladed propeller along the Y-axis."""
    bm = bmesh.new()
    
    # Hub
    hub_segments = 16
    hub_verts = []
    for i in range(hub_segments):
        angle = 2 * math.pi * i / hub_segments
        hub_verts.append(bm.verts.new(Vector((hub_radius * math.cos(angle), y, hub_radius * math.sin(angle)))))
    
    # Cap for the back of the hub
    hub_center = bm.verts.new(Vector((0, y, 0)))
    for i in range(hub_segments):
        next_i = (i + 1) % hub_segments
        bm.faces.new((hub_center, hub_verts[next_i], hub_verts[i]))

    # Blades
    for b in range(blades):
        blade_angle_offset = b * (2 * math.pi / blades)
        
        # Blade profile points (simple rectangle with rounded ends)
        blade_width_max = radius * 0.15 
        blade_length_total = radius - hub_radius
        
        # Points for half a blade profile (leading edge, tip, trailing edge)
        # These are in the blade's local (chord, thickness) plane, with chord along X, thickness along Z
        # The blade's local X will be radial, local Y will be chord, local Z will be thickness.
        
        # Simplified profile for one side of the blade (from leading to trailing edge, at a specific radial distance)
        # This will be extruded radially.
        blade_half_profile_points = [
            Vector((0.0, -blade_width_max * 0.5, 0.0)),  # Trailing edge
            Vector((0.0, blade_width_max * 0.5, 0.0)),   # Leading edge
        ]
        
        num_radial_sections = 8
        
        # Create the root cross-section of the blade
        root_section_verts = []
        for p_idx, p_orig in enumerate(blade_half_profile_points):
            current_blade_y = p_orig.y # This is chordwise
            current_blade_z = p_orig.z # This is thickness
            
            # Radial position (hub_radius)
            radial_pos = hub_radius
            
            # Apply blade angle offset
            final_x = radial_pos * math.cos(blade_angle_offset) - current_blade_y * math.sin(blade_angle_offset)
            final_y = y + radial_pos * math.sin(blade_angle_offset) + current_blade_y * math.cos(blade_angle_offset)
            final_z = current_blade_z

            root_section_verts.append(bm.verts.new(Vector((final_x, final_y, final_z))))
        
        # Extrude blade radially
        for i in range(num_radial_sections):
            if i == 0:
                # Create the initial face from the root section for the first extrusion
                # Need to make sure the face normal is consistent.
                # Assuming the order in root_section_verts forms a reasonable polygon.
                # Create a face for the "front" of the blade root
                bm.faces.new(root_section_verts)
                # Extrude it
                extrude_result = bmesh.ops.extrude_face_region(bm, geom=bm.faces[-1:])
            else:
                extrude_result = bmesh.ops.extrude_face_region(bm, geom=bm.faces[-1:])
            
            new_verts = [v for v in extrude_result['geom'] if isinstance(v, bmesh.types.BMVert)]
            
            t = (i + 1) / num_radial_sections
            current_radial_pos = hub_radius + blade_length_total * t
            current_width = blade_width_max * (1 - t * 0.6) # Taper width
            current_thickness = radius * 0.02 * (1 - t * 0.5) # Taper thickness
            twist_angle = math.radians(t * 30) # 30 degrees twist from root to tip
            
            # Scale and position new verts
            for v in new_verts:
                # Get local coordinates relative to blade root (assuming initial profile was along YZ)
                # This is complex with general profile points.
                # Simpler: just move the verts radially and apply twist/scale.
                
                # Assume new_verts are ordered like the profile points, and their 'y' (chord) and 'z' (thickness) are relative to blade center
                # This requires a more explicit profile creation rather than just two points.
                # For now, let's simplify and just move them radially and apply twist.
                
                # Get the original (non-transformed) position of the vertex in the profile
                # This is hard without storing the mapping.
                
                # Let's rebuild this with a proper blade cross-section and extrusion.
                # For now, the existing simple propeller might be enough for a basic silhouette.
                # The current code's propeller attempts a full blade profile, let's try to fix it.
                # The previous `add_propeller` used `from_pydata` which is less flexible for complex shapes than bmesh.
                # I'll stick to `from_pydata` for now but try to make the blade profile more accurate.

    # Re-implementing propeller with `from_pydata` to match template and simplify.
    # The complexity of bmesh for propeller twist/taper is high for a general helper.
    
    verts = []
    faces = []
    
    # Hub
    hub_segments = 16
    hub_center_idx = 0 # Placeholder for hub center
    verts.append((0, y, 0)) # Hub center vertex
    
    hub_ring_start_idx = len(verts)
    for i in range(hub_segments):
        angle = 2 * math.pi * i / hub_segments
        verts.append((hub_radius * math.cos(angle), y, hub_radius * math.sin(angle)))
    
    # Hub cap faces
    for i in range(hub_segments):
        next_i = (i + 1) % hub_segments
        faces.append((hub_center_idx, hub_ring_start_idx + next_i, hub_ring_start_idx + i))
    
    # Blades
    for b in range(blades):
        blade_angle_offset = b * (2 * math.pi / blades)
        
        num_sections = 8
        section_verts_indices = []
        
        for i in range(num_sections + 1):
            t = i / num_sections
            current_radial_dist = hub_radius + (radius - hub_radius) * t
            current_width = blade_width_max * (1 - t * 0.5) # Taper width
            current_thickness = radius * 0.02 * (1 - t * 0.7) # Taper thickness
            twist_angle = math.radians(t * 35) # Twist from root to tip
            
            # Blade cross-section points (simplified airfoil)
            # Y is chord, Z is thickness
            profile = []
            profile_segments = 6 # Points around the airfoil for one segment
            for j in range(profile_segments):
                angle_prof = math.pi * j / (profile_segments - 1) # Half circle for airfoil top/bottom
                px = math.cos(angle_prof) * current_width / 2 # Chordwise
                pz = math.sin(angle_prof) * current_thickness # Thickness
                profile.append(Vector((0, px, pz)))
            
            # Ensure the profile wraps correctly for a face
            # Let's create a simple rectangular profile for robustness
            p_leading = Vector((0, current_width / 2, 0))
            p_trailing = Vector((0, -current_width / 2, 0))
            p_top = Vector((0, 0, current_thickness / 2))
            p_bottom = Vector((0, 0, -current_thickness / 2))
            
            # A simple diamond shape for the cross-section
            blade_profile_coords = [
                Vector((0, current_width / 2, 0)),        # Leading edge
                Vector((0, 0, current_thickness / 2)),    # Top
                Vector((0, -current_width / 2, 0)),       # Trailing edge
                Vector((0, 0, -current_thickness / 2))    # Bottom
            ]
            
            section_start_idx = len(verts)
            current_section_verts_indices = []
            
            for p_vec in blade_profile_coords:
                # Rotate for twist around blade's radial axis (which is Y locally, but becomes part of XZ globally)
                # The blade is built along X locally (radial), Y locally (chord), Z locally (thickness)
                # But the propeller is rotating around the global Y axis.
                # So, the blade's local Y (chord) and Z (thickness) should be rotated around its local X (radial) for twist.
                # Then, the whole blade section is rotated by `blade_angle_offset` around global Y.
                
                # Local coordinates for a point on the blade cross-section
                local_chord = p_vec.y
                local_thickness = p_vec.z
                
                # Apply twist rotation (around local X, which is radial direction)
                twisted_y = local_chord * math.cos(twist_angle) - local_thickness * math.sin(twist_angle)
                twisted_z = local_chord * math.sin(twist_angle) + local_thickness * math.cos(twist_angle)
                
                # Apply blade angle offset (around global Y axis)
                final_x = current_radial_dist * math.cos(blade_angle_offset) - twisted_y * math.sin(blade_angle_offset)
                final_y = y + current_radial_dist * math.sin(blade_angle_offset) + twisted_y * math.cos(blade_angle_offset)
                final_z = twisted_z
                
                verts.append((final_x, final_y, final_z))
                current_section_verts_indices.append(len(verts) - 1)
            
            section_verts_indices.append(current_section_verts_indices)
            
            if i > 0:
                prev_section_verts = section_verts_indices[i-1]
                curr_section_verts = section_verts_indices[i]
                for j in range(len(blade_profile_coords)):
                    next_j = (j + 1) % len(blade_profile_coords)
                    faces.append((prev_section_verts[j], prev_section_verts[next_j], curr_section_verts[next_j], curr_section_verts[j]))
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def create_wing(root_chord, tip_chord, span, thickness=0.12,
                sweep_angle=0, dihedral=0, segments=8, name="Wing"):
    """
    Create a wing with NACA-style airfoil cross-section.
    Span is along the local X-axis. Chord is along local Y. Thickness along local Z.
    """
    bm = bmesh.new()
    n_profile = 12  # points around the airfoil
    
    # Airfoil profile (simplified NACA) points for a unit chord
    unit_profile_points = []
    for j in range(n_profile):
        angle = 2 * math.pi * j / n_profile
        if angle < math.pi:  # upper surface
            px = 0.5 - 0.5 * math.cos(angle)
            pz = math.sin(angle) * 0.6
        else:  # lower surface  
            px = 0.5 - 0.5 * math.cos(angle)
            pz = math.sin(angle) * 0.4
        unit_profile_points.append(Vector((px, 0, pz))) # X for chord, Y is span, Z is thickness

    # Create first cross-section (root)
    root_verts = []
    for j, p_unit in enumerate(unit_profile_points):
        v_co = Vector((0, p_unit.x * root_chord - root_chord/2, p_unit.z * root_chord * thickness))
        root_verts.append(bm.verts.new(v_co))
    
    bm.faces.new(root_verts)

    # Extrude along span (local X-axis)
    for i in range(segments):
        extrude_result = bmesh.ops.extrude_face_region(bm, geom=bm.faces[-1:])
        new_verts = [v for v in extrude_result['geom'] if isinstance(v, bmesh.types.BMVert)]
        
        t = (i + 1) / segments
        current_chord = root_chord + t * (tip_chord - root_chord)
        
        # Scale the new cross-section
        scale_factor = current_chord / (root_chord + (i / segments) * (tip_chord - root_chord))
        # Scale along Y for chord, Z for thickness
        bmesh.ops.scale(bm, verts=new_verts, vec=(1, scale_factor, 1)) 
        
        # Translate along X (span), Y (sweep), Z (dihedral)
        span_segment_length = span / segments
        vec_translate = Vector((
            span_segment_length, # Along span (X)
            span_segment_length * math.tan(math.radians(sweep_angle)), # Along chord (Y) for sweep
            span_segment_length * math.tan(math.radians(dihedral)) # Along vertical (Z) for dihedral
        ))
        bmesh.ops.translate(bm, verts=new_verts, vec=vec_translate)

    bm.normal_update()
    
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in obj.data.polygons: p.use_smooth = True
    return obj

def add_tail_surface(x, y, z, span, chord, thickness, vertical=False, name="TailSurface"):
    """
    Creates a tail surface. Builds with span along local Y, chord along local X.
    Vertical=True rotates it to be upright.
    """
    bm = bmesh.new()
    
    segments = 8
    # Airfoil profile points (simplified NACA-like)
    unit_profile_points = []
    n_profile = 10
    for j in range(n_profile):
        angle = 2 * math.pi * j / n_profile
        if angle < math.pi:  # upper surface
            px = 0.5 - 0.5 * math.cos(angle)
            pz = math.sin(angle) * 0.6
        else:  # lower surface  
            px = 0.5 - 0.5 * math.cos(angle)
            pz = math.sin(angle) * 0.4
        unit_profile_points.append(Vector((px, 0, pz))) # X for chord, Y for span, Z for thickness
    
    # Root cross-section (chord along X, thickness along Z)
    root_verts = []
    for j, p_unit in enumerate(unit_profile_points):
        v_co = Vector((p_unit.x * chord - chord/2, 0, p_unit.z * chord * thickness))
        root_verts.append(bm.verts.new(v_co))
    bm.faces.new(root_verts) 
    
    # Extrude along span (local Y)
    for i in range(segments):
        extrude_result = bmesh.ops.extrude_face_region(bm, geom=bm.faces[-1:])
        new_verts = [v for v in extrude_result['geom'] if isinstance(v, bmesh.types.BMVert)]
        
        t = (i + 1) / segments
        current_chord = chord * (1 - t * 0.5) # Taper the chord
        
        # Scale the new cross-section
        scale_factor = current_chord / (chord * (1 - (i / segments) * 0.5))
        bmesh.ops.scale(bm, verts=new_verts, vec=(scale_factor, 1, 1)) # Scale along X for chord, Z for thickness
        
        # Translate along Y (span)
        bmesh.ops.translate(bm, verts=new_verts, vec=(0, span / segments, 0))
    
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    
    obj.location = Vector((x, y, z))
    if vertical:
        obj.rotation_euler.x = math.radians(90) # Rotate to be vertical (span along Z)
    else: # Horizontal tail, default span along Y, rotate to span along X
        obj.rotation_euler.z = math.radians(90)

    for p in obj.data.polygons: p.use_smooth = True
    return obj

def add_canopy(x, y, z, length, width, height, name="Canopy"):
    """
    Creates a bubble canopy. Builds length along local Y, width along local X, height along local Z.
    """
    bm = bmesh.new()
    
    segments_y = 10
    segments_arc = 12 # Points for the top arc of the canopy (from side view)
    
    # Profile points for the top arc of the canopy (from side view, X for length, Z for height)
    arc_profile = []
    for i in range(segments_arc + 1):
        angle = math.pi * i / segments_arc
        lx = -math.cos(angle) * length / 2
        lz = math.sin(angle) * height
        arc_profile.append(Vector((lx, 0, lz))) # X for length, Z for height

    verts_rings = []
    # Create cross-sections (rings) along the canopy's length (global Y)
    for i in range(segments_y + 1):
        t = i / segments_y
        current_length_pos = -length / 2 + length * t
        
        # Scale the width for tapering if desired (simple taper for now)
        current_width = width * (1 - abs(t - 0.5) * 0.5) # Wider in middle, tapers at ends
        
        ring_verts = []
        # Create a half-ellipse cross-section for the canopy width at this length position
        cross_section_segments = 8
        for j in range(cross_section_segments + 1):
            angle_cs = math.pi * j / cross_section_segments # Half circle for width (X)
            vx = math.cos(angle_cs) * current_width / 2 # X for width
            vz = -math.sin(angle_cs) * height * 0.2 # Small base thickness
            ring_verts.append(bm.verts.new(Vector((vx, current_length_pos, vz)))) # X=width, Y=length, Z=thickness
        verts_rings.append(ring_verts)

    # Create faces between rings
    for i in range(segments_y):
        for j in range(len(verts_rings[0]) - 1): # Connect segments along the arc
            v1 = verts_rings[i][j]
            v2 = verts_rings[i][j+1]
            v3 = verts_rings[i+1][j+1]
            v4 = verts_rings[i+1][j]
            bm.faces.new((v1, v2, v3, v4))
    
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    
    obj.location = Vector((x, y, z))
    
    # Assign material for transparency
    canopy_mat = make_mat("Canopy", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5)
    assign_material(obj, canopy_mat)
    
    for p in obj.data.polygons: p.use_smooth = True
    return obj

# --- Main Fighter Build Function ---
def build_fighter():
    """Constructs the F4U Corsair model."""
    all_objects = []
    L = 10.26  # Total length
    half_L = L / 2
    engine_diameter = 1.37
    cowl_R = engine_diameter / 2  # Engine cowl radius (0.685m)
    max_fuselage_R = 0.72  # Max fuselage radius (at cockpit)

    # Fuselage profile (Y, Radius) from tail to nose
    # Very long nose, cowl wider than fuselage behind it.
    fuselage_profile = [
        (-half_L, 0.05), # Tail tip
        (-half_L + 0.8, max_fuselage_R * 0.2), # Start to widen
        (-half_L + 2.5, max_fuselage_R * 0.6), # Mid fuselage taper
        (0.0, max_fuselage_R * 1.0),            # Widest point (around cockpit)
        (half_L * 0.3, max_fuselage_R * 0.9),   # Taper down before engine section
        (half_L * 0.65, cowl_R * 0.9),          # Start of engine cowling, slightly smaller than max cowl
        (half_L * 0.85, cowl_R * 1.0),          # Main engine cowling diameter (wider than fuselage behind it)
        (half_L, cowl_R * 0.8),                 # Taper for spinner attachment
    ]
    fuselage = create_lathe_body(fuselage_profile, segments=32, name="Fuselage")
    all_objects.append(fuselage)
    assign_material(fuselage, mat_body)

    # Spinner + Propeller (4.06m diameter = 2.03m radius)
    prop_y_pos = half_L + 0.15 # Position propeller slightly forward of fuselage end
    prop_radius = 2.03 # From specs: 4.06m diameter
    prop_obj = add_propeller(0, prop_y_pos, 0, radius=prop_radius, blades=3, hub_radius=0.2, name="Propeller")
    all_objects.append(prop_obj)
    assign_material(prop_obj, mat_prop)

    spinner_length = 0.45
    # Spinner's base should align with the cowl_R at the front of the fuselage
    spinner_obj = add_cone(0, prop_y_pos - spinner_length * 0.5, 0, cowl_R * 0.4, 0.03, spinner_length, 14, name="Spinner")
    all_objects.append(spinner_obj)
    assign_material(spinner_obj, mat_cowl)


    # Wings: Inverted Gull Wing (cranked W shape)
    # Wingspan 12.5m, so half_span = 6.25m
    # Root chord ~2.5m, Tip chord ~1.2m
    
    wing_root_y_pos = 0.0 # Position along fuselage (at widest point)
    wing_root_z_pos = -0.45 # Lower part of fuselage for gull wing effect

    inner_wing_span = 2.8 # Length of inner wing section (from root to bend point)
    outer_wing_span = 6.25 - inner_wing_span # Length of outer wing section

    wing_root_chord = 2.5
    inner_tip_chord = wing_root_chord * 0.7
    outer_tip_chord = 1.2

    # 1. Create the Right Inner Wing Section (angles down)
    inner_wing_obj_R = create_wing(
        root_chord=wing_root_chord, tip_chord=inner_tip_chord, span=inner_wing_span, thickness=0.12,
        sweep_angle=5, dihedral=-15, segments=8, name="InnerWing_R"
    )
    # Position its root at the fuselage attachment point
    inner_wing_obj_R.location = Vector((0, wing_root_y_pos, wing_root_z_pos))
    all_objects.append(inner_wing_obj_R)

    # 2. Calculate the global tip position of the inner wing to attach the outer wing
    # The `create_wing` function builds the wing along its local X-axis (span).
    inner_tip_x = inner_wing_obj_R.location.x + inner_wing_span
    inner_tip_y = inner_wing_obj_R.location.y + inner_wing_span * math.tan(math.radians(5)) # Sweep
    inner_tip_z = inner_wing_obj_R.location.z + inner_wing_span * math.tan(math.radians(-15)) # Dihedral
    
    # 3. Create the Right Outer Wing Section (angles up)
    outer_wing_obj_R = create_wing(
        root_chord=inner_tip_chord, tip_chord=outer_tip_chord, span=outer_wing_span, thickness=0.10,
        sweep_angle=8, dihedral=20, segments=8, name="OuterWing_R"
    )
    # Position the root of the outer wing at the calculated tip of the inner wing.
    outer_wing_obj_R.location = Vector((inner_tip_x, inner_tip_y, inner_tip_z))
    all_objects.append(outer_wing_obj_R)

    # Join the right inner and outer wings into a single object
    bpy.ops.object.select_all(action='DESELECT')
    inner_wing_obj_R.select_set(True)
    outer_wing_obj_R.select_set(True)
    bpy.context.view_layer.objects.active = inner_wing_obj_R
    bpy.ops.object.join()
    
    right_wing = bpy.context.active_object
    right_wing.name = "RightWing"
    assign_material(right_wing, mat_body) # Assign material to the joined wing
    
    # Add Mirror modifier to create the left wing
    mod = right_wing.modifiers.new("Mirror", 'MIRROR')
    mod.use_axis = (True, False, False) # Mirror on X-axis
    mod.mirror_object = fuselage # Use fuselage as mirror reference for symmetry
    
    # Tail surfaces
    tail_y_pos = -half_L + 1.0 # Position towards the rear
    
    # Vertical stabilizer (tall, rounded rudder)
    # Span is height, Chord is length.
    vertical_tail = add_tail_surface(0, tail_y_pos + 0.1, 0.4, span=1.2, chord=1.5, thickness=0.06, vertical=True, name="VerticalTail")
    all_objects.append(vertical_tail)
    assign_material(vertical_tail, mat_body)

    # Horizontal stabilizer (at base of vertical fin)
    # Total span 3.6m (1.8m per side from fuselage center)
    horizontal_tail_half_span = 1.8 
    horizontal_tail = add_tail_surface(0, tail_y_pos, 0.2, span=horizontal_tail_half_span, chord=1.0, thickness=0.05, vertical=False, name="HorizontalTail_R")
    # `add_tail_surface` creates span along local Y, chord along local X.
    # For horizontal, we want span along global X, so it's already rotated.
    # Shift its origin to be at the fuselage side (half span distance)
    horizontal_tail.location.x = horizontal_tail_half_span / 2 
    all_objects.append(horizontal_tail)
    assign_material(horizontal_tail, mat_body)

    # Mirror the horizontal tail
    mod = horizontal_tail.modifiers.new("Mirror", 'MIRROR')
    mod.use_axis = (True, False, False)
    mod.mirror_object = fuselage
    
    # Bubble canopy offset rearward on fuselage spine
    canopy_length = 1.8
    canopy_width = 0.72
    canopy_height = 0.50
    canopy_y_pos = 0.5 # Offset rearward from fuselage widest point (Y=0.0)
    canopy_z_pos = max_fuselage_R * 0.78 # On top of fuselage
    canopy_obj = add_canopy(0, canopy_y_pos, canopy_z_pos, length=canopy_length, width=canopy_width, height=canopy_height, name="Canopy")
    all_objects.append(canopy_obj)
    # Material is assigned within add_canopy

    return all_objects

# --- Main Script Execution ---
if __name__ == "__main__":
    clear_scene()

    # Define materials (re-defined here for standalone execution)
    mat_body = make_mat("Fuselage", (0.30, 0.33, 0.38), 0.4, 0.55)
    mat_cowl = make_mat("Cowling", (0.12, 0.12, 0.15), 0.7, 0.35)
    mat_canopy = make_mat("Canopy", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5)
    mat_prop = make_mat("Propeller", (0.08, 0.06, 0.04), 0.2, 0.70)

    # Build the fighter
    all_created_objects = build_fighter()

    # --- Join & Finalize ---
    bpy.ops.object.select_all(action='DESELECT')
    for o in all_created_objects:
        if o: o.select_set(True)
    
    # Make sure there are objects to join
    if all_created_objects:
        # Set the first object as active for joining
        bpy.context.view_layer.objects.active = all_created_objects[0]
        bpy.ops.object.join()
        final = bpy.context.active_object
        final.name = "F4U_Corsair"

        # Apply Subdivision Surface modifier for smoothing
        mod = final.modifiers.new("Subsurf", 'SUBSURF')
        mod.levels = 1
        mod.render_levels = 2
        
        # Apply smooth shading
        bpy.ops.object.shade_smooth()

        # UV unwrap
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
        bpy.ops.object.mode_set(mode='OBJECT')
        
        # Apply all transforms (location, rotation, scale)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

        # --- Export GLB ---
        bpy.ops.object.select_all(action='DESELECT')
        final.select_set(True)
        bpy.context.view_layer.objects.active = final
        bpy.ops.export_scene.gltf(
            filepath=OUTPUT_PATH,
            export_format='GLB',
            use_selection=True,
            export_apply=True, # Apply modifiers before export
            export_normals=True,
            export_materials='EXPORT',
            export_draco_mesh_compression_enable=False,
        )
        print(f"SCULPTOR_EXPORT_OK: {OUTPUT_PATH}")
        print(f"VERTICES: {len(final.data.vertices)}")
        print(f"FACES: {len(final.data.polygons)}")
        print(f"MATERIALS: {len(final.data.materials)}")
    else:
        print("SCULPTOR_ERROR: No objects created to export.")