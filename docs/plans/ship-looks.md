# Phase 3.5: how the ships look

Before the add-ons (Phase 4, which now starts with crates), the ships themselves get a visual overhaul: no more
flicker, no water across the deck, hulls as tall and detailed as the vanilla boats, and each wood and
reinforcement tier recognisable at a glance.

Decided with you:
- a new tileable texture set made for ships, shipped in the mod's bundle;
- taller hulls per tier, plus an upper strake piece that stacks on the hull;
- detail generated in code, with the game's own figureheads on the higher tiers (since replaced by a carved
  figure for every tier's bow and stern, made with AssetForge; see step 6).

## What the study found

The study run (`StudySteps.cs`, started with `-Variables @{ VALHEIM_TEST_SB_STUDY = '1' }`) lines up the four
vanilla boats with a Meadows and a Deep North ship, measures them and photographs them. The hull sections came
from the game's mesh files in `Valheim_Rips\9.9.2026-DeepNorth`. It always uses the same shore, the first
one out from the world's centre with open water off it, and lets each boat settle with the player beside it:
the game takes a ship away from its owner outside the owner's active area, and an unowned ship stops moving,
so boats at the far end of the lineup were once measured frozen mid-fall.

Amidships, in metres, heights from the water:

| Boat | Length | Keel to gunwale | Keel below water | Gunwale above water | Floor above water | Stem tops |
|---|---|---|---|---|---|---|
| Karve | 10 | 1.2 | 0.5 | 0.8 | 0.2 | 2.7 |
| Longship | 21.5 | 2.0 | 0.9 | 1.2 | 0.5 | 3.9 |
| Drakkar | 35 | 5.4 | about 3 | 2.4 | 0.8 | 8 to 10 |
| Our Meadows | 8 | 0.8 | 0.4 | 0.7 | 0.1 | 1.0 |
| Our Deep North | 38 | 2.4 | 0.6 | 2.0 | 0.9 | 3.4 |

### Why the textures flicker
Every hull piece uses a tinted copy of the wall-plank material (`woodwall`, on `wood_beam`). That material is
set up for buildings that never move:
- `_ValueNoise` and `_ValueNoiseVertex` are 1: a colour noise laid out in world space;
- `_RippleDistance` is 0.03: rain ripples, also in world space;
- `_MoveableObject` is 0.

On a ship that bobs and sails, both patterns slide across the hull every frame.

The Karve's own material (`smallboat`, the same `Custom/Piece` shader) has:
- `_MoveableObject` set to 1;
- value noise and ripples off.

### Why ships look under water
Each vanilla boat carries a hidden **water mask**: a mesh with the game's `watermask` material (`Custom/WaterMask`
shader) on layer 28. It is shaped like the hull's opening, and sits from a little above the floor up to around the
gunwale, following the sheer:
- Karve: 0.7 to 1.2 m above the water;
- Longship: 1.0 to 2.4 m;
- Drakkar: 0.9 to 4.0 m.

It draws no colour, but it keeps the water surface from being drawn inside the hull. `ShipPrefab` deletes the
Karve's `ship` child, which holds that mask, and nothing replaces it. As a result the sea is drawn straight across
our deck, which also sits only 0.1 m above the water on a Meadows ship. The Karve's floor is only 0.2 m up too: the
mask is what keeps it dry.

### Why ours look plain
- Vanilla boats have:
  - lapped planks (strakes) you can see;
  - frames and thwarts inside;
  - a gunwale cap;
  - stems that curl up far above the gunwale, with a carved head (the Longship's skull, the Drakkar's dragon);
  - metal fittings;
  - the Drakkar's scale-painted hull.
- Ours are smooth tubs: one skin, a flat deck, a thin rail and almost no sheer.
- There are no CustomShips meshes in the mod to replace. Every piece is generated in code, so the overhaul
  rewrites the generator (`PartBuilder`, `HullMath`).

## Plan

Each step ends with a build and an in-game check, and the study run is repeated for before and after pictures.

### 1. Flicker and the water mask (done)
- `ShipMaterials` still copies the wall-plank material, whose texture tiles along our planks (the Karve's
  `smallboat` texture is an atlas laid out for the Karve's own model). The copy takes the Karve material's
  settings: `_MoveableObject` on, value noise and rain ripples off, and the matching shader keywords.
- Faces that lie exactly in the same plane were checked:
  - the keel's top under a flat Meadows bottom;
  - the rail on the hull's top edge;
  - a barrel's bottom on the deck;
  - the ends of neighbouring keel pieces.

  Each pair is hidden by back-face culling or covered by other geometry, and two pieces can't take the same
  place, so no geometry was moved.
- The vanilla masks turned out to be a single upward-facing sheet, not a closed volume. The mask shader writes
  no colour and no depth, only a stencil mark (2) that the water skips. Its height varies:
  - the Karve's and Longship's sheets lie just under the top edge;
  - the Drakkar's lies only a little above its deck amidships, since a sheet above the camera is not drawn.
- `BakedShip` builds such a sheet from the hull's own sections, from the stern tip to the bow tip. It sits
  5 cm under the top edge, but never more than 0.6 m above the deck, and goes just into the walls. It uses the
  vanilla mask material and layer, taken from the Karve before its hull is removed.
- **Checked by:**
  - every test launch, on each player's game (single player, dedicated server and listen host):
    - the wood material's settings and stored keywords match the Karve's own in-game material;
    - the mask exists with the Karve's material and layer;
    - it lies between the deck and the top edge, spans the hull and reaches into both ends.
  - Unity's `IsKeywordEnabled` reports `_MOVEABLEOBJECT_ON` as off even on the Karve's material, so the test
    compares the stored keyword lists. The game's shader most likely reads the float, not the keyword.
  - a "launched deck" screenshot from the deck;
  - the study run, which adds a storm pass:
    - every boat is photographed in high waves;
    - our two ships are photographed from the deck with the mask on and then off. Without it the sea is drawn
      across both hulls; with it the decks stay dry.
  - What no test shows is the flicker itself, since a still picture can't catch it. The fix rests on matching
    the Karve's material, which does not flicker.

### 2. Height and proportions (done)
- New tier defaults (`Depth` and `SheerRise`), and the heights each tier's largest ship gets, in metres from
  the water:

  | Tier | Depth | SheerRise | Keel | Deck | Top edge amidships | Bow top |
  |---|---|---|---|---|---|---|
  | Meadows | 1.0 | 0.4 | -0.46 | +0.20 | +0.70 | +1.10 |
  | Black Forest | 1.3 | 1.0 | -0.59 | +0.26 | +0.89 | +1.89 |
  | Swamp | 1.7 | 1.5 | -0.78 | +0.33 | +1.12 | +2.62 |
  | Mountain | 2.1 | 2.0 | -0.98 | +0.41 | +1.34 | +3.34 |
  | Plains | 2.5 | 2.7 | -1.20 | +0.48 | +1.54 | +4.24 |
  | Mistlands | 3.0 | 3.5 | -1.49 | +0.57 | +1.77 | +5.27 |
  | Ashlands | 3.7 | 4.5 | -1.95 | +0.68 | +2.04 | +6.54 |
  | Deep North | 4.6 | 6.0 | -2.60 | +0.83 | +2.30 | +8.30 |

  For comparison:
  - Karve: keel -0.47, floor +0.20, top edge +0.79, stems +2.7;
  - Longship: keel -0.89, floor +0.47, top edge +1.15, stems +3.9;
  - Drakkar: keel -3.04, floor +0.78, top edge +2.38, stems +8 to +10.

  The upper strake (step 3) adds the rest of the Drakkar's height.
- `SheerRise` now means what the tier file says it does: how far the top of the bow rises above the top edge
  amidships. 0.4 of it is reached along the keel and the rest in the bow; the stern rises a little less.
- The deck sits half the hull's depth up on a hull as deep as the Karve's, rising to two thirds on one as deep
  as the Drakkar's. Like the vanilla boats, how deep a ship floats comes from the hull's depth, not its
  weight: a third of the hull under water on a Karve-deep hull, half on a Drakkar-deep one. Weight against
  the hull's capacity still decides whether a build sinks.
- The float box now sits just under each ship's waterline instead of at the keel. `Ship` pushes up at its
  corners by how deep each is, and the vanilla boats keep theirs within 0.2 m of the water. Left at the keel,
  2 m down on a Deep North ship, the push would be many times stronger.
- **Config file:** no migration was written. 0.1.0 has not been released and no `ShipTiers.yaml` exists in any
  profile, so every file will be written with the new defaults. The `SheerRise` limit rose from 5 to 8.
- **Blueprint:** this step needed no new blueprint fields. The deck height, sheer and draft rules live in the
  code, so a ship launched in a test world before this step takes them on when it is rebuilt. Blueprint
  version 3 comes with the first step that adds fields.
- **Checked by:**
  - a test for every tier: the hull's depth is the tier's, taller than the tier below; the deck sits between
    half and two thirds up; a third to a half of the hull is under water; the deck is 0.15 to 0.9 m above
    the water; the bow rises exactly the tier's sheer;
  - the Meadows ship (small slipway) and the Deep North ship (Great Slipway) float upright within 4 cm of
    their waterline after launch;
  - the study lineup, measured beside the vanilla boats (table above);
  - every earlier test, in single player, on a dedicated server and with a listen host.

### 3. Upper strake piece (done)
- Each tier has an **upper strake** (`SB_Strake_<tier>`) on the hull tab:
  - it is its tier's segment length;
  - it snaps onto hull planking and is refused where there is none;
  - it carries the side straight on upward at the section's flare, so the side has no bend where they meet.
    The ribs, rail, bow, stern, colliders and water mask all follow the taller side. Where two tiers' strakes
    meet, the height blends from one strake's middle to the next.
- `StrakeHeight` is a new tier value (0.3 m for Meadows up to 0.8 m for Deep North, limit 0 - 2). Blueprints
  are now version 3, which stores it; older blueprints have no strakes and read as before.
- A strake counts as hull depth: the deck sits higher and the ship floats deeper, as a deeper hull would. The
  side above the deck therefore stays about as tall as the Drakkar's instead of becoming a wall. A tall strake
  on a shallow hull would lift the deck above the planking, so the deck never rises past 0.85 of the hull's
  depth.
- Once a ship has a strake, strakes must run its whole length: a gap is refused at launch. Strakes add weight
  and health and cost the tier's wood and a little reinforcement.
- The reference ship (`sb-test-build`) has strakes its whole length. Each tier's largest ship, in metres from
  the water:

  | Tier | Keel | Deck | Top edge amidships | Bow top |
  |---|---|---|---|---|
  | Meadows | -0.57 | +0.26 | +0.89 | +1.29 |
  | Black Forest | -0.76 | +0.33 | +1.12 | +2.12 |
  | Swamp | -1.01 | +0.43 | +1.39 | +2.89 |
  | Mountain | -1.23 | +0.50 | +1.59 | +3.59 |
  | Plains | -1.53 | +0.58 | +1.81 | +4.51 |
  | Mistlands | -1.93 | +0.68 | +2.04 | +5.54 |
  | Ashlands | -2.51 | +0.81 | +2.28 | +6.78 |
  | Deep North | -3.00 | +0.97 | +2.70 | +8.70 |

  For comparison, the Drakkar: keel -3.04, floor +0.78, top edge +2.38, stems +8 to +10.
- **Checked by:**
  - the side runs on without a bend, and the bow starts with the outline of the hull and strake it closes;
  - for every tier: the ship is the hull's depth plus the strake deep, its deck and waterline in the vanilla
    range, and without strakes the same hull is the hull's depth with a lower deck and a shallower draft;
  - a strake gap refuses launch; a strake snaps to the free span on the hull and is refused with no planking
    under it;
  - through the hammer: one strake taken off stops the launch, the preview finds that span, and placing a strake
    there lets the ship launch again;
  - the Deep North ship floats within 1 cm of its waterline off the Great Slipway, and in the study lineup;
  - every earlier test, in single player, on a dedicated server and with a listen host, now with strakes.

### 4. Hull detail (done)
- **Hull:** lapped planks. Each plank's lower edge stands 3.5 cm out over the top of the one below, except at the
  keel. Every piece of a ship has the same number of planks a side, so the plank lines run on from piece to
  piece and up the bow and stern. The count follows the tier of the keel amidships: 4 for Meadows up to 10 for
  Deep North. Upper strakes add 1 plank (up to 0.5 m high) or 2.
- **Inside and on top:**
  - a cap along the top edge, on the hull where no strake stands and on the strake where one does, with the
    rail sitting on it;
  - a keelson along the floor;
  - frames at each rib (the rib piece already drew them);
  - from Mountain up, a thwart across each rib at deck height, low enough to walk over and without a collider,
    and oar port covers along the top plank of each strake.
- **Bow and stern:** the stem runs from the keel's end up the tip to the top edge, and from the Black Forest up
  the tier's carving grows out of its top (step 6).
- **Reinforcement fittings** (`Fittings`) use each piece's own tier and its metal colour, which blueprints now
  store (version 4). The metal is the iron cooking grate's material, tinted; eitr and flametal also glow.

  | Reinforcement | Keel | Bow and stern | Mast | Rails |
  |---|---|---|---|---|
  | Resin | - | two rope lashings | two rope bindings | - |
  | Bronze nails | stud rows | stem cap | one band | studs |
  | Iron nails | shoe | cap and a band | two bands | studs |
  | Silver | shoe | cap and two bands | two bands and a truck | larger studs |
  | Black metal | shoe and straps | four straps | three bands | strip |
  | Eitr | shoe | glowing inlay | two glowing bands | glowing strip |
  | Flametal | shoe | three glowing bands | two glowing bands | glowing strip |
  | Bloodgold | shoe | cap and two bands | three bands | strip |

  The Eitr shoe is the tier's own metal colour rather than black metal: a second metal tint would need its own
  material slot for one piece. Rivet rows and resin seams are left to the textures (step 5).
- **Cost:** the Deep North reference ship went from 9,856 to 26,354 vertices and from 4 to 6 meshes (wood,
  timber, sail, metal, head and the water mask); the Drakkar has 17,734 in 18. Frame time with the ship filling
  the view did not change beyond noise (about 2 ms on the test machine either way). Colliders are unchanged.
- **Checked by:**
  - for every tier: the plank count rises with the tier, the planks stand out by the lap and no more, the keel
    has metal from Black Forest up, the bow has a head from Mountain up and never the stern, both stems rise
    above the top edge, the fittings are rope, metal or glowing as the table says, and the ship's pieces stay
    under 100,000 vertices;
  - the four heads and their material are found in the game;
  - the study run, which now shows every tier's ship off the lineup (side, quarter and bow) and a mixed-tier
    ship (Mountain hull, Ashlands bow, Swamp stern, Mistlands mast) on the Great Slipway, and logs each ship's
    vertex count and frame time;
  - every earlier test, in single player, on a dedicated server and with a listen host.

### 5. Textures (done)
- **What gets made** (`tools/TextureGen/make_textures.py`, drawn in code so the set can be made again):
  - per wood (7: the Black Forest and Plains tiers share fine wood), a planks texture with four strips, each
    2 m of one plank: two hull planks, the top plank under the gunwale and a deck board. Hull strips have the
    lap shadow at the top, a rounded lower edge, a rivet row (wooden pegs on Meadows resin ships) and a scarf
    joint; deck boards have tarred seams and nails;
  - per wood, a plain timber tile for frames, keel and stems;
  - one metal per reinforcement (7), with a glow map for eitr and flametal;
  - a shared rope texture;
  - each with a normal map.
- **Size:** the game's own textures are small (a wall plank 128 px, the Karve's whole hull 256 px, the
  Drakkar's whole ship 1024 px), so these are too: planks 256 px, timber 128 px, metal 64 px. A plank strip
  comes to about 128 px a metre, a little sharper than the game's boats. The whole set is about 1 MB.
- **Look:** weathered like the game's boats: streaky grain, faint stains, darker seams. Colours are near
  neutral and the tier's colour tints them, so ShipTiers.yaml still sets each tier's colour; they are drawn a
  little darker than white so a pale tier colour still reads as wood in sunlight. Ashlands hull planks carry the
  Drakkar's fish scales. Yggdrasil (Mistlands) is knotted all along, with the grain swirling round the knots, as
  the shoots it comes from are. Frostwood (Deep North) follows the game's Deep North timber: hard, close and
  straight grained, worn pale along the plank edges and in scuffs, with a pale top plank carrying a carved
  interlace band.
- **Tier colours:** matched against the game's own timber, photographed in the same daylight by the texture
  dump: Black Forest leans toward corewood's warm tan, Mountain is a paler corewood, Mistlands is Black Forest's
  depth with a golden hue, and Deep North is a dark honey brown like the game's Deep North beams.
- **Reference:** `ShipbuilderAutoTest` with `VALHEIM_TEST_SB_DUMP=1` saves the game's boat, wood and metal
  textures and logs their material settings; the sheet shows them beside ours. It also photographs the game's
  plain timber of each tier wood (fine wood, corewood, Yggdrasil, frostwood, ashwood) in daylight, with a panel
  of the matching tiers' planks beside it.
- **Your review:** `docs/plans/texture-sheet.png` shows every texture tinted and lit, before any goes into the
  game.
- **Into the game:**
  - the generator writes the PNGs into `Shipbuilder/Assets/Textures`, which the mod embeds; `ShipTextures` loads
    them at start-up (no Unity bundle: the set is small and needs no import settings);
  - `ShipMaterials` puts them on its copies of the plank, grate and sail materials, one per tier and colour;
    each tier takes the textures of the wood and reinforcement ShipTiers.yaml names for it;
  - each plank's coordinates on the texture run along its strip, with a different start per plank, so the grain
    runs along the planks and the joints do not line up. The start is hashed from the plank's number: a fixed
    step lined the joints, nails and stains up into diagonals that read as a woven pattern; deck boards are laid across the ship at fixed places so
    their seams carry on from piece to piece, and barrel staves are deck boards on end;
  - timber is a metre to a tile, metal a quarter metre and rope an eighth; masts have their grain running up.
- **Cost:** the Deep North reference ship went from 26,354 to 33,824 vertices (planks now have their own
  inner skin, so each stays on its strip, and the deck is laid in boards). Frame time with the ship filling the
  view did not change beyond noise. The textures add about 1 MB to the mod.
- **Checked by:**
  - for every tier: the 46 textures load, its planks, timber and fittings wear its wood's and reinforcement's
    textures, eitr and flametal glow only along their veins and cracks, and no plank, deck board or barrel
    stave triangle crosses from one strip of the planks texture into the next;
  - the study run, which now adds a close look at every tier's hull and deck, by day and by night, with the game
    camera placed for the shot rather than behind the player;
  - every earlier test, in single player, on a dedicated server and with a listen host.

### 6. Where the crew stands, trim and carving (done)
Measured against the vanilla boats with `VALHEIM_TEST_SB_ANATOMY=1`, which logs each boat's meshes, colliders,
seats and hold-fasts in its own frame and photographs our ships beside the Karve, Longship and Drakkar:
- the Drakkar's floor is flat amidships and rises up stairs into the bow and stern; walkways run along both
  sides about 1.4 m above the floor and a metre under the gunwale, on knees, with stairs up amidships;
- the Longship's and Drakkar's bows carry a hold-fast (`Chair`, "$ship_holdfast", animation `attach_dragon`,
  use distance 2 m): a player stands at the foot of the carved head and holds on;
- the helmsman sits on a raised stern deck on the Drakkar, 1.8 m above its floor; the game camera is not
  stopped by a ship's walls (its block mask leaves out the `vehicle` layer), follows 4 m behind by default and
  up to 16 m on a boat, level with the eyes about 1.8 m above the seat when looking at the horizon;
- the Drakkar's gunwale has a wide, pale cap with bronze fittings, the boldest line on the boat.

What changed:
- **Floor** (`ShipModel.FloorAt`): on a hull as shallow as the Karve's it stays flat; on one as deep as the
  Drakkar's it rises with the whole sheer, so the side stands as high above the floor at the ends of the keel as
  amidships. In the bow and stern (`HullMath.EndFloor`) it climbs on in 0.4 m treads with dark risers, as tall a
  share of the end's rise as the hull is tall but never steeper than 0.6, with a ramp collider under the treads,
  up to where the hull is under 0.7 m wide. Masts, barrels, the helm and the water mask stand on the floor.
- **Frames:** every 1.2 m up the inside between the ribs, from the floor to the top edge, and three or so up
  the inside of the bow and stern.
- **Walkway:** where the top edge stands more than 1.3 m above the floor (Mistlands up), a ledge of boards 1.05 m
  under the top edge, a fifth of the half-beam wide (0.6 to 1.1 m), on posts and knees from the floor, with a dark
  edge; where it is more than 0.42 m up, a bench along its front at half its height. Barrels stay in front of
  both.
- **Bow hold-fast:** the launched ship gets the vanilla hold-fast on its bow's neck: aim at the neck or head,
  take hold, and hang on standing on the top edge behind the post. Its use distance reaches the bow's top tread
  (about 3.4 m on Deep North), and letting go puts the player back on that tread.
- **Helm:** the launched ship moved the Karve's helm but not the seat it attaches the helmsman to, which stayed
  at the Karve's spot inside the hull; they now move together, with the speed display. The seat is as high as
  the camera needs to see over the whole hull behind it, at least 0.3 m clear, ignoring posts under a metre wide,
  since the camera can be zoomed out past the stern; when that is more than 0.15 m above the floor, the helm piece builds a planked platform on posts with
  stairs down ahead of it. The reference ships' seats rise from the floor on Meadows and Black Forest to about
  2.9 m above it on Deep North. At the default zoom the camera then sits just over the stern's top edge, as on the
  Drakkar, or behind its tip.
- **Trim** (new material, `MatKind.Trim`): the gunwale cap is the tier's timber in a paler tone of its wood,
  and grows with the ship's main tier (0.15 to 0.29 m wide); under it on the outside runs a dark wale, studded
  with metal from the Swamp up. It runs the whole top edge, up the bow and stern too.
- **Carving** (`Ornaments`, `Carvings`): the stem is one eight-sided timber from the keel's end along the hull's
  outline and up the tip to the top edge, as thick all the way as the carving's neck and never less than twice
  the keel, in the ship's wood colour; the tier's carving grows out of its top. A first stem was a row of
  keel-sized blocks that stepped out to the neck at the top. The Meadows ship is plain: its stem stops at the top
  edge, with its rope lashings and no carving or hold-fast. Every other tier has a bow and a stern carving,
  fourteen in all, made with AssetForge and kept in `ShipbuilderUnity/Assets/Shipbuilder/Bundle/Carvings`:
  - the sterns up to Mountain are scroll posts; the bows are heads (Black Forest bear, Swamp serpent, Mountain
    wolf, Plains boar, Mistlands long-jawed beast, Ashlands and Deep North dragons) and the other sterns are
    tails coiling into spirals.
  - A carving is as tall as a share of the top edge's height at the tip, from 0.3 on Black Forest to 0.52 on
    Deep North, a stern three quarters of that, so a bigger ship of a tier carries a bigger one. A neck thinner
    than the stem is widened to it, up to 1.6 times.
  - Each was modelled standing on a plinth. `Carvings` cuts it off and turns the carving so that its head, or
    the outer arc of a scroll's curl, faces outboard. Both come from a row per carving, measured by
    `tools/Carvings/measure.py` (which draws each carving with its cut line and outboard side) and checked by
    eye: a gradual taper or a plinthless neck fooled every rule tried for finding the plinth at load.
  - The neck is cut at the top edge and carries on below it as a skirt in its own colours, drawing in or
    flaring out from the neck's outline to the stem, so the carving grows out of the stem rather than standing
    on it. A first try stood each on a square collar sized to the neck, which looked like a pedestal: an
    S-curved neck cut on the slant is twice as long as it is wide. The skirt is 1.2 times as long as the neck's
    longer side differs from the stem, so it changes gently, and stops short enough to leave some stem below
    for the tier's cap and bands, which sit where the two meet.
  - `CarvingImport` keeps the meshes readable and the textures at 512 px, crunched (the fourteen add about
    4.1 MB to the bundle). The mod makes each material from the ship wood's shader with the carving's own colour
    and normal maps, tinted with the ship's wood colour like the hull.
  - Each colour map is made from the AssetForge paint by `tools/Carvings/match_wood.py`: the paint's wood
    becomes the tier's timber, near grey, so the tint makes the carving the same wood as its stem and hull; the
    carved shading stays, and parts painted another colour (bands, horns, eyes, inlay) keep a third of the
    difference.
  - Forge paint has no glow, so `tools/Carvings/glow_mask.py` picks the glowing colour out of a colour map into
    an emission map: the Mistlands blue inlay on both carvings. The Ashlands dragons are plain carved wood: a
    try at molten cracks drawn into a glow map read as lines, not wood.
  - To remake one: publish it from AssetForge, copy its `.fbx`, `Textures`, `asset.json`, `README.md` and
    `NOTICES.txt` into its folder, run `match_wood.py` (and `glow_mask.py` if it glows) on the published colour
    map, run `measure.py` on its `.glb` and update its row, and build the bundle.
- **Cost:** the Deep North reference ship went from 33,824 to 58,966 vertices (frames, walkway, treads, helm
  platform, trim and carving), and to 63,249 with the AssetForge carvings, about 3,800 for each, and the eight-sided stem. Colliders: the floor, walkways, benches, treads and helm platform are boxes on the
  launched ship, plus one box for the hold-fast.
- **Checked by:**
  - for every tier: the floor rises towards the ends with the sheer, a player on the bow's top tread is within
    reach of the hold-fast (Meadows has none, and its stems end at the top edge), the helmsman's eyes clear the
    stern, Mistlands and up have a walkway and lower tiers none, the trim runs along the strakes and up the bow,
    and the carving stands higher than the tier below's;
  - on the launched Deep North ship: a player climbs to the bow's top tread, takes hold of the carving and is put
    back on the tread when letting go; the helm's seat sits on the platform and, from it, the camera at its
    usual distance is above the stern; a player stands on the walkway with their eyes above the top edge;
  - the anatomy run's photos of the carving, inside, walkway, hold-fast and helm view, ours beside the vanilla
    boats (`docs/plans/step6-shots`);
  - every tier's bow and stern carving photographed from abeam and from outboard of its end, and the whole end
    from abeam, by the carving run (`CarvingSteps.cs`, started with
    `-Variables @{ VALHEIM_TEST_SB_CARVINGS = '1' }`): heads face ahead on the bow and aft on the stern, scrolls
    curl outboard, each neck grows out of its stem, the stem runs unbroken from the keel to the carving, and
    each carving is the same wood as its hull (`docs/plans/carving-shots`);
  - every earlier test.

### 6b. Masts and rigging (done)
- **How many:** a ship takes one mast for every `Length Per Mast` (12 m by default) of its length from tip to tip,
  up to three, and its masts stand at least half that apart. The largest Meadows to Mountain ships take one, the
  Plains, Mistlands and Ashlands ones two, and only the Deep North's 38 m ship three. Placement and launch both
  refuse a mast too many, and launch refuses masts that stand too close.
- **How big:** the vanilla boats' masts stand about 8 m on the Karve's 10 m hull, 10.4 m on the Longship's 21.5 m
  and 16 m on the Drakkar's 35 m, with a yard about 0.9 of that wide. A main mast is `5 + 0.31 × length` tall, up
  to its own tier's longest ship's, so a Meadows mast on a Deep North ship stays Meadows-sized. The main mast is
  the one nearest the keel's middle; a foremast ahead of it is 0.85 of its height with a squat, wide sail, a
  mizzen behind it 0.75 with a narrow, deep one, and both are a little slimmer.

  | Largest ship | Masts | Main mast | Main sail |
  |---|---|---|---|
  | Meadows 7.9 m | 1 | 7.4 m | 6.7 × 4.6 m |
  | Black Forest 11.2 m | 1 | 8.5 m | 7.6 × 5.2 m |
  | Swamp 17.9 m | 1 | 10.6 m | 9.5 × 6.5 m |
  | Mountain 19.7 m | 1 | 11.1 m | 10.0 × 6.9 m |
  | Plains 25.5 m | 2 | 12.9 m | 11.6 × 8.0 m |
  | Mistlands 24.3 m | 2 | 12.5 m | 11.3 × 7.8 m |
  | Ashlands 31.1 m | 2 | 14.6 m | 13.2 × 9.1 m |
  | Deep North 37.9 m | 3 | 16.7 m | 15.1 × 10.4 m |

- **Each tier's mast:**

  | Tier | Bands | Head | Crosstrees | Shrouds a side |
  |---|---|---|---|---|
  | Meadows | rope lashings | none | no | 1 |
  | Black Forest | one bronze | cap | no | 2 |
  | Swamp | two iron | cap | no | 2 |
  | Mountain | two silver | cap and vane | no | 3 |
  | Plains | three black metal | cap | yes | 3 |
  | Mistlands | two glowing eitr | glowing orb | yes | 3 |
  | Ashlands | two glowing flametal | spike | yes | 3 |
  | Deep North | three bloodgold | cap and vane | yes | 4 |

  A foremast or mizzen takes a plain cap, no crosstrees and one shroud a side fewer.
- **Rigging,** like the vanilla boats': shrouds from the masthead (or the crosstrees' ends) down to a cleat or
  a plate just outside the top edge behind the mast, a forestay from the foremost mast to the bow's stem, a stay
  from each mast's head to the next one's, and a backstay from the aftmost to the stern's. The standing rigging is
  part of the hull's mesh. Each yard has a brace from either end to the side behind it; on a launched ship the
  braces are stretched every frame after the turning yard, as the vanilla `LineAttach` ropes are.
- **Turning:** every sail on a ship turns by the Karve's mast object, as the vanilla sail does (square with the
  wind astern, about 67 degrees with it abeam, towards 90 close-hauled), so neighbouring sails stay parallel.
  Two parallel sails `d` apart are `d·cos(turn)` apart, so each stops turning while there is still room for the
  belly of the one behind: about 75 degrees on the Plains to Deep North ships.
- **Sailing:** the sail force adds up every sail's area; the top tiers already reach the cap with one sail, and
  the divisor was raised to keep one-masted ships about where they were with their larger sails.
- **Checked by:**
  - for every tier's largest ship: its mast count, the main mast tallest and as tall as its length sets, the
    Meadows mast about the Karve's and the Deep North's about the Drakkar's, no room for another, shrouds to both
    sides, stays to the bow and stern, both braces from the yard to the side, and the turn limit;
  - a Deep North ship with a fourth mast, or two masts too close, cannot launch, and a Meadows main mast on it
    stays Meadows-sized;
  - placing a second mast on the Meadows ship through the hammer is refused, saying why;
  - every launched ship has a turning sail and two braces for each sail;
  - the Deep North ship under sail close-hauled: the vanilla yard turns past the limit, its three sails stop at
    it, and the braces run from the yard ends to the sides;
  - in the two-player test the client sees the host's ship with its sail and both braces, and the same sail
    setting and sailing stats;
  - the rig photos (`docs/plans/rig-shots`): every tier's ship from abeam and on the bow quarter, its masthead
    and its shroud feet, taken by the carving run before each launch, and the Deep North ship close-hauled.
- **Known:** the sail cloth is the Karve's texture stretched over the whole sail, so up close it looks coarse on
  the largest sails.

### 7. Finish
- The study lineup with every tier's ship, against the targets.
- The full test suite: single player, dedicated server and listen host.
- README, changelog and architecture doc.
- The cleanup pass.

## Risks
- Taller, deeper hulls change floating and stability. Deep hulls with a high deck may roll more, so the float
  box and damping may need tuning per tier.
- A ship launched before this phase keeps its old shape until it is hauled out and relaunched, because the
  blueprint stores its tiers' shapes. That is by design.
- A carving missing from the bundle leaves its stem bare, with a warning in the log.
