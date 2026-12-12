using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Blueprints {

    // Everything needed to rebuild a launched ship's model, or to put its pieces back on a slipway: which
    // pieces, where along the keel and across the deck, who built them, how each was chosen to look, and the shape of every tier it uses as it was at launch.
    // Parts are sorted and positions rounded, so the same ship always gives the same bytes and hash.
    internal sealed class Blueprint {
        private const byte Version = 5;

        internal struct Entry {
            public int PrefabHash;
            public float X;
            public float Z;
            public short Creator;
            public int Look;
        }

        public readonly List<TierShape> Shapes = new List<TierShape>();
        public readonly List<(long id, int index)> Creators = new List<(long, int)>();
        public readonly List<Entry> Parts = new List<Entry>();
        public long Hash;
        public byte[] Bytes;

        // `model` in any frame; the blueprint stores positions from the midpoint between its tips.
        internal static Blueprint From(ShipModel model) {
            Blueprint bp = new Blueprint();
            float center = model.Center;
            foreach (TierShape shape in model.Parts.Select(p => p.Shape).GroupBy(s => s.Level).Select(g => g.First()).OrderBy(s => s.Level)) {
                bp.Shapes.Add(shape);
            }
            foreach (PartRecord p in model.Parts) {
                short creator = -1;
                if (p.Creator != 0L) {
                    int found = bp.Creators.IndexOf((p.Creator, p.CreatorIndex));
                    if (found < 0) {
                        bp.Creators.Add((p.Creator, p.CreatorIndex));
                        found = bp.Creators.Count - 1;
                    }
                    creator = (short)found;
                }
                bp.Parts.Add(new Entry {
                    PrefabHash = p.Def.PrefabHash,
                    X = Mathf.Round(p.X * 1000f) / 1000f,
                    Z = Mathf.Round((p.Z - center) * 1000f) / 1000f,
                    Creator = creator,
                    Look = p.Look,
                });
            }
            bp.Sort();
            bp.Seal();
            return bp;
        }

        private void Sort() {
            List<(long, int)> creators = Creators.OrderBy(c => c.id).ThenBy(c => c.index).ToList();
            for (int i = 0; i < Parts.Count; i++) {
                Entry e = Parts[i];
                if (e.Creator >= 0) {
                    e.Creator = (short)creators.IndexOf(Creators[e.Creator]);
                    Parts[i] = e;
                }
            }
            Creators.Clear();
            Creators.AddRange(creators);
            List<Entry> sorted = Parts.OrderBy(e => e.PrefabHash).ThenBy(e => e.Z).ThenBy(e => e.X).ThenBy(e => e.Creator).ThenBy(e => e.Look).ToList();
            Parts.Clear();
            Parts.AddRange(sorted);
        }

        private void Seal() {
            ZPackage pkg = new ZPackage();
            pkg.Write(Version);
            pkg.Write((byte)Shapes.Count);
            foreach (TierShape shape in Shapes) {
                shape.Write(pkg);
            }
            pkg.Write((short)Creators.Count);
            foreach ((long id, int index) in Creators) {
                pkg.Write(id);
                pkg.Write(index);
            }
            pkg.Write((short)Parts.Count);
            foreach (Entry e in Parts) {
                pkg.Write(e.PrefabHash);
                pkg.Write(e.X);
                pkg.Write(e.Z);
                pkg.Write(e.Creator);
                pkg.Write(e.Look);
            }
            Bytes = pkg.GetArray();
            Hash = XxHash64.Hash(Bytes);
        }

        internal static Blueprint Read(byte[] bytes) {
            if (bytes == null || bytes.Length < 2) {
                return null;
            }
            try {
                ZPackage pkg = new ZPackage(bytes);
                // Version 1, from before barrels, has every piece on the centre line.
                byte version = pkg.ReadByte();
                if (version < 1 || version > Version) {
                    return null;
                }
                Blueprint bp = new Blueprint { Bytes = bytes, Hash = XxHash64.Hash(bytes) };
                int shapes = pkg.ReadByte();
                for (int i = 0; i < shapes; i++) {
                    bp.Shapes.Add(TierShape.Read(pkg, version));
                }
                int creators = pkg.ReadShort();
                for (int i = 0; i < creators; i++) {
                    bp.Creators.Add((pkg.ReadLong(), pkg.ReadInt()));
                }
                int parts = pkg.ReadShort();
                for (int i = 0; i < parts; i++) {
                    Entry e = new Entry { PrefabHash = pkg.ReadInt() };
                    e.X = version >= 2 ? pkg.ReadSingle() : 0f;
                    e.Z = pkg.ReadSingle();
                    e.Creator = pkg.ReadShort();
                    e.Look = version >= 5 ? pkg.ReadInt() : 0;
                    bp.Parts.Add(e);
                }
                return bp;
            } catch (System.Exception e) {
                Logger.LogWarning($"Could not read a ship blueprint: {e.Message}");
                return null;
            }
        }

        // The ship as its blueprint describes it, with z = 0 midway between its tips. Pieces this version of
        // the mod no longer has are left out.
        internal ShipModel ToModel() {
            List<PartRecord> records = new List<PartRecord>();
            foreach (Entry e in Parts) {
                PartDef def = PartCatalog.Get(e.PrefabHash);
                if (def == null) {
                    continue;
                }
                TierShape shape = Shapes.FirstOrDefault(s => s.Level == def.TierLevel) ?? def.Shape;
                PartRecord record = new PartRecord { Def = def, Shape = shape, X = e.X, Z = e.Z, Look = e.Look };
                if (e.Creator >= 0 && e.Creator < Creators.Count) {
                    record.Creator = Creators[e.Creator].id;
                    record.CreatorIndex = Creators[e.Creator].index;
                }
                records.Add(record);
            }
            return new ShipModel(records);
        }
    }
}
