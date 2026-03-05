def create_corsair():
    import math as _math
    objs = []
    l, w, h = 10.2, 12.5, 4.9  # Real-world meters (1:1 scale)

    fuse_r = 1.05  # Corsair had a massive fuselage for the R-2800
    fuse_z = h * 0.45
    
    # ── FUSELAGE — High-fidelity tapering ──
    # Engine Cowling (Front)
    objs.append(add_cyl_y(0, l*0.40, fuse_z, fuse_r * 1.08, l*0.18, 64))
    objs.append(add_cone(0, l*0.49, fuse_z, fuse_r * 1.08, fuse_r * 0.95, l*0.04, 64)) # Front lip
    # Cooling flaps (open slightly at rear of cowl)
    for i in range(12):
        angle = i * (_math.pi * 2 / 12)
        objs.append(add_box(_math.cos(angle)*fuse_r, l*0.31, fuse_z + _math.sin(angle)*fuse_r, 0.1, 0.05, 0.2))

    # Main Fuselage Sections
    objs.append(add_cyl_y(0, l*0.22, fuse_z, fuse_r, l*0.20, 64)) # Forward
    objs.append(add_cyl_y(0, l*0.02, fuse_z, fuse_r * 0.95, l*0.22, 64)) # Cockpit area
    objs.append(add_cone(0, -l*0.18, fuse_z, fuse_r * 0.95, fuse_r * 0.65, l*0.20, 48)) # Mid taper
    objs.append(add_cone(0, -l*0.36, fuse_z, fuse_r * 0.65, fuse_r * 0.35, l*0.20, 32)) # Rear taper
    objs.append(add_cyl_y(0, -l*0.46, fuse_z, fuse_r * 0.35, l*0.08, 24)) # Tail tip

    # Dorsal Spine (Turtledeck)
    objs.append(add_beveled_box(0, -l*0.15, fuse_z + fuse_r*0.4, fuse_r*0.35, l*0.25, fuse_r*0.4, 0.1))

    # ── ENGINE INTERNALS (Radial) ──
    objs.append(add_cyl_y(0, l*0.42, fuse_z, fuse_r*0.4, l*0.1, 32)) # Gearbox
    for i in range(18):
        angle = i * (_math.pi * 2 / 18)
        objs.append(add_cyl_y(_math.cos(angle)*fuse_r*0.7, l*0.38, fuse_z + _math.sin(angle)*fuse_r*0.7, 0.12, 0.15, 12))

    # ── PROPELLER (4m Hamilton Standard) ──
    prop_y = l * 0.52
    objs.append(add_cone(0, prop_y, fuse_z, fuse_r*0.25, 0.05, 0.3, 24)) # Spinner
    for i in range(3):
        angle = i * (_math.pi * 2 / 3)
        bx = _math.sin(angle) * 1.0
        bz = _math.cos(angle) * 1.0
        # Paddle blades
        objs.append(add_box(bx*1.0, prop_y-0.02, fuse_z + bz*1.0, 0.25, 0.02, 0.8))
        objs.append(add_box(bx*1.8, prop_y-0.03, fuse_z + bz*1.8, 0.20, 0.02, 0.8))

    # ── INVERTED GULL WING (The Signature "W") ──
    wing_y = l * 0.12
    wing_thick = 0.18
    chord = l * 0.28
    
    for s in [-1, 1]:
        # Root Section (Horizontal, with Oil Cooler Intakes)
        objs.append(add_beveled_box(s*l*0.08, wing_y, fuse_z - fuse_r*0.4, l*0.1, chord*0.9, wing_thick, 0.05))
        objs.append(add_box(s*l*0.14, wing_y + chord*0.45, fuse_z - fuse_r*0.4, 0.2, 0.05, 0.15)) # Oil intake
        
        # Inner "Gull" (Downward Angle)
        # We simulate the angle with 3 stepped segments
        for i in range(4):
            x_off = 0.1 + i*0.05
            z_off = i * 0.15
            objs.append(add_beveled_box(s*w*(x_off), wing_y - i*0.02, fuse_z - fuse_r*0.4 - z_off, w*0.03, chord*(0.9-i*0.02), wing_thick, 0.05))

        # Elbow (Deepest point, landing gear housing)
        elbow_x = s*w*0.28
        elbow_z = fuse_z - fuse_r*0.4 - 0.6
        objs.append(add_beveled_box(elbow_x, wing_y - 0.1, elbow_z, w*0.05, chord*0.8, wing_thick*1.5, 0.1))
        
        # Outer Wing (Upward Dihedral)
        # 6 segments to create smooth recovery and taper
        for i in range(8):
            step_x = w*0.32 + i*(w*0.18/8)
            step_z = elbow_z + i*0.12
            step_chord = chord * (0.8 - i*0.06)
            objs.append(add_beveled_box(step_x*s, wing_y - i*0.03, step_z, w*0.18/8, step_chord, wing_thick*(0.8-i*0.05), 0.05))
            
            # Guns (3 per wing in the outer panels)
            if i in [1, 2, 3]:
                objs.append(add_cyl_y(step_x*s, wing_y + step_chord, step_z, 0.03, 0.2, 8))

    # ── COCKPIT & CANOPY ──
    can_y = l * 0.02
    can_z = fuse_z + fuse_r * 0.8
    # Windscreen
    objs.append(add_cone(0, can_y + 0.3, can_z - 0.1, fuse_r*0.5, fuse_r*0.4, 0.4, 16))
    # Bubble Canopy
    objs.append(add_cyl_y(0, can_y - 0.2, can_z, fuse_r*0.45, 0.6, 32))
    objs.append(add_cone(0, can_y - 0.6, can_z, fuse_r*0.45, 0.1, 0.4, 16)) # Rear glass taper
    # Interior details
    objs.append(add_box(0, can_y, can_z - 0.3, 0.3, 0.1, 0.4)) # Headrest

    # ── TAIL SECTION ──
    tail_y = -l * 0.45
    # Vertical Stabilizer (Large and tall)
    objs.append(add_beveled_box(0, tail_y - 0.1, fuse_z + 1.0, 0.08, l*0.12, 1.0, 0.1))
    objs.append(add_cone(0, tail_y - 0.1, fuse_z + 2.0, 0.08, 0.02, 0.4, 12)) # Tapered top
    objs.append(add_box(0, tail_y - 0.5, fuse_z + 1.0, 0.04, 0.15, 0.9)) # Rudder
    
    # Horizontal Stabilizers
    for s in [-1, 1]:
        objs.append(add_beveled_box(s*w*0.12, tail_y, fuse_z + 0.2, w*0.12, l*0.1, 0.08, 0.04))
        objs.append(add_box(s*w*0.12, tail_y - 0.4, fuse_z + 0.2, w*0.1, 0.15, 0.05)) # Elevators

    # ── FINAL DETAILS ──
    # Tailhook
    objs.append(add_cyl_y(0, tail_y - 0.3, fuse_z - 0.4, 0.03, 0.5, 8, elev_deg=-15))
    # Antenna Mast
    objs.append(add_cyl(0, l*0.15, fuse_z + fuse_r*1.1, 0.02, 0.6, 8))
    # Exhaust Ports (Sides of cowl)
    for s in [-1, 1]:
        objs.append(add_box(s*fuse_r, l*0.28, fuse_z - 0.3, 0.1, 0.2, 0.1))

    # Join and color
    aircraft = join_objects(objs, "F4U_Corsair")
    # Navy Blue (Glossy)
    mat = create_material("US_Navy_Blue", (0.05, 0.08, 0.18, 1.0), metallic=0.4, roughness=0.3)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
        
    finalize_model(aircraft)
    return aircraft