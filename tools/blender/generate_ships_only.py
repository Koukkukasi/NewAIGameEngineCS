"""
Ships-Only Generator — runs just the 6 ship types from ship_generator.py
Skips aircraft and atoll to reduce generation time
"""
import sys
import os

# Add the tools/blender directory to path so we can import
script_dir = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, script_dir)

from ship_generator import create_ship

output_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\MaritimeGame\Assets\Models"
os.makedirs(output_dir, exist_ok=True)

ship_types = ['battleship', 'cruiser', 'destroyer', 'torpedo_boat', 'submarine', 'carrier']

for ship_type in ship_types:
    print(f"\n{'='*60}")
    print(f"  Generating {ship_type}...")
    print(f"{'='*60}")
    create_ship(ship_type, output_dir)

print("\n✅ All 6 ship models generated!")
