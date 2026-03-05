"""
Blender Knowledge Base — Comprehensive Python API Reference for AI Sculptor
============================================================================
This module provides structured knowledge about Blender's Python API
that gets injected into AI prompts. The AI uses this as a reference
to write full Blender scripts, not just primitive function calls.

Targets Blender 5.0 (with 4.x fallbacks).
"""


def get_blender_knowledge(model_type: str = "aircraft") -> str:
    """Return the full Blender knowledge base as a string for prompt injection."""

    # Core knowledge applicable to all model types
    core = """
## BLENDER PYTHON API — COMPLETE REFERENCE

You are writing a STANDALONE Blender Python script that runs via:
  blender --background --python your_script.py

Your script has access to: bpy, bmesh, math, mathutils, os, sys

## !!! CRITICAL — BLENDER 5.0 REMOVED APIS — DO NOT USE THESE !!!
The following were REMOVED in Blender 5.0 and will cause AttributeError:
  - mat.blend_method        — REMOVED! Do NOT set this.
  - mat.shadow_method       — REMOVED! Do NOT set this.
  - mat.use_backface_culling — REMOVED! Do NOT set this.
  - bmesh.ops.contextual_create — REMOVED! Use bmesh.ops.edgeloop_fill or bm.faces.new() instead.
For transparency: just set bsdf.inputs['Alpha'].default_value < 1.0. That is ALL.
DO NOT try to set blend_method or shadow_method on ANY material.

### 1. SCENE SETUP
```python
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# Clear everything
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for block in bpy.data.meshes:
    if block.users == 0: bpy.data.meshes.remove(block)
for mat in bpy.data.materials:
    if mat.users == 0: bpy.data.materials.remove(mat)
```

### 1B. IMPORTING AND SCULPTING EXISTING MODELS (CRITICAL FOR EDIT MODE)

When editing an existing model (NOT creating from scratch), use this workflow:

```python
# === IMPORT EXISTING GLB ===
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

filepath = r"C:\\path\\to\\model.glb"
bpy.ops.import_scene.gltf(filepath=filepath)

# === GET ALL IMPORTED MESH OBJECTS ===
mesh_objects = [o for o in bpy.context.scene.objects if o.type == 'MESH']
print(f"Imported {len(mesh_objects)} mesh objects")

# If the model is a single joined mesh:
if len(mesh_objects) == 1:
    target = mesh_objects[0]
else:
    # Find the main body (usually the largest mesh)
    target = max(mesh_objects, key=lambda o: len(o.data.vertices))

# === EDIT VERTICES WITH BMESH ===
# Enter edit mode on the target object
bpy.context.view_layer.objects.active = target
bpy.ops.object.mode_set(mode='EDIT')
bm = bmesh.from_edit_mesh(target.data)
bm.verts.ensure_lookup_table()
bm.faces.ensure_lookup_table()

# RESHAPE: Move vertices in a specific region
# Example: stretch the nose (move all verts with Y > threshold forward)
for v in bm.verts:
    if v.co.y > 2.0:  # nose region
        v.co.y *= 1.2  # stretch 20% longer

# SCALE a region: make the fuselage wider behind cockpit
for v in bm.verts:
    if -1.0 < v.co.y < 1.0:  # mid-section
        v.co.x *= 1.15  # widen
        v.co.z *= 1.1   # taller

# FLATTEN the bottom (important for aircraft belly)
for v in bm.verts:
    if v.co.z < -0.3:
        v.co.z = max(v.co.z, -0.5)  # clamp to flat bottom

bmesh.update_edit_mesh(target.data)
bpy.ops.object.mode_set(mode='OBJECT')

# === ADD NEW GEOMETRY TO EXISTING MODEL ===
# Example: Add a dorsal turret on top of the fuselage
bpy.ops.mesh.primitive_uv_sphere_add(
    segments=12, ring_count=6, radius=0.35,
    location=(0, -1.5, 0.8))
turret = bpy.context.active_object
turret.name = "DorsalTurret"

# Add a gun barrel
bpy.ops.mesh.primitive_cylinder_add(
    radius=0.03, depth=0.8, vertices=8,
    location=(0, -2.0, 0.8))
gun = bpy.context.active_object
gun.name = "TurretGun"
gun.rotation_euler.x = math.radians(80)

# === JOIN NEW PARTS WITH EXISTING MODEL ===
bpy.ops.object.select_all(action='DESELECT')
for o in bpy.context.scene.objects:
    if o.type == 'MESH':
        o.select_set(True)
bpy.context.view_layer.objects.active = target
bpy.ops.object.join()

# === IMPROVE MATERIALS ===
# Access existing materials and modify them
for mat in target.data.materials:
    if mat and mat.use_nodes:
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            # Darken engine cowling material
            base_color = bsdf.inputs['Base Color'].default_value
            if "cowl" in mat.name.lower() or "engine" in mat.name.lower():
                bsdf.inputs['Base Color'].default_value = (0.08, 0.08, 0.10, 1.0)
                bsdf.inputs['Metallic'].default_value = 0.8

# === SMOOTH AND EXPORT ===
bpy.ops.object.shade_smooth()
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')
```

**KEY RULES FOR EDITING (NOT CREATING):**
- ALWAYS `bm.verts.ensure_lookup_table()` before accessing vertices
- ALWAYS `bmesh.update_edit_mesh()` after modifying vertices
- ALWAYS `bpy.ops.object.mode_set(mode='OBJECT')` when done editing
- Use `bpy.ops.import_scene.gltf()` NOT `bpy.ops.import_mesh` for GLB files
- The import may create multiple objects — handle them all
- PRESERVE good existing geometry — only modify what needs fixing
- Add new details as separate objects, then join them

### 2. MESH CREATION (from_pydata — fast, direct)
```python
# Create mesh from vertex/face lists
verts = [(0,0,0), (1,0,0), (1,1,0), (0,1,0)]
faces = [(0,1,2,3)]
mesh = bpy.data.meshes.new("MyMesh")
mesh.from_pydata(verts, [], faces)
mesh.update()
obj = bpy.data.objects.new("MyObject", mesh)
bpy.context.collection.objects.link(obj)
```

### 3. BMESH — Pro Mesh Editing (THE MOST POWERFUL TOOL)
```python
# Create from scratch
bm = bmesh.new()

# --- Extrude workflow (BEST for fuselages) ---
# 1. Create a circle cross-section
bmesh.ops.create_circle(bm, cap_ends=True, radius=0.5, segments=16)
# 2. Extrude and scale for each cross-section
# Get the face to extrude
face = bm.faces[0]
result = bmesh.ops.extrude_face_region(bm, geom=[face])
# Move the new verts along Y
new_verts = [v for v in result['geom'] if isinstance(v, bmesh.types.BMVert)]
bmesh.ops.translate(bm, verts=new_verts, vec=(0, 1.0, 0))
# Scale for taper
bmesh.ops.scale(bm, verts=new_verts, vec=(0.8, 1, 0.8))

# --- Convert to Blender mesh ---
mesh = bpy.data.meshes.new("BmeshResult")
bm.to_mesh(mesh)
bm.free()  # ALWAYS free bmesh when done!
obj = bpy.data.objects.new("BmeshObj", mesh)
bpy.context.collection.objects.link(obj)
```

### 4. LATHE/REVOLUTION (for fuselages — spin a profile)
```python
def create_lathe_body(profile_points, segments=24, name="Body"):
    \"\"\"
    profile_points: list of (y, radius) tuples from tail to nose.
    Creates a body of revolution around the Y axis.
    \"\"\"
    verts = []
    faces = []
    rings = len(profile_points)
    for y_pos, r in profile_points:
        r = max(r, 0.001)
        for si in range(segments):
            angle = 2 * math.pi * si / segments
            verts.append((math.cos(angle) * r, y_pos, math.sin(angle) * r))
    for ri in range(rings - 1):
        for si in range(segments):
            sn = (si + 1) % segments
            a = ri * segments + si
            b = ri * segments + sn
            c = (ri + 1) * segments + sn
            d = (ri + 1) * segments + si
            faces.append((a, b, c, d))
    # End caps
    tail_c = len(verts); verts.append((0, profile_points[0][0], 0))
    nose_c = len(verts); verts.append((0, profile_points[-1][0], 0))
    for si in range(segments):
        sn = (si + 1) % segments
        faces.append((tail_c, sn, si))
        faces.append((nose_c, (rings-1)*segments + si, (rings-1)*segments + sn))
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj
```

### 5. AIRFOIL WING (proper cross-section)
```python
def create_wing(root_chord, tip_chord, span, thickness=0.12,
                sweep_angle=0, dihedral=0, segments=8, name="Wing"):
    \"\"\"Create a wing with NACA-style airfoil cross-section.\"\"\"
    verts = []
    faces = []
    n_profile = 12  # points around the airfoil
    
    for i in range(segments + 1):
        t = i / segments
        chord = root_chord + t * (tip_chord - root_chord)
        x_off = t * span
        y_sweep = t * span * math.tan(math.radians(sweep_angle))
        z_dih = t * span * math.sin(math.radians(dihedral))
        th = chord * thickness
        
        # Airfoil profile (simplified NACA)
        for j in range(n_profile):
            angle = 2 * math.pi * j / n_profile
            if angle < math.pi:  # upper surface
                px = chord * (0.5 - 0.5 * math.cos(angle))
                pz = th * math.sin(angle) * 0.6
            else:  # lower surface  
                px = chord * (0.5 - 0.5 * math.cos(angle))
                pz = th * math.sin(angle) * 0.4
            verts.append((x_off, y_sweep + px - chord/2, z_dih + pz))
        
        if i > 0:
            for j in range(n_profile):
                jn = (j + 1) % n_profile
                base = (i - 1) * n_profile
                curr = i * n_profile
                faces.append((base + j, base + jn, curr + jn, curr + j))
    
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for p in mesh.polygons: p.use_smooth = True
    return obj
```

### 6. MATERIALS — Multi-Material with Per-Face Assignment

**BLENDER 5.0 WARNING**: `mat.blend_method`, `mat.shadow_method`, and
`mat.use_backface_culling` were REMOVED in Blender 5.0. Do NOT use them.
For transparency, set Alpha on the Principled BSDF node only.

```python
def create_pbr_material(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    \"\"\"Create a PBR material. color = (R, G, B) floats 0-1.\"\"\"
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
            # Blender 5.0 removed blend_method/shadow_method — just set Alpha
            try:
                mat.blend_method = 'BLEND'
            except AttributeError:
                pass  # Blender 5.0+
    return mat

# Assign material to specific faces
def assign_material_to_faces(obj, mat, face_indices):
    \"\"\"Assign a material to specific polygon indices.\"\"\"
    # Add material slot if not present
    if mat.name not in [slot.material.name for slot in obj.material_slots if slot.material]:
        obj.data.materials.append(mat)
    mat_idx = list(obj.data.materials).index(mat)
    for fi in face_indices:
        if fi < len(obj.data.polygons):
            obj.data.polygons[fi].material_index = mat_idx

# Quick assign to entire object
def assign_material(obj, mat):
    if obj and mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)
```

### 7. MODIFIERS — High Quality with Low Effort
```python
# Subdivision Surface — smooth low-poly mesh to high quality
mod = obj.modifiers.new("Subsurf", 'SUBSURF')
mod.levels = 1        # viewport
mod.render_levels = 2  # render

# Mirror — model half, get perfect symmetry
mod = obj.modifiers.new("Mirror", 'MIRROR')
mod.use_axis = (True, False, False)  # mirror on X

# Bevel — automatic edge bevels
mod = obj.modifiers.new("Bevel", 'BEVEL')
mod.width = 0.02
mod.segments = 2
mod.limit_method = 'ANGLE'
mod.angle_limit = math.radians(30)

# Smooth — gentle surface smoothing
mod = obj.modifiers.new("Smooth", 'SMOOTH')
mod.factor = 0.5
mod.iterations = 2

# APPLY all modifiers before export
bpy.context.view_layer.objects.active = obj
obj.select_set(True)
bpy.ops.object.modifier_apply(modifier="Subsurf")
```

### 8. OBJECT OPERATIONS
```python
# Join multiple objects into one
bpy.ops.object.select_all(action='DESELECT')
for o in objects_to_join:
    o.select_set(True)
bpy.context.view_layer.objects.active = objects_to_join[0]
bpy.ops.object.join()

# Apply transforms (CRITICAL before export!)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

# Smooth shading
bpy.ops.object.shade_smooth()

# Set origin to geometry center
bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')
```

### 9. UV MAPPING
```python
# Smart UV Project (automatic)
bpy.context.view_layer.objects.active = obj
obj.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')
```

### 10. PROCEDURAL TEXTURES & NODE-BASED MATERIALS
```python
# Full node graph material with procedural texture
def create_textured_material(name, base_color, texture_type='noise'):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    
    # Output
    output = nodes.new('ShaderNodeOutputMaterial')
    output.location = (600, 0)
    
    # Principled BSDF
    bsdf = nodes.new('ShaderNodeBsdfPrincipled')
    bsdf.location = (300, 0)
    links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])
    
    # Texture Coordinate + Mapping (for control)
    tex_coord = nodes.new('ShaderNodeTexCoord')
    tex_coord.location = (-600, 0)
    mapping = nodes.new('ShaderNodeMapping')
    mapping.location = (-400, 0)
    mapping.inputs['Scale'].default_value = (5.0, 5.0, 5.0)
    links.new(tex_coord.outputs['Object'], mapping.inputs['Vector'])
    
    if texture_type == 'noise':
        # Noise for weathered metal / paint
        noise = nodes.new('ShaderNodeTexNoise')
        noise.location = (-200, 0)
        noise.inputs['Scale'].default_value = 15.0
        noise.inputs['Detail'].default_value = 8.0
        noise.inputs['Roughness'].default_value = 0.6
        links.new(mapping.outputs['Vector'], noise.inputs['Vector'])
        
        # Color Ramp to control noise colors
        ramp = nodes.new('ShaderNodeValToRGB')
        ramp.location = (0, 0)
        ramp.color_ramp.elements[0].color = (*base_color, 1.0)
        ramp.color_ramp.elements[1].color = (
            base_color[0]*0.7, base_color[1]*0.7, base_color[2]*0.7, 1.0)
        links.new(noise.outputs['Fac'], ramp.inputs['Fac'])
        links.new(ramp.outputs['Color'], bsdf.inputs['Base Color'])
        
        # Use noise for roughness variation too
        links.new(noise.outputs['Fac'], bsdf.inputs['Roughness'])
        
    elif texture_type == 'voronoi':
        # Voronoi for riveted metal panels
        voronoi = nodes.new('ShaderNodeTexVoronoi')
        voronoi.location = (-200, 0)
        voronoi.inputs['Scale'].default_value = 30.0
        voronoi.voronoi_dimensions = '3D'
        links.new(mapping.outputs['Vector'], voronoi.inputs['Vector'])
        links.new(voronoi.outputs['Distance'], bsdf.inputs['Roughness'])
        bsdf.inputs['Base Color'].default_value = (*base_color, 1.0)
        
    elif texture_type == 'wave':
        # Wave for wood grain (propellers)
        wave = nodes.new('ShaderNodeTexWave')
        wave.location = (-200, 0)
        wave.inputs['Scale'].default_value = 3.0
        wave.inputs['Distortion'].default_value = 4.0
        links.new(mapping.outputs['Vector'], wave.inputs['Vector'])
        
        ramp = nodes.new('ShaderNodeValToRGB')
        ramp.location = (0, 0)
        ramp.color_ramp.elements[0].color = (*base_color, 1.0)
        darker = tuple(c * 0.6 for c in base_color)
        ramp.color_ramp.elements[1].color = (*darker, 1.0)
        links.new(wave.outputs['Fac'], ramp.inputs['Fac'])
        links.new(ramp.outputs['Color'], bsdf.inputs['Base Color'])
    
    else:
        # Flat color
        bsdf.inputs['Base Color'].default_value = (*base_color, 1.0)
    
    bsdf.inputs['Metallic'].default_value = 0.4
    return mat

# Mix Shader for two-tone paint schemes
def create_camo_material(name, color1, color2, scale=5.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()
    
    output = nodes.new('ShaderNodeOutputMaterial')
    bsdf1 = nodes.new('ShaderNodeBsdfPrincipled')
    bsdf1.inputs['Base Color'].default_value = (*color1, 1.0)
    bsdf2 = nodes.new('ShaderNodeBsdfPrincipled')
    bsdf2.inputs['Base Color'].default_value = (*color2, 1.0)
    
    mix = nodes.new('ShaderNodeMixShader')
    links.new(bsdf1.outputs['BSDF'], mix.inputs[1])
    links.new(bsdf2.outputs['BSDF'], mix.inputs[2])
    links.new(mix.outputs['Shader'], output.inputs['Surface'])
    
    noise = nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = scale
    ramp = nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].position = 0.45
    ramp.color_ramp.elements[1].position = 0.55
    links.new(noise.outputs['Fac'], ramp.inputs['Fac'])
    links.new(ramp.outputs['Fac'], mix.inputs['Fac'])
    return mat

# Bump/Normal mapping for surface detail
def add_bump_to_material(mat, strength=0.3, scale=20.0):
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    bsdf = nodes.get("Principled BSDF")
    if not bsdf: return
    
    bump = nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = strength
    noise = nodes.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = scale
    noise.inputs['Detail'].default_value = 10.0
    links.new(noise.outputs['Fac'], bump.inputs['Height'])
    links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])
```

### 11. ARMATURES & RIGGING (Kinematics)
```python
# Create armature for movable parts (propellers, control surfaces, turrets)
def create_armature(name="Rig"):
    arm_data = bpy.data.armatures.new(name)
    arm_obj = bpy.data.objects.new(name, arm_data)
    bpy.context.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    return arm_obj

# Add bones in edit mode
def add_bones(arm_obj):
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode='EDIT')
    
    # Propeller bone (rotates around Y-axis)
    prop_bone = arm_obj.data.edit_bones.new("Propeller")
    prop_bone.head = (0, 5.0, 0)  # At propeller hub
    prop_bone.tail = (0, 5.5, 0)
    
    # Elevator bone (rotates around X-axis)
    elev_bone = arm_obj.data.edit_bones.new("Elevator")
    elev_bone.head = (0, -4.5, 0.3)
    elev_bone.tail = (0, -5.0, 0.3)
    
    # Rudder bone (rotates around Z-axis)
    rudder_bone = arm_obj.data.edit_bones.new("Rudder")
    rudder_bone.head = (0, -4.5, 0.5)
    rudder_bone.tail = (0, -4.5, 1.2)
    
    # Aileron bones (left + right)
    for side, sign in [("L", -1), ("R", 1)]:
        bone = arm_obj.data.edit_bones.new(f"Aileron_{side}")
        bone.head = (sign * 4.0, -0.5, 0)
        bone.tail = (sign * 5.0, -0.5, 0)
    
    bpy.ops.object.mode_set(mode='OBJECT')

# Parent mesh to armature with automatic weights
def parent_to_armature(mesh_obj, arm_obj):
    mesh_obj.select_set(True)
    arm_obj.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')

# Vertex groups for precise bone weighting
def assign_vertex_group(obj, group_name, vert_indices, weight=1.0):
    vg = obj.vertex_groups.new(name=group_name)
    vg.add(vert_indices, weight, 'REPLACE')
```

### 12. SHAPE KEYS (Mesh Deformation)
```python
# Shape keys for damage states, control surface deflection
def add_shape_keys(obj):
    # Basis (reference shape)
    obj.shape_key_add(name="Basis")
    
    # Damaged state
    sk_damaged = obj.shape_key_add(name="Damaged")
    # Modify vertices in the shape key
    for i, v in enumerate(sk_damaged.data):
        # Crumple the nose area
        if v.co.y > 3.0:
            v.co.y -= 0.5
            v.co.z -= 0.2
    
    # Flaps down
    sk_flaps = obj.shape_key_add(name="FlapsDown")
    for i, v in enumerate(sk_flaps.data):
        # Deflect trailing edge down
        if v.co.y < -1.0 and abs(v.co.x) > 2.0:
            v.co.z -= 0.3
    
    # Control via value (0.0 = basis, 1.0 = full deformation)
    sk_damaged.value = 0.0
    sk_flaps.value = 0.0
```

### 13. ANIMATION & KEYFRAMES
```python
# Animate propeller rotation
def animate_propeller(arm_obj, bone_name="Propeller", frames=120):
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode='POSE')
    bone = arm_obj.pose.bones[bone_name]
    
    # Keyframe at frame 1: rotation = 0
    bone.rotation_euler = (0, 0, 0)
    bone.keyframe_insert(data_path="rotation_euler", frame=1)
    
    # Keyframe at final frame: full rotations
    bone.rotation_euler = (0, math.radians(360 * 10), 0)  # 10 full spins
    bone.keyframe_insert(data_path="rotation_euler", frame=frames)
    
    # Make rotation linear (not eased)
    for fc in arm_obj.animation_data.action.fcurves:
        for kp in fc.keyframe_points:
            kp.interpolation = 'LINEAR'
    
    bpy.ops.object.mode_set(mode='OBJECT')

# Animate object transform (e.g., landing gear retraction)
def animate_object(obj, property_path, value_start, value_end, 
                   frame_start=1, frame_end=60):
    obj.location = value_start  # or rotation_euler, scale
    obj.keyframe_insert(data_path=property_path, frame=frame_start)
    obj.location = value_end
    obj.keyframe_insert(data_path=property_path, frame=frame_end)
```

### 14. CONSTRAINTS & DRIVERS
```python
# Track-To constraint (e.g., turret tracking target)
def add_track_to(obj, target_obj, axis='TRACK_Y', up='UP_Z'):
    constraint = obj.constraints.new('TRACK_TO')
    constraint.target = target_obj
    constraint.track_axis = axis
    constraint.up_axis = up

# Limit rotation (e.g., control surface max deflection)
def add_rotation_limit(obj, min_x=-30, max_x=30):
    constraint = obj.constraints.new('LIMIT_ROTATION')
    constraint.use_limit_x = True
    constraint.min_x = math.radians(min_x)
    constraint.max_x = math.radians(max_x)
    constraint.owner_space = 'LOCAL'

# Driver — link one property to another
def add_driver(obj, driven_path, driver_obj, driver_path, expression="var"):
    \"\"\"Example: propeller spin speed driven by throttle value.\"\"\"
    drv = obj.driver_add(driven_path).driver
    drv.type = 'SCRIPTED'
    var = drv.variables.new()
    var.name = 'var'
    var.targets[0].id = driver_obj
    var.targets[0].data_path = driver_path
    drv.expression = expression
```

### 15. PARTICLE SYSTEMS (Smoke, Exhaust, Debris)
```python
# Exhaust particle system
def add_exhaust_particles(obj, count=200):
    mod = obj.modifiers.new("Exhaust", 'PARTICLE_SYSTEM')
    ps = mod.particle_system.settings
    ps.count = count
    ps.lifetime = 30
    ps.emit_from = 'FACE'
    ps.physics_type = 'NEWTON'
    ps.normal_factor = 2.0
    ps.factor_random = 0.5
    ps.size_random = 0.5
    ps.render_type = 'HALO'
```

### 16. GLB EXPORT
```python
# Select only the objects to export
bpy.ops.object.select_all(action='DESELECT')
final_obj.select_set(True)
bpy.context.view_layer.objects.active = final_obj

bpy.ops.export_scene.gltf(
    filepath=output_path,
    export_format='GLB',
    use_selection=True,
    export_apply=True,     # Apply modifiers
    export_normals=True,
    export_materials='EXPORT',
    export_draco_mesh_compression_enable=False,
)
print("SCULPTOR_EXPORT_OK")  # Required success marker
```
"""

    # Aircraft-specific knowledge
    aircraft_knowledge = """
### AIRCRAFT-SPECIFIC MODELING GUIDE

#### Coordinate System
- **Y-axis** = nose (+Y) to tail (-Y)  — the aircraft's longitudinal axis
- **X-axis** = left (-X) to right (+X) — wingspan direction
- **Z-axis** = bottom (-Z) to top (+Z) — vertical

#### Fuselage Best Practices
- Use `create_lathe_body()` or bmesh extrude workflow
- WW2 fighters: diameter ~15-20% of length (NOT pencil-thin)
- Engine cowling: keep short (~1.2m), NOT 2.5m+ 
- Maintain radius through cockpit area, then taper to tail
- Profile should have 8-12 control points for smooth curves

#### Wing Best Practices  
- Create BOTH sides (mirror modifier OR explicit left+right)
- Root chord > tip chord (tapered planform)
- Thickness = 8-16% of chord (realistic airfoil)
- Dihedral: slight positive for most (3-5°), negative for gull wings

#### Material Palette for WW2 Aircraft
```python
AIRCRAFT_MATERIALS = {
    'fuselage':  {'color': (0.30, 0.33, 0.38), 'metallic': 0.4, 'roughness': 0.55},  # Blue-grey
    'cowling':   {'color': (0.12, 0.12, 0.15), 'metallic': 0.7, 'roughness': 0.35},  # Dark gunmetal
    'canopy':    {'color': (0.50, 0.70, 0.85), 'metallic': 0.1, 'roughness': 0.15},  # Glass blue
    'prop':      {'color': (0.08, 0.06, 0.04), 'metallic': 0.2, 'roughness': 0.70},  # Dark wood
    'prop_tip':  {'color': (0.80, 0.70, 0.10), 'metallic': 0.1, 'roughness': 0.50},  # Yellow tip
    'gear':      {'color': (0.05, 0.05, 0.05), 'metallic': 0.3, 'roughness': 0.80},  # Matt black
    'ordnance':  {'color': (0.22, 0.25, 0.18), 'metallic': 0.2, 'roughness': 0.70},  # Olive drab
    'insignia':  {'color': (0.85, 0.85, 0.90), 'metallic': 0.0, 'roughness': 0.90},  # White markings
}
```

#### Silhouette Differentiation (CRITICAL — The 3 types MUST look different!)
| Aircraft | Body Shape | Unique Features | max_R | Key Ratio |
|---|---|---|---|---|
| **Fighter (F4U)** | Sleek cigar | Long nose (40% of length), gull wing | ~0.72m | Thinnest |
| **Dive Bomber (SBD)** | Thin/stubby | HUGE wide wings, fixed landing gear | ~0.62m | Wings dominate |
| **Torpedo Bomber (TBF)** | Fat/deep | Dorsal turret, torpedo under belly | ~1.05m | Fattest |

#### Complete Aircraft Script Template
```python
import bpy, bmesh, math, os
from mathutils import Vector

OUTPUT_PATH = r"__OUTPUT_PATH__"

# --- Clear Scene ---
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
for m in bpy.data.meshes:
    if m.users == 0: bpy.data.meshes.remove(m)
for m in bpy.data.materials:
    if m.users == 0: bpy.data.materials.remove(m)

# --- Materials ---
# NOTE: Do NOT use mat.blend_method or mat.shadow_method — REMOVED in Blender 5.0!
def make_mat(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
    return mat

mat_body = make_mat("Fuselage", (0.30, 0.33, 0.38), 0.4, 0.55)
mat_cowl = make_mat("Cowling", (0.12, 0.12, 0.15), 0.7, 0.35)
mat_canopy = make_mat("Canopy", (0.50, 0.70, 0.85), 0.1, 0.15, alpha=0.5)
mat_prop = make_mat("Propeller", (0.08, 0.06, 0.04), 0.2, 0.70)

# --- Build Model ---
all_objects = []

# 1. Fuselage (lathe body)
# ... create fuselage using create_lathe_body or bmesh ...

# 2. Engine cowling (slightly different radius section)
# ... 

# 3. Wings (both sides)
# ...

# 4. Canopy
# ...

# 5. Tail surfaces
# ...

# 6. Type-specific features (landing gear / turret / torpedo)
# ...

# --- Join & Finalize ---
bpy.ops.object.select_all(action='DESELECT')
for o in all_objects:
    if o: o.select_set(True)
bpy.context.view_layer.objects.active = all_objects[0]
bpy.ops.object.join()
final = bpy.context.active_object
final.name = "__MODEL_NAME__"

# Smooth shading
bpy.ops.object.shade_smooth()

# UV unwrap
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.02)
bpy.ops.object.mode_set(mode='OBJECT')

# --- Export GLB ---
bpy.ops.object.select_all(action='DESELECT')
final.select_set(True)
bpy.context.view_layer.objects.active = final
bpy.ops.export_scene.gltf(
    filepath=OUTPUT_PATH,
    export_format='GLB',
    use_selection=True,
    export_apply=True,
    export_normals=True,
    export_materials='EXPORT',
    export_draco_mesh_compression_enable=False,
)
print(f"SCULPTOR_EXPORT_OK: {OUTPUT_PATH}")
print(f"VERTICES: {len(final.data.vertices)}")
print(f"FACES: {len(final.data.polygons)}")
print(f"MATERIALS: {len(final.data.materials)}")
```
"""

    ship_knowledge = """
### SHIP-SPECIFIC MODELING GUIDE

#### Coordinate System (Ships)
- **Y-axis** = bow (+Y) to stern (-Y)
- **X-axis** = port (-X) to starboard (+X)  
- **Z-axis** = keel (-Z) to masthead (+Z)

#### Hull shapes should use the existing create_hull() function.
#### Superstructure should use beveled boxes for realistic edges.
"""

    if model_type == "aircraft":
        return core + aircraft_knowledge
    else:
        return core + ship_knowledge


def get_aircraft_specs(aircraft_type: str) -> dict:
    """Return precise blueprint specs for an aircraft type."""
    specs = {
        'fighter': {
            'name': 'F4U Corsair',
            'length': 10.26,
            'wingspan': 12.50,
            'height': 4.90,
            'engine_diameter': 1.37,
            'prop_diameter': 4.06,
            'prop_blades': 3,
            'max_fuselage_radius': 0.72,
            'cowl_radius': 0.68,
            'description': 'Sleek cigar-shaped body with distinctive inverted gull wing',
            'unique_features': [
                'Inverted gull wing (inner wings angle DOWN -3°, outer angle UP)',
                'Very long nose section — engine cowl takes up ~40% of fuselage',
                'Bubble canopy set far back on spine',
                'Large 3-blade propeller (4m diameter)',
            ],
        },
        'dive_bomber': {
            'name': 'SBD Dauntless',
            'length': 10.09,
            'wingspan': 12.65,
            'height': 4.14,
            'engine_diameter': 1.17,
            'prop_diameter': 3.12,
            'prop_blades': 3,
            'max_fuselage_radius': 0.62,
            'cowl_radius': 0.55,
            'description': 'Thin stubby body with ENORMOUS straight wings wider than fuselage',
            'unique_features': [
                'Straight wide wings — wingspan EXCEEDS fuselage length',
                'PROMINENT fixed landing gear with teardrop wheel fairings',
                'Long tandem greenhouse canopy (pilot + rear gunner)',
                'Centerline bomb slung under fuselage',
            ],
        },
        'torpedo_bomber': {
            'name': 'TBF Avenger',
            'length': 12.48,
            'wingspan': 16.51,
            'height': 4.70,
            'engine_diameter': 1.38,
            'prop_diameter': 3.89,
            'prop_blades': 3,
            'max_fuselage_radius': 1.05,
            'cowl_radius': 0.78,
            'description': 'Fat deep body housing torpedo bay — largest of the three',
            'unique_features': [
                'Deep "pregnant" fuselage belly for torpedo bay (max_R ~1.05m)',
                'Prominent DORSAL BALL TURRET behind canopy',
                'TORPEDO slung externally under fuselage center',
                'Largest wingspan of all three (16.5m)',
                'Tallest vertical tail fin',
            ],
        },
    }
    return specs.get(aircraft_type, specs['fighter'])
