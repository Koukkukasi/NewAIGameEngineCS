def build_carrier(l, w, h):
    """V13 Essex-class — AAA+ Master Grade Geometry Overhaul.
    Features: High-fidelity island superstructure, integrated funnel, deck-edge elevator,
    and accurately placed 5"/38 DP turrets and AA batteries.
    """
    import math
    objs = []
    marking_objs = []
    
    deck_w = w * 1.5
    fd_h = h * 1.15  # Flight deck height relative to hull
    
    # --- FLIGHT DECK GEOMETRY (Essex-class Profile) ---
    dw = deck_w * 0.5
    dl = l * 0.49
    # Refined deck shape with hurricane bow and rounded stern
    deck_verts_2d = [
        (0, dl),                         # Bow Tip
        (-dw * 0.6, dl * 0.95),          # Bow Port
        (-dw * 0.95, dl * 0.8),          # Forward Port
        (-dw, dl * 0.4),                 # Mid Port
        (-dw, -dl * 0.75),               # Aft Port
        (-dw * 0.7, -dl * 0.98),         # Stern Port
        (dw * 0.7, -dl * 0.98),          # Stern Starboard
        (dw, -dl * 0.75),                # Aft Starboard
        (dw, dl * 0.4),                  # Mid Starboard
        (dw * 0.95, dl * 0.8),           # Forward Starboard
        (dw * 0.6, dl * 0.95),           # Bow Starboard
    ]
    
    verts = []
    faces = []
    n = len(deck_verts_2d)
    for (vx, vy) in deck_verts_2d: verts.append((vx, vy, fd_h))
    for (vx, vy) in deck_verts_2d: verts.append((vx, vy, fd_h - 1.5)) # Thick armored deck
    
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
    # Positioned approx 1/3 from bow
    ix = dw * 0.78
    iy = l * 0.08
    
    # Tier 1: Main Deckhouse Base
    objs.append(add_beveled_box(ix, iy, fd_h + 2.5, dw*0.12, l*0.12, 5.0, bevel_width=0.4))
    
    # Tier 2: Navigation & Command Bridge
    objs.append(add_beveled_box(ix - 0.5, iy + 4.0, fd_h + 7.0, dw*0.10, l*0.06, 4.0, bevel_width=0.3))
    
    # Tier 3: Signal Bridge & Fire Control
    objs.append(add_beveled_box(ix - 1.0, iy + 6.0, fd_h + 10.5, dw*0.07, l*0.03, 3.0, bevel_width=0.2))
    
    # Wing Bridges (Port/Starboard overhangs)
    objs.append(add_box(ix - dw*0.12, iy + 8.0, fd_h + 6.5, dw*0.06, 1.5, 0.4))
    objs.append(add_box(ix + dw*0.08, iy + 5.0, fd_h + 6.5, dw*0.04, 2.0, 0.4))

    # Integrated Funnel (Raked)
    fx, fy = ix + 1.2, iy - 6.0
    objs += create_funnel(fx, fy, fd_h + 5.0, dw*0.08, 14.0, w, rake=-10)
    
    # Mast Structure
    objs += create_mast(ix, iy - 2.0, fd_h + 10.0, w, 22.0, tripod=True)
    # Radar Arrays (SK and SC)
    objs.append(add_box(ix, iy - 2.0, fd_h + 28.0, 5.0, 0.4, 4.0)) # SK Radar
    objs.append(add_box(ix, iy + 4.0, fd_h + 18.0, 3.0, 0.3, 2.0)) # SC Radar
    # Rangefinders
    objs.append(add_cyl(ix - 1.5, iy + 10.0, fd_h + 12.0, 1.4, 1.2, 16))

    # --- ARMAMENT: 5"/38 Twin Turrets (Starboard) ---
    # Placed on sponsons forward and aft of the island
    turret_y_positions = [iy + l*0.14, iy + l*0.09, iy - l*0.11, iy - l*0.16]
    for ty in turret_y_positions:
        # Barbettes
        bx = ix - 2.5
        objs.append(add_cyl(bx, ty, fd_h - 1.0, 3.8, 2.5, 32))
        # Turrets (using default builder)
        objs += create_turret(ty, l, w, fd_h + 1.5, 2, 0.8, False, 'bb')

    # --- ELEVATORS ---
    # 1. Forward Center
    objs.append(add_box(0, l*0.28, fd_h - 0.2, dw*0.45, 9.0, 0.4))
    # 2. Aft Center
    objs.append(add_box(0, -l*0.25, fd_h - 0.2, dw*0.45, 9.0, 0.4))
    # 3. Deck-Edge Elevator (Port Side)
    objs.append(add_beveled_box(-dw - 3.5, l*0.05, fd_h - 0.5, 6.0, 10.0, 0.8, bevel_width=0.3))
    # Support trusses for deck-edge elevator
    for i in [-1, 0, 1]:
        objs.append(add_cyl(-dw, l*0.05 + i*7.0, fd_h - 6.0, 0.6, 10.0, 8))

    # --- AA GALLERIES & SPONSONS ---
    # Distributed along the hull edges
    aa_positions = [
        (dw + 2.0, l*0.4), (dw + 2.0, l*0.25), (dw + 2.0, -l*0.35), (dw + 2.0, -l*0.45), # Starboard
        (-dw - 2.0, l*0.42), (-dw - 2.0, l*0.2), (-dw - 2.0, -l*0.15), (-dw - 2.0, -l*0.4) # Port
    ]
    for (ax, ay) in aa_positions:
        objs += create_aa_tub(ax, ay, fd_h - 2.5, w*0.15)
        # Sponson support
        objs.append(add_cone(ax * 0.8, ay, fd_h - 6.0, 0.5, 2.5, 4.0))

    # --- DECK DETAILS & CRANE ---
    # Main Aircraft Crane (Aft of Island)
    cx, cy = ix + 1.5, iy - 18.0
    objs.append(add_cyl(cx, cy, fd_h, 1.8, 3.0, 16)) # Crane base
    objs.append(add_cyl_y(cx, cy, fd_h + 3.0, 0.5, 15.0, elev_deg=35)) # Main Boom
    
    # Catapults (Port and Starboard bow)
    for sx in [-dw*0.3, dw*0.3]:
        marking_objs.append(add_box(sx, l*0.4, fd_h + 0.02, 0.8, l*0.1, 0.05))

    # --- DECK MARKINGS ---
    # Centerline dashed marking
    for i in range(25):
        my = l * 0.48 - (i * l * 0.04)
        marking_objs.append(add_box(0, my, fd_h + 0.05, 0.6, l*0.015, 0.01))
    
    # Elevator borders
    marking_objs.append(add_box(0, l*0.28, fd_h + 0.03, dw*0.48, 9.4, 0.01))
    marking_objs.append(add_box(0, -l*0.25, fd_h + 0.03, dw*0.48, 9.4, 0.01))
    
    # Landing "V" and Stern markings
    marking_objs.append(add_box(0, -dl + 5.0, fd_h + 0.05, dw*0.8, 0.5, 0.01))
    
    # Bow Number "9" (Simplified)
    marking_objs.append(add_box(0, l*0.45, fd_h + 0.05, 2.0, 3.0, 0.02))

    return objs, marking_objs