import bpy
import os

def export_game_assets():
    # Define export path (relative to the blend file or hardcoded for now)
    # Ideally, this should be set to the project's 'src/Game/assets/models' folder
    
    # Get the directory of the current blend file
    blend_file_path = bpy.data.filepath
    if not blend_file_path:
        print("Error: Save the .blend file first!")
        return

    blend_dir = os.path.dirname(blend_file_path)
    
    # Target directory: ../../src/Game/assets/models
    # Adjust this based on where 'tools/blender' is relative to 'src/Game/assets'
    target_dir = os.path.abspath(os.path.join(blend_dir, "../../src/Game/assets/models"))
    
    if not os.path.exists(target_dir):
        os.makedirs(target_dir)
        
    print(f"Exporting to: {target_dir}")

    # Deselect all
    bpy.ops.object.select_all(action='DESELECT')

    # Iterate over collections or specific logic
    # specific logic: export scene as a single glTF or individual objects
    
    filename = os.path.splitext(os.path.basename(blend_file_path))[0]
    filepath = os.path.join(target_dir, filename + ".glb")
    
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format='GLB',
        use_selection=False,  # Export everything in the scene
        export_apply=True,    # Apply modifiers
        export_yup=True       # Y-Up for game engine
    )
    
    print(f"Exported {filename}.glb successfully!")

# To run this, open Blender's Text Editor, open this file, and Run Script.
# Or call it from the command line.

if __name__ == "__main__":
    export_game_assets()
