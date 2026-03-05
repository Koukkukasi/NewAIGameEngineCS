"""
═══════════════════════════════════════════════════════════════
  TankGame Asset Pipeline — Build All Models
  Generates all tank game assets (tanks, scouts, AT guns, environment)
  
  Usage:
    blender --background --python build_all_tankgame.py
    blender --background --python build_all_tankgame.py -- --tanks-only
    blender --background --python build_all_tankgame.py -- --env-only
═══════════════════════════════════════════════════════════════
"""
import sys
import os
import time

# Add tools/blender to path
script_dir = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, script_dir)

# ═══ CONFIGURATION ═══
OUTPUT_DIR = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\TankGame\Assets\Models"
VERSION = 6  # Bump for new model versions


def build_tanks():
    """Generate all 10 WW2 tank models (hull, turret, tracks as separate parts)"""
    from tank_generator import TANK_SPECS, create_tank_parts

    print("\n" + "═" * 60)
    print("  🎖️  BUILDING TANK MODELS")
    print("═" * 60)

    results = []
    for tank_id in TANK_SPECS:
        start = time.time()
        print(f"\n  → Generating {tank_id}...")
        try:
            create_tank_parts(tank_id, OUTPUT_DIR)
            elapsed = time.time() - start
            results.append((tank_id, True, f"{elapsed:.1f}s"))
            print(f"  ✅ {tank_id} ({elapsed:.1f}s)")
        except Exception as ex:
            results.append((tank_id, False, str(ex)))
            print(f"  ❌ {tank_id} FAILED: {ex}")

    return results


def build_scouts():
    """Generate scout vehicles (Kubelwagen, Willys Jeep)"""
    from scout_generator import SCOUT_SPECS, create_scout_parts

    print("\n" + "═" * 60)
    print("  🔭 BUILDING SCOUT VEHICLES")
    print("═" * 60)

    results = []
    for scout_id in SCOUT_SPECS:
        start = time.time()
        print(f"\n  → Generating {scout_id}...")
        try:
            create_scout_parts(scout_id, OUTPUT_DIR)
            elapsed = time.time() - start
            results.append((scout_id, True, f"{elapsed:.1f}s"))
            print(f"  ✅ {scout_id} ({elapsed:.1f}s)")
        except Exception as ex:
            results.append((scout_id, False, str(ex)))
            print(f"  ❌ {scout_id} FAILED: {ex}")

    return results


def build_at_guns():
    """Generate AT gun emplacements (88mm FlaK, 17-pdr)"""
    from at_gun_generator import generate_88mm, generate_17pdr, export_part, clear_scene

    print("\n" + "═" * 60)
    print("  💥 BUILDING AT GUNS")
    print("═" * 60)

    results = []

    # 88mm
    try:
        start = time.time()
        clear_scene()
        obj88 = generate_88mm()
        export_part(obj88, os.path.join(OUTPUT_DIR, "env_at_gun_88.glb"))
        elapsed = time.time() - start
        results.append(('88mm_flak', True, f"{elapsed:.1f}s"))
        print(f"  ✅ 88mm FlaK ({elapsed:.1f}s)")
    except Exception as ex:
        results.append(('88mm_flak', False, str(ex)))
        print(f"  ❌ 88mm FAILED: {ex}")

    # 17-pdr
    try:
        start = time.time()
        clear_scene()
        obj17 = generate_17pdr()
        export_part(obj17, os.path.join(OUTPUT_DIR, "env_at_gun_17pdr.glb"))
        elapsed = time.time() - start
        results.append(('17pdr', True, f"{elapsed:.1f}s"))
        print(f"  ✅ 17-pdr ({elapsed:.1f}s)")
    except Exception as ex:
        results.append(('17pdr', False, str(ex)))
        print(f"  ❌ 17-pdr FAILED: {ex}")

    return results


def build_environment():
    """Generate environment assets (buildings, trees, fortifications)"""
    print("\n" + "═" * 60)
    print("  🌲 BUILDING ENVIRONMENT ASSETS")
    print("═" * 60)

    results = []
    try:
        # Try v2 first, fall back to v1
        start = time.time()
        try:
            import env_generator_v2
            env_generator_v2  # trigger import
            results.append(('environment_v2', True, f"{time.time()-start:.1f}s"))
            print(f"  ✅ Environment v2 ({time.time()-start:.1f}s)")
        except ImportError:
            import env_generator
            env_generator
            results.append(('environment_v1', True, f"{time.time()-start:.1f}s"))
            print(f"  ✅ Environment v1 ({time.time()-start:.1f}s)")
    except Exception as ex:
        results.append(('environment', False, str(ex)))
        print(f"  ❌ Environment FAILED: {ex}")

    return results


def print_summary(all_results, total_elapsed):
    """Print build summary table"""
    print("\n" + "═" * 60)
    print("  📊 TANK GAME BUILD SUMMARY")
    print("═" * 60)

    total = len(all_results)
    passed = sum(1 for _, ok, _ in all_results if ok)
    failed = total - passed

    for name, ok, info in all_results:
        status = "✅" if ok else "❌"
        print(f"  {status} {name:<20} {info}")

    print(f"\n  Total: {total} | Passed: {passed} | Failed: {failed}")

    if failed > 0:
        print("\n  ⚠️  Some models failed! Check errors above.")
    else:
        print(f"\n  🎉 All {total} assets generated successfully!")

    print(f"  📁 Output: {OUTPUT_DIR}")
    print(f"  🏷️  Version: v{VERSION}")
    print(f"  ⏱️  Total time: {total_elapsed:.1f}s")
    print("═" * 60)


# ═══ MAIN ═══

def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)

    # Parse args after '--' separator (Blender convention)
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []

    tanks = env = scouts = guns = True

    if '--tanks-only' in argv:
        env = scouts = guns = False
    elif '--env-only' in argv:
        tanks = scouts = guns = False
    elif '--scouts-only' in argv:
        tanks = env = guns = False

    print("\n" + "═" * 60)
    print(f"  🏗️  TANK GAME ASSET PIPELINE v{VERSION}")
    print(f"  Output: {OUTPUT_DIR}")
    print("═" * 60)

    total_start = time.time()
    all_results = []

    if tanks:
        all_results.extend(build_tanks())
    if scouts:
        all_results.extend(build_scouts())
    if guns:
        all_results.extend(build_at_guns())
    if env:
        all_results.extend(build_environment())

    print_summary(all_results, time.time() - total_start)


if __name__ == '__main__':
    main()
