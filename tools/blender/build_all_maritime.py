"""
═══════════════════════════════════════════════════════════════
  Maritime Asset Pipeline — Build All Models
  Generates all maritime game assets (ships, aircraft, carrier)
  
  Usage:
    blender --background --python build_all_maritime.py
    blender --background --python build_all_maritime.py -- --ships-only
    blender --background --python build_all_maritime.py -- --aircraft-only
═══════════════════════════════════════════════════════════════
"""
import sys
import os
import time
import argparse

# Add tools/blender to path
script_dir = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, script_dir)

import bpy

# ═══ CONFIGURATION ═══
OUTPUT_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
VERSION = 8  # Bump this for new model versions

SHIP_TYPES = ['battleship', 'cruiser', 'destroyer', 'torpedo_boat', 'submarine', 'carrier']
AIRCRAFT_TYPES = ['bomber', 'torpedo_bomber']

# ═══ OPTIONAL EXTRAS ═══
try:
    from maritime_extras import (
        build_all_lod, build_all_damage, build_all_wakes,
        build_all_projectiles, validate_models
    )
    HAS_EXTRAS = True
except ImportError:
    HAS_EXTRAS = False

# ═══ HELPERS ═══

def export_glb(obj, filename):
    """Export a single Blender object as GLB"""
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    out_path = os.path.join(OUTPUT_DIR, filename)
    try:
        bpy.ops.export_scene.gltf(
            filepath=out_path, export_format='GLB',
            use_selection=True, export_apply=True,
            export_normals=True, export_draco_mesh_compression_enable=False,
        )
    except:
        bpy.ops.export_scene.gltf(
            filepath=out_path, export_format='GLB',
            use_selection=True, export_normals=True,
        )
    print(f"  ✅ Exported: {filename}")
    return out_path


def build_ships():
    """Generate all 6 ship type models"""
    from ship_generator import create_ship

    print("\n" + "═" * 60)
    print("  🚢 BUILDING SHIP MODELS")
    print("═" * 60)

    results = []
    for ship_type in SHIP_TYPES:
        start = time.time()
        print(f"\n  → Generating {ship_type}...")
        try:
            create_ship(ship_type, OUTPUT_DIR)
            elapsed = time.time() - start
            results.append((ship_type, True, f"{elapsed:.1f}s"))
            print(f"  ✅ {ship_type} ({elapsed:.1f}s)")
        except Exception as ex:
            results.append((ship_type, False, str(ex)))
            print(f"  ❌ {ship_type} FAILED: {ex}")

    return results


def build_aircraft():
    """Generate aircraft models (bomber, torpedo bomber, corsair)"""
    from ship_generator import clear_scene, create_aircraft, create_torpedo_bomber

    print("\n" + "═" * 60)
    print("  ✈️  BUILDING AIRCRAFT MODELS")
    print("═" * 60)

    results = []

    # Standard bomber
    try:
        start = time.time()
        clear_scene()
        bomber = create_aircraft('bomber')
        filename = f"aircraft_bomber_v{VERSION}.glb"
        export_glb(bomber, filename)
        elapsed = time.time() - start
        results.append(('bomber', True, f"{elapsed:.1f}s"))
    except Exception as ex:
        results.append(('bomber', False, str(ex)))
        print(f"  ❌ bomber FAILED: {ex}")

    # Torpedo bomber
    try:
        start = time.time()
        clear_scene()
        torp_bomber = create_torpedo_bomber()
        filename = f"aircraft_torpedo_bomber_v{VERSION}.glb"
        export_glb(torp_bomber, filename)
        elapsed = time.time() - start
        results.append(('torpedo_bomber', True, f"{elapsed:.1f}s"))
    except Exception as ex:
        results.append(('torpedo_bomber', False, str(ex)))
        print(f"  ❌ torpedo_bomber FAILED: {ex}")

    # Corsair fighter (if available)
    try:
        from export_corsair import build_corsair
        start = time.time()
        clear_scene()
        corsair = build_corsair()
        if corsair:
            filename = f"aircraft_corsair_v{VERSION}.glb"
            export_glb(corsair, filename)
            elapsed = time.time() - start
            results.append(('corsair', True, f"{elapsed:.1f}s"))
    except ImportError:
        print("  ℹ️  Corsair generator not found — skipping")
    except Exception as ex:
        results.append(('corsair', False, str(ex)))

    return results


def build_carrier_assets():
    """Generate carrier-specific assets (flight deck, catapult, etc.)"""
    print("\n" + "═" * 60)
    print("  ⚓ BUILDING CARRIER ASSETS")
    print("═" * 60)

    results = []
    try:
        # Try to import carrier-specific generator
        from export_carrier_only import build_carrier_detail
        start = time.time()
        build_carrier_detail(OUTPUT_DIR, VERSION)
        elapsed = time.time() - start
        results.append(('carrier_detail', True, f"{elapsed:.1f}s"))
    except ImportError:
        print("  ℹ️  Carrier detail generator not found — ship_generator handles carriers")
    except Exception as ex:
        results.append(('carrier_detail', False, str(ex)))
        print(f"  ❌ carrier_detail FAILED: {ex}")

    return results


def print_summary(all_results):
    """Print build summary table"""
    print("\n" + "═" * 60)
    print("  📊 BUILD SUMMARY")
    print("═" * 60)
    
    total = len(all_results)
    passed = sum(1 for _, ok, _ in all_results if ok)
    failed = total - passed

    for name, ok, info in all_results:
        status = "✅" if ok else "❌"
        print(f"  {status} {name:<20} {info}")

    print(f"\n  Total: {total} | Passed: {passed} | Failed: {failed}")
    
    if failed > 0:
        print("\n  ⚠️  Some models failed to generate! Check errors above.")
    else:
        print(f"\n  🎉 All {total} models generated successfully!")
    
    print(f"  📁 Output: {OUTPUT_DIR}")
    print(f"  🏷️  Version: v{VERSION}")
    print("═" * 60)


# ═══ MAIN ═══

def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)

    # Parse args after '--' separator (Blender convention)
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    
    build_ships_flag = True
    build_aircraft_flag = True
    build_extras_flag = HAS_EXTRAS and '--no-extras' not in argv
    validate_flag = HAS_EXTRAS and '--validate' in argv
    
    if '--ships-only' in argv:
        build_aircraft_flag = False
        build_extras_flag = False
    elif '--aircraft-only' in argv:
        build_ships_flag = False
        build_extras_flag = False
    elif '--extras-only' in argv:
        build_ships_flag = False
        build_aircraft_flag = False

    print("\n" + "═" * 60)
    print(f"  🏗️  MARITIME ASSET PIPELINE v{VERSION}")
    print(f"  Output: {OUTPUT_DIR}")
    if HAS_EXTRAS:
        print(f"  📦 Extras: {'ON' if build_extras_flag else 'OFF'}")
    print("═" * 60)

    total_start = time.time()
    all_results = []

    if build_ships_flag:
        all_results.extend(build_ships())

    if build_aircraft_flag:
        all_results.extend(build_aircraft())
        all_results.extend(build_carrier_assets())

    if build_extras_flag:
        all_results.extend(build_all_lod())
        all_results.extend(build_all_damage())
        all_results.extend(build_all_wakes())
        all_results.extend(build_all_projectiles())

    if validate_flag:
        validate_models()

    total_elapsed = time.time() - total_start

    print_summary(all_results)
    print(f"\n  ⏱️  Total time: {total_elapsed:.1f}s")


if __name__ == '__main__':
    main()
