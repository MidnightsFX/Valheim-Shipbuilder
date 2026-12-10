# Deep North Stern Carving

A grand carved wooden ship's stern post shaped as a dragon tail rising from a flat square foot and coiling backward into a large double spiral, with a crest of fins along its back and two red-gold metal bands just above the foot, in honey-brown wood worn pale at the edges.. valheim style, static prop, 3.8 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `DeepNorthSternCarving.fbx` | `DeepNorthSternCarving.glb` |

- **LODs**: `_LOD0` 2972 triangles, `_LOD1` 1478 triangles, `_LOD2` 730 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_DeepNorthSternCarving`), each with its own base colour (`Textures/DeepNorthSternCarving_BaseColor.png`, ...) and the shared normal map `Textures/DeepNorthSternCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `DeepNorthSternCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `deep-north-stern-carving`; see `asset.json` and `NOTICES.txt`.
