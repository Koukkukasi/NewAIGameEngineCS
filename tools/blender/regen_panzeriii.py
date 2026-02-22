"""
Regenerate and re-render ONLY the Panzer III model.
"""
import bpy
import sys
import os

# First regenerate the model
sys.path.insert(0, r"c:\Users\ilmiv\NewAIGameEngineC#\tools\blender")
from tank_generator import create_tank_parts

out_dir = r"c:\Users\ilmiv\NewAIGameEngineC#\src\Games\TankGame\Assets\Models"
os.makedirs(out_dir, exist_ok=True)
create_tank_parts('panzeriii', out_dir)

# Now render it
from render_tanks_review import render_tank_composite
render_out = r"C:\Users\ilmiv\.gemini\antigravity\brain\0c7f6c81-0db2-40dd-be78-3e5e7fcb3ebe\tank_renders"
os.makedirs(render_out, exist_ok=True)
render_tank_composite('panzeriii', 'Panzer III', os.path.join(render_out, 'tank_panzeriii.png'))
print("PANZER III REGENERATED AND RE-RENDERED")
