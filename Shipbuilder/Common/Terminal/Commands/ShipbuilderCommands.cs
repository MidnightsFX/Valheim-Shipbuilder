using Shipbuilder.modules.Tiers;

#pragma warning disable IDE0130
namespace Shipbuilder {
#pragma warning restore IDE0130

    internal static partial class TerminalManager {
        // Called from Init().
        private static void RegisterCommands() {
            RegisterHelpCommand();
            RegisterTierCommands();
            RegisterShipCommands();
        }

        private static void RegisterTierCommands() {
            _ = new ModCommand($"{CommandPrefix}-tiers",
                "Lists the ship tiers in use: materials, piece length, size limits and hull shape.",
                ListTiers, "ships");
        }

        private static void ListTiers(ModCommandArgs args) {
            foreach (ShipTier tier in TierRegistry.All) {
                args.Output.Info($"{tier.Level} {Localization.instance.Localize(tier.DisplayName)}: {tier.Wood} / {tier.Reinforcement} / {tier.SailCloth}");
                args.Output.Detail($"    segment {tier.SegmentLength}m, up to {tier.MaxLength} x {tier.MaxBeam}m, health x{tier.HealthFactor}, sail x{tier.SailPower}{(tier.AshlandsReady ? ", Ashlands-ready" : "")}");
                HullProfile p = tier.Profile;
                args.Output.Detail($"    hull depth {p.Depth}m, deadrise {p.Deadrise}°, bilge {p.Bilge}, flare {p.Flare}°, sheer {p.SheerRise}m, strake {p.StrakeHeight}m");
            }
        }
    }
}
