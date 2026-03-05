def build_destroyer(l, w, h):
    """V5 Fletcher-class — AAA+ rewrite with continuous deckhouse,
    beveled bridge, detailed torpedo mounts, depth charge throwers."""
    objs = []
    dh_z = 1.0   # deck height above waterline (lower freeboard than cruiser)
    dh_h = 3.0   # deckhouse height

    # ═══════════════════════════════════════════════════════════
    # CONTINUOUS DECKHOUSE — Fletcher central superstructure
    # ═══════════════════════════════════════════════════════════
    # Forward section (bridge area)
    objs.append(add_beveled_box(0, l*0.18, dh_z + dh_h/2, w*0.34, l*0.06, dh_h, bevel_width=0.3))
    # Central section (between funnels)
    objs.append(add_beveled_box(0, l*0.02, dh_z + dh_h/2, w*0.30, l*0.08, dh_h, bevel_width=0.3))
    # Aft section (between funnel 2 and aft mount)
    objs.append(add_beveled_box(0, -l*0.14, dh_z + dh_h/2, w*0.28, l*0.05, dh_h, bevel_width=0.3))

    # ═══════════════════════════════════════════════════════════
    # FORWARD TURRETS — 5"/38 Mk30 mounts #51 & #52
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(l*0.42, l, w, h, 1, 0.55, False, 'destroyer')
    objs += create_turret(l*0.32, l, w, h, 1, 0.55, True, 'destroyer')

    # ═══════════════════════════════════════════════════════════
    # BRIDGE — Fletcher compact angular bridge with wings
    # ═══════════════════════════════════════════════════════════
    bx, by = 0, l*0.20
    base_z = dh_z + dh_h

    # Armored pilothouse core
    objs.append(add_cyl(bx, by, base_z + 1.5, w*0.06, 3.0, 20))

    # Level 1: Chart house (base)
    objs.append(add_beveled_box(bx, by, base_z + 0.8, w*0.26, l*0.030, 1.6, bevel_width=0.2))
    # Wing bridges (open platforms extending outboard)
    for s in [-1, 1]:
        objs.append(add_beveled_box(bx + s*w*0.24, by, base_z + 0.6, w*0.06, l*0.018, 1.2, bevel_width=0.1))

    # Level 2: Navigation bridge
    objs.append(add_beveled_box(bx, by, base_z + 2.5, w*0.22, l*0.026, 1.8, bevel_width=0.18))
    # Level 3: Fire control station
    objs.append(add_beveled_box(bx, by, base_z + 4.0, w*0.16, l*0.020, 1.0, bevel_width=0.14))
    # Mk37 fire control director (cylinder with rounded top)
    objs.append(add_cyl(bx, by, base_z + 5.0, w*0.05, 1.2, 16))
    # Mk4 radar dish on top (small disk)
    objs.append(add_cyl(bx, by, base_z + 5.8, w*0.04, 0.3, 12))

    # Bridge windows
    objs.append(add_box(bx, by + l*0.012, base_z + 2.5, w*0.21, l*0.002, 0.6))

    # ── Foremast (tall tripod — tallest structure) ──
    fm_base = base_z + 5.5
    fm_h = 8.0
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)
    # SG radar platform
    objs.append(add_cyl(bx, by - l*0.01, fm_base + fm_h*0.7, w*0.03, 0.4, 10))

    # ═══════════════════════════════════════════════════════════
    # FUNNELS — Two thin raked funnels (Fletcher signature)
    # ═══════════════════════════════════════════════════════════
    # Funnel 1 (forward, taller)
    objs += create_funnel(0, l*0.08, base_z - 0.5, w*0.075, 6.5, w, rake=-6)
    objs.append(add_cone(0, l*0.08, base_z + 6.3, w*0.075, w*0.09, 0.8, 12))
    # Funnel 2 (aft, slightly shorter)
    objs += create_funnel(0, -l*0.03, base_z - 0.8, w*0.065, 5.5, w, rake=-6)
    objs.append(add_cone(0, -l*0.03, base_z + 5.0, w*0.065, w*0.08, 0.8, 12))

    # ═══════════════════════════════════════════════════════════
    # TORPEDO MOUNTS — 2× quintuple Mk14 (detailed)
    # ═══════════════════════════════════════════════════════════
    for yf in [0.01, -0.09]:
        ty = l * yf
        # Mount base (rotating platform)
        objs.append(add_cyl(0, ty, dh_z + dh_h + 0.3, w*0.06, 0.4, 16))
        # Shield/housing
        objs.append(add_beveled_box(0, ty, dh_z + dh_h + 0.8, w*0.10, l*0.015, 0.8, bevel_width=0.08))
        # Five torpedo tubes
        for i in range(5):
            offset = (i - 2) * w * 0.035
            objs.append(add_cyl_y(offset, ty, dh_z + dh_h + 0.8, w*0.012, l*0.055, 8, elev_deg=0))

    # ═══════════════════════════════════════════════════════════
    # AFT TURRETS — 5"/38 mounts #53, #54, #55
    # ═══════════════════════════════════════════════════════════
    objs += create_turret(-l*0.24, l, w, h, 1, 0.55, True, 'destroyer')
    objs += create_turret(-l*0.32, l, w, h, 1, 0.55, False, 'destroyer')
    objs += create_turret(-l*0.42, l, w, h, 1, 0.55, False, 'destroyer')

    # ── Mainmast (pole) ──
    objs += create_mast(0, -l*0.16, base_z + 3.0, w, 5.0, tripod=False)

    # ═══════════════════════════════════════════════════════════
    # AA BATTERIES — 40mm Bofors twins, 20mm Oerlikons
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.08, -0.01, -0.12]:
            objs += create_aa_tub(s*w*0.34, l*yf, dh_z + dh_h + 0.5, w)
    # 20mm singles along deck edge
    for s in [-1, 1]:
        for yf in [0.14, -0.06, -0.20]:
            objs.append(add_cyl(s*w*0.38, l*yf, dh_z + dh_h + 0.3, w*0.008, 0.6, 8))

    # ═══════════════════════════════════════════════════════════
    # DEPTH CHARGES — stern racks + K-gun throwers
    # ═══════════════════════════════════════════════════════════
    # Stern racks (2 tracks)
    for s in [-1, 1]:
        objs.append(add_box(s*w*0.08, -l*0.44, dh_z + 0.3, w*0.04, l*0.04, 0.6))
        # Depth charges on rack
        for i in range(4):
            objs.append(add_cyl(s*w*0.08, -l*0.42 - i*l*0.015, dh_z + 0.7, w*0.015, 0.2, 8))
    # K-gun depth charge throwers (pairs along hull sides)
    for s in [-1, 1]:
        for yf in [-0.28, -0.34]:
            objs.append(add_cyl(s*w*0.35, l*yf, dh_z + 0.5, w*0.018, 0.8, 8))
            objs.append(add_cyl_y(s*w*0.35, l*yf, dh_z + 1.0, w*0.010, w*0.06, 6, elev_deg=45))

    # ═══════════════════════════════════════════════════════════
    # HULL DETAILS
    # ═══════════════════════════════════════════════════════════
    # Splinter shields (beveled panels along deck edge)
    for s in [-1, 1]:
        for yf in [0.15, 0.05, -0.05, -0.15, -0.25]:
            objs.append(add_beveled_box(s*w*0.40, l*yf, dh_z + 0.6, w*0.006, l*0.035, 1.0, bevel_width=0.05))

    # Life raft racks (pairs amidships)
    for s in [-1, 1]:
        objs.append(add_beveled_box(s*w*0.30, l*0.02, dh_z + dh_h + 0.3, w*0.05, l*0.018, 0.4, bevel_width=0.05))
        objs.append(add_beveled_box(s*w*0.30, -l*0.06, dh_z + dh_h + 0.3, w*0.05, l*0.018, 0.4, bevel_width=0.05))

    # Smoke generators (stern)
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.15, -l*0.40, dh_z + 0.3, w*0.020, 0.5, 8))

    # Deck ventilators
    for vx_f, vy_f in [(0.08, 0.10), (-0.08, 0.10), (0.10, -0.06), (-0.10, -0.06)]:
        objs.append(add_cyl(w*vx_f, l*vy_f, dh_z + dh_h + 0.2, w*0.008, 0.7, 6))
        objs.append(add_cone(w*vx_f, l*vy_f, dh_z + dh_h + 0.7, w*0.014, w*0.008, 0.3, 6))

    # Anchor gear
    for s in [-1, 1]:
        objs.append(add_cyl(s*w*0.08, l*0.44, 0.8, w*0.006, 0.8, 6))
        objs.append(add_box(s*w*0.08, l*0.46, 0.3, w*0.010, l*0.004, 0.25))

    # Bollards
    for s in [-1, 1]:
        for yf in [0.30, 0.15, 0.0, -0.15, -0.30]:
            objs.append(add_cyl(s*w*0.38, l*yf, dh_z + 0.15, w*0.005, 0.4, 6))

    # ═══════════════════════════════════════════════════════════
    # PROPULSION — Twin screw, single rudder
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        shaft_x = s * w * 0.14
        objs.append(add_cyl_y(shaft_x, -l*0.47, -1.5, w*0.010, l*0.04, 8))
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = shaft_x + math.cos(angle) * w * 0.04
            bz = -1.5 + math.sin(angle) * w * 0.04
            objs.append(add_box(bx, -l*0.49, bz, w*0.006, w*0.028, w*0.010))
    objs.append(add_box(0, -l*0.48, -1.5, w*0.003, l*0.015, 2.5))

    return objs