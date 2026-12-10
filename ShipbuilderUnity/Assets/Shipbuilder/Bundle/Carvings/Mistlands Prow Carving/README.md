# Mistlands Prow Carving

A single carved wooden ship's figurehead standing alone on a small flat square foot, with no boat or hull: a long knotted neck rising and curving forward into a sleek long-jawed beast head with an open toothed jaw, large swept-back ear fins and a mane of thin curling tendrils down the back of the head, the head a third of the total height, with six fins down the back of the neck and thin pale-blue inlaid lines, in dark golden wood.. valheim style, static prop, 3.6 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `MistlandsProwCarving.fbx` | `MistlandsProwCarving.glb` |

- **LODs**: `_LOD0` 2982 triangles, `_LOD1` 1486 triangles, `_LOD2` 742 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_MistlandsProwCarving`), each with its own base colour (`Textures/MistlandsProwCarving_BaseColor.png`, ...) and the shared normal map `Textures/MistlandsProwCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `MistlandsProwCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `mistlands-prow-carving`; see `asset.json` and `NOTICES.txt`.
