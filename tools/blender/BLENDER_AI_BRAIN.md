# Blender 3D AI Brain — Master Reference

## Architecture Overview

The AI Brain Sculptor V4 is a fully autonomous 3D modeling pipeline that uses **Gemini AI** + **Blender's full Python API** to iteratively create and improve WW2 aircraft and ship models.

```mermaid
flowchart TD
    A[Reference Image + Current Renders] --> B[Gemini AI + Knowledge Base]
    B --> C[Full Blender Python Script]
    C --> D{Execute in Blender}
    D -->|Success| E[New GLB + Multi-Angle Renders]
    D -->|Crash| F[Capture Traceback]
    F --> G[Feed Error to Next Iteration]
    G --> B
    E --> H{Quality Check}
    H -->|Pass| I[Accept Model]
    H -->|Needs Work| G
```

## Core Files

| File | Purpose |
|---|---|
| `ai_sculptor.py` | Orchestrator — runs the iteration loop, calls Gemini, executes scripts |
| `blender_knowledge.py` | Blender API Knowledge Base — 16 sections injected into prompts |
| `aircraft_generator.py` | Current aircraft builder functions (improved each iteration) |
| `ship_generator.py` | Current ship builder functions + shared primitives |

## Blender Knowledge Base (16 Sections)

The knowledge base (`blender_knowledge.py`) teaches the AI **everything** about Blender:

| # | Section | What It Covers |
|---|---|---|
| 1 | Scene Setup | Clearing scene, importing modules |
| 2 | Mesh Creation | `from_pydata()`, vertex/face lists |
| 3 | bmesh Operations | Extrude, scale, translate — the **most powerful** tool |
| 4 | Lathe/Revolution | Body-of-revolution for fuselages |
| 5 | Airfoil Wings | NACA-style cross-section wings |
| 6 | Materials | Multi-material with per-face assignment, PBR |
| 7 | Modifiers | Subdivision Surface, Mirror, Bevel, Smooth |
| 8 | Object Operations | Join, transform apply, smooth shading |
| 9 | UV Mapping | Smart UV Project |
| 10 | **Procedural Textures** | Noise, Voronoi, Wave — node-based materials |
| 11 | **Armatures & Rigging** | Bones, IK, propeller/control surface rigging |
| 12 | **Shape Keys** | Damage states, flap deflection |
| 13 | **Animation** | Keyframe propeller spin, landing gear retract |
| 14 | **Constraints & Drivers** | Track-To, rotation limits, property drivers |
| 15 | **Particles** | Exhaust, smoke, debris |
| 16 | GLB Export | Correct export with materials and modifiers |

## V4 Pipeline Flow

### 1. Render Current Model
```
blender --background --python render_script.py
→ 4 PNG renders (bow quarter, broadside, stern quarter, top-down)
```

### 2. Call Gemini with Knowledge Base
- Sends reference photo + 4 renders + current code + full Blender KB
- Gemini returns a **complete standalone Blender Python script**
- 32K output tokens, model fallback chain (gemini-2.5-flash → gemini-2.0-flash)
- Exponential backoff retry (5s, 15s, 45s)

### 3. Validate Script
- Syntax check via `compile()`
- Must contain `import bpy`, `export_scene.gltf`, `SCULPTOR_EXPORT_OK`
- Blocks dangerous APIs (`shutil.rmtree`, `subprocess`, etc.)
- Minimum 15 non-comment lines

### 4. Execute in Blender (Sandbox)
```
blender --background --python ai_script.py
```
- If succeeds: accept the new GLB
- If crashes: capture the full traceback → feed it to Gemini in the next iteration
- Timeout: 300 seconds

### 5. Error Feedback Loop
When Blender crashes, the **exact error traceback** is sent back to Gemini:
```
## PREVIOUS SCRIPT CRASHED -- FIX THIS:
  Traceback (most recent call last):
    File "ai_script.py", line 47
  AttributeError: 'NoneType' object has no attribute 'data'
```
The AI learns from its own mistakes within the session.

### 6. Iteration Memory
Each iteration's result is summarized and passed to the next:
```
- Iteration 1: Script CRASHED in Blender (AttributeError line 47)
- Iteration 2: SUCCESS. Code went from 120 to 185 lines.
- Iteration 3: SUCCESS. Code went from 185 to 230 lines.
```

## Aircraft Specifications

| Aircraft | Type | Length | Wingspan | Max Radius | Key Feature |
|---|---|---|---|---|---|
| **F4U Corsair** | Fighter | 10.26m | 12.50m | 0.72m | Inverted gull wing |
| **SBD Dauntless** | Dive Bomber | 10.09m | 12.65m | 0.62m | Huge straight wings |
| **TBF Avenger** | Torpedo Bomber | 12.48m | 16.51m | 1.05m | Fat belly + dorsal turret |

## Material Palette

| Component | Color (RGB) | Metallic | Roughness |
|---|---|---|---|
| Fuselage | (0.30, 0.33, 0.38) | 0.4 | 0.55 |
| Cowling | (0.12, 0.12, 0.15) | 0.7 | 0.35 |
| Canopy | (0.50, 0.70, 0.85) | 0.1 | 0.15 |
| Propeller | (0.08, 0.06, 0.04) | 0.2 | 0.70 |
| Gear | (0.05, 0.05, 0.05) | 0.3 | 0.80 |
| Ordnance | (0.22, 0.25, 0.18) | 0.2 | 0.70 |

## Usage

```bash
# Single aircraft, 3 iterations
python tools/blender/ai_sculptor.py --aircraft fighter --iterations 3

# All 3 aircraft types
python tools/blender/ai_sculptor.py --all-aircraft --iterations 3

# Ship (legacy mode)
python tools/blender/ai_sculptor.py --ship battleship --iterations 3
```

## V2 → V3 → V4 Evolution

| Version | Approach | Limitation |
|---|---|---|
| **V2** | Fixed primitives only, no retry | 503 errors crash, generic shapes |
| **V3** | Primitives + retry + iteration memory | Still constrained to 6 toy functions |
| **V4** | **Full bpy/bmesh/modifiers/materials/textures** | The AI is now a Blender master |
