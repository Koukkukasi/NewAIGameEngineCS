import bpy, bmesh, math, os
from mathutils import Vector, Matrix

# --- Configuration ---
INPUT_FILEPATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb"
OUTPUT_FILEPATH = r"C:\\Users\\ilmiv\\NewAIGameEngineC#\\src\\Games\\MaritimeGame\\Assets\\Models\\aircraft_fighter_v8.glb" # Overwrite existing
MODEL_NAME = "F4U_Corsair"

# --- Constants for F4U dimensions ---
F4U_LENGTH = 10.26 # meters
F4U_WINGSPAN = 12.5 # meters
F4U_PROP_RADIUS = 2.03 # 4.06m diameter
F4U_MAX_FUSELAGE_RADIUS = 0.72 # approx. for sleekness
F4U_ENGINE_COWL_RADIUS = 0.68 # slightly narrower than max fuselage

# --- Utility Functions ---
def make_mat(name, color, metallic=0.3, roughness=0.6, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
        bsdf.inputs['Roughness'].default_value = roughness
        bsdf.inputs['Metallic'].default_value = metallic
        if alpha < 1.0:
            bsdf.inputs['Alpha'].default_value = alpha
    return mat

def create_propeller(x, y, z, radius, blades=3, hub_radius=0.18, blade_width=0.3, name="Propeller"):
    """Creates a simple propeller with blades."""
    # Create an empty object to parent blades to
    prop_parent_obj = bpy.data.objects.new(name + "_Parent", None)
    bpy.context.collection.objects.link(prop_parent_obj)
    prop_parent_obj.location = (x, y, z)

    # Create hub
    bpy.ops.mesh.primitive_uv_sphere_add(
        segments=16, ring_count=8, radius=hub_radius,
        location=(0, 0, 0)) # Relative to parent
    hub = bpy.context.active_object
    hub.name = name + "_Hub"
    hub.parent = prop_parent_obj

    blade_objs = [hub]
    blade_length = radius - hub_radius

    for i in range(blades):
        angle = 2 * math.pi * i / blades
        
        bm = bmesh.new()
        
        # Create initial face for the blade base
        verts_base = [
            Vector((-blade_width/2, hub_radius, 0)),
            Vector((blade_width/2, hub_radius, 0)),
            Vector((blade_width/2, hub_radius, 0.05)), # Slight thickness
            Vector((-blade_width/2, hub_radius, 0.05))
        ]
        face_base = bm.faces.new(verts_base)
        
        # Extrude and shape blade
        num_extrusions = 5
        for j in range(num_extrusions):
            ret = bmesh.ops.extrude_face_region(bm, geom=[face_base])
            extruded_faces = [ele for ele in ret['geom'] if isinstance(ele, bmesh.types.BMFace)]
            if not extruded_faces: break 
            
            face_base = extruded_faces[0] 
            verts = list(face_base.verts) 
            
            # Move along Y (blade length)
            bmesh.ops.translate(bm, verts=verts, vec=(0, blade_length / num_extrusions, 0))
            
            # Taper and twist
            taper_factor = 1.0 - (j / num_extrusions) * 0.7 
            bmesh.ops.scale(bm, verts=verts, vec=(taper_factor, 1, taper_factor * 0.5)) 
            
            twist_angle = math.radians((j / num_extrusions) * 35) 
            face_center = sum((v.co for v in verts), Vector()) / len(verts)
            bmesh.ops.rotate(bm, verts=verts, cent=face_center, matrix=Matrix.Rotation(twist_angle, 4, 'Y'))
        
        blade_mesh = bpy.data.meshes.new(f"Blade_Mesh_{i}")
        bm.to_mesh(blade_mesh)
        bm.free()
        
        blade_obj = bpy.data.objects.new(f"Blade_{i}", blade_mesh)
        bpy.context.collection.objects.link(blade_obj)
        blade_obj.parent = prop_parent_obj
        
        blade_obj.rotation_euler.y = angle
        
        for p in blade_mesh.polygons: p.use_smooth = True
        blade_objs.append(blade_obj)

    # Join hub and blades into a single propeller object
    bpy.ops.object.select_all(action='DESELECT')
    for obj in blade_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active