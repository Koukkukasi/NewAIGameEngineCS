"""
Road Generator for Tank Game — Generates 3D modular road segments.
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/env_road_generator.py

Generates:
1. env_road_straight.glb (100m straight)
2. env_road_corner.glb (90-degree turn, 50m radius)
3. env_road_intersection.glb (4-way crossing)
"""

import bpy
import bmesh
import math
import os
import random

# Configuration
ROAD_WIDTH = 20.0
ROAD_LENGTH = 100.0
BANKING = 0.5  # Slight banking on corners
RUT_DEPTH = 0.3 # Tire ruts

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")

def setup_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()

def create_material():
    mat = bpy.data.materials.new(name="RoadMat")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    
    # PBR Nodes
    output = nodes.new('ShaderNodeOutputMaterial')
    bsdf = nodes.new('ShaderNodeBsdfPrincipled')
    
    # 3-tone Ground Color (Dirt/Mud)
    vcol = nodes.new('ShaderNodeVertexColor')
    vcol.layer_name = "Col"
    
    links.new(vcol.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 0.9
    bsdf.inputs['Specular IOR Level'].default_value = 0.1
    
    links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])
    return mat

def apply_noise(bm, strength=0.2):
    for v in bm.verts:
        v.co.y += (random.random() - 0.5) * strength

def color_road(bm):
    color_layer = bm.loops.layers.color.new("Col")
    dirt_dark = (0.28, 0.22, 0.15, 1.0) # Dark mud in ruts
    dirt_light = (0.45, 0.38, 0.25, 1.0) # Dry dirt on top
    grass = (0.22, 0.35, 0.14, 1.0) # Grass edges

    for face in bm.faces:
        for loop in face.loops:
            # Color based on X position (road profile)
            # Local X usually maps to width
            # We need to check vertex position relative to road center
            v = loop.vert
            
            # Simple distance from center logic requires knowing the geometry structure
            # But here we color based on Z-up height mostly? No X width.
            # Let's assume the road is roughly centered on X=0 (or local U)
            
            # Since we can't easily query "distance from centerline" generically for curves,
            # we'll color based on vertex creation order or explicit groups usually.
            # For simplicity: Noise mix of brown
            
            loop[color_layer] = dirt_light

def create_straight(name):
    mesh = bpy.data.meshes.new(name)
    best_bm = bmesh.new()
    
    # Create grid
    segments_l = 20
    segments_w = 8
    
    for i in range(segments_l + 1):
        z = (i / segments_l) * ROAD_LENGTH - (ROAD_LENGTH / 2)
        for j in range(segments_w + 1):
            x = (j / segments_w) * ROAD_WIDTH - (ROAD_WIDTH / 2)
            
            # Profile: Ruts
            y = 0.0
            norm_x = abs(x) / (ROAD_WIDTH / 2)
            if 0.3 < norm_x < 0.8: # Rut area
                y = -RUT_DEPTH
            
            # Slight crown in center
            if norm_x < 0.1:
                y += 0.2
                
            best_bm.verts.new((x, y, z))
            
    best_bm.verts.ensure_lookup_table()
    
    # Faces
    for i in range(segments_l):
        for j in range(segments_w):
            v0 = best_bm.verts[i * (segments_w + 1) + j]
            v1 = best_bm.verts[i * (segments_w + 1) + j + 1]
            v2 = best_bm.verts[(i + 1) * (segments_w + 1) + j + 1]
            v3 = best_bm.verts[(i + 1) * (segments_w + 1) + j]
            best_bm.faces.new((v0, v1, v2, v3))
            
    apply_noise(best_bm)
    
    # Coloring
    color_layer = best_bm.loops.layers.color.new("Col")
    dirt = (0.38, 0.30, 0.20, 1.0)
    rut = (0.25, 0.20, 0.15, 1.0)
    
    for face in best_bm.faces:
        for loop in face.loops:
            v = loop.vert
            vx = abs(v.co.x)
            if 3.0 < vx < 8.0: # Rut
                loop[color_layer] = rut
            else:
                loop[color_layer] = dirt

    best_bm.to_mesh(mesh)
    best_bm.free()
    
    obj = bpy.data.objects.new(name, mesh)
    return obj

def create_corner(name):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    
    radius = 40.0
    segments = 16
    width = ROAD_WIDTH
    
    # Generate arc
    for i in range(segments + 1):
        angle = (i / segments) * (math.pi / 2) # 90 degrees
        
        # Inner and outer points
        # Center of turn is at (-radius, 0) relative to start?
        # Let's align start with +Z, end with +X
        # Pivot is at (-radius, -radius) relative to current pos? 
        # Simpler: Pivot at (0,0). Road goes from (radius, 0) to (0, radius) counter-clockwise
        
        c = math.cos(angle)
        s = math.sin(angle)
        
        # Cross section points
        for j in range(9): # 8 segments width
            w_factor = (j / 8.0) - 0.5 # -0.5 to 0.5
            r = radius + w_factor * width
            
            x = r * c
            z = r * s
            
            # Profile (banking + ruts)
            y = 0.0
            norm_w = abs(w_factor * 2)
            if 0.3 < norm_w < 0.8: y = -RUT_DEPTH
            if norm_w < 0.1: y += 0.2
            
            # Banking: outer edge higher
            y += w_factor * BANKING * 2.0
            
            bm.verts.new((x - radius, y, z)) # Offset to match straight pieces if needed?
            # A turn usually connects a straight ending at (0,0,0) heading +Z 
            # to a straight starting at (X,0,Z) heading +X
            # Let's maximize modularity later. For now, pivot at corner.
            
    bm.verts.ensure_lookup_table()
    
    # Faces
    for i in range(segments):
        for j in range(8):
            v0 = bm.verts[i * 9 + j]
            v1 = bm.verts[i * 9 + j + 1]
            v2 = bm.verts[(i + 1) * 9 + j + 1]
            v3 = bm.verts[(i + 1) * 9 + j]
            bm.faces.new((v0, v1, v2, v3))
            
    apply_noise(bm)
    
     # Coloring
    color_layer = bm.loops.layers.color.new("Col")
    dirt = (0.38, 0.30, 0.20, 1.0)
    for face in bm.faces:
        for loop in face.loops:
            loop[color_layer] = dirt

    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    return obj

def create_intersection(name):
    # Just two straights crossing? Or a proper rounded one?
    # Simple cross for now
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    
    # Create center patch (20x20)
    w = ROAD_WIDTH / 2
    
    # ... (simplified: just return a flat large dirt patch)
    bmesh.ops.create_grid(bm, x_segments=10, y_segments=10, size=ROAD_WIDTH)
    
    # Apply ruts?? Intersection ruts are messy. Just bumpy dirt.
    apply_noise(bm, 0.4)
    
     # Coloring
    color_layer = bm.loops.layers.color.new("Col")
    dirt = (0.35, 0.28, 0.18, 1.0)
    for face in bm.faces:
        for loop in face.loops:
            loop[color_layer] = dirt
            
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    return obj

def export_all():
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    mat = create_material()
    
    # 1. Straight
    setup_scene()
    obj = create_straight("RoadStraight")
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUTPUT_DIR, "env_road_straight.glb"), export_format='GLB')
    
    # 2. Corner
    setup_scene()
    obj = create_corner("RoadCorner")
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUTPUT_DIR, "env_road_corner.glb"), export_format='GLB')
    
    # 3. Intersection
    setup_scene()
    obj = create_intersection("RoadIntersection")
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUTPUT_DIR, "env_road_intersection.glb"), export_format='GLB')

if __name__ == "__main__":
    export_all()
