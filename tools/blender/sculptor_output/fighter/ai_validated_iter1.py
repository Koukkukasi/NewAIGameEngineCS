def build_fighter():
    import math
    objs = []
    
    # Real-world dimensions (F4U-1D Corsair)
    L = 10.26
    SPAN = 12.5
    R_FUSE = 0.68
    
    # === FUSELAGE ===
    # The Corsair has a long, powerful fuselage with a heavy front for the R-2800 engine
    objs.append(add_fuselage(0, 0, 0, length=L, radius=R_FUSE, 
                             nose_taper=0.1, tail_taper=0.8, segs=32, rings=16))
    
    # === ENGINE COWLING ===
    # Massive radial cowling, slightly wider than the fuselage
    cowl_y = L * 0.42
    objs.append(add_cyl_y(0, cowl_y, 0, radius=R_FUSE * 1.06, length=1.4, segs=32))
    # Engine face detail
    objs.append(add_cyl_y(0, L * 0.49, 0, radius=R_FUSE * 0.9, length=0.1, segs=24))
    # Double-row radial engine cylinder bumps
    for i in range(14):
        angle = math.radians(i * (360/14))
        cx = math.cos(angle) * (R_FUSE * 0.72)
        cz = math.sin(angle) * (R_FUSE * 0.72)
        objs.append(add_cyl_y(cx, cowl_y + 0.2, cz, radius=0.12, length=0.6, segs=8))
    
    # === PROPELLER (3-blade Hamilton Standard, 4.06m diameter) ===
    prop_y = L * 0.51
    # Spinner cone
    objs.append(add_fuselage(0, prop_y + 0.2, 0, length=0.6, radius=0.22, nose_taper=0.8, tail_taper=0.2))
    objs.append(add_propeller(0, prop_y, 0, radius=2.03, blades=3, hub_radius=0.18))
    
    # === INVERTED GULL WING (Defining Feature) ===
    # Inner wing cranks DOWN at ~19-20 degrees, Outer wing cranks UP at ~10 degrees
    inner_span = 1.8
    outer_span = 4.45
    root_chord = 2.6
    mid_chord = 2.3
    tip_chord = 1.2
    wing_y = 0.8
    wing_z = -0.15
    dihedral_in = -19
    dihedral_out = 10
    
    # Pre-calculate the "elbow" position for the outer wing connection
    elbow_x_local = inner_span * math.cos(math.radians(abs(dihedral_in)))
    elbow_z_local = inner_span * math.sin(math.radians(dihedral_in))
    
    for side in ['left', 'right']:
        sign = 1 if side == 'right' else -1
        # Inner wing panel
        objs.append(add_wing(0, wing_y, wing_z, span=inner_span, root_chord=root_chord,
                             tip_chord=mid_chord, thickness=0.12, sweep=2, dihedral=dihedral_in, side=side))
        
        # Outer wing panel
        ex = sign * elbow_x_local
        ez = wing_z + elbow_z_local
        objs.append(add_wing(ex, wing_y, ez, span=outer_span, root_chord=mid_chord,
                             tip_chord=tip_chord, thickness=0.08, sweep=5, dihedral=dihedral_out, side=side))
        
        # Machine Gun Ports (3 per wing)
        for g in range(3):
            gx = ex + sign * (0.8 + g * 0.25)
            objs.append(add_cyl_y(gx, wing_y + mid_chord*0.4, ez + 0.05, radius=0.025, length=0.5, segs=8))
            
        # Retracted Landing Gear Fairings (at the elbow)
        objs.append(add_beveled_box(sign * inner_span * 0.85, wing_y - 0.2, wing_z - 0.45, 
                                     0.35, 0.6, 0.18, bevel_width=0.05))

    # === BUBBLE CANOPY ===
    # Offset rearward on the spine
    objs.append(add_canopy(0, -0.6, R_FUSE * 0.65, length=2.0, width=0.72, height=0.55, style='bubble'))
    # Antenna Mast
    objs.append(add_box(0, 0.2, R_FUSE + 0.3, 0.02, 0.04, 0.4))

    # === TAIL SURFACES ===
    tail_y = -L * 0.43
    # Tall vertical fin with rounded top
    objs.append(add_tail_surface(0, tail_y, 0.2, span=2.2, chord=1.8, thickness=0.06, vertical=True))
    # Horizontal stabilizers
    for s in [-1, 1]:
        objs.append(add_tail_surface(0, tail_y, 0.12, span=s * 2.2, chord=1.5, thickness=0.05, vertical=False))
        
    # Tail wheel housing bump
    objs.append(add_beveled_box(0, -L * 0.38, -R_FUSE * 0.6, 0.12, 0.3, 0.15, bevel_width=0.04))
    # Tail hook detail
    objs.append(add_box(0, -L * 0.45, -0.4, 0.03, 0.4, 0.03))

    # Exhaust stacks on side of nose
    for s in [-1, 1]:
        for e in range(3):
            objs.append(add_cyl_y(s * (R_FUSE + 0.05), 2.2 - e*0.15, -0.2, radius=0.04, length=0.2, elev_deg=10))

    return objs