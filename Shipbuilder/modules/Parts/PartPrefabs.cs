using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Slipways;
using Shipbuilder.modules.Tiers;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // Builds the slipway and every ship piece in code: their meshes are generated, not modelled, because a
    // piece's shape depends on the ship it is part of.
    internal static class PartPrefabs {
        internal const string MeshPrefix = "mesh_";
        internal const string ColliderRoot = "colliders";
        internal const string ShieldRoot = "shields";
        internal const string OarRoot = "oars";
        internal const string HullCategory = "Ship hull";
        internal const string FittingsCategory = "Ship fittings";

        private static Transform container;

        // Prefabs made in code live under an inactive object, so their components never wake up.
        internal static Transform Container {
            get {
                if (container == null) {
                    GameObject go = new GameObject("Shipbuilder_Prefabs");
                    go.SetActive(false);
                    Object.DontDestroyOnLoad(go);
                    container = go.transform;
                }
                return container;
            }
        }

        private static EffectList placeEffect;
        private static EffectList destroyedEffect;
        private static EffectList hitEffect;

        internal static void Register() {
            PrefabManager.OnVanillaPrefabsAvailable += Create;
            TierRegistry.Changed += UpdateRecipes;
        }

        private static void Create() {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;
            ShipMaterials.Init();
            GameObject beam = PrefabManager.Instance.GetPrefab("wood_beam");
            placeEffect = beam.GetComponent<Piece>().m_placeEffect;
            destroyedEffect = beam.GetComponent<WearNTear>().m_destroyedEffect;
            hitEffect = beam.GetComponent<WearNTear>().m_hitEffect;

            // The small slipway is all wood, its ways greased with resin; the Great Slipway stands on stone.
            AddSlipway(CreateSlipway(Slipway.PrefabName, "$sb_slipway", 14f, 8f, 10f, 1.2f, false), CraftingStations.Workbench,
                new RequirementConfig("Wood", 30, 0, true),
                new RequirementConfig("Resin", 4, 0, true));
            AddSlipway(CreateSlipway(Slipway.GreatPrefabName, "$sb_slipway_great", 42f, 12f, 18f, 1.5f, true), CraftingStations.Stonecutter,
                new RequirementConfig("Stone", 60, 0, true),
                new RequirementConfig("Wood", 30, 0, true),
                new RequirementConfig("RoundLog", 20, 0, true),
                new RequirementConfig("IronNails", 30, 0, true));

            foreach (PartDef def in PartCatalog.All) {
                GameObject prefab = CreatePart(def);
                PieceManager.Instance.AddPiece(new CustomPiece(prefab, false, new PieceConfig {
                    PieceTable = PieceTables.Hammer,
                    Category = def.OnHullTab ? HullCategory : FittingsCategory,
                    Enabled = def.Buildable,
                    CraftingStation = Slipway.PrefabName,
                    Icon = RenderIcon(prefab),
                    Requirements = Recipe(def).Select(r => new RequirementConfig(r.item, r.amount, 0, true)).ToArray(),
                }));
            }
        }

        private static void AddSlipway(GameObject slipway, string station, params RequirementConfig[] requirements) {
            PieceManager.Instance.AddPiece(new CustomPiece(slipway, false, new PieceConfig {
                PieceTable = PieceTables.Hammer,
                Category = HullCategory,
                CraftingStation = station,
                Icon = RenderIcon(slipway),
                Requirements = requirements,
            }));
        }

        private static GameObject NewPrefab(string name) {
            GameObject go = new GameObject(name);
            go.transform.SetParent(Container, false);
            go.layer = LayerMask.NameToLayer("piece");
            ZNetView nview = go.AddComponent<ZNetView>();
            nview.m_persistent = true;
            return go;
        }

        private static WearNTear AddWear(GameObject go, float health) {
            WearNTear wear = go.AddComponent<WearNTear>();
            wear.m_health = health;
            // Ship pieces stand on cradles and in spray: they need no support and take no rain wear.
            wear.m_noRoofWear = false;
            wear.m_noSupportWear = false;
            wear.m_supports = true;
            wear.m_materialType = WearNTear.MaterialType.Wood;
            wear.m_destroyedEffect = destroyedEffect;
            wear.m_hitEffect = hitEffect;
            return wear;
        }

        private static GameObject CreatePart(PartDef def) {
            GameObject go = NewPrefab(def.PrefabName);
            Piece piece = go.AddComponent<Piece>();
            piece.m_name = def.NameToken;
            piece.m_description = def.DescriptionToken;
            piece.m_placeEffect = placeEffect;
            piece.m_canRotate = false;
            AddWear(go, ShipStats.PieceHealth(def));
            go.AddComponent<ShipPart>();
            if (def.Stores) {
                Container store = go.AddComponent<Container>();
                store.m_name = def.NameToken;
                store.m_width = def.StorageWidth;
                store.m_height = def.StorageHeight;
                store.m_checkGuardStone = true;
                Container chest = PrefabManager.Instance.GetPrefab("piece_chest_wood")?.GetComponent<Container>();
                if (chest != null) {
                    store.m_bkg = chest.m_bkg;
                    store.m_openEffects = chest.m_openEffects;
                    store.m_closeEffects = chest.m_closeEffects;
                }
            }

            (ShipModel model, PartRecord self) = Reference(def);
            PartGeometry geometry = PartBuilder.Build(model, self);
            geometry.Close();
            foreach (MatKind kind in Kinds(def.Role)) {
                GameObject child = new GameObject(MeshPrefix + kind);
                child.layer = go.layer;
                child.transform.SetParent(go.transform, false);
                MeshFilter filter = child.AddComponent<MeshFilter>();
                filter.sharedMesh = geometry.Meshes.TryGetValue(kind, out MeshData data) ? data.ToMesh($"{def.PrefabName}_{kind}") : new Mesh();
                child.AddComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(kind, geometry);
            }
            if (def.IsLight) {
                bool wisp = def.Role == PartRole.MistLight;
                Vector3 at = geometry.Lights.Count > 0 ? geometry.Lights[0].At : Vector3.up;
                LightSources.AddLight(go.transform, wisp, at);
                if (wisp) {
                    LightSources.AddDemister(go.transform, at);
                } else {
                    go.AddComponent<NightLight>();
                }
                // The light burns inside the piece's own frame, which would otherwise shade everything from it.
                foreach (MeshRenderer renderer in go.GetComponentsInChildren<MeshRenderer>(true)) {
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            if (def.Role == PartRole.Shields) {
                Transform shields = new GameObject(ShieldRoot) { layer = go.layer }.transform;
                shields.SetParent(go.transform, false);
                ShieldLooks.Show(shields, geometry.Shields, 0, def.TierLevel, Vector3.zero, go.layer);
            }
            if (geometry.Oars.Count > 0) {
                Transform oars = new GameObject(OarRoot) { layer = go.layer }.transform;
                oars.SetParent(go.transform, false);
                ShipPart.ShowOars(oars, geometry, Vector3.zero);
            }
            if (geometry.Turret is TurretSpot turret) {
                SiegeLooks.ShowBallista(go.transform, turret, go.layer);
            } else if (geometry.Catapult is CatapultSpot catapult) {
                SiegeLooks.ShowCatapult(go.transform, catapult, go.layer);
            }
            Transform colliders = new GameObject(ColliderRoot).transform;
            colliders.SetParent(go.transform, false);
            SetColliders(colliders, geometry.Boxes, Vector3.zero, true, go.layer);
            return go;
        }

        private static IEnumerable<MatKind> Kinds(PartRole role) {
            switch (role) {
                case PartRole.Keel: return new[] { MatKind.Dark, MatKind.Metal };
                case PartRole.Hull:
                case PartRole.Strake: return new[] { MatKind.Wood, MatKind.Ceramic, MatKind.Dark, MatKind.Trim, MatKind.Metal };
                case PartRole.Barrel:
                case PartRole.Deck:
                case PartRole.Helm: return new[] { MatKind.Wood, MatKind.Dark };
                case PartRole.Crate: return new[] { MatKind.Wood, MatKind.Dark, MatKind.Metal, MatKind.Rope };
                case PartRole.Lantern: return new[] { MatKind.Dark, MatKind.Metal, MatKind.Rope, MatKind.Flame };
                case PartRole.MistLight: return new[] { MatKind.Dark, MatKind.Metal, MatKind.Rope, MatKind.Wisp };
                case PartRole.Shields: return new[] { MatKind.Dark };
                case PartRole.Ladder:
                case PartRole.Turret:
                case PartRole.Hitch:
                case PartRole.Catapult: return new[] { MatKind.Dark, MatKind.Metal, MatKind.Rope };
                case PartRole.Ramp: return new[] { MatKind.Wood, MatKind.Dark, MatKind.Trim, MatKind.Metal };
                case PartRole.Oars: return new[] { MatKind.Wood, MatKind.Dark, MatKind.Metal, MatKind.Rope };
                case PartRole.Bow: return new[] { MatKind.Wood, MatKind.Ceramic, MatKind.Dark, MatKind.Trim, MatKind.Timber, MatKind.Metal, MatKind.Rope, MatKind.ProwCarving };
                case PartRole.Stern: return new[] { MatKind.Wood, MatKind.Ceramic, MatKind.Dark, MatKind.Trim, MatKind.Timber, MatKind.Metal, MatKind.Rope, MatKind.SternCarving };
                case PartRole.Mast: return new[] { MatKind.Dark, MatKind.Metal, MatKind.Rope };
                case PartRole.Rail: return new[] { MatKind.Dark, MatKind.Metal };
                case PartRole.Sail: return new[] { MatKind.Dark, MatKind.Metal, MatKind.Rope, MatKind.Sail, MatKind.SailPattern };
                default: return new[] { MatKind.Dark };
            }
        }

        // A small ship around the piece, so its prefab, icon and first placement preview have a sensible shape.
        // A barrel or crate is also a chest on land, so it stands alone, and so do lights and shields on their own
        // post or rail.
        private static (ShipModel, PartRecord) Reference(PartDef def) {
            if (def.OnDeck || (def.Hung && def.Role != PartRole.Ramp)) {
                PartRecord alone = new PartRecord { Def = def, Shape = def.Shape };
                return (new ShipModel(new[] { alone }), alone);
            }
            TierShape shape = def.Shape;
            string tier = TierRegistry.Keys[def.TierLevel];
            PartDef keel = PartCatalog.Get($"SB_Keel_{tier}");
            PartDef rib = PartCatalog.Get($"SB_Rib_{tier}_Medium");
            float length = shape.SegmentLength;
            int count = Mathf.Max(2, Mathf.CeilToInt((def.Role == PartRole.Ramp ? 5f : 3f) / length));
            float start = def.Role == PartRole.Bow ? -count * length : def.Role == PartRole.Stern ? 0f : -count * length * 0.5f;

            PartRecord self = new PartRecord { Def = def, Shape = shape, X = def.Role == PartRole.Ramp ? 1f : 0f, Z = 0f };
            List<PartRecord> records = new List<PartRecord> { self };
            for (int i = 0; i < count; i++) {
                records.Add(new PartRecord { Def = keel, Shape = keel.Shape, Z = start + length * (i + 0.5f) });
            }
            foreach (float z in new[] { start, start + count * length * 0.5f, start + count * length }) {
                if (def.Role != PartRole.Rib || Mathf.Abs(z) > 0.01f) {
                    records.Add(new PartRecord { Def = rib, Shape = rib.Shape, Z = z });
                }
            }
            if (def.Role == PartRole.Oars || def.Role == PartRole.Ramp) {
                foreach (PartRole role in new[] { PartRole.Hull, PartRole.Deck }) {
                    PartDef span = PartCatalog.Get($"SB_{role}_{tier}");
                    for (int i = 0; i < count; i++) {
                        records.Add(new PartRecord { Def = span, Shape = span.Shape, Z = start + length * (i + 0.5f) });
                    }
                }
            }
            if (def.Role == PartRole.Sail) {
                PartDef mast = PartCatalog.Get($"SB_Mast_{tier}");
                records.Add(new PartRecord { Def = mast, Shape = mast.Shape, Z = 0f });
            }
            return (new ShipModel(records), self);
        }

        internal static void SetColliders(Transform root, List<BoxShape> boxes, Vector3 offset, bool includeBuildOnly, int layer) {
            for (int i = root.childCount - 1; i >= 0; i--) {
                GameObject child = root.GetChild(i).gameObject;
                child.SetActive(false);
                Object.Destroy(child);
            }
            foreach (BoxShape box in boxes) {
                if (box.BuildOnly && includeBuildOnly == false) {
                    continue;
                }
                GameObject child = new GameObject("box") { layer = layer };
                child.transform.SetParent(root, false);
                child.transform.localPosition = box.Center + offset;
                child.transform.localRotation = box.Rotation;
                child.AddComponent<BoxCollider>().size = box.Size;
            }
        }

        private static Sprite RenderIcon(GameObject prefab) {
            return RenderManager.Instance.Render(new RenderManager.RenderRequest(prefab) {
                Rotation = RenderManager.IsometricRotation,
                Width = 64,
                Height = 64,
            });
        }

        // What each piece costs, from its tier's wood, reinforcement and sail cloth. Pieces of a longer segment
        // tier cost more each but build a ship with fewer of them.
        internal static List<(string item, int amount)> Recipe(PartDef def) {
            ShipTier tier = TierRegistry.Get(def.TierLevel);
            TierShape s = def.Shape;
            float l = s.SegmentLength;
            List<(string, int)> recipe = new List<(string, int)>();
            void Add(string item, float amount) {
                if (string.IsNullOrEmpty(item) == false) {
                    recipe.Add((item, Mathf.Max(1, Mathf.CeilToInt(amount - 0.001f))));
                }
            }
            switch (def.Role) {
                case PartRole.Keel: Add(tier.Wood, 2f * l); Add(tier.Reinforcement, 0.5f * l); break;
                case PartRole.Bow: Add(tier.Wood, 2f * s.BowLength); Add(tier.Reinforcement, s.BowLength); break;
                case PartRole.Stern: Add(tier.Wood, 2f * s.SternLength); Add(tier.Reinforcement, s.SternLength); break;
                case PartRole.Rib: Add(tier.Wood, s.MaxBeam * def.WidthShare); Add(tier.Reinforcement, 1f); break;
                case PartRole.Hull: Add(tier.Wood, 3f * l); Add(tier.Reinforcement, 0.5f * l); break;
                case PartRole.Strake: Add(tier.Wood, 1.5f * l); Add(tier.Reinforcement, 0.25f * l); break;
                case PartRole.Deck: Add(tier.Wood, 2f * l); break;
                case PartRole.Rail: Add(tier.Wood, l); break;
                case PartRole.Mast: Add(tier.Wood, s.MastHeight); Add(tier.Reinforcement, 2f); break;
                case PartRole.Sail: Add(tier.SailCloth, 4f + 0.06f * Masts.FullSailArea(s)); Add(tier.Wood, 2f); break;
                case PartRole.Helm: Add(tier.Wood, 6f); Add(tier.Reinforcement, 2f); break;
                case PartRole.Barrel:
                    Add(tier.Wood, 4f + def.StorageWidth * def.StorageHeight / 4f);
                    Add(tier.Reinforcement, 1f + def.StorageWidth * def.StorageHeight / 16f);
                    break;
                case PartRole.Crate:
                    Add(tier.Wood, 6f + def.StorageWidth * def.StorageHeight / 4f);
                    Add(tier.Reinforcement, 1f + def.StorageWidth * def.StorageHeight / 12f);
                    break;
                case PartRole.Lantern: Add(tier.Wood, 1f); Add(tier.Reinforcement, 1f); Add("Resin", 2f); break;
                case PartRole.MistLight: Add(tier.Wood, 1f); Add(tier.Reinforcement, 2f); Add("Wisp", 3f); break;
                case PartRole.Shields: Add(tier.Wood, 6f); Add(tier.Reinforcement, 4f); Add(tier.SailCloth, 2f); break;
                case PartRole.Ladder: Add(tier.Wood, 4f); Add(tier.Reinforcement, 2f); break;
                case PartRole.Turret: Add(tier.Wood, 8f); Add(tier.Reinforcement, 6f); Add(tier.SailCloth, 2f); break;
                case PartRole.Oars: Add(tier.Wood, 6f); Add(tier.Reinforcement, 1f); break;
                case PartRole.Hitch: Add(tier.Wood, 3f); Add(tier.Reinforcement, 1f); break;
                case PartRole.Ramp: Add(tier.Wood, 6f * Ramps.Width(s)); Add(tier.Reinforcement, 2f * Ramps.Width(s)); break;
                case PartRole.Catapult: Add(tier.Wood, 20f); Add(tier.Reinforcement, 10f); Add("CharredCogwheel", 1f); break;
            }
            // The Meadows' reinforcement is resin, which its lantern also burns.
            return recipe.GroupBy(r => r.Item1).Select(r => (r.Key, r.Sum(e => e.Item2))).ToList();
        }

        internal static List<(string item, int amount)> Recipe(PartDef def, int look) {
            List<(string item, int amount)> recipe = Recipe(def);
            if (CeramicHull.On(def, look)) {
                recipe.Add((CeramicHull.Item, CeramicHull.Plates(def)));
            }
            return recipe;
        }

        internal static Piece.Requirement[] Requirements(IEnumerable<(string item, int amount)> recipe) => recipe
            .Select(r => new Piece.Requirement { m_resItem = ObjectDB.instance.GetItemPrefab(r.item)?.GetComponent<ItemDrop>(), m_amount = r.amount, m_recover = true })
            .Where(r => r.m_resItem != null)
            .ToArray();

        private static void UpdateRecipes() {
            if (ObjectDB.instance == null || ZNetScene.instance == null) {
                return;
            }
            foreach (PartDef def in PartCatalog.All) {
                GameObject prefab = ZNetScene.instance.GetPrefab(def.PrefabHash);
                Piece piece = prefab?.GetComponent<Piece>();
                if (piece == null) {
                    continue;
                }
                prefab.GetComponent<WearNTear>().m_health = ShipStats.PieceHealth(def);
                if (prefab.TryGetComponent(out Container store)) {
                    store.m_width = def.StorageWidth;
                    store.m_height = def.StorageHeight;
                }
                piece.m_resources = Requirements(Recipe(def));
            }
        }

        private static GameObject CreateSlipway(string prefabName, string nameToken, float length, float width, float height, float keelTop, bool great) {
            GameObject go = NewPrefab(prefabName);
            Piece piece = go.AddComponent<Piece>();
            piece.m_name = nameToken;
            piece.m_description = nameToken + "_desc";
            piece.m_placeEffect = placeEffect;
            // Hover and interaction take the first Hoverable on the object: the slipway, not the station.
            Slipway slipway = go.AddComponent<Slipway>();
            slipway.Length = length;
            slipway.Width = width;
            slipway.Height = height;
            slipway.KeelTop = keelTop;
            CraftingStation station = go.AddComponent<CraftingStation>();
            // Ship pieces name one station, and the game finds a station by this name: both slipways answer to it.
            station.m_name = "$sb_slipway";
            station.m_rangeBuild = slipway.Length * 0.5f + 6f;
            station.m_craftRequireRoof = false;
            station.m_craftRequireFire = false;
            station.m_showBasicRecipies = false;
            station.m_discoverRange = 4f;
            AddWear(go, great ? 3000f : 1500f);

            PartGeometry g = SlipwayGeometry.Build(slipway, great);
            foreach (KeyValuePair<MatKind, MeshData> pair in g.Meshes.Where(m => m.Value.Empty == false)) {
                GameObject visual = new GameObject(MeshPrefix + pair.Key) { layer = go.layer };
                visual.transform.SetParent(go.transform, false);
                visual.AddComponent<MeshFilter>().sharedMesh = pair.Value.ToMesh($"{prefabName}_{pair.Key}");
                visual.AddComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(pair.Key, g.Tint(pair.Key), SlipwayGeometry.Level(pair.Key, great));
            }
            Transform colliders = new GameObject(ColliderRoot).transform;
            colliders.SetParent(go.transform, false);
            SetColliders(colliders, g.Boxes, Vector3.zero, true, go.layer);
            return go;
        }
    }
}
