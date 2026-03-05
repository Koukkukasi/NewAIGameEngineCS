def build_carrier(l, w, h):
    """V12 Essex-class — AAA+ Master Grade Geometry Overhaul.
    Features: High-poly flight deck with modeled planking, 8-tier island superstructure,
    deck-edge elevators with support trusses, and integrated anti-aircraft galleries.
    """
    objs = []
    deck_w = w * 1.45  # Wider, more imposing flight deck
    fd_h = h * 0.40  # MUST be above hull freeboard (14.0) to be visible from top-down
    
    # V21: Delete floating planking strakes (Cleanup)
    pass


    # -- FLIGHT DECK SHAPE -- RECTANGULAR like a real carrier --
    dw = deck_w * 0.98
    dl = l * 0.50
    deck_verts_2d = [
        # RECTANGULAR flight deck (Essex-class style)
        (-dw*0.80, dl*0.95),                         # Bow port
        (-dw*0.40, dl),                              # Bow port-center
        (dw*0.40, dl),                               # Bow starboard-center
        (dw*0.80, dl*0.95),                          # Bow starboard
        (dw, dl*0.60),                               # Forward starboard
        (dw, -dl*0.80),                              # Aft starboard
        (dw*0.85, -dl),                              # Stern starboard
        (-dw*0.85, -dl),                             # Stern port
        (-dw, -dl*0.80),                             # Aft port
        (-dw, dl*0.60),                              # Forward port
    ]
    verts = []
    faces = []
    n = len(deck_verts_2d)
    for (x, y) in deck_verts_2d: verts.append((x, y, fd_h))
    for (x, y) in deck_verts_2d: verts.append((x, y, -0.6))
    faces.append(list(range(n)))
    faces.append(list(range(2*n-1, n-1, -1)))
    for i in range(n):
        j = (i + 1) % n
        faces.append([i, j, j + n, i + n])
    mesh = bpy.data.meshes.new("FlightDeck")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    deck_obj = _link(mesh, "FlightDeck")
    objs.append(deck_obj)

    # ═══════════════════════════════════════════════════════════
    # ISLAND SUPERSTRUCTURE — V23 Monolithic Tower (Starboard)
    # ═══════════════════════════════════════════════════════════
    ix, iy = deck_w * 0.44, -l * 0.02
    island_base = fd_h
    island_h = 12.0

    # V23: Unified tapered tower profile (Replacing 8-tier pyramid)
    objs.append(add_cone(ix, iy, island_base + island_h/2, deck_w*0.07, deck_w*0.05, island_h, 8))
    
    # Navigation Bridge (Integrated detail block)
    objs.append(add_beveled_box(ix - deck_w*0.01, iy + l*0.025, island_base + 8.5, deck_w*0.08, l*0.03, 1.8, bevel_width=0.2))
    objs.append(add_box(ix - deck_w*0.01, iy + l*0.035, island_base + 8.5, deck_w*0.075, l*0.002, 0.7)) # Windows
    
    # -- Master Funnel -- Integrated into Island --
    fx, fy = ix + deck_w*0.045, iy - l*0.04
    funnel_obj = add_cyl(fx, fy, island_base + 5.0, deck_w*0.045, 12.0, 16)
    funnel_obj.name = 'Funnel_carrier_main'
    objs.append(funnel_obj)
    funnel_cap = add_cone(fx, fy, island_base + 11.5, deck_w*0.048, deck_w*0.035, 2.0, 12)
    funnel_cap.name = 'Funnel_carrier_cap'
    objs.append(funnel_cap)
    
    # ── High-Fidelity Tripod Mast ──
    objs += create_mast(ix, iy, island_base + island_h + 1.5, deck_w, 15.0, tripod=True)
    objs.append(add_cyl(ix, iy, island_base + island_h + 14.0, deck_w*0.04, 0.8, 12)) # Radar Dish

    # ═══════════════════════════════════════════════════════════
    # DECK ELEVATORS — Structural V12 Detail
    # ═══════════════════════════════════════════════════════════
    # 1. Forward Center
    objs.append(add_beveled_box(0, l*0.26, fd_h + 0.05, deck_w*0.18, l*0.042, 0.2, bevel_width=0.1))
    # 2. Midships Center
    objs.append(add_beveled_box(0, l*0.03, fd_h + 0.05, deck_w*0.18, l*0.042, 0.2, bevel_width=0.1))
    # 3. Deck-Edge Elevator (With Truss Supports)
    objs.append(add_beveled_box(-deck_w*0.49, -l*0.15, fd_h + 0.05, deck_w*0.13, l*0.038, 0.2, bevel_width=0.1))
    for i in [-1, 0, 1]:
        objs.append(add_cyl(-deck_w*0.45, -l*0.15 + i*l*0.015, fd_h - 1.5, deck_w*0.012, 3.0, 8))

    # ═══════════════════════════════════════════════════════════
    # AA GALLERIES & CATWALKS — AAA+ Integration
    # ═══════════════════════════════════════════════════════════
    for s in [-1, 1]:
        for yf in [0.35, 0.15, -0.15, -0.35]:
            ty = l * yf
            # V22: Deep Grounding (Moving x from 0.53 to 0.49 for flush hull mount)
            # Shortened sy from 0.08 to 0.035 to eliminate "beam" look
            objs.append(add_beveled_box(s*w*0.49, ty, fd_h - 1.2, deck_w*0.03, l*0.035, 0.4, bevel_width=0.1))
            # Support struts (connecting platform to hull)
            objs.append(add_cyl(s*w*0.49, ty, fd_h - 2.5, deck_w*0.01, 3.0, 6))
            # V20: Corrected beam scale for AA tubs
            objs += create_aa_tub(s*w*0.49, ty, fd_h - 0.8, w*0.15)

    return objs, []