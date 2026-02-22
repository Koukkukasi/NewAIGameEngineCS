"""
Procedural Building Generator for AI Game Engine
Generates parametric buildings with PBR materials and exports as GLB.

Usage (Blender 5.0+):
    blender --background --python building_generator.py -- --style village --floors 2
    blender --background --python building_generator.py -- --all
    blender --background --python building_generator.py -- --style ruins --floors 1

Styles: village, urban, industrial, ruins
"""

import bpy
import bmesh
import math
import random
import sys
import os

# ═══════════════════════════════════════════════════
# CONFIGURATION
# ═══════════════════════════════════════════════════

STYLES = {
    "village": {
        "wall_color": (0.82, 0.75, 0.65, 1.0),  # Cream plaster
        "roof_color": (0.55, 0.25, 0.15, 1.0),   # Terracotta
        "roof_type": "gable",
        "window_count": (2, 3),
        "door_width": 1.2,
        "wall_thickness": 0.3,
        "base_width": (6, 10),
        "base_depth": (5, 8),
        "floor_height": 3.0,
        "has_chimney": True,
        "has_shutters": True,
    },
    "urban": {
        "wall_color": (0.6, 0.55, 0.5, 1.0),     # Gray concrete
        "roof_color": (0.3, 0.3, 0.35, 1.0),      # Dark slate
        "roof_type": "flat",
        "window_count": (3, 5),
        "door_width": 1.5,
        "wall_thickness": 0.35,
        "base_width": (8, 14),
        "base_depth": (8, 12),
        "floor_height": 3.2,
        "has_chimney": False,
        "has_shutters": False,
    },
    "industrial": {
        "wall_color": (0.45, 0.42, 0.4, 1.0),    # Steel gray
        "roof_color": (0.35, 0.3, 0.28, 1.0),     # Rusty metal
        "roof_type": "shed",
        "window_count": (4, 6),
        "door_width": 2.5,
        "wall_thickness": 0.25,
        "base_width": (12, 20),
        "base_depth": (10, 16),
        "floor_height": 4.0,
        "has_chimney": True,
        "has_shutters": False,
    },
    "ruins": {
        "wall_color": (0.5, 0.45, 0.4, 1.0),     # Weathered stone
        "roof_color": (0.4, 0.35, 0.3, 1.0),
        "roof_type": "none",
        "window_count": (1, 3),
        "door_width": 1.3,
        "wall_thickness": 0.4,
        "base_width": (5, 9),
        "base_depth": (4, 7),
        "floor_height": 2.5,
        "has_chimney": False,
        "has_shutters": False,
    },
}

OUTPUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Games", "TankGame", "Assets", "Models")

# ═══════════════════════════════════════════════════
# MATERIAL HELPERS
# ═══════════════════════════════════════════════════

def create_pbr_material(name, base_color, roughness=0.7, metallic=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = base_color
        bsdf.inputs["Roughness"].default_value = roughness
        bsdf.inputs["Metallic"].default_value = metallic
    return mat

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for mesh in bpy.data.meshes:
        bpy.data.meshes.remove(mesh)
    for mat in bpy.data.materials:
        bpy.data.materials.remove(mat)

# ═══════════════════════════════════════════════════
# BUILDING GENERATION
# ═══════════════════════════════════════════════════

def generate_building(style_name, floors=1, seed=42):
    random.seed(seed)
    style = STYLES[style_name]
    
    clear_scene()
    
    w = random.uniform(*style["base_width"])
    d = random.uniform(*style["base_depth"])
    fh = style["floor_height"]
    total_h = fh * floors
    wt = style["wall_thickness"]
    
    # Materials
    wall_mat = create_pbr_material(f"{style_name}_wall", style["wall_color"], roughness=0.85)
    roof_mat = create_pbr_material(f"{style_name}_roof", style["roof_color"], roughness=0.65)
    floor_mat = create_pbr_material(f"{style_name}_floor", (0.35, 0.3, 0.25, 1.0), roughness=0.9)
    frame_mat = create_pbr_material(f"{style_name}_frame", (0.3, 0.22, 0.15, 1.0), roughness=0.7)
    
    all_objects = []
    
    # --- WALLS (outer shell) ---
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, total_h / 2))
    walls = bpy.context.active_object
    walls.name = f"{style_name}_walls"
    walls.scale = (w, d, total_h)
    walls.data.materials.append(wall_mat)
    all_objects.append(walls)
    
    # Inner hollow (subtract from walls using boolean or just add inner box)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, total_h / 2 + wt))
    inner = bpy.context.active_object
    inner.scale = (w - wt * 2, d - wt * 2, total_h)
    inner.data.materials.append(floor_mat)
    all_objects.append(inner)
    
    # --- DOOR ---
    door_w = style["door_width"]
    door_h = 2.2
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, -d / 2 - 0.01, door_h / 2))
    door = bpy.context.active_object
    door.name = f"{style_name}_door"
    door.scale = (door_w, 0.1, door_h)
    door.data.materials.append(frame_mat)
    all_objects.append(door)
    
    # Door frame
    frame_thickness = 0.12
    for side_x in [-door_w / 2 - frame_thickness / 2, door_w / 2 + frame_thickness / 2]:
        bpy.ops.mesh.primitive_cube_add(size=1, location=(side_x, -d / 2 - 0.02, door_h / 2))
        frame = bpy.context.active_object
        frame.scale = (frame_thickness, 0.15, door_h + 0.1)
        frame.data.materials.append(frame_mat)
        all_objects.append(frame)
    
    # --- WINDOWS ---
    win_count = random.randint(*style["window_count"])
    win_w = 0.8
    win_h = 1.2
    
    for floor_idx in range(floors):
        y_base = floor_idx * fh + fh * 0.5
        
        # Front windows
        spacing = w / (win_count + 1)
        for i in range(win_count):
            wx = -w / 2 + spacing * (i + 1)
            bpy.ops.mesh.primitive_cube_add(size=1, location=(wx, -d / 2 - 0.02, y_base))
            win = bpy.context.active_object
            win.name = f"window_f{floor_idx}_{i}"
            win.scale = (win_w, 0.08, win_h)
            win.data.materials.append(frame_mat)
            all_objects.append(win)
            
            # Shutters
            if style["has_shutters"]:
                for sx in [-1, 1]:
                    bpy.ops.mesh.primitive_cube_add(size=1,
                        location=(wx + sx * (win_w / 2 + 0.15), -d / 2 - 0.05, y_base))
                    shutter = bpy.context.active_object
                    shutter.scale = (0.25, 0.04, win_h * 0.95)
                    shutter.data.materials.append(frame_mat)
                    all_objects.append(shutter)
        
        # Side windows (fewer)
        side_wins = max(1, win_count - 1)
        side_spacing = d / (side_wins + 1)
        for i in range(side_wins):
            wz = -d / 2 + side_spacing * (i + 1)
            for side in [-1, 1]:
                bpy.ops.mesh.primitive_cube_add(size=1,
                    location=(side * w / 2 + side * 0.02, wz, y_base))
                win = bpy.context.active_object
                win.scale = (0.08, win_w * 0.8, win_h)
                win.data.materials.append(frame_mat)
                all_objects.append(win)
    
    # --- ROOF ---
    if style["roof_type"] == "gable":
        # Triangular prism roof
        roof_h = w * 0.35
        roof_overhang = 0.4
        
        mesh = bpy.data.meshes.new("roof_mesh")
        bm = bmesh.new()
        
        # Gable vertices
        v0 = bm.verts.new((-w / 2 - roof_overhang, -d / 2 - roof_overhang, total_h))
        v1 = bm.verts.new((w / 2 + roof_overhang, -d / 2 - roof_overhang, total_h))
        v2 = bm.verts.new((w / 2 + roof_overhang, d / 2 + roof_overhang, total_h))
        v3 = bm.verts.new((-w / 2 - roof_overhang, d / 2 + roof_overhang, total_h))
        v4 = bm.verts.new((0, -d / 2 - roof_overhang, total_h + roof_h))
        v5 = bm.verts.new((0, d / 2 + roof_overhang, total_h + roof_h))
        
        bm.faces.new([v0, v1, v4])   # Front gable
        bm.faces.new([v2, v3, v5])   # Back gable
        bm.faces.new([v0, v4, v5, v3])  # Left slope
        bm.faces.new([v1, v2, v5, v4])  # Right slope
        
        bm.to_mesh(mesh)
        bm.free()
        
        roof = bpy.data.objects.new("roof", mesh)
        bpy.context.collection.objects.link(roof)
        roof.data.materials.append(roof_mat)
        all_objects.append(roof)
        
    elif style["roof_type"] == "flat":
        bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, total_h + 0.15))
        roof = bpy.context.active_object
        roof.name = "roof_flat"
        roof.scale = (w + 0.2, d + 0.2, 0.3)
        roof.data.materials.append(roof_mat)
        all_objects.append(roof)
        
    elif style["roof_type"] == "shed":
        # Single-slope roof
        mesh = bpy.data.meshes.new("shed_roof")
        bm = bmesh.new()
        oh = 0.5
        v0 = bm.verts.new((-w / 2 - oh, -d / 2 - oh, total_h))
        v1 = bm.verts.new((w / 2 + oh, -d / 2 - oh, total_h))
        v2 = bm.verts.new((w / 2 + oh, d / 2 + oh, total_h))
        v3 = bm.verts.new((-w / 2 - oh, d / 2 + oh, total_h))
        v4 = bm.verts.new((-w / 2 - oh, -d / 2 - oh, total_h + w * 0.2))
        v5 = bm.verts.new((-w / 2 - oh, d / 2 + oh, total_h + w * 0.2))
        
        bm.faces.new([v0, v1, v2, v3])  # Bottom
        bm.faces.new([v4, v5, v3, v0])  # Left wall
        bm.faces.new([v4, v0, v1])      # Front tri
        bm.faces.new([v5, v2, v3])      # Back tri (reversed)
        bm.faces.new([v4, v1, v2, v5])  # Slope
        
        bm.to_mesh(mesh)
        bm.free()
        
        roof = bpy.data.objects.new("shed_roof", mesh)
        bpy.context.collection.objects.link(roof)
        roof.data.materials.append(roof_mat)
        all_objects.append(roof)
    
    # --- CHIMNEY ---
    if style["has_chimney"] and style["roof_type"] != "none":
        cx = w * 0.3
        bpy.ops.mesh.primitive_cube_add(size=1, location=(cx, 0, total_h + 1.5))
        chimney = bpy.context.active_object
        chimney.name = "chimney"
        chimney.scale = (0.5, 0.5, 2.0)
        chimney.data.materials.append(
            create_pbr_material("chimney_mat", (0.5, 0.35, 0.3, 1.0), roughness=0.9))
        all_objects.append(chimney)
    
    # --- RUINS damage (remove random wall sections) ---
    if style_name == "ruins":
        # Add rubble pile
        for i in range(random.randint(3, 7)):
            rx = random.uniform(-w / 2, w / 2)
            ry = random.uniform(-d / 2, d / 2)
            bpy.ops.mesh.primitive_cube_add(size=1,
                location=(rx, ry, random.uniform(0.1, 0.5)))
            rubble = bpy.context.active_object
            rubble.name = f"rubble_{i}"
            s = random.uniform(0.2, 0.8)
            rubble.scale = (s, s * random.uniform(0.5, 1.5), s * 0.5)
            rubble.rotation_euler = (random.uniform(0, 0.3), random.uniform(0, 0.3), random.uniform(0, 6.28))
            rubble.data.materials.append(wall_mat)
            all_objects.append(rubble)
    
    # --- JOIN ALL ---
    bpy.ops.object.select_all(action='DESELECT')
    for obj in all_objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = all_objects[0]
    bpy.ops.object.join()
    
    final = bpy.context.active_object
    final.name = f"building_{style_name}_{floors}f"
    
    # Apply transforms
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    
    return final

def export_building(name):
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    path = os.path.join(OUTPUT_DIR, f"{name}.glb")
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format='GLB',
        use_selection=True,
        export_apply=True,
    )
    print(f"  Exported: {path}")

# ═══════════════════════════════════════════════════
# MAIN
# ═══════════════════════════════════════════════════

def main():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []
    
    if "--all" in argv:
        for style in STYLES:
            for floors in range(1, 3 if style != "ruins" else 2):
                name = f"building_{style}_{floors}f"
                print(f"\nGenerating {name}...")
                obj = generate_building(style, floors)
                bpy.ops.object.select_all(action='DESELECT')
                obj.select_set(True)
                export_building(name)
        print(f"\nDone! Generated {sum(2 if s != 'ruins' else 1 for s in STYLES)} buildings")
    else:
        style = "village"
        floors = 1
        for i, arg in enumerate(argv):
            if arg == "--style" and i + 1 < len(argv):
                style = argv[i + 1]
            elif arg == "--floors" and i + 1 < len(argv):
                floors = int(argv[i + 1])
        
        name = f"building_{style}_{floors}f"
        print(f"Generating {name}...")
        obj = generate_building(style, floors, seed=random.randint(0, 9999))
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        export_building(name)

if __name__ == "__main__":
    main()
