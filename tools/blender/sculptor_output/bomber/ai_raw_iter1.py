```python
def create_aircraft(aircraft_type):
    objs = []
    # TBF Avenger dimensions: 12.2m length, 16.5m wingspan, 5.0m height
    l, w, h = 12.2, 16.5, 5.0
    
    # ── FUSELAGE & TORPEDO BAY ────────────────────────────
    # Main streamlined body
    fuse_z = h * 0.1
    fuse_r = w * 0.075
    objs.append(add_fuselage(0, 0, fuse_z, l * 0.9, fuse_r, nose_taper=0.15, tail_taper=0.85))
    
    # Deep internal torpedo bay (lower bulge)
    objs.append(add_beveled_box(0, l * 0.08, fuse_z - h * 0.12, fuse_r * 0.9, l * 0.45, h * 0.2, 0.4))
    
    # ── ENGINE & COWLING ──────────────────────────────────
    cowl_y = l * 0.42
    cowl_r = fuse_r * 1.05
    # Main Cowling
    objs.append(add_cyl_y(0, cowl_y, fuse_z, cowl_r, l * 0.12, 32))
    # Cowl lip (tapered front)
    objs.append(add_cyl_y(0, cowl_y + l * 0.06, fuse_z, cowl_r * 0.85, l * 0.03, 32))
    
    # Propeller
    objs.append(add_propeller(0, cowl_y + l * 0.08, fuse_z, w * 0.11, blades=3, hub_radius=0.15))
    
    # ── COCKPIT CANOPY (Greenhouse) ───────────────────────
    canopy_y = l * 0.15
    canopy_z = fuse_z + fuse_r * 0.7
    objs.append(add_canopy(0, canopy_y, canopy_z, l * 0.38, fuse_r * 1.1, h * 0.15, style='greenhouse'))
    
    # Dorsal Turret (Ball turret at the rear of the canopy)
    turret_y = -l * 0.05
    turret_z = fuse_z + fuse_r * 0.8
    objs.append(add_cyl(0, turret_y, turret_z, fuse_r * 0.45, h * 0.12, 24))
    # Turret Machine Gun
    objs.append(add_cyl_y(0, turret_y - l * 0.05, turret_z + h * 0.08, 0.04, l * 0.08, 8))

    # ── WINGS (Mid-wing monoplane) ────────────────────────
    wing_z = fuse_z - h * 0.02
    wing_root_y = l * 0.08
    # Left and Right wings with dihedral and sweep
    objs.append(add_wing(fuse_r * 0.8, wing_root_y, wing_z, w * 0.45, l * 0.28, l * 0.14, thickness=0.12, sweep=3, dihedral=5, side='right'))
    objs.append(add_wing(-fuse_r * 0.8, wing_root_y, wing_z, w * 0.45, l * 0.28, l * 0.14, thickness=0.12, sweep=3, dihedral=5, side='left'))
    
    # Wing hinge lines (for folding wings)
    for s in [-1, 1]:
        objs.append(add_box(s * w * 0.22, wing_root_y - l * 0.02, wing_z, w * 0.005, l * 0.25, h * 0.05))

    # ── TAIL SECTION ──────────────────────────────────────
    tail_y = -l * 0.45
    # Vertical Stabilizer (Large and angular)
    objs.append(add_tail_surface(0, tail_y, fuse_z + h * 0.15, h * 0.55, l * 0.22, thickness=0.05, vertical=True))
    # Horizontal Stabilizers
    objs.append(add_tail_surface(0, tail_y + l * 0.05, fuse_z + h * 0.05, w * 0.22, l * 0.18, thickness=0.04, vertical=False))

    # ── DETAILS ───────────────────────────────────────────
    # Tail wheel
    objs.append(add_cyl(0, tail_y + l * 0.1, fuse_z - h * 0.2, 0.15, 0.3, 12))
    # Arresting Hook
    objs.append(add_cyl_y(0, tail_y + l * 0.05, fuse_z - h * 0.15, 0.03, l * 0.15, 6))
    # Antenna Mast
    objs.append(add_cyl(0, l * 0.25, canopy_z + h * 0.15, 0.04, h * 0.15, 8))
    # Exhaust stacks
    for s in [-1, 1]:
        objs.append(add_cyl_y(s * cowl_r * 0.8, cowl_y - l * 0.1, fuse_z - fuse_r * 0.7, 0.08, l * 0.12, 8))
    # Pitot tube
    objs.append(add_cyl_y(w * 0.48, l * 0.05, wing_z, 0.02, l * 0.05, 6))

    # ── JOIN & FINALIZE ───────────────────────────────────
    aircraft = join_objects(objs, f"TBF_Avenger")
    # Navy Dark Blue-Grey Paint Scheme
    mat = create_material("US_Navy_Blue", (0.18, 0.24, 0.32, 1.0), metallic=0.1, roughness=0.7)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
    
    finalize_model(aircraft)
    return aircraft
```