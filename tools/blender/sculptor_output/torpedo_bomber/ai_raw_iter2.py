import bpy, bmesh, math, os
from mathutils import Vector, Matrix

OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_torpedo_bomber_v8.glb"

# --- Clear Scene ---
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# --- Materials ---
def make_mat(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    mat = bpy.data.materials.new(name)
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
                mat.blend_method = 'BLEND'
            except AttributeError:
                pass
    return mat

mat_fuselage = make_mat("Fuselage_Mat", (0.30, 0.33, 0.38), 0.4, 0.55) # Blue-grey
mat_cowling = make_mat("Cowling_Mat", (0.12, 0.12, 0.15), 0.7, 0.35) # Dark gunmetal
mat_canopy = make_mat("Canopy_Mat", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5) # Glass blue
mat_propeller = make_mat("Propeller_Mat", (0.08, 0.06, 0.04), 0.2, 0.70) # Dark wood
mat_prop_tip = make_mat("Propeller_Tip_Mat", (0.80, 0.70, 0.10), 0.1, 0.50) # Yellow tip (not used in current script)
mat_gear = make_mat("Landing_Gear_Mat", (0.05, 0.05, 0.05), 0.3, 0.80) # Matte black
mat_ordnance = make_mat("Ordnance_Mat", (0.22, 0.25, 0.18), 0.2, 0.70) # Olive drab
mat_gun = make_mat("Gun_Mat", (0.05, 0.05, 0.05), 0.8, 0.3) # Dark metal

# --- Helper Functions ---

def create_lathe_body(profile_points, segments=24, name="Body"):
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
            verts.append((math.cos(angle) * r, y_pos, math.sin(angle) * r))
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            a = ri * segments + si
            b = ri * segments + sn
            c = (ri + 1) * segments + sn
            d = (ri + 1) * segments + si
            faces.append((a, d, c, b)) # Ensure consistent winding order (counter-clockwise from outside)
    # End caps (Simplified: just a single vertex for pole)
    tail_cap_vert_idx = len(verts)
    verts.append((0, profile_points[0][0], 0)) # Tail pole
    nose_cap_vert_idx = len(verts)
    verts.append((0, profile_points[-1][0], 0)) # Nose pole

    for si in range(segments):
        sn = (si + 1) % segments
        # Tail cap faces
        faces.append((tail_cap_vert_idx, (0 * segments) + sn, (0 * segments) + si))
        # Nose cap faces
        faces.append((nose_cap_vert_idx, ((rings - 1) * segments) + si, ((rings - 1) * segments) + sn))

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def create_wing(root_chord, tip_chord, span, thickness=0.12,
                sweep_angle=0, dihedral=0, segments=8, name="Wing",
                base_x=0, base_y=0, base_z=0, side='right'):
    """Create a wing with NACA-style airfoil cross-section.
    Span along X, Chord along Y, Thickness along Z.
    """
    bm = bmesh.new()
    n_profile = 12  # points around the airfoil for the cross-section
    
    # Airfoil profile points (y, z) relative to chordline (x=0)
    airfoil_profile = [] # (y_offset_along_chord, z_offset_for_thickness)
    for j in range(n_profile):
        angle = 2 * math.pi * j / n_profile
        # Simple symmetrical airfoil shape (ellipse-like)
        y_coord_norm = (1 - math.cos(angle)) / 2 # 0 to 1 along chord
        z_coord_norm = 0.5 * math.sin(angle) # -0.5 to 0.5 for thickness
        airfoil_profile.append(Vector((y_coord_norm, z_coord_norm)))

    for i in range(segments + 1):
        t = i / segments # Interpolation factor from root (0) to tip (1)
        chord = root_chord + t * (tip_chord - root_chord)
        th_scale = thickness # Overall thickness factor for this chord
        
        # Calculate position of this cross-section along the span
        x_span_pos = t * span * (1 if side == 'right' else -1)
        
        # Calculate sweep offset (along Y) and dihedral offset (along Z)
        y_sweep_offset = t * span * math.tan(math.radians(sweep_angle))
        z_dihedral_offset = t * span * math.sin(math.radians(dihedral))
        
        # Create vertices for the current cross-section
        current_loop_verts = []
        for pv in airfoil_profile:
            # Scale profile to current chord and thickness
            y_local = (pv.x - 0.5) * chord # Chord from -chord/2 to +chord/2
            z_local = pv.y * chord * th_scale # Thickness from -th/2 to +th/2
            
            # Apply global position, sweep, and dihedral
            global_x = base_x + x_span_pos
            global_y = base_y + y_sweep_offset + y_local
            global_z = base_z + z_dihedral_offset + z_local
            
            current_loop_verts.append(bm.verts.new(Vector((global_x, global_y, global_z))))
        
        if i > 0:
            # Connect current loop to previous loop to form faces
            prev_loop_verts = bm.verts[-(2 * n_profile):-n_profile] # Get previous loop verts
            for j in range(n_profile):
                j_next = (j + 1) % n_profile
                # Ensure consistent face winding
                bm.faces.new((prev_loop_verts[j], current_loop_verts[j], current_loop_verts[j_next], prev_loop_verts[j_next]))

    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def add_canopy(x, y, z, length, width, height, segments=16, name="Canopy"):
    """Creates a long greenhouse canopy shape using bmesh."""
    bm = bmesh.new()
    
    # Create the base cross-section profile (half-oval or rounded rectangle)
    half_width = width / 2
    
    # Define points for the cross-section (from bottom-right, up, to bottom-left)
    profile_points = []
    profile_points.append(Vector((half_width, 0, 0))) # Bottom right
    
    arc_segments = segments // 2
    for i in range(arc_segments + 1):
        angle = math.pi * i / arc_segments # From 0 to pi
        vx = half_width * math.cos(angle) # Goes from +half_width to -half_width
        vz = height * math.sin(angle)     # Goes from 0 to height and back to 0 (top half)
        profile_points.append(Vector((vx, 0, vz)))
    
    # Create the initial edge loop
    verts_loop = []
    for p_vec in profile_points:
        verts_loop.append(bm.verts.new(Vector((p_vec.x, y - length/2, z + p_vec.z))))
    
    # Create the initial face
    # Ensure correct winding: counter-clockwise from view
    face_verts_ordered = []
    face_verts_ordered.append(verts_loop[0]) # Bottom right
    for i in range(1, len(verts_loop)): # Top arc, from right to left
        face_verts_ordered.append(verts_loop[len(verts_loop) - i])
    initial_face = bmesh.ops.contextual_create(bm, geom=face_verts_ordered)['faces'][0]

    # Extrude along length (Y-axis)
    extrude_segments = 8 # Number of segments along the length of the canopy
    
    for i in range(extrude_segments):
        extrude_result = bmesh.ops.extrude_face_region(bm, geom=[initial_face])
        new_verts = [v for v in extrude_result['geom'] if isinstance(v, bmesh.types.BMVert)]
        
        # Translate new cross-section along Y
        segment_length = length / extrude_segments
        bmesh.ops.translate(bm, verts=new_verts, vec=(0, segment_length, 0))
        
        # Optionally taper slightly
        scale_factor = 1.0 - (i / extrude_segments) * 0.05 # Slight taper towards the back
        center = initial_face.calc_center_median()
        bmesh.ops.scale(bm, verts=new_verts, vec=(scale_factor, 1.0, 1.0), space=Matrix.Translation(center))
        
        initial_face = [f for f in extrude_result['geom'] if isinstance(f, bmesh.types.BMFace)][0]
    
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    # The canopy is built from y-length/2 to y+length/2, so its actual center is at y.
    # No extra offset needed for obj.location.y if we want it centered at `y`.
    obj.location = (x, y, z)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def add_propeller(x, y, z, radius, blades=3, hub_radius=0.1, blade_width=0.3, blade_thickness=0.03, name="Propeller"):
    """Creates a propeller with specified radius, blades, and hub."""
    all_prop_objs = []

    # Hub
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=hub_radius, location=(x, y, z))
    hub_obj = bpy.context.active_object
    hub_obj.name = name + "_Hub"
    all_prop_objs.append(hub_obj)

    # Blades
    for i in range(blades):
        angle = 2 * math.pi * i / blades
        
        bm = bmesh.new()
        
        # Create a flat rectangular plane for the blade
        verts = [
            bm.verts.new(Vector((0, -hub_radius, -blade_width/2))),
            bm.verts.new(Vector((0, -hub_radius, blade_width/2))),
            bm.verts.new(Vector((0, radius, blade_width/2 * 0.5))), # Taper tip
            bm.verts.new(Vector((0, radius, -blade_width/2 * 0.5)))  # Taper tip
        ]
        bm.faces.new(verts)
        
        # Extrude to give thickness
        geom = bmesh.ops.extrude_face_region(bm, geom=[bm.faces[0]])['geom']
        bmesh.ops.translate(bm, verts=[v for v in geom if isinstance(v, bmesh.types.BMVert)], vec=(blade_thickness, 0, 0))
        
        bm.verts.ensure_lookup_table()
        bm.edges.ensure_lookup_table()
        bm.faces.ensure_lookup_table()

        mesh = bpy.data.meshes.new(name + f"_Blade_{i}")
        bm.to_mesh(mesh)
        bm.free()
        
        blade_obj = bpy.data.objects.new(name + f"_Blade_{i}", mesh)
        bpy.context.collection.objects.link(blade_obj)
        
        # Rotate blade around Y axis and then around its own Y axis for pitch
        # Rotate around Z for placement
        blade_obj.location = (x,y,z)
        blade_obj.rotation_euler = (0, math.radians(20), angle) # Pitch + placement
        
        all_prop_objs.append(blade_obj)
    
    return all_prop_objs

def add_cyl(x, y, z, radius, depth, segments=16, name="Cylinder"):
    """Creates a cylinder."""
    bpy.ops.mesh.primitive_cylinder_add(vertices=segments, radius=radius, depth=depth, location=(x, y, z))
    obj = bpy.context.active_object
    obj.name = name
    return obj

def add_cone(x, y, z, radius1, radius2, depth, segments=16, name="Cone"):
    """Creates a cone (or frustum)."""
    bpy.ops.mesh.primitive_cone_add(vertices=segments, radius1=radius1, radius2=radius2, depth=depth, location=(x, y, z))
    obj = bpy.context.active_object
    obj.name = name
    return obj

def add_tail_surface(x, y, z, span, chord, thickness, vertical=False, name="TailSurface"):
    """Creates a flat tail surface (vertical or horizontal)."""
    bm = bmesh.new()
    
    # Simplified rectangular plane, can be improved with airfoil
    verts = [
        bm.verts.new(Vector((-span/2, -chord/2, 0))),
        bm.verts.new(Vector((span/2, -chord/2, 0))),
        bm.verts.new(Vector((span/2, chord/2, 0))),
        bm.verts.new(Vector((-span/2, chord/2, 0))),
    ]
    bm.faces.new(verts)
    
    # Extrude for thickness
    geom = bmesh.ops.extrude_face_region(bm, geom=[bm.faces[0]])['geom']
    bmesh.ops.translate(bm, verts=[v for v in geom if isinstance(v, bmesh.types.BMVert)], vec=(0, 0, thickness/2))
    
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = (x, y, z)
    if vertical:
        obj.rotation_euler = (math.pi / 2, 0, 0) # Rotate 90 deg around X for vertical
    
    for p in mesh.polygons: p.use_smooth = True
    return obj

def add_torpedo(x, y, z, length, radius, name="Torpedo"):
    """Creates a basic torpedo shape."""
    bm = bmesh.new()
    
    # Torpedo profile points (y, radius) from tail to nose
    profile = [
        (-length/2, radius * 0.1), # Tail cone tip
        (-length/2 + 0.2, radius * 0.4),
        (-length/2 + 0.5, radius * 0.8),
        (-length/2 + 1.0, radius), # Max radius
        (length/2 - 1.0, radius),
        (length/2 - 0.5, radius * 0.8),
        (length/2 - 0.2, radius * 0.4),
        (length/2, radius * 0.1), # Nose cone tip
    ]
    
    segments = 16
    rings = len(profile)
    
    # Create lathe body for torpedo
    for y_pos, r in profile:
        r = max(r, 0.001)
        for si in range(segments):
            angle = 2 * math.pi * si / segments
            bm.verts.new(Vector((math.cos(angle) * r, y_pos, math.sin(angle) * r)))
    
    bm.verts.ensure_lookup_table() # Needed before accessing elements by index for faces
    
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            a = ri * segments + si
            b = ri * segments + sn
            c = (ri + 1) * segments + sn
            d = (ri + 1) * segments + si
            bm.faces.new((bm.verts[a], bm.verts[d], bm.verts[c], bm.verts[b])) # Consistent winding

    # Caps for torpedo (simple triangles to pole)
    tail_pole = bm.verts.new(Vector((0, profile[0][0], 0)))
    nose_pole = bm.verts.new(Vector((0, profile[-1][0], 0)))
    
    for si in range(segments):
        sn = (si + 1) % segments
        # Tail cap
        bm.faces.new((tail_pole, bm.verts[(0 * segments) + sn], bm.verts[(0 * segments) + si]))
        # Nose cap
        bm.faces.new((nose_pole, bm.verts[((rings - 1) * segments) + si], bm.verts[((rings - 1) * segments) + sn]))

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = (x, y, z)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def add_landing_gear(x, y, z, scale=1.0, name="Gear"):
    """Adds basic landing gear with strut and wheel."""
    gear_parts = []
    
    # Main strut
    strut = add_cyl(x, y, z + 0.3 * scale, 0.05 * scale, 0.6 * scale, name=f"{name}_Strut")
    strut.rotation_euler = (math.radians(90), 0, 0) # Orient vertically
    gear_parts.append(strut)
    
    # Wheel hub
    wheel_hub = add_cyl(x, y + 0.15 * scale, z, 0.08 * scale, 0.1 * scale, name=f"{name}_WheelHub")
    wheel_hub.rotation_euler = (0, math.radians(90), 0) # Orient horizontally
    gear_parts.append(wheel_hub)
    
    # Wheel tire (thicker cylinder)
    wheel_tire = add_cyl(x, y + 0.15 * scale, z, 0.18 * scale, 0.15 * scale, name=f"{name}_WheelTire")
    wheel_tire.rotation_euler = (0, math.radians(90), 0)
    gear_parts.append(wheel_tire)
    
    return gear_parts

def add_gun(x, y, z, length, radius, rotation=(0,0,0), name="Gun"):
    """Adds a simple gun barrel."""
    gun_obj = add_cyl(x, y, z, radius, length, segments=8, name=name)
    gun_obj.rotation_euler = rotation
    return gun_obj

# --- Assign Material (Helper for single object) ---
def assign_material(obj, mat):
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

# --- Main Build Function ---

def build_torpedo_bomber():
    """TBF Avenger: FAT deep body, longest of all three, visible turret + torpedo."""
    all_objects = []
    
    L = 12.48 # Length
    W = 16.51 # Wingspan
    H = 4.7   # Height (overall, including tail)
    
    half_L = L / 2
    cowl_R = 0.78 # Engine cowling radius
    max_R = 1.05  # Max fuselage radius (deeper for torpedo bay)
    prop_radius = 3.89 / 2 # Propeller radius

    # 1. Fuselage - Deep fat body (pregnant torpedo bay shape)
    # Profile points: (y_position, radius) from tail to nose
    fuselage_profile = [
        (-half_L, 0.05),                      # Tail tip
        (-half_L + 1.2, max_R * 0.3),         # Taper up from tail
        (-3.0, max_R * 0.7),                  # Aft fuselage
        (-1.0, max_R * 0.95),                 # Mid-fuselage, just before max
        (0.5, max_R),                         # Widest/deepest point for torpedo bay
        (2.0, max_R * 0.90),                  # Forward fuselage
        (half_L - 1.5, cowl_R * 1.1),         # Transition to cowling
        (half_L - 0.5, cowl_R),               # Start of cowling
        (half_L + 0.1, cowl_R * 0.8),         # Cowling end, before spinner
    ]
    fuselage_obj = create_lathe_body(fuselage_profile, name="Fuselage")
    all_objects.append(fuselage_obj)
    assign_material(fuselage_obj, mat_fuselage)

    # 2. Spinner + Propeller
    spinner_obj = add_cone(0, half_L + 0.2, 0, cowl_R * 0.4, 0.04, 0.4, name="Spinner")
    all_objects.append(spinner_obj)
    assign_material(spinner_obj, mat_cowling)

    propeller_objs = add_propeller(0, half_L + 0.4, 0, radius=prop_radius, blades=3, hub_radius=0.18, blade_width=0.4, blade_thickness=0.04, name="Propeller")
    for p_obj in propeller_objs:
        all_objects.append(p_obj)
        assign_material(p_obj, mat_propeller)

    # 3. Wings - Split into inner and outer for folding, plus hinge fairings
    wing_offset_y = 0.8 # Slightly forward of center
    wing_offset_z = -0.15 # Slightly below fuselage centerline
    
    half_span = W / 2
    inner_wing_span = half_span * 0.5 # Inner wing is roughly half the total half-span
    outer_wing_span = half_span * 0.5

    # Right Wing
    # Inner wing
    inner_wing_R = create_wing(root_chord=3.0, tip_chord=2.0, span=inner_wing_span, thickness=0.16,
                               sweep_angle=1.5, dihedral=3.0, segments=8, name="InnerWing_R",
                               base_x=0, base_y=wing_offset_y, base_z=wing_offset_z, side='right')
    all_objects.append(inner_wing_R)
    assign_material(inner_wing_R, mat_fuselage)

    # Calculate outer wing base position from inner wing tip
    inner_wing_tip_x_R = inner_wing_span 
    inner_wing_tip_y_R = inner_wing_span * math.tan(math.radians(1.5))
    inner_wing_tip_z_R = inner_wing_span * math.sin(math.radians(3.0))

    outer_wing_R = create_wing(root_chord=2.0, tip_chord=1.3, span=outer_wing_span, thickness=0.14,
                               sweep_angle=1.5, dihedral=3.0, segments=8, name="OuterWing_R",
                               base_x=inner_wing_tip_x_R, 
                               base_y=wing_offset_y + inner_wing_tip_y_R, 
                               base_z=wing_offset_z + inner_wing_tip_z_R, side='right')
    all_objects.append(outer_wing_R)
    assign_material(outer_wing_R, mat_fuselage)

    # Hinge fairing (simple cylinder)
    hinge_R = add_cyl(inner_wing_tip_x_R, wing_offset_y + inner_wing_tip_y_R, 
                      wing_offset_z + inner_wing_tip_z_R,
                      radius=0.15, depth=0.4, name="Hinge_R")
    hinge_R.rotation_euler = (0, math.pi/2, 0) # Rotate to align with Y axis
    all_objects.append(hinge_R)
    assign_material(hinge_R, mat_fuselage)

    # Left Wing
    inner_wing_L = create_wing(root_chord=3.0, tip_chord=2.0, span=inner_wing_span, thickness=0.16,
                               sweep_angle=1.5, dihedral=3.0, segments=8, name="InnerWing_L",
                               base_x=0, base_y=wing_offset_y, base_z=wing_offset_z, side='left')
    all_objects.append(inner_wing_L)
    assign_material(inner_wing_L, mat_fuselage)

    inner_wing_tip_x_L = -inner_wing_span 
    inner_wing_tip_y_L = inner_wing_span * math.tan(math.radians(1.5)) 
    inner_wing_tip_z_L = inner_wing_span * math.sin(math.radians(3.0)) 

    outer_wing_L = create_wing(root_chord=2.0, tip_chord=1.3, span=outer_wing_span, thickness=0.14,
                               sweep_angle=1.5, dihedral=3.0, segments=8, name="OuterWing_L",
                               base_x=inner_wing_tip_x_L, 
                               base_y=wing_offset_y + inner_wing_tip_y_L, 
                               base_z=wing_offset_z + inner_wing_tip_z_L, side='left')
    all_objects.append(outer_wing_L)
    assign_material(outer_wing_L, mat_fuselage)

    hinge_L = add_cyl(inner_wing_tip_x_L, wing_offset_y + inner_wing_tip_y_L, 
                      wing_offset_z + inner_wing_tip_z_L,
                      radius=0.15, depth=0.4, name="Hinge_L")
    hinge_L.rotation_euler = (0, math.pi/2, 0)
    all_objects.append(hinge_L)
    assign_material(hinge_L, mat_fuselage)

    # 4. Long greenhouse canopy (pilot + bombardier positions)
    canopy_y_pos = -0.5 # Center of canopy
    canopy_length = 2.5
    canopy_width = 0.7
    canopy_height = 0.5
    canopy_z_pos = max_R * 0.75 # Above fuselage
    
    canopy_obj = add_canopy(0, canopy_y_pos, canopy_z_pos, canopy_length, canopy_width, canopy_height, name="Canopy")
    all_objects.append(canopy_obj)
    assign_material(canopy_obj, mat_canopy)

    # 5. Dorsal turret behind canopy
    turret_y_pos = -2.2 # Aft of canopy
    turret_z_pos = max_R * 0.8 # Higher than fuselage top
    turret_base_radius = 0.45
    turret_dome_height = 0.35
    turret_gun_length = 0.8
    turret_gun_radius = 0.05

    # Turret base (dome)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=turret_base_radius, location=(0, turret_y_pos, turret_z_pos))
    turret_dome = bpy.context.active_object
    turret_dome.name = "DorsalTurret_Dome"
    # Cut off bottom half of sphere
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='DESELECT') # Deselect all first
    bpy.ops.mesh.select_all(action='SELECT')   # Select all verts
    bpy.ops.mesh.bisect(plane_co=(0, turret_y_pos, turret_z_pos), plane_no=(0, 0, -1), use_fill=False) # Cut below Z
    bpy.ops.mesh.select_all(action='DESELECT')
    # Select the lower part
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.objects.active = turret_dome
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_nonmanifold() # Select edges that are not part of 2 faces (the cut edge)
    bpy.ops.mesh.select_more() # Expand selection to faces attached to these edges
    bpy.ops.mesh.delete(type='VERT') # Delete lower verts
    bpy.ops.object.mode_set(mode='OBJECT')
    
    all_objects.append(turret_dome)
    assign_material(turret_dome, mat_fuselage)

    # Turret gun
    turret_gun = add_gun(0, turret_y_pos - turret_gun_length/2, turret_z_pos + turret_dome_height * 0.5, 
                         turret_gun_length, turret_gun_radius, rotation=(0, math.pi/2, 0), name="TurretGun")
    all_objects.append(turret_gun)
    assign_material(turret_gun, mat_gun)

    # 6. Torpedo slung externally under fuselage center
    torpedo_obj = add_torpedo(0, 0, -max_R * 0.9, length=4.5, radius=0.35, name="Torpedo")
    all_objects.append(torpedo_obj)
    assign_material(torpedo_obj, mat_ordnance)

    # 7. Tail surfaces
    tail_y = -half_L + 0.8 # Position forward from actual tail tip
    
    # Vertical stabilizer (tall fin)
    vert_stab = add_tail_surface(0, tail_y, 0.7, span=0.1, chord=2.0, thickness=0.08, vertical=True, name="VerticalStabilizer")
    vert_stab.scale = (1, 1, 1.5) # Make it taller
    all_objects.append(vert_stab)
    assign_material(vert_stab, mat_fuselage)

    # Horizontal stabilizers
    horiz_stab_span = 4.0 # Total span for horizontal tail
    horiz_stab_chord = 1.5
    horiz_stab_thickness = 0.05
    horiz_stab_z = 0.05 # Slightly above centerline
    
    horiz_stab_L = add_tail_surface(-horiz_stab_span/2, tail_y - 0.2, horiz_stab_z, 
                                    span=horiz_stab_span/2, chord=horiz_stab_chord, 
                                    thickness=horiz_stab_thickness, vertical=False, name="HorizontalStabilizer_L")
    horiz_stab_R = add_tail_surface(horiz_stab_span/2, tail_y - 0.2, horiz_stab_z, 
                                    span=horiz_stab_span/2, chord=horiz_stab_chord, 
                                    thickness=horiz_stab_thickness, vertical=False, name="HorizontalStabilizer_R")
    all_objects.extend([horiz_stab_L, horiz_stab_R])
    assign_material(horiz_stab_L, mat_fuselage)
    assign_material(horiz_stab_R, mat_fuselage)

    # 8. Landing Gear (simplified, fixed gear)
    gear_x_offset = inner_wing_span * 0.6
    gear_y_offset = wing_offset_y + 1.2
    gear_z_offset = -max_R - 0.2 # Below fuselage
    
    main_gear_L = add_landing_gear(-gear_x_offset, gear_y_offset, gear_z_offset, scale=1.0, name="MainGear_L")
    main_gear_R = add_landing_gear(gear_x_offset, gear_y_offset, gear_z_offset, scale=1.0, name="MainGear_R")
    
    all_objects.extend(main_gear_L)
    all_objects.extend(main_gear_R)
    for g_part in main_gear_L + main_gear_R:
        assign_material(g_part, mat_gear)

    # Tail wheel
    tail_wheel_y = -half_L + 0.2
    tail_wheel_z = -0.3
    tail_wheel_strut = add_cyl(0, tail_wheel_y + 0.1, tail_wheel_z + 0.15, 0.03, 0.3, name="TailWheelStrut")
    tail_wheel_strut.rotation_euler = (math.radians(60), 0, 0)
    tail_wheel = add_cyl(0, tail_wheel_y, tail_wheel_z, 0.1, 0.08, name="TailWheel")
    tail_wheel.rotation_euler = (0, math.pi/2, 0)
    all_objects.extend([tail_wheel_strut, tail_wheel])
    assign_material(tail_wheel_strut, mat_gear)
    assign_material(tail_wheel, mat_gear)

    # 9. Wing Guns (.50 cal MG)
    # Position on inner wing, closer to fuselage
    gun_x_pos = inner_wing_span * 0.6
    gun_y_pos = wing_offset_y + 1.0 # Forward on the wing
    gun_z_pos = wing_offset_z + 0.1 # Slightly above wing surface
    gun_length = 0.5
    gun_radius = 0.03
    
    wing_gun_R = add_gun(gun_x_pos, gun_y_pos, gun_z_pos, gun_length, gun_radius, name="WingGun_R")
    wing_gun_L = add_gun(-gun_x_pos, gun_y_pos, gun_z_pos, gun_length, gun_radius, name="WingGun_L")
    all_objects.extend([wing_gun_R, wing_gun_L])
    assign_material(wing_gun_R, mat_gun)
    assign_material(wing_gun_L, mat_gun)

    return all_objects

# --- Main Script Execution ---
if __name__ == "__main__":
    all_created_objects = build_torpedo_bomber()

    # Apply Subdivision Surface modifier and smooth shading to all objects
    for obj in all_created_objects:
        if obj and obj.type == 'MESH':
            # Add Subsurf modifier
            mod = obj.modifiers.new("Subsurf", 'SUBSURF')
            mod.levels = 1        # viewport
            mod.render_levels = 2  # render
            
            # Apply smooth shading
            bpy.context.view_layer.objects.active = obj
            obj.select_set(True)
            bpy.ops.object.shade_smooth()

    # Join all objects into a single mesh
    bpy.ops.object.select_all(action='DESELECT')
    # Filter out None objects before selecting
    valid_objects = [o for o in all_created_objects if o is not None]

    if not valid_objects:
        print("SCULPTOR_EXPORT_ERROR: No objects were created to export.")
    else:
        for o in valid_objects:
            o.select_set(True)
        
        bpy.context.view_layer.objects.active = valid_objects[0] # Make sure one is active for join
        bpy.ops.object.join()
        final_obj = bpy.context.active_object
        final_obj.name = "TBF_Avenger"

        # Apply all transforms (location, rotation, scale)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

        # UV unwrap
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
        bpy.ops.object.mode_set(mode='OBJECT')

        # Export GLB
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