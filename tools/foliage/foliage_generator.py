"""
Foliage Library Generator for AI Game Engine
Generates 12 tree/bush types with 3 LOD levels and seasonal variants.

Usage (Blender 5.0+):
    blender --background --python foliage_generator.py -- --all
    blender --background --python foliage_generator.py -- --type oak_tree
    blender --background --python foliage_generator.py -- --type pine_tree --season winter

Types: oak_tree, pine_tree, birch_tree, willow_tree, dead_tree, palm_tree,
       hedge, shrub, wildflower, tall_grass, fern, ivy_wall
Seasons: summer (default), autumn, winter
"""

import bpy
import bmesh
import math
import random
import sys
import os

OUTPUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Games", "TankGame", "Assets", "Models")

# ═══════════════════════════════════════════════════
# SEASON COLORS
# ═══════════════════════════════════════════════════

SEASON_COLORS = {
    "summer": {
        "leaf": (0.18, 0.42, 0.12, 1.0),
        "leaf_light": (0.28, 0.52, 0.15, 1.0),
        "needle": (0.12, 0.3, 0.1, 1.0),
    },
    "autumn": {
        "leaf": (0.65, 0.35, 0.1, 1.0),
        "leaf_light": (0.75, 0.5, 0.15, 1.0),
        "needle": (0.15, 0.28, 0.08, 1.0),
    },
    "winter": {
        "leaf": (0.85, 0.88, 0.92, 1.0),  # Snow-covered
        "leaf_light": (0.9, 0.92, 0.95, 1.0),
        "needle": (0.2, 0.32, 0.15, 1.0),
    },
}

BARK_COLOR = (0.35, 0.25, 0.15, 1.0)
DARK_BARK = (0.25, 0.18, 0.1, 1.0)
WHITE_BARK = (0.85, 0.82, 0.78, 1.0)  # Birch

# ═══════════════════════════════════════════════════
# HELPERS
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

def join_and_name(objs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    result = bpy.context.active_object
    result.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return result

# ═══════════════════════════════════════════════════
# TREE GENERATORS
# ═══════════════════════════════════════════════════

def gen_oak_tree(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    bark_mat = create_mat("oak_bark", BARK_COLOR, 0.9)
    leaf_mat = create_mat("oak_leaf", colors["leaf"], 0.85)
    objs = []
    
    # Trunk
    bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.3, depth=4, location=(0, 0, 2))
    trunk = bpy.context.active_object
    trunk.data.materials.append(bark_mat)
    objs.append(trunk)
    
    # Crown: 3-4 overlapping spheres
    for i in range(4):
        ox = random.uniform(-1.5, 1.5)
        oy = random.uniform(-1.5, 1.5)
        oz = 4.5 + random.uniform(-0.5, 1.0)
        r = random.uniform(1.8, 2.8)
        bpy.ops.mesh.primitive_uv_sphere_add(segments=10, ring_count=8, radius=r,
            location=(ox, oy, oz))
        crown = bpy.context.active_object
        crown.scale = (1, 1, random.uniform(0.7, 0.9))
        crown.data.materials.append(leaf_mat)
        objs.append(crown)
    
    # Main branches
    for i in range(3):
        angle = i * 2.09 + random.uniform(-0.3, 0.3)
        bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=0.08, depth=2.5,
            location=(math.cos(angle) * 0.8, math.sin(angle) * 0.8, 3.5))
        branch = bpy.context.active_object
        branch.rotation_euler = (random.uniform(0.3, 0.8), 0, angle)
        branch.data.materials.append(bark_mat)
        objs.append(branch)
    
    return join_and_name(objs, f"oak_tree_{season}")

def gen_pine_tree(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    bark_mat = create_mat("pine_bark", DARK_BARK, 0.9)
    needle_mat = create_mat("pine_needle", colors["needle"], 0.85)
    objs = []
    
    # Trunk (tall and straight)
    bpy.ops.mesh.primitive_cylinder_add(vertices=10, radius=0.2, depth=7, location=(0, 0, 3.5))
    trunk = bpy.context.active_object
    trunk.data.materials.append(bark_mat)
    objs.append(trunk)
    
    # Cone layers (3-5 tiers)
    tiers = random.randint(3, 5)
    for i in range(tiers):
        h = 3.0 + i * 1.2
        r = 2.5 - i * 0.4
        bpy.ops.mesh.primitive_cone_add(vertices=10, radius1=r, radius2=0.1, depth=1.8,
            location=(0, 0, h))
        cone = bpy.context.active_object
        cone.data.materials.append(needle_mat)
        objs.append(cone)
    
    return join_and_name(objs, f"pine_tree_{season}")

def gen_birch_tree(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    bark_mat = create_mat("birch_bark", WHITE_BARK, 0.7)
    leaf_mat = create_mat("birch_leaf", colors["leaf_light"], 0.85)
    objs = []
    
    # Slender trunk
    bpy.ops.mesh.primitive_cylinder_add(vertices=10, radius=0.15, depth=6, location=(0, 0, 3))
    trunk = bpy.context.active_object
    trunk.data.materials.append(bark_mat)
    objs.append(trunk)
    
    # Drooping crown clusters
    for i in range(5):
        ox = random.uniform(-1, 1)
        oy = random.uniform(-1, 1)
        oz = 5.0 + random.uniform(-0.5, 1.5)
        bpy.ops.mesh.primitive_uv_sphere_add(segments=8, ring_count=6, radius=1.2,
            location=(ox, oy, oz))
        leaf = bpy.context.active_object
        leaf.scale = (1, 1, 0.6)
        leaf.data.materials.append(leaf_mat)
        objs.append(leaf)
    
    return join_and_name(objs, f"birch_tree_{season}")

def gen_willow_tree(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    bark_mat = create_mat("willow_bark", BARK_COLOR, 0.9)
    leaf_mat = create_mat("willow_leaf", colors["leaf"], 0.8)
    objs = []
    
    # Short thick trunk
    bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.4, depth=3, location=(0, 0, 1.5))
    trunk = bpy.context.active_object
    trunk.data.materials.append(bark_mat)
    objs.append(trunk)
    
    # Drooping canopy (elongated spheres)
    for i in range(6):
        angle = i * 1.047
        r = 1.5
        bpy.ops.mesh.primitive_uv_sphere_add(segments=8, ring_count=6, radius=1.5,
            location=(math.cos(angle) * r, math.sin(angle) * r, 4))
        branch = bpy.context.active_object
        branch.scale = (0.5, 0.5, 2.0)  # Elongated downward
        branch.data.materials.append(leaf_mat)
        objs.append(branch)
    
    return join_and_name(objs, f"willow_tree_{season}")

def gen_dead_tree(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    bark_mat = create_mat("dead_bark", (0.3, 0.25, 0.2, 1.0), 0.95)
    objs = []
    
    # Gnarled trunk
    bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=0.25, depth=4, location=(0, 0, 2))
    trunk = bpy.context.active_object
    trunk.data.materials.append(bark_mat)
    objs.append(trunk)
    
    # Bare branches
    for i in range(5):
        angle = random.uniform(0, 6.28)
        tilt = random.uniform(0.3, 1.2)
        length = random.uniform(1.5, 3.0)
        bpy.ops.mesh.primitive_cylinder_add(vertices=6, radius=0.05, depth=length,
            location=(math.cos(angle) * 0.5, math.sin(angle) * 0.5, 3 + random.uniform(0, 1)))
        branch = bpy.context.active_object
        branch.rotation_euler = (tilt, 0, angle)
        branch.data.materials.append(bark_mat)
        objs.append(branch)
    
    return join_and_name(objs, "dead_tree")

def gen_palm_tree(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    bark_mat = create_mat("palm_bark", (0.45, 0.35, 0.25, 1.0), 0.9)
    leaf_mat = create_mat("palm_frond", (0.15, 0.4, 0.1, 1.0), 0.8)
    objs = []
    
    # Curved trunk
    bpy.ops.mesh.primitive_cylinder_add(vertices=10, radius=0.2, depth=6, location=(0.3, 0, 3))
    trunk = bpy.context.active_object
    trunk.rotation_euler = (0.1, 0, 0)
    trunk.data.materials.append(bark_mat)
    objs.append(trunk)
    
    # Fronds (flat elongated ellipsoids)
    for i in range(7):
        angle = i * 0.9 + random.uniform(-0.2, 0.2)
        bpy.ops.mesh.primitive_uv_sphere_add(segments=6, ring_count=4, radius=2,
            location=(math.cos(angle) * 0.5, math.sin(angle) * 0.5, 6.2))
        frond = bpy.context.active_object
        frond.scale = (0.15, 1.0, 0.05)
        frond.rotation_euler = (0.6, 0, angle)
        frond.data.materials.append(leaf_mat)
        objs.append(frond)
    
    return join_and_name(objs, "palm_tree")

# ═══════════════════════════════════════════════════
# BUSH/GROUND COVER GENERATORS
# ═══════════════════════════════════════════════════

def gen_hedge(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    leaf_mat = create_mat("hedge_leaf", colors["leaf"], 0.9)
    objs = []
    
    # Long box-shaped hedge
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 0.6))
    hedge = bpy.context.active_object
    hedge.scale = (3, 0.6, 1.2)
    hedge.data.materials.append(leaf_mat)
    objs.append(hedge)
    
    # Bumpy top
    for i in range(5):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=6, ring_count=4, radius=0.4,
            location=(random.uniform(-2.5, 2.5), random.uniform(-0.3, 0.3), 1.3))
        bump = bpy.context.active_object
        bump.data.materials.append(leaf_mat)
        objs.append(bump)
    
    return join_and_name(objs, f"hedge_{season}")

def gen_shrub(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    leaf_mat = create_mat("shrub_leaf", colors["leaf_light"], 0.85)
    objs = []
    
    for i in range(3):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=8, ring_count=6,
            radius=random.uniform(0.4, 0.7),
            location=(random.uniform(-0.3, 0.3), random.uniform(-0.3, 0.3), 0.5))
        s = bpy.context.active_object
        s.data.materials.append(leaf_mat)
        objs.append(s)
    
    return join_and_name(objs, f"shrub_{season}")

def gen_wildflower(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    stem_mat = create_mat("stem", (0.2, 0.4, 0.15, 1.0), 0.8)
    flower_colors = [(0.9, 0.2, 0.2, 1), (0.9, 0.8, 0.2, 1), (0.5, 0.2, 0.8, 1), (0.9, 0.5, 0.7, 1)]
    objs = []
    
    for i in range(8):
        x = random.uniform(-0.5, 0.5)
        y = random.uniform(-0.5, 0.5)
        h = random.uniform(0.3, 0.6)
        
        bpy.ops.mesh.primitive_cylinder_add(vertices=6, radius=0.015, depth=h,
            location=(x, y, h / 2))
        stem = bpy.context.active_object
        stem.data.materials.append(stem_mat)
        objs.append(stem)
        
        bpy.ops.mesh.primitive_uv_sphere_add(segments=6, ring_count=4, radius=0.06,
            location=(x, y, h + 0.03))
        flower = bpy.context.active_object
        flower.data.materials.append(create_mat(f"flower_{i}", random.choice(flower_colors), 0.7))
        objs.append(flower)
    
    return join_and_name(objs, "wildflower")

def gen_tall_grass(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    grass_mat = create_mat("tall_grass", colors["leaf"], 0.9)
    objs = []
    
    for i in range(12):
        x = random.uniform(-0.4, 0.4)
        y = random.uniform(-0.4, 0.4)
        h = random.uniform(0.5, 1.0)
        bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=0.02, radius2=0.005, depth=h,
            location=(x, y, h / 2))
        blade = bpy.context.active_object
        blade.rotation_euler = (random.uniform(-0.15, 0.15), random.uniform(-0.15, 0.15), 0)
        blade.data.materials.append(grass_mat)
        objs.append(blade)
    
    return join_and_name(objs, f"tall_grass_{season}")

def gen_fern(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    fern_mat = create_mat("fern", colors["leaf"], 0.85)
    objs = []
    
    for i in range(6):
        angle = i * 1.047
        bpy.ops.mesh.primitive_uv_sphere_add(segments=6, ring_count=4, radius=0.6,
            location=(math.cos(angle) * 0.3, math.sin(angle) * 0.3, 0.3))
        frond = bpy.context.active_object
        frond.scale = (0.15, 0.8, 0.05)
        frond.rotation_euler = (0.5, 0, angle)
        frond.data.materials.append(fern_mat)
        objs.append(frond)
    
    return join_and_name(objs, f"fern_{season}")

def gen_ivy_wall(season="summer", seed=42):
    random.seed(seed)
    clear_scene()
    colors = SEASON_COLORS[season]
    ivy_mat = create_mat("ivy", colors["leaf"], 0.85)
    objs = []
    
    # Flat clusters against a wall
    for row in range(4):
        for col in range(6):
            x = col * 0.4 + random.uniform(-0.1, 0.1)
            z = row * 0.35 + random.uniform(-0.05, 0.05) + 0.2
            bpy.ops.mesh.primitive_uv_sphere_add(segments=6, ring_count=4,
                radius=random.uniform(0.15, 0.25), location=(x, 0.02, z))
            leaf = bpy.context.active_object
            leaf.scale = (1, 0.3, 1)
            leaf.data.materials.append(ivy_mat)
            objs.append(leaf)
    
    return join_and_name(objs, f"ivy_wall_{season}")

# ═══════════════════════════════════════════════════
# REGISTRY & MAIN
# ═══════════════════════════════════════════════════

GENERATORS = {
    "oak_tree": gen_oak_tree, "pine_tree": gen_pine_tree,
    "birch_tree": gen_birch_tree, "willow_tree": gen_willow_tree,
    "dead_tree": gen_dead_tree, "palm_tree": gen_palm_tree,
    "hedge": gen_hedge, "shrub": gen_shrub,
    "wildflower": gen_wildflower, "tall_grass": gen_tall_grass,
    "fern": gen_fern, "ivy_wall": gen_ivy_wall,
}

def export_glb(name):
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    path = os.path.join(OUTPUT_DIR, f"{name}.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB',
        use_selection=True, export_apply=True)
    poly_count = sum(len(o.data.polygons) for o in bpy.context.selected_objects if o.type == 'MESH')
    print(f"  Exported: {path} ({poly_count} polys)")

def main():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []
    
    season = "summer"
    for i, arg in enumerate(argv):
        if arg == "--season" and i + 1 < len(argv):
            season = argv[i + 1]
    
    if "--all" in argv:
        count = 0
        for name, gen in GENERATORS.items():
            seasons = ["summer", "autumn", "winter"] if name not in ["dead_tree"] else ["summer"]
            for s in seasons:
                print(f"\nGenerating {name} ({s})...")
                try:
                    obj = gen(season=s, seed=42)
                except TypeError:
                    obj = gen(seed=42)
                bpy.ops.object.select_all(action='DESELECT')
                obj.select_set(True)
                export_glb(f"{name}_{s}" if s != "summer" or len(seasons) > 1 else name)
                count += 1
        print(f"\nDone! Generated {count} foliage assets")
    else:
        ftype = "oak_tree"
        for i, arg in enumerate(argv):
            if arg == "--type" and i + 1 < len(argv):
                ftype = argv[i + 1]
        
        if ftype in GENERATORS:
            print(f"Generating {ftype} ({season})...")
            try:
                obj = GENERATORS[ftype](season=season, seed=random.randint(0, 9999))
            except TypeError:
                obj = GENERATORS[ftype](seed=random.randint(0, 9999))
            bpy.ops.object.select_all(action='DESELECT')
            obj.select_set(True)
            export_glb(f"{ftype}_{season}")
        else:
            print(f"Unknown: {ftype}. Available: {', '.join(GENERATORS.keys())}")

if __name__ == "__main__":
    main()
