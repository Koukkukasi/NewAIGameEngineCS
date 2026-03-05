#!/usr/bin/env python3
"""
ONNX Exporter — Converts trained PyTorch naval brain to ONNX format (Step 6).

Exports the DQN network from naval_dqn_brain.py to an ONNX model
that can be loaded by the C# engine's MLInference system.

Usage:
  python export_onnx.py                          # Export latest brain_red.pth
  python export_onnx.py --model brain_blue.pth   # Export specific model
  python export_onnx.py --output naval_brain.onnx # Custom output path
"""

import os
import sys
import argparse

# ─── Import DQN architecture from naval_dqn_brain ───
try:
    import torch
    import torch.onnx
    import numpy as np
except ImportError:
    print("[ONNX Export] ❌ PyTorch is required. Install: pip install torch")
    sys.exit(1)

# Import the DQN class from our brain module
sys.path.insert(0, os.path.dirname(__file__))
from naval_dqn_brain import DQN, STATE_DIM, NUM_ACTIONS


def export_to_onnx(model_path, output_path, validate=True):
    """
    Export a trained PyTorch DQN model to ONNX format.
    
    Args:
        model_path: Path to .pth weights file
        output_path: Path for output .onnx file
        validate: If True, run validation inference on exported model
    """
    print(f"[ONNX Export] Loading model from: {model_path}")

    # Load the trained model
    model = DQN(input_dim=STATE_DIM, output_dim=NUM_ACTIONS)
    
    if os.path.exists(model_path):
        state_dict = torch.load(model_path, map_location="cpu")
        model.load_state_dict(state_dict)
        print(f"[ONNX Export] ✅ Loaded weights ({sum(p.numel() for p in model.parameters())} parameters)")
    else:
        print(f"[ONNX Export] ⚠ Model file not found — exporting untrained architecture")
    
    model.eval()

    # Create dummy input matching state vector dimensions
    dummy_input = torch.randn(1, STATE_DIM)
    
    # Export to ONNX
    os.makedirs(os.path.dirname(output_path) or ".", exist_ok=True)
    
    torch.onnx.export(
        model,
        dummy_input,
        output_path,
        export_params=True,
        opset_version=11,
        do_constant_folding=True,
        input_names=["state"],
        output_names=["q_values"],
        dynamic_axes={
            "state": {0: "batch_size"},
            "q_values": {0: "batch_size"},
        }
    )
    
    file_size = os.path.getsize(output_path)
    print(f"[ONNX Export] ✅ Exported to: {output_path} ({file_size / 1024:.1f} KB)")
    print(f"[ONNX Export]    Input:  'state'    shape=(batch, {STATE_DIM})")
    print(f"[ONNX Export]    Output: 'q_values' shape=(batch, {NUM_ACTIONS})")

    # Validate the exported model
    if validate:
        validate_onnx(output_path, dummy_input, model)

    return output_path


def validate_onnx(onnx_path, dummy_input, pytorch_model):
    """Validate ONNX model by comparing outputs with PyTorch model."""
    try:
        import onnxruntime as ort
    except ImportError:
        print("[ONNX Export] ⚠ onnxruntime not installed — skipping validation")
        print("[ONNX Export]    Install: pip install onnxruntime")
        return

    print("[ONNX Export] 🔍 Validating ONNX output...")

    # PyTorch inference
    with torch.no_grad():
        torch_out = pytorch_model(dummy_input).numpy()

    # ONNX inference
    session = ort.InferenceSession(onnx_path)
    onnx_out = session.run(None, {"state": dummy_input.numpy()})[0]

    # Compare
    max_diff = np.max(np.abs(torch_out - onnx_out))
    print(f"[ONNX Export]    Max difference: {max_diff:.8f}")
    
    if max_diff < 1e-5:
        print("[ONNX Export] ✅ Validation PASSED — outputs match!")
    else:
        print("[ONNX Export] ⚠ Validation WARNING — outputs differ (may be floating point)")

    # Print sample Q-values
    action_names = [
        "FullAhead+Hold", "HalfAhead+Hold", "Stop+Hold", "Reverse+Hold",
        "HardPort+Hold", "Port+Hold", "Neutral+Hold", "Starboard+Hold", "HardStbd+Hold",
        "FullAhead+Fire", "HalfAhead+Fire", "Stop+Fire", "Reverse+Fire",
        "HardPort+Fire", "Port+Fire", "Neutral+Fire", "Starboard+Fire", "HardStbd+Fire",
    ]
    print("[ONNX Export]    Sample Q-values:")
    best_idx = int(np.argmax(onnx_out[0]))
    for i, (name, q) in enumerate(zip(action_names, onnx_out[0])):
        marker = " ◀ BEST" if i == best_idx else ""
        print(f"      [{i:>2}] {name:<20} Q={q:+.4f}{marker}")


def main():
    parser = argparse.ArgumentParser(description="Export Naval DQN to ONNX")
    parser.add_argument("--model", default="brain_red.pth", help="Input .pth model file")
    parser.add_argument("--output", default=None, help="Output .onnx file path")
    parser.add_argument("--no-validate", action="store_true", help="Skip ONNX validation")
    args = parser.parse_args()

    # Default output path: Assets/models/naval_brain.onnx (engine expects this)
    if args.output is None:
        project_root = os.path.dirname(os.path.dirname(os.path.dirname(__file__)))
        args.output = os.path.join(project_root, "Assets", "models", "naval_brain.onnx")

    print("╔═══════════════════════════════════════════════╗")
    print("║       ONNX EXPORT — Naval Brain Model         ║")
    print(f"║   Input:  {os.path.basename(args.model):<36} ║")
    print(f"║   Output: {os.path.basename(args.output):<36} ║")
    print("╚═══════════════════════════════════════════════╝")

    export_to_onnx(args.model, args.output, validate=not args.no_validate)


if __name__ == "__main__":
    main()
