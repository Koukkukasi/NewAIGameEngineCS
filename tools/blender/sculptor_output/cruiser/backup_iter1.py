def build_cruiser(l, w, h):
    """V6 Admiral Hipper — wide superstructure proportions for top-down
    game view. Deckhouse at 70% beam, funnels at 25%, bridge at 55%."""
    objs = []
    dh_z = 1.5   # deck height above waterline
    dh_h = 4.0   # deckhouse height

    # ═══════════════════════════════════════════════════════════
    # CONTINUOUS DECKHOUSE — 70% beam, covers most of midship deck
    # ═══════════════════════════════════════════════════════════
    # Forward deckhouse (between Bruno turret and bridge)
    objs.append(add_beveled_box(0, l*0.22, dh_z + dh_h/2, w*0.65, l*0.07, dh_h, bevel_width=0.5))
    # Central deckhouse (bridge base to funnel — widest section)
    objs.append(add_beveled_box(0, l*0.04, dh_z + dh_h/2, w*0.72, l*0.18, dh_h, bevel_width=0.5))
    # Aft deckhouse (funnel to aft turrets)
    objs.append(add_beveled_box(0, -l*0.16, dh_z + dh_h/2, w*0.60, l*0.08, dh_h, bevel_width=0.5))

    # Breakwater on forward deck (full beam width)
    objs.append(add_beveled_box(0, l*0.33, dh_z + 0.8, w*0.70, l*0.005, 1.5, bevel_width=0.15))

    # ═══════════════════════════════════════════════════════════
    # FORWARD TURRETS (2×twin 20.3cm) — prominent barbettes
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(l*0.42, l, w, h, 2, 0.90, False, 'cruiser')
    objs += create_turret(l*0.30, l, w, h, 2, 0.90, True, 'cruiser')

    # ═══════════════════════════════════════════════════════════
    # BRIDGE TOWER — 55% beam, very visible from above
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.16
    base_z = dh_z + dh_h

    # Armored conning tower
    objs.append(add_cyl(bx, by, base_z + 3.0, w*0.12, 6.0, 24))

    # Level 1: Operations room (wide — 55% beam)
    objs.append(add_beveled_box(bx, by, base_z + 1.2, w*0.55, l*0.04, 2.4, bevel_width=0.3))
    # Wing bridges (extend to 80% beam!)
    for s in [-1, 1]:
        objs.append(add_beveled_box(bx + s*w*0.38, by, base_z + 1.0, w*0.12, l*0.025, 2.0, bevel_width=0.15))

    # Level 2: Compass platform — 45% beam
    objs.append(add_beveled_box(bx, by, base_z + 3.5, w*0.45, l*0.035, 2.2, bevel_width=0.25))
    # Level 3: Admiral's bridge — 35% beam
    objs.append(add_beveled_box(bx, by, base_z + 5.5, w*0.35, l*0.030, 2.0, bevel_width=0.2))
    # Level 4: Signal deck — 25% beam
    objs.append(add_beveled_box(bx, by, base_z + 7.5, w*0.25, l*0.025, 2.0, bevel_width=0.15))
    # Fire control top
    objs.append(add_cyl(bx, by, base_z + 9.0, w*0.08, 2.0, 16))
    objs.append(add_cyl(bx, by, base_z + 10.5, w*0.04, 0.8, 12))

    # ── Foremast ──
    fm_base = base_z + 10.5
    objs += create_mast(bx, by - l*0.01, fm_base, w, 10.0)
    # Radar platform (wide — visible from above)
    objs.append(add_box(bx, by - l*0.01, fm_base + 5.0, w*0.12, l*0.004, 0.4))

    # ═══════════════════════════════════════════════════════════
    # FUNNEL — Single LARGE funnel (25% beam — highly visible)
    # ═══════════════════════════════════════════════════════════
    objs += create_funnel(0, l*0.02, base_z - 1.0, w*0.20, 11.0, w, rake=-7)
    objs.append(add_cone(0, l*0.02, base_z + 10.5, w*0.20, w*0.24, 1.5, 16))
    # Funnel platform (wide base around funnel)
    objs.append(add_cyl(0, l*0.02, base_z + 0.2, w*0.28, 0.5, 20))

    # ═══════════════════════════════════════════════════════════
    # AIRCRAFT CATAPULT (between funnel and aft — wide platform)
    # ═══════════════════════════════════════════════════════════
    cat_y = -l*0.08
    objs.append(add_beveled_box(0, cat_y, dh_z + dh_h + 0.6, w*0.55, l*0.09, 1.2, bevel_width=0.25))
    # Catapult rails
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, cat_y, dh_z + dh_h + 1.5, w*0.012, l*0.07, 0.3))
    # Crane (port side — tall)
    objs.append(add_cyl(-w*0.35, cat_y, dh_z + dh_h + 4.0, w*0.015, 7.0, 8))
    objs.append(add_box(-w*0.35, cat_y, dh_z + dh_h + 7.5, w*0.006, l*0.04, 0.3))

    # ═══════════════════════════════════════════════════════════
    # AFT SUPERSTRUCTURE — 45% beam
    # ═══════════════════════════════════════════════════════════
    ax, ay = 0, -l*0.24
    objs.append(add_beveled_box(ax, ay, base_z + 1.2, w*0.40, l*0.035, 2.4, bevel_width=0.22))
    objs.append(add_beveled_box(ax, ay, base_z + 3.5, w*0.30, l*0.030, 2.2, bevel_width=0.18))
    objs.append(add_cyl(ax, ay, base_z + 5.5, w*0.07, 2.0, 12))
    # ── Mainmast ──
    objs += create_mast(ax, ay, base_z + 7.0, w, 8.0, tripod=False)

    # ═══════════════════════════════════════════════════════════
    # AFT TURRETS (2×twin 20.3cm)
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(-l*0.32, l, w, h, 2, 0.90, True, 'cruiser')
    objs += create_turret(-l*0.42, l, w, h, 2, 0.90, False, 'cruiser')

    # ═══════════════════════════════════════════════════════════
    # SECONDARY ARMAMENT — casemate guns visible along hull sides
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.10, 0.02, -0.06, -0.14]:
            objs += create_casemate_gun(s*w*0.42, l*yf, dh_z + 2.0, w, s)

    # ═══════════════════════════════════════════════════════════
    # AA BATTERIES — WIDE platforms visible from above
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.06, -0.02, -0.12]:
            # AA tub on wide sponson
            objs.append(add_cyl(s*w*0.45, l*yf, dh_z + dh_h + 0.3, w*0.08, 0.4, 12))
            objs += create_aa_tub(s*w*0.45, l*yf, dh_z + dh_h + 0.8, w)

    # ═══════════════════════════════════════════════════════════
    # TORPEDO TUBES — triple mounts on wide platforms
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        tx = s * w * 0.38
        ty = -l*0.04
        objs.append(add_cyl(tx, ty, dh_z + dh_h + 0.3, w*0.06, 0.4, 12))
        for i in range(3):
            offset = (i - 1) * w * 0.04
            objs.append(add_cyl_y(tx + offset, ty, dh_z + dh_h + 0.6, w*0.015, l*0.06, 8, elev_deg=0))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS — visible from above
    # ═══════════════════════════════════════════════════════════
    # Armor belt
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.48, 0, 1.0, w*0.012, l*0.35, 3.5))

    # Anchor gear (bow)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.10, l*0.44, 1.2, w*0.010, 1.2, 6))

    # Bollards
    for s in [-1, 1]:
        for yf in [0.30, 0.15, -0.10, -0.30]:
            objs.append(add_cyl(s*w*0.42, l*yf, dh_z + 0.2, w*0.008, 0.6, 6))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Twin screw
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        shaft_x = s * w * 0.16
        objs.append(add_cyl_y(shaft_x, -l*0.47, -2.0, w*0.015, l*0.06, 8))
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = shaft_x + math.cos(angle) * w * 0.06
            bz = -2.0 + math.sin(angle) * w * 0.06
            objs.append(add_box(bx, -l*0.49, bz, w*0.010, w*0.04, w*0.015))
    objs.append(add_box(0, -l*0.48, -2.5, w*0.004, l*0.022, 3.5))

    return objs



    # Central section (bridge to funnel area)
    objs.append(add_beveled_box(0, l*0.05, dh_z + dh_h/2, w*0.40, l*0.14, dh_h, bevel_width=0.4))
    # Aft section (funnel to aft superstructure)
    objs.append(add_beveled_box(0, -l*0.14, dh_z + dh_h/2, w*0.35, l*0.06, dh_h, bevel_width=0.4))

    # Breakwater on forward deck
    objs.append(add_beveled_box(0, l*0.33, dh_z + 0.6, w*0.34, l*0.004, 1.2, bevel_width=0.12))

    # ═══════════════════════════════════════════════════════════
    # FORWARD TURRETS — Anton & Bruno (2×twin 20.3cm)
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(l*0.42, l, w, h, 2, 0.85, False, 'cruiser')
    objs += create_turret(l*0.30, l, w, h, 2, 0.85, True, 'cruiser')

    # ═══════════════════════════════════════════════════════════
    # BRIDGE TOWER — Hipper pagoda style, narrow & tall
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.16
    base_z = dh_z + dh_h

    # Armored conning tower core
    objs.append(add_cyl(bx, by, base_z + 2.5, w*0.07, 5.0, 24))

    # Level 1: Operations room (base, widest)
    objs.append(add_beveled_box(bx, by, base_z + 1.0, w*0.28, l*0.032, 2.0, bevel_width=0.25))
    # Wing bridges extending port/starboard
    for s in [-1, 1]:
        objs.append(add_beveled_box(bx + s*w*0.26, by, base_z + 0.8, w*0.06, l*0.02, 1.4, bevel_width=0.12))

    # Level 2: Compass platform
    objs.append(add_beveled_box(bx, by, base_z + 3.0, w*0.24, l*0.028, 2.0, bevel_width=0.22))
    # Level 3: Admiral's bridge — narrower
    objs.append(add_beveled_box(bx, by, base_z + 5.0, w*0.20, l*0.025, 2.0, bevel_width=0.18))
    # Level 4: Signal deck
    objs.append(add_beveled_box(bx, by, base_z + 6.5, w*0.16, l*0.020, 1.0, bevel_width=0.14))
    # Level 5: Spotting top
    objs.append(add_beveled_box(bx, by, base_z + 7.5, w*0.12, l*0.016, 1.0, bevel_width=0.10))
    # Fire control director (cylinder)
    objs.append(add_cyl(bx, by, base_z + 8.5, w*0.045, 1.2, 16))
    # Rangefinder dome
    objs.append(add_cyl(bx, by, base_z + 9.3, w*0.020, 0.5, 12))

    # Bridge windows (dark recessed strip)
    objs.append(add_box(bx, by + l*0.013, base_z + 5.0, w*0.19, l*0.002, 0.7))

    # ── Foremast ──
    fm_base = base_z + 9.5
    fm_h = 9.0
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)
    # Searchlight platform on mast
    objs.append(add_cyl(bx, by - l*0.01, fm_base + fm_h*0.4, w*0.035, 0.4, 10))

    # ═══════════════════════════════════════════════════════════
    # FUNNEL — Single large raked funnel (Hipper signature)
    # ═══════════════════════════════════════════════════════════
    objs += create_funnel(0, l*0.02, base_z - 1.5, w*0.11, 10.0, w, rake=-7)
    # Funnel cap (distinctive cone)
    objs.append(add_cone(0, l*0.02, base_z + 9.0, w*0.11, w*0.13, 1.2, 16))

    # ═══════════════════════════════════════════════════════════
    # AIRCRAFT CATAPULT AREA (amidships, between funnel and aft superstr.)
    # ═══════════════════════════════════════════════════════════
    cat_y = -l*0.08
    # Catapult platform base
    objs.append(add_beveled_box(0, cat_y, dh_z + dh_h + 0.5, w*0.35, l*0.08, 1.0, bevel_width=0.2))
    # Catapult rails (twin tracks)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.05, cat_y, dh_z + dh_h + 1.2, w*0.008, l*0.06, 0.2))
    # Catapult turntable
    objs.append(add_cyl(0, cat_y, dh_z + dh_h + 1.3, w*0.03, 0.3, 16))
    # Crane (port side)
    objs.append(add_cyl(-w*0.28, cat_y, dh_z + dh_h + 3.0, w*0.010, 5.0, 8))
    objs.append(add_box(-w*0.28, cat_y, dh_z + dh_h + 5.5, w*0.004, l*0.035, 0.2))

    # ═══════════════════════════════════════════════════════════
    # AFT SUPERSTRUCTURE & FIRE CONTROL
    # ═══════════════════════════════════════════════════════════
    ax, ay = 0, -l*0.22
    # Base structure (on deckhouse)
    objs.append(add_beveled_box(ax, ay, base_z + 1.0, w*0.20, l*0.030, 2.0, bevel_width=0.2))
    # Upper level
    objs.append(add_beveled_box(ax, ay, base_z + 3.0, w*0.16, l*0.025, 2.0, bevel_width=0.18))
    # Aft fire control director
    objs.append(add_cyl(ax, ay, base_z + 4.5, w*0.04, 1.5, 12))
    # Aft rangefinder dome
    objs.append(add_cyl(ax, ay, base_z + 5.5, w*0.018, 0.4, 12))

    # ── Mainmast ──
    mm_base = base_z + 5.8
    objs += create_mast(ax, ay, mm_base, w, 7.0, tripod=False)

    # ═══════════════════════════════════════════════════════════
    # AFT TURRETS — Caesar & Dora (2×twin 20.3cm)
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(-l*0.32, l, w, h, 2, 0.85, True, 'cruiser')
    objs += create_turret(-l*0.42, l, w, h, 2, 0.85, False, 'cruiser')

    # ═══════════════════════════════════════════════════════════
    # SECONDARY ARMAMENT — 10.5cm twin HA guns (4 per side)
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.10, 0.02, -0.06, -0.14]:
            objs += create_casemate_gun(s*w*0.40, l*yf, dh_z + 1.5, w, s)

    # ═══════════════════════════════════════════════════════════
    # AA BATTERIES — 3.7cm twins and 2cm quads
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.06, -0.02, -0.10]:
            objs += create_aa_tub(s*w*0.35, l*yf, dh_z + dh_h + 0.8, w)
    # Light AA on deckhouse edges
    for s in [-1, 1]:
        for yf in [0.12, -0.18]:
            objs.append(add_cyl(s*w*0.36, l*yf, dh_z + dh_h + 0.4, w*0.010, 0.8, 8))

    # ═══════════════════════════════════════════════════════════
    # TORPEDO TUBES — triple mounts, amidships
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        tx = s * w * 0.30
        ty = -l*0.04
        # Mount base
        objs.append(add_cyl(tx, ty, dh_z + dh_h + 0.3, w*0.035, 0.3, 12))
        # Triple torpedo tubes
        for i in range(3):
            offset = (i - 1) * w * 0.03
            objs.append(add_cyl_y(tx + offset, ty, dh_z + dh_h + 0.5, w*0.012, l*0.05, 8, elev_deg=0))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS — armor belt, boat davits, anchors, searchlights
    # ═══════════════════════════════════════════════════════════
    # Armor belt (continuous steel strake)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.47, 0, 1.0, w*0.010, l*0.32, 3.0))

    # Boat davits (pairs along hull sides)
    for s in [-1, 1]:
        for yf in [-0.04, -0.10]:
            objs.append(add_cyl(s*w*0.40, l*yf, dh_z + dh_h, w*0.007, 2.0, 6))
            objs.append(add_box(s*w*0.42, l*yf, dh_z + dh_h + 1.8, w*0.004, l*0.002, 1.2))

    # Searchlights (pairs on bridge level)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.22, l*0.12, base_z + 2.0, w*0.018, 0.5, 10))

    # Anchor hawsepipes (bow)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.10, l*0.44, 1.2, w*0.007, 1.0, 6))
        objs.append(add_box(s*w*0.10, l*0.46, 0.4, w*0.012, l*0.005, 0.3))

    # Deck ventilators (mushroom-top cowls)
    vent_positions = [(0.12, 0.08), (-0.12, 0.08), (0.15, -0.10), (-0.15, -0.10),
                      (0.10, -0.22), (-0.10, -0.22)]
    for vx_f, vy_f in vent_positions:
        objs.append(add_cyl(w*vx_f, l*vy_f, dh_z + dh_h + 0.2, w*0.010, 1.0, 8))
        objs.append(add_cone(w*vx_f, l*vy_f, dh_z + dh_h + 0.9, w*0.018, w*0.010, 0.4, 8))

    # Bollards
    for s in [-1, 1]:
        for yf in [0.30, 0.20, 0.10, -0.10, -0.25, -0.35]:
            objs.append(add_cyl(s*w*0.40, l*yf, dh_z + 0.2, w*0.006, 0.5, 6))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Twin screw, single rudder
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        shaft_x = s * w * 0.16
        objs.append(add_cyl_y(shaft_x, -l*0.47, -2.0, w*0.012, l*0.05, 8))
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = shaft_x + math.cos(angle) * w * 0.05
            bz = -2.0 + math.sin(angle) * w * 0.05
            objs.append(add_box(bx, -l*0.49, bz, w*0.008, w*0.035, w*0.012))
    # Single rudder
    objs.append(add_box(0, -l*0.48, -2.5, w*0.003, l*0.020, 3.0))

    return objs