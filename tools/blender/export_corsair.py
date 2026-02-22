"""
Export a mid-poly F4U Corsair fighter model (~1500-2000 polys).
Smooth cylinders (24-32 segments), proper wing taper, clean cockpit.
Usage: blender --background --python export_corsair.py
"""
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
from ship_generator import (clear_scene, add_box, add_cyl_y, add_cyl, add_cone,
                             join_objects, create_material, finalize_model)
import bpy

output_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
os.makedirs(output_dir, exist_ok=True)

def create_corsair():
    """Mid-poly F4U Corsair — distinctive gull wing, ~1500-2000 polys."""
    objs = []
    # F4U Corsair real dimensions (meters)
    l = 10.3   # length
    w = 12.5   # wingspan  
    h = 4.5    # height
    
    fuse_r = 0.68  # fuselage radius
    fuse_z = h * 0.28  # fuselage center height
    
    # ── FUSELAGE — 5 smooth sections ──────────────────
    # Engine bay (widest, behind cowl)
    objs.append(add_cyl_y(0, l*0.28, fuse_z, fuse_r*1.02, l*0.12, 24))
    # Forward fuselage (cockpit area)
    objs.append(add_cyl_y(0, l*0.16, fuse_z, fuse_r, l*0.14, 24))
    # Main fuselage
    objs.append(add_cyl_y(0, l*0.02, fuse_z, fuse_r*0.95, l*0.16, 24))
    # Mid-aft taper
    objs.append(add_cyl_y(0, -l*0.14, fuse_z*1.03, fuse_r*0.78, l*0.16, 24))
    # Aft taper
    objs.append(add_cyl_y(0, -l*0.28, fuse_z*1.06, fuse_r*0.55, l*0.14, 20))
    # Tail boom
    objs.append(add_cyl_y(0, -l*0.40, fuse_z*1.10, fuse_r*0.38, l*0.12, 16))
    # Dorsal spine fairing
    objs.append(add_box(0, -l*0.12, fuse_z + fuse_r*0.70, fuse_r*0.28, l*0.28, fuse_r*0.32))
    
    # ── ENGINE COWLING — smooth radial cowl ───────────
    cowl_y = l * 0.35
    cowl_r = fuse_r * 1.15
    objs.append(add_cyl_y(0, cowl_y, fuse_z, cowl_r, l*0.07, 32))
    # Cowl lip (front ring)
    objs.append(add_cyl_y(0, cowl_y + l*0.04, fuse_z, cowl_r*1.05, l*0.012, 32))
    # Air intake scoop (chin)
    objs.append(add_box(0, cowl_y + l*0.02, fuse_z - cowl_r*0.75, cowl_r*0.25, l*0.05, cowl_r*0.18))
    
    # ── PROPELLER — spinner + 3 blades ────────────────
    prop_y = l * 0.42
    objs.append(add_cone(0, prop_y + l*0.02, fuse_z, fuse_r*0.28, fuse_r*0.06, l*0.05, 12))
    objs.append(add_cyl_y(0, prop_y, fuse_z, fuse_r*0.20, l*0.02, 12))
    blade_len = w * 0.20
    blade_w = l * 0.018
    blade_t = 0.025
    for i in range(3):
        angle = i * (2 * math.pi / 3)
        bx = math.cos(angle) * blade_len * 0.5
        bz = fuse_z + math.sin(angle) * blade_len * 0.5
        # Inner blade
        objs.append(add_box(bx*0.4, prop_y + l*0.008, fuse_z + (bz-fuse_z)*0.4,
                           blade_len*0.25, blade_w*1.2, blade_t*1.3))
        # Outer blade (thinner, tapered)
        objs.append(add_box(bx*0.85, prop_y + l*0.004, fuse_z + (bz-fuse_z)*0.85,
                           blade_len*0.22, blade_w*0.8, blade_t))
    
    # ── WINGS — INVERTED GULL (Corsair signature) ─────
    wing_z = h * 0.24
    wing_thick = 0.10
    
    # Center section (between fuselage)
    center_span = w * 0.08
    center_chord = l * 0.22
    objs.append(add_box(0, l*0.06, wing_z, center_span, center_chord, wing_thick*1.4))
    
    for s in [-1, 1]:
        # Inner panel (DIHEDRAL DOWN — the gull dip) 
        inner_span = w * 0.08
        inner_x = center_span + inner_span*0.5
        objs.append(add_box(s*inner_x, l*0.055, wing_z - 0.20,
                           inner_span, center_chord*0.95, wing_thick*1.3))
        
        # Wing root fairing (smooth blend to fuselage)
        objs.append(add_box(s*(center_span*0.9), l*0.06, wing_z - 0.05,
                           center_span*0.15, center_chord*0.80, wing_thick*1.0))
        
        # Mid panel (transition — starts angling up)
        mid_span = w * 0.10
        mid_x = center_span + inner_span + mid_span*0.5
        objs.append(add_box(s*mid_x, l*0.045, wing_z - 0.12,
                           mid_span, center_chord*0.88, wing_thick*1.1))
        
        # Outer panel 1 (standard dihedral up)
        outer1_span = w * 0.10
        outer1_x = center_span + inner_span + mid_span + outer1_span*0.5
        objs.append(add_box(s*outer1_x, l*0.035, wing_z + 0.05,
                           outer1_span, center_chord*0.75, wing_thick*0.9))
        
        # Outer panel 2 (further taper)
        outer2_span = w * 0.08
        outer2_x = center_span + inner_span + mid_span + outer1_span + outer2_span*0.5
        objs.append(add_box(s*outer2_x, l*0.025, wing_z + 0.18,
                           outer2_span, center_chord*0.58, wing_thick*0.7))
        
        # Wingtip (rounded)
        tip_x = center_span + inner_span + mid_span + outer1_span + outer2_span
        objs.append(add_cyl(s*tip_x, l*0.02, wing_z + 0.24,
                           center_chord*0.22, wing_thick*0.5, 12))
        
        # Aileron (trailing edge outer panels)
        objs.append(add_box(s*(outer1_x + outer1_span*0.2), 
                           l*0.035 - center_chord*0.38, wing_z + 0.10,
                           outer1_span*0.6 + outer2_span*0.3, center_chord*0.12, wing_thick*0.3))
        
        # Flap (trailing edge inner panels)
        objs.append(add_box(s*(inner_x + inner_span*0.3),
                           l*0.055 - center_chord*0.42, wing_z - 0.18,
                           inner_span*0.7, center_chord*0.14, wing_thick*0.35))
        
        # Landing gear bulge (retracted, under inner wing)
        objs.append(add_box(s*(center_span + inner_span*0.4), l*0.08, 
                           wing_z - 0.20 - wing_thick*0.8,
                           inner_span*0.25, center_chord*0.22, wing_thick*0.6))
    
    # ── COCKPIT CANOPY — bubble style ─────────────────
    # Windscreen (angled)
    objs.append(add_box(0, l*0.20, fuse_z + fuse_r*0.68, fuse_r*0.55, l*0.025, fuse_r*0.42))
    # Main canopy (smooth dome)
    objs.append(add_cyl_y(0, l*0.13, fuse_z + fuse_r*0.55, fuse_r*0.62, l*0.06, 16))
    objs.append(add_cyl_y(0, l*0.06, fuse_z + fuse_r*0.50, fuse_r*0.58, l*0.06, 16))
    # Rear fairing
    objs.append(add_cyl_y(0, -l*0.01, fuse_z + fuse_r*0.42, fuse_r*0.48, l*0.06, 12))
    # Canopy frame rails
    for s in [-1, 1]:
        objs.append(add_box(s*fuse_r*0.42, l*0.08, fuse_z + fuse_r*0.82,
                           fuse_r*0.035, l*0.18, fuse_r*0.035))
    
    # ── TAIL EMPENNAGE ────────────────────────────────
    tail_y = -l * 0.43
    tail_z = fuse_z * 1.12
    
    # Horizontal stabilizer (tapered)
    hstab_span = w * 0.16
    hstab_chord = l * 0.10
    hstab_t = h * 0.012
    objs.append(add_box(0, tail_y, tail_z, hstab_span, hstab_chord, hstab_t))
    for s in [-1, 1]:
        objs.append(add_box(s*hstab_span*0.85, tail_y + hstab_chord*0.05, tail_z,
                           hstab_span*0.18, hstab_chord*0.60, hstab_t*0.7))
    # Elevators
    objs.append(add_box(0, tail_y - hstab_chord*0.40, tail_z,
                       hstab_span*0.85, hstab_chord*0.18, hstab_t*0.7))
    
    # Vertical stabilizer (tall, tapered)
    vstab_h = h * 0.35
    vstab_chord = l * 0.14
    vstab_t = w * 0.012
    objs.append(add_box(0, tail_y - l*0.01, tail_z + vstab_h*0.5, vstab_t, vstab_chord, vstab_h))
    objs.append(add_box(0, tail_y, tail_z + vstab_h*0.82, vstab_t*0.8, vstab_chord*0.55, vstab_h*0.22))
    # Rudder
    objs.append(add_box(0, tail_y - vstab_chord*0.38, tail_z + vstab_h*0.45,
                       vstab_t*0.6, vstab_chord*0.18, vstab_h*0.80))
    # Dorsal fin fillet
    objs.append(add_box(0, tail_y + vstab_chord*0.12, tail_z - vstab_h*0.05,
                       vstab_t*1.4, vstab_chord*0.25, vstab_h*0.18))
    
    # Tailhook (carrier ops)
    objs.append(add_cyl_y(0, tail_y - l*0.02, tail_z - h*0.08, fuse_r*0.03, l*0.08, 6))
    
    # ── EXHAUST (simplified — 2 stubs per side) ───────
    for s in [-1, 1]:
        for j in range(2):
            objs.append(add_cyl_y(s*cowl_r*0.55, cowl_y - l*0.03 - j*l*0.025,
                                  fuse_z - fuse_r*0.35,
                                  fuse_r*0.04, l*0.025, 8))
    
    # ── WING GUNS (subtle bulges) ─────────────────────
    for s in [-1, 1]:
        gun_x = center_span + w*0.08 + w*0.10 + w*0.05
        objs.append(add_cyl_y(s*gun_x, l*0.06, wing_z + wing_thick*0.25,
                             fuse_r*0.025, l*0.06, 8))
        objs.append(add_cyl_y(s*(gun_x + w*0.025), l*0.06, wing_z + wing_thick*0.25,
                             fuse_r*0.025, l*0.06, 8))
    
    # ── JOIN & FINALIZE ───────────────────────────────
    aircraft = join_objects(objs, "aircraft_corsair")
    mat = create_material("Corsair_Mat", (0.12, 0.15, 0.30, 1.0), metallic=0.4, roughness=0.5)
    if aircraft.data.materials:
        aircraft.data.materials[0] = mat
    else:
        aircraft.data.materials.append(mat)
    finalize_model(aircraft)
    
    poly_count = len(aircraft.data.polygons)
    vert_count = len(aircraft.data.vertices)
    print(f"✈️ Corsair v3: {poly_count} polys, {vert_count} verts")
    return aircraft


# ── EXPORT ──
clear_scene()
corsair = create_corsair()

bpy.ops.object.select_all(action='DESELECT')
corsair.select_set(True)
bpy.context.view_layer.objects.active = corsair

out_path = os.path.join(output_dir, "aircraft_corsair_v2.glb")
try:
    bpy.ops.export_scene.gltf(
        filepath=out_path, export_format='GLB',
        use_selection=True, export_apply=True,
        export_normals=True, export_draco_mesh_compression_enable=False,
    )
except:
    bpy.ops.export_scene.gltf(
        filepath=out_path, export_format='GLB',
        use_selection=True, export_normals=True,
    )
print(f"✅ Exported aircraft_corsair_v2.glb to {out_path}")
