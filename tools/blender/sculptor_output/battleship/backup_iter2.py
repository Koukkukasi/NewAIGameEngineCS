def build_battleship(l, w, h):
    """V5 Bismarck — AI Agent rewrite for dramatically improved silhouette.
    Key changes: continuous deckhouse, narrow pagoda bridge, secondary armament,
    breakwater, catapult, boat davits, searchlights.
    """
    objs = []

    # ═══════════════════════════════════════════════════════════
    # MAIN DECKHOUSE — continuous block from forward to aft turrets
    # This is the key Bismarck feature: a long, low superstructure
    # that the bridge tower RISES FROM, not sits ON.
    # ═══════════════════════════════════════════════════════════
    dh_z = 2.0  # deck height above waterline
    dh_h = 4.5  # deckhouse height (one deck ~2.5m × 2 levels)
    # Forward section (between Bruno and bridge)
    objs.append(add_beveled_box(0, l*0.22, dh_z + dh_h/2, w*0.38, l*0.08, dh_h, bevel_width=0.5))
    # Central section (bridge area to aft funnel)  
    objs.append(add_beveled_box(0, 0, dh_z + dh_h/2, w*0.42, l*0.18, dh_h, bevel_width=0.5))
    # Aft section (between aft funnel and Caesar turret)
    objs.append(add_beveled_box(0, -l*0.22, dh_z + dh_h/2, w*0.36, l*0.06, dh_h, bevel_width=0.5))

    # ── Breakwater on forward deck ──
    objs.append(add_beveled_box(0, l*0.35, dh_z + 0.75, w*0.36, l*0.005, 1.5, bevel_width=0.15))

    # ═══════════════════════════════════════════════════════════
    # FORWARD TURRETS — Anton & Bruno (Bismarck naming)
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(l*0.42, l, w, h, 2, 1.0, False, 'battleship')
    objs += create_turret(l*0.30, l, w, h, 2, 1.0, True, 'battleship')

    # ═══════════════════════════════════════════════════════════
    # BRIDGE TOWER — Bismarck pagoda style  
    # NARROW (25-30% beam), TALL (19m), progressive taper
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.15
    base_z = dh_z + dh_h  # bridge sits ON the deckhouse

    # Armored conning tower core (inside the bridge, 0-6m above deckhouse)
    objs.append(add_cyl(bx, by, base_z + 3.0, w*0.08, 6.0, 32))

    # Level 1: Operations room (wide base, 6.5-8.5m above deck → 0-2m above deckhouse)
    objs.append(add_beveled_box(bx, by, base_z + 1.0, w*0.30, l*0.035, 2.0, bevel_width=0.3))
    # Wing bridges extending port/starboard  
    for s in [-1, 1]:
        objs.append(add_beveled_box(bx + s*w*0.28, by, base_z + 0.8, w*0.08, l*0.025, 1.6, bevel_width=0.15))

    # Level 2: Compass platform (8.5-10.5m)
    objs.append(add_beveled_box(bx, by, base_z + 3.0, w*0.26, l*0.032, 2.0, bevel_width=0.25))
    # Level 3: Admiral's bridge (10.5-12.5m) — narrower
    objs.append(add_beveled_box(bx, by, base_z + 5.0, w*0.22, l*0.028, 2.0, bevel_width=0.22))
    # Level 4: Navigation bridge (12.5-13.5m) — narrower still
    objs.append(add_beveled_box(bx, by, base_z + 6.5, w*0.18, l*0.025, 1.0, bevel_width=0.18))
    # Level 5: Signal deck (13.5-14.5m)
    objs.append(add_beveled_box(bx, by, base_z + 7.5, w*0.15, l*0.022, 1.0, bevel_width=0.15))
    # Level 6: Spotting top (14.5-15.5m)
    objs.append(add_beveled_box(bx, by, base_z + 8.5, w*0.12, l*0.018, 1.0, bevel_width=0.12))
    # Fire control director (15m+) — cylinder
    objs.append(add_cyl(bx, by, base_z + 9.5, w*0.055, 1.5, 16))
    # Rangefinder dome on top
    objs.append(add_cyl(bx, by, base_z + 10.5, w*0.025, 0.6, 12))

    # Bridge windows (dark recessed strip on level 3)
    objs.append(add_box(bx, by + l*0.015, base_z + 5.0, w*0.21, l*0.002, 0.8))

    # ── Foremast (ABSOLUTE: top at ~30m) ──
    fm_base = base_z + 10.5
    fm_h = 10.0
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)
    # Searchlight platform
    objs.append(add_cyl(bx, by - l*0.01, fm_base + fm_h*0.5, w*0.04, 0.4, 12))

    # ═══════════════════════════════════════════════════════════
    # FUNNELS — Two large capped funnels (Bismarck signature)
    # ═══════════════════════════════════════════════════════════
    # Forward funnel (taller, wider)
    objs += create_funnel(0, l*0.05, base_z - 2.0, w*0.10, 12.0, w)
    # Funnel cap (cone top — distinctive Bismarck feature)
    objs.append(add_cone(0, l*0.05, base_z + 10.5, w*0.10, w*0.12, 1.5, 16))

    # Aft funnel (slightly shorter)
    objs += create_funnel(0, -l*0.06, base_z - 2.5, w*0.09, 10.0, w)
    objs.append(add_cone(0, -l*0.06, base_z + 8.0, w*0.09, w*0.11, 1.2, 16))

    # ═══════════════════════════════════════════════════════════
    # AIRCRAFT CATAPULT AREA (between funnels)
    # ═══════════════════════════════════════════════════════════
    cat_y = -l*0.005
    # Catapult rails (twin tracks)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.06, cat_y, base_z, w*0.01, l*0.06, 0.3))
    # Catapult turntable
    objs.append(add_cyl(0, cat_y, base_z + 0.3, w*0.04, 0.4, 16))
    # Crane (port side)
    objs.append(add_cyl(-w*0.30, cat_y, base_z + 3.0, w*0.012, 6.0, 8))
    objs.append(add_box(-w*0.30, cat_y, base_z + 6.0, w*0.005, l*0.04, 0.2))

    # ═══════════════════════════════════════════════════════════
    # AFT SUPERSTRUCTURE & FIRE CONTROL
    # ═══════════════════════════════════════════════════════════
    ax, ay = 0, -l*0.20
    # Base structure (sits on aft deckhouse)
    objs.append(add_beveled_box(ax, ay, base_z + 1.0, w*0.22, l*0.035, 2.0, bevel_width=0.25))
    # Upper level
    objs.append(add_beveled_box(ax, ay, base_z + 3.0, w*0.18, l*0.030, 2.0, bevel_width=0.2))
    # Aft fire control director
    objs.append(add_cyl(ax, ay, base_z + 4.5, w*0.05, 1.8, 12))
    # Aft rangefinder dome
    objs.append(add_cyl(ax, ay, base_z + 5.8, w*0.02, 0.5, 12))

    # ── Mainmast ──
    mm_base = base_z + 6.0
    mm_h = 10.0
    objs += create_mast(ax, ay, mm_base, w, mm_h)

    # ═══════════════════════════════════════════════════════════
    # AFT TURRETS — Caesar & Dora  
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(-l*0.30, l, w, h, 2, 1.0, True, 'battleship')
    objs += create_turret(-l*0.42, l, w, h, 2, 1.0, False, 'battleship')

    # ═══════════════════════════════════════════════════════════
    # SECONDARY ARMAMENT — 15cm casemate guns (6 per side)
    # These protrude from the hull sides and define the Bismarck silhouette
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for i, yf in enumerate([0.12, 0.06, 0.00, -0.06, -0.12, -0.18]):
            objs += create_casemate_gun(s*w*0.42, l*yf, dh_z + 2.0, w, s)

    # ═══════════════════════════════════════════════════════════
    # AA BATTERIES — 10.5cm twin mounts and 3.7cm quads  
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.08, 0.00, -0.08]:
            objs += create_aa_tub(s*w*0.34, l*yf, dh_z + dh_h + 1.0, w)
    # Light AA (20mm) on deckhouse edges
    for s in [-1, 1]:
        for yf in [0.15, -0.15]:
            objs.append(add_cyl(s*w*0.38, l*yf, dh_z + dh_h + 0.5, w*0.012, 1.0, 8))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS — armor belt, boat davits, anchors
    # ═══════════════════════════════════════════════════════════
    # Armor belt (flush steel strakes along waterline)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.48, 0, 1.5, w*0.012, l*0.35, 3.5))

    # Boat davits (pairs along hull sides)
    for s in [-1, 1]:
        for yf in [-0.02, -0.08]:
            # Davit post
            objs.append(add_cyl(s*w*0.42, l*yf, dh_z + dh_h, w*0.008, 2.5, 6))
            # Davit arm (angled outward)
            objs.append(add_box(s*w*0.44, l*yf, dh_z + dh_h + 2.0, w*0.004, l*0.002, 1.5))

    # Anchor hawsepipes (bow)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.12, l*0.44, 1.5, w*0.008, 1.2, 6))
        objs.append(add_box(s*w*0.12, l*0.46, 0.5, w*0.015, l*0.006, 0.4))

    # ── Deck ventilators (mushroom-top cowls) ──
    vent_positions = [(0.15, 0.10), (-0.15, 0.10), (0.18, -0.12), (-0.18, -0.12),
                      (0.12, -0.26), (-0.12, -0.26)]
    for vx_f, vy_f in vent_positions:
        objs.append(add_cyl(w*vx_f, l*vy_f, dh_z + dh_h + 0.3, w*0.012, 1.2, 8))
        objs.append(add_cone(w*vx_f, l*vy_f, dh_z + dh_h + 1.1, w*0.022, w*0.012, 0.5, 8))

    # Bollards
    for s in [-1, 1]:
        for yf in [0.35, 0.25, -0.25, -0.35]:
            objs.append(add_cyl(s*w*0.40, l*yf, dh_z + 0.3, w*0.007, 0.6, 6))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Triple screw, twin rudders
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 0, 1]:
        shaft_x = s * w * 0.18
        objs.append(add_cyl_y(shaft_x, -l*0.47, -3.0, w*0.015, l*0.06, 8))
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = shaft_x + math.cos(angle) * w * 0.06
            bz = -3.0 + math.sin(angle) * w * 0.06
            objs.append(add_box(bx, -l*0.49, bz, w*0.008, w*0.04, w*0.015))
    # Twin rudders
    for s in [-1, 1]:
        rx = s * w * 0.10
        objs.append(add_box(rx, -l*0.48, -4.0, w*0.003, l*0.025, 3.5))

    return objs