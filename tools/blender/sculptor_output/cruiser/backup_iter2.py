def build_cruiser(l, w, h):
    objs = []

    # Forecastle
    # Forecastle
    # objs.append(add_box(0, l*0.35, 0.8, w*0.88, l*0.28, 1.6)) # REMOVED: Obscures V4 hull

    # Forward turrets — Hipper main armament
    objs += create_turret(l*0.42, l, w, h, 2, 0.85, False, 'cruiser')
    objs += create_turret(l*0.30, l, w, h, 2, 0.85, True, 'cruiser')

    # Bridge tower (Hipper: tall, angular)
    bx, by = 0, l*0.16
    objs.append(add_box(bx, by, 3.5, w*0.30, l*0.04, 7.0))
    objs.append(add_box(bx, by, 7.5, w*0.40, l*0.045, 1.5))
    objs.append(add_box(bx, by, 9.0, w*0.32, l*0.04, 1.5))
    objs.append(add_box(bx, by, 11.0, w*0.24, l*0.03, 2.0))
    objs.append(add_cyl(bx, by, 13.0, w*0.07, 1.5, 8))
    objs.append(add_box(bx, by, 12.5, w*0.30, l*0.01, 0.5))

    # Foremast (tripod)
    fm_base = 14.0
    fm_h = 8.0
    objs += create_mast(bx, by - l*0.01, fm_base, w, fm_h)

    # Single large funnel (Hipper's massive raked stack)
    objs += create_funnel(0, l*0.0, 3.0, w*0.12, 10.0, w, rake=-7)

    # Aircraft catapult area
    objs.append(add_box(0, -l*0.10, 1.0, w*0.40, l*0.10, 1.5))
    objs.append(add_box(0, -l*0.10, 2.5, w*0.06, l*0.12, 0.3))

    # Aft superstructure
    ax, ay = 0, -l*0.22
    objs.append(add_box(ax, ay, 2.5, w*0.22, l*0.035, 5.0))
    objs.append(add_box(ax, ay, 5.5, w*0.28, l*0.035, 1.5))
    objs.append(add_cyl(ax, ay, 7.5, w*0.06, 1.5, 8))

    # Mainmast (pole)
    mm_base = 8.5
    objs += create_mast(ax, ay, mm_base, w, 7.0, tripod=False)

    # Aft turrets — rear main armament
    objs += create_turret(-l*0.32, l, w, h, 2, 0.85, True, 'cruiser')
    objs += create_turret(-l*0.42, l, w, h, 2, 0.85, False, 'cruiser')

    # AA batteries
    for s in [-1, 1]:
        for yf in [0.05, -0.05, -0.15]:
            objs += create_aa_tub(s*w*0.38, l*yf, 2.5, w)

    # Torpedo tubes (Y-axis baked)
    for s in [-1, 1]:
        objs.append(add_cyl_y(s*w*0.25, -l*0.05, 1.5, w*0.025, l*0.06, 8, elev_deg=0))

    # ── Armor belt strakes ──
    for s in [-1, 1]:
        for i in range(4):
            yf = -0.25 + i * 0.14
            objs.append(add_box(s*w*0.46, l*yf, 1.5, w*0.012, l*0.06, 3.0))

    # ── Deck ventilators ──
    for vx_f, vy_f in [(0.10, 0.05), (-0.10, 0.05), (0.12, -0.15), (-0.12, -0.15)]:
        objs.append(add_cyl(w*vx_f, l*vy_f, 0.8, w*0.012, 1.2, 8))
        objs.append(add_cone(w*vx_f, l*vy_f, 1.5, w*0.020, w*0.012, 0.4, 8))

    # ── Bollards ──
    for s in [-1, 1]:
        for yf in [0.25, 0.15, 0.05, -0.10, -0.20]:
            objs.append(add_cyl(s*w*0.38, l*yf, 0.3, w*0.007, 0.6, 6))

    # ── Propellers & Rudders (Twin screw) ──
    for s in [-1, 1]:
        shaft_x = s * w * 0.16
        objs.append(add_cyl_y(shaft_x, -l*0.47, -2.0, w*0.012, l*0.05, 8))
        for b in range(3):
            angle = b * (2 * math.pi / 3)
            bx = shaft_x + math.cos(angle) * w * 0.05
            bz = -2.0 + math.sin(angle) * w * 0.05
            objs.append(add_box(bx, -l*0.49, bz, w*0.020, w*0.006, w*0.004))
    objs.append(add_box(0, -l*0.49, -1.5, 0.2, l*0.012, 3.0))

    return objs