# Black Forest Prow Carving

A single carved wooden ship's figurehead standing alone on a small flat square foot, with no boat or hull: a thick squared neck rising straight up and curving forward at the top into a snarling bear head with small round ears, a broad heavy muzzle and bared fangs, the head a third of the total height, with a ruff of thick carved fur down the back of the neck and two bronze bands studded with nails just above the foot, in warm tan wood.. valheim style, static prop, 1.0 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `BlackForestProwCarving.fbx` | `BlackForestProwCarving.glb` |

- **LODs**: `_LOD0` 2976 triangles, `_LOD1` 1480 triangles, `_LOD2` 740 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_BlackForestProwCarving`), each with its own base colour (`Textures/BlackForestProwCarving_BaseColor.png`, ...) and the shared normal map `Textures/BlackForestProwCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `BlackForestProwCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `black-forest-prow-carving`; see `asset.json` and `NOTICES.txt`.
