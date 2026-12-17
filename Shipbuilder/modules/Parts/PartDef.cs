using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Tiers;
using System.Collections.Generic;
using System.Linq;

namespace Shipbuilder.modules.Parts {

    internal enum PartRole : byte { Keel, Bow, Stern, Rib, Hull, Strake, Deck, Rail, Mast, Sail, Helm, Barrel, Crate, Lantern, MistLight, Shields, Ladder, Turret, Catapult, Oars, Ramp, Hitch }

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

        public bool Stores => Role == PartRole.Barrel || Role == PartRole.Crate;

        public bool OnDeck => Stores || Role == PartRole.Hitch;

        public bool IsLight => Role == PartRole.Lantern || Role == PartRole.MistLight;

        // Hangs from a mast, the bow, the helm or a side rather than standing in a slot along the keel.
        public bool Hung => IsLight || Role == PartRole.Shields || Role == PartRole.Ladder || Role == PartRole.Turret || Role == PartRole.Ramp;

        // Stands off the centre line, so the ship keeps how far across it stands.
        public bool FreeX => OnDeck || Hung;

        // Barrels and crates only: the inventory grid, from the current ShipTiers.yaml.
        public int StorageWidth => Role == PartRole.Crate ? TierRegistry.Get(TierLevel).CrateWidth : TierRegistry.Get(TierLevel).BarrelWidth;
        public int StorageHeight => Role == PartRole.Crate ? TierRegistry.Get(TierLevel).CrateHeight : TierRegistry.Get(TierLevel).BarrelHeight;

        // Whether the hammer offers it. A piece that is not is still registered, so that ships built with it before
        // it was withdrawn keep it.
        public bool Buildable {
            get {
                switch (Role) {
                    case PartRole.Lantern: return TierLevel >= 1;
                    case PartRole.MistLight: return TierLevel == MistLightTier;
                    case PartRole.Turret: return TierLevel >= 4;
                    // One ladder serves every ship and takes the look of the hull it hangs on.
                    case PartRole.Ladder: return TierLevel == 0;
                    default: return true;
                }
            }
        }

        internal const int MistLightTier = 5;

        public string NameToken => Role == PartRole.Ladder ? "$sb_piece_ladder"
            : $"$sb_tier_{TierRegistry.Keys[TierLevel].ToLowerInvariant()} $sb_piece_{Role.ToString().ToLowerInvariant()}{(WidthKey == null ? "" : "_" + WidthKey.ToLowerInvariant())}";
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
                foreach (PartRole role in new[] { PartRole.Hull, PartRole.Strake, PartRole.Deck, PartRole.Rail, PartRole.Mast, PartRole.Sail, PartRole.Helm, PartRole.Barrel, PartRole.Crate, PartRole.Lantern, PartRole.MistLight, PartRole.Shields, PartRole.Ladder, PartRole.Oars, PartRole.Hitch }) {
                    Add(new PartDef { PrefabName = $"SB_{role}_{tier}", Role = role, TierLevel = level });
                }
                // No Meadows ship is long enough for a turret, or has sides tall enough for a ramp.
                if (level > 0) {
                    Add(new PartDef { PrefabName = $"SB_Turret_{tier}", Role = PartRole.Turret, TierLevel = level });
                    Add(new PartDef { PrefabName = $"SB_Ramp_{tier}", Role = PartRole.Ramp, TierLevel = level });
                }
                if (Catapults.Tiers.Contains(level)) {
                    Add(new PartDef { PrefabName = $"SB_Catapult_{tier}", Role = PartRole.Catapult, TierLevel = level });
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

        // The piece of this role the hammer offers that is nearest the tier at or below it, or the lowest one above
        // it when there is none.
        internal static PartDef Buildable(PartRole role, int level) {
            List<PartDef> offered = all.Where(d => d.Role == role && d.Buildable).ToList();
            return offered.Where(d => d.TierLevel <= level).OrderByDescending(d => d.TierLevel).FirstOrDefault()
                ?? offered.OrderBy(d => d.TierLevel).FirstOrDefault();
        }
    }
}
