using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // Everything a launched ship shows and collides with that depends only on its blueprint. Working it out is most
    // of the time a big ship takes to build, so it is shared by ships built alike, and the last few shapes no ship
    // uses are kept for one that comes back into view or is launched again unchanged. A blueprint carries its tiers'
    // numbers, so a change to the tier file leaves these as they are.
    internal sealed class ShipShape {
        internal struct Part {
            public Mesh Mesh;
            public MatKind Kind;
            public Color32 Color;
            public int Level;
            // A light's own mesh, which casts no shadow over the light burning inside it.
            public bool Light;
        }

        private const int Spare = 4;
        // The most recently let go last.
        private static readonly List<(long hash, ShipShape shape)> kept = new List<(long, ShipShape)>();

        internal readonly List<Part> Parts = new List<Part>();
        internal readonly List<(Mesh mesh, Material[] materials)> Shields;
        internal readonly List<(List<ShieldSpot> spots, int look, int level)> LooseShields;
        internal readonly List<BoxShape> Boxes = new List<BoxShape>();
        internal readonly List<BoxShape> Stores = new List<BoxShape>();
        // Mist lights; lanterns, which a player switches, are in Lamps with their flames and how they were set.
        internal readonly List<LightPoint> Lights = new List<LightPoint>();
        internal readonly List<(LightPoint light, Part flame, int look, string name)> Lamps = new List<(LightPoint, Part, int, string)>();
        internal readonly List<ClimbSpot> Climbs = new List<ClimbSpot>();
        internal readonly List<TurretSpot> Turrets = new List<TurretSpot>();
        internal readonly CatapultSpot? Catapult;
        // By the tier whose wood they are, with their tint.
        internal readonly List<(int level, Color color, List<OarSpot> spots, Mesh mesh)> Oars = new List<(int, Color, List<OarSpot>, Mesh)>();
        internal readonly List<(RampSpot spot, List<Part>[] leaves)> Ramps = new List<(RampSpot, List<Part>[])>();
        internal readonly List<(Vector3 head, BoxShape box)> Hitches = new List<(Vector3, BoxShape)>();
        internal readonly List<(OarSpot spot, BoxShape box)> Benches = new List<(OarSpot, BoxShape)>();
        internal readonly List<(PartRecord part, PartGeometry geometry)> Sails = new List<(PartRecord, PartGeometry)>();
        private int users;

        internal static ShipShape Take(long hash, ShipModel model) {
            ShipShape shape = kept.FirstOrDefault(k => k.hash == hash).shape;
            if (shape == null) {
                shape = new ShipShape(model);
                kept.Add((hash, shape));
            }
            shape.users++;
            return shape;
        }

        internal void Release() {
            users--;
            int at = kept.FindIndex(k => k.shape == this);
            kept.Add(kept[at]);
            kept.RemoveAt(at);
            List<ShipShape> unused = kept.Select(k => k.shape).Where(s => s.users == 0).ToList();
            foreach (ShipShape shape in unused.Take(unused.Count - Spare)) {
                kept.RemoveAll(k => k.shape == shape);
                shape.Destroy();
            }
        }

        private void Destroy() {
            foreach (Part part in Parts) {
                Object.Destroy(part.Mesh);
            }
            foreach ((Mesh mesh, Material[] _) in Shields) {
                Object.Destroy(mesh);
            }
            foreach ((int _, Color _, List<OarSpot> _, Mesh mesh) in Oars) {
                Object.Destroy(mesh);
            }
            foreach (Part part in Ramps.SelectMany(r => r.leaves).SelectMany(l => l).Concat(Lamps.Select(l => l.flame))) {
                Object.Destroy(part.Mesh);
            }
        }

        private ShipShape(ShipModel model) {
            Dictionary<(MatKind kind, Color32 color, int level, bool light), MeshData> combined = new Dictionary<(MatKind, Color32, int, bool), MeshData>();
            Dictionary<(int level, Color color), List<OarSpot>> oars = new Dictionary<(int, Color), List<OarSpot>>();
            List<(List<ShieldSpot> spots, int look, int level)> rows = new List<(List<ShieldSpot>, int, int)>();
            foreach (PartRecord part in model.Parts) {
                PartGeometry g = PartBuilder.Build(model, part);
                if (part.Def.Role == PartRole.Sail) {
                    Sails.Add((part, g));
                    continue;
                }
                bool lantern = part.Def.Role == PartRole.Lantern && g.Lights.Count > 0;
                if (lantern) {
                    // Each lantern keeps its own flame, as each is switched on its own.
                    MeshData flame = g.Meshes.TryGetValue(MatKind.Flame, out MeshData f) ? f : new MeshData();
                    Mesh mesh = flame.ToMesh("sb_ship_Flame");
                    mesh.UploadMeshData(true);
                    Lamps.Add((g.Lights[0], new Part { Mesh = mesh, Kind = MatKind.Flame, Color = g.Tint(MatKind.Flame), Level = g.Level, Light = true }, part.Look, part.Def.NameToken));
                } else {
                    Lights.AddRange(g.Lights);
                }
                if (g.Shields.Count > 0) {
                    rows.Add((g.Shields, g.Look, part.Def.TierLevel));
                }
                if (g.Climb is ClimbSpot climb) {
                    Climbs.Add(climb);
                }
                if (g.Turret is TurretSpot turret) {
                    Turrets.Add(turret);
                }
                Catapult = g.Catapult ?? Catapult;
                if (g.Oars.Count > 0) {
                    (int, Color) wood = (g.Level, g.Tint(MatKind.Dark));
                    if (oars.TryGetValue(wood, out List<OarSpot> crew) == false) {
                        oars[wood] = crew = new List<OarSpot>();
                    }
                    crew.AddRange(g.Oars);
                    for (int i = 0; i < g.Oars.Count; i++) {
                        Benches.Add((g.Oars[i], g.Boxes[i]));
                    }
                }
                if (g.Ramp is RampSpot ramp) {
                    Ramps.Add((ramp, g.Leaves.Select((leaf, k) => leaf.Meshes.Where(m => m.Value.Empty == false)
                        .Select(m => new Part { Mesh = m.Value.ToMesh($"sb_ramp_{m.Key}", -ramp.Joint(k)), Kind = m.Key, Color = leaf.Tint(m.Key), Level = leaf.Level }).ToList()).ToArray()));
                }
                if (g.Hitch is Vector3 hitch) {
                    Hitches.Add((hitch, g.Boxes[0]));
                }
                foreach (KeyValuePair<MatKind, MeshData> pair in g.Meshes.Where(m => m.Value.Empty == false && (lantern == false || m.Key != MatKind.Flame))) {
                    (MatKind, Color32, int, bool) key = (pair.Key, g.Tint(pair.Key), g.Level, part.Def.IsLight);
                    if (combined.TryGetValue(key, out MeshData into) == false) {
                        into = new MeshData();
                        combined[key] = into;
                    }
                    into.Append(pair.Value, Vector3.zero);
                }
                if (part.Def.Role == PartRole.Bow || part.Def.Role == PartRole.Stern || part.Def.Role == PartRole.Mast || part.Def.Role == PartRole.Helm) {
                    Boxes.AddRange(g.Boxes.Where(b => b.BuildOnly == false));
                } else if (part.Def.Stores) {
                    Stores.AddRange(g.Boxes);
                }
            }
            Boxes.AddRange(HullBoxes(model));
            foreach (KeyValuePair<(MatKind kind, Color32 color, int level, bool light), MeshData> pair in combined) {
                Mesh mesh = pair.Value.ToMesh($"sb_ship_{pair.Key.kind}");
                mesh.UploadMeshData(true);
                Parts.Add(new Part { Mesh = mesh, Kind = pair.Key.kind, Color = pair.Key.color, Level = pair.Key.level, Light = pair.Key.light });
            }
            (Shields, LooseShields) = ShieldLooks.Join(rows);
            Oars.AddRange(oars.Select(o => (o.Key.level, o.Key.color, o.Value, LiveOars.Join(o.Value))));
        }

        // Colliders for the hull between the bow and stern, in a few long slices rather than one set per
        // piece, so even a ship of small pieces stays cheap to simulate.
        private static IEnumerable<BoxShape> HullBoxes(ShipModel model) {
            float keel = model.Keels.Max(k => k.Shape.KeelSize);
            float length = model.KeelMax - model.KeelMin;
            yield return new BoxShape { Center = new Vector3(0f, -keel * 0.5f, model.Mid), Size = new Vector3(keel, keel, length), Rotation = Quaternion.identity };

            int slices = Mathf.Clamp(Mathf.CeilToInt(length / 1.5f), 1, 12);
            List<float> cuts = model.Cut(Enumerable.Range(0, slices + 1).Select(i => model.KeelMin + i * length / slices).ToList());
            int[] splits = { 0, 3, 6, HullMath.SectionPoints - 1 };
            Vector2[] whole = new Vector2[model.OutlinePoints];
            for (int s = 1; s < cuts.Count; s++) {
                float z0 = cuts[s - 1];
                float z1 = cuts[s];
                float zc = (z0 + z1) * 0.5f;
                model.Outline(zc, whole);
                PartGeometry g = new PartGeometry();
                foreach (float sx in new[] { 1f, -1f }) {
                    bool open = model.Open(sx, zc);
                    Vector2[] ring = open ? PartBuilder.Cut(whole, model.FloorAt(zc), false) : whole;
                    if (Covers(model, PartRole.Hull, zc)) {
                        for (int c = 1; c < splits.Length; c++) {
                            g.SectionBox(new Vector2(ring[splits[c - 1]].x * sx, ring[splits[c - 1]].y), new Vector2(ring[splits[c]].x * sx, ring[splits[c]].y), z0, z1, 0.12f);
                        }
                    }
                    if (Covers(model, PartRole.Strake, zc)) {
                        Vector2 tip = ring[HullMath.SectionPoints - 1];
                        Vector2 top = ring[HullMath.SectionPoints];
                        g.SectionBox(new Vector2(tip.x * sx, tip.y), new Vector2(top.x * sx, top.y), z0, z1, 0.12f);
                    }
                    if (open == false && Covers(model, PartRole.Rail, zc)) {
                        Vector2 top = ring[ring.Length - 1];
                        g.Box(new Vector3(sx * top.x, top.y + 0.25f, zc), new Vector3(0.12f, 0.5f, z1 - z0), Quaternion.identity);
                    }
                }
                if (Covers(model, PartRole.Deck, zc)) {
                    PartBuilder.FloorBoxes(g, model, z0, z1, false);
                }
                foreach (BoxShape box in g.Boxes) {
                    yield return box;
                }
            }
        }

        private static bool Covers(ShipModel model, PartRole role, float z) => model.Of(role).Any(p => z >= p.ZMin - 0.01f && z <= p.ZMax + 0.01f);
    }
}
