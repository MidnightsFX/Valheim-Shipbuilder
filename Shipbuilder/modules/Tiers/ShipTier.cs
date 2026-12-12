using System.Collections.Generic;
using YamlDotNet.Serialization;

namespace Shipbuilder.modules.Tiers {

    // The cross-section a tier's ribs, bow and stern are built to. The hull mesh between two ribs blends
    // their profiles, so a ship that mixes tiers changes shape along its length.
    public class HullProfile {
        public float Depth { get; set; }
        public float Deadrise { get; set; }
        public float Bilge { get; set; }
        public float Flare { get; set; }
        public float SheerRise { get; set; }
        public float StrakeHeight { get; set; }

        internal HullProfile Copy() {
            return (HullProfile)MemberwiseClone();
        }
    }

    public class ShipTier {
        public string Wood { get; set; }
        public string Reinforcement { get; set; }
        public string SailCloth { get; set; }
        public float SegmentLength { get; set; }
        public float MaxLength { get; set; }
        public float MaxBeam { get; set; }
        public float HealthFactor { get; set; }
        public float SailPower { get; set; }
        public bool AshlandsReady { get; set; }
        public int BarrelWidth { get; set; }
        public int BarrelHeight { get; set; }
        public int CrateWidth { get; set; }
        public int CrateHeight { get; set; }
        public int? MaxBarrels { get; set; }
        public int? MaxCrates { get; set; }
        public string WoodColor { get; set; }
        public string MetalColor { get; set; }
        public string SailColor { get; set; }
        public HullProfile Profile { get; set; }

        // Set from the tier's key when the file is applied, never read from it: the order of the tiers is
        // fixed by the mod, so an admin cannot move a tier to another biome by renumbering it.
        [YamlIgnore]
        public string Key { get; internal set; }
        [YamlIgnore]
        public int Level { get; internal set; }
        [YamlIgnore]
        public string DisplayName => $"$sb_tier_{Key.ToLowerInvariant()}";

        internal ShipTier Copy() {
            ShipTier copy = (ShipTier)MemberwiseClone();
            copy.Profile = Profile?.Copy();
            return copy;
        }
    }

    public class ShipTierSettings {
        public Dictionary<string, ShipTier> Tiers { get; set; } = new Dictionary<string, ShipTier>();
    }
}
