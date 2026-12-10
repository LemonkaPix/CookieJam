# 2.5D HD-2D Voxel Template — Architecture & AI Agent Reference

This document specifies the technical architecture, invariants, rendering pipeline contracts, and Unity 6 (`6000.7.0f1`) / `unity-mcp` workflows for future autonomous AI coding agents working on this project.

---

## 1. Directory & Assembly Topology

All template assets, shaders, scripts, prefabs, and showcase scenes reside self-contained under `Assets/Packages/2.5D_Template/`:

```text
Assets/Packages/2.5D_Template/
├── ARCHITECTURE.md                   # Technical architecture & AI agent contract (this file)
├── DOCUMENTATION.md                  # Human developer guide (Polish)
├── Eris Esra's Character Template 4.2/
│   ├── 16x32/                        # Active 8-dir character sprite sheets (48x48 cells, 16 PPU, Bottom pivot)
│   └── 16x16/                        # Secondary chibi sprite sheets (also pre-sliced 48x48 @ 16 PPU)
├── Shaders/
│   ├── HD2DSpriteLit.shader          # "Template25D/HD2DSpriteLit" — URP 17.7 Forward+ 3D lit alpha-cutout sprite/foliage shader
│   └── HD2DVoxelLit.shader           # "Template25D/HD2DVoxelLit" — URP 17.7 Forward+ voxel shader with vertex corner AO & canopy shadows
├── Runtime/
│   ├── Template25D.Runtime.asmdef    # Root namespace: Template25D (autoReferenced: true)
│   ├── Voxel/
│   │   ├── VoxelBlockType.cs         # VoxelBlockType enum, VoxelFace enum, VoxelBlockInfo height/collider/AO rules
│   │   ├── VoxelAtlasUtility.cs      # 8x2 tile atlas (128x32 px, 16x16 tiles) UV rect mapping + procedural pixel-art atlas builder
│   │   └── VoxelTerrain.cs           # 3D voxel grid, face culling, 4-corner vertex AO, 0.5u slabs, MeshCollider sync, valley generator
│   ├── Rendering/
│   │   ├── Billboard25D.cs           # CameraAlignedPitch / CylindricalYOnly / FixedWorldPitch sprite orientation + TwoSided shadows
│   │   ├── Camera25DController.cs    # Perspective diorama camera (FOV ~28°, pitch ~35°) + live Bokeh DoF focusDistance sync
│   │   ├── ShaderGlobalController.cs # Updates global shader vectors _HD2D_PlayerPos and _HD2D_WindParams in Edit & Play mode
│   │   └── FlickeringLight25D.cs     # Perlin-noise flicker for 3D point lights
│   ├── Character/
│   │   ├── SpriteDirection8.cs       # Facing8 compass math -> 5 sheet rows (0..4) + SpriteRenderer.flipX
│   │   ├── CharacterSpriteAnimator25D.cs # Drives 7-state BlendTree AnimatorController + one-shot action locking
│   │   └── PlayerController25D.cs    # 3D CharacterController + InputSystem movement, stair climbing, cliff jumping, combat/interact
│   └── Environment/
│       ├── IHittable25D.cs           # Interaction/hit contract: OnHit25D(Vector3 hitOrigin, Vector3 hitDirection)
│       ├── InteractiveFoliage25D.cs  # Squash-and-stretch + leaf particle burst on trigger/attack
│       └── TorchBrazier25D.cs        # Flickering torch + 3D world-colliding bouncing spark burst on attack
├── Editor/
│   ├── Template25D.Editor.asmdef     # Editor-only assembly (references Template25D.Runtime, Unity.2D.Sprite.Editor, URP)
│   ├── VoxelTerrainEditor.cs         # Inspector UI + SceneView voxel brush (Shift+LMB place, Ctrl+LMB erase)
│   ├── Template25DPixelArtGenerator.cs # Procedural 16-PPU pixel-art sprite textures with crisp dark outlines
│   └── Template25DSetupBuilder.cs    # Deterministic builder: Tools/2.5D Template/Build Complete Package & Showcase Scene
├── Animations/                       # 35 generated .anim clips + Character25D_Animator.controller
├── Art/                              # VoxelPixelAtlas.png, PineTree_HD2D.png, OakTree_HD2D.png, BerryBush_HD2D.png, GrassTuft_HD2D.png, StoneTorch_HD2D.png, PixelSquare4x4.png
├── Materials/                        # Mat_VoxelTerrain, Mat_CharacterSprite, Mat_TreeSway, Mat_BushFoliage, Mat_GrassFoliage, Mat_TorchProp, Mat_PixelParticle*
├── Prefabs/                          # VoxelTerrain_25D, Player_25D, CameraRig_25D, Prop_PineTree_25D, Prop_OakTree_25D, Prop_BerryBush_25D, Prop_GrassTuft_25D, Prop_StoneTorch_25D
├── Settings/                         # HD2D_DioramaVolumeProfile.asset
└── Scenes/
    └── HD2D_VoxelShowcase.unity      # Playable multi-tier HD-2D voxel showcase scene
```

---

## 2. Core System Invariants (DO NOT VIOLATE)

1. **Unified World Texel Density (`16 PPU`)**:
   - `1.0` Unity world meter = `16` pixel-art texels.
   - `VoxelTerrain.voxelSize` defaults to `1.0f`, matching `16x16` pixel tiles in `VoxelPixelAtlas.png`.
   - Every world `Sprite` MUST be imported with `spritePixelsPerUnit = 16`, `FilterMode.Point`, `TextureImporterCompression.Uncompressed`, `mipmapEnabled = false`, `spriteMeshType = SpriteMeshType.FullRect`.
2. **Ground-Contact Pivot (`(0.5, 0.0)`)**:
   - Every standing 2.5D sprite (characters, trees, bushes, grass, torches) MUST use `SpriteAlignment.Custom` with `pivot = (0.5f, 0.0f)` (bottom-center).
   - Both placement (`VoxelTerrain.GetCellCenterWorld`) and vertex foliage displacement (`HD2DSpriteLit.shader` using `input.positionOS.y`) rely on `positionOS.y == 0` at ground contact. Never rely on `uv.y` for wind height masking because atlas/spritesheet UVs span sub-rectangles.
3. **8-Directional Sprite Row Mapping**:
   - Eris Esra's sheets have `48x48` cells arranged in **5 rows from top to bottom**:
     - `row 0` (top): `Down`
     - `row 1`: `DownRight` (`flipX = true` -> `DownLeft`)
     - `row 2`: `Right` (`flipX = true` -> `Left`)
     - `row 3`: `UpRight` (`flipX = true` -> `UpLeft`)
     - `row 4` (bottom): `Up`
   - Note that Unity texture pixel coordinates have `y = 0` at the **bottom**, so `rowFromTop` maps to `pixelY = textureHeight - (rowFromTop + 1) * 48`.
4. **Voxel Stair & Jump Physics Calibration**:
   - `VoxelBlockType.StoneStairLower` has height `0.5f`; full blocks have height `1.0f`.
   - `Player_25D`'s `CharacterController.stepOffset` is `0.56f` (auto-climbs `0.5f` stairs while blocking `1.0f` full voxel cliffs) and `PlayerController25D.jumpHeight` is `1.35f` (cleanly jumps up `1.0f` voxel cliffs).

---

## 3. URP 17.7 (Unity 6.7) Rendering & Shader Contracts

The project's active URP renderer (`Assets/Settings/PC_Renderer.asset` + `PC_RPAsset.asset`) runs in **Forward+ (`m_RenderingMode: 2`)** with **Screen Space Ambient Occlusion (`SSAO`)** enabled.

When modifying or adding custom shaders, preserve these **URP 17.7** requirements:
- **Forward+ Cluster Loop Keyword**: URP 17.7 uses `#pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP` (not legacy `_FORWARD_PLUS`), and `inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS)` MUST be populated before `LIGHT_LOOP_BEGIN`, along with the `#if USE_CLUSTER_LIGHT_LOOP` directional prefix loop.
- **URP 17.7 Light & Normal Function Signatures**:
  - `GetMainLight(inputData, shadowMask, aoFactor, /*receiveShadows*/ true, /*isTransparent*/ false)`
  - `GetAdditionalLight(lightIndex, inputData, shadowMask, aoFactor, /*receiveShadows*/ true, /*isTransparent*/ false)`
  - `TransformWorldToShadowCoord(positionWS, /*isTransparent*/ false)`
  - In `DepthNormals` passes, pack world normals via `PackNormalWSToTexture(normalize((half3)normalWS))` from `PackNormalsTexture.hlsl` (`PackNormalPerPixel` does not exist in URP 17.7).
- **Mandatory 4 Passes for 2.5D Sprites (`HD2DSpriteLit.shader`)**:
  1. `UniversalForward`: Lit diffuse + wrap + backlight translucency + canopy dapple + fog.
  2. `ShadowCaster`: Samples `[PerRendererData] _MainTex` alpha and `clip()`s so sprites cast pixel-accurate silhouettes from directional and point lights.
  3. `DepthOnly`: Alpha-clipped depth write so Bokeh Depth of Field never blurs rectangular sprite bounds.
  4. `DepthNormals`: Alpha-clipped normal output so SSAO (`Source: DepthNormals`) produces clean contact occlusion without quad halos.
- **Point Light Shadow Atlas Budget**:
  - `PC_RPAsset` uses a `2048x2048` additional-lights shadow atlas. Every shadowed `Point Light` consumes **6 cubemap shadow slices**.
  - Keep simultaneously active **shadow-casting** Point Lights to **3–4** in view (18–24 slices), and set distant/secondary accent Point Lights to `LightShadows.None` (or use `Spot` lights, which use only 1 slice each) to prevent shadow atlas overflow warnings.

---

## 4. Unity 6 (`6000.7.0f1`) & `unity-mcp` Operational Notes for Agents

1. **Reimporting Edited `.cs` or `.shader` Files**:
   - Prefer calling `Unity_ManageAsset` with `Action: "Import"` on modified `.cs` / `.shader` paths instead of calling `AssetDatabase.Refresh()` inside `Unity_RunCommand`. Triggering a C# domain reload mid-`Unity_RunCommand` unloads the dynamic `RunCommand` assembly and returns an `UNEXPECTED_ERROR` even though compilation succeeded.
2. **`EntityId` vs Deprecated `GetInstanceID()`**:
   - In Unity `6000.7.0f1`, `Object.GetInstanceID()` is marked obsolete-as-error (`CS0619`) inside `Unity_RunCommand` (`Use GetEntityId() instead`, returning `UnityEngine.EntityId`).
   - To obtain camera/object IDs for `Unity_Camera_Capture` or `Unity_SceneView_CaptureMultiAngleSceneView`, query `Unity_ManageScene` with `Action: "GetHierarchy"` and pass the returned `instanceID` directly.
3. **Slicing Sprites Programmatically in Unity 6**:
   - `TextureImporter.spritesheet` is removed in Unity 6. Always use `SpriteDataProviderFactories` -> `ISpriteEditorDataProvider.SetSpriteRects(...)` paired with `ISpriteNameFileIdDataProvider.SetNameFileIdPairs(...)` from `UnityEditor.U2D.Sprites` (see `Template25DSetupBuilder.SliceFolderSheets`).
4. **Visual Verification**:
   - After modifying scene layout, lighting, or shaders, capture the diorama camera with `Unity_Camera_Capture` and check `Unity_ReadConsole` (`Error`, `Warning`) to ensure zero regressions.

---

## 5. Common Extension Patterns for Future Features

- **New Biomes / Procedural Generation**: Extend `VoxelTerrain` with new generator methods or `ScriptableObject` biome profiles while preserving `RebuildMesh()` and `GetCellCenterWorld(x, z)`.
- **NPCs & Enemies**: Reuse `Billboard25D` + `SpriteRenderer` (`Mat_CharacterSprite`) + `CharacterSpriteAnimator25D` (any 5-row `48x48` sheet compatible with Eris Esra's template can generate an `AnimatorController` via `Template25DSetupBuilder`) + implement `IHittable25D` for combat.
- **Interactive Destructibles / Triggers**: Implement `IHittable25D` on any prop with a 3D `Collider`; `PlayerController25D` queries `Physics.OverlapSphere` in the 8-way camera-relative `Facing8` direction.
