# Black Forest Stern Carving

A carved wooden ship's stern post: a squared post rising from a flat square foot and curling backward at the top into a spiral scroll of two turns with a round carved knob at its centre, and two bronze bands studded with nails just above the foot, in warm tan wood.. valheim style, static prop, 1.0 m tall.

| Variant | Unity / Unreal | Godot / glTF |
|---------|----------------|--------------|
| base | `BlackForestSternCarving.fbx` | `BlackForestSternCarving.glb` |

- **LODs**: `_LOD0` 2800 triangles, `_LOD1` 1310 triangles, `_LOD2` 664 triangles. Unity builds an LOD Group from the `_LOD0`.. names when the FBX imports.
  The GLB holds LOD0 only.
- **Collider**: `_Collider` (96 triangles), a convex hull for a mesh collider; turn its renderer off. Unreal expects the name `UCX_<mesh>` if you want it picked up automatically.
- **Material**: one per variant (`M_BlackForestSternCarving`), each with its own base colour (`Textures/BlackForestSternCarving_BaseColor.png`, ...) and the shared normal map `Textures/BlackForestSternCarving_Normal.png` (tangent space, OpenGL +Y, as Unity and Godot read it). 1024 px, bilinear filtering with mipmaps, smoothness 0.15, not metallic. LOD0 to LOD2 share the texture.
- **Source**: `BlackForestSternCarving.blend` keeps each variant's material.

Usable in: noncommercial, commercial, mods, packs. Made with AI models; raw AI output may not be protected by copyright.

AI disclosure: 3D model generated with AI (TRELLIS.2 from a Z-Image Turbo concept), reduced and painted by AssetForge scripts in Blender, with human review at each stage.

Made by AssetForge from workspace `black-forest-stern-carving`; see `asset.json` and `NOTICES.txt`.
