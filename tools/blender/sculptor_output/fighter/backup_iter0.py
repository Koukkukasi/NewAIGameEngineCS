def build_fighter():
    """F4U Corsair: SLEEK cigar-shaped body, compact wings, fast silhouette."""
    objs = []
    L = 10.26
    hy = L / 2
    cowl_R = 0.68     # Tight cowling
    max_R = 0.72      # Sleek — thinnest of all three
    
    # Sleek cigar-shaped fuselage with long nose
    profile = [
        (-hy, 0.05),
        (-hy + 1.5, max_R * 0.35),
        (-hy + 3.0, max_R * 0.70),
        (-0.5, max_R),             # Thickest at cockpit
        (1.5, max_R * 0.90),
        (hy - 1.8, cowl_R),        # Long engine section
        (hy - 0.2, cowl_R * 0.95),
        (hy, cowl_R * 0.75),
    ]
    objs.append(add_lathe_y(0, 0, 0, profile, segs=28))

    # Spinner + Propeller (largest prop of the three — 4m)
    objs.append(add_cone(0, hy + 0.10, 0, cowl_R * 0.40, 0.03, 0.45, 14))
    objs.append(add_propeller(0, hy + 0.50, 0, radius=2.03, blades=3, hub_radius=0.18))

    # Wings: moderate span, slight downward dihedral
    for side in ['right', 'left']:
        objs.append(add_wing(0, 0.3, -0.18, span=6.25, root_chord=2.0,
                             tip_chord=0.9, sweep=0.4, thickness=0.12, dihedral=-3.0, side=side))

    # Small tail
    tail_y = -hy + 0.8
    for s in [1, -1]:
        objs.append(add_tail_surface(0, tail_y, 0.04, span=s * 1.8, chord=0.8, thickness=0.03, vertical=False))
    objs.append(add_tail_surface(0, tail_y + 0.1, 0.18, span=0.7, chord=0.9, thickness=0.03, vertical=True))

    # Bubble canopy
    objs.append(add_canopy(0, -0.5, max_R * 0.78, length=1.8, width=0.72, height=0.50))

    return objs