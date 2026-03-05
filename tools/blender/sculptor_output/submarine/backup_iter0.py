def build_submarine(l, w, h):
    """V5 Type VIIC U-boat — AAA+ rewrite with beveled conning tower,
    Wintergarten AA platform, snorkel, multiple periscopes, net cutter."""
    objs = []

    # ═══════════════════════════════════════════════════════════
    # CONNING TOWER (SAIL) — Beveled for streamlined look
    # ═══════════════════════════════════════════════════════════
    sail_w = w * 0.38
    sail_l = l * 0.055
    sail_h = 4.0

    # Main tower body (beveled for hydrodynamic shape)
    objs.append(add_beveled_box(0, l*0.06, sail_h/2, sail_w, sail_l, sail_h, bevel_width=0.5))

    # Bridge cockpit (recessed rim at top — open bridge area)
    objs.append(add_beveled_box(0, l*0.06, sail_h + 0.15, sail_w*0.90, sail_l*0.85, 0.3, bevel_width=0.12))
    # Coaming (raised lip around cockpit)
    for s in [-1, 1]:
        objs.append(add_box(s*sail_w*0.85, l*0.06, sail_h + 0.4, sail_w*0.04, sail_l*0.75, 0.5))
    objs.append(add_box(0, l*0.06 + sail_l*0.7, sail_h + 0.4, sail_w*0.75, sail_l*0.04, 0.5))
    objs.append(add_box(0, l*0.06 - sail_l*0.7, sail_h + 0.4, sail_w*0.75, sail_l*0.04, 0.5))

    # Wind deflector (forward face of tower)
    objs.append(add_beveled_box(0, l*0.06 + sail_l*0.45, sail_h*0.7, sail_w*0.55, sail_l*0.12, sail_h*0.55, bevel_width=0.15))

    # Base fairing (hydrodynamic blending into hull)
    objs.append(add_beveled_box(0, l*0.06, 0.15, sail_w*1.25, sail_l*1.35, 0.25, bevel_width=0.15))
    # Forward fairing extension
    objs.append(add_beveled_box(0, l*0.06 + sail_l*0.8, 0.25, sail_w*0.60, sail_l*0.5, 0.4, bevel_width=0.1))

    # ═══════════════════════════════════════════════════════════
    # PERISCOPES & MASTS (from tower top)
    # ═══════════════════════════════════════════════════════════
    # Attack periscope (forward, tall)
    objs.append(add_cyl(0, l*0.07, sail_h + 1.5, w*0.010, 3.0, 6))
    # Sky periscope (aft, shorter)
    objs.append(add_cyl(w*0.04, l*0.05, sail_h + 1.0, w*0.007, 2.0, 6))
    # Radio antenna mast (thin, tallest)
    objs.append(add_cyl(-w*0.04, l*0.06, sail_h + 2.0, w*0.005, 4.0, 6))
    # Radar detection antenna (FuMO)
    objs.append(add_box(0, l*0.08, sail_h + 3.5, w*0.06, l*0.002, 0.3))
    # Snorkel mast (retractable — aft of tower)
    objs.append(add_cyl(w*0.06, l*0.04, sail_h + 1.2, w*0.012, 2.5, 6))
    objs.append(add_box(w*0.06, l*0.04, sail_h + 2.6, w*0.018, w*0.010, 0.3))

    # ═══════════════════════════════════════════════════════════
    # WINTERGARTEN — Aft AA platform (expanded 1943+)
    # ═══════════════════════════════════════════════════════════
    wg_y = l*0.03
    # Lower Wintergarten platform
    objs.append(add_beveled_box(0, wg_y, sail_h*0.45, sail_w*1.3, sail_l*0.55, 0.15, bevel_width=0.1))
    # Upper Wintergarten (bandstand — raised)
    objs.append(add_beveled_box(0, wg_y - sail_l*0.3, sail_h*0.55, sail_w*1.1, sail_l*0.35, 0.15, bevel_width=0.08))
    # 2cm Flak twin mount on upper platform
    objs.append(add_cyl(0, wg_y - sail_l*0.3, sail_h*0.6 + 0.1, w*0.025, 0.2, 8))
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*w*0.02, wg_y - sail_l*0.4, sail_h*0.6 + 0.2, w*0.006, l*0.025, 6, elev_deg=20))
    # Splinter shields around Wintergarten
    for s in [-1, 1]:
        objs.append(add_box(s*sail_w*1.2, wg_y, sail_h*0.5, sail_w*0.03, sail_l*0.5, 0.8))

    # ═══════════════════════════════════════════════════════════
    # DECK GUN — 8.8cm SK C/35 (forward deck)
    # ═══════════════════════════════════════════════════════════
    # Gun mount pedestal
    objs.append(add_cyl(0, l*0.18, 0.25, w*0.045, 0.25, 10))
    # Gun shield (semicircular)
    objs.append(add_beveled_box(0, l*0.19, 0.55, w*0.06, l*0.004, 0.4, bevel_width=0.05))
    # Barrel
    objs.append(add_cyl_y(0, l*0.20, 0.55, w*0.010, l*0.05, 8, elev_deg=8))
    # Ammo ready locker
    objs.append(add_beveled_box(0, l*0.15, 0.15, w*0.04, l*0.01, 0.25, bevel_width=0.03))

    # ═══════════════════════════════════════════════════════════
    # TORPEDO TUBES & LOADING HATCH
    # ═══════════════════════════════════════════════════════════
    # Bow torpedo tubes (4 — flush with hull nose)
    for xo in [-0.08, -0.03, 0.03, 0.08]:
        objs.append(add_cyl_y(w*xo, l*0.48, 0, w*0.025, w*0.05, 8, elev_deg=0))
        # Tube door cap
        objs.append(add_cyl(w*xo, l*0.49, 0, w*0.028, 0.03, 8))

    # Stern torpedo tube (1)
    objs.append(add_cyl_y(0, -l*0.48, 0, w*0.025, w*0.05, 8, elev_deg=0))
    objs.append(add_cyl(0, -l*0.49, 0, w*0.028, 0.03, 8))

    # Torpedo loading hatch (forward deck)
    objs.append(add_cyl(0, l*0.25, 0.08, w*0.06, 0.1, 12))
    objs.append(add_beveled_box(0, l*0.25, 0.15, w*0.07, l*0.008, 0.06, bevel_width=0.02))

    # ═══════════════════════════════════════════════════════════
    # DIVING PLANES & RUDDER
    # ═══════════════════════════════════════════════════════════
    # Forward diving planes (wide, thin)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.55, l*0.22, 0, w*0.38, l*0.022, 0.18))

    # Aft diving planes (cruciform with rudder)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.48, -l*0.44, 0, w*0.32, l*0.018, 0.15))
    # Vertical rudder
    objs.append(add_box(0, -l*0.47, 0, 0.12, l*0.022, 1.4))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Twin screws
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        sx = s * w * 0.12
        objs.append(add_cyl_y(sx, -l*0.47, -0.1, w*0.035, l*0.04, 8, elev_deg=0))
        # 3-blade propellers
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = sx + math.cos(angle) * w * 0.05
            bz = -0.1 + math.sin(angle) * w * 0.05
            objs.append(add_box(bx, -l*0.49, bz, w*0.006, w*0.025, w*0.015))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS
    # ═══════════════════════════════════════════════════════════
    # Net cutter (bow — V-shaped deflector)
    objs.append(add_box(w*0.05, l*0.46, 0.3, w*0.003, l*0.015, 0.5))
    objs.append(add_box(-w*0.05, l*0.46, 0.3, w*0.003, l*0.015, 0.5))

    # Limber holes / free-flooding slots (hull sides)
    for s in [-1, 1]:
        for yf in [0.20, 0.10, 0.00, -0.10, -0.20, -0.30]:
            objs.append(add_box(s*w*0.48, l*yf, 0.0, w*0.015, l*0.025, 0.12))

    # Saddle tank bulge indicators (slight bumps along hull)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.46, 0, -0.3, w*0.02, l*0.25, 0.3))

    # Ballast tank vents (pairs along deck)
    for yf in [0.30, 0.15, -0.10, -0.25]:
        for s in [-1, 1]:
            objs.append(add_cyl(s*w*0.25, l*yf, 0.06, w*0.012, 0.08, 6))

    # Deck gratings (wooden slat walkway)
    for i in range(8):
        yf = -0.28 + i * 0.08
        objs.append(add_box(0, l*yf, 0.04, w*0.28, l*0.004, 0.04))

    # Tow cleat / capstan (bow and stern)
    objs.append(add_cyl(0, l*0.46, 0.15, w*0.018, 0.25, 8))
    objs.append(add_cyl(0, -l*0.46, 0.15, w*0.018, 0.25, 8))

    # Deck scuppers
    for s in [-1, 1]:
        for yf in [0.12, -0.08, -0.20]:
            objs.append(add_box(s*w*0.35, l*yf, 0.02, w*0.01, l*0.003, 0.05))

    return objs