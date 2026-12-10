#pragma warning disable IDE0130
namespace Shipbuilder {
#pragma warning restore IDE0130

    internal static partial class YamlConfigManager {

        // Called from Init().
        private static void RegisterConfigFiles() {
            modules.Tiers.TierRegistry.Register();
        }
    }
}
