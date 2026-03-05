def build_torpedo_bomber():
    objs = []
    import math

    # Real-world dimensions
    L = 12.48  # Length
    W = 16.51  # Wingspan
    H = 4.70   # Height
    R_fuse = 1.05  # Fuselage radius (chunky)

    # === MAIN FUSELAGE (Deep, sturdy USN profile) ===
    # Main upper fuselage
    objs.append(add_fuselage(0, 0, 0.1, length=L*0.95, radius=R_fuse,
                             nose_taper=0.2, tail_taper=0.8, segs=32, rings=15))
    
    # Deep Torpedo Bay Belly Bulge (Distinctive Avenger silhouette)
    objs.append(add_fuselage(0, 0.8, -0.45, length=L*0.55, radius=R_fuse*0.85,
                             nose_taper=0.4, tail_taper=0.6, segs=24, rings=10))
    
    # Internal Bay Doors / Flat Bottom
    objs.append(add_beveled_box(0, 0.8, -1.0, 0.7, 2.5, 0.1, bevel_width=0.05))

    # === ENGINE SECTION (Wright R-2600 Twin Cyclone) ===
    # Cowling (Blunt radial engine cowl)
    objs.append(add_cyl_y(0, L*0.42, 0, radius=1.08, length=1.2, segs=32))
    # Front Cowl Ring (Tapered intake)
    objs.append(add_cone(0, L*0.48, 0, 1.08, 0.85, 0.35, segs=32))
    
    # Radial Engine Cylinders (14 cylinders, 2 rows of 7)
    for row in range(2):
        y_off = L*0.42 + (row * 0.2)
        count = 7
        for i in range(count):
            angle = math.radians(i * (360/count) + (row * 25))
            cx = math.cos(angle) * 0.75
            cz = math.sin(angle) * 0.75
            objs.append(add_cyl(cx, y_off, cz, 0.12, 0.3, segs=8))
            # Rocker covers
            objs.append(add_box(cx, y_off, cz + (0.15 if cz > 0 else -0.15), 0.08, 0.1, 0.05))

    # Spinner and Propeller
    objs.append(add_cone(0, L*0.52, 0, 0.35, 0.05, 0.4, segs=16))
    objs.append(add_propeller(0, L*0.54, 0, radius=1.95, blades=3, hub_radius=0.2))

    # === WINGS (Mid-wing, folding mechanism) ===
    # Large root section
    root_y = 0.8
    objs.append(add_wing(0, root_y, -0.1, span=W/2, root_chord=3.4, tip_chord=1.7, 
                         thickness=0.14, sweep=4, dihedral=6, side='right'))
    objs.append(add_wing(0, root_y, -0.1, span=W/2, root_chord=3.4, tip_chord=1.7, 
                         thickness=0.14, sweep=4, dihedral=6, side='left'))

    # Folding Wing Hinge Fairings (Signature detail)
    fold_x = 2.6
    for s in [-1, 1]:
        # Top hinge bulge
        objs.append(add_beveled_box(s*fold_x, root_y - 0.2, 0.15, 0.2, 0.6, 0.1, bevel_width=0.05))
        # Bottom hinge bulge
        objs.append(add_beveled_box(s*fold_x, root_y - 0.2, -0.35, 0.15, 0.5, 0.1, bevel_width=0.05))

    # === GREENHOUSE CANOPY (Multi-crew long canopy) ===
    # Main greenhouse
    objs.append(add_canopy(0, 1.4, 0.85, length=4.2, width=0.85, height=0.65, style='greenhouse'))
    # Internal framing details
    for i in range(5):
        objs.append(add_box(0, 2.8 - (i*0.8), 1.15, 0.43, 0.03, 0.35))

    # === DORSAL BALL TURRET (.50 cal) ===
    turret_y = -0.8
    objs.append(add_cyl(0, turret_y, 0.85, 0.52, 0.2, segs=24)) # Base
    objs.append(add_cone(0, turret_y, 1.05, 0.52, 0.45, 0.35, segs=16)) # Glass dome
    # Gun barrels
    objs.append(add_cyl_y(0.15, turret_y - 0.4, 1.15, 0.03, 0.8, segs=8))

    # === TAIL SECTION ===
    # Tall vertical stabilizer
    objs.append(add_tail_surface(0, -5.2, 0.9, span=2.8, chord=2.4, thickness=0.06, vertical=True))
    # Horizontal stabilizers
    objs.append(add_tail_surface(0, -5.4, 0.2, span=3.4, chord=1.9, thickness=0.05, vertical=False))
    objs.append(add_tail_surface(0, -5.4, 0.2, span=-3.4, chord=1.9, thickness=0.05, vertical=False))

    # === LANDING GEAR ===
    # Main gear (extended)
    for s in [-1, 1]:
        gx = s * 1.8
        gy = 1.2
        # Strut
        objs.append(add_cyl(gx, gy, -0.6, 0.1, 1.0, segs=12))
        # Wheel
        objs.append(add_cyl_y(gx + (s*0.1), gy, -1.2, 0.45, 0.25, segs=16))
        # Gear doors
        objs.append(add_box(gx - (s*0.2), gy, -0.6, 0.05, 0.5, 0.6))
    
    # Tail wheel
    objs.append(add_cyl(0, -5.0, -0.6, 0.05, 0.4))
    objs.append(add_cyl_y(0, -5.0, -0.85, 0.15, 0.1, segs=12))

    # === WEAPONRY & EQUIPMENT ===
    # Mk 13 Torpedo (slung in semi-open bay or under)
    objs.append(add_fuselage(0, 0.8, -0.9, length=4.1, radius=0.28, 
                             nose_taper=0.6, tail_taper=0.3, segs=16))
    # Torpedo fins
    for a in [45, 135, 225, 315]:
        rad = math.radians(a)
        objs.append(add_box(math.cos(rad)*0.2, -1.0, -0.9 + math.sin(rad)*0.2, 0.1, 0.3, 0.3))

    # Arresting Hook (stowed)
    objs.append(add_cyl_y(0, -4.0, -0.7, 0.04, 2.0, elev_deg=-5))
    
    # Antenna Mast
    objs.append(add_cyl(0, 2.8, 1.5, 0.03, 0.6))

    return objs