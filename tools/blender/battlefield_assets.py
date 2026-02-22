"""
Battlefield Assets Generator — Phase 61
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/battlefield_assets.py

Generates 8 high-detail battlefield environment models:
  1. env_trench.glb       — Dug-in fighting position with sandbags
  2. env_pillbox.glb      — Reinforced concrete MG bunker
  3. env_bridge_stone.glb  — Arched stone river crossing
  4. env_bridge_wooden.glb — Pontoon/Bailey bridge
  5. env_church_ruin.glb   — Destroyed church with bell tower
  6. env_windmill.glb      — European landmark windmill
  7. env_crater_cluster.glb — Overlapping shell craters
  8. env_barbed_wire.glb   — Wire obstacle segment
"""

import bpy
import bmesh
import math
import os
import random
from mathutils import Vector, Matrix

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")

# ═══════════════════════════════════════════════════════
# UTILITIES
# ═══════════════════════════════════════════════════════

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for b in bpy.data.meshes:
        if b.users == 0: bpy.data.meshes.remove(b)
    for b in bpy.data.materials:
        if b.users == 0: bpy.data.materials.remove(b)

def mat(name, color, rough=0.85, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs['Base Color'].default_value = color
    bsdf.inputs['Roughness'].default_value = rough
    bsdf.inputs['Metallic'].default_value = metal
    return m

def add_box(bm, cx, cy, cz, sx, sy, sz):
    verts = bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        if v.select:
            v.co.x = v.co.x * sx + cx
            v.co.y = v.co.y * sy + cy
            v.co.z = v.co.z * sz + cz

def add_box_obj(name, cx, cy, cz, sx, sy, sz, material=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(cx, cy, cz), scale=(sx, sy, sz))
    obj = bpy.context.active_object
    obj.name = name
    if material: obj.data.materials.append(material)
    return obj

def add_cyl_obj(name, cx, cy, cz, r, h, segs=16, material=None, axis='Z'):
    bpy.ops.mesh.primitive_cylinder_add(vertices=segs, radius=r, depth=h, location=(cx, cy, cz))
    obj = bpy.context.active_object
    obj.name = name
    if axis == 'X': obj.rotation_euler = (0, math.pi/2, 0)
    elif axis == 'Y': obj.rotation_euler = (math.pi/2, 0, 0)
    if material: obj.data.materials.append(material)
    return obj

def join_all():
    bpy.ops.object.select_all(action='SELECT')
    if len(bpy.context.selected_objects) > 1:
        bpy.context.view_layer.objects.active = bpy.context.selected_objects[0]
        bpy.ops.object.join()
    obj = bpy.context.active_object
    bpy.ops.object.shade_smooth()
    return obj

def export_glb(filepath):
    bpy.ops.export_scene.gltf(
        filepath=filepath, export_format='GLB',
        export_apply=True, export_yup=True,
        export_materials='EXPORT'
    )
    sz = os.path.getsize(filepath) / 1024
    print(f"  → {os.path.basename(filepath)} ({sz:.0f} KB)")

def displace_verts(obj, strength=0.05):
    """Add subtle noise to vertices for organic feel."""
    mesh = obj.data
    for v in mesh.vertices:
        v.co.x += (random.random() - 0.5) * strength
        v.co.y += (random.random() - 0.5) * strength
        v.co.z += (random.random() - 0.5) * strength * 0.5

# ═══════════════════════════════════════════════════════
# 1. TRENCH
# ═══════════════════════════════════════════════════════

def generate_trench():
    """Dug-in fighting position — 20m long trench with sandbag parapets."""
    print("[GEN] Trench...")
    clear_scene()
    
    dirt = mat("trench_dirt", (0.35, 0.28, 0.18, 1))
    sandbag = mat("trench_sandbag", (0.45, 0.40, 0.30, 1))
    wood = mat("trench_wood", (0.40, 0.30, 0.15, 1))
    
    length = 20.0
    width = 2.5
    depth = 2.0
    
    # Ground surrounding area
    add_box_obj("ground", 0, -0.5, 0, length + 6, 1, width + 6, dirt)
    
    # Trench walls (left and right)
    add_box_obj("wall_l", 0, -depth/2, -width/2, length, depth, 0.3, dirt)
    add_box_obj("wall_r", 0, -depth/2, width/2, length, depth, 0.3, dirt)
    
    # Trench floor — duckboards
    for i in range(int(length / 1.5)):
        x = -length/2 + 0.75 + i * 1.5
        add_box_obj(f"board_{i}", x, -depth + 0.1, 0, 0.6, 0.08, width * 0.8, wood)
    
    # Sandbag parapet rows (front and back)
    for side_z in [-width/2 - 0.5, width/2 + 0.5]:
        for layer in range(3):
            for i in range(int(length / 0.8)):
                x = -length/2 + 0.4 + i * 0.8 + (layer % 2) * 0.4
                y = layer * 0.25
                obj = add_box_obj(f"sb_{side_z}_{layer}_{i}", x, y, side_z, 0.6, 0.2, 0.35, sandbag)
                obj.rotation_euler.y = random.uniform(-0.05, 0.05)
    
    # Firestep
    add_box_obj("firestep", 0, -depth + 0.6, -width/2 + 0.3, length * 0.9, 0.15, 0.6, wood)
    
    # Support posts
    for i in range(5):
        x = -length/2 + 2 + i * 4
        add_cyl_obj(f"post_{i}", x, -depth/2, -width/2 + 0.1, 0.06, depth, 8, wood)
        add_cyl_obj(f"post2_{i}", x, -depth/2, width/2 - 0.1, 0.06, depth, 8, wood)
    
    obj = join_all()
    displace_verts(obj, 0.03)
    return obj

# ═══════════════════════════════════════════════════════
# 2. PILLBOX
# ═══════════════════════════════════════════════════════

def generate_pillbox():
    """Reinforced concrete MG bunker with firing slit."""
    print("[GEN] Pillbox...")
    clear_scene()
    
    concrete = mat("pillbox_concrete", (0.55, 0.53, 0.50, 1), rough=0.95)
    metal = mat("pillbox_metal", (0.30, 0.30, 0.28, 1), rough=0.6, metal=0.8)
    
    w, d, h = 4.0, 3.5, 2.2
    wall = 0.5
    
    # Main body
    add_box_obj("body", 0, h/2, 0, w, h, d, concrete)
    
    # Hollow interior (slightly smaller)
    inner = add_box_obj("inner", 0, h/2 + wall/2, 0, w - wall*2, h - wall, d - wall*2, concrete)
    
    # Boolean subtract for interior
    mod = bpy.data.objects["body"].modifiers.new(name="Hollow", type='BOOLEAN')
    mod.operation = 'DIFFERENCE'
    mod.object = inner
    bpy.context.view_layer.objects.active = bpy.data.objects["body"]
    bpy.ops.object.modifier_apply(modifier="Hollow")
    bpy.data.objects.remove(inner)
    
    # Firing slit (front)
    add_box_obj("slit", 0, h * 0.6, -d/2, w * 0.7, 0.3, wall + 0.2, concrete)
    slit = bpy.context.active_object
    mod = bpy.data.objects["body"].modifiers.new(name="Slit", type='BOOLEAN')
    mod.operation = 'DIFFERENCE'
    mod.object = slit
    bpy.context.view_layer.objects.active = bpy.data.objects["body"]
    bpy.ops.object.modifier_apply(modifier="Slit")
    bpy.data.objects.remove(slit)
    
    # Roof — slightly angled (deflect shells)
    add_box_obj("roof", 0, h + 0.15, 0, w + 0.3, 0.3, d + 0.3, concrete)
    
    # Entrance (rear)
    add_box_obj("entrance_frame", 0, h * 0.45, d/2, 1.0, h * 0.7, wall * 0.5, metal)
    
    # Camouflage netting support posts
    for x_off in [-w/2 - 0.2, w/2 + 0.2]:
        add_cyl_obj(f"camo_post_{x_off}", x_off, h + 0.8, 0, 0.04, 1.6, 8, metal)
    
    # Sandbag reinforcement around base
    for i in range(12):
        angle = i * math.pi * 2 / 12
        sx = math.cos(angle) * (w/2 + 0.5)
        sz = math.sin(angle) * (d/2 + 0.5)
        sb_mat = mat(f"sb_{i}", (0.45, 0.40, 0.30, 1))
        add_box_obj(f"sandbag_{i}", sx, 0.15, sz, 0.6, 0.25, 0.35, sb_mat)
    
    obj = join_all()
    displace_verts(obj, 0.02)
    return obj

# ═══════════════════════════════════════════════════════
# 3. STONE BRIDGE
# ═══════════════════════════════════════════════════════

def generate_stone_bridge():
    """Arched stone bridge for river crossings — 15m span."""
    print("[GEN] Stone Bridge...")
    clear_scene()
    
    stone = mat("bridge_stone", (0.50, 0.48, 0.42, 1), rough=0.9)
    
    span = 15.0
    width_b = 5.0
    arch_h = 4.0
    
    # Arch — create via curve approximation with boxes
    segs = 16
    for i in range(segs):
        a0 = math.pi * i / segs
        a1 = math.pi * (i + 1) / segs
        x0, y0 = math.cos(a0) * span/2, math.sin(a0) * arch_h
        x1, y1 = math.cos(a1) * span/2, math.sin(a1) * arch_h
        cx = (x0 + x1) / 2
        cy = (y0 + y1) / 2
        dx = x1 - x0
        dy = y1 - y0
        ln = math.sqrt(dx*dx + dy*dy)
        ang = math.atan2(dy, dx)
        obj = add_box_obj(f"arch_{i}", cx, cy, 0, ln, 0.8, width_b, stone)
        obj.rotation_euler.y = -ang  # Blender Z-up
    
    # Road surface on top
    add_box_obj("road", 0, arch_h + 0.2, 0, span * 0.9, 0.3, width_b, stone)
    
    # Side walls / railings
    for z_off in [-width_b/2, width_b/2]:
        add_box_obj(f"railing_{z_off}", 0, arch_h + 0.8, z_off, span * 0.85, 0.8, 0.25, stone)
        # Railing posts
        for i in range(6):
            x = -span * 0.4 + i * span * 0.16
            add_box_obj(f"post_{z_off}_{i}", x, arch_h + 0.5, z_off, 0.2, 1.0, 0.2, stone)
    
    # Abutments (sides)
    for x_off in [-span/2 - 0.5, span/2 + 0.5]:
        add_box_obj(f"abut_{x_off}", x_off, arch_h/2, 0, 1.5, arch_h + 1, width_b + 1, stone)
    
    obj = join_all()
    displace_verts(obj, 0.03)
    return obj

# ═══════════════════════════════════════════════════════
# 4. WOODEN BRIDGE
# ═══════════════════════════════════════════════════════

def generate_wooden_bridge():
    """Pontoon/Bailey-style wooden bridge — 12m span."""
    print("[GEN] Wooden Bridge...")
    clear_scene()
    
    wood = mat("bridge_wood", (0.45, 0.32, 0.18, 1), rough=0.9)
    metal_m = mat("bridge_metal", (0.35, 0.35, 0.32, 1), rough=0.5, metal=0.7)
    
    span = 12.0
    width_b = 4.0
    
    # Main beams (2 I-beam girders)
    for z_off in [-width_b/2 + 0.3, width_b/2 - 0.3]:
        add_box_obj(f"beam_{z_off}", 0, 0.4, z_off, span, 0.6, 0.3, metal_m)
    
    # Cross-bracing
    for i in range(int(span / 1.2)):
        x = -span/2 + 0.6 + i * 1.2
        add_box_obj(f"cross_{i}", x, 0.1, 0, 0.12, 0.08, width_b - 0.4, wood)
    
    # Deck planks
    for i in range(int(span / 0.35)):
        x = -span/2 + 0.175 + i * 0.35
        add_box_obj(f"plank_{i}", x, 0.75, 0, 0.3, 0.06, width_b - 0.6, wood)
    
    # Side rails
    for z_off in [-width_b/2, width_b/2]:
        add_box_obj(f"rail_{z_off}", 0, 1.3, z_off, span, 0.08, 0.08, wood)
        # Rail posts
        for i in range(7):
            x = -span/2 + 1.0 + i * (span - 2) / 6
            add_cyl_obj(f"rpost_{z_off}_{i}", x, 1.0, z_off, 0.04, 0.8, 8, wood)
    
    # Support trestles (A-frames)
    for x_off in [-span/3, 0, span/3]:
        for z_off in [-width_b/2 + 0.5, width_b/2 - 0.5]:
            obj = add_cyl_obj(f"trestle_{x_off}_{z_off}", x_off, -0.5, z_off, 0.08, 2.0, 8, wood)
            obj.rotation_euler.x = 0.15 * (1 if z_off > 0 else -1)
    
    obj = join_all()
    return obj

# ═══════════════════════════════════════════════════════
# 5. CHURCH RUIN
# ═══════════════════════════════════════════════════════

def generate_church_ruin():
    """Destroyed church — broken walls, collapsed roof, bell tower stump."""
    print("[GEN] Church Ruin...")
    clear_scene()
    
    stone = mat("church_stone", (0.60, 0.55, 0.48, 1), rough=0.95)
    wood = mat("church_wood", (0.38, 0.28, 0.15, 1))
    rubble_m = mat("church_rubble", (0.50, 0.45, 0.38, 1))
    
    # Foundation
    add_box_obj("foundation", 0, 0.25, 0, 12, 0.5, 7, stone)
    
    # Nave walls (broken heights)
    for z_off, tag in [(-3.5, "l"), (3.5, "r")]:
        for i in range(6):
            x = -5 + i * 2
            h = random.uniform(2.5, 5.0) if i != 0 and i != 5 else random.uniform(1.5, 3.0)
            add_box_obj(f"wall_{tag}_{i}", x, h/2 + 0.5, z_off, 1.8, h, 0.4, stone)
    
    # Front wall with door opening
    add_box_obj("front_l", -5.5, 2.0, -1.5, 0.4, 4.0, 2.5, stone)
    add_box_obj("front_r", -5.5, 2.0, 1.5, 0.4, 4.0, 2.5, stone)
    add_box_obj("front_top", -5.5, 4.0, 0, 0.4, 1.5, 3.0, stone)
    
    # Bell tower stump (rear)
    tower_h = random.uniform(5, 8)
    add_box_obj("tower", 5, tower_h/2, 0, 3.5, tower_h, 3.5, stone)
    # Tower interior hollow
    inner = add_box_obj("tower_inner", 5, tower_h/2 + 0.3, 0, 2.5, tower_h, 2.5, stone)
    mod = bpy.data.objects["tower"].modifiers.new("Hollow", 'BOOLEAN')
    mod.operation = 'DIFFERENCE'
    mod.object = inner
    bpy.context.view_layer.objects.active = bpy.data.objects["tower"]
    bpy.ops.object.modifier_apply(modifier="Hollow")
    bpy.data.objects.remove(inner)
    
    # Rubble piles
    for i in range(8):
        x = random.uniform(-4, 4)
        z = random.uniform(-2.5, 2.5)
        s = random.uniform(0.3, 1.0)
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=s, location=(x, s * 0.4, z))
        obj = bpy.context.active_object
        obj.name = f"rubble_{i}"
        obj.data.materials.append(rubble_m)
        displace_verts(obj, s * 0.3)
    
    # Broken roof beams
    for i in range(4):
        x = -3 + i * 2
        angle = random.uniform(-0.3, 0.3)
        obj = add_box_obj(f"beam_{i}", x, random.uniform(1, 3), random.uniform(-1, 1), 0.15, 0.15, 5, wood)
        obj.rotation_euler.x = angle
        obj.rotation_euler.y = random.uniform(-0.2, 0.2)
    
    obj = join_all()
    displace_verts(obj, 0.04)
    return obj

# ═══════════════════════════════════════════════════════
# 6. WINDMILL
# ═══════════════════════════════════════════════════════

def generate_windmill():
    """European landmark windmill — stone tower with sails."""
    print("[GEN] Windmill...")
    clear_scene()
    
    stone = mat("mill_stone", (0.62, 0.58, 0.50, 1), rough=0.9)
    wood = mat("mill_wood", (0.42, 0.32, 0.18, 1))
    sail_m = mat("mill_sail", (0.85, 0.82, 0.75, 1))
    
    # Tower — tapered cylinder
    bpy.ops.mesh.primitive_cone_add(vertices=12, radius1=3.0, radius2=2.2, depth=10, location=(0, 5, 0))
    tower = bpy.context.active_object
    tower.name = "tower"
    tower.data.materials.append(stone)
    
    # Roof — cone cap
    bpy.ops.mesh.primitive_cone_add(vertices=12, radius1=2.8, radius2=0, depth=3, location=(0, 11.5, 0))
    roof = bpy.context.active_object
    roof.name = "roof"
    roof.data.materials.append(wood)
    
    # Door
    add_box_obj("door", 0, 1.2, -3.0, 1.2, 2.2, 0.2, wood)
    
    # Windows (small cubes as frames)
    for h_off in [4, 6.5]:
        for angle in [0, math.pi/2, math.pi, 3*math.pi/2]:
            r = 2.5 if h_off == 4 else 2.3
            x = math.cos(angle) * r
            z = math.sin(angle) * r
            add_box_obj(f"window_{h_off}_{angle:.1f}", x, h_off, z, 0.5, 0.7, 0.15, wood)
    
    # Sail hub
    add_cyl_obj("hub", 0, 8.5, -2.6, 0.3, 0.5, 12, wood, axis='Y')
    
    # Four sails
    sail_len = 6.0
    for i in range(4):
        angle = i * math.pi / 2
        hx = math.cos(angle) * sail_len / 2
        hy = math.sin(angle) * sail_len / 2
        obj = add_box_obj(f"sail_arm_{i}", hx, 8.5 + hy, -3.0, 0.12, sail_len, 0.12, wood)
        obj.rotation_euler.z = angle
        # Sail cloth
        obj2 = add_box_obj(f"sail_cloth_{i}", hx * 0.6, 8.5 + hy * 0.6, -3.1, 0.02, sail_len * 0.4, 1.2, sail_m)
        obj2.rotation_euler.z = angle
    
    # Base platform
    add_box_obj("base", 0, 0.15, 0, 7, 0.3, 7, stone)
    
    obj = join_all()
    return obj

# ═══════════════════════════════════════════════════════
# 7. CRATER CLUSTER
# ═══════════════════════════════════════════════════════

def generate_crater_cluster():
    """Overlapping shell craters with raised mud rims."""
    print("[GEN] Crater Cluster...")
    clear_scene()
    
    dirt = mat("crater_dirt", (0.35, 0.28, 0.18, 1))
    mud = mat("crater_mud", (0.28, 0.22, 0.14, 1))
    
    # Base ground plate
    bpy.ops.mesh.primitive_grid_add(x_subdivisions=40, y_subdivisions=40, size=20, location=(0, 0, 0))
    ground = bpy.context.active_object
    ground.name = "ground"
    ground.data.materials.append(dirt)
    
    # Deform vertices to create craters
    craters = [
        (0, 0, 3.0, 2.0),      # center, big
        (-3, 2, 2.0, 1.5),     # left
        (2.5, -1.5, 2.5, 1.8), # right
        (-1, -3, 1.5, 1.0),    # back-left
        (3.5, 3, 1.8, 1.2),    # far right
    ]
    
    mesh = ground.data
    for v in mesh.vertices:
        for cx, cz, radius, depth in craters:
            dx = v.co.x - cx
            dz = v.co.y - cz  # Grid is X-Y in Blender
            dist = math.sqrt(dx*dx + dz*dz)
            if dist < radius:
                # Depression
                blend = (1 - dist/radius) ** 2
                v.co.z -= depth * blend
            elif dist < radius * 1.4:
                # Raised rim
                rim = 1 - (dist - radius) / (radius * 0.4)
                v.co.z += depth * 0.2 * rim * rim
        # General noise
        v.co.z += (random.random() - 0.5) * 0.15
    
    # Mud puddle discs at crater bottoms
    for cx, cz, r, d in craters[:3]:
        bpy.ops.mesh.primitive_circle_add(vertices=16, radius=r * 0.4, location=(cx, cz, -d * 0.8))
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.fill()
        bpy.ops.object.mode_set(mode='OBJECT')
        bpy.context.active_object.name = f"puddle_{cx}"
        bpy.context.active_object.data.materials.append(mud)
    
    obj = join_all()
    return obj

# ═══════════════════════════════════════════════════════
# 8. BARBED WIRE
# ═══════════════════════════════════════════════════════

def generate_barbed_wire():
    """Wire obstacle segment — posts with stretched wire, ~8m long."""
    print("[GEN] Barbed Wire...")
    clear_scene()
    
    metal_m = mat("wire_metal", (0.35, 0.33, 0.30, 1), rough=0.5, metal=0.8)
    wood = mat("wire_post", (0.40, 0.30, 0.15, 1))
    
    length = 8.0
    post_spacing = 2.0
    num_posts = int(length / post_spacing) + 1
    
    # Posts — angled wooden/metal stakes
    for i in range(num_posts):
        x = -length/2 + i * post_spacing
        # X-shaped frame
        for angle in [-0.3, 0.3]:
            obj = add_cyl_obj(f"post_{i}_{angle}", x, 0.6, 0, 0.04, 1.4, 6, wood)
            obj.rotation_euler.z = angle
    
    # Wire strands — stretched between posts at different heights
    for h in [0.3, 0.6, 0.9, 1.1]:
        for z_off in [-0.15, 0.15]:
            # Wire as thin cylinder
            obj = add_cyl_obj(f"wire_{h}_{z_off}", 0, h, z_off, 0.008, length, 8, metal_m, axis='X')
            # Add sag
            mesh = obj.data
            for v in mesh.vertices:
                # X position determines sag
                t = v.co.y / (length / 2) if length > 0 else 0  # cylinder axis
                sag = (1 - t * t) * 0.08
                v.co.x -= sag  # sag downward
    
    # Barb clusters (small spiky bits at intervals)
    for wire_h in [0.3, 0.6, 0.9]:
        for i in range(int(length / 0.4)):
            x = -length/2 + 0.2 + i * 0.4 + random.uniform(-0.1, 0.1)
            bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=0.02, location=(x, wire_h, 0))
            obj = bpy.context.active_object
            obj.name = f"barb_{wire_h}_{i}"
            obj.data.materials.append(metal_m)
    
    # Tangled loose wire on ground
    for i in range(3):
        x = random.uniform(-length/3, length/3)
        z = random.uniform(-0.5, 0.5)
        bpy.ops.mesh.primitive_torus_add(major_radius=0.3, minor_radius=0.008, 
                                          major_segments=12, minor_segments=4,
                                          location=(x, 0.05, z))
        obj = bpy.context.active_object
        obj.name = f"loose_{i}"
        obj.data.materials.append(metal_m)
        obj.rotation_euler = (random.uniform(0, math.pi), random.uniform(0, 0.3), random.uniform(0, math.pi))
    
    obj = join_all()
    return obj

# ═══════════════════════════════════════════════════════
# MAIN
# ═══════════════════════════════════════════════════════

GENERATORS = [
    ("env_trench", generate_trench),
    ("env_pillbox", generate_pillbox),
    ("env_bridge_stone", generate_stone_bridge),
    ("env_bridge_wooden", generate_wooden_bridge),
    ("env_church_ruin", generate_church_ruin),
    ("env_windmill", generate_windmill),
    ("env_crater_cluster", generate_crater_cluster),
    ("env_barbed_wire", generate_barbed_wire),
]

if __name__ == "__main__":
    print("=" * 60)
    print("  BATTLEFIELD ASSETS GENERATOR — Phase 61")
    print("=" * 60)
    
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    
    for name, gen_func in GENERATORS:
        try:
            gen_func()
            filepath = os.path.join(OUTPUT_DIR, f"{name}.glb")
            export_glb(filepath)
        except Exception as e:
            print(f"  [ERROR] {name}: {e}")
    
    print("\n" + "=" * 60)
    print(f"  Generated {len(GENERATORS)} battlefield assets")
    print("=" * 60)
