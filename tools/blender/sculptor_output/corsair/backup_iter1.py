def create_corsair():
    import math as _math
    objs = []
    l, w, h = 10.2, 12.5, 4.9  # Real-world meters (1:1 scale)

    fuse_r = 1.08  # Massive fuselage for the R-2800 engine
    fuse_z = h * 0.45
    
    # ── FUSELAGE — High-fidelity tapering ──
    # Engine Cowling (Front)
    # Distinctive circular cowl with lip
    objs.append(add_cone(0, l*0.48, fuse_z, fuse_r * 0.85, fuse_r * 1.08, l*0.05, 64)) # Front lip
    objs.append(add_cyl_y(0, l*0.38, fuse_z, fuse_r * 1.08, l*0.15, 64)) # Main cowl ring
    
    # Cowl Flaps (Detail at rear of cowling)
    for i in range(16):
        angle = i * (_math.pi * 2 / 16)
        objs.append(add_beveled_box(_math.cos(angle)*fuse_r, l*0.30, fuse_z + _math.sin(angle)*fuse_r, 0.15, 0.04, 0.25, 0.02))

    # Main Fuselage Sections
    objs.append(add_cyl_y(0, l*0.18, fuse_z, fuse_r, l*0.24, 64)) # Forward fuselage
    objs.append(add_cyl_y(0, -l*0.02, fuse_z, fuse_r * 0.98, l*0.16, 64)) # Under cockpit
    objs.append(add_cone(0, -l*0.20, fuse_z, fuse_r * 0.98, fuse_r * 0.60, l*0.20, 48)) # Mid taper
    objs.append(add_cone(0, -l*0.38, fuse_z, fuse_r * 0.60, fuse_r * 0.25, l*0.18, 32)) # Tail taper
    objs.append(add_cyl_y(0, -l*0.48, fuse_z, fuse_r * 0.25, l*0.04, 24)) # Tail tip

    # Dorsal Spine (Turtledeck behind canopy)
    objs.append(add_beveled_box(0, -l*0.18, fuse_z + fuse_r*0.4, fuse_r*0.45, l*0.32, fuse_r*0.45, 0.15))

    # ── ENGINE INTERNALS (Pratt & Whitney R-2800 Double Wasp) ──
    objs.append(add_cyl_y(0, l*0.44, fuse_z, fuse_r*0.3, l*0.08, 32)) # Central gearbox hub
    for i in range(9): # Front row of 9 cylinders
        angle = i * (_math.pi * 2 / 9)
        objs.append(add_cyl_y(_math.cos(angle)*fuse_r*0.65, l*0.40, fuse_z + _math.sin(angle)*fuse_r*0.65, 0.14, 0.12, 12))
    for i in range(9): # Rear row of 9 cylinders (offset)
        angle = (i + 0.5) * (_math.pi * 2 / 9)
        objs.append(add_cyl_y(_math.cos(angle)*fuse_r*0.65, l*0.36, fuse_z + _math.sin(angle)*fuse_r*0.65, 0.14, 0.12, 12))

    # ── PROPELLER (4m Hamilton Standard 3-blade) ──
    prop_y = l * 0.51
    objs.append(add_cone(0, prop_y, fuse_z, fuse_r*0.22, 0.04, 0.35, 32)) # Spinner
    for i in range(3):
        angle = i * (_math.pi * 2 / 3)
        # Create blades using multiple segments to simulate rotation/twist
        for b in range(12):
            dist = 0.3 + b * 0.16
            bx = _math.sin(angle) * dist
            bz = _math.cos(angle) * dist
            objs.append(add_beveled_box(bx, prop_y-0.01, fuse_z + bz, 0.18 - b*0.01, 0.02, 0.16, 0.01))

    # ── INVERTED GULL WING (The Signature "W") ──
    wing_y = l * 0.14
    wing_thick = 0.22
    chord_root = l * 0.30
    
    for s in [-1, 1]:
        # 1. Wing Root (Horizontal, internal air intakes)
        objs.append(add_beveled_box(s*l*0.08, wing_y, fuse_z - fuse_r*0.45, l*0.12, chord_root, wing_thick, 0.08))
        # Oil Cooler Intakes (Leading edge)
        objs.append(add_beveled_box(s*l*0.14, wing_y + chord_root*0.48, fuse_z - fuse_r*0.5, 0.25, 0.08, 0.18, 0.04))
        
        # 2. Inner Gull (Anhedral - Stepping down)
        # Using 6 segments to create the curve
        for i in range(6):
            seg_x = s * (l*0.14 + i*0.15)
            seg_z = (fuse_z - fuse_r*0.45) - (i * 0.18)
            objs.append(add_beveled_box(seg_x, wing_y - i*0.02, seg_z, 0.16, chord_root*(1-i*0.02), wing_thick, 0.05))

        # 3. The "Elbow" (Deepest point, landing gear housing)
        elbow_x = s * (l*0.14 + 6*0.15)
        elbow_z = (fuse_z - fuse_r*0.45) - (6 * 0.18)
        objs.append(add_beveled_box(elbow_x, wing_y - 0.1, elbow_z, 0.35, chord_root*0.9, wing_thick*1.6, 0.1))
        # Landing gear fairing (bulge)
        objs.append(add_beveled_box(elbow_x, wing_y + 0.1, elbow_z - 0.15, 0.25, 0.4, 0.3, 0.1))
        
        # 4. Outer Wing (Dihedral - Stepping up and tapering)
        # Using 12 segments for smooth taper and lift
        for i in range(12):
            step_x = elbow_x + s * (i * 0.32)
            step_z = elbow_z + (i * 0.16)
            curr_chord = chord_root * (0.85 - i*0.05)
            curr_thick = wing_thick * (0.9 - i*0.06)
            objs.append(add_beveled_box(step_x, wing_y - 0.1 - i*0.02, step_z, 0.33, curr_chord, curr_thick, 0.05))
            
            # Gun Ports (3 per wing in the mid-outer panels)
            if i in [2, 3, 4]:
                objs.append(add_cyl_y(step_x, wing_y + curr_chord*0.5, step_z, 0.035, 0.3, 8))
            # Pitot Tube (Left wing only)
            if s == -1 and i == 11:
                objs.append(add_cyl_y(step_x - 0.2, wing_y + curr_chord*0.5, step_z, 0.02, 0.5, 8))

    # ── COCKPIT & CANOPY ──
    can_y = l * 0.0
    can_z = fuse_z + fuse_r * 0.85
    # Windscreen (Framed)
    objs.append(add_cone(0, can_y + 0.4, can_z - 0.1, fuse_r*0.5, fuse_r*0.42, 0.45, 16))
    # Main Bubble Canopy
    objs.append(add_cyl_y(0, can_y - 0.2, can_z, fuse_r*0.48, 0.75, 32))
    objs.append(add_cone(0, can_y - 0.7, can_z, fuse_r*0.48, 0.1, 0.5, 16)) # Rear glass taper
    # Canopy Frame details
    objs.append(add_beveled_box(0, can_y + 0.1, can_z + 0.4, 0.05, 0.8, 0.05, 0.02))

    # ── TAIL SECTION ──
    tail_y = -l * 0.42
    # Vertical Stabilizer (Large, distinctive tall shape)
    objs.append(add_beveled_box(0, tail_y - 0.1, fuse_z + 1.1, 0.08, l*0.15, 1.2, 0.15))
    objs.append(add_cone(0, tail_y - 0.1, fuse_z + 2.3, 0.08, 0.02, 0.45, 12)) # Tapered top
    objs.append(add_beveled_box(0, tail_y - 0.6, fuse_z + 1.1, 0.06, 0.2, 1.0, 0.05)) # Rudder
    
    # Horizontal Stabilizers
    for s in [-1, 1]:
        objs.append(add_beveled_box(s*w*0.14, tail_y, fuse_z + 0.2, w*0.15, l*0.12, 0.08, 0.04))
        objs.append(add_beveled_box(s*w*0.14, tail_y - 0.5, fuse_z + 0.2, w*0.13, 0.18, 0.06, 0.03)) # Elevators

    # ── FINAL MILITARY DETAILS ──
    # Tailhook (Stowed)
    objs.append(add_cyl_y(0, tail_y - 0.2, fuse_z - 0.4, 0.04, 0.6, 8, elev_deg=-10))
    # Antenna Mast (Offset slightly)
    objs.append(add_cyl(0.05, l*0.16, fuse_z + fuse_r*1.1, 0.025, 0.75, 8))
    # Exhaust Pipes (3 per side, popping out of cowl gap)
    for s in [-1, 1]:
        for i in range(3):
            objs.append(add_cyl_y(s*fuse_r*0.9, l*0.3 - i*0.08, fuse_z - 0.4, 0.05, 0.2, 8, elev_deg=-20))
    # Tailwheel
    objs.append(add_cyl(0, tail_y + 0.2, fuse_z - 0.6, 0.1, 0.2, 12))

    # Apply Navy Blue Material
    aircraft = join_objects(objs, "F4U_Corsair_AAA")
    mat = create_material("US_Navy_Gloss_Blue", (0.02, 0.05, 0.15, 1.0), metallic=0.3, roughness=0.2)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
        
    finalize_model(aircraft)
    return aircraft