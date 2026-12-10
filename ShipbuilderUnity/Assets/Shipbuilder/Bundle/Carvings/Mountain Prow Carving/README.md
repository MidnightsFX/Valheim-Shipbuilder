# Mountain Prow Carving

A single carved wooden ship's figurehead standing alone on a small flat square foot, with no boat or hull: a long thick neck rising straight up and curving forward at the top into a snarling wolf head with pointed ears and bared fangs, the head a third of the total height, with five fins down the back of the neck and two silver bands just above the foot, in pale grey-brown wood.. valheim style, static prop, 2.2 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `MountainProwCarving.fbx` | `MountainProwCarving.glb` |

- **LODs**: `_LOD0` 2940 triangles, `_LOD1` 1448 triangles, `_LOD2` 724 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_MountainProwCarving`), each with its own base colour (`Textures/MountainProwCarving_BaseColor.png`, ...) and the shared normal map `Textures/MountainProwCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `MountainProwCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `mountain-prow-carving`; see `asset.json` and `NOTICES.txt`.
