# Swamp Prow Carving

A carved wooden ship's prow: a thick neck rising from a flat square foot and bending forward into a gaunt serpent head with an open jaw and a frilled crest, the head a quarter of the total height, with four fins down the back of the neck and two riveted iron bands just above the foot, in dark bark-brown wood.. valheim style, static prop, 1.4 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `SwampProwCarving.fbx` | `SwampProwCarving.glb` |

- **LODs**: `_LOD0` 2943 triangles, `_LOD1` 1445 triangles, `_LOD2` 715 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_SwampProwCarving`), each with its own base colour (`Textures/SwampProwCarving_BaseColor.png`, ...) and the shared normal map `Textures/SwampProwCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `SwampProwCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `swamp-prow-carving`; see `asset.json` and `NOTICES.txt`.
