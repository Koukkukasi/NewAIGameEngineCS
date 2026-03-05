def create_corsair():
    import math as _math
    objs = []
    l, w, h = 10.2, 12.5, 4.9
    fuse_z = h * 0.45
    fuse_r = 1.06

    # ── FUSELAGE ──
    # Main streamlined body
    objs.append(add_fuselage(0, 0, fuse_z, l, fuse_r, nose_taper=0.15, tail_taper=0.85, segs=32))
    
    # Engine Cowling - Distinctive circular front with lip
    objs.append(add_cyl_y(0, l*0.46, fuse_z, fuse_r * 1.02, l*0.12, 64))
    # Cowl Flaps (Open position detail)
    for i in range(12):
        angle = i * (_math.pi * 2 / 12)
        objs.append(add_beveled_box(_math.cos(angle)*fuse_r, l*0.35, fuse_z + _math.sin(angle)*fuse_r, 0.15, 0.05, 0.3, 0.02))

    # ── ENGINE (R-2800 Double Wasp) ──
    objs.append(add_cyl_y(0, l*0.48, fuse_z, fuse_r*0.25, 0.2, 16)) # Gearbox
    for i in range(9):
        angle = i * (_math.pi * 2 / 9)
        objs.append(add_cyl_y(_math.cos(angle)*fuse_r*0.7, l*0.44, fuse_z + _math.sin(angle)*fuse_r*0.7, 0.15, 0.15, 12))
        angle2 = (i + 0.5) * (_math.pi * 2 / 9)
        objs.append(add_cyl_y(_math.cos(angle2)*fuse_r*0.7, l*0.40, fuse_z + _math.sin(angle2)*fuse_r*0.7, 0.15, 0.15, 12))

    # ── PROPELLER (4m Hamilton Standard) ──
    objs.append(add_propeller(0, l*0.52, fuse_z, 2.0, blades=3, hub_radius=0.25))
    objs.append(add_cone(0, l*0.52, fuse_z, 0.26, 0.05, 0.4, 24)) # Spinner

    # ── INVERTED GULL WING ──
    wing_y = l * 0.12
    root_chord = 2.7
    elbow_chord = 2.4
    tip_chord = 1.3
    
    inner_span = 1.6
    inner_dihedral = -35
    inner_dx = inner_span * _math.cos(_math.radians(inner_dihedral))
    inner_dz = inner_span * _math.sin(_math.radians(inner_dihedral))
    
    for s_val, side_str in [(-1, 'left'), (1, 'right')]:
        # 1. Inner Wing (Anhedral - Downward)
        objs.append(add_wing(s_val*0.8, wing_y, fuse_z - 0.2, inner_span, root_chord, elbow_chord, thickness=0.15, dihedral=inner_dihedral, side=side_str))
        
        # 2. Outer Wing (Dihedral - Upward)
        outer_x = s_val * (0.8 + inner_dx)
        outer_z = (fuse_z - 0.2) + inner_dz
        objs.append(add_wing(outer_x, wing_y, outer_z, (w/2 - 0.8 - inner_dx), elbow_chord, tip_chord, thickness=0.1, dihedral=9, side=side_str))
        
        # 3. Oil Cooler Intakes (Leading edge of inner wing)
        objs.append(add_beveled_box(s_val*1.3, wing_y + root_chord*0.48, fuse_z - 0.6, 0.4, 0.15, 0.25, 0.05))
        
        # 4. Weapons (6x .50 cal)
        for i in range(3):
            gun_x = outer_x + s_val * (1.2 + i*0.25)
            gun_z = outer_z + (1.2 + i*0.25) * _math.tan(_math.radians(9))
            objs.append(add_cyl_y(gun_x, wing_y + 1.2, gun_z, 0.03, 0.4, 8))

    # ── COCKPIT & CANOPY ──
    objs.append(add_canopy(0, -l*0.05, fuse_z + fuse_r*0.8, 1.8, 0.9, 0.65, style='bubble'))
    # Internal headrest/armor plate
    objs.append(add_beveled_box(0, -l*0.12, fuse_z + fuse_r*1.1, 0.3, 0.05, 0.4, 0.05))

    # ── TAIL SECTION ──
    # Vertical Stabilizer
    objs.append(add_tail_surface(0, -l*0.42, fuse_z + 0.6, 1.9, 1.6, vertical=True))
    # Horizontal Stabilizers
    for s_val in [-1, 1]:
        objs.append(add_tail_surface(s_val*0.3, -l*0.44, fuse_z + 0.1, 2.4, 1.3, vertical=False))

    # ── MILITARY GEAR ──
    # Tailhook (Stowed)
    objs.append(add_cyl_y(0, -l*0.46, fuse_z - 0.4, 0.05, 0.8, 8, elev_deg=-12))
    # Antenna Mast
    objs.append(add_cyl(0.08, l*0.12, fuse_z + fuse_r*1.0, 0.03, 0.7, 8))
    # Exhaust Stacks (Side of cowl)
    for s_val in [-1, 1]:
        for i in range(3):
            objs.append(add_cyl_y(s_val*fuse_r*0.95, l*0.32 - i*0.1, fuse_z - 0.3, 0.06, 0.25, 8, elev_deg=-15))
    
    # Drop Tank (Centerline)
    objs.append(add_fuselage(0, l*0.15, fuse_z - fuse_r*1.1, 2.5, 0.4, nose_taper=0.4, tail_taper=0.6))

    # Materials
    aircraft = join_objects(objs, "F4U_Corsair")
    mat = create_material("Sea_Blue_Gloss", (0.01, 0.03, 0.12, 1.0), metallic=0.2, roughness=0.15)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
        
    finalize_model(aircraft)
    return aircraft