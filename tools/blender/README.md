# Blender Asset Pipeline

## Setup
1. Open your Blender project.
2. Go to the **Scripting** tab.
3. Open `auto_export.py` located in this folder.
4. Ensure your `.blend` file is saved in this folder (or adjust the path logic).

## Workflow
- Create your models in Blender.
- Save the file.
- Run the `auto_export.py` script.
- The script will export a `.glb` file to `src/Game/assets/models/[filename].glb`.
- The Game Engine will automatically copy this asset to the output directory on build.

## Conventions
- **Y-Up**: The script forces Y-Up orientation.
- **One File per Scene**: The script exports the entire scene as one `.glb`.
