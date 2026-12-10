# Shipbuilder architecture

## Context

Players build their own boats piece by piece, as in MSchmoecker's CustomShips (MIT licence), but in a way that works in multiplayer. CustomShips desyncs because:
- every piece keeps its own network object, and each client attaches it to a live, moving ship separately;
- the pieces' saved positions fall behind the ship, so other clients unload the deck and players get "left behind" (CustomShips issue #3).

Shipbuilder gives every ship two states:
1. **Building.** The ship is ordinary static build pieces on a **Slipway**, which multiplayer already handles.
2. **Sailing.** **Launch** bakes the build into one ship object with one network entry, like a vanilla longship. Its health, handling and hold come from the pieces. **Haul out** at the slipway (the slipway is also the drydock) turns the ship back into editable pieces.

The project is made from `JotunnTemplatePlugin` and laid out like `Eternal_Hall`. GUID `MidnightsFX.Shipbuilder`, and everyone must have the mod.

**Design decisions:**
- 8 biome tiers.
- All known tiers are always listed in the hammer.
- Troll Hide for the Swamp sail.
- Ships are built on a slipway and launched from it.
- Ships can be refitted only at a drydock, which is the slipway.

## Player-facing design

### Tiers
Each tier is a wood, a reinforcement and a sail cloth. Item names were checked against the game.

| Tier | Biome | Wood | Reinforcement | Sail cloth | Segment length | Default size limit (length × beam) |
|---|---|---|---|---|---|---|
| 0 | Meadows | Wood | Resin | LeatherScraps | 0.5 m | 8 × 3 m |
| 1 | Black Forest | FineWood | BronzeNails | DeerHide | 1 m | 12 × 4 m |
| 2 | Swamp | ElderBark | IronNails | TrollHide | 2 m | 18 × 5 m |
| 3 | Mountain | RoundLog (core wood) | Silver | JuteRed | 3 m | 22 × 6 m |
| 4 | Plains | FineWood | BlackMetal | LinenThread | 4 m | 26 × 7 m |
| 5 | Mistlands | YggdrasilWood | Eitr | JuteBlue | 6 m | 30 × 8 m |
| 6 | Ashlands | Blackwood (Ashwood) | FlametalNew | AskHide | 8 m | 34 × 9 m |
| 7 | Deep North | Frostwood (Timberwood) | Gold (Bloodgold) | SealHide | 10 m | 40 × 10 m |

- Bronze and iron use nails, as the vanilla Karve and Longship do.
- **Segment length:** each tier's lengthwise pieces (keel, hull, upper strake, deck and side rail) come in that tier's single length. Higher tiers build bigger ships with fewer pieces.
- **Hull profile:** each tier has a slightly different cross-section: bottom angle, bilge roundness, side flare and sheer rise. The tiers run from a flat, raft-like Meadows hull to the tall, flared Deep North hull, roughly in step with the vanilla Raft → Karve → Longship → Drakkar.
- **Colour:** each tier has its own colour: the wood tone and the tint of the metal fittings. A ship that mixes tiers shows it clearly.
- **Mixing tiers is allowed.** The generated hull blends between neighbouring ribs' profiles, so mixing tiers gives distinct designs. A ship's size limit comes from its lowest-tier keel segment.
- **Piece cap:** instead of a cap per tier, one global cap for performance (default 300 parts per ship).
- Every number, recipe, segment length, hull profile and stat lives in a server-synced `ShipTiers.yaml`, so you can tune it without a rebuild.

### Pieces
The piece set follows CustomShips, but every lengthwise piece uses its tier's segment length:
- a keel segment;
- a bow and a stern in the tier's profile;
- a rib in the tier's profile, in a few widths up to the tier's beam limit;
- hull skin and deck generated between neighbouring ribs;
- an upper strake that sits on the hull planking and carries the side on upward at the same flare, raising the rail, bow, stern and deck with it. Once a ship has one, strakes must run its whole length;
- side rail, mast, sail, helm/rudder and a cargo barrel (a ladder later).
- **Masts:** a ship takes one for every `Length Per Mast` (12 m by default) of its length, up to three, standing at least half that far apart; placement refuses another, and so does launch. The mast nearest the keel's middle is the main mast. Its height follows the ship's length as the vanilla boats' do (`Masts.HeightFor`: 8 m on the Karve's 10 m, 16 m on the Drakkar's 35 m), up to the height of its own tier's longest ship; a foremast is 0.85 and a mizzen 0.75 of the main mast, with a squatter and a narrower sail. A sail follows its mast's size; its own tier sets its colour, push and cost.

There is one set per tier. Hammer tabs: **Ship hull** (slipway, keels, bow, stern, ribs, hull, upper strakes, deck) and **Ship fittings** (mast, sails, helm, storage, add-ons), sorted by tier.
- **Size is limited by materials:** the lowest-tier keel segment sets the maximum length and beam. The slipway's hover text shows live stats: length and beam against the limit, pieces, health, load %, draft, masts against the allowance, sail area, Ashlands-ready, hold slots, and what still stops a launch.
- **Health pool:** the sum of each piece's health times its tier factor. The YAML is tuned so a build the size of a vanilla ship roughly matches that ship: Raft 300, Karve 500, Longship 1000, Drakkar 3000.
- **Handling:** comes from the build.
  - Sail power is the sum of every sail's area times its cloth tier, with diminishing returns, up to a cap the top tiers reach with one sail.
  - Steering comes from the helm's tier and the ship's length.
  - Sideways drag comes from the length-to-beam ratio.
  - How deep a ship floats comes from its hull's depth, as on the vanilla boats: about a third of a Karve-deep hull under water, half of a Drakkar-deep one. Weight against the hull's capacity only decides whether it sinks.
  - Launch is refused if the ship would sink.
- **Ashlands:** an all-tier-6+ hull ignores Ashlands water, like the Drakkar.

### Slipway, launch and haul-out
- **Slipway** comes in two sizes: a small one up to 14 m, all wood (log sleepers, ways, a cradle of crossbeams and keel blocks, built at a workbench), and the Great Slipway up to 42 m, on a buttressed stone bed with iron-strapped ways and a braced cradle (built at a stonecutter). Both run their ways on down a ramp past the water end.
  - Ship pieces only go on a slipway's centre line, snapped to the joints and ends the ship already has, and the preview shows each piece in the shape it will take there. Barrels are the exception: they stand anywhere on a deck, clear of the mast, the helm and each other. Other build pieces can't be placed inside the build box. (An outline of the box while holding a ship piece is still to do.)
  - The slipway is the crafting station for all ship pieces.
  - Pieces need no support and take no rain wear.
- **Launch** (hold E on the slipway) checks that:
  - the keel is one unbroken line closed by a bow and a stern, with ribs, a gap-free hull (and gap-free strakes if it has any) and one helm;
  - the ship is within the size limits and will float;
  - nobody is standing on the build;
  - no barrel is open;
  - the water ahead of the slipway is deep enough.

  The ship then slides into the water: it starts where it was built, slides along the cradle, tips over the slipway's water end onto the ramp, and drops into the water, where it rights itself and drifts to rest a few metres off the ramp.
- **Haul out** (at the slipway) works when the ship is stopped near the water end, nobody is aboard and the build box is empty. The ship turns back into its pieces on the slipway:
  - each piece keeps its builder;
  - each piece gets the ship's health fraction;
  - the cargo goes back into its barrels.
- **Repair and removal:**
  - A launched ship is repaired with the hammer near a workbench, like vanilla ships.
  - Deconstructing it with the hammer (nobody aboard) refunds everything into floating crates.
  - When it is destroyed at sea, a configurable share of its materials and all of its cargo float in crates, never as thousands of loose items.

### Storage
- **Tiered cargo barrels**, one per tier, grow like vanilla chests (4×2 up to 8×5, set in the tier file). On land and on a slipway they are normal chests. A crate piece, sharing the same hold, comes first in Phase 4.
- **On a launched ship** their slots add up to one shared **hold**, 8 wide, rounded up to whole rows. Every barrel on deck opens that same hold.
- The hold is capped by config (default 48 slots), because its contents travel with the moving ship's network data. Launch is refused when the barrels hold more than the hold can take.
- Launch moves the cargo stack by stack into the hold; haul-out moves it back into the barrels, and whatever they cannot take (after a config change) goes into a crate beside the slipway.

### Add-ons (ideas from LongshipUpgrades, placed as pieces while building)
- lantern that lights at night;
- awning plus brazier heat zone, which makes you Rested at sea with a bench;
- shield rail;
- figurehead trophy stand: a boss trophy gives its forsaken power while aboard;
- wisp torch that clears mist;
- oar benches for faster paddling;
- anchor;
- map table;
- deck turrets (last);
- sail and shield style switching.

## Technical architecture

**Network safety rules**, from checking the 1.0.31 decompile:
- Each time a network entry changes, the whole entry is re-sent (`ZDOMan.cs:1114`). A moving ship changes every tick, so only small data may live on the ship's entry.
- Entry IDs are reassigned on every world load. Never save one; use content hashes or our own IDs.
- An entry is only destroyed if you own it (`ZDOMan.cs:981`). A non-owner `ZNetScene.Destroy` makes the object respawn.
- A ship can have only one helm and one `Container`, because a second one registers duplicate RPCs and throws (`ZNetView.cs:275`).

### Geometry (`modules/Geometry`)
- **`ShipModel`** is a ship as a list of `PartRecord`s (piece, position along the keel and, for barrels, across the deck, builder, health share) in one frame: x across, y up from the keel top, z along the keel towards the bow. On a slipway z is the slipway's axis; in a launched ship and its blueprint z = 0 is midway between the tips.
- **`HullMath`** gives a tier's half cross-section (deadrise, chine, flare, rounded bilge, all with the same point count so sections loft into quads) and the bow and stern sections narrowing to the stem.
- **`PartBuilder`** makes every piece's meshes and box colliders from the model it is part of. Nothing is modelled: hull skin and deck follow the ribs on either side, blending their width and tier shape, so the slipway, the placement preview and the launched ship all get the same shape from the same pieces. A cross-section's outline (`ShipModel.Outline`) is the hull's profile plus, once a ship has upper strakes, one point carrying the side on upward at the same flare; ribs, rails, the bow and stern, colliders and the water mask all follow that outline, and an upper strake counts as hull depth for the deck and the waterline. The skin is lapped planks (each plank's lower edge stands 3.5 cm out over the one below), as many a side all along the ship (from 4 on a Meadows keel to 10 on a Deep North one) so the lines run on from piece to piece, with a cap along the top edge, a keelson, thwarts at deck height on Mountain ribs and up, and oar port covers on Mountain strakes and up. Each end's stem runs from the keel's end up the tip as one eight-sided timber, as thick as the carving it carries all the way, and the tier's carving (`Ornaments`, `Carvings`), a mesh made with AssetForge and shipped in the mod's asset bundle, is cut where it meets the stem and grows out of it. `Fittings` adds each piece's reinforcement by its own tier: rope lashings for resin, then bronze, iron and silver caps, bands, shoes and studs, black metal straps, glowing eitr and flametal bands and inlays, and bloodgold, and each tier's masthead (cap, weather vane, orb or spike), crosstrees and shroud count. `Masts` sizes the masts and sails and draws their rigging: shrouds from the masthead or the crosstrees down to plates or cleats on both sides behind the mast, stays from the foremost mast to the bow's stem, between mast heads, and from the aftmost to the stern's, and a brace from each end of the yard to the side behind it.
- **`ShipStats`** adds a build up: size against the weakest keel tier's limit, health, weight, capacity (slices every 0.25 m, up to 0.7 of the hull's depth), draft (`DraftOf`, from the hull's depth), sail area, Ashlands-ready, barrel slots and hold size, and every reason it cannot launch yet. Shared by the hover text, placement and the server's launch check.
- **`ShipMaterials`** tints copies of vanilla materials per tier (`wood_beam` planks for wood, the darker timbers and rope, the Karve's sail cloth for sails, the iron cooking grate's metal for fittings, lit from within for eitr and flametal; carvings take the wood's shader with their own grey colour maps, so the ship's wood colour tints them like the hull) and gives them the mod's own textures, which **`ShipTextures`** loads from the PNGs embedded in the mod (drawn by `tools/TextureGen`): planks, timber and metal per tier's wood and reinforcement, and rope. The plank copy takes the Karve material's moving-object settings (`_MoveableObject` on, world-space value noise and rain ripples off), which otherwise slide across a moving hull.

### Building state (`modules/Slipways`, `modules/Parts`)
- **`PartPrefabs`** builds both slipways and every tier's pieces in code at `OnVanillaPrefabsAvailable`, with recipes scaled by segment length, icons rendered with RenderManager, and `WearNTear` set so pieces need no support and take no rain wear. Both slipways carry a `CraftingStation` named `$sb_slipway`, the station every ship piece names; the Great Slipway (`SB_SlipwayGreat`) differs in its build box (42 × 12 × 18 m against 14 × 8 × 10 m), its recipe and station, and its look. `SlipwayGeometry` makes both looks in code: timber in the Meadows or core-wood texture, iron, and the vanilla stone wall's material carrying the mod's own stone texture (the wall's texture is an atlas, which cannot tile along a 42 m bed).
- **`ReferenceShip`** plans the largest ship of a tier that fits a slipway: `sb-test-build [tier]` lays it down and the tests check it.
- **`ShipPart`** is on every ship piece. It finds the slipway it stands on, and the slipway regenerates its meshes and colliders whenever the ship changes. Hovering or interacting with any piece goes to the slipway, except a barrel, which opens as the chest it is.
- **`Slipway`** keeps the pieces standing in its build box, rebuilds the model and stats when they change, shows the stats, and starts Launch (hold E) and Haul out (Shift + E).
- **`PlacementPatch`**: a postfix on `Player.UpdatePlacementGhost` aims at the slipway centre line closest to the camera ray, snaps the preview to where the piece may go (`Snap`, one rule per role; `SnapOnDeck` for barrels, which aims at the deck under the camera instead), regenerates the preview's shape and sets the placement status; a prefix on `TryPlacePiece` shows our reason; other pieces are refused inside a build box, a slipway with pieces on it cannot be removed, and neither can a launched ship with someone aboard (its hold `Container` makes vanilla skip `Ship.CanBeRemoved`).

### Launch and haul-out run on the server (`modules/Transactions`)
- The client checks water depth, since only it has the terrain loaded, then sends a routed RPC (`SB_Launch` with the slipway's ZDOID) to the server.
- The server reads the pieces from the world's data (prefab hashes, positions, creators, health), recomputes the stats, refuses if a barrel is open (`s_inUse`) or a player stands inside the ship's footprint (`ZNet.GetAllCharacterZDOS`), moves the barrels' cargo into a new hold inventory (`ShipCargo.Move`, refusing if it does not fit), then in one frame:
  1. stores the blueprint (`BlueprintStore.Ensure`);
  2. creates the ship ZDO where the ship stands on the slipway, with all data set first (`CreateNewZDO`, `SetPrefab`, persistent, prioritized, rotation, HasFields values including the hold's size, the hold's items, header, blueprint hash, and its `LaunchSlide`), owned by the launching player because ownership only moves on from an owner with a player nearby, which a dedicated server never has;
  3. takes ownership of each piece and destroys it.

  A short cooldown per slipway covers the frame before destroyed ZDOs leave the server's lists, so two players pressing Launch together still get one ship.
- **Haul out** (`SB_HaulOut`) checks the ship is slow, near the water end, empty, its hold closed, no longer than the slipway and the build box is empty; recreates the piece ZDOs from the blueprint with their builders and the ship's health share; moves the hold into the new barrels' `s_items`, spilling the rest into `CargoCrate` ZDOs beside the slipway (`ShipCargo.SpillIntoCrates`); and destroys the ship.

### Blueprint storage (`modules/Blueprints`)
- **`Blueprint`**: version, the `TierShape` of every tier used (so a launched ship keeps its shape when the YAML changes), a builder table, and parts as (prefab hash, x and z rounded to mm, builder index), sorted so the bytes are canonical. Version 2 added x, version 3 each tier's strake height and version 4 its metal colour; older versions still read, version 1 with every piece on the centre line. Named by its **`XxHash64`**.
- Stored in a stationary, persistent `SB_Blueprint` ZDO (a registered empty prefab: objects with an unknown prefab are deleted on load). The ship's ZDO holds only the hash.
- **`BlueprintStore`** (server) indexes blueprints by hash, rebuilt with `GetAllZDOsWithPrefabIterative` when the world loads. It listens to `ZDOMan.m_onZDODestroyed`, which the server hears for every destroyed object, and drops a blueprint once no ship uses it, whether the ship was hauled out, wrecked or taken apart.
- **`BlueprintClient`** looks in memory, then the disk cache (`BepInEx/cache/Shipbuilder`), then the store on a server, then asks the server through a Jotunn CustomRPC; it checks the hash before caching. A postfix on `ZNetScene.IsAreaReady` holds a spawn or teleport while a ship within 64 m waits for its blueprint, for up to 20 s.

### Launched ship (`modules/Ships`)
- **One prefab, `SB_Ship`**, cloned from the Karve and stripped of its hull, mast, chest, ladder, seats and rudder: it keeps the Karve's water physics, wake, sounds, helm and onboard trigger. A new empty mast object stands in for `Ship.UpdateSail`.
- **`ShipHeader`** (in the ZDO, small because a moving ship's ZDO is re-sent every change): length, beam, draft, depth, mass, helm and mast positions, and a rough deck box. `ShipFields` turns the stats into vanilla `Ship` and `WearNTear` field values, written as HasFields at launch so every client that becomes owner simulates the same ship.
- **`BakedShip`** fits the Karve's float box (raised to just under the waterline, where vanilla's float boxes sit: `Ship` pushes up at its corners by how deep each is), trigger, helm and wake to the header and lays a rough deck at once; when the blueprint arrives it builds the hull with `PartBuilder` (meshes combined per material and colour) and coarse colliders (a keel box and at most 12 slices, on layer `vehicle`). Sails turn with the mast object and furl towards their yard with the speed setting; on a ship with several masts every sail turns alike, so neighbouring sails stay parallel, and each stops turning while there is still room between them for the belly of the one behind (`Masts.Turn`). Each brace is a unit rope stretched every frame from its yard's end to the side, as the vanilla boats' `LineAttach` ropes are. A **water mask** (`sb_watermask`) is generated from the hull sections: an upward-facing sheet across the opening from stern tip to bow tip, just under the top edge and at most 0.6 m above the deck, with the material and layer of the Karve's own mask (`Custom/WaterMask`, which marks a stencil the water skips). Being one-sided, it must stay below the camera of anyone on deck, as the vanilla masks do.
- **`LaunchSlide`** (`sb_slide` in the ZDO until the slide is over) is the path from the cradle to the launch point, sampled in the slipway's frame and timed on the world clock (`ZNet.GetTimeSeconds`), so every machine agrees where the ship is meant to be. The owner holds the body kinematic and moves it along the path; everyone else follows through `ZSyncTransform`. A prefix skips `Ship.CustomFixedUpdate` while the ship slides, so the Karve's water forces and controls wait until it is in. At the end the owner lets the body go with a drift, and clears the key. A new owner carries on mid-slide, and one that first sees the ship after its slide ended puts it at the launch point. Every machine plays the Karve's water-impact effect as the bow and then the middle go in.
- **`ShipWreck`**: a prefix on `WearNTear.Destroy` fills the ship's `Piece.m_resources` from its blueprint just before vanilla `DropResources` runs: everything when the call comes through `RPC_Remove` (the hammer), `WreckRefundShare` otherwise. The Karve's loot crate collects the items, so a ship leaves a few floating crates. The Karve's breakup effect (Karve-shaped planks) is swapped for a wood piece's sawdust. The ship's ZDO carries `s_creator` (whoever built most of it) because vanilla gives back a third for pieces nobody built.
- **Ashlands:** `ShipStats.AshlandsReady` (keel, hull, bow and stern all from tiers marked `AshlandsReady`) is written into `Ship.m_ashlandsReady`, which skips the Ashlands water damage, and `WearNTear.m_ashDamageImmune`.
- **Hold:** `ShipPrefab` adds one child `Container` (`sb_hold`) with `m_rootObjectOverride` set to the ship, so its items live in the ship's ZDO; its size comes from HasFields written at launch. `BakedShip` gives each barrel a box collider with a **`HoldProxy`**, which moves the hold to that barrel before opening it, because the inventory window closes when its container is more than a few metres away. Opening the hold hands the ship's ZDO to the opener, as the Karve's chest does. When the ship breaks, vanilla `Container.OnDestroyed` drops the hold into `CargoCrate`s next to the material crates.
- Later phase: add-ons with one dispatcher RPC and their triggers on a nested kinematic Rigidbody (`Ship.OnTriggerEnter` counts every child trigger).

### Project layout
- **From the template:** `JotunnTemplatePlugin\scripts\RenameSolution.ps1`, then copy `Eternal_Hall`'s layout and the mod-tools csproj block (`AesirLineage\AesirLineage\AesirLineage.csproj` lines 126–165).
- **Repo root:**
  - `Shipbuilder.sln`, `Directory.Build.props`, `DoPrebuild.props`, `Environment.props.example`, `release.yml` (`extends: jotunn`, `assembly: Shipbuilder`), `LICENSE`, `README.md` (a link to `Package/README.md`)
  - `docs/plans/architecture.md`, `tools/ShipbuilderAutoTest/`
  - `ShipbuilderUnity/` (Unity 6000.0.75f1, bundle builder copied from `Clans\ClansUnity\Assets\Editor\ClansBundleBuilder.cs`, bundle embedded as a resource)
- **`Shipbuilder/Shipbuilder/`:**
  - `Shipbuilder.cs`
  - `Common/` (copied: ValConfig, Config, Terminal, LocalizationLoader, JotunnPieces)
  - `modules/{Tiers,Geometry,Parts,Slipways,Blueprints,Transactions,Ships}`, later `Addons`
  - `Localizations/English.json`
  - `Package/{manifest.json, CHANGELOG.md (bare **x.y.z** + short bullets), README.md, icon.png}`
- **Assets:**
  - Ship pieces are generated in code from the tier shapes, with tinted vanilla materials. The only modelled meshes are the bow and stern carvings, made with AssetForge and shipped in the mod's asset bundle.
  - Icons are rendered at runtime with Jotunn's RenderManager.
  - gdres has nothing modular that fits: the pirate ship parts are Unreal-only and the KitBash ships are whole hulls. Add-on props will be searched in gdres first, then AssetForge.
- **Console commands:** `sb-tiers` lists the tiers in use, `sb-stats` the stats of the nearest slipway's ship, and `sb-ships` (server) the launched ships and stored blueprints; the cheats `sb-test-build [tier]`, `sb-launch` and `sb-haulout` build a tier's reference ship on the nearest slipway, launch it and haul it out. Later `sb-gc` drops blueprints no ship uses.

## Phases
Each phase ends with a build and an in-game test.

0. **Scaffold:**
   - the project from the template;
   - the copied `Common/`;
   - `TierRegistry` with the YAML;
   - an empty Unity project with the bundle builder;
   - the `ShipbuilderAuto` test profile and test plugin running a smoke step.
1. **Meadows proof:**
   - pieces: small slipway and the tier 0 set (0.5 m keel segment, bow, stern, ribs, generated hull and deck, side rail, helm, mast and sail);
   - placement rules and hover stats;
   - blueprint, launch, launched ship, sailing, haul-out;
   - multiplayer test on a dedicated server and with a listen host.
2. **All 8 tiers:**
   - each tier's segment length (0.5 to 10 m), hull profile and colour;
   - blending between tiers on a mixed ship;
   - size limits and the global piece cap;
   - Great Slipway;
   - Ashlands immunity;
   - wreck crates and full-refund deconstruction.
3. **Storage:** tiered barrels, shared hold, hold proxies, cargo handling at launch and haul-out (crates moved to Phase 4).
3.5. **How the ships look** (`docs/plans/ship-looks.md`): the flicker fix, a water mask, taller hulls and an upper strake, hull detail and metal fittings per tier, and a new texture set.
4. **Add-ons:** in order crates (a second storage piece, sharing the hold like barrels), lantern, awning and heat, shields, figurehead, wisp torch, oars, anchor, map table, turrets, styles.
5. **Polish:**
   - launch slide animation;
   - cloth sails;
   - collider and mesh optimisation;
   - admin cleanup command;
   - blueprint format migration;
   - README and changelog.

## Verification
- **Build:** `dotnet build Shipbuilder\Shipbuilder.csproj -c Debug` (mod-tools deploys to Gale `Modtest`). For a compile check without deploying, add `-p:ModTools=mod-tools-absent -p:UNITY_FOLDER=<missing> -p:OutputPath=<scratch>`. The bundle builds headless through Unity `-batchmode -executeMethod`. Release builds are only made when publishing.
- **Pure logic:** stats, blueprint serialisation and hash round-trips are checked by test plugin steps on known inputs.
- **In game:** `Start-ValheimTest.ps1 -TestProfile ShipbuilderAuto` (the command is in `tools/ShipbuilderAutoTest/ShipbuilderAutoTest.csproj`). Read `summary.txt`, the screenshots and the errors.
  - **Single player** (`ShipSteps.cs`, `TierSteps.cs`): tiers, geometry and blueprint checks on known inputs; every tier's largest ship (limits, beam, health rising with the tier, its masts, their heights and rigging, recipes, hammer); mixed-tier blending and limits and the piece cap; then slipway → `sb-test-build` → a rib, an upper strake and a barrel placed through the hammer → a second mast refused on the short Meadows ship → cargo loaded into the barrels, launch refused while one is open → launch, the ship sliding from where it was built over the slipway's end and down into the water to float level at its launch point, photographed from beside the slipway on every launch (`docs/plans/slipway-shots`) → the hold carries the cargo and opens from a barrel → sail (with the wind set behind the ship: a headwind stops a vanilla sail too) → haul out, the cargo back in the barrels → relaunch, Ashlands water hurts it, wreck it (crates hold the configured share and all the cargo, the blueprint goes) → Great Slipway, its hold at the cap → `sb-test-build DeepNorth` → launch, Ashlands water does not hurt it, under full sail with the wind astern its three sails turn as far as each other allow and the braces follow → take it apart (refused with someone aboard; crates hold everything).
  - **`-Dedicated windows -Players 2`** and **`-Players 2`** (listen host), `MpSteps.cs`:
    1. the first player builds the ship and loads its barrels; the second compares the hash of the part list and sees the cargo;
    2. launch is refused while the second player stands on the build; then both press Launch, and every part is gone with exactly one ship and one blueprint left (the server checks);
    3. the first player takes the helm and sails 20 s; the second's copy is within 5 m with the same speed setting and stats;
    4. owner handoff: the second player boards, the first leaves, and the ship moves to the second;
    5. both see the cargo in the hold; the first player boards, opens the hold from a barrel (which hands them the ship) and adds to it; the second sees it and gets the ship back once the first steps off;
    6. the second player hauls the ship out: the first sees the same parts with their builders and the cargo back in the barrels, and the server drops the ship and the blueprint;
    7. the first player relaunches and owns the ship, the second sinks it: both see the crates with the wreck's share and all the cargo, and the server drops the blueprint;
    8. still to add: hauling out a moving ship;
    9. the logs show no exceptions, no "Double ZNetview", and no "not used when creating object".
- If a run's clients fail with `ErrorConnectFailed`, Windows Firewall is waiting for that slot to be allowed.

## Assumptions to tune later
- Size limits, health and stat numbers are starting values in the YAML.
- It is not yet known whether Deep North seas hurt ships the way Ashlands water does; if they do, tier 7 resists it.
- Cloth (MagicaCloth) sails and the launch slide are deliberately left for Phase 5.
