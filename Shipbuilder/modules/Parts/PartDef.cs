using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Tiers;
using System.Collections.Generic;

namespace Shipbuilder.modules.Parts {

    internal enum PartRole : byte { Keel, Bow, Stern, Rib, Hull, Strake, Deck, Rail, Mast, Sail, Helm, Barrel }

    // One buildable ship piece: a role in one tier. Prefab names are saved in blueprints and in the world,
    // so they must never change.
    internal sealed class PartDef {
        public string PrefabName;
        public int PrefabHash;
        public PartRole Role;
        public int TierLevel;
        // Ribs only: the rib's width as a share of its tier's widest beam.
        public float WidthShare;
        public string WidthKey;

        public TierShape Shape => TierShape.Current(TierLevel);

        // Keel, hull, strake, deck and rail pieces run along the keel and are their tier's segment length long.
        public bool IsSpan => Role == PartRole.Keel || Role == PartRole.Hull || Role == PartRole.Strake || Role == PartRole.Deck || Role == PartRole.Rail;

        public bool OnDeck => Role == PartRole.Barrel;

        // Barrels only: the inventory grid of the tier's barrel, from the current ShipTiers.yaml.
        public int BarrelWidth => TierRegistry.Get(TierLevel).BarrelWidth;
        public int BarrelHeight => TierRegistry.Get(TierLevel).BarrelHeight;

        public string NameToken => $"$sb_tier_{TierRegistry.Keys[TierLevel].ToLowerInvariant()} $sb_piece_{Role.ToString().ToLowerInvariant()}{(WidthKey == null ? "" : "_" + WidthKey.ToLowerInvariant())}";
        public string DescriptionToken => $"$sb_piece_{Role.ToString().ToLowerInvariant()}_desc";
        public bool OnHullTab => Role <= PartRole.Deck;
    }

    internal static class PartCatalog {
        private static readonly Dictionary<int, PartDef> byHash = new Dictionary<int, PartDef>();
        private static readonly List<PartDef> all = new List<PartDef>();

        internal static IReadOnlyList<PartDef> All => all;

        private static readonly (string key, float share)[] RibWidths = { ("Narrow", 0.5f), ("Medium", 0.75f), ("Wide", 1f) };

        static PartCatalog() {
            for (int level = 0; level < TierRegistry.Keys.Length; level++) {
                string tier = TierRegistry.Keys[level];
                foreach (PartRole role in new[] { PartRole.Keel, PartRole.Bow, PartRole.Stern }) {
                    Add(new PartDef { PrefabName = $"SB_{role}_{tier}", Role = role, TierLevel = level });
                }
                foreach ((string key, float share) in RibWidths) {
                    Add(new PartDef { PrefabName = $"SB_Rib_{tier}_{key}", Role = PartRole.Rib, TierLevel = level, WidthShare = share, WidthKey = key });
                }
                foreach (PartRole role in new[] { PartRole.Hull, PartRole.Strake, PartRole.Deck, PartRole.Rail, PartRole.Mast, PartRole.Sail, PartRole.Helm, PartRole.Barrel }) {
                    Add(new PartDef { PrefabName = $"SB_{role}_{tier}", Role = role, TierLevel = level });
                }
            }
        }

        private static void Add(PartDef def) {
            def.PrefabHash = def.PrefabName.GetStableHashCode();
            byHash[def.PrefabHash] = def;
            all.Add(def);
        }

        internal static PartDef Get(int prefabHash) => byHash.TryGetValue(prefabHash, out PartDef def) ? def : null;

        internal static PartDef Get(string prefabName) => Get(prefabName.GetStableHashCode());
    }
}
