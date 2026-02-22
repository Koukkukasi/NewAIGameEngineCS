"""
Hill Generator for Tank Game — Generates 3D modular hill/ridge models.
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/env_hill_generator.py

Generates:
1. env_hill_gentle.glb (150m radius round hill)
2. env_ridge_line.glb (300m long ridge)
3. env_crater_group.glb (Cluster of shell holes)
"""

import bpy
import bmesh
import math
import os
import random

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")

def setup_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()

def create_material():
    mat = bpy.data.materials.new(name="GroundMat")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    
    output = nodes.new('ShaderNodeOutputMaterial')
    bsdf = nodes.new('ShaderNodeBsdfPrincipled')
    vcol = nodes.new('ShaderNodeVertexColor')
    vcol.layer_name = "Col"
    
    links.new(vcol.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 1.0 # Matte dirt/grass
    
    links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])
    return mat

def create_hill_mesh(name, radius=150.0, height=15.0):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    
    segments = 40
    rings = 20
    
    # Create vertices
    # Center vertex
    bm.verts.new((0, height, 0))
    
    for r in range(1, rings + 1):
        r_frac = r / rings
        curr_radius = r_frac * radius
        curr_height = height * math.exp(-(r_frac*r_frac)*4.0) # Gaussian falloff
        
        # Flatten the bottom edge to blend with grid
        if r == rings: curr_height = -2.0 # Bury edges
        
        for s in range(segments):
            angle = (s / segments) * math.pi * 2
            x = math.cos(angle) * curr_radius
            z = math.sin(angle) * curr_radius
            
            # Noise
            y = curr_height + (random.random() - 0.5) * 2.0
            
            bm.verts.new((x, y, z))
            
    bm.verts.ensure_lookup_table()
    
    # Faces
    # Center fan
    for s in range(segments):
        v0 = bm.verts[0]
        v1 = bm.verts[1 + s]
        v2 = bm.verts[1 + (s + 1) % segments]
        bm.faces.new((v0, v1, v2))
        
    # Rings
    for r in range(rings - 1):
        offset = 1 + r * segments
        next_offset = 1 + (r + 1) * segments
        for s in range(segments):
            v1 = bm.verts[offset + s]
            v2 = bm.verts[offset + (s + 1) % segments]
            v3 = bm.verts[next_offset + (s + 1) % segments]
            v4 = bm.verts[next_offset + s]
            bm.faces.new((v1, v2, v3, v4))
            
    # Color
    color_layer = bm.loops.layers.color.new("Col")
    grass = (0.22, 0.35, 0.14, 1.0)
    dirt = (0.35, 0.28, 0.18, 1.0)
    
    for face in bm.faces:
        for loop in face.loops:
            v = loop.vert
            # Dirt on top, grass on sides
            if v.co.y > height * 0.7:
                loop[color_layer] = dirt
            else:
                loop[color_layer] = grass

    bm.to_mesh(mesh)
    bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    # Smooth shading
    for poly in mesh.polygons: poly.use_smooth = True
    return obj

def create_ridge_mesh(name, length=300.0, width=100.0, height=20.0):
    # Elongated hill
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    
    # Grid based
    segs_x = 40
    segs_z = 20
    
    for i in range(segs_z + 1):
        z = (i/segs_z) * width - width/2
        z_factor = 1.0 - (abs(z)/(width/2)) # 1 at center, 0 at edge
        
        for j in range(segs_x + 1):
            x = (j/segs_x) * length - length/2
            x_factor = 1.0 - (abs(x)/(length/2)) # 1 at center
            
            # Ridge profile shape
            h = height * z_factor * math.sin(x_factor * math.pi) # Simple bulge?
            
            # Gaussian ridge
            dist_x = (x / (length/2))
            dist_z = (z / (width/2))
            h = height * math.exp(-(dist_x*dist_x*2 + dist_z*dist_z*4))
            
            # Noise
            h += (random.random() - 0.5) * 3.0
            
            # Bury edges
            if z_factor < 0.1 or x_factor < 0.1: h -= 2.0
            
            bm.verts.new((x, h, z))
            
    bm.verts.ensure_lookup_table()
    
    for i in range(segs_z):
        for j in range(segs_x):
            v0 = bm.verts[i * (segs_x+1) + j]
            v1 = bm.verts[i * (segs_x+1) + j+1]
            v2 = bm.verts[(i+1) * (segs_x+1) + j+1]
            v3 = bm.verts[(i+1) * (segs_x+1) + j]
            bm.faces.new((v0, v1, v2, v3))
            
    # Color
    color_layer = bm.loops.layers.color.new("Col")
    grass = (0.22, 0.35, 0.14, 1.0)
    rock = (0.45, 0.42, 0.40, 1.0)
    
    for face in bm.faces:
        for loop in face.loops:
            v = loop.vert
            # Rocky ridge top
            if v.co.y > height * 0.6:
                loop[color_layer] = rock
            else:
                loop[color_layer] = grass

    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    for poly in mesh.polygons: poly.use_smooth = True
    return obj

def export_all():
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    mat = create_material()
    
    # 1. Gentle Hill
    setup_scene()
    obj = create_hill_mesh("HillGentle", radius=150.0, height=15.0)
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUTPUT_DIR, "env_hill_gentle.glb"), export_format='GLB')
    
    # 2. Ridge
    setup_scene()
    obj = create_ridge_mesh("RidgeLine", length=300.0, width=100.0, height=20.0)
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUTPUT_DIR, "env_ridge_line.glb"), export_format='GLB')

if __name__ == "__main__":
    export_all()
