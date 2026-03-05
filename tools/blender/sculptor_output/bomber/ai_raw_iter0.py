def build_tbf_avenger(l, w, h):
    objs = []
    
    # Real-world TBF Avenger approx: 12.2m L, 16.5m W, 5.0m H
    # Proportions based on input l, w, h
    fuse_r = w * 0.075   # ~1.24m
    fuse_z = h * 0.42    # Height of fuselage centerline
    import math as _math

    # ── ENGINE & COWLING ──────────────────────────────────
    cowl_y = l * 0.38
    cowl_r = fuse_r * 1.15
    # Main radial engine cowl (slightly tapered)
    objs.append(add_cyl_y(0, cowl_y, fuse_z, cowl_r, l * 0.12, 40))
    # Cowl lip / front opening
    objs.append(add_cone(0, cowl_y + l*0.06, fuse_z, cowl_r, cowl_r*0.8, l*0.02, 32))
    # Engine face (radial cylinders inside)
    objs.append(add_cyl_y(0, cowl_y + l*0.04, fuse_z, cowl_r*0.7, l*0.01, 16))
    # Oil cooler intake (chin scoop)
    objs.append(add_beveled_box(0, cowl_y + l*0.02, fuse_z - cowl_r*0.8, fuse_r*0.3, l*0.05, fuse_r*0.2, 0.05))

    # ── FUSELAGE ──────────────────────────────────────────
    # The TBF has a deep "belly" for the torpedo bay and a "humpback" for the canopy
    # Main Upper Fuselage (Rounded)
    objs.append(add_cyl_y(0, l*0.1, fuse_z + fuse_r*0.2, fuse_r, l*0.5, 32))
    # Deep Torpedo Bay (Lower Fuselage)
    objs.append(add_beveled_box(0, l*0.15, fuse_z - fuse_r*0.4, fuse_r*0.9, l*0.4, fuse_r*0.7, 0.2))
    # Aft Fuselage Taper
    objs.append(add_cone(0, -l*0.25, fuse_z, fuse_r, fuse_r*0.4, l*0.35, 24))
    # Tail cone
    objs.append(add_cyl_y(0, -l*0.45, fuse_z + fuse_r*0.1, fuse_r*0.3, l*0.1, 16))

    # ── COCKPIT CANOPY (GREENHOUSE) ───────────────────────
    # Multi-segmented glass canopy
    canopy_z = fuse_z + fuse_r * 0.8
    # Front pilot section
    objs.append(add_beveled_box(0, l*0.22, canopy_z, fuse_r*0.6, l*0.1, fuse_r*0.45, 0.1))
    # Mid greenhouse (observer/radioman)
    objs.append(add_beveled_box(0, l*0.08, canopy_z - fuse_r*0.1, fuse_r*0.55, l*0.18, fuse_r*0.35, 0.1))
    # Rear dorsal turret (Grumman 150SE ball turret)
    turret_y = -l * 0.05
    objs.append(add_cyl(0, turret_y, fuse_z + fuse_r*0.6, fuse_r*0.5, fuse_r*0.6, 24))
    # MG barrel
    objs.append(add_cyl_y(0, turret_y - l*0.05, fuse_z + fuse_r*1.1, fuse_r*0.04, l*0.08, 8))

    # ── WINGS ─────────────────────────────────────────────
    wing_z = fuse_z - fuse_r * 0.1
    # Center Wing Section (Rectangular, thick)
    center_span = w * 0.18
    objs.append(add_beveled_box(0, l*0.12, wing_z, center_span, l*0.18, h*0.04, 0.1))
    
    # Outer Wing Panels (Tapered and dihedrally angled)
    for s in [-1, 1]:
        # Main panel
        panel_span = w * 0.35
        objs.append(add_beveled_box(s * (center_span + panel_span*0.5), l*0.1, wing_z + h*0.01, 
                                   panel_span, l*0.14, h*0.03, 0.1))
        # Wingtip (rounded)
        objs.append(add_cyl(s * (center_span + panel_span), l*0.08, wing_z + h*0.01, l*0.06, h*0.02, 12))
        # Wing fold hinge detail
        objs.append(add_cyl_y(s * center_span, l*0.12, wing_z + h*0.02, fuse_r*0.1, l*0.15, 8))
        # Ailerons
        objs.append(add_box(s * (center_span + panel_span*0.7), l*0.02, wing_z, panel_span*0.3, l*0.04, h*0.015))

    # ── TAIL SECTION ──────────────────────────────────────
    tail_y = -l * 0.45
    # Vertical Stabilizer (Tall and broad)
    objs.append(add_beveled_box(0, tail_y - l*0.02, fuse_z + h*0.25, w*0.015, l*0.15, h*0.35, 0.1))
    # Dorsal fin fillet
    objs.append(add_box(0, tail_y + l*0.1, fuse_z + fuse_r*0.5, w*0.01, l*0.12, fuse_r*0.4))
    # Horizontal Stabilizers
    hstab_span = w * 0.18
    objs.append(add_beveled_box(0, tail_y, fuse_z + fuse_r*0.3, hstab_span, l*0.12, h*0.02, 0.1))
    # Tail hook (stowed)
    objs.append(add_cyl_y(0, tail_y - l*0.05, fuse_z - fuse_r*0.5, fuse_r*0.04, l*0.12, 6))

    # ── PROPELLER ─────────────────────────────────────────
    prop_y = cowl_y + l*0.08
    # Spinner
    objs.append(add_cone(0, prop_y, fuse_z, fuse_r*0.2, fuse_r*0.05, l*0.05, 16))
    # 3 Blades
    blade_len = w * 0.12
    for i in range(3):
        angle = i * (2 * _math.pi / 3)
        bx = _math.sin(angle) * blade_len * 0.5
        bz = _math.cos(angle) * blade_len * 0.5
        objs.append(add_box(bx, prop_y - l*0.01, fuse_z + bz, w*0.015, l*0.005, blade_len))

    # ── LANDING GEAR (RETRACTED) ──────────────────────────
    # Main gear doors under wing roots
    for s in [-1, 1]:
        objs.append(add_beveled_box(s * center_span * 0.6, l*0.15, wing_z - h*0.03, 
                                   fuse_r*0.5, l*0.12, h*0.01, 0.05))
    # Tail wheel fairing
    objs.append(add_beveled_box(0, tail_y + l*0.05, fuse_z - fuse_r*0.7, fuse_r*0.2, l*0.08, fuse_r*0.3, 0.1))

    # ── DETAILS ───────────────────────────────────────────
    # Antenna Mast
    objs.append(add_cyl(0, l*0.18, canopy_z + fuse_r*0.4, fuse_r*0.03, fuse_r*0.6, 6))
    # Wing-mounted .50 cal guns
    for s in [-1, 1]:
        objs.append(add_cyl_y(s * (center_span + w*0.1), l*0.18, wing_z, fuse_r*0.03, l*0.05, 8))
    # Pitot tube (port wing)
    objs.append(add_cyl_y(-w*0.45, l*0.15, wing_z, 0.02, 0.3, 6))
    # Ventral gun position (tunnel gun)
    objs.append(add_beveled_box(0, -l*0.2, fuse_z - fuse_r*0.6, fuse_r*0.2, l*0.05, fuse_r*0.1, 0.05))

    return objs