def build_dive_bomber():
    """SBD Dauntless: SHORT stubby body, ENORMOUS wide straight wings.
    The wings should visually dominate — wingspan > fuselage length."""
    objs = []
    L = 10.09
    hy = L / 2
    W = 12.65
    cowl_R = 0.55     # Compact cowling
    max_R = 0.62      # Thin body makes wings look even bigger

    # Short stubby fuselage
    profile = [
        (-hy, 0.05),
        (-hy + 1.5, max_R * 0.50),
        (-0.5, max_R * 0.95),
        (0.5, max_R),
        (hy - 1.0, cowl_R),
        (hy - 0.2, cowl_R * 0.90),
        (hy, cowl_R * 0.70),
    ]
    objs.append(add_lathe_y(0, 0, 0, profile, segs=24))

    # Spinner + Propeller (smallest)
    objs.append(add_cone(0, hy + 0.08, 0, cowl_R * 0.35, 0.03, 0.3, 12))
    objs.append(add_propeller(0, hy + 0.30, 0, radius=1.56, blades=3, hub_radius=0.12))

    # HUGE straight wings — the defining visual feature
    half_span = W / 2  # 6.3m per side — much wider than fuselage is long
    for side in ['right', 'left']:
        objs.append(add_wing(0, 0.3, -0.12,
                             span=half_span, root_chord=2.8,
                             tip_chord=1.4, thickness=0.14,
                             sweep=0.0, dihedral=4.0, side=side))

    # Long tandem canopy (pilot + rear gunner)
    objs.append(add_canopy(0, 0.2, max_R * 0.72, length=1.2, width=0.55, height=0.38, style='bubble'))
    objs.append(add_canopy(0, -1.0, max_R * 0.65, length=2.0, width=0.50, height=0.32, style='greenhouse'))

    # Centerline bomb
    objs.append(add_fuselage(0, 0.2, -0.60, length=1.2, radius=0.14,
                             nose_taper=0.7, tail_taper=0.5, segs=12, rings=8))

    # Small tail
    tail_y = -hy + 0.8
    objs.append(add_tail_surface(0, tail_y, 0.05, span=0.6, chord=0.7,
                                 thickness=0.03, vertical=True))
    for s in [1, -1]:
        objs.append(add_tail_surface(0, tail_y - 0.03, 0.02,
                                     span=s * 1.5, chord=0.6,
                                     thickness=0.03, vertical=False))

    # PROMINENT fixed landing gear (visually distinct feature)
    for s in [-1, 1]:
        objs.append(add_cyl(s*0.8, 0.6, -0.35, 0.05, 0.55, 6))  # Thick struts
        objs.append(add_fuselage(s*0.8, 0.6, -0.75, length=0.65, radius=0.14,
                                 nose_taper=0.4, tail_taper=0.7, segs=8, rings=6))  # Big wheel fairings

    return objs