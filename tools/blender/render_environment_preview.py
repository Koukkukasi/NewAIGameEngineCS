"""
Render Preview for Environment Models
Run: & "C:\Program Files\Blender Foundation\Blender 5.0\blender.exe" --background --python tools/blender/render_environment_preview.py
"""
import bpy
import os
import math

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
MODELS_DIR = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "Models")
OUTPUT_DIR = os.path.join(PROJECT_ROOT, "renders")

os.makedirs(OUTPUT_DIR, exist_ok=True)

def setup_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    
    # Sun
    bpy.ops.object.light_add(type='SUN', location=(100, 100, 100))
    sun = bpy.context.object
    sun.data.energy = 3.0
    sun.rotation_euler = (math.radians(45), math.radians(30), math.radians(45))
    
    # Fill light
    bpy.ops.object.light_add(type='AREA', location=(-50, 50, -50))
    fill = bpy.context.object
    fill.data.energy = 500.0
    
    # Camera
    bpy.ops.object.camera_add(location=(80, 60, 80))
    cam = bpy.context.object
    cam.rotation_euler = (math.radians(45), 0, math.radians(135))
    bpy.context.scene.camera = cam

def import_and_render():
    setup_scene()
    
    # Import Road Intersection
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS_DIR, "env_road_intersection.glb"))
    road = bpy.context.selected_objects[0]
    road.location = (0, 0, 0)
    
    # Import Road Straight connected to it
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS_DIR, "env_road_straight.glb"))
    road2 = bpy.context.selected_objects[0]
    road2.location = (0, 0, 50) # Connect to Z+
    
    # Import Hill
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS_DIR, "env_hill_gentle.glb"))
    hill = bpy.context.selected_objects[0]
    hill.location = (-100, 0, 0)
    
    # Import Ridge
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS_DIR, "env_ridge_line.glb"))
    ridge = bpy.context.selected_objects[0]
    ridge.location = (50, 0, -100)
    ridge.rotation_euler = (0, math.radians(45), 0)

    # Render
    bpy.context.scene.render.filepath = os.path.join(OUTPUT_DIR, "environment_preview.png")
    bpy.context.scene.render.resolution_x = 1280
    bpy.context.scene.render.resolution_y = 720
    bpy.ops.render.render(write_still=True)

if __name__ == "__main__":
    import_and_render()
