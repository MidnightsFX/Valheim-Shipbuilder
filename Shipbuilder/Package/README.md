# Shipbuilder

Build your own ships piece by piece, the way you build a house, and sail them with your friends.

Shipbuilder is in early development. This version has both slipways, every tier's ship pieces and cargo barrels; add-ons come next.

## How it works

- **Build on a slipway.** Lay a keel and add ribs, hull, deck, mast, sails and a helm. The slipway shows the ship's length, beam, health, load and sail as you build.
- **Launch it.** The finished ship slides down the slipway into the water as one vessel, with health, speed and handling that come from what you built it from.
- **Haul it out to change it.** Bring the ship back to its slipway, which doubles as a drydock, to turn it back into pieces you can edit.
- **Multiplayer.** A launched ship is a single object, like a vanilla longship, so every player sees and stands on the same ship.

## Building a ship

1. Build a **Slipway** (Ship hull tab of the hammer) on a shore, its water end facing deep water. It is the crafting station for every ship piece and takes keels up to 14 m long. It is all wood and needs a workbench; the **Great slipway**, on a stone bed with iron-bound ways, takes keels up to 42 m and needs a stonecutter.
2. Lay **keel** pieces end to end along the slipway. Add a **bow** and a **stern** at the keel's ends and **ribs** on the keel's joints: each rib sets the hull's width there, and the hull bends from one rib to the next.
3. Fill in **hull planking**, **deck** and **side rails** along the keel, then **masts** with their **sails**, one **helm** and as many **cargo barrels** as you like. For a taller ship, add **upper strakes** on top of the hull planking: they raise the sides, bow and stern, and lift the deck with them. Once a ship has strakes they must run its whole length.
4. Look at the slipway or the ship to see its length, beam, pieces, health, load, draft and masts, and what is still missing.
5. **Hold the use key** to launch. Everyone must step off the ship and close its barrels first, and the water off the slipway must be deep enough. The ship slides down the slipway, tips onto the ramp at its end and into the water, and comes to rest a little way out.
6. To change a ship, stop it near the slipway's water end, step off and use the slipway while holding the alternate place key (Shift by default): the ship is hauled out and becomes pieces again, carrying any damage it took.

Ship pieces can only be placed along a slipway's centre line and snap to where they fit; barrels go anywhere on a deck. Other pieces cannot be built inside a slipway's area.

## Masts and sails

A ship takes one mast for every 12 m of its length, up to three, and its masts must stand at least 6 m apart: from the Plains tier a ship can be long enough for two, and only a Deep North ship for three. A mast grows with the ship it stands on, about as tall as a vanilla boat's of the same length, up to the most its own tier allows. The mast nearest the middle is the main mast and stands tallest; a foremast ahead of it and a mizzen behind it are shorter, with a squatter or a narrower sail.

Every mast is rigged like the vanilla boats': shrouds down to both sides, stays to the bow and the stern or to the next mast, and braces from the ends of the yard that follow the sail as it turns with the wind. Each tier has its own masthead, from a plain pole in the Meadows to metal caps, a weather vane, crosstrees, a glowing Mistlands orb, an Ashlands spike and a bloodgold Deep North vane, and more shrouds the higher the tier. On a ship with several masts each sail turns only as far as the sails beside it leave room for.

## Aboard

On the bigger ships the deck rises with the sides towards the bow and stern, and climbs on into them in steps. From the Mistlands tier up a walkway runs along both sides, high enough to shoot over the side from, with a bench in front where it is too high to step onto. The helm stands on a raised platform with stairs when the stern is tall enough to block the view behind the helmsman. Every ship's bow carving can be held on to, as on the longship.

## Cargo

Every tier has a cargo barrel; bigger tiers hold more. On land a barrel is an ordinary chest. On a ship it stands on the deck, and once the ship is launched all its barrels open the same hold, which has as many slots as the barrels together, up to a limit (48 by default). When the ship is hauled out, the cargo goes back into its barrels, and anything they cannot take waits in a crate beside the slipway.

## Wrecks and taking ships apart

Taking a launched ship apart with the hammer, with nobody aboard, gives back everything it was built from in floating crates. A ship sunk at sea leaves part of its materials in crates (half by default). Either way its cargo floats in crates too.

## Tiers

Each biome has its own set of ship pieces. Higher tiers use longer pieces and allow bigger ships, and every tier has its own wood, colour and hull shape. Each piece shows its tier's reinforcement, from rope lashings in the Meadows to metal bands, caps and studs, and glowing fittings for eitr and flametal. A pale cap and a dark rubbing strake trim the top edge, bolder on each tier, and from the Black Forest on, each tier carves its own figures on the bow and stern, in the ship's own wood: a bear, a wolf, a boar and a long-jawed Mistlands beast with glowing inlay, then horned dragons in the Ashlands and the Deep North. Meadows ships keep a plain bow and stern. Mixing tiers on one ship is allowed and changes its shape along its length.

| Tier | Wood | Reinforcement | Sail | Piece length | Largest ship | Barrel |
|---|---|---|---|---|---|---|
| Meadows | Wood | Resin | Leather scraps | 0.5 m | 8 × 3 m | 4 × 2 |
| Black Forest | Fine wood | Bronze nails | Deer hide | 1 m | 12 × 4 m | 5 × 2 |
| Swamp | Ancient bark | Iron nails | Troll hide | 2 m | 18 × 5 m | 5 × 3 |
| Mountain | Core wood | Silver | Red jute | 3 m | 22 × 6 m | 6 × 3 |
| Plains | Fine wood | Black metal | Linen thread | 4 m | 26 × 7 m | 6 × 4 |
| Mistlands | Yggdrasil wood | Eitr | Blue jute | 6 m | 30 × 8 m | 7 × 4 |
| Ashlands | Ashwood | Flametal | Asksvin hide | 8 m | 34 × 9 m | 8 × 4 |
| Deep North | Timberwood | Bloodgold | Seal pelt | 10 m | 40 × 10 m | 8 × 5 |

Ships built only from Ashlands or Deep North pieces take no damage from Ashlands water.

## Configuration

- `BepInEx/config/Shipbuilder/ShipTiers.yaml` holds each tier's materials, piece length, size limits, health, sail power, barrel size, colours and hull shape. The file explains every field. The server's copy is sent to every player.
- The BepInEx config file holds the limits shared by all tiers: the most pieces per ship, the largest hold, how much of a wrecked ship's materials float free, and how much of a ship's length each mast needs.
- `sb-tiers` in the console lists the tiers in use, `sb-stats` the stats of the ship on the nearest slipway, and `sb-ships` the launched ships and stored ship plans in the world.

## Credits

The idea and piece set follow MSchmoecker's [CustomShips](https://github.com/MSchmoecker/CustomShips) (MIT licence).

The bow and stern carvings were made with AssetForge: each 3D model was generated with AI (TRELLIS.2 from a Z-Image Turbo concept), then reduced and painted in Blender, with human review at each stage, and recoloured for the mod to each tier's wood. The AI models and tools used, and their licences, are listed in a `NOTICES.txt` beside each carving in the mod's source.

---

If you enjoy my mods donations are appreciated. My mods will never be paid and donations are not required.

<a href="https://ko-fi.com/midnightsfx"><img height="36" src="https://storage.ko-fi.com/cdn/kofi2.png?v=3" alt="Support me on Ko-fi"></a>
