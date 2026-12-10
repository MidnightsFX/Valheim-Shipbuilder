# Swamp Stern Carving

A carved wooden ship's stern post: a thick post rising from a flat square foot and curling backward at the top into a large spiral scroll, with a second smaller scroll curling the opposite way below it and two riveted iron bands just above the foot, in dark bark-brown wood.. valheim style, static prop, 1.2 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `SwampSternCarving.fbx` | `SwampSternCarving.glb` |

- **LODs**: `_LOD0` 2888 triangles, `_LOD1` 1358 triangles, `_LOD2` 670 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_SwampSternCarving`), each with its own base colour (`Textures/SwampSternCarving_BaseColor.png`, ...) and the shared normal map `Textures/SwampSternCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `SwampSternCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `swamp-stern-carving`; see `asset.json` and `NOTICES.txt`.
