<!-- README schema v3 -->
<!-- README schema v3.1 -->
<!-- README schema v4 -->
# 🌐 Wonderland

![ᚹ WONDERLAND · THE SERVER DOES THE WORK](https://img.shields.io/badge/WONDERLAND-THE_SERVER_DOES_THE_WORK-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNEwzIDciIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2UxY2I4OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)
![VERSION · 1.13.4](https://img.shields.io/badge/VERSION-1.13.4-8b1e1e?style=for-the-badge&labelColor=1b1b1b)
![SERVER-SIDE ONLY · PLAYERS STAY VANILLA](https://img.shields.io/badge/SERVER--SIDE_ONLY-PLAYERS_STAY_VANILLA-1f4e79?style=for-the-badge&labelColor=1b1b1b)

| 🧲 **Vacuum** | 📐 **×2 rows** | 👑 **Ledger** | 🚪 **Vanilla only** |
|:-:|:-:|:-:|:-:|
| loot finds its chest | deeper chests, on vanilla | gear follows the bosses | modded clients kept out |

> *"The world levels up when the boss falls, and the head is hung on the stones. That is our ledger."*

### Install it once, on the server. Nobody who connects installs a thing.

Chests that fill themselves and grow twice as deep, fires and smelters that feed themselves, loot that floats, a starter kit and a boat for every new Viking, and buildings that never rot — on Steam, Xbox, PlayFab and full crossplay parties alike, every player on a completely vanilla game.

And it governs: a progression ledger tied to the world's own boss kills, a vanilla-only door, guards on terrain, equipment and chests, and a Discord channel that knows what the server is doing. It works on the world's raw saved data rather than live game objects, which is what lets all of it run on a real headless server.

---

![ᛞ NEW IN 1.13.4 · ONE WALK INSTEAD OF EIGHTY](https://img.shields.io/badge/NEW_IN_1.13.4-ONE_WALK_INSTEAD_OF_EIGHTY-8b1e1e?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAyVjEyTDkgMlYxMkwxIDIiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2JmODM4MyIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

**On a big world the server no longer spends its spare time looking for smelters, fires and chests.** Nothing to set up, and no setting changes.

| When | Before | Now |
|---|---|---|
| **your world is big**, with or without players on | to find them, the server walked over every object of the world once for each kind of fire, smelter and chest. On our own large server, with nobody on, that took nearly 5 ms of every frame | one walk finds all kinds at once: about 1 ms. What is found has not changed |
| **a smelter or chest stands where nobody is** | on a world that large the search never got through in time, so it waited longer than your settings say | it gets its turn as often as you set it. Smelters beside a Keeper Stone are still fed while nobody is on |

Coming from 1.13.2 or older? You also get 1.13.3: the search for ships around every player, and for things nearby, costs the server far less. Coming from 1.13.1 or older? Rain on a big base no longer stalls the server once a minute, and harvesting a dense field no longer hitches.

---

![ᚾ BEFORE YOU INSTALL · READ THIS](https://img.shields.io/badge/BEFORE_YOU_INSTALL-READ_THIS-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzTTIgNUw4IDkiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2Q3YmM3OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

| | If… | Then… |
|---|---|---|
| 🖥️ | you run a **dedicated server** | install it there, and only there. Players need nothing. |
| 🛑 | your players run **client mods** | by default Wonderland keeps the server vanilla-only: modded clients are kicked, and so are bulk-planting and terrain-editing tools. Admins on `adminlist.txt` are exempt. `ModEnforcementEnabled` turns the door check off. |
| 👑 | players bring **gear from another world** | gear ahead of this world's boss kills is logged to the security log; kicking for it is optional (`EquipmentGuardKick`), after a warning that names the item and gives the player time to take it off. Admins are exempt. |
| 🌐 | you run **crossplay** | a player cap above 10 helps Steam-direct joins only — PlayFab itself still stops at 10. |
| 🌸 | you switch on **Alice crafting** | the server cannot see inside a player's game, so it takes the paired client's word that a craft happened. `AliceLinkCrafting` and `AliceLinkBuildFromChests` flip live. |
| ⬆️ | you **update from 1.13.0 or older** | your config file keeps its saved values, so `AliceLinkCraftCheated` stays off until you set it to `true` yourself; new config files have it on. |
| 🎒 | you set `PlayerBagRows` above 4 | it cannot be undone for a character that has joined with Alice: the rows are theirs from then on. |
| ↪ | stations were switched off **by emote on an older build** | switch them off again — the old file cannot be matched to anything. |

---

![ᛏ I · THE PROGRESSION LEDGER](https://img.shields.io/badge/I-THE_PROGRESSION_LEDGER-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTEgNUw1IDFMOSA1IiBmaWxsPSJub25lIiBzdHJva2U9IiNlMWNiODgiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**The world levels up when a boss falls. Gear from further along is caught.**

| World state | Tier | Unlocks |
|---|---|---|
| **Day one** | `BlackForest` | every raw drop from any biome, bronze gear, troll hide, root armour, chitin, everything from the cauldron |
| **The Elder** slain | `Swamp` | iron armour and weapons, banded shield, huntsman bow, iron pickaxe, iron nails |
| **Bonemass** slain | `Mountain` | silver weapons, wolf armour, drake helm, Frostner, fang spear, lox cape |
| **Moder** slain | `Plains` | black metal weapons and shields, padded armour, Porcupine, linen, bread and every windmill and oven food |
| **Yagluth** slain | `Mistlands` | carapace gear, every eitr staff and robe, Krom, Mistwalker, feather cape, refined eitr |
| **The Queen** slain | `Ashlands` | flametal weapons and armour, the Ashlands sets and staves |
| **Fader** slain | `DeepNorth` | everything — bloodgold gear and every Frost Foundry cast |

<details>
<summary>📖 <b>Read the saga</b> — how the ledger reads the world, and how it catches gear</summary>

**The record is the game's own.** When a boss falls and its trophy is hung at the sacrificial stones, the server registers a permanent world key (`defeated_gdking`, `defeated_bonemass` and so on). Wonderland reads those keys live. The baseline is the Black Forest tier; Eikthyr is not part of the gating.

**Live unlock, no false alarms.** The instant a boss dies anywhere in the world, the tier steps up, the milestone is proclaimed on the server and on Discord, and every player's warnings are cleared, so someone crafting their new gear is never flagged for it.

**No guessing from names.** At world start Wonderland reads the game's own recipes, smelter and cooking conversions and station build costs. An item's tier is the highest boss-gated ingredient or station anywhere in its crafting chain: The Elder opens the crypts and so iron, Bonemass leads to silver, Moder's tear builds the artisan table and everything after it, the Mistlands stations gate Mistlands gear, flametal gates the Ashlands.

**Raw drops are free.** Scrap, ore you cannot smelt yet, pelts, needles, barley, flax, mushrooms, sap, black marble, yggdrasil wood and trophies are never gated, whatever biome they came from. The derived table is written every boot to `BepInEx/config/Wonderland.ProgressionTiers.txt`, one line per item with its tier and the reason. Pin any item to a different tier, or free it, with `ProgressionItemExemptions` (`Prefab:Tier` or just `Prefab`) — live, no restart.

**Two enforcers.** **Equipment surveillance** watches what each player wears — weapons, shields, armour, capes, staves and robes — for cheat items, impossible upgrade levels (gear legitimately climbed past its cap at the game's upgrader stations is recognised) and gear above the world's tier; it logs to the security log once per equip, and can kick (`EquipmentGuardKick`) after a countdown banner that names the item; the time adds up over every flagged item worn (`EquipmentGuardKickGraceSeconds`). The **container sweep** checks player-built chests for smuggled gear and cheat items, and can remove them (`ItemIntegritySweepCorrect`). A player's own bag never reaches the server, so there is nothing there to check.

**After a game update the guards wait for Wonderland.** The terrain guard, equipment surveillance and the container sweep run only on the Valheim builds this version was checked against; on a newer game they pause (a warning says so at world start) until Wonderland is updated, so a changed game format can never turn into false kicks or removed items. `GuardsAcceptUnverifiedBuild` overrides it.

**Admins can watch it happen.** Point `SecurityWebhookUrl` at a private admins-only Discord channel and every security-log entry is posted there as it happens, kept apart from the public world feed and held to a sane rate.

**Admins are 100% exempt** (`EquipmentGuardAdminBypass`) — an admin on `adminlist.txt` can wield, wear, spawn or store whatever they want.

</details>

---

![ᚱ II · ITEMS FIND THEIR WAY HOME](https://img.shields.io/badge/II-ITEMS_FIND_THEIR_WAY_HOME-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNEwzIDdMOCAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**Nothing on the ground stays on the ground, and nothing is ever lost.**

| | |
|---|---|
| 🧲 **The vacuum** | chests, carts and moored ships pull in matching items from the ground within a couple of seconds — a chest only tops up what it already holds |
| 🥕 **Pick one, the rest follow** | press E on one berry bush, mushroom or carrot and every ripe one of that type nearby is harvested, straight into the chest beside it |
| 🌊 **Everything floats** | ores, metals, scrap, tools, weapons, armour, trophies and serpent scales bob on the surface instead of sinking |
| 🗂️ **Background sort** | partial stacks of the same item merge across a base's chests |
| 📦 **Never lost** | anything a chest cannot hold goes to a chest next door, or to a server-side cache, and flows back when there is room |

<details>
<summary>📖 <b>Read the saga</b> — what the vacuum leaves alone, and how the cache works</summary>

**What you reach for stays yours.** A chest claims a stack for a moment before taking it and steps aside the instant a player asks for it, so a pickup and a vacuum never both win. Swimming fish, a feast on the table and an egg warming by the fire are never touched; neither are ore, tar or dungeon loot by the harvest. With Away from Home 1.0.19 the Keeper Stone's store is vacuumed like a chest, while the servings it puts down stay on the ground. Exclusion lists keep it out of any container or item you choose. A splash and a sound — the game's own fermenter effect — play at the chest on a pull, visible to everyone; `VacuumEffectEnabled` switches it off.

**Floating is genuinely server-side.** Vanilla players see items bob on the water and pick them up while swimming or sailing past. Items on a bank or shore are checked against the ground, so nothing on land is lifted into the air.

**The sort is gentle.** It only merges partial stacks; a whole stack is never touched, and nothing moves while someone is looking at it.

**The cache.** Wonderland never boosts stack sizes — a vanilla game clamps every stack to its own maximum the moment it loads a chest, so a boost would only put the excess at risk. Anything a chest could not hold goes to a sibling chest nearby, or to `Wonderland.Cache.<WorldName>.dat` if they are all full, and drains back as soon as there is space. Lost something to it? Stand where you want it and use the `/comehere` emote.

</details>

---

![ᚲ III · DEEPER CHESTS, FED FIRES](https://img.shields.io/badge/III-DEEPER_CHESTS%2C_FED_FIRES-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNOCAyTDMgN0w4IDEyIiBmaWxsPSJub25lIiBzdHJva2U9IiNlMWNiODgiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**Twice the rows in every chest, and stations that feed themselves.**

| | |
|---|---|
| 📐 **More rows** | every player-built container is doubled by default — a wood chest from 2 rows to 4, a reinforced chest from 4 to 8, up to 32 — on vanilla clients |
| ⛵ **Ship holds too** | Karve, longship and the Ashlands drakkar grow like a chest |
| 🔥 **Production supply** | fireplaces, hearths, torches, smelters and kilns load themselves from the chests around them — fuel and ore tracked separately, so a smelter never idles on a full coal bin |
| 🧱 **A reserve floor** | a chest is never drained below it; a kiln only gets the wood you allow |
| 🤲 **Hand-feeding still works** | Wonderland never takes a station away from the player using it |

<details>
<summary>📖 <b>Read the saga</b> — how a vanilla game shows a bigger chest</summary>

**The mechanism is vanilla's own.** A vanilla game accepts item rows beyond a chest's grid when it loads the chest from the server, resizes the grid to fit, and the panel scrolls. The server only keeps one stack parked in the last row so the game keeps drawing it — a pure position move that can never add, remove or resize a stack. The vacuum, the supply and the sort all use the grown rows.

**Width and stack sizes stay vanilla**: a vanilla game refuses extra columns and clamps stacks on load. Tombstones, treasure and dungeon chests, cargo crates and every other world-spawned container keep their vanilla size; add any player-built prefab you want left alone to the exclusion list.

**Ships and carts.** A floating hull is simulated by whoever is nearest it, so rather than write over that player's game, Wonderland borrows the hull the way a second player opens someone else's chest, parks the extra rows and hands it straight back — a tenth of a second. A ship under sail is left alone until it stops: rows, vacuum and sort all pause while it is steered or underway.

**Supply works with nobody online**, and the stations you leave behind through a portal keep working while you are away. Any station can be switched off with an emote (see The Toolbox).

**Bees where the game says no.** The test "do bees like this biome" runs in each player's own game, and a server cannot change it there. So the server does the hive's work itself: at the hive's own speed and up to its own cap, it puts the honey straight into the hive, and players take it out as always. Without Alice an **empty** hive there still says the bees don't like the biome and shows no bees, and the server cannot see roofs, so the open-space rule is not applied. With Alice the hive is completely normal. Both sides count on the hive's own clock, so the same time is never paid twice. AzuMiscPatches' honey settings are followed.

</details>

---

![ᛒ IV · A KINDER WORLD](https://img.shields.io/badge/IV-A_KINDER_WORLD-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxVjEzTTMgMUw4IDRMMyA3TDggMTBMMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**A boat on day one, buildings that never rot, and nights that stay in their biome.**

| | |
|---|---|
| 🎁 **Starter grant** | every new character gets a one-time kit and a labelled boat, sited in open water facing the sea, with a map pin |
| 🏚️ **Structure upkeep** | player-built pieces are put back to full health — and the heal holds; with the repair hold on, not while they are under attack |
| ⛵ **Boat upkeep** | a damaged raft, karve, longship or drakkar is repaired on its own schedule — moored, under sail, or under a serpent |
| ⚔️ **Raids** | chosen high-tier raids never trigger in chosen biomes (Meadows and Black Forest by default) |
| 🌙 **Night spawns** | hostile night spawns from a list are stopped, whether a player's game or the server spawned them — the Seeker, Charred and Fenring families by default, plus drakes and other higher-tier hostiles kept out of the Meadows and Black Forest (`Hatchling:Meadows|BlackForest` scopes an entry to its own biomes) |
| 🚫 **Fulings stay home** | a second list works day and night: Fulings never spawn in the Meadows or Black Forest — not from a raid next door, not on a biome border, not from a camp on the Plains' edge — and the Plains keep every one of theirs |
| 🐝 **Bees anywhere** | `BeehivesAnywhere` (off by default) lets hives make honey in biomes the game refuses, for every player; `BeehiveBiomes` says where: `All`, or a list |
| 👥 **Player cap** | raise or lower vanilla's 10-player limit — the server browser shows your cap too |

<details>
<summary>📖 <b>Read the saga</b> — how each of these holds</summary>

**The starter grant happens once per world.** The record is a world key per character, saved inside the world file, so it survives reconnects, restarts and backup restores. Kit contents, hull type and how far to search for water are all settings.

**Upkeep is a correction pass**, not a patch on the decay tick (which belongs to the player's game and could never fire reliably on a dedicated server). A fast pass runs round every connected player — the only ground that can have decayed — and a slow sweep covers the whole map. Both work within `SweepBudgetMs` of any one frame and go on in the next, so a downpour on a large base is repaired in the background. Each repair goes through the game's own repair message to the owning game, so the full health sticks after the next hit. World-generated ruins are left alone by default. With `StructureUpkeepQuietSeconds` above 0 the pass skips any piece or boat that lost health within that many seconds, so a raid's damage adds up; the server sees every loss as it arrives from the piece's owner, a hit from that owner included. Boats run on their own loop: one near a player is repaired through that player's game, one nobody is near is written by the server. Set the interval short for boats that are hard to sink, long for boats that merely do not rot, or switch it off.

**Spawns are server decisions.** A creature is blocked only when its name **and** its biome are both on their lists. The defaults cover Meadows and Black Forest (draugr, draugr elite, wraith, abomination, deathsquito, blobs, stone golem) and the full Seeker, Charred and Fenring families in their own biomes — every prefab name checked against a live game data dump. A second list, `AlwaysBlockedCreatures`, holds the creatures that must stay out by day as well: the Fuling family by default. Borders are judged generously — a spot counts as Meadows when the map says so *or* when the game's own spawn rule does, which reaches about a zone past the line. It stops spawns, not legs: a Fuling born in the Plains can still chase you across the border. And it keeps watch: every few minutes the log names any Fuling standing where it should not be and how it got there — a night pack, a raid, or a wanderer — without touching it.

**Crossplay lobby guard.** A crossplay server can come up registered but invisible — no join code, no server list — when PlayFab forgets who owned the previous run's lobby. Wonderland catches that reply and takes the game's own regenerate-the-code path, so the server comes up findable every time. `CrossplayLobbyGuardEnabled` turns it off; it does nothing on a Steam-only server.

</details>

---

![ᛊ V · RATES AND BLESSINGS](https://img.shields.io/badge/V-RATES_AND_BLESSINGS-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNyAxTDIgNkw4IDhMMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**Carry more, tire less — with vanilla's own buffs, not invented ones.**

| | |
|---|---|
| ⚖️ **Carry weight ×2** | 600 base, 900 with Megingjord — shown in every vanilla inventory and used for auto-pickup |
| 🏃 **Stamina regen ×3** | for every connected player |
| 🧪 **Status effect roster** | real vanilla potions, trinkets and guardian powers kept permanently active on every player |

<details>
<summary>📖 <b>Read the saga</b> — the roster, effect by effect</summary>

Carry weight and stamina regen use the game's own world-modifier rates, which vanilla games already receive; a change goes out to everyone live. Stamina regen stacks *multiplicatively* with any roster effect that also boosts it — the setting's own description has the maths.

The roster cannot invent an effect — only trigger ones every vanilla game already has, through the same channel the game uses for potions and guardian powers. Distinct effects stack, past vanilla's one-potion-per-kind rule. Each is its own switch:

| Effect | What it gives | Default |
|---|---|---|
| `GP_Moder` | +10% run speed, +300 carry weight, frost resistant, sail against the wind | on, **while steering a ship** |
| `Potion_hasty` | +15% run speed | on |
| `TrinketIronStamina` | +15% run speed | on |
| `Potion_swimmer` | −50% swim stamina only | on |
| `TrinketChitinSwim` | −80% swim stamina, +50% swim speed | on |
| `Warm` | stamina and eitr regen ×2 | off |
| `Potion_stamina_lingering` | stamina regen +25% | off |
| `Potion_tasty` | stamina regen ×2, short-lived | off |
| `Rested` | health, stamina and eitr regen, faster skill gain | off |
| `GP_Eikthyr` | −60% run, jump and swim stamina | off |
| `GP_Bonemass` | free blocking, resistance to physical damage | off |
| `GP_TheElder` | health regen, more chopping and mining damage | off |
| `GP_Yagluth` | more damage of all types, farming boost, lightning resistant | off |
| `GP_Queen` | free sneaking, eitr regen ×2, poison resistant | off |

The three run-speed effects on by default make **+40% at the helm** and +30% on land, because Moder's only applies while you hold the wheel — read from the ship's own steering field, so standing on deck does not count. `BuffRoster_GP_Moder_RequireBoat` off makes it always-on. There is no vanilla way to force an effect off early, so switching one off means it stops being renewed and fades on its own.

</details>

---

![ᚨ VI · PLAYERS STEER IT BY EMOTE](https://img.shields.io/badge/VI-PLAYERS_STEER_IT_BY_EMOTE-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTTMgMUw4IDVNMyA1TDggOSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**From any vanilla game, on any platform — from the emote wheel, or typed in chat.**

| Do this | Standing near | It |
|---|---|---|
| `/nonono` | a kiln, smelter or fire | switches its auto-supply **off** — what is inside burns out, hand-feeding still works, and it stays off through restarts |
| `/thumbsup` | the same station | switches it back **on** |
| `/comehere` | anywhere | drops your cached items at your feet — those within 30 m, or all of them if none are near |

<details>
<summary>📖 <b>Read the saga</b> — why emotes</summary>

A vanilla game never sends a custom slash command to a server — it runs it locally and prints "not a recognized command" — and plain chat only reaches *other* players, so a player alone produces no chat traffic at all. Emotes are different: every one is written into the player's character data, which always reaches the server. Wonderland answers with a normal on-screen message. The nearest station within 5 m is the target; every emote and the range are settings.

</details>

---

![ᛉ VII · SECURITY AND FAIR PLAY](https://img.shields.io/badge/VII-SECURITY_AND_FAIR_PLAY-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTUgNkwxIDJNNSA2TDkgMiIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**Split honestly between what a server can enforce and what it can only watch.**

| | |
|---|---|
| 🚪 **Vanilla-only door** | connecting games are probed for ServerSync, Jotunn, ValheimPlus and AzuAntiCheat — vanilla ignores the probe, a modded game answers and is kicked |
| 🌱 **Placement guard** | planting faster than a person can place — bulk-planting mods — is purged and the client kicked |
| ⛏️ **Terrain guard** | terrain edits no hoe, cultivator or pickaxe could make are put back on every screen, and the client kicked |
| ✉️ **Forged sender** | a message claiming another player's name is dropped, and the real sender logged |
| 🗺️ **Forced map visibility** | optionally, every player always shows on everyone's map (`ForcePlayerMapPosition`) |
| 👑 **Progression** | equipment surveillance and the container sweep — see the Progression Ledger |
| 👁️ **Watched, never corrected** | max HP above a ceiling, impossible stamina, impossible speed, and flying or noclip |
| 📜 **Its own log** | `BepInEx/logs/wonderland_security.log` — UTC time, player, account and player id, position and what happened |

<details>
<summary>📖 <b>Read the saga</b> — what each guard checks, and the blind spots named honestly</summary>

**The door.** A kicked game sees *"Failed to connect: Incompatible version"* or *"Vanilla enforcement enabled, connect fairly with vanilla only client"*. Admins on `adminlist.txt` are exempt, judged only by the server's own list.

**Terrain.** Every terrain edit a game sends is the zone's whole set, stamped with the game's own counter, and the server reads it before it lands. A vanilla tool marks a few dozen points per stroke, so a write that rewrites hundreds or thousands (World Edit Commands `terrain`, an Infinity Hammer blueprint), carries a radius vanilla never makes (an uncapped hoe), or comes faster than a hoe can swing is put back, the zone is held out of that game's hands, and the client is kicked. Strokes in a neighbour's zone are charged to the one who made them, so a building party never trips it. **Admins are exempt in full** (`TerrainGuardAdminBypass`) — bring whatever tools you like; what would have tripped the guard is logged as accepted.

**Forged sender.** Every message names its sender, and the server used to believe it — so a modded game could get an innocent player kicked. A message whose claimed sender is not the connection it came in on is dropped before anything acts on it. A vanilla game always signs its own messages, so nothing changes for one. `RoutedSenderGuardEnabled`; admins exempt.

**Map visibility** overrides the "Visible to other players" checkbox, server-side; admins can be exempt for quiet spectating.

**Movement and vitals** are signals for an admin to review, never auto-corrected; admins are exempt.

**What a server can never see**, on any Valheim build: max stamina, skill levels, save-file edits and rendering cheats never reach it. Combat hits are the same: a damage message goes to the victim's own game and the server only relays it, which is why there is no damage check here.

</details>

---

![ᛇ VIII · DISCORD · HEARTBEAT · BARRKBOT](https://img.shields.io/badge/VIII-DISCORD_%C2%B7_HEARTBEAT_%C2%B7_BARRKBOT-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzTTUgMUw4IDRNNSAxM0wyIDEwIiBmaWxsPSJub25lIiBzdHJva2U9IiNlMWNiODgiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**Your community knows what the server is doing.**

| | |
|---|---|
| 📣 **Discord notify** | online and offline, joins and leaves, deaths, the first time a brand-new account joins, the first fall of each of the five classic bosses, an optional heartbeat |
| 🎮 **Platforms named** | every roster says what each player is on — `Alice (PC), Bob (Xbox), Cara (Switch 2)` |
| 💓 **Heartbeat** | one line in the server log, every 15 minutes by default: world, uptime, who is on and on what |
| 🤖 **BarrkBOT export** | who is online, platforms, sessions, time played, deaths, world progress, day count, rates, and what the automation has fed, vacuumed, cached and granted — all measured by the server |

<details>
<summary>📖 <b>Read the saga</b> — templates, and the three optional BarrkBOT files</summary>

**Discord.** Paste one webhook URL and you are done; it lives on your server and is never synced to anyone. Each message is clean Discord markdown — a bold headline, a small grey line beneath it, the live roster where it fits — and every one is a template you can rewrite (`{platform}` is there for any template that wants it). Optional extras, all off by default: your own avatar, a role to ping on boss kills and newcomers, a heartbeat rhythm of its own. Nothing is ever pinged by accident — not even by a player who names their character `@everyone`.

**BarrkBOT** is the community Discord bot that answers members' questions from what the server's mods write down. A clean shutdown tells it the server is offline, and nothing private goes out: account ids stay with the admin. Harmless without BarrkBOT — two small files beside your config — and it can be switched off.

**Three more files, each off by default**, because a new file is something BarrkBOT starts reading out:

- **Activity** — how far each player has travelled, time at sea, biomes seen, who stood at the boss fights. Measured by the server for every player, console included, and never a live position.
- **The base** — what the player-built chests hold, taken in small slices every ten minutes, plus the last 24 hours of the automation.
- **Player-reported** — kills, crafts, pieces built, trees felled, boss kills and best skill, only for Alice players who said yes, with `_reported` in every name so it is never mistaken for what the server saw. Kills can only come from here: a creature's owner credits its own kill locally, so no server can count them.

</details>

---

![ᛜ IX · ALICE, THE OPTIONAL COMPANION](https://img.shields.io/badge/IX-ALICE%2C_THE_OPTIONAL_COMPANION-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxTDkgN0w1IDEzTDEgN1oiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2UxY2I4OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

**More for the PC players who want it — nothing taken from anyone who does not.**

| | |
|---|---|
| 🔌 **Off until you say** | `AliceLinkEnabled`; a server with it off never says a word to anyone |
| 🧑‍🤝‍🧑 **Nothing changes for others** | a player without Alice is served exactly as before; an Alice that cannot find the server stays plain vanilla |
| 🎮 **Console players** | are never asked |
| 🧾 **Crafting from chests** | nearest chest first, only chests you could open yourself, only plain stacks of materials — never a sword, never an upgraded or crafted item |
| 🎒 **Bigger bags** | `PlayerBagRows` (4 = off, up to 9) gives every player with Alice at least that many rows. They are saved with the character: players keep them elsewhere, and lowering the number takes nothing back |
| 🗂️ **Tidy chests** | while only Alice players are near a grown chest it fills from the top, with no stack parked in its bottom row (`AliceLinkTidyChests`, on by default) |
| 🗣️ **Messages in their language** | a player with Alice reads the server's messages in their own language (10 of them); everyone else reads English, and a message you wrote yourself is shown as written |
| 💾 **Never lose an item** | the hold is written to a journal before the first chest is touched, so even a server crash is made good on the next start |

<details>
<summary>📖 <b>Read the saga</b> — the escrow, the vacuum that listens, and the honest note for admins</summary>

**Crafting and building from nearby chests.** Walk up to the workbench with a base full of chests and the recipe simply works. The server takes everything at once or nothing at all: if any ingredient is short, nothing is touched. What it takes is held in escrow — never handed to the game, never added to your bag — and either the craft or placement happens and the held share is spent, or it does not (you cancel, the hold runs out, you log off, the server restarts, the link is switched off) and every item goes straight back where it came from. If that chest is gone or full it goes to the one beside it, and failing that to your item cache. The design chooses a duplicate over a loss, every time. Private chests stay private and guard stones are respected.

**Stacks marked as cheated.** The game marks what an admin spawned, and the mark spreads to a whole stack when one marked item merges in. With `AliceLinkCraftCheated` on (the default) such stacks count from chests too, and **what is crafted from them is NOT marked cheated**. Off, they stay out and Alice's menus stop counting them. A refused request is logged with the reason per item.

**A vacuum that listens.** With Alice the vacuum stops guessing: when a chest wants the stack you just mined, dropped or looted, the server asks your game — the only one that knows — and the stack goes in the moment your game says it is not holding it. If your game is busy, unsure, right beside the stack or silent, nothing happens and the vacuum works as it always has; the server never moves a stack on a game's word alone, only when its own copy proves the hand-over. Fresh drops are pointed out at once, so the chest beside you fills within a heartbeat. Every chest gets a say — vacuum off, a short list (even when empty), a **sink** for whatever no other chest wants, or a shorter reach — remembered per chest by the server, and quietly kept but ignored whenever the link is off. A small line of text says what went where.

**One honest note for admins.** The server cannot see inside a player's game, so it takes the paired client's word that a craft happened; a deliberately modified Alice could keep what it crafted and report it cancelled. That is why crafting and building each have a switch, and both flip live. Craft range, hold times, rates and every extra are in section `20 - Alice Link`.

</details>

---

![ᚠ THE TOOLBOX · QUICK START · EMOTES · HOW-TO](https://img.shields.io/badge/THE_TOOLBOX-QUICK_START_%C2%B7_EMOTES_%C2%B7_HOW--TO-5b2c83?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTTMgNUw4IDFNMyA5TDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYTQ4YWJhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

**First ten minutes:** install it on the server → start the server once → join with an ordinary game and make a new character (kit, boat and map pin) → drop wood near a chest that holds wood → put coal and ore in chests beside a smelter → read `wonderland_security.log`.

| Emote | | File | |
|---|---|---|---|
| `/nonono` | a station's supply off | `BepInEx/config/wubarrk.wonderland.cfg` | every setting, live |
| `/thumbsup` | back on | `BepInEx/config/Wonderland.ProgressionTiers.txt` | every item's tier, and why |
| `/comehere` | your cached items, here | `BepInEx/logs/wonderland_security.log` | everything the guards saw |

<details>
<summary>🖥️ <b>Install it on a server</b></summary>

With a mod manager, or by hand: install **BepInExPack Valheim** on the server, unzip Wonderland into the server's `BepInEx/plugins`, and restart. No client install, no client config, nothing for players to do.

</details>

<details>
<summary>👑 <b>Move an item to another tier, or free it</b></summary>

Find the item in `Wonderland.ProgressionTiers.txt`, then add it to `ProgressionItemExemptions` as `Prefab:Tier` to pin it, or just `Prefab` to free it. It applies live.

</details>

<details>
<summary>🚪 <b>Let modded players in</b></summary>

Admins on `adminlist.txt` already get in with anything. For everyone else, set `ModEnforcementEnabled = false` — or keep it on and set `ModEnforcementKick = false` to log instead of kick. Terrain and planting have their own switches in `19 - Plant & Terrain Guard`.

</details>

---

![ᚷ MULTIPLAYER · EVERY PLATFORM, NO INSTALL](https://img.shields.io/badge/MULTIPLAYER-EVERY_PLATFORM%2C_NO_INSTALL-1f4e79?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxTDkgMTNNOSAxTDEgMTMiIGZpbGw9Im5vbmUiIHN0cm9rZT0iIzgzOWRiNSIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D)

| Works for every vanilla player | Needs only the server | Needs Alice on the player's PC |
|---|---|---|
| everything but the Alice extras — Steam, Xbox, PlayFab and crossplay alike | Wonderland itself | bigger bags · tidy chests · crafting and building from chests · fuel and ore apart · chest settings · the listening vacuum · reported stats |

> ⚠️ Players never need Wonderland. It runs on the dedicated server, and every player is served the same whatever they play on.

---

![ᛗ COMPATIBILITY · WHAT GETS IN](https://img.shields.io/badge/COMPATIBILITY-WHAT_GETS_IN-2e5e3a?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxM1YxTDkgN005IDEzVjFMMSA3IiBmaWxsPSJub25lIiBzdHJva2U9IiM4Y2E2OTIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

| Mod or game | |
|---|---|
| 🛑 **Client mods** | Kicked by default — the vanilla-only door. Admins exempt. `ModEnforcementEnabled` turns it off. |
| 🛑 **Bulk planting and terrain tools** — PlantEasily, World Edit Commands `terrain`, Infinity Hammer blueprints, an uncapped hoe | Reverted and kicked. Admins exempt in full. |
| **Alice** | The optional PC companion; off until you enable the link. |
| **BarrkBOT** | Reads the export files. |
| **Crossplay** | Steam, Xbox and PlayFab players all get the identical experience. |
| **The game** | Built against the current dedicated-server assemblies and booted on a real dedicated server every release. Where the game reshaped an API, the shape is detected at startup and the log says which path it took. |

---

![ᛚ SETTINGS · LIVE · NO RESTART](https://img.shields.io/badge/SETTINGS-LIVE_%C2%B7_NO_RESTART-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZDdiYzc4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B)

`BepInEx/config/wubarrk.wonderland.cfg`, in numbered sections, every entry described in the file with its unit and range. **Edits are picked up live**: the file is checked every 5 seconds — no restart. Settings from an older release carry over wherever the idea still exists; anything tied to a removed feature is logged once and dropped.

<details>
<summary>🔒 <b>Server-synced</b> — the rules of the world, locked to admins</summary>

| Section | Settings | What it covers |
|---|---|---|
| 1 - General | `ServerConfigLocked` | only admins change synced settings |
| 2 - Vacuum & Auto-Harvest | `VacuumEnabled` · `VacuumInterval` · `VacuumBatchSize` · `VacuumRadius` · `VacuumNearPlayersRadius` · `ContainerLinkRadius` · `VacuumExcludedContainers` · `VacuumExcludedItems` · `VacuumEffectEnabled` · `VacuumEffectPrefab` · `VacuumSoundPrefab` · `AutoHarvestEnabled` · `AutoHarvestRadius` · `AllItemsFloatEnabled` · `FloatSurfaceOffset` · `FloatSweepInterval` | the vacuum, the harvest, the splash, floating |
| 3 - Production Supply | `ProductionSupplyEnabled` · `ProductionSupplyInterval` · `ProductionSupplyBatchSize` · `ProductionSupplyRange` · `ProductionSupplyReserve` · `KilnWoodTypes` | feeding fires and smelters |
| 4 - Sort | `SortEnabled` · `SortInterval` · `SortBatchSize` | merging stacks |
| 21 - Beehives | `BeehivesAnywhere` · `BeehiveBiomes` | bees in biomes the game refuses (off) |
| 22 - Player Bag | `PlayerBagRows` | least rows in every Alice player's bag (4 = off) |
| 5 - Container Rows | `ContainerRowsEnabled` · `ContainerRowMultiplier` · `ContainerRowsInterval` · `ContainerRowsBatchSize` · `ContainerRowsExcludedContainers` | deeper chests and ship holds |
| 6 - Raids | `RaidBlockEnabled` · `RaidBlockedBiomes` · `RaidBlockedEvents` | blocked raids |
| 7 - Night Spawns | `NightSpawnBlockEnabled` · `NightSpawnBlockedBiomes` · `NightSpawnBlockedCreatures` · `AlwaysBlockedCreatures` · `BlockedCreatureWatchMinutes` | blocked night spawns, the day-and-night list, and its log-only watch |
| 8 - Player Cap | `MaxPlayerCount` | the connection limit and the cap the server list shows (10) |
| 9 - Structure Upkeep | `StructureUpkeepEnabled` · `StructureUpkeepInterval` · `StructureUpkeepPlayerRadius` · `StructureUpkeepSectorsPerSweep` · `StructureUpkeepPlayerBuiltOnly` · `StructureUpkeepQuietSeconds` | no decay, and the repair hold (no heal under attack) |
| 10 - Starter Grant | `StarterGrantEnabled` · `StarterKitItems` · `StarterBoatPrefab` · `StarterBoatSearchRadius` · `StarterBoatMapPin` | the kit and the boat |
| 12 - Security | `ModEnforcementEnabled` · `ModEnforcementKick` · `ModEnforcementKickMessage` · `ModEnforcementAdminBypass` · `ModEnforcementActiveProbe` · `ModEnforcementInspectRoutedRpc` · `ModEnforcementStrictVersion` · `ModEnforcementUseIncompatibleVersion` | the vanilla-only door |
| 12 - Security | `MaxAllowedTier` · `ProgressionItemExemptions` · `EquipmentGuardEnabled` · `EquipmentGuardInterval` · `EquipmentGuardEnforceQuality` · `EquipmentGuardKick` · `EquipmentGuardKickGraceSeconds` · `EquipmentGuardKickMessage` · `GuardsAcceptUnverifiedBuild` · `SecurityWebhookUrl` · `SecurityWebhookMention` · `SecurityWebhookCooldownSeconds` · `EquipmentGuardAdminBypass` · `BannedItemsList` | the ledger and equipment surveillance |
| 12 - Security | `ItemIntegritySweepEnabled` · `ItemIntegritySweepInterval` · `ItemIntegritySweepBatchSize` · `ItemIntegritySweepCorrect` | the container sweep |
| 12 - Security | `VitalsGuardEnabled` · `VitalsGuardInterval` · `MaxHealthCeiling` · `StaminaPlausibilityCeiling` · `PositionWatchEnabled` · `PositionWatchInterval` · `SpeedPlausibilityCeiling` · `FlyDetectionTolerance` | vitals and movement, watched |
| 12 - Security | `RoutedSenderGuardEnabled` · `ForcePlayerMapPosition` · `ForcePlayerMapPositionAdminBypass` | forged senders, map visibility |
| 13 - Player Controls | `PlayerControlsEnabled` · `ControlRange` · `SupplyOffEmote` · `SupplyOnEmote` · `CacheClaimEmote` | the emotes |
| 15 - World Modifiers & Capacity | `CarryWeightMultiplier` · `StaminaRegenRateMultiplier` | 2.0 · 3.0 |
| 16 - Status Effect Roster | `BuffRosterEnabled` · `BuffRoster_GP_Moder_Enabled` · `BuffRoster_GP_Moder_RequireBoat` · `BuffRoster_Potion_hasty_Enabled` · `BuffRoster_TrinketIronStamina_Enabled` · `BuffRoster_Potion_swimmer_Enabled` · `BuffRoster_TrinketChitinSwim_Enabled` · `BuffRoster_Warm_Enabled` · `BuffRoster_Potion_stamina_lingering_Enabled` · `BuffRoster_Potion_tasty_Enabled` · `BuffRoster_Rested_Enabled` · `BuffRoster_GP_Eikthyr_Enabled` · `BuffRoster_GP_Bonemass_Enabled` · `BuffRoster_GP_TheElder_Enabled` · `BuffRoster_GP_Yagluth_Enabled` · `BuffRoster_GP_Queen_Enabled` | the roster |
| 18 - Boat Upkeep | `BoatUpkeepEnabled` · `BoatUpkeepInterval` | boat repair, at sea too |
| 19 - Plant & Terrain Guard | `PlacementGuardEnabled` · `PlacementGuardMaxPlantBatch` · `TerrainGuardEnabled` · `TerrainGuardAdminBypass` · `TerrainGuardMaxVerticesPerWrite` · `TerrainGuardMaxVerticesPerMinute` · `TerrainGuardMaxOpsPerMinute` · `TerrainGuardMaxZonesPerMinute` · `TerrainGuardRevert` · `TerrainGuardKick` · `TerrainGuardKickMessage` · `TerrainGuardLogAdminEdits` | planting and terrain |

</details>

<details>
<summary>🖥️ <b>Local</b> — this server's own machine and secrets</summary>

| Section | Settings |
|---|---|
| **1 - General** | `VerboseLogging` · `HeartbeatEnabled` · `HeartbeatIntervalMinutes` · `TickProfilerEnabled` · `TickProfilerSlowFrameMs` · `SweepBudgetMs` |
| **8 - Player Cap** | `CrossplayLobbyGuardEnabled` |
| **12 - Security** | `SecurityLogEnabled` · `SecurityLogFileName` |
| **14 - Discord Notify** | the whole section — `DiscordWebhookUrl`, which events to announce, the name, avatar, mention and heartbeat rhythm, and every message template. Local because a webhook is a secret. |
| **17 - BarrkBOT Export** | `BarrkBotExportEnabled` · `BarrkBotWriteSeconds` · `BarrkBotActivityExport` · `BarrkBotBaseExport` · `BarrkBotReportedExport` · `BarrkBotStockTopItems` · `BarrkBotReportMinSeconds` |
| **19 - Plant & Terrain Guard** | `TerrainGuardDiscordNotify` · `TerrainGuardDiscordTemplate` |
| **20 - Alice Link** | the whole section — `AliceLinkEnabled` (off), the extras (`AliceLinkProduction` · `AliceLinkContainers` · `AliceLinkTidyChests` · `AliceLinkCrafting` · `AliceLinkBuildFromChests` · `AliceLinkCraftCheated` · `AliceLinkVacuum` · `AliceLinkVacuumRelease` · `AliceLinkVacuumNudge` · `AliceLinkContainerPrefs` · `AliceLinkVacuumToasts`), and the ranges, hold times and rates. Local because Alice players need not carry ServerSync. |

`SweepBudgetMs` (2 ms) is how much of one server frame each world-wide sweep may use before it waits for the next frame — the work is spread out, never skipped, so a large world never stalls the server. Security findings always log, whatever `VerboseLogging` says.

</details>

---

![ᛟ CREDITS · THANK YOU](https://img.shields.io/badge/CREDITS-THANK_YOU-1b1b1b?style=for-the-badge&labelColor=c9a227&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMiAxM0w4IDZMNSAyTDIgNkw4IDEzIiBmaWxsPSJub25lIiBzdHJva2U9IiMxYjFiMWIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D)

**Needs:** **BepInExPack Valheim** `5.4.2360` — the mod loader · **JsonDotNET** `13.0.4` — declared so mod managers install it; the game ships its own copy, which is enough. ServerSync by blaxxun is compiled in; there is nothing else to download. Nothing on the client, ever.

*Made by Wubarrk — [wubarrk.rossgilsonlabs.dev](https://wubarrk.rossgilsonlabs.dev/). Bug reports welcome on [Discord](https://discord.gg/GTTCnGS6Ym).*

<details>
<summary>ᛟ <b>The runes on this page</b>: every banner is sealed with one</summary>

| Rune | Means | Seals |
|---|---|---|
| ![ᚹ Wunjo](https://img.shields.io/badge/-WUNJO-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNEwzIDciIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2UxY2I4OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | joy, fellowship | the name: the server does the work, and the players are glad of it |
| ![ᛞ Dagaz](https://img.shields.io/badge/-DAGAZ-8b1e1e?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAyVjEyTDkgMlYxMkwxIDIiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2JmODM4MyIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | dawn, a new day | what is new |
| ![ᚾ Nauthiz](https://img.shields.io/badge/-NAUTHIZ-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzTTIgNUw4IDkiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2Q3YmM3OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | need, what must be | what you need to know first |
| ![ᛏ Tiwaz](https://img.shields.io/badge/-TIWAZ-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTEgNUw1IDFMOSA1IiBmaWxsPSJub25lIiBzdHJva2U9IiNlMWNiODgiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | Tyr, law and justice | the progression ledger |
| ![ᚱ Raidho](https://img.shields.io/badge/-RAIDHO-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNEwzIDdMOCAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the ride, the road | items finding their way home |
| ![ᚲ Kenaz](https://img.shields.io/badge/-KENAZ-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNOCAyTDMgN0w4IDEyIiBmaWxsPSJub25lIiBzdHJva2U9IiNlMWNiODgiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | the torch, light in the dark | deeper chests and fed fires |
| ![ᛒ Berkano](https://img.shields.io/badge/-BERKANO-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxVjEzTTMgMUw4IDRMMyA3TDggMTBMMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the birch, growth | a kinder world |
| ![ᛊ Sowilo](https://img.shields.io/badge/-SOWILO-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNyAxTDIgNkw4IDhMMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the sun, victory | rates and blessings |
| ![ᚨ Ansuz](https://img.shields.io/badge/-ANSUZ-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTTMgMUw4IDVNMyA1TDggOSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | Odin's word, a message | players steering it by emote |
| ![ᛉ Algiz](https://img.shields.io/badge/-ALGIZ-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxM1YxTTUgNkwxIDJNNSA2TDkgMiIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZTFjYjg4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | the elk, protection | security and fair play |
| ![ᛇ Eihwaz](https://img.shields.io/badge/-EIHWAZ-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxVjEzTTUgMUw4IDRNNSAxM0wyIDEwIiBmaWxsPSJub25lIiBzdHJva2U9IiNlMWNiODgiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | the yew, endurance | Discord, the heartbeat and BarrkBOT |
| ![ᛜ Ingwaz](https://img.shields.io/badge/-INGWAZ-c9a227?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNNSAxTDkgN0w1IDEzTDEgN1oiIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2UxY2I4OCIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | the seed, a thing complete | Alice, the optional companion |
| ![ᚠ Fehu](https://img.shields.io/badge/-FEHU-5b2c83?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTTMgNUw4IDFNMyA5TDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjYTQ4YWJhIiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | cattle, wealth earned | the toolbox |
| ![ᚷ Gebo](https://img.shields.io/badge/-GEBO-1f4e79?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxTDkgMTNNOSAxTDEgMTMiIGZpbGw9Im5vbmUiIHN0cm9rZT0iIzgzOWRiNSIgc3Ryb2tlLXdpZHRoPSIyLjQiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCIvPjwvc3ZnPg%3D%3D) | the gift, give and take | multiplayer |
| ![ᛗ Mannaz](https://img.shields.io/badge/-MANNAZ-2e5e3a?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMSAxM1YxTDkgN005IDEzVjFMMSA3IiBmaWxsPSJub25lIiBzdHJva2U9IiM4Y2E2OTIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | humankind, the folk | compatibility |
| ![ᛚ Laguz](https://img.shields.io/badge/-LAGUZ-b8860b?style=for-the-badge&labelColor=1b1b1b&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMyAxM1YxTDggNSIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjZDdiYzc4IiBzdHJva2Utd2lkdGg9IjIuNCIgc3Ryb2tlLWxpbmVjYXA9InJvdW5kIiBzdHJva2UtbGluZWpvaW49InJvdW5kIi8%2BPC9zdmc%2B) | water, the flow | the settings |
| ![ᛟ Othala](https://img.shields.io/badge/-OTHALA-1b1b1b?style=for-the-badge&labelColor=c9a227&logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9Ii0xIC0xIDEyIDE2Ij48cGF0aCBkPSJNMiAxM0w4IDZMNSAyTDIgNkw4IDEzIiBmaWxsPSJub25lIiBzdHJva2U9IiMxYjFiMWIiIHN0cm9rZS13aWR0aD0iMi40IiBzdHJva2UtbGluZWNhcD0icm91bmQiIHN0cm9rZS1saW5lam9pbj0icm91bmQiLz48L3N2Zz4%3D) | the homestead, heritage | the credits |

</details>
