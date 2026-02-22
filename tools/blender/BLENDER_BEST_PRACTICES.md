# Blender 5.0 — Complete Guide for 100% Reference-Accurate Game Models

Comprehensive techniques guide for creating blueprint-accurate WW2 ship models in the AI Game Engine's Blender asset pipeline.

---

## Table of Contents
1. [API Changes in Blender 5.0](#1-api-changes)
2. [Blueprint Reference Workflow](#2-blueprint-reference-workflow)
3. [Hull Generation (BMesh Lofting)](#3-hull-generation)
4. [Hard Surface Modeling](#4-hard-surface-modeling)
5. [Smooth Shading & Normals](#5-smooth-shading--normals)
6. [PBR Materials](#6-pbr-materials)
7. [UV Unwrapping (Automated)](#7-uv-unwrapping)
8. [Normal Map Baking](#8-normal-map-baking)
9. [LOD Generation](#9-lod-generation)
10. [GLB/glTF Export](#10-glb-export)
11. [Performance Optimization](#11-performance)
12. [Our Pipeline Status](#12-pipeline-status)

---

## 1. API Changes

| Feature | Old (Blender 4.x) | New (Blender 5.0) |
|---------|-------------------|-------------------|
| Material nodes | `mat.use_nodes = True` | Deprecated (auto-enabled, removed in 6.0) |
| Context override | `bpy.ops.xxx(ctx, ...)` dict | Explicit selection management |
| Property access | `obj['prop']` dict style | `get_transform()`/`set_transform()` for perf |
| Auto Smooth | Mesh property | "Smooth by Angle" modifier |
| Private modules | `bl_console_utils` accessible | Now private, do not use |

---

## 2. Blueprint Reference Workflow

### The 3-View Method
To achieve 100% accuracy, use **3 orthographic blueprint views** (side/front/top):

```python
# Import reference images as Empty objects
bpy.ops.object.empty_image_add(filepath="side_view.png")
img_obj = bpy.context.active_object
img_obj.empty_display_type = 'IMAGE'
img_obj.empty_image_side = 'FRONT'  # Restrict to front view only
```

### Key Alignment Rules
1. **Align key features to origin** (centerline, waterline, midships)
2. **Scale all views consistently** using a known dimension
3. **Lock reference images** (make unselectable) to prevent accidental moves
4. **Use Quad View** (`Ctrl+Alt+Q`) to see all 3 views simultaneously
5. **Always model in orthographic** mode to maintain accurate proportions

### For Programmatic Generation
Since we generate procedurally, we replicate this by:
- Defining each cross-section as parametric equations
- Using real blueprint measurements (L, B, H, draft) as input parameters
- Sampling hull profiles at regular stations along the length

---

## 3. Hull Generation (BMesh Lofting)

### Cross-Section Lofting (Our Current Method — Correct ✅)
The most accurate way to generate a ship hull programmatically:

```python
import bmesh, math

bm = bmesh.new()
profiles = []  # List of vertex rings

for station in range(num_stations + 1):
    t = station / num_stations  # 0.0 (stern) → 1.0 (bow)
    y = (t - 0.5) * length
    
    # Calculate half-width at this station from blueprint data
    half_beam = get_beam_at_station(t, beam, ship_type) / 2.0
    
    ring = []
    for j in range(radial_segments + 1):
        theta = (j / radial_segments) * math.pi
        vx = math.cos(theta) * half_beam
        vz = -math.sin(theta) * draft
        ring.append(bm.verts.new((vx, y, vz)))
    profiles.append(ring)

# Loft: connect adjacent rings with quad faces
for i in range(num_stations):
    for j in range(radial_segments):
        v1, v2 = profiles[i][j], profiles[i][j+1]
        v3, v4 = profiles[i+1][j+1], profiles[i+1][j]
        bm.faces.new((v1, v2, v3, v4))

bm.normal_update()
mesh = bpy.data.meshes.new("Hull")
bm.to_mesh(mesh)
bm.free()
```

### Advanced Hull Techniques
- **Station-based profiles**: Use real blueprint station lines (10-20 stations) with interpolation
- **Bulbous bow**: Add extra stations in the bow region with inverse curvature
- **Torpedo bulge**: Widen the cross-section at waterline amidships
- **Transom stern**: Flat vertical face at stern (for destroyers)
- **Deck camber**: Slight upward curve across the deck (crown ~1/50 of beam)

---

## 4. Hard Surface Modeling

### For Turrets, Superstructure, Funnels
These are mechanical/industrial shapes — use **hard surface** techniques:

| Technique | When to Use | Python Implementation |
|-----------|-------------|----------------------|
| **Edge Loops** | Define sharp edges on round surfaces | `bmesh.ops.subdivide_edges()` |
| **Bevel** | Soften hard edges (realistic steel) | `bmesh.ops.bevel(bm, geom=edges, offset=0.02, segments=2)` |
| **Inset** | Panel lines on flat surfaces | `bmesh.ops.inset_region()` |
| **Extrude** | Build up from base shapes | `bmesh.ops.extrude_face_region()` |
| **Mirror** | Symmetrical components | Mirror modifier or manual duplication |

### Turret Modeling Best Practice
```python
# 1. Start with cylinder for barbette
# 2. Extrude upward for housing
# 3. Add inset for armor plates
# 4. Separate barrel geometry
# 5. Add rangefinder as thin box
# Don't use SubSurf on turrets — keep sharp steel edges
```

### Superstructure Layering
Build bridge towers level-by-level (Bismarck had 7 levels):
1. Conning tower (armored core)
2. Compass platform
3. Admiral's bridge  
4. Navigation bridge
5. Signal deck
6. Fire control director
7. Rangefinder

---

## 5. Smooth Shading & Normals

### The 3-Step Recipe for Clean Game Shading

**Step 1: Apply Smooth Shading**
```python
bpy.ops.object.shade_smooth()
```

**Step 2: Auto Smooth (Smooth by Angle)**
```python
# Blender 5.0: Use modifier instead of mesh property
mod = obj.modifiers.new(name="SmoothByAngle", type='SMOOTH_BY_ANGLE')
mod.angle = math.radians(30)  # Sharp above 30°, smooth below
```

**Step 3: Weighted Normals** (Critical for flat steel surfaces)
```python
mod = obj.modifiers.new(name="WeightedNormal", type='WEIGHTED_NORMAL')
mod.mode = 'FACE_AREA'  # Larger faces dominate normal calculation
mod.weight = 50
mod.keep_sharp = True
```

### Mark Sharp Edges
```python
# In edit mode, mark specific edges as sharp
for edge in bm.edges:
    angle = edge.calc_face_angle_signed()
    if abs(angle) > math.radians(60):
        edge.smooth = False  # Sharp edge
```

### Why This Matters
Without Weighted Normals, large flat surfaces on turrets and hull plates appear **curved/wavy** due to vertex normal averaging. The modifier fixes this by weighting normals toward larger faces.

---

## 6. PBR Materials

### Ship Hull Material (Steel + Paint + Rust)

```python
# glTF-compatible PBR setup
mat = bpy.data.materials.new("Ship_Hull")
mat.use_nodes = True
nodes = mat.node_tree.nodes
links = mat.node_tree.links

bsdf = nodes.get("Principled BSDF")

# Base: Dark gray naval paint
bsdf.inputs['Base Color'].default_value = (0.15, 0.15, 0.18, 1.0)
bsdf.inputs['Metallic'].default_value = 0.4   # Painted steel
bsdf.inputs['Roughness'].default_value = 0.65  # Weathered paint

# For advanced materials, add:
# - Noise Texture → ColorRamp → Mix for rust patches
# - Voronoi Texture → Bump for welded panel lines
# - Gradient Texture for waterline paint transition
```

### Material Layers for Realism
| Layer | Metallic | Roughness | Color |
|-------|----------|-----------|-------|
| Base steel | 1.0 | 0.3 | Gray (0.5, 0.5, 0.5) |
| Navy paint | 0.0 | 0.65 | Dark gray (0.15, 0.15, 0.18) |
| Rust patches | 0.2 | 0.9 | Orange-brown (0.4, 0.15, 0.05) |
| Deck wood | 0.0 | 0.8 | Tan (0.6, 0.45, 0.25) |

### glTF Material Constraints
- Only `Principled BSDF` is exported
- Procedural textures must be **baked to images** before export
- Normal maps: use `Normal Map` node (not `Bump`), set to `Non-Color`
- ORM packing: Occlusion=Red, Roughness=Green, Metallic=Blue

---

## 7. UV Unwrapping (Automated)

```python
def auto_uv_unwrap(obj):
    """Smart UV Project for game-ready UVs"""
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66),
        island_margin=0.02,
        area_weight=0.0,
        correct_aspect=True
    )
    bpy.ops.object.mode_set(mode='OBJECT')
```

### UV Best Practices for Ships
- **Smart Project** works well for mechanical shapes (turrets, superstructure)
- **Cylinder Projection** better for hull (follow the length)
- Set `island_margin=0.02` minimum to prevent texture bleeding
- For lightmaps: use `bpy.ops.uv.lightmap_pack()` on a 2nd UV channel

---

## 8. Normal Map Baking (Hi-Poly → Lo-Poly)

### Complete Workflow
```python
def bake_normal_map(hi_poly, lo_poly, resolution=2048):
    """Bake detail from high-poly model to low-poly normal map"""
    # 1. Ensure Cycles renderer
    bpy.context.scene.render.engine = 'CYCLES'
    bpy.context.scene.cycles.samples = 1  # 1 sample is enough for normals
    
    # 2. Create target image
    img = bpy.data.images.new("NormalMap", resolution, resolution)
    
    # 3. Add image texture node to lo-poly material
    mat = lo_poly.data.materials[0]
    tex_node = mat.node_tree.nodes.new('ShaderNodeTexImage')
    tex_node.image = img
    tex_node.image.colorspace_settings.name = 'Non-Color'
    tex_node.select = True
    mat.node_tree.nodes.active = tex_node
    
    # 4. Select hi-poly first, then lo-poly (active)
    bpy.ops.object.select_all(action='DESELECT')
    hi_poly.select_set(True)
    lo_poly.select_set(True)
    bpy.context.view_layer.objects.active = lo_poly
    
    # 5. Bake
    bpy.context.scene.render.bake.use_selected_to_active = True
    bpy.context.scene.render.bake.cage_extrusion = 0.1
    bpy.ops.object.bake(type='NORMAL')
    
    # 6. Save
    img.filepath_raw = "//textures/normal_map.png"
    img.file_format = 'PNG'
    img.save()
```

### When to Use
- Bake detailed hull rivet patterns from hi-poly to lo-poly
- Capture superstructure panel lines without extra geometry
- Transfer detailed turret armor plate edges to game-ready mesh

---

## 9. LOD Generation

### Automated LOD Pipeline
```python
def generate_lods(obj, ratios=[1.0, 0.5, 0.25, 0.1]):
    """Generate LOD meshes using Decimate modifier"""
    lods = []
    for i, ratio in enumerate(ratios):
        # Duplicate
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.duplicate()
        lod = bpy.context.active_object
        lod.name = f"{obj.name}_LOD{i}"
        
        if ratio < 1.0:
            # Add Decimate modifier
            mod = lod.modifiers.new(name="Decimate", type='DECIMATE')
            mod.ratio = ratio
            bpy.ops.object.modifier_apply(modifier="Decimate")
        
        lods.append(lod)
    return lods
```

### Recommended LOD Ratios for Naval Game
| LOD | Ratio | Use Case | Approx. Polys (Battleship) |
|-----|-------|----------|---------------------------|
| LOD0 | 1.0 | Close-up / hero ship | ~50k |
| LOD1 | 0.5 | Medium range (2-5km) | ~25k |
| LOD2 | 0.25 | Far range (5-10km) | ~12k |
| LOD3 | 0.1 | Distant / radar dots | ~5k |

---

## 10. GLB/glTF Export

### Optimal Export Settings
```python
bpy.ops.export_scene.gltf(
    filepath=output_path,
    export_format='GLB',           # Binary (smaller file)
    use_selection=True,            # Only selected object
    export_apply=True,             # Apply modifiers
    export_normals=True,           # Include normals
    export_colors=False,           # Skip vertex colors unless used
    export_materials='EXPORT',     # Include PBR materials
    export_image_format='AUTO',    # Let Blender decide
    export_draco_mesh_compression_enable=True,  # Compress mesh
    export_draco_mesh_compression_level=6,
)
```

### glTF Material Node Setup
```
Image Texture (Base Color) ──→ Principled BSDF.Base Color
Image Texture (Non-Color)  ──→ Normal Map ──→ Principled BSDF.Normal
Image Texture (Non-Color)  ──→ Separate RGB ──→ R: AO, G: Roughness, B: Metallic
```

---

## 11. Performance Optimization

### Avoid `bpy.ops` for Primitives (Future Goal)
```python
# SLOW: ~10ms per call with undo/UI overhead
bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, z))

# FAST: ~0.1ms direct mesh creation
def create_box_fast(x, y, z, sx, sy, sz):
    verts = [
        (x-sx, y-sy, z-sz), (x+sx, y-sy, z-sz),
        (x+sx, y+sy, z-sz), (x-sx, y+sy, z-sz),
        (x-sx, y-sy, z+sz), (x+sx, y-sy, z+sz),
        (x+sx, y+sy, z+sz), (x-sx, y+sy, z+sz),
    ]
    faces = [(0,1,2,3), (4,7,6,5), (0,4,5,1),
             (1,5,6,2), (2,6,7,3), (3,7,4,0)]
    mesh = bpy.data.meshes.new("Box")
    mesh.from_pydata(verts, [], faces)
    obj = bpy.data.objects.new("Box", mesh)
    bpy.context.collection.objects.link(obj)
    return obj
```

### Geometry Nodes for Repeated Elements
For scattered details (AA guns, bollards, portholes), Geometry Nodes' C++ backend is faster than Python loops.

### Instancing
Use linked duplicates (`Alt+D`) for repeated geometry (AA tubs, casemate guns) — shares mesh data, saves memory.

---

## 12. Pipeline Status

```
ship_generator.py
├── create_hull()         → bmesh lofting       ✅ OPTIMAL
├── build_battleship()    → bpy.ops primitives  ⚠️ Works, could optimize
├── build_cruiser()       → bpy.ops primitives  ⚠️ Works, could optimize
├── build_destroyer()     → bpy.ops primitives  ⚠️ Works, could optimize
├── build_torpedo_boat()  → bpy.ops primitives  ⚠️ Works, could optimize
├── build_submarine()     → bpy.ops primitives  ⚠️ Works, could optimize
├── build_carrier()       → bpy.ops primitives  ⚠️ Works, could optimize
├── create_aircraft()     → bpy.ops primitives  ⚠️ Works, could optimize
├── join_objects()        → Blender 5.0 compat  ✅ FIXED
├── UV unwrap             → Not implemented     ❌ TODO
├── Smooth shading        → Not implemented     ❌ TODO
├── Weighted normals      → Not implemented     ❌ TODO
├── PBR materials         → Basic flat color     ⚠️ Minimal
├── Normal map baking     → Not implemented     ❌ TODO
├── LOD generation        → Not implemented     ❌ TODO
└── GLB export            → Basic export         ⚠️ No Draco compression
```

### Upgrade Priority
1. **Smooth shading + Weighted Normals** — Biggest visual improvement
2. **UV unwrap** — Required for textures
3. **PBR materials** — Steel/paint/rust realism
4. **LOD generation** — Performance at scale
5. **Normal map baking** — Hi-poly detail on lo-poly mesh
6. **Replace `bpy.ops` with bmesh** — Generation speed

---

## References
- [Blender 5.0 Python API](https://docs.blender.org/api/5.0/)
- [BMesh Module Reference](https://docs.blender.org/api/5.0/bmesh.html)
- [BMesh Design Document](https://wiki.blender.org/wiki/Source/Modeling/BMesh/Design)
- [glTF Material Guide](https://docs.blender.org/manual/en/latest/addons/import_export/scene_gltf2.html)
- [Blender Best Practices](https://docs.blender.org/api/current/info_best_practice.html)
- [Weighted Normals Modifier](https://docs.blender.org/manual/en/latest/modeling/modifiers/modify/weighted_normal.html)
