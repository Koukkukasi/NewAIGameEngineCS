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
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
            # Blender 5.0 removed blend_method/shadow_method, but keeping try-except for compatibility
            try:
                mat.blend_method = 'BLEND'
                mat.shadow_method = 'HASHED'
            except AttributeError:
                pass 
    return mat

mat_fuselage = make_mat("Fuselage_Mat", (0.30, 0.33, 0.38), 0.4, 0.55) # Blue-grey
mat_cowling = make_mat("Cowling_Mat", (0.12, 0.12, 0.15), 0.7, 0.35) # Dark gunmetal
mat_canopy = make_mat("Canopy_Mat", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5) # Glass blue
mat_propeller = make_mat("Propeller_Mat", (0.08, 0.06, 0.04), 0.2, 0.70) # Dark wood
mat_gear = make_mat("Gear_Mat", (0.05, 0.05, 0.05), 0.3, 0.80) # Matt black
mat_ordnance = make_mat("Ordnance_Mat", (0.22, 0.25, 0.18), 0.2, 0.70) # Olive drab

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
            faces.append((a, b, c, d))
    # End caps
    tail_c = len(verts); verts.append((0, profile_points[0][0], 0))
    nose_c = len(verts); verts.append((0, profile_points[-1][0], 0))
    # Cap for tail
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((tail_c, si, sn)) 
    # Cap for nose
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((nose_c, (rings-1)*segments + sn, (rings-1)*segments + si)) 
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def create_wing_airfoil(root_chord, tip_chord, span, thickness=0.12,
                        sweep_angle=0, dihedral=0, segments=8, name="Wing",
                        location=(0,0,0), rotation=(0,0,0)):
    """Create a wing with NACA-style airfoil cross-section. Span extends along X axis."""
    bm = bmesh.new()
    
    n_profile = 16  # points around the airfoil
    
    def get_airfoil_points(c, t_ratio):
        points = []
        for j in range(n_profile // 2 + 1): # Upper half
            theta = math.radians(180 * j / (n_profile // 2))
            x_coord = c * (0.5 - 0.5 * math.cos(theta))
            z_coord = c * t_ratio * math.sin(theta) * 0.6 # Upper surface thickness factor
            points.append((x_coord, z_coord))
        for j in range(n_profile // 2 - 1, 0, -1): # Lower half
            theta = math.radians(180 * j / (n_profile // 2))
            x_coord = c * (0.5 - 0.5 * math.cos(theta))
            z_coord = -c * t_ratio * math.sin(theta) * 0.4 # Lower surface thickness factor
            points.append((x_coord, z_coord))
        return points 
    
    root_profile_pts = get_airfoil_points(root_chord, thickness)
    root_verts = []
    for px, pz in root_profile_pts:
        root_verts.append(bm.verts.new(Vector((0, px - root_chord/2, pz)))) # Wing along X, airfoil in YZ plane
    
    bmesh.ops.contextual_create(bm, geom=root_verts)
    root_face = bm.faces[0] if bm.faces else None

    if not root_face:
        print(f"Warning: Could not create root face for wing {name}. Skipping.")
        bm.free()
        return None

    last_geom = [root_face]
    for i in range(segments):
        t = (i + 1) / segments
        chord = root_chord + t * (tip_chord - root_chord)
        x_span = t * span
        y_sweep = t * span * math.tan(math.radians(sweep_angle))
        z_dih = t * span * math.sin(math.radians(dihedral))
        
        extruded = bmesh.ops.extrude_face_region(bm, geom=last_geom)
        new_verts = [v for v in extruded['geom'] if isinstance(v, bmesh.types.BMVert)]
        
        # Scale the new profile around its own median center
        scale_factor_y = chord / root_chord
        scale_factor_z = chord / root_chord 
        
        # Calculate median center of new_verts
        median_center = sum((v.co for v in new_verts), Vector()) / len(new_verts)
        
        # Scale and then translate
        bmesh.ops.scale(bm, verts=new_verts, vec=(1, scale_factor_y, scale_factor_z), space=Matrix.Translation(median_center))
        bmesh.ops.translate(bm, verts=new_verts, vec=(x_span - median_center.x, y_sweep - median_center.y, z_dih - median_center.z))
        
        last_geom = [f for f in extruded['geom'] if isinstance(f, bmesh.types.BMFace)]
    
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    
    obj.location = location
    obj.rotation_euler = rotation
    
    for p in mesh.polygons: p.use_smooth = True
    return obj

def add_cylinder(x, y, z, radius, depth, segments=16, name="Cylinder"):
    bpy.ops.mesh.primitive_cylinder_add(
        radius=radius, depth=depth,
        vertices=segments,
        location=(x, y, z)
    )
    obj = bpy.context.active_object
    obj.name = name
    return obj

def add_cone(x, y, z, radius1, radius2, depth, segments=16, name="Cone"):
    bpy.ops.mesh.primitive_cone_add(
        radius1=radius1, radius2=radius2, depth=depth,
        vertices=segments,
        location=(x, y, z)
    )
    obj = bpy.context.active_object
    obj.name = name
    return obj

def create_propeller(x, y, z, radius, blades=3, hub_radius=0.18, name="Propeller"):
    prop_obj = add_cylinder(x, y, z, hub_radius, 0.3, name=name + "_hub")
    
    for i in range(blades):
        angle = 2 * math.pi * i / blades
        blade_length = radius - hub_radius
        blade_width_root = hub_radius * 1.5
        blade_width_tip = blade_width_root * 0.4
        blade_thickness = 0.08
        
        bm = bmesh.new()
        verts = [
            (0, -blade_width_root/2, -blade_thickness/2),
            (0, blade_width_root/2, -blade_thickness/2),
            (0, blade_width_root/2, blade_thickness/2),
            (0, -blade_width_root/2, blade_thickness/2)
        ]
        
        face_verts = []
        for v_co in verts:
            face_verts.append(bm.verts.new(Vector(v_co)))
        bm.faces.new(face_verts)
        
        geom = bmesh.ops.extrude_face_region(bm, geom=bm.faces[:])
        
        tip_face = [f for f in geom['geom'] if isinstance(f, bmesh.types.BMFace)][0]
        bmesh.ops.translate(bm, verts=tip_face.verts, vec=(0, blade_length, 0))
        bmesh.ops.scale(bm, verts=tip_face.verts, vec=(1, blade_width_tip/blade_width_root, blade_width_tip/blade_width_root), space=Matrix.Translation(tip_face.calc_center_median()))
        
        for v in bm.verts:
            v.co.x += v.co.y * 0.05 * (1 - (v.co.y / blade_length)) 
            v.co.z += v.co.y * 0.02 
            
        mesh = bpy.data.meshes.new(f"{name}_blade_{i}")
        bm.to_mesh(mesh)
        bm.free()
        
        blade_obj = bpy.data.objects.new(f"{name}_blade_{i}", mesh)
        bpy.context.collection.objects.link(blade_obj)
        
        blade_obj.location = (x, y, z) # Blades initially at origin, then parented
        blade_obj.rotation_euler = (math.pi/2, 0, angle) # Rotate around Y (length) axis, then Z for blade angle
        
        blade_obj.parent = prop_obj
        blade_obj.matrix_parent_inverse = prop_obj.matrix_world.inverted()
        
    return prop_obj

def create_canopy(x, y, z, length, width, height, name="Canopy"):
    bm = bmesh.new()
    
    verts = []
    verts.append(bm.verts.new(Vector((-width/2, -length/2, 0))))
    verts.append(bm.verts.new(Vector((width/2, -length/2, 0))))
    verts.append(bm.verts.new(Vector((width/2, length/2, 0))))
    verts.append(bm.verts.new(Vector((-width/2, length/2, 0))))
    
    face = bm.faces.new(verts)
    
    geom = bmesh.ops.extrude_face_region(bm, geom=[face])
    top_verts = [v for v in geom['geom'] if isinstance(v, bmesh.types.BMVert)]
    
    bmesh.ops.translate(bm, verts=top_verts, vec=(0, 0, height))
    bmesh.ops.scale(bm, verts=top_verts, vec=(0.8, 0.9, 1.0)) 
    
    for v in top_verts:
        v.co.z += math.sin((v.co.y + length/2) / length * math.pi) * 0.1 
    
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    
    obj.location = (x, y, z)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def create_torpedo(x, y, z, length, radius, name="Torpedo"):
    profile = [
        (-length/2, radius * 0.1), 
        (-length/2 + length*0.1, radius * 0.8),
        (-length/2 + length*0.2, radius), 
        (length/2 - length*0.2, radius),
        (length/2 - length*0.1, radius * 0.8),
        (length/2, radius * 0.1) 
    ]
        
    obj = create_lathe_body(profile, segments=16, name=name)
    obj.location = (x, y, z)
    return obj

def create_dorsal_turret(x, y, z, base_radius, gun_length, name="DorsalTurret"):
    turret_base_obj = add_cylinder(x, y, z, base_radius, base_radius * 0.8, segments=16, name=name + "_base")
    turret_base_obj.rotation_euler = (math.pi/2, 0, 0) 
    turret_base_obj.location.z += base_radius * 0.4 
    
    gun_obj = add_cylinder(x, y + gun_length/2, z + base_radius * 0.8, 0.08, gun_length, segments=8, name=name + "_gun")
    gun_obj.parent = turret_base_obj
    gun_obj.matrix_parent_inverse = turret_base_obj.matrix_world.inverted()
    
    bpy.ops.mesh.primitive_uv_sphere_add(radius=base_radius * 1.1, segments=16, ring_count=8, location=(x, y, z + base_radius * 0.8))
    turret_dome_obj = bpy.context.active_object
    turret_dome_obj.name = name + "_dome"
    
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='DESELECT')
    bpy.ops.mesh.select_mode(type='VERT')
    
    bm = bmesh.from_edit_mesh(turret_dome_obj.data)
    verts_to_delete = [v for v in bm.verts if v.co.z < (z + base_radius * 0.8)]
    for v in verts_to_delete:
        v.select = True
    bmesh.update_edit_mesh(turret_dome_obj.data)
    bpy.ops.mesh.delete(type='VERTS')
    
    bpy.ops.object.mode_set(mode='OBJECT')
    
    turret_dome_obj.parent = turret_base_obj
    turret_dome_obj.matrix_parent_inverse = turret_base_obj.matrix_world.inverted()
    
    assign_material(turret_dome_obj, mat_canopy)
    
    return turret_base_obj

def create_landing_gear(x, y, z, scale_factor=1.0, name="LandingGear"):
    gear_parts = []
    
    main_strut = add_cylinder(x, y, z, 0.08 * scale_factor, 1.2 * scale_factor, name=name + "_main_strut")
    main_strut.rotation_euler = (math.pi/2, 0, 0) 
    main_strut.location.y += 0.6 * scale_factor
    main_strut.location.z -= 0.6 * scale_factor
    gear_parts.append(main_strut)
    
    bpy.ops.mesh.primitive_cylinder_add(
        radius=0.4 * scale_factor, depth=0.2 * scale_factor,
        vertices=16,
        location=(x, y + 0.6 * scale_factor, z - 1.2 * scale_factor)
    )
    wheel = bpy.context.active_object
    wheel.name = name + "_wheel"
    wheel.rotation_euler = (0, math.pi/2, 0) 
    gear_parts.append(wheel)
    
    hub = add_cylinder(x, y + 0.6 * scale_factor, z - 1.2 * scale_factor, 0.15 * scale_factor, 0.25 * scale_factor, name=name + "_hub")
    hub.rotation_euler = (0, math.pi/2, 0)
    gear_parts.append(hub)
    
    for part in gear_parts[1:]:
        part.parent = main_strut
        part.matrix_parent_inverse = main_strut.matrix_world.inverted()
        
    return main_strut

def create_tail_wheel(x, y, z, scale_factor=1.0, name="TailWheel"):
    gear_parts = []
    
    strut = add_cylinder(x, y, z, 0.05 * scale_factor, 0.5 * scale_factor, name=name + "_strut")
    strut.rotation_euler = (math.pi/2, 0, 0)
    strut.location.y += 0.25 * scale_factor
    strut.location.z -= 0.25 * scale_factor
    gear_parts.append(strut)
    
    bpy.ops.mesh.primitive_cylinder_add(
        radius=0.15 * scale_factor, depth=0.1 * scale_factor,
        vertices=12,
        location=(x, y + 0.25 * scale_factor, z - 0.5 * scale_factor)
    )
    wheel = bpy.context.active_object
    wheel.name = name + "_wheel"
    wheel.rotation_euler = (0, math.pi/2, 0)
    gear_parts.append(wheel)
    
    for part in gear_parts[1:]:
        part.parent = strut
        part.matrix_parent_inverse = strut.matrix_world.inverted()
        
    return strut

def assign_material(obj, mat):
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)
        
# --- Build Model ---
all_objects = []

# Dimensions
L = 12.48 # Length
W = 16.51 # Wingspan
H = 4.7   # Height (approx, from blueprint)
cowl_R = 0.78 # Engine cowl radius
max_R = 1.05 # Max fuselage radius (deep "pregnant" body)
prop_D = 3.89 # Propeller diameter

half_L = L / 2
half_W = W / 2

# 1. Fuselage (main body and "pregnant" torpedo bay)
fuselage_profile = [
    (-half_L, 0.10), # Tail tip
    (-half_L + 0.8, 0.40), # Tail base
    (-half_L + 2.5, max_R * 0.70), # Mid-tail
    (-half_L + 4.0, max_R * 0.95), # Start of torpedo bay bulge
    (0, max_R), # Center of torpedo bay (widest point)
    (half_L - 4.5, max_R * 0.90), # End of torpedo bay
    (half_L - 2.5, max_R * 0.75), # Taper towards cockpit
    (half_L - 1.0, max_R * 0.65), # Cockpit area
    (half_L - 0.5, cowl_R * 1.05), # Transition to cowl
    (half_L - 0.1, cowl_R * 1.0), # Cowling start
    (half_L + 0.1, cowl_R * 0.9) # Cowling end / spinner base
]
fuselage_obj = create_lathe_body(fuselage_profile, segments=32, name="Fuselage")
assign_material(fuselage_obj, mat_fuselage)
all_objects.append(fuselage_obj)

# 2. Engine Cowling (separate object for material)
cowling_profile = [
    (half_L - 0.5, cowl_R * 1.05),
    (half_L - 0.1, cowl_R * 1.0),
    (half_L + 0.1, cowl_R * 0.9)
]
cowling_obj = create_lathe_body(cowling_profile, segments=32, name="EngineCowling")
assign_material(cowling_obj, mat_cowling)
all_objects.append(cowling_obj)


# 3. Spinner
spinner_obj = add_cone(0, half_L + 0.3, 0, cowl_R * 0.6, 0.04, 0.6, name="Spinner")
assign_material(spinner_obj, mat_cowling)
all_objects.append(spinner_obj)

# 4. Propeller
propeller_obj = create_propeller(0, half_L + 0.5, 0, radius=prop_D/2, blades=3, hub_radius=0.18, name="Propeller")
assign_material(propeller_obj, mat_propeller)
all_objects.append(propeller_obj) # Add the hub (parent) to all_objects

# 5. Wings (main wings, folding wing hinges)
wing_root_chord = 3.5 
wing_tip_chord = 1.6
wing_thickness_ratio = 0.16 
wing_segments = 10
wing_dihedral = 3.0 
wing_sweep = 1.5 

# Inner wing panel (extends from fuselage to hinge line)
inner_wing_span = half_W * 0.8 
inner_wing_obj = create_wing_airfoil(
    root_chord=wing_root_chord, tip_chord=wing_root_chord + (wing_tip_chord - wing_root_chord) * (inner_wing_span / half_W),
    span=inner_wing_span, thickness=wing_thickness_ratio,
    sweep_angle=wing_sweep, dihedral=wing_dihedral,
    segments=wing_segments, name="Wing_Inner",
    location=(0, 0.5, -0.15) # Root at X=0, Y=0.5 (back from nose), Z=-0.15 (below fuselage center)
)
assign_material(inner_wing_obj, mat_fuselage)
all_objects.append(inner_wing_obj)

# Add Mirror modifier to the inner wing (creates both left and right inner panels)
mirror_mod_inner = inner_wing_obj.modifiers.new("Mirror_Inner", 'MIRROR')
mirror_mod_inner.use_axis = (True, False, False)
mirror_mod_inner.mirror_object = fuselage_obj 

# Outer folding wing panel (extends from hinge line to tip)
outer_wing_span = half_W * 0.2 
outer_wing_root_chord = wing_root_chord + (wing_tip_chord - wing_root_chord) * (inner_wing_span / half_W) 
outer_wing_tip_chord = wing_tip_chord

# Calculate location for outer wing panel, starting from the end of the inner wing
outer_wing_loc_x = inner_wing_span
outer_wing_loc_y = 0.5 + inner_wing_span * math.tan(math.radians(wing_sweep))
outer_wing_loc_z = -0.15 + inner_wing_span * math.sin(math.radians(wing_dihedral))

outer_wing_obj = create_wing_airfoil(
    root_chord=outer_wing_root_chord, tip_chord=outer_wing_tip_chord,
    span=outer_wing_span, thickness=wing_thickness_ratio,
    sweep_angle=wing_sweep, dihedral=wing_dihedral,
    segments=3, name="Wing_Outer",
    location=(outer_wing_loc_x, outer_wing_loc_y, outer_wing_loc_z) 
)
assign_material(outer_wing_obj, mat_fuselage)
all_objects.append(outer_wing_obj)

# Add Mirror modifier to the outer wing (creates both left and right outer panels)
mirror_mod_outer = outer_wing_obj.modifiers.new("Mirror_Outer", 'MIRROR')
mirror_mod_outer.use_axis = (True, False, False)
mirror_mod_outer.mirror_object = fuselage_obj

# Folding wing hinge fairings (simple boxes/cylinders)
hinge_length = 0.4
hinge_width = 0.2
hinge_height = 0.15
# Position at the junction of inner and outer wings
hinge_x_pos = inner_wing_span
hinge_y_pos = outer_wing_loc_y # Same Y as the start of outer wing
hinge_z_pos = outer_wing_loc_z + hinge_height/2 # Slightly above wing surface

bpy.ops.mesh.primitive_cube_add(size=1.0, location=(hinge_x_pos, hinge_y_pos, hinge_z_pos))
hinge_obj = bpy.context.active_object
hinge_obj.name = "Wing_Hinge"
hinge_obj.scale = (hinge_width, hinge_length, hinge_height)
assign_material(hinge_obj, mat_cowling) 
all_objects.append(hinge_obj)

# Add Mirror modifier to the hinge (creates both left and right hinges)
mirror_mod_hinge = hinge_obj.modifiers.new("Mirror_Hinge", 'MIRROR')
mirror_mod_hinge.use_axis = (True, False, False)
mirror_mod_hinge.mirror_object = fuselage_obj


# 6. Long Greenhouse Canopy (pilot + bombardier)
canopy_y_pos = half_L - 2.5 
canopy_z_pos = max_R * 0.65 
canopy_length = 2.5 
canopy_width = 0.8
canopy_height = 0.55
canopy_obj = create_canopy(0, canopy_y_pos, canopy_z_pos, canopy_length, canopy_width, canopy_height, name="Canopy")
assign_material(canopy_obj, mat_canopy)
all_objects.append(canopy_obj)


# 7. BIG Dorsal Turret (unique identifying feature)
turret_y_pos = -half_L + 3.0 
turret_z_pos = max_R * 0.8 
turret_base_radius = 0.6
turret_gun_length = 1.0
dorsal_turret_obj = create_dorsal_turret(0, turret_y_pos, turret_z_pos, turret_base_radius, turret_gun_length, name="DorsalTurret")
assign_material(dorsal_turret_obj.children[0], mat_cowling) # Gun
assign_material(dorsal_turret_obj, mat_cowling) # Base
all_objects.append(dorsal_turret_obj)


# 8. Torpedo slung externally under fuselage center
torpedo_length = 4.5
torpedo_radius = 0.3
torpedo_y_pos = -0.5 
torpedo_z_pos = -max_R - 0.25 
torpedo_obj = create_torpedo(0, torpedo_y_pos, torpedo_z_pos, torpedo_length, torpedo_radius, name="Torpedo")
assign_material(torpedo_obj, mat_ordnance)
all_objects.append(torpedo_obj)


# 9. Tall Vertical Tail Fin
tail_y_pos = -half_L + 0.8 
tail_z_pos = 0.0 
vertical_tail_root_chord = 1.8
vertical_tail_tip_chord = 0.7
vertical_tail_span = H * 0.8 
vertical_tail_thickness = 0.08

vertical_tail_obj = create_wing_airfoil(
    root_chord=vertical_tail_root_chord, tip_chord=vertical_tail_tip_chord,
    span=vertical_tail_span, thickness=vertical_tail_thickness,
    segments=5, name="VerticalTail",
    location=(0, tail_y_pos, tail_z_pos + vertical_tail_span/2), 
    rotation=(0, math.pi/2, 0) 
)
assign_material(vertical_tail_obj, mat_fuselage)
all_objects.append(vertical_tail_obj)


# 10. Horizontal Stabilizers
horizontal_tail_root_chord = 1.5
horizontal_tail_tip_chord = 0.8
horizontal_tail_span = 4.0 
horizontal_tail_thickness = 0.06
horizontal_tail_y_pos = -half_L + 1.2 
horizontal_tail_z_pos = 0.1 

# One half of the horizontal stabilizer
horiz_tail_half_obj = create_wing_airfoil(
    root_chord=horizontal_tail_root_chord, tip_chord=horizontal_tail_tip_chord,
    span=horizontal_tail_span/2, thickness=horizontal_tail_thickness,
    segments=5, name="HorizontalTail_Half",
    location=(0, horizontal_tail_y_pos, horizontal_tail_z_pos) 
)
assign_material(horiz_tail_half_obj, mat_fuselage)
all_objects.append(horiz_tail_half_obj)

# Add Mirror modifier to create the full horizontal stabilizer
mirror_mod_horiz = horiz_tail_half_obj.modifiers.new("Mirror_HorizontalTail", 'MIRROR')
mirror_mod_horiz.use_axis = (True, False, False)
mirror_mod_horiz.mirror_object = fuselage_obj


# 11. Landing Gear (Main and Tail)
gear_x_offset = half_W * 0.4 
gear_y_pos = 0.5 
gear_z_pos = -max_R * 0.8 
gear_scale = 1.0 

# Right main landing gear
right_main_gear = create_landing_gear(gear_x_offset, gear_y_pos, gear_z_pos, scale_factor=gear_scale, name="MainGear_Right")
assign_material(right_main_gear, mat_gear)
all_objects.append(right_main_gear)

# Left main landing gear
left_main_gear = create_landing_gear(-gear_x_offset, gear_y_pos, gear_z_pos, scale_factor=gear_scale, name="MainGear_Left")
assign_material(left_main_gear, mat_gear)
all_objects.append(left_main_gear)

# Tail wheel
tail_wheel_y_pos = -half_L + 0.1 
tail_wheel_z_pos = -0.5 
tail_wheel_scale = 0.8
tail_wheel_obj = create_tail_wheel(0, tail_wheel_y_pos, tail_wheel_z_pos, scale_factor=tail_wheel_scale, name="TailWheel")
assign_material(tail_wheel_obj, mat_gear)
all_objects.append(tail_wheel_obj)


# --- Join & Finalize ---
bpy.ops.object.select_all(action='DESELECT')

final_objects_to_join = []
for obj in all_objects:
    if obj:
        final_objects_to_join.append(obj)
        if obj.children:
            for child in obj.children:
                final_objects_to_join.append(child)

final_objects_to_join = list(set([o for o in final_objects_to_join if o is not None]))

if not final_objects_to_join:
    print("No objects to join. Exiting.")
else:
    for o in final_objects_to_join:
        o.select_set(True)
    
    bpy.context.view_layer.objects.active = final_objects_to_join[0]

    bpy.ops.object.join()
    final = bpy.context.active_object
    final.name = "TBF_Avenger"

    # Apply Subdivision Surface modifier
    mod = final.modifiers.new("Subsurf", 'SUBSURF')
    mod.levels = 1        # viewport
    mod.render_levels = 2  # render
    bpy.context.view_layer.objects.active = final
    bpy.ops.object.modifier_apply(modifier="Subsurf")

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
    final.select_set(True)
    bpy.context.view_layer.objects.active = final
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
    print(f"VERTICES: {len(final.data.vertices)}")
    print(f"FACES: {len(final.data.polygons)}")
    print(f"MATERIALS: {len(final.data.materials)}")