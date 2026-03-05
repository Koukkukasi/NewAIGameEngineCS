def build_torpedo_bomber():
    """TBF Avenger: FAT deep body, longest of all three, visible turret + torpedo."""
    objs = []
    L = 12.48
    hy = L / 2
    W = 16.51
    cowl_R = 0.78     # Big blunt cowling
    max_R = 1.10      # Noticeably fatter than fighter (0.72) or dive bomber (0.62)

    # Deep fat fuselage — "pregnant" torpedo bay shape
    profile = [
        (-hy, 0.05),
        (-hy + 2.0, max_R * 0.40),
        (-2.5, max_R * 0.70),
        (-0.5, max_R * 0.95),
        (0.5, max_R),              # Widest — torpedo bay
        (2.5, max_R * 0.88),
        (hy - 1.5, cowl_R),
        (hy - 0.2, cowl_R * 0.95),
        (hy, cowl_R * 0.75),
    ]
    objs.append(add_lathe_y(0, 0, 0, profile, segs=30))

    # Spinner + Propeller
    objs.append(add_cone(0, hy + 0.12, 0, cowl_R * 0.35, 0.04, 0.4, 14))
    objs.append(add_propeller(0, hy + 0.50, 0, radius=1.95, blades=3, hub_radius=0.18))

    # Huge wings (widest span of all 3 — 16.5m)
    half_span = W / 2
    for side in ['right', 'left']:
        objs.append(add_wing(0, 0.6, -0.15,
                             span=half_span, root_chord=3.0,
                             tip_chord=1.3, thickness=0.16,
                             sweep=1.5, dihedral=3.0, side=side))

    # Long greenhouse canopy (3-seat)
    objs.append(add_canopy(0, 0.2, max_R * 0.68, length=1.8, width=0.72, height=0.48, style='bubble'))
    objs.append(add_canopy(0, -1.2, max_R * 0.60, length=2.2, width=0.66, height=0.40, style='greenhouse'))

    # BIG dorsal turret — unique identifying feature
    objs.append(add_cyl(0, -2.2, max_R * 0.65, 0.40, 0.22, 14))
    objs.append(add_cone(0, -2.2, max_R * 0.87, 0.40, 0.06, 0.30, 14))

    # Torpedo slung under belly — clearly visible
    objs.append(add_fuselage(0, 0.3, -max_R - 0.15, length=4.5, radius=0.24,
                             nose_taper=0.55, tail_taper=0.35, segs=14, rings=8))

    # Tail
    tail_y = -hy + 1.0
    objs.append(add_tail_surface(0, tail_y, 0.10, span=0.9, chord=1.0,
                                 thickness=0.04, vertical=True))
    for s in [1, -1]:
        objs.append(add_tail_surface(0, tail_y - 0.05, 0.05,
                                     span=s * 2.0, chord=0.9,
                                     thickness=0.03, vertical=False))

    return objs