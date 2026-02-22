"""
Procedural Prop Generator for AI Game Engine
Generates environment props (trees, rocks, buildings) as GLB files using Blender.
Outputs multiple LOD variants and PBR materials.

Usage:
    blender --background --python prop_generator.py -- --all
    blender --background --python prop_generator.py -- --prop tree_oak
"""

import bpy
import bmesh
import os
import sys
import math
import random
from mathutils import Vector, Quaternion, Matrix


# ═════════════════════════════════════════════
# CONFIGURATION
# ═════════════════════════════════════════════

OUTPUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Game", "Assets", "Models")

PROPS = {
    "env_tree_oak": {
        "type": "tree",
        "height": 8.0,
        "canopy_radius": 4.0,
        "trunk_radius": 0.3,
        "color_trunk": (0.35, 0.25, 0.15, 1.0),
        "color_canopy": (0.2, 0.45, 0.15, 1.0),
    },
    "env_tree_pine": {
        "type": "pine",
        "height": 10.0,
        "canopy_radius": 2.5,
        "trunk_radius": 0.25,
        "color_trunk": (0.30, 0.22, 0.12, 1.0),
        "color_canopy": (0.12, 0.35, 0.10, 1.0),
    },
    "env_boulder": {
        "type": "boulder",
        "radius": 1.5,
        "color": (0.45, 0.42, 0.38, 1.0),
        "roughness": 0.9,
    },
    "env_village_house": {
        "type": "house",
        "width": 4.0,
        "depth": 6.0,
        "height": 3.5,
        "roof_height": 2.0,
        "color_walls": (0.75, 0.70, 0.60, 1.0),
        "color_roof": (0.50, 0.25, 0.15, 1.0),
    },
    "env_wreck": {
        "type": "wreck",
        "length": 5.0,
        "width": 2.5,
        "height": 1.5,
        "color": (0.35, 0.30, 0.25, 1.0),
        "roughness": 0.95,
    },
}


# ═════════════════════════════════════════════
# MATERIAL HELPERS
# ═════════════════════════════════════════════

def create_pbr_material(name, color, roughness=0.7, metallic=0.0):
    mat = bpy.data.materials.new(name=name)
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
    for mesh in bpy.data.meshes:
        bpy.data.meshes.remove(mesh)
    for mat in bpy.data.materials:
        bpy.data.materials.remove(mat)


# ═════════════════════════════════════════════
# PROP GENERATORS
# ═════════════════════════════════════════════

def generate_tree(config):
    """Generate a deciduous tree with trunk and canopy sphere."""
    height = config["height"]
    trunk_r = config["trunk_radius"]
    canopy_r = config["canopy_radius"]
    
    # Trunk (cylinder)
    bpy.ops.mesh.primitive_cylinder_add(
        radius=trunk_r, depth=height * 0.6,
        location=(0, 0, height * 0.3),
        vertices=12
    )
    trunk = bpy.context.active_object
    trunk.name = "Trunk"
    trunk_mat = create_pbr_material("TrunkMat", config["color_trunk"], roughness=0.85)
    trunk.data.materials.append(trunk_mat)
    
    # Canopy (icosphere with noise displacement)
    bpy.ops.mesh.primitive_ico_sphere_add(
        radius=canopy_r,
        subdivisions=2,
        location=(0, 0, height * 0.7)
    )
    canopy = bpy.context.active_object
    canopy.name = "Canopy"
    
    # Displace vertices randomly for organic shape
    bm = bmesh.new()
    bm.from_mesh(canopy.data)
    random.seed(42)
    for v in bm.verts:
        displacement = random.uniform(-0.3, 0.3) * canopy_r
        v.co += v.normal * displacement
    bm.to_mesh(canopy.data)
    bm.free()
    
    canopy_mat = create_pbr_material("CanopyMat", config["color_canopy"], roughness=0.7)
    canopy.data.materials.append(canopy_mat)
    
    # Join into single mesh
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = trunk
    bpy.ops.object.join()
    
    return trunk


def generate_pine(config):
    """Generate a conifer tree with trunk and cone-shaped canopy layers."""
    height = config["height"]
    trunk_r = config["trunk_radius"]
    canopy_r = config["canopy_radius"]
    
    # Trunk
    bpy.ops.mesh.primitive_cylinder_add(
        radius=trunk_r, depth=height * 0.5,
        location=(0, 0, height * 0.25),
        vertices=10
    )
    trunk = bpy.context.active_object
    trunk.name = "Trunk"
    trunk_mat = create_pbr_material("TrunkMat", config["color_trunk"], roughness=0.85)
    trunk.data.materials.append(trunk_mat)
    
    canopy_mat = create_pbr_material("CanopyMat", config["color_canopy"], roughness=0.65)
    
    # Multiple cone layers for pine shape
    layers = 3
    for i in range(layers):
        z = height * (0.35 + i * 0.2)
        r = canopy_r * (1.0 - i * 0.25)
        cone_h = height * 0.25
        
        bpy.ops.mesh.primitive_cone_add(
            radius1=r, radius2=0.1, depth=cone_h,
            location=(0, 0, z),
            vertices=12
        )
        cone = bpy.context.active_object
        cone.name = f"Canopy_{i}"
        cone.data.materials.append(canopy_mat)
    
    # Join all
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = trunk
    bpy.ops.object.join()
    
    return trunk


def generate_boulder(config):
    """Generate a rock/boulder with displaced icosphere."""
    radius = config["radius"]
    
    bpy.ops.mesh.primitive_ico_sphere_add(
        radius=radius, subdivisions=3,
        location=(0, 0, radius * 0.5)
    )
    rock = bpy.context.active_object
    rock.name = "Boulder"
    
    # Heavy displacement for rocky look
    bm = bmesh.new()
    bm.from_mesh(rock.data)
    random.seed(123)
    for v in bm.verts:
        displacement = random.uniform(-0.4, 0.3) * radius
        v.co += v.normal * displacement
        # Flatten bottom
        if v.co.z < 0.1:
            v.co.z = 0
    bm.to_mesh(rock.data)
    bm.free()
    
    mat = create_pbr_material("RockMat", config["color"],
                              roughness=config.get("roughness", 0.9))
    rock.data.materials.append(mat)
    
    return rock


def generate_house(config):
    """Generate a simple village house with walls and pitched roof."""
    w, d, h = config["width"], config["depth"], config["height"]
    roof_h = config["roof_height"]
    
    # Walls (box)
    bpy.ops.mesh.primitive_cube_add(
        size=1, location=(0, 0, h / 2),
        scale=(w, d, h)
    )
    walls = bpy.context.active_object
    walls.name = "Walls"
    wall_mat = create_pbr_material("WallMat", config["color_walls"], roughness=0.8)
    walls.data.materials.append(wall_mat)
    bpy.ops.object.transform_apply(scale=True)
    
    # Roof (prism)
    bm = bmesh.new()
    verts = [
        bm.verts.new((-w/2 - 0.3, -d/2 - 0.3, h)),
        bm.verts.new(( w/2 + 0.3, -d/2 - 0.3, h)),
        bm.verts.new(( w/2 + 0.3,  d/2 + 0.3, h)),
        bm.verts.new((-w/2 - 0.3,  d/2 + 0.3, h)),
        bm.verts.new((0, -d/2 - 0.3, h + roof_h)),
        bm.verts.new((0,  d/2 + 0.3, h + roof_h)),
    ]
    bm.faces.new([verts[0], verts[1], verts[4]])  # Front
    bm.faces.new([verts[2], verts[3], verts[5]])  # Back
    bm.faces.new([verts[0], verts[4], verts[5], verts[3]])  # Left slope
    bm.faces.new([verts[1], verts[2], verts[5], verts[4]])  # Right slope
    bm.faces.new([verts[0], verts[3], verts[2], verts[1]])  # Bottom (ceiling)
    
    mesh = bpy.data.meshes.new("RoofMesh")
    bm.to_mesh(mesh)
    bm.free()
    
    roof = bpy.data.objects.new("Roof", mesh)
    bpy.context.collection.objects.link(roof)
    roof_mat = create_pbr_material("RoofMat", config["color_roof"], roughness=0.75)
    roof.data.materials.append(roof_mat)
    
    # Join
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = walls
    bpy.ops.object.join()
    
    return walls


def generate_wreck(config):
    """Generate a destroyed vehicle wreck (flattened, damaged box)."""
    l, w, h = config["length"], config["width"], config["height"]
    
    bpy.ops.mesh.primitive_cube_add(
        size=1, location=(0, 0, h / 2),
        scale=(l, w, h)
    )
    wreck = bpy.context.active_object
    wreck.name = "Wreck"
    bpy.ops.object.transform_apply(scale=True)
    
    # Damage displacement
    bm = bmesh.new()
    bm.from_mesh(wreck.data)
    random.seed(456)
    for v in bm.verts:
        if v.co.z > 0.3:
            v.co += Vector((
                random.uniform(-0.2, 0.2),
                random.uniform(-0.2, 0.2),
                random.uniform(-0.3, 0.0)
            ))
    bm.to_mesh(wreck.data)
    bm.free()
    
    mat = create_pbr_material("WreckMat", config["color"],
                              roughness=config.get("roughness", 0.95), metallic=0.6)
    wreck.data.materials.append(mat)
    
    return wreck


# ═════════════════════════════════════════════
# EXPORT
# ═════════════════════════════════════════════

def export_glb(obj, name):
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    filepath = os.path.join(OUTPUT_DIR, f"{name}.glb")
    
    # Select only this object
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format='GLB',
        use_selection=True,
        export_apply=True,
        export_materials='EXPORT',
    )
    
    poly_count = len(obj.data.polygons)
    print(f"  ✅ Exported {name}.glb ({poly_count} polys)")


GENERATORS = {
    "tree": generate_tree,
    "pine": generate_pine,
    "boulder": generate_boulder,
    "house": generate_house,
    "wreck": generate_wreck,
}


def generate_prop(name, config):
    clear_scene()
    gen = GENERATORS.get(config["type"])
    if not gen:
        print(f"  ⚠️ Unknown prop type: {config['type']}")
        return
    
    print(f"\n🏗️  Generating {name} ({config['type']})...")
    obj = gen(config)
    export_glb(obj, name)


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    
    if "--all" in args:
        for name, config in PROPS.items():
            generate_prop(name, config)
        print(f"\n✅ All {len(PROPS)} props generated!")
    elif "--prop" in args:
        idx = args.index("--prop") + 1
        if idx < len(args):
            prop_name = args[idx]
            if prop_name in PROPS:
                generate_prop(prop_name, PROPS[prop_name])
            else:
                print(f"❌ Unknown prop: {prop_name}")
                print(f"Available: {', '.join(PROPS.keys())}")
    else:
        print("Usage:")
        print("  blender --background --python prop_generator.py -- --all")
        print("  blender --background --python prop_generator.py -- --prop env_tree_oak")
        print(f"\nAvailable props: {', '.join(PROPS.keys())}")


if __name__ == "__main__":
    main()
