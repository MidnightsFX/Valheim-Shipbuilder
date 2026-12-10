# Mistlands Stern Carving

A carved wooden ship's stern post shaped as a knotted beast tail rising from a flat square foot and coiling backward into a large spiral, with a row of fins along the outside of the coil and thin pale-blue inlaid lines, in dark golden wood.. valheim style, static prop, 2.4 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `MistlandsSternCarving.fbx` | `MistlandsSternCarving.glb` |

- **LODs**: `_LOD0` 2920 triangles, `_LOD1` 1432 triangles, `_LOD2` 718 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_MistlandsSternCarving`), each with its own base colour (`Textures/MistlandsSternCarving_BaseColor.png`, ...) and the shared normal map `Textures/MistlandsSternCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `MistlandsSternCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `mistlands-stern-carving`; see `asset.json` and `NOTICES.txt`.
