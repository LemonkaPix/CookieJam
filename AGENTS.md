# Project AI Agent Guide (`CookieJam` — 2.5D HD-2D Voxel Game)

This Unity 6 (`6000.7.0f1`, URP `17.7.0` Forward+) project uses a custom **2.5D HD-2D Voxel** architecture inspired by *The Ballad of Bellum* and *Octopath Traveler* (3D pixel-art voxel terrain + 2D 8-directional billboarded sprites casting & receiving full 3D shadows, interactive wind/player-bent foliage, flickering 3D point lights, and tilt-shift Bokeh Depth-of-Field diorama post-processing).

## Mandatory Reading Before Modifying Code or Scenes

1. **Technical Architecture & Unity 6 / MCP Rules (for AI Agents):**
   - [`Assets/Packages/2.5D_Template/ARCHITECTURE.md`](Assets/Packages/2.5D_Template/ARCHITECTURE.md)
2. **Developer Guide & Workflows (Polish):**
   - [`Assets/Packages/2.5D_Template/DOCUMENTATION.md`](Assets/Packages/2.5D_Template/DOCUMENTATION.md)

## Quick Pointers

- **Package Root:** `Assets/Packages/2.5D_Template/`
- **Assemblies:** `Template25D.Runtime` (`Runtime/Template25D.Runtime.asmdef`, namespace `Template25D`) and `Template25D.Editor` (`Editor/Template25D.Editor.asmdef`).
- **Showcase Scene:** `Assets/Packages/2.5D_Template/Scenes/HD2D_VoxelShowcase.unity`
- **World Scale Invariant:** `16 PPU` (`16 pixels = 1.0 meter = 1 full Voxel`), `FilterMode.Point`, Uncompressed textures, Bottom-Center sprite pivot `(0.5, 0.0)`.
- **One-Click Rebuild Menu:** `Tools/2.5D Template/Build Complete Package & Showcase Scene` (`Template25DSetupBuilder.BuildEverything`).
