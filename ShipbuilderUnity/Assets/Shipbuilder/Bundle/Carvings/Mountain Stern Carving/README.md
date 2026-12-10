# Mountain Stern Carving

A carved wooden ship's stern post: a tall thick post rising from a flat square foot and curling backward into a spiral scroll of two turns, with a row of four fins along the outside of the curl and two silver bands just above the foot, in pale grey-brown wood.. valheim style, static prop, 1.6 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `MountainSternCarving.fbx` | `MountainSternCarving.glb` |

- **LODs**: `_LOD0` 2718 triangles, `_LOD1` 1262 triangles, `_LOD2` 652 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_MountainSternCarving`), each with its own base colour (`Textures/MountainSternCarving_BaseColor.png`, ...) and the shared normal map `Textures/MountainSternCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `MountainSternCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `mountain-stern-carving`; see `asset.json` and `NOTICES.txt`.
