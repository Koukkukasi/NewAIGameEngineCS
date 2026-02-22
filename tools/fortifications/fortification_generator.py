"""
Procedural Fortification Generator for AI Game Engine
Generates military fortifications: bunkers, trenches, tank traps, sandbag walls, barbed wire.

Usage (Blender 5.0+):
    blender --background --python fortification_generator.py -- --all
    blender --background --python fortification_generator.py -- --type bunker
    blender --background --python fortification_generator.py -- --type trench --length 20

Types: bunker, trench, tank_trap, sandbag_wall, barbed_wire, pillbox
"""

import bpy
import bmesh
import math
import random
import sys
import os

OUTPUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Games", "TankGame", "Assets", "Models")

# ═══════════════════════════════════════════════════
# MATERIALS
# ═══════════════════════════════════════════════════

def create_mat(name, color, roughness=0.8, metallic=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = color
        bsdf.inputs["Roughness"].default_value = roughness
        bsdf.inputs["Metallic"].default_value = metallic
    return mat

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for m in bpy.data.meshes: bpy.data.meshes.remove(m)
    for m in bpy.data.materials: bpy.data.materials.remove(m)

# ═══════════════════════════════════════════════════
# FORTIFICATION GENERATORS
# ═══════════════════════════════════════════════════

def generate_bunker(seed=42):
    """Concrete bunker with firing slit and entrance."""
    random.seed(seed)
    clear_scene()
    
    concrete = create_mat("concrete", (0.55, 0.52, 0.48, 1.0), roughness=0.9)
    dark_concrete = create_mat("dark_concrete", (0.35, 0.33, 0.3, 1.0), roughness=0.95)
    
    objs = []
    w, d, h = 4.0, 3.0, 2.0
    wall_t = 0.5
    
    # Main body
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, h / 2))
    body = bpy.context.active_object
    body.scale = (w, d, h)
    body.data.materials.append(concrete)
    objs.append(body)
    
    # Interior void
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, h / 2 + 0.1))
    void = bpy.context.active_object
    void.scale = (w - wall_t * 2, d - wall_t * 2, h - wall_t)
    void.data.materials.append(dark_concrete)
    objs.append(void)
    
    # Firing slit (narrow horizontal opening)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, -d / 2 - 0.01, h * 0.6))
    slit = bpy.context.active_object
    slit.scale = (w * 0.6, 0.1, 0.2)
    slit.data.materials.append(dark_concrete)
    objs.append(slit)
    
    # Entrance (rear)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, d / 2 + 0.01, h * 0.4))
    entrance = bpy.context.active_object
    entrance.scale = (1.0, 0.1, h * 0.7)
    entrance.data.materials.append(dark_concrete)
    objs.append(entrance)
    
    # Earth mound on top
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=8, radius=2.5, location=(0, 0, h))
    mound = bpy.context.active_object
    mound.scale = (1.0, 0.8, 0.3)
    mound.data.materials.append(create_mat("earth", (0.35, 0.28, 0.18, 1.0), roughness=0.95))
    objs.append(mound)
    
    return join_objects(objs, "bunker")

def generate_trench(length=10, seed=42):
    """Zigzag trench with fire steps and parapet."""
    random.seed(seed)
    clear_scene()
    
    earth = create_mat("trench_earth", (0.4, 0.3, 0.2, 1.0), roughness=0.95)
    wood = create_mat("trench_wood", (0.45, 0.32, 0.2, 1.0), roughness=0.85)
    
    objs = []
    segments = max(2, length // 3)
    trench_w = 1.2
    trench_d = 1.8
    
    x = 0
    for i in range(segments):
        seg_len = 3.0 + random.uniform(-0.5, 0.5)
        # Zigzag offset
        z_off = (i % 2) * 1.5 - 0.75
        
        # Trench cut (sunken box)
        bpy.ops.mesh.primitive_cube_add(size=1, location=(x + seg_len / 2, z_off, -trench_d / 2))
        cut = bpy.context.active_object
        cut.scale = (seg_len, trench_w, trench_d)
        cut.data.materials.append(earth)
        objs.append(cut)
        
        # Parapet (raised earth on both sides)
        for side in [-1, 1]:
            bpy.ops.mesh.primitive_cube_add(size=1,
                location=(x + seg_len / 2, z_off + side * (trench_w / 2 + 0.3), 0.25))
            parapet = bpy.context.active_object
            parapet.scale = (seg_len, 0.5, 0.5)
            parapet.data.materials.append(earth)
            objs.append(parapet)
        
        # Wooden duckboards
        for j in range(int(seg_len)):
            bpy.ops.mesh.primitive_cube_add(size=1,
                location=(x + j + 0.5, z_off, -trench_d + 0.05))
            board = bpy.context.active_object
            board.scale = (0.8, trench_w * 0.9, 0.05)
            board.data.materials.append(wood)
            objs.append(board)
        
        x += seg_len
    
    return join_objects(objs, "trench")

def generate_tank_trap(count=4, seed=42):
    """Czech hedgehog anti-tank obstacles."""
    random.seed(seed)
    clear_scene()
    
    metal = create_mat("trap_metal", (0.4, 0.38, 0.35, 1.0), roughness=0.6, metallic=0.8)
    objs = []
    
    for i in range(count):
        cx = i * 2.5
        # Three crossed I-beams
        for angle in [0, 60, 120]:
            rad = math.radians(angle)
            bpy.ops.mesh.primitive_cube_add(size=1, location=(cx, 0, 0.8))
            beam = bpy.context.active_object
            beam.scale = (0.1, 0.1, 1.6)
            beam.rotation_euler = (rad, math.radians(35), 0)
            beam.data.materials.append(metal)
            objs.append(beam)
    
    return join_objects(objs, "tank_trap")

def generate_sandbag_wall(length=6, height=3, seed=42):
    """Stacked sandbag wall."""
    random.seed(seed)
    clear_scene()
    
    sand = create_mat("sandbag", (0.65, 0.55, 0.4, 1.0), roughness=0.9)
    objs = []
    
    bag_w = 0.5
    bag_h = 0.2
    bag_d = 0.3
    
    rows = height
    cols = int(length / bag_w)
    
    for row in range(rows):
        offset = (row % 2) * bag_w * 0.5  # Brick pattern offset
        for col in range(cols):
            x = col * bag_w + offset + random.uniform(-0.02, 0.02)
            y = random.uniform(-0.02, 0.02)
            z = row * bag_h
            
            bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, z + bag_h / 2))
            bag = bpy.context.active_object
            # Slight random scaling for organic look
            bag.scale = (
                bag_w * random.uniform(0.9, 1.0),
                bag_d * random.uniform(0.85, 1.0),
                bag_h * random.uniform(0.85, 1.0)
            )
            bag.rotation_euler = (0, 0, random.uniform(-0.05, 0.05))
            bag.data.materials.append(sand)
            objs.append(bag)
    
    return join_objects(objs, "sandbag_wall")

def generate_barbed_wire(length=8, seed=42):
    """Barbed wire fence posts with wire strands."""
    random.seed(seed)
    clear_scene()
    
    wood = create_mat("post_wood", (0.4, 0.3, 0.2, 1.0), roughness=0.85)
    wire_mat = create_mat("wire", (0.5, 0.48, 0.45, 1.0), roughness=0.4, metallic=0.9)
    objs = []
    
    post_spacing = 2.0
    post_count = int(length / post_spacing) + 1
    post_h = 1.2
    
    for i in range(post_count):
        x = i * post_spacing
        # Post
        bpy.ops.mesh.primitive_cylinder_add(radius=0.04, depth=post_h, location=(x, 0, post_h / 2))
        post = bpy.context.active_object
        post.data.materials.append(wood)
        objs.append(post)
        
        # Wire strands between posts
        if i < post_count - 1:
            for h_pct in [0.3, 0.6, 0.9]:
                wire_y = post_h * h_pct
                bpy.ops.mesh.primitive_cylinder_add(
                    radius=0.008, depth=post_spacing,
                    location=(x + post_spacing / 2, 0, wire_y))
                wire = bpy.context.active_object
                wire.rotation_euler = (0, math.radians(90), 0)
                wire.data.materials.append(wire_mat)
                objs.append(wire)
    
    return join_objects(objs, "barbed_wire")

def generate_pillbox(seed=42):
    """Small octagonal concrete pillbox with firing ports."""
    random.seed(seed)
    clear_scene()
    
    concrete = create_mat("pillbox_concrete", (0.5, 0.48, 0.44, 1.0), roughness=0.9)
    dark = create_mat("pillbox_dark", (0.2, 0.18, 0.15, 1.0), roughness=0.95)
    objs = []
    
    # Main octagonal body
    bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=2.0, depth=2.0, location=(0, 0, 1.0))
    body = bpy.context.active_object
    body.data.materials.append(concrete)
    objs.append(body)
    
    # Roof (slightly wider)
    bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=2.15, depth=0.3, location=(0, 0, 2.15))
    roof = bpy.context.active_object
    roof.data.materials.append(concrete)
    objs.append(roof)
    
    # Firing ports (4 directions)
    for angle in [0, 90, 180, 270]:
        rad = math.radians(angle)
        px = math.cos(rad) * 2.01
        py = math.sin(rad) * 2.01
        bpy.ops.mesh.primitive_cube_add(size=1, location=(px, py, 1.2))
        port = bpy.context.active_object
        port.scale = (0.6, 0.1 if angle % 180 == 0 else 0.6, 0.15)
        if angle % 180 != 0:
            port.scale = (0.1, 0.6, 0.15)
        port.data.materials.append(dark)
        objs.append(port)
    
    return join_objects(objs, "pillbox")

# ═══════════════════════════════════════════════════
# HELPERS
# ═══════════════════════════════════════════════════

def join_objects(objs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    final = bpy.context.active_object
    final.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return final

def export_glb(name):
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    path = os.path.join(OUTPUT_DIR, f"{name}.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB',
        use_selection=True, export_apply=True)
    print(f"  Exported: {path}")

# ═══════════════════════════════════════════════════
# MAIN
# ═══════════════════════════════════════════════════

GENERATORS = {
    "bunker": generate_bunker,
    "trench": lambda seed=42: generate_trench(length=12, seed=seed),
    "tank_trap": lambda seed=42: generate_tank_trap(count=4, seed=seed),
    "sandbag_wall": lambda seed=42: generate_sandbag_wall(length=6, height=3, seed=seed),
    "barbed_wire": lambda seed=42: generate_barbed_wire(length=8, seed=seed),
    "pillbox": generate_pillbox,
}

def main():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []
    
    if "--all" in argv:
        for fort_type, gen_fn in GENERATORS.items():
            print(f"\nGenerating {fort_type}...")
            obj = gen_fn(seed=42)
            bpy.ops.object.select_all(action='DESELECT')
            obj.select_set(True)
            export_glb(fort_type)
        print(f"\nDone! Generated {len(GENERATORS)} fortifications")
    else:
        fort_type = "bunker"
        for i, arg in enumerate(argv):
            if arg == "--type" and i + 1 < len(argv):
                fort_type = argv[i + 1]
        
        if fort_type in GENERATORS:
            print(f"Generating {fort_type}...")
            obj = GENERATORS[fort_type](seed=random.randint(0, 9999))
            bpy.ops.object.select_all(action='DESELECT')
            obj.select_set(True)
            export_glb(fort_type)
        else:
            print(f"Unknown type: {fort_type}. Available: {', '.join(GENERATORS.keys())}")

if __name__ == "__main__":
    main()
