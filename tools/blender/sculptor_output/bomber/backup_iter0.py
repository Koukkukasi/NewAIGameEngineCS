def create_aircraft(aircraft_type):
    objs = []
    # TBF Avenger: 12.2m long, 16.5m wingspan, 5.0m tall
    if aircraft_type == 'bomber':
        l, w, h = 12.2, 16.5, 5.0
    else:
        l, w, h = 9, 11, 2.5

    import math as _math
    fuse_r = w * 0.08
    fuse_z = h * 0.45
    
    # ── ENGINE & COWLING ──────────────────────────────────
    cowl_y = l * 0.42
    cowl_r = fuse_r * 1.1
    # Main Cowl
    objs.append(add_cyl_y(0, cowl_y - l*0.04, fuse_z, cowl_r, l*0.12, 32))
    # Cowl lip (tapered front)
    objs.append(add_cone(0, cowl_y + l*0.02, fuse_z, cowl_r, cowl_r*0.85, l*0.04, 32)) # Vertical but will be oriented? No, add_cone is Z-up. 
    # Use add_cyl_y for horizontal components
    objs.append(add_cyl_y(0, cowl_y + l*0.03, fuse_z, cowl_r*0.9, l*0.02, 32))
    
    # Propeller Spinner
    prop_y = cowl_y + l*0.06
    objs.append(add_cyl_y(0, prop_y, fuse_z, fuse_r*0.25, l*0.05, 16))
    # Blades (3-blade)
    for i in range(3):
        angle = i * (2 * _math.pi / 3)
        bx = _math.cos(angle) * w * 0.12
        bz = fuse_z + _math.sin(angle) * w * 0.12
        objs.append(add_box(bx, prop_y + l*0.01, bz, w*0.015, l*0.005, w*0.12))

    # ── FUSELAGE ──────────────────────────────────────────
    # Forward fuselage (behind cowl)
    objs.append(add_cyl_y(0, l*0.30, fuse_z, cowl_r, l*0.15, 32))
    # Main fuselage (Deep section for torpedo bay)
    objs.append(add_beveled_box(0, l*0.05, fuse_z - h*0.05, fuse_r*1.05, l*0.25, h*0.25, 0.4))
    # Aft fuselage (tapering to tail)
    objs.append(add_cone(0, -l*0.25, fuse_z, fuse_r*1.0, fuse_r*0.4, l*0.4, 24)) # Note: cone is Z-up, need to handle orientation or use multiple boxes/cyls
    # Better aft fuselage using beveled boxes for taper
    objs.append(add_beveled_box(0, -l*0.25, fuse_z, fuse_r*0.6, l*0.20, fuse_r*0.8, 0.3))
    objs.append(add_beveled_box(0, -l*0.45, fuse_z + h*0.05, fuse_r*0.3, l*0.10, fuse_r*0.5, 0.2))

    # ── COCKPIT CANOPY (Greenhouse) ───────────────────────
    canopy_y = l * 0.18
    canopy_z = fuse_z + fuse_r * 0.8
    # Pilot section
    objs.append(add_beveled_box(0, canopy_y, canopy_z, fuse_r*0.6, l*0.12, fuse_r*0.5, 0.2))
    # Greenhouse mid-section
    objs.append(add_beveled_box(0, canopy_y - l*0.15, canopy_z - h*0.02, fuse_r*0.55, l*0.10, fuse_r*0.4, 0.2))
    # Rear dorsal spine
    objs.append(add_box(0, -l*0.1, fuse_z + fuse_r*0.6, fuse_r*0.3, l*0.3, fuse_r*0.3))

    # ── DORSAL TURRET ─────────────────────────────────────
    turret_y = -l * 0.05
    turret_z = fuse_z + fuse_r * 0.7
    objs.append(add_cyl(0, turret_y, turret_z, fuse_r*0.5, h*0.12, 24))
    objs.append(add_cyl_y(0, turret_y - l*0.05, turret_z + h*0.05, 0.04, l*0.1, 8)) # MG

    # ── WINGS (Mid-wing monoplane) ────────────────────────
    wing_z = fuse_z - h*0.05
    # Wing roots (center section)
    objs.append(add_beveled_box(0, l*0.12, wing_z, w*0.18, l*0.22, h*0.04, 0.1))
    # Outer wing panels (tapered)
    for s in [-1, 1]:
        # Inner panel (wider)
        objs.append(add_beveled_box(s*w*0.25, l*0.1, wing_z, w*0.15, l*0.18, h*0.03, 0.1))
        # Outer panel (narrower, slight dihedral look)
        objs.append(add_beveled_box(s*w*0.42, l*0.08, wing_z + h*0.01, w*0.12, l*0.14, h*0.02, 0.1))
        # Wing tips
        objs.append(add_cyl(s*w*0.49, l*0.07, wing_z + h*0.01, l*0.06, h*0.02, 12))
        # Aileron/Flap lines
        objs.append(add_box(s*w*0.3, l*0.1 - l*0.15, wing_z, w*0.18, l*0.02, h*0.01))

    # ── TAIL ──────────────────────────────────────────────
    tail_y = -l * 0.52
    # Horizontal Stabilizers
    objs.append(add_beveled_box(0, tail_y, fuse_z + h*0.08, w*0.22, l*0.12, h*0.02, 0.1))
    # Vertical Stabilizer (Large, angular)
    objs.append(add_beveled_box(0, tail_y - l*0.02, fuse_z + h*0.25, w*0.02, l*0.15, h*0.22, 0.1))
    # Rudder taper
    objs.append(add_box(0, tail_y - l*0.1, fuse_z + h*0.25, w*0.015, l*0.04, h*0.18))

    # ── DETAILS ───────────────────────────────────────────
    # Torpedo Bay Doors (Closed)
    objs.append(add_box(0, l*0.05, fuse_z - h*0.28, fuse_r*0.6, l*0.25, h*0.02))
    # Antenna Mast
    objs.append(add_cyl(0, l*0.22, canopy_z + h*0.1, 0.03, h*0.15, 6))
    # Tail wheel
    objs.append(add_cyl(0, tail_y + l*0.05, fuse_z - h*0.15, 0.12, 0.2, 8))
    # Arresting Hook
    objs.append(add_cyl_y(0, tail_y, fuse_z - h*0.1, 0.03, l*0.12, 6))
    # Exhaust stacks (under cowl)
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*cowl_r*0.8, cowl_y - l*0.1, fuse_z - fuse_r*0.6, 0.08, l*0.1, 8))

    # ── JOIN & FINALIZE ───────────────────────────────────
    aircraft = join_objects(objs, f"aircraft_{aircraft_type}")
    # Navy Dark Blue-Grey Paint Scheme
    mat = create_material("US_Navy_Blue", (0.22, 0.28, 0.35, 1.0), metallic=0.2, roughness=0.6)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
    finalize_model(aircraft)
    return aircraft