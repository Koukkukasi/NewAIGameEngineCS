def build_carrier(l, w, h):
    """V13 Essex-class — AAA+ Master Grade Geometry Overhaul.
    Features: High-fidelity island superstructure, integrated funnel, deck-edge elevator,
    and accurately placed 5"/38 DP turrets and AA batteries.
    """
    objs = []
    marking_objs = []
    
    deck_w = w * 1.2
    fd_h = h * 1.4  # Flight deck height
    
    # --- FLIGHT DECK GEOMETRY (Essex-class Profile) ---
    # More complex shape with bow taper and stern rounding
    dw = deck_w * 0.5
    dl = l * 0.48
    deck_verts_2d = [
        (0, dl),                     # Bow Tip
        (-dw*0.4, dl*0.98),          # Bow Port
        (-dw*0.9, dl*0.85),          # Forward Port
        (-dw, dl*0.5),               # Mid Port
        (-dw, -dl*0.7),              # Aft Port
        (-dw*0.7, -dl),              # Stern Port
        (dw*0.7, -dl),               # Stern Starboard
        (dw, -dl*0.7),               # Aft Starboard
        (dw, dl*0.5),                # Mid Starboard
        (dw*0.9, dl*0.85),           # Forward Starboard
        (dw*0.4, dl*0.98),           # Bow Starboard
    ]
    
    verts = []
    faces = []
    n = len(deck_verts_2d)
    for (vx, vy) in deck_verts_2d: verts.append((vx, vy, fd_h))
    for (vx, vy) in deck_verts_2d: verts.append((vx, vy, fd_h - 1.2)) # Deck thickness
    
    faces.append(list(range(n))) # Top
    faces.append(list(range(2*n-1, n-1, -1))) # Bottom
    for i in range(n):
        j = (i + 1) % n
        faces.append([i, j, j + n, i + n]) # Sides
        
    mesh = bpy.data.meshes.new("FlightDeck")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    deck_obj = bpy.data.objects.new("FlightDeck", mesh)
    bpy.context.collection.objects.link(deck_obj)
    objs.append(deck_obj)

    # --- ISLAND SUPERSTRUCTURE (Starboard Side) ---
    ix = dw * 0.85
    iy = l * 0.05
    # Tier 1: Base Structure
    objs.append(add_beveled_box(ix, iy, fd_h + 2.0, dw*0.15, l*0.08, 4.0, bevel_width=0.4))
    # Tier 2: Navigation Bridge
    objs.append(add_beveled_box(ix - 1.0, iy + 5.0, fd_h + 6.0, dw*0.12, l*0.04, 4.0, bevel_width=0.3))
    # Tier 3: Signal Bridge & Rangefinders
    objs.append(add_beveled_box(ix - 1.5, iy + 6.0, fd_h + 9.0, dw*0.08, l*0.02, 2.0, bevel_width=0.2))
    # Wing Bridges
    objs.append(add_box(ix - dw*0.15, iy + 8.0, fd_h + 6.5, dw*0.05, 2.0, 0.5))
    
    # Integrated Funnel
    fx, fy = ix + 1.5, iy - 5.0
    objs += create_funnel(fx, fy, fd_h + 4.0, dw*0.08, 12.0, w, rake=-8)
    
    # Mast Structure
    objs += create_mast(ix, iy - 2.0, fd_h + 8.0, w, 18.0, tripod=True)
    # Radar Arrays
    objs.append(add_box(ix, iy - 2.0, fd_h + 22.0, 4.0, 0.5, 3.0)) # SK Radar
    objs.append(add_cyl(ix, iy + 8.0, fd_h + 10.5, 1.2, 0.8, 16)) # Rangefinder

    # --- ARMAMENT: 5"/38 Twin Turrets ---
    # Two forward of island, two aft (staggered)
    turret_y_positions = [iy + l*0.12, iy + l*0.08, iy - l*0.08, iy - l*0.12]
    for ty in turret_y_positions:
        objs += create_turret(ty, l, w, fd_h, 2, 0.75, False, 'bb')
        # Barbettes for turrets
        objs.append(add_cyl(ix - 2.0, ty, fd_h - 1.0, 3.5, 2.2, 24))

    # --- ELEVATORS ---
    # 1. Forward Center
    objs.append(add_box(0, l*0.28, fd_h + 0.02, dw*0.4, 8.0, 0.1))
    # 2. Aft Center
    objs.append(add_box(0, -l*0.25, fd_h + 0.02, dw*0.4, 8.0, 0.1))
    # 3. Deck-Edge Elevator (Port Side)
    objs.append(add_beveled_box(-dw - 2.0, l*0.05, fd_h, 5.0, 8.0, 0.5, bevel_width=0.2))
    # Support trusses for deck-edge
    for i in [-1, 0, 1]:
        objs.append(add_cyl(-dw, l*0.05 + i*5.0, fd_h - 4.0, 0.8, 8.0, 8))

    # --- AA GALLERIES & SPONSONS ---
    # Distributed along the hull just below flight deck
    for side in [-1, 1]:
        for y_pos in [0.4, 0.2, 0, -0.2, -0.4]:
            ax = (dw + 2.5) * side
            ay = l * y_pos
            objs += create_aa_tub(ax, ay, fd_h - 2.5, w*0.12)
            # Support strut
            objs.append(add_cyl(ax * 0.8, ay, fd_h - 5.0, 0.5, 5.0, 6))

    # --- DECK DETAILS & CRANE ---
    # Aircraft Crane (Aft of Island)
    cx, cy = ix + 2.0, iy - 15.0
    objs.append(add_box(cx, cy, fd_h + 2.0, 1.5, 1.5, 4.0)) # Crane base
    objs.append(add_cyl_y(cx, cy, fd_h + 4.0, 0.6, 12.0, elev_deg=30)) # Boom

    # --- DECK MARKINGS ---
    # Centerline dashed marking
    for i in range(15):
        my = l * 0.45 - (i * l * 0.06)
        marking_objs.append(add_box(0, my, fd_h + 0.05, 0.4, l*0.02, 0.01))
    
    # Elevator borders (simplified)
    marking_objs.append(add_box(0, l*0.28, fd_h + 0.05, dw*0.42, 8.2, 0.01))
    marking_objs.append(add_box(0, -l*0.25, fd_h + 0.05, dw*0.42, 8.2, 0.01))

    return objs, marking_objs