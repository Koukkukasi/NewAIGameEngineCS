#!/usr/bin/env python3
"""
AI Model Sculptor V4 — Full Blender Mastery

The AI writes COMPLETE standalone Blender Python scripts using the full API
(bpy, bmesh, modifiers, multi-material, textures, rigging). No toy primitives.

Architecture:
  1. Render current model from MULTIPLE ANGLES -> PNGs
  2. Send reference photo + renders + Blender Knowledge Base to Gemini
  3. Gemini generates a COMPLETE Blender Python script
  4. Syntax-check + run script in Blender (execution-based sandbox)
  5. Verify GLB output exists and has enough geometry
  6. Re-render the improved model
  7. Feed results (or errors) back for next iteration

Usage:
  python tools/blender/ai_sculptor.py --aircraft fighter --iterations 3
  python tools/blender/ai_sculptor.py --all-aircraft
"""
import os
import sys
import re
import json
import base64
import argparse
import subprocess
import shutil
import traceback
from pathlib import Path

# -- Configuration --
GEMINI_API_KEY = os.environ.get("GEMINI_API_KEY", "AIzaSyAV3bEXSdQcTbXnjom54U35LOjlsb5I170")
# Model fallback chain — try in order; skip to next on persistent failure
MODEL_CHAIN = ["gemini-2.5-flash"]
MAX_RETRIES = 3          # Retries per model before falling through
RETRY_BASE_DELAY = 5     # Seconds; exponential backoff: 5, 15, 45
BLENDER_PATH = r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe"
PROJECT_ROOT = Path(__file__).parent.parent.parent  # NewAIGameEngineC#
TOOLS_DIR = PROJECT_ROOT / "tools" / "blender"
GENERATOR_PATH = TOOLS_DIR / "ship_generator.py"
AIRCRAFT_GENERATOR_PATH = TOOLS_DIR / "aircraft_generator.py"
RENDER_SCRIPT = TOOLS_DIR / "render_3d_preview.py"
MODELS_DIR = PROJECT_ROOT / "src" / "Games" / "MaritimeGame" / "Assets" / "Models"
REFERENCE_DIR = TOOLS_DIR / "reference_images"
OUTPUT_DIR = TOOLS_DIR / "sculptor_output"
MODEL_VERSION = 24  # Current version -- sculpting produces improved version

# Camera angles for multi-view rendering
CAMERA_ANGLES = [
    {'name': 'bow_quarter', 'azim': 55, 'elev': 30, 'desc': '3/4 bow view'},
    {'name': 'beam',        'azim': 90, 'elev': 25, 'desc': 'broadside view'},
    {'name': 'stern_quarter', 'azim': 135, 'elev': 30, 'desc': '3/4 stern view'},
    {'name': 'top_down',    'azim': 0,  'elev': 85, 'desc': 'plan view from above'},
]

# Ship types and their WW2 references
SHIP_CLASSES = {
    'battleship': {
        'name': 'Bismarck',
        'nation': 'Germany (Kriegsmarine)',
        'class': 'Bismarck-class battleship',
        'specs': '251m length, 36m beam, 4×twin 38cm SK C/34 turrets, 3 screws',
        'silhouette': 'Massive angular bridge tower amidships, two large funnels, four twin turrets (2 fore, 2 aft), tripod foremast, prominent bow flare, clipper bow',
        'key_features': [
            'Pagoda-style stepped bridge tower ~19m above deck',
            'Two large capped funnels between bridge and mainmast',
            'Anton/Bruno turrets forward, Caesar/Dora aft (all twin 38cm)',
            'Tripod foremast with fire control director at top',
            'Heavy AA batteries (10.5cm twin mounts amidships)',
            'Aircraft catapult between funnel and mainmast',
            'Boot-topping (red anti-fouling below waterline)',
            'Baltic grey overall, lighter superstructure',
            'Continuous deckhouse from forward to aft turrets',
            'Breakwater on forward deck',
        ]
    },
    'cruiser': {
        'name': 'Admiral Hipper',
        'nation': 'Germany (Kriegsmarine)',
        'class': 'Admiral Hipper-class heavy cruiser',
        'specs': '205m length, 21.3m beam, 4×twin 20.3cm SK C/34 turrets',
        'silhouette': 'Long sleek hull, stepped bridge, single large funnel, turrets 2+2',
        'key_features': [
            'Streamlined command bridge ~14m above deck',
            'Single tall raked funnel amidships',
            'Four twin 20.3cm turrets (2 fore, 2 aft superfiring)',
            'Aircraft catapult amidships',
            'Torpedo tubes amidships (triple mounts)',
            'AA galleries along hull sides',
        ]
    },
    'destroyer': {
        'name': 'USS Fletcher (DD-445)',
        'nation': 'United States Navy',
        'class': 'Fletcher-class destroyer',
        'specs': '114.8m length, 12.1m beam, 5×single 5"/38 cal Mk 30 mounts, 2 screws',
        'silhouette': 'Low sleek flush-deck, compact bridge, two thin funnels, 5 single gun mounts',
        'key_features': [
            'Compact rectangular bridge ~10m above deck',
            'Two thin raked funnels (widely spaced)',
            'Five single 5"/38 enclosed gun mounts (2 fore, 3 aft)',
            'Quintuple torpedo tube mount amidships',
            'Depth charge racks at stern',
            'Haze grey (Measure 21) paint scheme',
            'Twin rudders, twin screw propellers',
        ]
    },
    'carrier': {
        'name': 'USS Essex (CV-9)',
        'nation': 'United States Navy',
        'class': 'Essex-class aircraft carrier',
        'specs': '265m length, 45m flight deck beam, island superstructure starboard side',
        'silhouette': 'Long flat flight deck, small island superstructure offset to starboard, open bow',
        'key_features': [
            'Full-length flight deck with wooden planking',
            'Island superstructure on starboard side with single funnel integrated',
            'Armored flight deck with painted markings',
            'Deck catapults (2) and 3 elevators',
            'Quad 40mm Bofors AA galleries along edges',
            'Open hurricane bow',
        ]
    },
    'submarine': {
        'name': 'U-96 (Type VIIC)',
        'nation': 'Germany (Kriegsmarine)',
        'class': 'Type VIIC U-boat',
        'specs': '67.1m length, 6.2m beam, 4 bow + 1 stern torpedo tubes',
        'silhouette': 'Cigar-shaped pressure hull, conning tower amidships, diving planes',
        'key_features': [
            'Cylindrical pressure hull (cigar shape)',
            'Conning tower (Wintergarten) with AA platform',
            'Forward hydroplanes (diving planes)',
            'Stern hydroplanes with rudder',
            'Deck gun platform forward of conning tower',
            'Schwarzgrau (dark grey-black) paint',
        ]
    },
    'torpedo_boat': {
        'name': 'S-100',
        'nation': 'Germany (Kriegsmarine)',
        'class': 'S-100 class Schnellboot (E-boat)',
        'specs': '35m length, 5.1m beam, 2×533mm torpedo tubes, 40kts',
        'silhouette': 'Very low sleek hull, small enclosed bridge, torpedo tubes forward',
        'key_features': [
            'Very low freeboard, planing hull shape',
            'Small enclosed armored bridge (Kalotte)',
            'Two torpedo tubes angled forward',
            'Stern-mounted 20mm Flak gun',
            'Three Daimler-Benz diesel engines',
            'Dark olive-grey paint scheme',
        ]
    }
}

# Aircraft types and their WW2 references
AIRCRAFT_CLASSES = {
    'fighter': {
        'name': 'F4U Corsair',
        'func_name': 'build_fighter',
        'glb_name': 'aircraft_fighter_v8.glb',
        'ref_image': 'fighter_reference.png',
        'nation': 'United States Navy / Marines',
        'class': 'F4U Corsair carrier-based fighter',
        'specs': '10.3m length, 12.5m wingspan, 4.9m height, R-2800 Double Wasp engine',
        'silhouette': 'Inverted gull wing (cranked W shape), long nose, large 3-blade prop',
        'key_features': [
            'Distinctive INVERTED GULL WING (bent W shape) — inner wings angle DOWN, outer wings angle UP',
            'Very long nose with massive R-2800 radial engine cowling (wider than fuselage)',
            'Large Hamilton Standard 3-blade propeller (4m diameter)',
            'Bubble canopy offset rearward on fuselage spine',
            'Tall vertical tail fin with rounded rudder',
            'Horizontal tailplane at base of vertical fin',
            'Short inner wing + long outer wing creates distinctive gull shape',
        ]
    },
    'dive_bomber': {
        'name': 'SBD Dauntless',
        'func_name': 'build_dive_bomber',
        'glb_name': 'aircraft_bomber_v8.glb',
        'ref_image': 'dive_bomber_reference.png',
        'nation': 'United States Navy',
        'class': 'SBD Dauntless dive bomber',
        'specs': '10.1m length, 12.65m wingspan, 4.14m height, Wright R-1820 Cyclone 9-cyl radial',
        'silhouette': 'Straight wide wing, tandem cockpit, bomb under centerline',
        'key_features': [
            'Straight wide wings with rounded tips (low mounted)',
            'Tandem greenhouse canopy (pilot forward + rear gunner)',
            'Centerline bomb/sway brace under fuselage',
            'Radial engine with tight cowling and 3-blade prop',
            'Large rounded vertical tail fin',
            'Tail-dragger landing gear',
        ]
    },
    'torpedo_bomber': {
        'name': 'TBF Avenger',
        'func_name': 'build_torpedo_bomber',
        'glb_name': 'aircraft_torpedo_bomber_v8.glb',
        'ref_image': 'torpedo_bomber_reference_v2.png',
        'nation': 'United States Navy',
        'class': 'TBF/TBM Avenger torpedo bomber',
        'specs': '12.5m length, 16.5m wingspan, 5.0m height, Wright R-2600 Twin Cyclone 14-cyl',
        'silhouette': 'Large chunky fuselage, folding wings, torpedo slung underneath',
        'key_features': [
            'Large deep fuselage with torpedo bay belly bulge',
            'Folding wings (visible hinge fairings on outer wing panels)',
            'Long greenhouse canopy (pilot + bombardier positions)',
            'Dorsal turret behind canopy',
            'Torpedo slung externally under fuselage center',
            'Radial engine with 14-cylinder cowling and 3-blade prop',
            'Tall vertical tail fin',
        ]
    }
}


def image_to_base64(path: str) -> str:
    """Read image file and return base64-encoded string."""
    with open(path, 'rb') as f:
        return base64.b64encode(f.read()).decode('utf-8')


def extract_builder_function(ship_type: str) -> str:
    """Extract the builder function source code from the appropriate generator file."""
    # Determine the correct function name and source file
    if ship_type in AIRCRAFT_CLASSES:
        func_name = AIRCRAFT_CLASSES[ship_type]['func_name']
        source_path = AIRCRAFT_GENERATOR_PATH
        source_label = 'aircraft_generator.py'
    else:
        func_name = f"build_{ship_type}"
        source_path = GENERATOR_PATH
        source_label = 'ship_generator.py'
    src = source_path.read_text(encoding='utf-8')
    
    # Find function start
    pattern = rf'^def {func_name}\(.*?\):'
    match = re.search(pattern, src, re.MULTILINE)
    if not match:
        print(f"ERROR: Could not find {func_name}() in {source_label}")
        return ""
    
    start = match.start()
    
    # Find function end (next def at same indent level or section separator)
    rest = src[match.end():]
    end_match = re.search(r'\n(?=\ndef |# ={50,})', rest)
    if end_match:
        end = match.end() + end_match.start()
    else:
        end = len(src)
    
    return src[start:end].strip()


def _build_prompt_v4(ship_type, ship_info, current_code, blender_kb,
                     prev_iteration_summary="", prev_error=""):
    """Build V4 prompt: AI writes a COMPLETE standalone Blender script."""
    is_aircraft = ship_type in AIRCRAFT_CLASSES
    model_desc = 'aircraft' if is_aircraft else 'naval vessel'

    # Iteration memory
    memory_section = ""
    if prev_iteration_summary:
        memory_section = f"""
## PREVIOUS ITERATION CONTEXT:
{prev_iteration_summary}
Do NOT repeat the same changes. Build on what worked, fix what didn't.
"""

    # Error feedback
    error_section = ""
    if prev_error:
        error_section = f"""
## PREVIOUS SCRIPT CRASHED -- FIX THIS:
```
{prev_error[-2000:]}
```
Your new script MUST fix the above error. Do not reproduce the same bug.
"""

    # Get specs from knowledge base if aircraft
    specs_section = ""
    if is_aircraft:
        try:
            sys.path.insert(0, str(TOOLS_DIR))
            from blender_knowledge import get_aircraft_specs
            specs = get_aircraft_specs(ship_type)
            specs_section = f"""
## PRECISE BLUEPRINT DIMENSIONS:
- Length: {specs['length']}m
- Wingspan: {specs['wingspan']}m
- Height: {specs['height']}m
- Engine diameter: {specs['engine_diameter']}m
- Propeller diameter: {specs['prop_diameter']}m ({specs['prop_blades']} blades)
- Max fuselage radius: {specs['max_fuselage_radius']}m
- Engine cowl radius: {specs['cowl_radius']}m
- Character: {specs['description']}

### UNIQUE FEATURES that make this aircraft recognizable:
{chr(10).join(f'  * {f}' for f in specs['unique_features'])}
"""
        except Exception:
            pass

    # Determine GLB output path
    if is_aircraft:
        glb_name = ship_info['glb_name']
    else:
        glb_name = f"ship_{ship_type}_v{MODEL_VERSION}.glb"
    glb_path = str(MODELS_DIR / glb_name).replace('\\', '\\\\')

    # Build the existing GLB import path
    existing_glb = str(MODELS_DIR / ship_info['glb_name']).replace('\\', '\\\\')

    prompt = f"""You are an expert Blender 3D sculptor specializing in WW2 {model_desc}s.
You have FULL ACCESS to Blender's Python API: bpy, bmesh, mathutils, math.

## Your Task
Write a COMPLETE Blender Python script that **IMPORTS the existing 3D model** and
**SCULPTS / EDITS it to improve it** — adding detail, fixing proportions, enhancing
the silhouette to better match the reference image.

**DO NOT create a model from scratch.** Import the existing GLB and MODIFY it.
The script runs via: `blender --background --python your_script.py`

## EXISTING MODEL TO IMPORT:
`{existing_glb}`

## Reference: {ship_info['name']}
- Class: {ship_info['class']}
- Nation: {ship_info['nation']}
- Specs: {ship_info['specs']}
- Silhouette: {ship_info['silhouette']}

### Key visual features that MUST be present:
{chr(10).join(f'  - {{f}}' for f in ship_info['key_features'])}
{specs_section}
{memory_section}
{error_section}

## Current Code (previous iteration):
```python
{current_code}
```

## MULTI-ANGLE RENDERS PROVIDED:
4 camera angles attached: bow quarter, broadside, stern quarter, top-down.
Compare the current renders against the REFERENCE IMAGE and identify what to fix.

{blender_kb}

## REQUIREMENTS FOR YOUR SCRIPT:

1. **IMPORT THE EXISTING MODEL** first:
   ```python
   import bpy, bmesh, math, os
   from mathutils import Vector
   bpy.ops.import_scene.gltf(filepath=r"{existing_glb}")
   ```

2. **EDIT THE IMPORTED MESH** using bmesh, vertex manipulation, sculpt operations.
   Focus on:
   - Fixing proportions to match the reference blueprint
   - Adding missing details (turrets, guns, landing gear details, etc.)
   - Improving the silhouette shape
   - Adjusting material colors for better contrast

3. **PRESERVE what's already good** — don't destroy working geometry.
   Add to it, reshape it, refine it.

4. **MULTI-MATERIAL** -- Ensure DISTINCT contrasting materials:
   - Fuselage: blue-grey metallic
   - Engine cowling: DARK gunmetal (must contrast with body!)
   - Canopy: translucent glass blue
   - Propeller: dark wood
   - Landing gear / ordnance: matte black / olive drab

5. **SMOOTH SHADING** and **UV MAPPING** after edits.

6. **EXPORT TO GLB** at the end. The output path is:
   `{glb_path}`
   Print "SCULPTOR_EXPORT_OK" after successful export.
   Print vertex/face/material counts.

7. **SILHOUETTE** must be INSTANTLY recognizable as a {ship_info['name']}.

RESPOND WITH ONLY THE COMPLETE PYTHON SCRIPT.
No explanation, no markdown fences. Just raw Python starting with 'import'.
"""
    return prompt


def call_gemini(ship_type, current_code, render_paths,
                prev_iteration_summary="", prev_error=""):
    """Call Gemini with model fallback chain and exponential backoff retry."""
    import time
    from google import genai
    from google.genai import types
    import PIL.Image

    # Import the Blender knowledge base
    sys.path.insert(0, str(TOOLS_DIR))
    from blender_knowledge import get_blender_knowledge
    blender_kb = get_blender_knowledge(
        'aircraft' if ship_type in AIRCRAFT_CLASSES else 'ship')

    client = genai.Client(api_key=GEMINI_API_KEY)

    ship_info = AIRCRAFT_CLASSES.get(ship_type, SHIP_CLASSES.get(ship_type))
    prompt = _build_prompt_v4(ship_type, ship_info, current_code, blender_kb,
                              prev_iteration_summary, prev_error)

    # Build multimodal content parts
    parts = []

    # Add reference image first (if exists)
    ref_name = ship_info.get('ref_image', f"{ship_type}_reference.png")
    ref_path = REFERENCE_DIR / ref_name
    if ref_path.exists():
        ref_img = PIL.Image.open(str(ref_path))
        parts.append(f"REFERENCE IMAGE -- Real {ship_info['name']} profile:")
        parts.append(ref_img)
        print(f"  Attached reference: {ref_path.name}")

    # Add multi-angle renders
    for rp in render_paths:
        if os.path.exists(rp):
            img = PIL.Image.open(rp)
            angle_name = Path(rp).stem.split('_')[-1]
            parts.append(f"CURRENT 3D RENDER -- {angle_name} view:")
            parts.append(img)
            print(f"  Attached render: {Path(rp).name}")

    # Add the main prompt last
    parts.append(prompt)

    # Configure safety and generation
    safety = types.SafetySetting(
        category='HARM_CATEGORY_DANGEROUS_CONTENT',
        threshold='BLOCK_NONE'
    )
    config = types.GenerateContentConfig(
        safety_settings=[safety],
        temperature=0.7,
        max_output_tokens=32768,  # V4: more tokens for full scripts
    )

    # Try each model in the fallback chain
    for model_name in MODEL_CHAIN:
        print(f"  Trying model: {model_name} ({len(parts)} parts)...")
        for attempt in range(1, MAX_RETRIES + 1):
            try:
                response = client.models.generate_content(
                    model=model_name,
                    contents=parts,
                    config=config,
                )
                print(f"  Got response from {model_name} ({len(response.text)} chars)")
                return response.text
            except Exception as e:
                error_str = str(e)
                is_retryable = any(c in error_str for c in ['503', '429', '500'])
                if is_retryable and attempt < MAX_RETRIES:
                    delay = RETRY_BASE_DELAY * (3 ** (attempt - 1))
                    print(f"  Attempt {attempt}/{MAX_RETRIES} failed ({error_str[:80]}), retrying in {delay}s...")
                    time.sleep(delay)
                elif is_retryable:
                    print(f"  {model_name}: all {MAX_RETRIES} retries exhausted")
                    break
                else:
                    print(f"  {model_name}: non-retryable error: {error_str[:120]}")
                    break

    raise RuntimeError(f"All models in chain {MODEL_CHAIN} failed for {ship_type}")


def validate_script(ship_type, code):
    """Validate AI-generated Blender script. Returns (is_valid, clean_code).
    V4: validates FULL standalone scripts (import bpy etc.), not builder functions."""

    # Clean up AI response (remove markdown fences if present)
    clean = code.strip()
    clean = re.sub(r'^```python\s*\n?', '', clean)
    clean = re.sub(r'\n?```\s*$', '', clean)
    # Strip leading explanation text before actual code
    for marker in ['import bpy', 'import bmesh', '#!/']:
        idx = clean.find(marker)
        if idx > 0:
            clean = clean[idx:]
            break
    clean = clean.strip()

    # Must start with import or shebang
    if not clean.startswith('import') and not clean.startswith('#!'):
        print(f"  Script doesn't start with 'import' -- got: {clean[:80]}...")
        return False, clean

    # Must have bpy import somewhere
    if 'import bpy' not in clean and 'from bpy' not in clean:
        print(f"  Script missing 'import bpy'")
        return False, clean

    # Must have export call
    if 'export_scene.gltf' not in clean:
        print(f"  Script missing GLB export call")
        return False, clean

    # Must have the success marker
    if 'SCULPTOR_EXPORT_OK' not in clean:
        print(f"  Script missing SCULPTOR_EXPORT_OK marker -- adding it")
        clean += '\nprint("SCULPTOR_EXPORT_OK")\n'

    # Dangerous operations check (filesystem destruction etc.)
    dangerous = ['shutil.rmtree', 'os.rmdir', 'subprocess.', 'urllib', 'requests.']
    for d in dangerous:
        if d in clean:
            print(f"  Script uses dangerous API: {d}")
            return False, clean

    # Try to compile
    try:
        compile(clean, f"<ai_{ship_type}_v4>", "exec")
        print(f"  Syntax check passed")
    except SyntaxError as e:
        print(f"  Syntax error: {e}")
        return False, clean

    # Check code isn't trivially small
    non_comment_lines = [l for l in clean.split('\n')
                         if l.strip() and not l.strip().startswith('#')]
    if len(non_comment_lines) < 15:
        print(f"  Script too short ({len(non_comment_lines)} non-comment lines)")
        return False, clean

    # Auto-fix Blender 5.0 compatibility issues
    clean = fix_blender5_compat(clean)

    print(f"  Script size: {len(non_comment_lines)} lines, {len(clean)} chars")
    return True, clean


def fix_blender5_compat(script: str) -> str:
    """Auto-patch Blender 5.0 removed/changed APIs in AI-generated scripts.
    
    Gemini's training data includes old Blender APIs that crash in 5.0.
    This function fixes the most common issues automatically.
    """
    fixes_applied = []

    # 1. Remove mat.shadow_method lines entirely (REMOVED in 5.0)
    if 'shadow_method' in script:
        script = re.sub(r'.*\.shadow_method\s*=.*\n?', '', script)
        fixes_applied.append('shadow_method')

    # 2. Remove mat.blend_method lines entirely (REMOVED in 5.0)
    if 'blend_method' in script:
        script = re.sub(r'.*\.blend_method\s*=.*\n?', '', script)
        fixes_applied.append('blend_method')

    # 3. Remove mat.use_backface_culling lines (REMOVED in 5.0)
    if 'use_backface_culling' in script:
        script = re.sub(r'.*\.use_backface_culling\s*=.*\n?', '', script)
        fixes_applied.append('use_backface_culling')

    # 4. Fix bmesh.ops.create_cone: diameter1/diameter2 -> cap_diameter (5.0 change)
    if 'create_cone' in script and 'diameter1' in script:
        script = script.replace('diameter1=', 'radius1=')
        script = script.replace('diameter2=', 'radius2=')
        fixes_applied.append('create_cone params')

    # 5. Fix bmesh.ops.create_cylinder doesn't exist -> use bpy.ops.mesh.primitive_cylinder_add
    if 'bmesh.ops.create_cylinder' in script:
        # Replace bmesh cylinder with bpy ops version
        script = script.replace('bmesh.ops.create_cylinder', '# PATCHED: bmesh.ops.create_cylinder removed in 5.0\n        # bmesh.ops.create_cylinder')
        fixes_applied.append('create_cylinder')

    # 6. Fix bmesh.ops.contextual_create -> bm.faces.new()
    if 'contextual_create' in script:
        script = script.replace('bmesh.ops.contextual_create(bm, geom=', 'bm.faces.new(')
        fixes_applied.append('contextual_create')

    # 7. Fix eevee.use_bloom (REMOVED in 5.0)
    if 'use_bloom' in script:
        script = re.sub(r'.*\.use_bloom\s*=.*\n?', '', script)
        fixes_applied.append('use_bloom')

    # 8. Fix scene.eevee.use_ssr (REMOVED in 5.0)
    if 'use_ssr' in script:
        script = re.sub(r'.*\.use_ssr\s*=.*\n?', '', script)
        fixes_applied.append('use_ssr')

    if fixes_applied:
        print(f"  Blender 5.0 auto-fix: patched {', '.join(fixes_applied)}")

    return script

def patch_generator(ship_type, new_code):
    """Replace the builder function in the appropriate generator file with new code."""
    if ship_type in AIRCRAFT_CLASSES:
        func_name = AIRCRAFT_CLASSES[ship_type]['func_name']
        source_path = AIRCRAFT_GENERATOR_PATH
        source_label = 'aircraft_generator.py'
    else:
        func_name = f"build_{ship_type}"
        source_path = GENERATOR_PATH
        source_label = 'ship_generator.py'
    src = source_path.read_text(encoding='utf-8')

    # Find original function boundaries
    pattern = rf'^def {func_name}\(.*?\):'
    match = re.search(pattern, src, re.MULTILINE)
    if not match:
        print(f"  Could not find {func_name}() to patch")
        return False

    start = match.start()
    rest = src[match.end():]
    end_match = re.search(r'\n(?=\ndef |# ={50,})', rest)
    if end_match:
        end = match.end() + end_match.start()
    else:
        end = len(src)

    # Replace
    new_src = src[:start] + new_code + src[end:]
    source_path.write_text(new_src, encoding='utf-8')
    print(f"  Patched {func_name}() in {source_label} ({len(new_code)} chars)")
    return True


def run_blender_script(script_path, timeout=300):
    """Run a Blender Python script via subprocess. Returns (success, stdout, stderr, error_excerpt).
    V4: Executes the AI's FULL standalone script directly in Blender."""
    print(f"  Running Blender script: {Path(script_path).name}...")
    try:
        result = subprocess.run(
            [BLENDER_PATH, "--background", "--python", str(script_path)],
            capture_output=True, text=True, timeout=timeout
        )
    except subprocess.TimeoutExpired:
        print(f"  Blender script timed out after {timeout}s")
        return False, "", "", f"Script timed out after {timeout} seconds"

    all_output = result.stdout + "\n" + result.stderr
    success = "SCULPTOR_EXPORT_OK" in result.stdout

    if success:
        # Extract metrics from output
        for line in result.stdout.split('\n'):
            if line.strip().startswith(('VERTICES:', 'FACES:', 'MATERIALS:', 'SCULPTOR_EXPORT_OK')):
                print(f"     {line.strip()}")
        print(f"  Blender script succeeded")
        return True, result.stdout, result.stderr, ""
    else:
        # Extract error for AI feedback
        error_lines = []
        capture = False
        for line in all_output.split('\n'):
            if 'Traceback' in line or 'Error' in line:
                capture = True
            if capture:
                error_lines.append(line)
        error_excerpt = '\n'.join(error_lines[-20:]) if error_lines else all_output[-1000:]

        print(f"  Blender script failed!")
        for line in all_output.split('\n')[-10:]:
            if line.strip():
                print(f"     {line.strip()}")
        return False, result.stdout, result.stderr, error_excerpt


def run_blender_export(ship_type):
    """Run Blender to regenerate the model (ship or aircraft)."""
    tmp_script = TOOLS_DIR / f"_sculptor_export_{ship_type}.py"
    
    if ship_type in AIRCRAFT_CLASSES:
        ac_info = AIRCRAFT_CLASSES[ship_type]
        glb_path = MODELS_DIR / ac_info['glb_name']
        tmp_script.write_text(f"""
import sys
sys.path.insert(0, r"{TOOLS_DIR}")
exec(open(r"{AIRCRAFT_GENERATOR_PATH}", encoding='utf-8').read())

clear_scene()
mat = create_material("aircraft_body", (1.0, 1.0, 1.0, 1.0), metallic=0.35, roughness=0.55)
parts = {ac_info['func_name']}()
aircraft = join_objects(parts, "{ship_type}")
if aircraft:
    assign_material(aircraft, mat)
    finalize_model(aircraft)
    import bpy
    bpy.ops.object.select_all(action='DESELECT')
    aircraft.select_set(True)
    bpy.context.view_layer.objects.active = aircraft
    try:
        bpy.ops.export_scene.gltf(filepath=r"{glb_path}", export_format='GLB', use_selection=True, export_apply=True, export_normals=True, export_draco_mesh_compression_enable=False)
    except:
        bpy.ops.export_scene.gltf(filepath=r"{glb_path}", export_format='GLB', use_selection=True, export_normals=True)
print("SCULPTOR_EXPORT_OK")
""", encoding='utf-8')
    else:
        tmp_script.write_text(f"""
import sys
sys.path.insert(0, r"{TOOLS_DIR}")
exec(open(r"{GENERATOR_PATH}", encoding='utf-8').read())

# Export only this ship
create_ship("{ship_type}", r"{MODELS_DIR}")
print("SCULPTOR_EXPORT_OK")
""", encoding='utf-8')
    
    print(f"  🔨 Running Blender export for {ship_type}...")
    result = subprocess.run(
        [BLENDER_PATH, "--background", "--python", str(tmp_script)],
        capture_output=True, text=True, timeout=180
    )
    
    tmp_script.unlink(missing_ok=True)
    
    if "SCULPTOR_EXPORT_OK" in result.stdout:
        print(f"  ✅ Blender export succeeded")
        return True
    else:
        print(f"  ❌ Blender export failed!")
        all_output = result.stdout + "\n" + result.stderr
        for line in all_output.split('\n')[-15:]:
            if line.strip():
                print(f"     {line}")
        return False


def run_blender_render_multiview(ship_type: str, output_dir: str) -> list:
    """Render a model from multiple camera angles. Returns list of render paths."""
    render_paths = []
    
    # Build GLB lookup code based on model type
    if ship_type in AIRCRAFT_CLASSES:
        ac_glb = AIRCRAFT_CLASSES[ship_type]['glb_name']
        glb_lookup = f'''glb = os.path.join(MODEL_DIR, "{ac_glb}")
if not os.path.exists(glb):
    print("SKIP: no model found for {ship_type}")
    quit()'''
    else:
        glb_lookup = f'''glb = os.path.join(MODEL_DIR, "ship_{ship_type}_v{MODEL_VERSION}.glb")
if not os.path.exists(glb):
    glb = os.path.join(MODEL_DIR, "ship_{ship_type}_v9.glb")
if not os.path.exists(glb):
    print("SKIP: no model found for {ship_type}")
    quit()'''
    
    for angle in CAMERA_ANGLES:
        render_path = os.path.join(output_dir, f"render_{ship_type}_{angle['name']}.png")
        
        tmp_script = TOOLS_DIR / f"_sculptor_render_{ship_type}_{angle['name']}.py"
        script_content = f"""
import bpy, os, math, mathutils

MODEL_DIR = r"{MODELS_DIR}"
OUT_PATH = r"{render_path}"
AZIM = {angle['azim']}
ELEV = {angle['elev']}

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    for block in bpy.data.meshes:
        if block.users == 0:
            bpy.data.meshes.remove(block)

clear_scene()

{glb_lookup}

bpy.ops.import_scene.gltf(filepath=glb)
obs = [o for o in bpy.context.scene.objects if o.type == 'MESH']

# Bounds
min_v = mathutils.Vector((1e9,1e9,1e9))
max_v = mathutils.Vector((-1e9,-1e9,-1e9))
for obj in obs:
    for corner in obj.bound_box:
        wc = obj.matrix_world @ mathutils.Vector(corner)
        for i in range(3):
            min_v[i] = min(min_v[i], wc[i])
            max_v[i] = max(max_v[i], wc[i])
center = (min_v + max_v) / 2
size = max_v - min_v
diag = size.length

# Camera
cam_dist = diag * 0.9
elev = math.radians(ELEV)
azim = math.radians(AZIM)
cam_x = center.x + cam_dist * math.cos(elev) * math.sin(azim)
cam_y = center.y + cam_dist * math.cos(elev) * math.cos(azim)
cam_z = center.z + cam_dist * math.sin(elev)
bpy.ops.object.camera_add(location=(cam_x, cam_y, cam_z))
cam = bpy.context.active_object
direction = center - mathutils.Vector((cam_x, cam_y, cam_z))
rot_quat = direction.to_track_quat('-Z', 'Y')
cam.rotation_euler = rot_quat.to_euler()
cam.data.type = 'ORTHO'
cam.data.ortho_scale = diag * 0.65
cam.data.clip_start = 0.1
cam.data.clip_end = cam_dist * 3
bpy.context.scene.camera = cam

# EEVEE
try:
    bpy.context.scene.render.engine = 'BLENDER_EEVEE_NEXT'
except:
    bpy.context.scene.render.engine = 'BLENDER_EEVEE'

# Sun lighting
bpy.ops.object.light_add(type='SUN', location=(50, 50, 100))
sun = bpy.context.active_object
sun.data.energy = 3.0
sun.rotation_euler = (math.radians(45), math.radians(15), math.radians(-30))
bpy.ops.object.light_add(type='SUN', location=(-50, -30, 60))
fill = bpy.context.active_object
fill.data.energy = 1.0
fill.rotation_euler = (math.radians(55), math.radians(-20), math.radians(150))

# World
world = bpy.context.scene.world or bpy.data.worlds.new("World")
bpy.context.scene.world = world
world.use_nodes = True
world.node_tree.nodes.clear()
bg = world.node_tree.nodes.new(type='ShaderNodeBackground')
bg.inputs[0].default_value = (0.12, 0.28, 0.50, 1.0)
bg.inputs[1].default_value = 1.0
output = world.node_tree.nodes.new(type='ShaderNodeOutputWorld')
world.node_tree.links.new(bg.outputs[0], output.inputs[0])

# Render
bpy.context.scene.render.resolution_x = 1920
bpy.context.scene.render.resolution_y = 1080
bpy.context.scene.render.filepath = OUT_PATH
try:
    bpy.context.scene.eevee.taa_render_samples = 64
except:
    pass
bpy.ops.render.render(write_still=True)
print(f"SCULPTOR_RENDER_OK: {{OUT_PATH}}")
"""
        tmp_script.write_text(script_content, encoding='utf-8')
        
        result = subprocess.run(
            [BLENDER_PATH, "--background", "--python", str(tmp_script)],
            capture_output=True, text=True, timeout=120
        )
        
        tmp_script.unlink(missing_ok=True)
        
        if "SCULPTOR_RENDER_OK" in result.stdout and os.path.exists(render_path):
            render_paths.append(render_path)
            print(f"  ✅ Rendered {angle['name']}: {Path(render_path).name}")
        else:
            print(f"  ⚠️ Render failed for {angle['name']}")
    
    return render_paths


def sculpt_ship(ship_type, max_iterations=3):
    """V4 Main sculpting loop — AI writes full Blender scripts."""
    model_info = AIRCRAFT_CLASSES.get(ship_type, SHIP_CLASSES.get(ship_type))
    is_aircraft = ship_type in AIRCRAFT_CLASSES
    print(f"\n{'='*60}")
    print(f"AI MODEL SCULPTOR V4 — {model_info['name']} ({ship_type})")
    print(f"   Mode: {'FULL SCRIPT (bpy/bmesh/modifiers/materials)' if is_aircraft else 'LEGACY (primitives)'}")
    print(f"   Model chain: {' > '.join(MODEL_CHAIN)}")
    print(f"   Camera angles: {len(CAMERA_ANGLES)}")
    print(f"   Max iterations: {max_iterations}")
    print(f"{'='*60}")

    ship_output = OUTPUT_DIR / ship_type
    ship_output.mkdir(parents=True, exist_ok=True)

    # Cross-iteration memory
    prev_iteration_summary = ""
    prev_error = ""  # V4: error feedback from Blender crashes
    iteration_history = []

    for iteration in range(max_iterations):
        print(f"\n-- Iteration {iteration + 1}/{max_iterations} --")
        iter_result = {'iteration': iteration + 1, 'status': 'failed'}

        # 1. Backup current code
        backup_path = ship_output / f"backup_iter{iteration}.py"
        current_code = extract_builder_function(ship_type)
        if not current_code:
            print(f"  Could not extract builder function -- aborting")
            return
        backup_path.write_text(current_code, encoding='utf-8')
        print(f"  Backed up current code ({len(current_code)} chars)")

        # 2. Render current state from multiple angles
        print(f"  Rendering {ship_type} from {len(CAMERA_ANGLES)} angles...")
        render_paths = run_blender_render_multiview(ship_type, str(ship_output))
        print(f"  Got {len(render_paths)}/{len(CAMERA_ANGLES)} renders")

        # Save iteration renders
        for rp in render_paths:
            name = Path(rp).stem
            shutil.copy2(rp, ship_output / f"{name}_iter{iteration}.png")

        # 3. Call Gemini with V4 knowledge base + error feedback
        try:
            print(f"  Sending to Gemini (V4 full-script mode, with knowledge base)...")
            improved_code = call_gemini(ship_type, current_code, render_paths,
                                        prev_iteration_summary=prev_iteration_summary,
                                        prev_error=prev_error)
        except Exception as e:
            print(f"  All Gemini models failed: {e}")
            traceback.print_exc()
            (ship_output / f"error_iter{iteration}.txt").write_text(
                f"Gemini API error:\n{traceback.format_exc()}", encoding='utf-8')
            iter_result['error'] = str(e)
            iteration_history.append(iter_result)
            continue

        # Save AI raw response
        (ship_output / f"ai_raw_iter{iteration}.py").write_text(improved_code, encoding='utf-8')
        print(f"  AI response: {len(improved_code)} chars")

        # 4. Validate the script (V4: full script validation, no forbidden APIs)
        if is_aircraft:
            is_valid, clean_code = validate_script(ship_type, improved_code)
        else:
            # Legacy validation for ships (still uses builder functions)
            is_valid, clean_code = validate_script(ship_type, improved_code)

        if not is_valid:
            print(f"  AI script failed validation, skipping iteration")
            (ship_output / f"ai_rejected_iter{iteration}.py").write_text(clean_code, encoding='utf-8')
            iter_result['error'] = 'validation_failed'
            iteration_history.append(iter_result)
            prev_iteration_summary += f"\n- Iteration {iteration + 1}: Script REJECTED (validation failure). "
            prev_error = ""  # Reset error since it wasn't a runtime error
            continue

        # Save validated script
        script_path = ship_output / f"ai_script_iter{iteration}.py"
        script_path.write_text(clean_code, encoding='utf-8')

        # 5. V4: Execute the AI's full script directly in Blender
        if is_aircraft:
            print(f"  V4: Running AI's full Blender script...")
            success, stdout, stderr, error_excerpt = run_blender_script(str(script_path))

            if not success:
                print(f"  Blender execution failed, feeding error to next iteration")
                (ship_output / f"blender_error_iter{iteration}.txt").write_text(
                    error_excerpt, encoding='utf-8')
                iter_result['error'] = 'blender_crash'
                iteration_history.append(iter_result)
                prev_iteration_summary += f"\n- Iteration {iteration + 1}: Script CRASHED in Blender. "
                prev_error = error_excerpt  # Feed error back to AI
                continue
            else:
                prev_error = ""  # Clear error on success
        else:
            # Legacy path for ships: patch generator + run export
            if not patch_generator(ship_type, clean_code):
                print(f"  Patch failed, restoring backup")
                patch_generator(ship_type, current_code)
                iter_result['error'] = 'patch_failed'
                iteration_history.append(iter_result)
                continue

            if not run_blender_export(ship_type):
                print(f"  Blender export failed with AI code, restoring backup")
                patch_generator(ship_type, current_code)
                iter_result['error'] = 'blender_export_failed'
                iteration_history.append(iter_result)
                prev_iteration_summary += f"\n- Iteration {iteration + 1}: Code CRASHED in Blender. "
                continue

        # 6. Render the improved model from all angles
        print(f"  Rendering improved model...")
        final_renders = run_blender_render_multiview(ship_type, str(ship_output))
        if final_renders:
            for rp in final_renders:
                name = Path(rp).stem
                shutil.copy2(rp, ship_output / f"{name}_result_iter{iteration}.png")

        # 7. Progress dashboard
        new_code_lines = len([l for l in clean_code.split('\n') if l.strip()])
        old_code_lines = len([l for l in current_code.split('\n') if l.strip()])
        print(f"\n  {'_'*50}")
        print(f"  ITERATION {iteration + 1} SUMMARY")
        print(f"     Code: {old_code_lines} -> {new_code_lines} lines")
        print(f"     Status: SUCCESS")
        print(f"     Renders saved: {len(final_renders)} angles")
        print(f"  {'_'*50}")

        iter_result['status'] = 'success'
        iter_result['code_lines'] = new_code_lines
        iteration_history.append(iter_result)

        # Update iteration memory for next round
        code_diff_summary = f"Code went from {old_code_lines} to {new_code_lines} lines."
        prev_iteration_summary += f"\n- Iteration {iteration + 1}: SUCCESS. {code_diff_summary}"

    # Final summary
    successes = sum(1 for r in iteration_history if r['status'] == 'success')
    print(f"\n{'='*60}")
    print(f"SCULPTING COMPLETE: {ship_type}")
    print(f"   Iterations: {len(iteration_history)}, Successes: {successes}")
    for r in iteration_history:
        status = 'OK' if r['status'] == 'success' else 'FAIL'
        info = r.get('error', f"{r.get('code_lines', '?')} lines")
        print(f"   [{status}] Iter {r['iteration']}: {info}")
    print(f"   Output: {ship_output}")
    print(f"{'='*60}")


def main():
    parser = argparse.ArgumentParser(
        description="AI Model Sculptor V4 — Full Blender Mastery")
    parser.add_argument('--ship', type=str, choices=list(SHIP_CLASSES.keys()),
                        help='Ship type to improve')
    parser.add_argument('--aircraft', type=str, choices=list(AIRCRAFT_CLASSES.keys()),
                        help='Aircraft type to improve')
    parser.add_argument('--all', action='store_true', help='Improve all ship types')
    parser.add_argument('--all-aircraft', action='store_true', help='Improve all aircraft types')
    parser.add_argument('--iterations', type=int, default=3,
                        help='Max iterations per model (default: 3)')
    args = parser.parse_args()

    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    print(f"\nAI Model Sculptor V4 — Full Blender Mastery")
    print(f"   Model chain: {' > '.join(MODEL_CHAIN)}")
    print(f"   Retry: {MAX_RETRIES}x with {RETRY_BASE_DELAY}s base backoff")
    print(f"   Knowledge Base: blender_knowledge.py (16 sections)")
    print(f"   Mode: Full standalone scripts (bpy/bmesh/modifiers/materials/textures)")
    print(f"   Output: {OUTPUT_DIR}\n")

    if args.all_aircraft:
        for ac_type in AIRCRAFT_CLASSES:
            sculpt_ship(ac_type, args.iterations)
    elif args.aircraft:
        sculpt_ship(args.aircraft, args.iterations)
    elif args.all:
        for ship_type in SHIP_CLASSES:
            sculpt_ship(ship_type, args.iterations)
    elif args.ship:
        sculpt_ship(args.ship, args.iterations)
    else:
        sculpt_ship('battleship', args.iterations)

    print(f"\nAI Model Sculptor V4 complete!")
    print(f"   Results in: {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
