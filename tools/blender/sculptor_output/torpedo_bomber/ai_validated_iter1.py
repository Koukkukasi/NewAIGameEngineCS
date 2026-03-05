def create_torpedo_bomber():
    import math as _math
    objs = []
    
    # Dimensions based on specs
    l, w, h = 12.2, 16.5, 4.6
    fuse_z = 2.4
    fuse_r = 1.15
    
    # ── FUSELAGE ────────────────────────────────────────
    # Main robust barrel-shaped fuselage
    objs.append(add_fuselage(0, 0.2, fuse_z, l * 0.9, fuse_r, nose_taper=0.15, tail_taper=0.85))
    
    # Engine Cowling (Radial)
    cowl_y = l * 0.42
    cowl_r = fuse_r * 1.05
    objs.append(add_cyl_y(0, cowl_y - 0.4, fuse_z, cowl_r, 1.0, 32))
    objs.append(add_cone(0, cowl_y + 0.1, fuse_z, cowl_r, cowl_r * 0.85, 0.2, 32)) # Front lip
    
    # Cowl Flaps
    for i in range(16):
        angle = i * (2 * _math.pi / 16)
        fx = _math.cos(angle) * cowl_r
        fz = fuse_z + _math.sin(angle) * cowl_r
        objs.append(add_box(fx, cowl_y - 0.85, fz, 0.05, 0.2, 0.3))

    # ── PROPULSION ──────────────────────────────────────
    objs.append(add_propeller(0, cowl_y + 0.2, fuse_z, 1.85, blades=3, hub_radius=0.25))
    # Spinner
    objs.append(add_cone(0, cowl_y + 0.2, fuse_z, 0.25, 0.05, 0.4, 16))

    # ── CANOPY & TURRET ─────────────────────────────────
    # Long greenhouse canopy
    objs.append(add_canopy(0, 1.2, fuse_z + fuse_r * 0.65, 4.2, 0.95, 0.75, style='greenhouse'))
    
    # Dorsal Ball Turret
    turret_y = -1.5
    objs.append(add_cyl(0, turret_y, fuse_z + fuse_r * 0.5, 0.65, 0.6, 24))
    objs.append(add_beveled_box(0, turret_y, fuse_z + fuse_r * 1.0, 0.5, 0.5, 0.4, 0.2)) # Glass top
    objs.append(add_cyl_y(0.2, turret_y + 0.3, fuse_z + fuse_r * 0.9, 0.04, 1.2, 8)) # Gun barrel

    # ── WINGS ───────────────────────────────────────────
    wing_root_y = 0.4
    wing_span = w * 0.5
    # Inner wing sections (roots)
    objs.append(add_wing(fuse_r * 0.8, wing_root_y, fuse_z - 0.3, wing_span * 0.3, 3.2, 3.0, thickness=0.14, side='right'))
    objs.append(add_wing(-fuse_r * 0.8, wing_root_y, fuse_z - 0.3, wing_span * 0.3, 3.2, 3.0, thickness=0.14, side='left'))
    
    # Outer wing sections with dihedral and sweep
    objs.append(add_wing(fuse_r * 0.8 + wing_span * 0.3, wing_root_y - 0.1, fuse_z - 0.3, wing_span * 0.7, 3.0, 1.6, sweep=3, dihedral=6, side='right'))
    objs.append(add_wing(-fuse_r * 0.8 - wing_span * 0.3, wing_root_y - 0.1, fuse_z - 0.3, wing_span * 0.7, 3.0, 1.6, sweep=3, dihedral=6, side='left'))

    # ── LANDING GEAR (Robust Fixed Variant) ─────────────
    for s in [-1, 1]:
        gx = s * 2.2
        gy = wing_root_y + 0.8
        gz = fuse_z - 1.2
        # Strut fairing (large spat)
        objs.append(add_beveled_box(gx, gy, gz + 0.4, 0.25, 0.8, 0.8, 0.2))
        # Wheel spat/fairing
        objs.append(add_beveled_box(gx, gy + 0.1, gz - 0.4, 0.35, 1.1, 0.6, 0.3))
        # Wheel itself
        objs.append(add_cyl_y(gx, gy + 0.1, gz - 0.4, 0.45, 0.3, 16, elev_deg=90))

    # ── TAIL SECTION ────────────────────────────────────
    tail_y = -l * 0.45
    # Vertical Stabilizer (Tall and angular)
    objs.append(add_tail_surface(0, tail_y, fuse_z + 1.2, 2.6, 2.4, thickness=0.08, vertical=True))
    # Horizontal Stabilizers
    objs.append(add_tail_surface(0, tail_y + 0.2, fuse_z + 0.3, 3.2, 1.8, thickness=0.06, vertical=False))
    
    # Tailhook (Stowed)
    objs.append(add_cyl_y(0, tail_y - 0.2, fuse_z - 0.5, 0.04, 1.5, 8))

    # ── TORPEDO (External Mount) ────────────────────────
    torp_y = 0.5
    torp_z = fuse_z - fuse_r - 0.2
    torp_r = 0.28
    torp_len = 5.2
    
    # Mounting rack/bay doors (open)
    objs.append(add_beveled_box(0, torp_y, fuse_z - fuse_r * 0.7, 0.7, 2.5, 0.3, 0.1))
    
    # Torpedo Body
    objs.append(add_cyl_y(0, torp_y, torp_z, torp_r, torp_len * 0.7, 24))
    objs.append(add_cone(0, torp_y + torp_len * 0.4, torp_z, torp_r, 0.1, 0.6, 20)) # Nose
    objs.append(add_cone(0, torp_y - torp_len * 0.4, torp_z, torp_r, 0.05, 0.8, 20)) # Tail cone
    
    # Torpedo Fins and Props
    for i in range(4):
        angle = i * (_math.pi / 2)
        tx = _math.cos(angle) * 0.4
        tz = torp_z + _math.sin(angle) * 0.4
        objs.append(add_box(tx * 0.5, torp_y - torp_len * 0.48, tz, 0.02, 0.4, 0.5 if i%2==0 else 0.02))
        if i%2!=0: objs.append(add_box(0, torp_y - torp_len * 0.48, tz * 1.0, 0.5, 0.4, 0.02))

    # ── FINALIZATION ────────────────────────────────────
    aircraft = join_objects(objs, "TBF_Avenger_Elite")
    mat = create_material("USN_SeaBlue", (0.12, 0.18, 0.28, 1.0), metallic=0.1, roughness=0.5)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
    
    finalize_model(aircraft)
    return aircraft