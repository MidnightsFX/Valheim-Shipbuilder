# Ashlands Prow Carving

A carved wooden ship's figurehead: a tall S-curved neck rising from a flat square foot into a fierce dragon head with two horns sweeping back, the head a third of the total height, with a spiked crest of seven fins down the back of the neck and orange cracks in the wood, in charred black-brown wood.. valheim style, static prop, 4.6 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `AshlandsProwCarving.fbx` | `AshlandsProwCarving.glb` |

- **LODs**: `_LOD0` 2936 triangles, `_LOD1` 1426 triangles, `_LOD2` 722 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_AshlandsProwCarving`), each with its own base colour (`Textures/AshlandsProwCarving_BaseColor.png`, ...) and the shared normal map `Textures/AshlandsProwCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `AshlandsProwCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `ashlands-prow-carving`; see `asset.json` and `NOTICES.txt`.
