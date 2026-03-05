def build_torpedo_boat(l, w, h):
    """V5 S-100 Schnellboot — AAA+ rewrite with armored bridge (Kalotte),
    detailed engine room, torpedo tube doors, weapon mounts."""
    objs = []
    dk_z = 0.3  # very low deck above waterline

    # ═══════════════════════════════════════════════════════════
    # ARMORED BRIDGE (KALOTTE) — Distinctive rounded cab
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.12
    # Main bridge housing (beveled for rounded look)
    objs.append(add_beveled_box(bx, by, dk_z + 0.8, w*0.36, l*0.055, 1.5, bevel_width=0.25))
    # Bridge roof (slightly wider, flat top)
    objs.append(add_beveled_box(bx, by, dk_z + 1.65, w*0.32, l*0.05, 0.2, bevel_width=0.15))
    # Windscreen (forward-facing glass strip)
    objs.append(add_box(bx, by + l*0.035, dk_z + 1.5, w*0.28, l*0.003, 0.4))
    # Side windows
    for s in [-1, 1]:
        objs.append(add_box(bx + s*w*0.34, by, dk_z + 1.5, l*0.003, l*0.020, 0.3))
    # Compass binnacle on bridge roof
    objs.append(add_cyl(bx, by + l*0.01, dk_z + 1.9, w*0.015, 0.3, 8))

    # ── Short mast with antenna ──
    objs.append(add_cyl(bx, by, dk_z + 2.5, w*0.008, 2.5, 6))
    # Radar antenna (small bar)
    objs.append(add_box(bx, by, dk_z + 4.5, w*0.08, l*0.002, 0.15))

    # ═══════════════════════════════════════════════════════════
    # ENGINE ROOM — Three Daimler-Benz diesel engine housings
    # ═══════════════════════════════════════════════════════════
    # Engine room hatches (3 pairs along centerline)
    for i in range(3):
        ey = -l*0.02 - i*l*0.07
        objs.append(add_beveled_box(0, ey, dk_z + 0.4, w*0.25, l*0.025, 0.5, bevel_width=0.08))
        # Exhaust vents (small stacks beside each hatch)
        for s in [-1, 1]:
            objs.append(add_cyl(s*w*0.18, ey, dk_z + 0.5, w*0.020, 0.6, 8))

    # Main exhaust stacks (3, one per engine — low profile)
    for i in range(3):
        ey = -l*0.04 - i*l*0.07
        objs.append(add_cyl(0, ey, dk_z + 0.8, w*0.04, 0.8, 10))
        objs.append(add_cone(0, ey, dk_z + 1.35, w*0.045, w*0.035, 0.3, 8))

    # ═══════════════════════════════════════════════════════════
    # TORPEDO TUBES — 2× 533mm bow-mounted (S-boat signature)
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        tx = s * w * 0.15
        ty = l * 0.30
        # Tube body
        objs.append(add_cyl_y(tx, ty, dk_z + 0.15, w*0.045, l*0.14, 10, elev_deg=2))
        # Tube door (front cap)
        objs.append(add_cyl(tx, ty + l*0.07, dk_z + 0.15, w*0.048, 0.05, 10))
        # Tube support cradle
        objs.append(add_box(tx, ty - l*0.02, dk_z + 0.05, w*0.03, l*0.04, 0.08))

    # ═══════════════════════════════════════════════════════════
    # BOW GUN — 2cm Flak 30/38 with gun shield
    # ═══════════════════════════════════════════════════════════
    # Gun platform
    objs.append(add_cyl(0, l*0.38, dk_z + 0.35, w*0.04, 0.3, 10))
    # Gun shield (semicircular)
    objs.append(add_beveled_box(0, l*0.39, dk_z + 0.65, w*0.06, l*0.005, 0.5, bevel_width=0.06))
    # Barrel
    objs.append(add_cyl_y(0, l*0.40, dk_z + 0.7, w*0.007, l*0.04, 6, elev_deg=10))

    # ═══════════════════════════════════════════════════════════
    # STERN GUN — 2cm Flak with armored tub
    # ═══════════════════════════════════════════════════════════
    # Gun tub (armored ring)
    objs.append(add_cyl(0, -l*0.28, dk_z + 0.25, w*0.065, 0.4, 12))
    # Gun platform
    objs.append(add_cyl(0, -l*0.28, dk_z + 0.50, w*0.04, 0.15, 10))
    # Barrel
    objs.append(add_cyl_y(0, -l*0.26, dk_z + 0.60, w*0.008, l*0.04, 6, elev_deg=12))

    # ═══════════════════════════════════════════════════════════
    # DEPTH CHARGES & MINE RAILS
    # ═══════════════════════════════════════════════════════════
    # Depth charge racks (stern)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.10, -l*0.40, dk_z + 0.15, w*0.04, l*0.03, 0.3))
        # Charges loaded
        for i in range(3):
            objs.append(add_cyl(s*w*0.10, -l*0.38 - i*l*0.012, dk_z + 0.35, w*0.012, 0.15, 8))

    # Mine rails (optional — thin tracks along stern quarters)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.25, -l*0.30, dk_z + 0.08, w*0.008, l*0.12, 0.08))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS — cleats, fenders, navigation lights
    # ═══════════════════════════════════════════════════════════
    # Mooring cleats
    for s in [-1, 1]:
        for yf in [0.25, 0.05, -0.15, -0.35]:
            objs.append(add_cyl(s*w*0.38, l*yf, dk_z + 0.08, w*0.005, 0.2, 6))

    # Navigation lights (port red, starboard green — small cylinders)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.36, l*0.18, dk_z + 1.0, w*0.008, 0.15, 6))

    # Stern light
    objs.append(add_cyl(0, -l*0.46, dk_z + 0.3, w*0.006, 0.2, 6))

    # Boarding ladder (starboard side)
    objs.append(add_box(w*0.38, l*0.0, dk_z - 0.3, w*0.005, l*0.008, 0.8))

    # Bow fairlead (towing)
    objs.append(add_cyl(0, l*0.46, dk_z + 0.15, w*0.015, 0.2, 8))

    # Propeller guards / rudders (3 props, 2 rudders)
    for s in [-1, 0, 1]:
        sx = s * w * 0.12
        objs.append(add_cyl_y(sx, -l*0.47, dk_z - 0.3, w*0.008, l*0.03, 6, elev_deg=0))
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, -l*0.48, dk_z - 0.2, 0.05, l*0.008, 0.6))

    return objs