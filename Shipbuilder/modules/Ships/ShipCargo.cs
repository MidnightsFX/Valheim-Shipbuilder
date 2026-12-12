using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A ship may have only one Container (a second registers the same RPCs again and throws), so all its barrels
    // and crates share one hold. These run on the server, on the inventories saved in the world's data.
    internal static class ShipCargo {
        internal const string HoldName = "$sb_hold";
        internal const string CratePrefab = "CargoCrate";

        internal static Inventory Read(ZDO zdo, string name, int width, int height) {
            Inventory inventory = new Inventory(name, null, width, height);
            byte[] bytes = zdo.GetByteArray(ZDOVars.s_items);
            if (bytes != null && bytes.Length > 0) {
                inventory.Load(new ZPackage(bytes));
            }
            return inventory;
        }

        internal static byte[] Bytes(Inventory inventory) {
            ZPackage pkg = new ZPackage();
            inventory.Save(pkg);
            return pkg.GetArray();
        }

        // Moves each stack of `from`, top row first, into the first free slot of the inventories in turn; stacks
        // are moved whole and not merged, so cargo comes out as it went in. What finds no slot stays in `from`.
        internal static void Move(Inventory from, IList<Inventory> into) {
            foreach (ItemDrop.ItemData item in from.GetAllItems().OrderBy(i => i.m_gridPos.y).ThenBy(i => i.m_gridPos.x).ToList()) {
                foreach (Inventory target in into) {
                    Vector2i slot = target.FindEmptySlot(true);
                    if (slot.x >= 0) {
                        target.AddItem(item, item.m_stack, slot.x, slot.y);
                        from.RemoveItem(item);
                        break;
                    }
                }
            }
        }

        internal static int SpillIntoCrates(Inventory from, Vector3 position) {
            Container crate = ZNetScene.instance.GetPrefab(CratePrefab)?.GetComponent<Container>();
            if (crate == null) {
                Logger.LogWarning($"No {CratePrefab} to put {from.NrOfItems()} stacks of cargo in; they are lost.");
                return 0;
            }
            int hash = CratePrefab.GetStableHashCode();
            int crates = 0;
            while (from.NrOfItems() > 0) {
                Inventory inside = new Inventory(crate.m_name, null, crate.m_width, crate.m_height);
                Move(from, new[] { inside });
                ZDO zdo = ZDOMan.instance.CreateNewZDO(position + Vector3.up * (0.6f * crates), hash);
                zdo.SetPrefab(hash);
                zdo.Persistent = true;
                zdo.Type = ZDO.ObjectType.Default;
                zdo.Set(ZDOVars.s_items, Bytes(inside));
                crates++;
            }
            return crates;
        }
    }
}
