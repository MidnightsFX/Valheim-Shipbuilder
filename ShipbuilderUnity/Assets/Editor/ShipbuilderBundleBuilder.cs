using System.IO;
using UnityEditor;
using UnityEngine;

// Builds the "shipbuilder" asset bundle from everything under Assets/Shipbuilder/Bundle and copies it into the
// mod project (Shipbuilder/Assets/shipbuilder), where the build embeds it.
//
// From the editor: menu Shipbuilder/Build Asset Bundle.
// Headless, with the editor closed:
//   Unity.exe -batchmode -quit -projectPath ShipbuilderUnity -executeMethod ShipbuilderBundleBuilder.BuildFromCommandLine -logFile build.log
public static class ShipbuilderBundleBuilder {
    private const string BundleName = "shipbuilder";
    private const string BundleFolder = "Assets/Shipbuilder/Bundle";

    [MenuItem("Shipbuilder/Build Asset Bundle")]
    public static void Build() {
        if (TryBuild(out string message)) {
            Debug.Log($"[Shipbuilder] {message}");
        } else {
            Debug.LogError($"[Shipbuilder] {message}");
        }
    }

    // A failed headless build has to exit non-zero, or a script calling it carries on with the old bundle.
    public static void BuildFromCommandLine() {
        if (TryBuild(out string message)) {
            Debug.Log($"[Shipbuilder] {message}");
            return;
        }
        Debug.LogError($"[Shipbuilder] {message}");
        EditorApplication.Exit(1);
    }

    private static bool TryBuild(out string message) {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string stage = Path.Combine(projectRoot, "AssetBundles");
        Directory.CreateDirectory(stage);

        // The folder carries the bundle name, so every asset under it is included without tagging each one.
        AssetImporter folder = AssetImporter.GetAtPath(BundleFolder);
        if (folder == null) {
            message = $"{BundleFolder} does not exist; nothing to build.";
            return false;
        }
        if (folder.assetBundleName != BundleName) {
            folder.assetBundleName = BundleName;
            folder.SaveAndReimport();
        }

        AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(stage, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows);
        string built = Path.Combine(stage, BundleName);
        if (manifest == null || File.Exists(built) == false) {
            message = $"The asset bundle build did not write {built}; see the errors above. An empty {BundleFolder} builds nothing.";
            return false;
        }

        // A bundle that fails to load here fails in game too.
        AssetBundle check = AssetBundle.LoadFromFile(built);
        if (check == null) {
            message = $"{built} was written but does not load; not copied.";
            return false;
        }
        int assets = check.GetAllAssetNames().Length;
        check.Unload(true);

        string modAssets = Path.GetFullPath(Path.Combine(projectRoot, "..", "Shipbuilder", "Assets"));
        Directory.CreateDirectory(modAssets);
        string target = Path.Combine(modAssets, BundleName);
        File.Copy(built, target, true);
        message = $"Built '{BundleName}' ({assets} assets, {new FileInfo(target).Length / 1024} KB) and copied it to {target}. Rebuild the mod to embed it.";
        return true;
    }
}
