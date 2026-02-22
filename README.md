# NewAIGameEngine C# 🚀🤖

A custom-built C# game engine designed for Reinforcement Learning AI research and real-time tactical simulations. Built on **Arch ECS**, **BepuPhysics v2**, and **Silk.NET (OpenGL)**.

## Quick Start

```bash
# Dungeon Crawler (standard arcade RL training)
dotnet run --project src/Game/Game.csproj

# Naval Battle (WW1 fleet simulation)
dotnet run --project src/Games/MaritimeGame/MaritimeGame.csproj

# Tech Demos (physics showcase)
dotnet run --project src/Demos/Demos.csproj

# Run tests
dotnet test src/Tests/Tests.csproj
```

## Architecture

```
src/
├── Engine/              # Core framework (ECS, rendering, physics, AI, networking)
│   ├── ECS/Systems/     # 21 core systems (GameLogic, Combat, Camera, Physics, etc.)
│   ├── Rendering/       # OpenGL renderer, HDR bloom, shadows, GPU instancing, GLB loader
│   ├── Physics/         # BepuPhysics v2: destruction, ragdolls, vehicles
│   ├── AI/              # Behavior Trees, GOAP
│   ├── Networking/      # Rollback netcode, TCP training protocol
│   ├── DevTools/        # In-game inspector, AI visualization
│   └── GameEngine.cs    # Main engine orchestrator
│
├── Shared/              # Cross-project components (42 ECS components + data)
│   └── Components/      # Transform, Health, AIBehavior, ShipComponent, etc.
│
├── Game/                # Dungeon Crawler scenario
│   ├── Program.cs       # Entry point, RPG system registration
│   └── Services/        # DungeonMapCreator
│
├── Games/
│   └── MaritimeGame/    # WW1 Naval Battle scenario
│       ├── Program.cs   # Fleet spawning, maritime system registration
│       ├── Systems/     # 10 naval systems (FleetCommand, NavalCombat, Aircraft, etc.)
│       └── Assets/      # 29 procedural GLB ship models
│
├── Brain/               # RL training (Python DQN + C# client)
│   ├── brain.py         # Standard DQN brain
│   ├── naval_brain.py   # Maritime-specific RL brain
│   └── train_dqn.py     # Training script
│
├── Server/              # Standalone TCP training server
├── Demos/               # Engine feature showcase
└── Tests/               # Unit tests (AI, Combat, Pathfinding, Progression)

tools/
├── blender/
│   ├── ship_generator.py  # Procedural warship modeling (Blender 5.0)
│   └── viewer.html        # 3D model preview
└── brain_client.py        # External brain connection utility
```

## Engine Features

| Feature | Technology | Status |
|---|---|---|
| **ECS** | Arch ECS | ✅ Production |
| **Physics** | BepuPhysics v2 | ✅ Production |
| **Rendering** | OpenGL via Silk.NET | ✅ Production |
| **Shadows** | PCF Shadow Mapping | ✅ Done |
| **Post-Processing** | HDR Bloom + Tonemapping | ✅ Done |
| **GPU Instancing** | Batched draw calls (1000+ entities) | ✅ Done |
| **3D Models** | SharpGLTF GLB/glTF loader | ✅ Done |
| **AI** | Behavior Trees + GOAP | ✅ Done |
| **Networking** | Rollback Netcode + TCP Training | ✅ Done |
| **Physics FX** | Destruction + Ragdolls + Vehicles | ✅ Done |
| **Dev Tools** | Profiler, Inspector, AI Visualization | ✅ Done |
| **Object Pooling** | Thread-safe ConcurrentBag pools | ✅ Done |
| **Parallel ECS** | Multi-threaded JobSystem | ✅ Done |

## Game Scenarios

### ⚔️ Dungeon Crawler
- Procedurally generated maze arenas
- 5-role dynamic AI (Hunter, Scavenger, Defender, Scout, Berserker)
- RPG progression (XP, leveling, weapon tiers 1-5)
- Boss wave encounters
- DQN brain training with 12-action / 22-observation space

### 🚢 Maritime Battle
- Two opposing fleets (Dreadnought, Battleship, Cruiser, Destroyer)
- Historical Line-of-Battle formations
- High-arc ballistic artillery with broadside firing
- Procedural 3D warship models via Blender pipeline
- Scout aircraft (Catalina) with carrier operations
- RL brain integration for fleet control

## Controls

### Dungeon Crawler
| Key | Action |
|---|---|
| WASD | Move |
| Space | Shoot |
| M | Toggle full-screen map |

### Maritime Battle
| Key | Action |
|---|---|
| WASD | Pan camera |
| Scroll | Zoom in/out |
| Right-Click | Orbit camera |
| M | Tactical map (satellite view) |
| 1/2 | Switch fleet focus |
| F | Cycle aircraft |

## Prerequisites

- **.NET 10 SDK**
- **Blender 5.0+** (optional, for model generation)
- **Python 3.10+** (optional, for RL training)

## License

Private research project.
