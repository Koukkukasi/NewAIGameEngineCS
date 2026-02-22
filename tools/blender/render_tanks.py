"""
Studio-Quality Tank Renderer — Renders all 10 tank models with
professional lighting, HDRI-style environment, dramatic camera angles,
and high resolution output. 

Key improvements over previous version:
- 1920x1200 resolution (2x previous)
- Three-point lighting (key, fill, rim) for dramatic shadows
- Gradient sky background instead of flat color
- Ground plane with subtle color variation
- Camera at optimal 3/4 angle with slight low-angle for imposing look
- Uses actual hull bounds for turret/track placement instead of hardcoded values
- EEVEE Next with max quality settings
"""
import bpy
import os
import math
from mathutils import Vector

MODEL_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\TankGame\Assets\Models"
OUTPUT_DIR = r"C:\Users\ilmiv\.gemini\antigravity\brain\55130364-0c1e-4d22-9bfb-7ece62d9926d"

TANK_IDS = [
    ('tiger_i',   'Tiger I'),
    ('panther',   'Panther'),
    ('panzeriv',  'Panzer IV'),
    ('panzeriii', 'Panzer III'),
    ('stugiii',   'StuG III'),
    ('churchill', 'Churchill'),
    ('t34_85',    'T-34/85'),
    ('sherman',   'Sherman'),
    ('firefly',   'Firefly'),
    ('cromwell',  'Cromwell'),
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0: bpy.data.meshes.remove(block)
    for block in bpy.data.materials:
        if block.users == 0: bpy.data.materials.remove(block)
    for block in bpy.data.node_groups:
        if block.users == 0: bpy.data.node_groups.remove(block)

def setup_render():
    """Configure render engine for maximum quality."""
    scene = bpy.context.scene
    # Use EEVEE Next if available (Blender 4.x+), fallback to EEVEE
    try:
        scene.render.engine = 'BLENDER_EEVEE_NEXT'
    except:
        scene.render.engine = 'BLENDER_EEVEE'
    
    # 2.5K RESOLUTION — maximum detail
    scene.render.resolution_x = 2560
    scene.render.resolution_y = 1600
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    
    # Quality settings
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.image_settings.compression = 15
    
    # EEVEE quality
    try:
        scene.eevee.taa_render_samples = 64
        scene.eevee.use_gtao = True
        scene.eevee.gtao_distance = 5.0
        scene.eevee.use_bloom = False
        scene.eevee.use_ssr = True
        scene.eevee.shadow_cube_size = '2048'
        scene.eevee.shadow_cascade_size = '2048'
    except:
        pass

def setup_environment():
    """Create a professional gradient sky environment."""
    world = bpy.data.worlds.get('World') or bpy.data.worlds.new('World')
    bpy.context.scene.world = world
    world.use_nodes = True
    tree = world.node_tree
    tree.nodes.clear()
    
    # Gradient sky: warm horizon, cool zenith
    output = tree.nodes.new('ShaderNodeOutputWorld')
    output.location = (400, 0)
    
    bg = tree.nodes.new('ShaderNodeBackground')
    bg.location = (200, 0)
    bg.inputs['Strength'].default_value = 0.8
    
    mix = tree.nodes.new('ShaderNodeMixRGB')
    mix.location = (0, 0)
    # Horizon color (warm olive/tan matching field)
    mix.inputs[1].default_value = (0.35, 0.38, 0.25, 1.0)
    # Sky color (blue-grey)
    mix.inputs[2].default_value = (0.45, 0.52, 0.62, 1.0)
    
    # Use gradient texture for sky
    grad = tree.nodes.new('ShaderNodeTexGradient')
    grad.location = (-400, 0)
    grad.gradient_type = 'LINEAR'
    
    mapping = tree.nodes.new('ShaderNodeMapping')
    mapping.location = (-600, 0)
    mapping.inputs['Rotation'].default_value = (math.radians(90), 0, 0)
    
    texcoord = tree.nodes.new('ShaderNodeTexCoord')
    texcoord.location = (-800, 0)
    
    # Color ramp for smooth gradient
    ramp = tree.nodes.new('ShaderNodeValToRGB')
    ramp.location = (-200, 0)
    ramp.color_ramp.elements[0].position = 0.3
    ramp.color_ramp.elements[1].position = 0.7
    
    tree.links.new(texcoord.outputs['Generated'], mapping.inputs['Vector'])
    tree.links.new(mapping.outputs['Vector'], grad.inputs['Vector'])
    tree.links.new(grad.outputs['Fac'], ramp.inputs['Fac'])
    tree.links.new(ramp.outputs['Color'], mix.inputs['Fac'])
    tree.links.new(mix.outputs['Color'], bg.inputs['Color'])
    tree.links.new(bg.outputs['Background'], output.inputs['Surface'])

def setup_lighting():
    """Three-point lighting setup for dramatic, professional look."""
    
    # KEY LIGHT — warm golden sun, strong shadows
    bpy.ops.object.light_add(type='SUN', location=(10, 8, 12))
    key = bpy.context.active_object
    key.name = "Key_Sun"
    key.data.energy = 4.0
    key.data.color = (1.0, 0.95, 0.85)  # Slightly warm
    key.rotation_euler = (math.radians(50), math.radians(10), math.radians(40))
    key.data.angle = math.radians(1.5)  # Softer shadows
    
    # FILL LIGHT — cool blue, softer, from opposite side
    bpy.ops.object.light_add(type='AREA', location=(-8, -6, 6))
    fill = bpy.context.active_object
    fill.name = "Fill_Area"
    fill.data.energy = 150
    fill.data.color = (0.85, 0.90, 1.0)  # Cool tint
    fill.data.size = 8.0  # Large soft source
    fill.rotation_euler = (math.radians(50), math.radians(-20), math.radians(-40))
    
    # RIM/BACK LIGHT — highlights edges from behind
    bpy.ops.object.light_add(type='POINT', location=(0, 12, 4))
    rim = bpy.context.active_object
    rim.name = "Rim_Point"
    rim.data.energy = 300
    rim.data.color = (1.0, 0.98, 0.90)
    rim.data.shadow_soft_size = 2.0
    
    # GROUND PLANE — larger, with textured material for realism
    bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -0.02))
    ground = bpy.context.active_object
    ground.name = "Ground_Plane"
    mat = bpy.data.materials.new(name="Ground_Material")
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes.get("Principled BSDF")
    
    # Olive/field ground color
    bsdf.inputs['Base Color'].default_value = (0.28, 0.32, 0.18, 1.0)
    bsdf.inputs['Roughness'].default_value = 0.95
    bsdf.inputs['Specular IOR Level'].default_value = 0.1
    
    # Subtle noise variation for natural look
    noise = tree.nodes.new('ShaderNodeTexNoise')
    noise.location = (-400, 0)
    noise.inputs['Scale'].default_value = 15.0
    noise.inputs['Detail'].default_value = 8.0
    
    mix = tree.nodes.new('ShaderNodeMixRGB')
    mix.location = (-200, 0)
    mix.inputs['Fac'].default_value = 0.15  # Subtle variation
    mix.inputs[1].default_value = (0.28, 0.32, 0.18, 1.0)
    mix.inputs[2].default_value = (0.22, 0.28, 0.14, 1.0)
    
    tree.links.new(noise.outputs['Fac'], mix.inputs['Fac'])
    tree.links.new(mix.outputs['Color'], bsdf.inputs['Base Color'])
    
    ground.data.materials.append(mat)

def get_bounds(obj_list):
    """Calculate combined bounding box of objects."""
    min_co = [float('inf')]*3
    max_co = [float('-inf')]*3
    for obj in obj_list:
        if obj.type != 'MESH': continue
        # Apply modifiers for accurate bounds
        depsgraph = bpy.context.evaluated_depsgraph_get()
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        for v in mesh.vertices:
            wco = obj.matrix_world @ v.co
            for i in range(3):
                min_co[i] = min(min_co[i], wco[i])
                max_co[i] = max(max_co[i], wco[i])
        eval_obj.to_mesh_clear()
    return min_co, max_co

def render_tank_composite(tank_id, name, output_path):
    """Load and render a complete tank with all parts assembled."""
    clear_scene()
    setup_environment()
    setup_lighting()
    
    parts_order = ['hull', 'turret', 'track']
    found_any = False
    hull_bounds = None
    all_tank_objects = []
    
    for part in parts_order:
        glb_path = os.path.join(MODEL_DIR, f"tank_{tank_id}_{part}.glb")
        if not os.path.exists(glb_path):
            print(f"  ⚠️ Part missing: {glb_path}")
            continue
        
        # Import GLB
        bpy.ops.import_scene.gltf(filepath=glb_path)
        imported = [obj for obj in bpy.context.selected_objects if obj.type == 'MESH']
        found_any = True
        
        if part == 'hull':
            # Hull stays at origin — compute bounds for turret/track placement
            all_tank_objects.extend(imported)
            hull_bounds = get_bounds(imported)
            
        elif part == 'turret':
            if hull_bounds:
                # Place turret on hull deck
                turret_y = hull_bounds[1][2] * 0.85  # 85% of hull top
                for obj in imported:
                    obj.location.z = turret_y
            else:
                for obj in imported:
                    obj.location.z = 1.0
            all_tank_objects.extend(imported)
            
        elif part == 'track':
            if hull_bounds:
                # Position tracks using hull width
                hull_width = hull_bounds[1][0] - hull_bounds[0][0]
                track_offset = hull_width * 0.55
            else:
                track_offset = 1.2
            
            # Right track
            for obj in imported:
                obj.location.x = track_offset
            all_tank_objects.extend(imported)
            
            # Duplicate for left track
            bpy.ops.object.select_all(action='DESELECT')
            for obj in imported:
                obj.select_set(True)
            bpy.ops.object.duplicate()
            left_track = [obj for obj in bpy.context.selected_objects if obj.type == 'MESH']
            for obj in left_track:
                obj.location.x = -track_offset
            all_tank_objects.extend(left_track)
    
    if not found_any:
        print(f"  ⚠️ No parts found for {tank_id}")
        return False
    
    # Calculate combined bounds of entire tank assembly
    min_co, max_co = get_bounds(all_tank_objects)
    center = Vector([(min_co[i] + max_co[i]) / 2 for i in range(3)])
    dims = [max_co[i] - min_co[i] for i in range(3)]
    max_dim = max(dims)
    
    # CAMERA — dramatic 3/4 low angle for imposing tank look
    bpy.ops.object.camera_add()
    cam = bpy.context.active_object
    cam.name = "Studio_Camera"
    
    dist = max_dim * 1.5
    # Camera position: front-right, slightly low angle (eye level with hull)
    cam_x = center.x + dist * 0.55
    cam_y = center.y - dist * 0.95  # Front-ish
    cam_z = center.z + dist * 0.30  # Low angle — makes tank look imposing
    cam.location = (cam_x, cam_y, cam_z)
    
    # Track-to constraint for auto-aim at tank center
    empty = bpy.data.objects.new("CamTarget", None)
    bpy.context.collection.objects.link(empty)
    empty.location = (center.x, center.y, center.z + max_dim * 0.05)  # Aim slightly above center
    
    constraint = cam.constraints.new(type='TRACK_TO')
    constraint.target = empty
    constraint.track_axis = 'TRACK_NEGATIVE_Z'
    constraint.up_axis = 'UP_Y'
    
    # Camera lens — 50mm equivalent for natural perspective (not too distorted)
    cam.data.lens = 50
    cam.data.clip_end = 500
    
    bpy.context.scene.camera = cam
    setup_render()
    bpy.context.scene.render.filepath = output_path
    bpy.ops.render.render(write_still=True)
    print(f"  ✅ Rendered {name} -> {output_path}")
    return True

if __name__ == "__main__":
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    print("=" * 60)
    print("STUDIO TANK RENDERER — High Quality Output")
    print("=" * 60)
    for tid, name in TANK_IDS:
        out = os.path.join(OUTPUT_DIR, f"tank_{tid}.png")
        print(f"\n🔧 Rendering {name}...")
        render_tank_composite(tid, name, out)
    print("\n" + "=" * 60)
    print("ALL RENDERS COMPLETE")
    print("=" * 60)
