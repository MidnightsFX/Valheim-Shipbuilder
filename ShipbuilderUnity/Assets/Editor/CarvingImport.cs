using System.IO;
using UnityEditor;

// Import settings for the AssetForge carvings in the bundle. The mod copies their meshes into the bow and stern
// at runtime, so the meshes must stay readable; it makes their materials itself, so none are imported.
public class CarvingImport : AssetPostprocessor {
    private const string Folder = "Assets/Shipbuilder/Bundle/Carvings/";

    public override uint GetVersion() => 2;

    private void OnPreprocessModel() {
        if (assetPath.StartsWith(Folder) == false) {
            return;
        }
        ModelImporter model = (ModelImporter)assetImporter;
        model.isReadable = true;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.importAnimation = false;
        model.importCameras = false;
        model.importLights = false;
        model.importBlendShapes = false;
        model.meshCompression = ModelImporterMeshCompression.Off;
    }

    private void OnPreprocessTexture() {
        if (assetPath.StartsWith(Folder) == false) {
            return;
        }
        TextureImporter texture = (TextureImporter)assetImporter;
        string name = Path.GetFileNameWithoutExtension(assetPath);
        if (name.EndsWith("_Normal")) {
            texture.textureType = TextureImporterType.NormalMap;
        }
        texture.mipmapEnabled = true;
        // Half AssetForge's size and crunched: a carving is seen from metres away, the game's own ship textures
        // are 256 px, and at 1024 px the sixteen carvings came to nearly 10 MB of the mod.
        texture.maxTextureSize = 512;
        texture.crunchedCompression = true;
        texture.compressionQuality = 60;
    }
}
