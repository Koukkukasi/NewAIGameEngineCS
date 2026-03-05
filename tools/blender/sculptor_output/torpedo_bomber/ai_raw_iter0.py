import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# Define the output path for the GLB file
OUTPUT_PATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_torpedo_bomber_v8.glb"

# --- Clear Scene ---
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for m in bpy.data.meshes:
        if m.users == 0: bpy.data.meshes.remove(m)
    for m in bpy.data.materials:
        if m.users == 0: bpy.data.materials.remove(m)
    for c in bpy.data.collections:
        if c.name != 'Scene Collection':
            bpy.data.collections.remove(c)

# --- Material Creation ---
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
                mat.blend_method = 'BLEND'
                mat.shadow_method = 'HASHED'
            except AttributeError:
                pass # Blender 5.0+ removed these properties
    return mat

def assign_material(obj, mat):
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)

# --- General Mesh Creation Helpers ---

def create_lathe_body(profile_points, segments=24, name="Body"):
    """
    profile_points: list of (y, radius) tuples from tail to nose.
    Creates a body of revolution around the Y axis.
    """
    verts = []
    faces = []
    rings = len(profile_points)
    for y_pos, r in profile_points:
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
    tail_c = len(verts); verts.append((0, profile_points[0][0], 0))
    nose_c = len(verts); verts.append((0, profile_points[-1][0], 0))
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((tail_c, sn, si))
        faces.append((nose_c, (rings-1)*segments + si, (rings-1)*segments + sn))
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj

def create_wing(root_chord, tip_chord, span, thickness=0.12,
                sweep_angle=0, dihedral=0, segments=8, name="Wing", side='right'):
    """Create a wing with NACA-style airfoil cross-section. Span is along X, chord along Y, thickness along Z."""
    bm = bmesh.new()
    n_profile = 16 # points around the airfoil for better smoothness
    
    for i in range(segments + 1):
        t = i / segments
        chord = root_chord + t * (tip_chord - root_chord)
        chord = max(chord, 0.01) # Ensure positive chord
        
        x_span = t * span
        y_sweep = t * span * math.tan(math.radians(sweep_angle))
        z_dih = t * span * math.sin(math.radians(dihedral))
        th = chord * thickness
        
        section_verts = []
        for j in range(n_profile):
            angle = 2 * math.pi * j / n_profile
            px_local = chord * (0.5 - 0.5 * math.cos(angle)) # From 0 to chord
            
            # Simplified symmetrical airfoil thickness distribution (max thickness at 30% chord)
            x_norm = px_local / chord
            
            # Create a more realistic airfoil shape: thicker near LE, tapers to TE
            if x_norm <= 0.3:
                pz_local = th * math.sqrt(x_norm) * (1 - x_norm) * 2.0 # Blunter nose, higher peak
            else:
                pz_local = th * (1 - x_norm) * 1.5 # Tapered tail
            
            # Make it slightly asymmetric for upper/lower surface
            if j < n_profile / 2: # Upper surface
                 pz_local *= 1.1 # Slightly more curved on top
            else: # Lower surface
                pz_local *= 0.9 # Slightly flatter on bottom
            
            # Adjust to place leading edge at (0,0,0) of local chord
            section_verts.append(bm.verts.new((px_local - chord * 0.2, pz_local))) # (Y-chord, Z-thickness)
        
        # Add these vertices to the bmesh, converting local (Y,Z) to global (X,Y,Z)
        # Span is along X, chord along Y, thickness along Z.
        for v_local_y, v_local_z in section_verts:
            x_coord = x_span * (1 if side == 'right' else -1) # X-position along span
            y_coord = y_sweep + v_local_y # Y-position along chord
            z_coord = z_dih + v_local_z # Z-position for thickness
            bm.verts.new((x_coord, y_coord, z_coord))
        
        bm.verts.ensure_lookup_table()
        
        if i > 0:
            for j in range(n_profile):
                prev_idx = (i - 1) * n_profile + j
                curr_idx = i * n_profile + j
                prev_next_idx = (i - 1) * n_profile + (j + 1) % n_profile
                curr_next_idx = i * n_profile + (j + 1) % n_profile
                
                try:
                    bm.faces.new((bm.verts[prev_idx], bm.verts[curr_idx], 
                                  bm.verts[curr_next_idx], bm.verts[prev_next_idx]))
                except ValueError:
                    pass # Face already exists or invalid verts, ignore
    
    # Cap the ends (root and tip)
    bmesh.ops.contextual_create(bm, geom=bm.verts[:n_profile]) # Root cap
    bmesh.ops.contextual_create(bm, geom=bm.verts[(segments * n_profile):]) # Tip cap

    bm.normal_update()
    
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj

def create_propeller(x, y, z, radius=1.9, blades=3, hub_radius=0.18, blade_width=0.4, name="Propeller"):
    """Creates a propeller with blades."""
    prop_objects = []

    # Hub
    bpy.ops.mesh.primitive_cylinder_add(
        radius=hub_radius, depth=hub_radius * 1.5,
        location=(x, y, z),
        calc_uvs=True, enter_editmode=False
    )
    hub = bpy.context.active_object
    hub.name = name + "_Hub"
    prop_objects.append(hub)

    # Blades
    for i in range(blades):
        bm = bmesh.new()
        
        # Create a simple blade profile as a quad for initial shape
        verts = [
            bm.verts.new((0, hub_radius, 0)),
            bm.verts.new((blade_width/2 * 0.8, hub_radius, 0)),
            bm.verts.new((blade_width/2, radius, 0.02)),
            bm.verts.new((-blade_width/2, radius, 0.02)),
            bm.verts.new((-blade_width/2 * 0.8, hub_radius, 0))
        ]
        
        # Create a face from these vertices
        face = bm.faces.new(verts)
        
        # Extrude to give thickness
        ret = bmesh.ops.extrude_face_region(bm, geom=[face])
        
        # Select all new verts and scale them slightly for a tapered profile
        new_verts = [v for v in ret['geom'] if isinstance(v, bmesh.types.BMVert)]
        bmesh.ops.scale(bm, verts=new_verts, vec=(0.9, 1.0, 0.9)) # Taper thickness
        
        # Apply rotation for blade pitch
        # Rotate around the blade's local Y-axis (longitudinal)
        bmesh.ops.rotate(bm, verts=bm.verts, cent=(0,0,0), matrix=Matrix.Rotation(math.radians(10), 4, 'Y'))
        
        mesh = bpy.data.meshes.new(name + f"_Blade_{i}")
        bm.to_mesh(mesh)
        bm.free()
        
        blade_obj = bpy.data.objects.new(name + f"_Blade_{i}", mesh)
        bpy.context.collection.objects.link(blade_obj)
        
        # Position relative to hub and rotate around it
        blade_obj.location = Vector((x, y, z))
        angle = 2 * math.pi * i / blades
        blade_obj.rotation_euler.y = angle # Rotate around the hub (Y-axis)
        
        # Add a subdivision surface modifier for smoothness
        subsurf_mod = blade_obj.modifiers.new(name="Subsurf", type='SUBSURF')
        subsurf_mod.levels = 1
        subsurf_mod.render_levels = 2
        
        prop_objects.append(blade_obj)
    
    return prop_objects # Return list of hub + blades

def create_canopy(x, y, z, length, width, height, name="Canopy"):
    """Creates a greenhouse-style canopy using a deformed cube."""
    bpy.ops.mesh.primitive_cube_add(
        size=1.0, enter_editmode=False, align='WORLD',
        location=(x, y, z + height/2) # Center Z at base
    )
    obj = bpy.context.active_object
    obj.scale = (width, length, height)
    obj.name = name
    
    # Apply scale before entering edit mode for consistent vertex coords
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)

    bpy.ops.object.mode_set(mode='EDIT')
    bm = bmesh.from_edit_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    
    # Select top edges/verts and scale slightly to give a rounded/tapered top
    top_verts = [v for v in bm.verts if v.co.z > 0.4] # Local Z (after scale applied, 0.5 is top)
    bmesh.ops.scale(bm, verts=top_verts, vec=(0.8, 0.9, 1.0))
    bmesh.ops.translate(bm, verts=top_verts, vec=(0, 0.05, 0.1)) # Slight curve
    
    # Bevel top edges for smoother rounding
    # Find edges on the top perimeter
    top_edges = [e for e in bm.edges if all(v.co.z > 0.4 for v in e.verts)]
    if top_edges:
        try:
            bmesh.ops.bevel(bm, geom=top_edges, segments=2, width=0.1, profile=0.5)
        except RuntimeError: # No intersecting edges
            pass

    bmesh.update_edit_mesh(obj.data)
    bpy.ops.object.mode_set(mode='OBJECT')
    
    return obj

def add_capsule(x, y, z, length, radius, segs=16, name="Capsule"):
    """Creates a capsule shape (cylinder with hemispherical ends) using bmesh."""
    bm = bmesh.new()
    
    # Create cylinder part
    bmesh.ops.create_cylinder(bm, cap_ends=True, radius=radius, depth=length, segments=segs)
    
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    
    # Get the end cap faces
    cap_faces = []
    for f in bm.faces:
        if f.normal.dot(Vector((0,0,1))) > 0.9 or f.normal.dot(Vector((0,0,-1))) < -0.9:
            cap_faces.append(f)
    
    for f in cap_faces:
        # Extrude the face
        ret = bmesh.ops.extrude_face_region(bm, geom=[f])
        extruded_verts = [v for v in ret['geom'] if isinstance(v, bmesh.types.BMVert)]
        
        # Scale to a point
        bmesh.ops.scale(bm, verts=extruded_verts, vec=(0.001, 0.001, 0.001))
        
        # Move slightly outwards to form a cap (the extrusion already moves it)
        if f.normal.dot(Vector((0,0,1))) > 0.9: # Top cap
            bmesh.ops.translate(bm, verts=extruded_verts, vec=(0, 0, radius * 0.5)) # Adjust for sphere-like cap
        else: # Bottom cap
            bmesh.ops.translate(bm, verts=extruded_verts, vec=(0, 0, -radius * 0.5))
        
        bmesh.ops.remove_doubles(bm, verts=extruded_verts, dist=0.01) # Merge at center
    
    # Cylinder is created along Z. Rotate to align with Y-axis
    bmesh.ops.rotate(bm, verts=bm.verts, cent=(0,0,0), matrix=Matrix.Rotation(math.radians(90), 4, 'X'))
    bmesh.ops.translate(bm, verts=bm.verts, vec=(x, y, z))
    
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj

def add_cylinder(x, y, z, radius, height, segments=16, name="Cylinder"):
    bpy.ops.mesh.primitive_cylinder_add(
        radius=radius, depth=height,
        location=(x, y, z),
        vertices=segments,
        calc_uvs=True, enter_editmode=False
    )
    obj = bpy.context.active_object
    obj.name = name
    return obj

def add_cone(x, y, z, radius1, radius2, height, segments=16, name="Cone"):
    bpy.ops.mesh.primitive_cone_add(
        radius1=radius1, radius2=radius2, depth=height,
        location=(x, y, z),
        vertices=segments,
        calc_uvs=True, enter_editmode=False
    )
    obj = bpy.context.active_object
    obj.name = name
    return obj

def add_sphere(x, y, z, radius, segments=16, rings=8, name="Sphere"):
    bpy.ops.mesh.primitive_uv_sphere_add(
        radius=radius,
        segments=segments,
        ring_count=rings,
        location=(x, y, z),
        calc_uvs=True, enter_editmode=False
    )
    obj = bpy.context.active_object
    obj.name = name
    return obj

# --- Main Aircraft Build Function ---
def build_tbf_avenger():
    clear_scene()
    all_objects = []

    # --- Materials ---
    mat_fuselage = make_mat("Fuselage", (0.30, 0.33, 0.38), 0.4, 0.55) # Blue-grey
    mat_cowling = make_mat("Cowling", (0.12, 0.12, 0.15), 0.7, 0.35) # Dark gunmetal
    mat_canopy = make_mat("Canopy", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5) # Glass blue
    mat_prop = make_mat("Propeller", (0.08, 0.06, 0.04), 0.2, 0.70) # Dark wood
    mat_prop_tip = make_mat("Propeller_Tip", (0.80, 0.70, 0.10), 0.1, 0.50) # Yellow tip
    mat_ordnance = make_mat("Ordnance", (0.22, 0.25, 0.18), 0.2, 0.70) # Olive drab
    mat_gear = make_mat("Landing_Gear", (0.05, 0.05, 0.05), 0.3, 0.80) # Matt black
    mat_turret_gun = make_mat("Turret_Gun", (0.15, 0.15, 0.18), 0.8, 0.25) # Metal gun

    # --- Dimensions ---
    L = 12.48 # Length
    W = 16.51 # Wingspan
    H = 4.7   # Height (total height including fin)
    engine_D = 1.38 # Engine diameter
    prop_D = 3.89   # Propeller diameter
    max_fuselage_R = 1.05 # Max fuselage radius (for lathe body this is x and z radius)
    cowling_R = engine_D / 2 # 0.69m

    half_L = L / 2 # Half length for Y coordinates
    
    # --- 1. Fuselage (Deep "pregnant" body) ---
    # Profile points from tail to nose (Y, Radius)
    # Adjusting profile to emphasize the deep belly and overall chunky shape
    fuselage_profile = [
        (-half_L, 0.10),                      # Tail end
        (-half_L + 1.0, max_fuselage_R * 0.3),
        (-half_L + 2.5, max_fuselage_R * 0.8),
        (-half_L + 4.0, max_fuselage_R * 0.95), # Start of wider section
        (0.0, max_fuselage_R),                # Widest point, torpedo bay center
        (half_L - 4.0, max_fuselage_R * 0.95), # End of wider section
        (half_L - 2.0, cowling_R * 1.2),      # Taper to cowling base
        (half_L - 0.5, cowling_R * 1.05),     # Near cowling front
        (half_L, cowling_R * 0.95)            # Cowling front (slightly tapered)
    ]
    fuselage_obj = create_lathe_body(fuselage_profile, segments=32, name="Fuselage")
    all_objects.append(fuselage_obj)
    assign_material(fuselage_obj, mat_fuselage)

    # --- 2. Engine Cowling & Propeller ---
    # A separate cylinder for the main cowling structure
    cowling_length = 1.5
    cowling_obj = add_cylinder(0, half_L + cowling_length/2 - 0.2, 0, cowling_R, cowling_length, segments=32, name="Engine_Cowling")
    all_objects.append(cowling_obj)
    assign_material(cowling_obj, mat_cowling)

    # Spinner
    spinner_length = 0.5
    spinner_obj = add_cone(0, half_L + cowling_length - 0.2 + spinner_length/2 - 0.1, 0, cowling_R * 0.8, 0.05, spinner_length, segments=24, name="Propeller_Spinner")
    all_objects.append(spinner_obj)
    assign_material(spinner_obj, mat_cowling)

    # Propeller
    prop_radius = prop_D / 2
    prop_y_pos = half_L + cowling_length - 0.2 + spinner_length - 0.1 # Position slightly in front of spinner
    prop_parts = create_propeller(0, prop_y_pos, 0, radius=prop_radius, blades=3, hub_radius=cowling_R * 0.2, blade_width=0.6, name="Propeller")
    for part in prop_parts:
        all_objects.append(part)
        assign_material(part, mat_prop) # Apply dark wood to all blades and hub for simplicity


    # --- 3. Main Wings (Folding Wings) ---
    wing_root_chord = 3.5 # Generous chord for a torpedo bomber
    wing_tip_chord = 1.5
    wing_thickness_ratio = 0.15 # 15% thickness
    wing_sweep = 3.0 # Slight sweep back
    wing_dihedral = 4.0 # Positive dihedral

    # Inner wing panel
    inner_span_ratio = 0.6 # Inner wing is 60% of half-span
    inner_half_span = (W / 2) * inner_span_ratio
    outer_half_span = (W / 2) * (1 - inner_span_ratio)

    # Calculate chord at hinge point (linear taper)
    hinge_chord = wing_root_chord + inner_span_ratio * (wing_tip_chord - wing_root_chord)
    
    for side_str, sign in [('right', 1), ('left', -1)]:
        # Inner wing
        inner_wing_obj = create_wing(
            root_chord=wing_root_chord,
            tip_chord=hinge_chord, # Tapers to hinge chord
            span=inner_half_span,
            thickness=wing_thickness_ratio,
            sweep_angle=wing_sweep,
            dihedral=wing_dihedral,
            segments=8,
            name=f"Inner_Wing_{side_str}",
            side=side_str
        )
        # Position the inner wing root at the correct Y on the fuselage
        inner_wing_obj.location = Vector((0, -0.2, 0.05)) # Adjust Y position to be slightly back from fuselage center and Z for mounting
        all_objects.append(inner_wing_obj)
        assign_material(inner_wing_obj, mat_fuselage)

        # Outer wing
        outer_wing_obj = create_wing(
            root_chord=hinge_chord, # Starts with hinge chord
            tip_chord=wing_tip_chord,
            span=outer_half_span,
            thickness=wing_thickness_ratio,
            sweep_angle=wing_sweep,
            dihedral=wing_dihedral,
            segments=6,
            name=f"Outer_Wing_{side_str}",
            side=side_str
        )
        # Position the outer wing to connect to the inner wing
        # Calculate the end position of the inner wing's local coordinates
        inner_wing_end_x_local = inner_half_span * sign # X-span
        inner_wing_end_y_local = inner_half_span * math.tan(math.radians(wing_sweep)) # Y-sweep
        inner_wing_end_z_local = inner_half_span * math.sin(math.radians(wing_dihedral)) # Z-dihedral
        
        # Add the object's global location
        outer_wing_obj.location = Vector((inner_wing_end_x_local, inner_wing_end_y_local, inner_wing_end_z_local)) + inner_wing_obj.location
        all_objects.append(outer_wing_obj)
        assign_material(outer_wing_obj, mat_fuselage)

        # Hinge fairing (simple box)
        hinge_obj = add_cylinder(
            x=outer_wing_obj.location.x, # At the joint
            y=outer_wing_obj.location.y - hinge_chord * 0.2, # Slightly forward of joint for fairing
            z=outer_wing_obj.location.z,
            radius=0.15, height=0.5, segments=12,
            name=f"Wing_Hinge_{side_str}"
        )
        hinge_obj.rotation_euler.x = math.radians(90) # Rotate to align with wing thickness
        all_objects.append(hinge_obj)
        assign_material(hinge_obj, mat_cowling) # Use cowling material for metal parts

    # --- 4. Long Greenhouse Canopy ---
    canopy_length = 3.0
    canopy_width = 1.0
    canopy_height = 0.6
    # Position above fuselage, slightly behind engine
    canopy_y_pos = half_L - cowling_length - canopy_length/2 + 0.5
    canopy_z_pos = max_fuselage_R * 0.9 # Sit on top of fuselage
    canopy_obj = create_canopy(0, canopy_y_pos, canopy_z_pos,
                               length=canopy_length, width=canopy_width, height=canopy_height, name="Canopy")
    all_objects.append(canopy_obj)
    assign_material(canopy_obj, mat_canopy)

    # --- 5. Dorsal Ball Turret ---
    turret_radius = 0.5
    turret_y_pos = canopy_y_pos - canopy_length/2 - turret_radius - 0.2 # Behind canopy
    turret_z_pos = max_fuselage_R * 0.9 + turret_radius # Above fuselage
    
    turret_base = add_cylinder(0, turret_y_pos, turret_z_pos,
                               radius=turret_radius * 0.8, height=0.3, segments=24, name="Turret_Base")
    all_objects.append(turret_base)
    assign_material(turret_base, mat_fuselage)

    turret_ball = add_sphere(0, turret_y_pos, turret_z_pos + 0.15,
                             radius=turret_radius, segments=24, rings=12, name="Turret_Ball")
    all_objects.append(turret_ball)
    assign_material(turret_ball, mat_fuselage)

    # Turret gun barrel
    gun_length = 1.0
    gun_radius = 0.05
    gun_obj = add_cylinder(0, turret_y_pos - gun_length/2, turret_z_pos + 0.15,
                           radius=gun_radius, height=gun_length, segments=8, name="Turret_Gun")
    gun_obj.rotation_euler.x = math.radians(90) # Point along Y
    all_objects.append(gun_obj)
    assign_material(gun_obj, mat_turret_gun)


    # --- 6. Torpedo slung externally ---
    torpedo_length = 5.33 # Standard Mk 13 torpedo length
    torpedo_radius = 0.3 # Standard Mk 13 torpedo diameter ~0.6m
    torpedo_y_pos = 0.0 # Center of fuselage
    torpedo_z_pos = -max_fuselage_R * 0.7 # Below the deepest part of the fuselage
    
    torpedo_obj = add_capsule(0, torpedo_y_pos, torpedo_z_pos,
                              length=torpedo_length, radius=torpedo_radius, segs=24, name="Torpedo")
    all_objects.append(torpedo_obj)
    assign_material(torpedo_obj, mat_ordnance)

    # --- 7. Tail Surfaces ---
    tail_