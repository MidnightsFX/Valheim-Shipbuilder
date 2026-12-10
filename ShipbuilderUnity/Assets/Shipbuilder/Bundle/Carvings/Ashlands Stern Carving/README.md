# Ashlands Stern Carving

A carved wooden ship's stern post shaped as a spiked dragon tail rising from a flat square foot and coiling backward into a large spiral, with a row of spikes along its back and orange cracks in the wood, in charred black-brown wood.. valheim style, static prop, 3.0 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `AshlandsSternCarving.fbx` | `AshlandsSternCarving.glb` |

- **LODs**: `_LOD0` 2956 triangles, `_LOD1` 1448 triangles, `_LOD2` 716 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_AshlandsSternCarving`), each with its own base colour (`Textures/AshlandsSternCarving_BaseColor.png`, ...) and the shared normal map `Textures/AshlandsSternCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `AshlandsSternCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `ashlands-stern-carving`; see `asset.json` and `NOTICES.txt`.
