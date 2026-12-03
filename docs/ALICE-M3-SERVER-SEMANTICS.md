# Alice M3 - vacuum cooperation: what the SERVER does, needs and guarantees

Written 2026-10-11 by wonderland-4d (the Wonderland / server session) for alice-ce. **Status 2026-10-11 evening: IMPLEMENTED on the server and
proven by the headless harness `../WonderlandTests/vacuum-test` (116+ checks, three seeded conservation soaks); wire FINAL in `ALICE/docs/M3-VACUUM-WIRE.md`.**
Where the build differs from the proposal below: a refusal never closes the claim path (section 4.4 row 2 and the pre-filter in 4.1 were corrected the same
day); the server enum is `ChestVacuumMode` (the wire's `VacuumMode` is Alice's); `SetContainerPrefs` carries a field mask (merge, All = replace); tokens are
`$`-prefixed and at most 64 characters; chest settings are accepted only for player-built containers (`ContainerRows.IsPlayerBuilt`, anything else is `NotFound`);
a stored radius is shown to a client capped at the admin's current `VacuumRadius`; `ContainerPrefsChanged` (push 5) is not sent. Original text, otherwise unchanged:
**Proposal, nothing coded yet.**
Alice (alice-ce) writes the byte layout and the client behaviour as `ALICE/docs/M3-VACUUM-WIRE.md`; the server half is built
after both sides have acked. Nothing in this note changes a byte of `Protocol/`.

Decompile cites are `libs-Tools/OLD/Decompiled_1.0.17/assembly_valheim/<Type>.cs:<line>` (Valheim 1.0.17; the types cited behave the
same on client and server). Server code cites are this tree (`Subsystems/ItemFlow/VacuumEngine.cs` etc.).

## 0. Rules this obeys (so nobody re-derives them)

1. **ZERO ITEM LOSS.** A ground stack is one ZDO. The only step that removes it is the existing, already reviewed one: *commit the
   chest first, then destroy the ground ZDO* (`ProcessContainer` -> `FlushPendingGroundDestroy`). Everything below only changes **who owns the
   ZDO when that step runs**; no message in this feature carries item data, and every failure ends with the stack on the ground (any owner), in
   the chest, or back with a player. Never destroyed on a guess.
2. **Wonderland identical with and without Alice.** A stack owned by a vanilla client, by nobody, or by an Alice peer that did not negotiate
   `Feature.VacuumCoop` takes today's path (claim + 1 s hold) untouched. The new path is additive and falls back to the old one.
3. **The player wins every tie** (today's rule, kept): an `RPC_RequestOwn` from anyone beats an offer.
4. **Hot-reloadable, default behaviour = today's.** New switches live in section `20 - Alice Link`; a chest nobody configured has default prefs
   that behave exactly as now.
5. Alice never speaks first; the server offers, Alice answers. Console peers are never involved (they are never advertised to).

## 1. What exists today (the thing being improved)

For a ground stack S owned by a client P that chest C wants (match-required, fits whole, not excluded), `VacuumEngine.TryTakeOwnership`:
`SetOwner(server)` + `DataRevision += 4096` + velocity zero + `ForceSendZDO(P, S)` + `ClaimEcho.Note`, then a `HoldSeconds` = 1 s settle, then
the chest write and the ground destroy. Gated by "at rest" (owner's velocity ~0). Costs: latency (`VacuumInterval` 2 s + 1 s hold) and a
residue (a pickup P committed within ~100 ms before the claim reached it is caught only by `LatePickupPatch`'s take-back).

## 2. Facts the design leans on (verified in the 1.0.17 decompile)

* **Pickup is single-frame and owner-only.** `ItemDrop.CanPickup` returns `m_nview.IsOwner()` after a 0.5 s spawn delay (`ItemDrop.cs:1708-1724`);
  `Humanoid.Pickup` (`Humanoid.cs:608-653`) = CanPickup, AddItem, `ZNetScene.Destroy` in one frame. So a client that calls `SetOwner(server)` in a
  frame can no longer pick that stack up, and a pickup that already ran made the ZDO disappear on that client first. **A client cannot race its own release.**
* **A non-owner pickup goes `RPC_RequestOwn` to the owner** (`ItemDrop.cs:1631-1640`, handler `1726-1741`: only the OWNER grants). On this server every
  such request passes `WaterBuoyancyEngine.HandlePickupRequest` (prefixes on `ZRoutedRpc.HandleRoutedRPC` and `RouteRPC`), which grants the requester
  directly (`SetOwner(requester)` + `DataRevision += 4096` + `ForceSendZDO`) and refuses a stack `VacuumEngine.WasMovedThisFrame`. That is the tie-break.
* **How the server applies a client's ZDO packet** (`ZDOMan.RPC_ZDOData`, `ZDOMan.cs:1142-1206`): if the packet's DataRevision is **not newer** than the
  server's copy, only the OWNER is taken, and only when the packet's `OwnerRevision` is **strictly greater** than the server's; if the DataRevision IS newer,
  the whole ZDO (data, position, owner, both revisions) is applied atomically. `ZDO.SetOwner` on the client does `OwnerRevision++` (`ZDO.cs:1373-1380`),
  `OwnerRevision` is a `ushort`, `DataRevision` a `uint`, both public. So a release is applied only if the client's `OwnerRevision` after `SetOwner` beats the
  server's: a client with a stale view of the ZDO produces a release the game itself ignores. Harmless, and the server detects it (no proof, section 4.3).
* **A client-originated owner change arrives through `SetOwnerInternal` and cannot be vetoed by the server's `ZDO.SetOwner` prefix** (fact sheet
  `ITEMDROP-OWNERSHIP-AND-PICKUP-SYNC-FACTS.md` section 8). The server can only *not act on it*.
* **Vanilla hands a server-owned persistent ZDO near a peer to that peer within <= 2 s** (`ZDOMan.ReleaseNearbyZDOS`, server only; the server's own reference
  position is never set so "owned by the server" counts as "not in the area"). Wonderland blocks that for stacks it is holding through the `ZDO.SetOwner`
  prefix; a released stack must be inside the same shield, or moved in the frame the server sees it.
* **Ordering.** The answer (a routed RPC, sent at once) and the released ZDO (a `ForceSendZDO`, batched into the client's next send tick, ~50 ms) travel on
  the same ordered connection but are different messages: the **answer will usually arrive FIRST**. The server must handle both orders, and never
  assume either.
* **Auto-stack merges are owner-only** (`ItemDrop.AutoStackItems`, `ItemDrop.cs:1472-1511`, only when > 200 item instances are loaded) and happen in the
  owner's frame, so the release packet (one atomic snapshot) carries the merged count. After the release nobody merges into S.

## 3. The feature in one paragraph

When a chest C wants stack S and S is owned by a paired Alice peer P that negotiated `VacuumCoop`, the server pushes P a **ReleaseOffer** for S
(instead of claiming S). P, in one frame and only if it still owns S and the local player is not on it, calls `SetOwner(server)` +
`ForceSendZDO(server, S)` and answers **ReleaseAnswer{released: true, OwnerRevision, DataRevision}** (or `released: false` + reason). The server moves S
into C **in the frame its own copy of S shows owner == server session with `OwnerRevision >= answer.OwnerRevision` and `DataRevision >= answer.DataRevision`** (the proof).
No 1 s hold, no ghost, no duplicate window. Anything that goes wrong falls back to today's path or leaves S alone.

## 4. Release hand-over

### 4.1 When the server offers

Inside `VacuumGroundItemsInto`, at the exact point where today's code would call `TryTakeOwnership` for a stack it does **not** own, and only if ALL hold:
the stack's owner is a welcomed Alice peer with `VacuumCoop` negotiated and `AliceLinkVacuumRelease` on; that peer has a character and has fewer than 24
offers open and fewer than 3 consecutive unanswered offers in the last 60 s; the stack is not in `_holds`, not already in an offer, not in an offer backoff,
not `HasPickupGrace`, and **not within 2.75 m of the owner's character** (player position + 1 m up: the stack the client's own auto-pickup would ask
straight back, so the offer would be refused anyway; it takes the claim path at once); the chest is not busy and `CanAddItem` says the whole stack fits (all the
checks that precede a claim today). The at-rest gate does **not** apply (the stack leaves the world in the same frame it is released). Stacks of vanilla
owners, owner 0 and server-owned stacks are untouched. Whenever no offer is made or an offer ends without a proven release, the stack follows today's claim path.

The offer names only the stack. **The chest is chosen again at move time** (the pass's chest is a hint kept server-side): chests change in 100 ms.

### 4.2 What the server needs in each message (layout is Alice's call)

* **Offer (push, server -> owner P):** `offerId` (u32, unique per session, monotonically increasing) + `zdoid` (long user, u32 id) of the stack. Allow a LIST (up to 16
  offers per push) so a pile of mined drops is one packet. Nothing else: no item name, no chest, no distance (a toast built from an offer that then fails would lie;
  feedback comes from section 7).
* **Answer (request, P -> server):** a list (up to 16) of `{offerId, zdoid, released (bool), ownerRevision (u16), dataRevision (u32), reason (u8, only when released == false)}`.
  Reasons: `PlayerOnIt` (local player is mid-interact / the stack is in the auto-pickup pull), `Gone` (no such instance / destroyed / picked up already),
  `NotOwner` (P's view says someone else owns it), `Busy` (Alice is mid-craft or otherwise cannot take a tick). The server uses reasons only for backoff length and logging.
  Reply to the request: `Ok` (body empty); unknown ids are not an error.
* The server NEVER believes the answer's contents beyond "P says it released". The proof is the server's own ZDO copy.

### 4.3 Server state machine (one entry per stack ZDOID, in memory only)

```
Idle ----offer sent----> Offered(P, id, chest hint, t0)
Offered --answer released:false--> Closed; no new offer for this stack until t+backoff   (PlayerOnIt 2/4/8/16/30 s escalating, Gone 0, NotOwner/Busy 4 s); the claim path is open again
Offered --no answer by t0+1.5 s--> Expired (strike for P)            (next pass: today's claim path is allowed again)
Offered --answer released:true--> Answered(t1, needed revisions)
Answered --proof seen (owner == server && ownerRev >= a.ownerRev && dataRev >= a.dataRev)--> Accepted: matured hold registered, the chest is processed AT ONCE
Answered --no proof by t1+1.0 s--> Expired (strike for P)            (P's and the server's copy disagree: nothing is moved)
Offered/Answered --owner on the server's copy is someone else (a grant, a vanilla handover)--> Superseded: entry dropped, nothing moved
Any state --peer disconnects / link off / AliceLinkVacuumRelease off / stack ZDO gone--> entry dropped
```

* While an entry is Offered or Answered the **claim path is closed for that stack** (`TryTakeOwnership` returns false early, the stack is not filed as unwanted);
  once it is Refused/Expired/Superseded/gone the entry is removed and normal rules apply. **Never both paths on one stack.**
* `ZDO.SetOwner` prefix: for a stack in an offer whose server-side owner is the SERVER SESSION, block every target except the server session and a player's pickup grace (the
  same shield `_holds` has). While P still owns the stack nothing needs blocking. The shield dies with the entry, and entries live at most 2.5 s.
* Accepted = `_holds[uid] = new GroundHold(now, chest)` and an immediate `ProcessContainer(chest)`: the existing `TryTakeOwnership` sees the matured hold, the stack is server
  owned (`ours`), and moves it (chest write, then `DestroyZDO`). If the chest cannot take it any more (full, opened, destroyed, excluded meanwhile) the existing
  `ReleaseHold` -> `HandBack` gives the stack to the nearest player within 96 m and files it unwanted for 5 s. **The stack is never left frozen** (`HoldHardExpirySeconds` 3 s).
* A stack the vacuum moves is recorded in `_recentlyMoved` as today, so `LatePickupPatch` remains the backstop for a pickup that was already on the wire.

### 4.4 Every failure path

| Situation | Server does | Stack ends |
|---|---|---|
| P never answers (old build, hung, link broken) | offer expires after 1.5 s; strike; claim path allowed on the next pass; 3 strikes in a row = no offers to P for 60 s | today's path, unchanged |
| P answers `released:false` | **today's claim path stays open** (corrected 2026-10-11 after alice-ce's PlayerOnIt rule: closing it would make a player with a full bag standing at a chest WORSE off with Alice than without, since the claim path vacuums such stacks in seconds and still lets any `RPC_RequestOwn` win the tie). The refusal only delays the next OFFER: PlayerOnIt 2/4/8/16/30 s escalating (reset on `released:true`, stack gone, 5 min quiet), Busy/NotOwner 4 s, Gone none | claim path's result |
| `released:true`, answer first then ZDO (the usual order) | wait up to 1 s for the proof | moved on proof |
| `released:true`, ZDO first then answer | proof already true when the answer is read: moved in that frame | moved |
| `released:true` but the server's copy never shows owner == server (stale OwnerRevision, P regained the stack through its own auto-pickup `RequestOwn` -> `HandlePickupRequest`'s "confirm" branch, anything else) | entry expires after 1 s; **nothing is moved**; strike | on the ground, with whoever the game says owns it |
| P crashes / disconnects between `SetOwner(server)` and the answer | entry dropped on disconnect, shield gone. If the ZDO packet reached the server it is an ordinary server-owned ground stack (next pass moves it if still wanted, else vanilla hands it to the nearest player in <= 2 s); if not, vanilla reassigns it as for any departed owner | on the ground, never destroyed |
| Server restarts mid-offer | nothing persisted; owners are cleared on world load; P reconnects with a fresh link | on the ground where the saved ZDO was |
| Answer arrives after the claim path took over | unknown/closed id -> ignored (debug line). Safe: the claim's `DataRevision += 4096` lead beats anything P still sends, as today | claim path's result |
| A second offer for the same stack | impossible: one entry per ZDOID, and an offered stack is invisible to the claim path | - |
| A vanilla or Alice player Q presses E during the offer | `HandlePickupRequest` grants Q (pickup grace); the entry is Superseded when the server's owner is not the server; P's later release packet is ignored by the game (owner revision not newer, `ZDOMan.cs:1176-1184`) | Q's |
| Chest becomes busy / full / destroyed between offer and proof | stack is already server-owned: `ReleaseHold` -> `HandBack` (nearest player), unwanted 5 s | on the ground, a player's |
| Two chests want the stack | the chest hint is only a hint; at proof the hinted chest is tried; if it cannot, hand back, the next pass finds the other | on the ground, then the other chest |
| Link switched off / `AliceLinkVacuumRelease` hot-edited off with entries open | all entries dropped at once (`Deactivate` / settings refresh); server-owned stacks follow the normal server-owned rules | on the ground |
| Modified client answers `released:true` without releasing, or answers an id it was not sent / an id of another peer | no proof -> no move; unknown or foreign id -> ignored + one audit line per minute | unchanged |
| A burst of 200 stacks (mining) | at most 24 open offers per peer and 16 per push; the rest wait for the next pass; unanswered ones cost nothing | queued by the normal passes |

### 4.5 What the client has to guarantee (for your doc; the server is safe even if it does not)

`released: true` only if, in ONE frame: the ItemDrop instance still exists with `m_nview.IsOwner()`; the local player is not mid-interact with it and it is not in the
auto-pickup pull (<= `Player.m_autoPickupRange` 2 m and pickable); then `zdo.SetOwner(serverUid)`; `ZDOMan.instance.ForceSendZDO(serverUid, zdoid)`; read
`zdo.OwnerRevision` / `zdo.DataRevision` AFTER the call. `serverUid` is the server peer's `m_uid`. Any doubt = `released:false`. After a release Alice must not do anything to that
stack (the server moves it within a round trip or hands it back).

### 4.6 Constants (config-free, so they cannot be mis-set)

`OfferAnswerSeconds` 1.5, `ProofWaitSeconds` 1.0, `RefusedBackoff` 2 s / 4 s, `MaxOpenOffersPerPeer` 24, `MaxOffersPerPush` 16, `MaxOffersPerChestPerPass` 8,
`StrikesBeforeMute` 3 (mute 60 s). Entries live at most 2.5 s.

## 5. VacuumNudge (instant trigger)

Request, P -> server: up to 16 `zdoid`s of ground ItemDrops P's client just created (kills, mining, hand drops), batched at most every 250 ms. For each id the server
accepts it only if the ZDO exists, is an item-drop prefab, **is owned by P**, is within 64 m of P's character, is not already in `_holds`/an offer and was not nudged in the last 2 s;
a not-yet-known id (the ZDO packet is behind the request) waits up to 1 s in a small list, then is dropped. Accepted ids queue a `VacuumAround(zdo position, reach 3 m, VacuumRadius)`
(the same method the auto-harvest sweep already uses), at most 4 per frame and 20 per second server-wide, the rest dropped (the regular near-player pass catches them).
The server never uses a position from the client. Reply: `Ok` with the accepted count (u8). A nudge only causes a LOOK; every rule in section 4 still decides.
Rate limit: min interval 0.2 s per peer (`LastOpAt`), plus the global token bucket.

## 6. Per-chest settings (ContainerPrefs)

**Server-side record** (kept in memory by chest ZDOID, which is valid for the session, and stored in `Wonderland.ContainerPrefs.<world>.dat` by the chest's prefab and exact position - a ZDOID is
renumbered every time the world is loaded, so the file never holds one; read back and matched by position a few frames after the world loads; temp-then-`File.Replace`, pruned of destroyed chests on save,
like `SupplySwitch`; a chest with default prefs has no entry; a chest ZDO is never written for this, because a client-owned chest ZDO would discard the write - fact sheet section 6):

| Field | Values | Default = today |
|---|---|---|
| `Vacuum` | on / off | on |
| `Mode` | `MatchOnly` / `Filter` / `CatchAll` | `MatchOnly` |
| `Filter` | up to 16 shared-name tokens (`$item_wood`), used when `Mode == Filter` | empty |
| `Radius` | 0 = admin `VacuumRadius`, else metres, clamped to [2, admin radius] | 0 |

Semantics in the engine: `Vacuum off` = the chest is skipped by `VacuumGroundItemsInto` only (the overflow guard, cache drain and every other engine still visit it).
`Filter` = takes the listed item types even if it holds none yet; nothing else. `CatchAll` = takes anything not on `VacuumExcludedItems` that **no matching chest in reach wants or has room for**:
it ranks below every match (processed after them in a pass, and in the background sweep it only takes a stack when no other chest within reach knows it holds that type), and
`KnownNotToHold` treats it as "wants anything". `Radius` bounds both the ground search and the offer. Match-required stays the default and the only behaviour for vanilla chests.

**Ops (Alice's layout):**
* `QueryContainerPrefs{zdoid}` -> prefs (+ whether the player may edit). Denied if the chest is private to someone else / inside a ward the player is not on (`ContainerAccess`).
* `SetContainerPrefs{zdoid, prefs}` replaces the whole record (idempotent, never a toggle). Allowed when the player is within `AliceLinkOpenRange` of the chest and `ContainerAccess.Allows`
  (privacy + guard stone). Reply `Ok` with the prefs AS STORED (clamped/deduped), so the UI shows what the server really holds. `BadRequest` for an unknown chest prefab, > 16 filter tokens or an
  unknown token length. Min interval 0.1 s. Setting defaults removes the entry.
* Optional `Push ContainerPrefsChanged{zdoid, prefs}` to Alice peers within 64 m (two players editing one base stay consistent), like `StationChanged`.

Vanilla players see only the effect (a chest that stops collecting, or a sink). Nothing here moves an item.

## 7. Feedback

`Push VacuumMoved` to every paired VacuumCoop peer within 30 m of the chest that took stacks, aggregated server-side per recipient over ~1 s: up to 8 entries
`{item shared-name token, count (u16), chest prefab hash (i32), distance (u8 m)}`; sent only when something really moved (after the chest write, never from an offer),
`AliceLinkVacuumToasts` on. The client words it in the player's language. Count is what was moved, not what was offered.

## 8. Config (section `20 - Alice Link`, all hot-read, all default on because the whole link is off by default)

`AliceLinkVacuum` (feature switch -> `Feature.VacuumCoop`), `AliceLinkVacuumRelease`, `AliceLinkVacuumNudge`, `AliceLinkContainerPrefs`, `AliceLinkVacuumToasts`.
Feature and params go into the existing `RefreshSettings` signature, so a hot edit re-sends Welcome / Push Config. Proposed ParamBag additions (your key numbers): a flags byte
(Release=1, Nudge=2, Prefs=4, Toasts=8), `VacuumRadius` f32 (admin radius, so the UI can clamp and draw a ring), `PrefsFilterMax` u8 (16).

## 9. What I will build and how I will test it

Server (all in `Subsystems/Companion/CompanionVacuum.cs` + small hooks in `VacuumEngine`, `ZdoSetOwnerPatch`, `CompanionLink`, `WonderlandConfig`, `ContainerPrefs.cs`): offer manager + state machine,
the proof check, nudge intake, prefs store/ops, toast aggregation, hand-over hooks, config + Welcome signature, README (fancy) + CHANGELOG (data) inside the unshipped 1.12.0 entry.
Test: a new case file in `WonderlandTests/escrow-test` style (real ZDOs on the headless testbed, fake peers): offer -> answer-first -> proof -> chest has the stack, ground ZDO gone, ledger counts it once;
every row of the table in 4.4 as a case; plus the full harness regression (56/56). Only then a real-client run, which waits for Rohan's go-ahead.

## 10. Questions for you

1. Are `released:false` reasons enough, or do you want `AlreadyPickedUp` split from `Gone`?
2. Do you want the per-chest UI to read prefs on hover (cheap query, rate limited 0.25 s) or only when a settings key is pressed? It decides whether the server needs a cache.
3. Any objection to the answer carrying BOTH revisions (you read them after `SetOwner`)? The server needs both for the proof.
4. `VacuumNudge` reply: is a reply per nudge acceptable (rate ~4/s at worst), or do you want a "no reply" form?

## 11. First live run: what to look for in the server log (added 2026-10-11, once built)

Always on (`LogAlways`): `[Alice] <name> (PC): paired with Alice <ver>, link protocol 1, features ...` - the features list now includes `VacuumCoop` (and `ReportedStats` while
`BarrkBotReportedExport` is on); `[Alice] <name> set vacuum settings of chest <zdoid>: vacuum on|OFF, <mode>, radius ..., N filter entries (M chest(s) with settings, K sink(s))`;
`[Alice] vacuum cooperation so far: N offer(s) sent, A answered, M moved on proof, R refused, E expired (P without proof), S taken by another player, U nudge(s); C chest(s) with settings.`
every ten minutes while anything happened, and once more when the link stops (switched off, or the server shuts down); `[Alice] peer P left 3 hand-over offers unanswered or unproven in a row - no more offers to it for 60 s`; `[ContainerPrefs] loaded|saved N chest setting(s)`;
`[BarrkBot] player-reported statistics are ON|off`, `activity export is ON|off`, `base export is ON|off`; `[Alice] <name> withdrew their shared statistics`.
Verbose (`LogInfo`): the full story of one hand-over - `[Alice] sent N hand-over offer(s) to peer P (offer ids a to b).`, then `[Alice] hand-over offer N for <zdoid> to peer P: proven by the server's own copy (owner revision r, data revision d); the vacuum moves it into chest <zdoid> now.`, then `[Alice] hand-over ended in the chest: 40x $item_wood (stack <zdoid>) is in chest <zdoid>.` (the last line is what tells a hand-over move from a claim-path move: `[ItemLedger] Vacuum moved` is printed for both); one line per offer ending (`hand-over offer N for <zdoid> to peer P: refused (the player is on it)` / `ended: no answer (strike k)` / `ended: released, but the server's copy never
changed hands` / `superseded - owner X`), `[Alice] <name> reported crafts +..., kills +...`, `[BarrkBot] chest stock pass finished: N player-built container(s), M item(s) of T type(s)`,
`[BarrkBot] <Boss> defeated: N player(s) within 60 m of it credited with a boss fight`. Audit file / `LogAlways` flag: `[SECURITY:StatReport] <name> - reported figures dropped: <why>`.
The one line that would be a bug in this feature: a stack that vanished from the ground with no matching `[ItemLedger] Vacuum moved N x $item_x` (the ledger counts every move) - count the
chest before and after, with `VerboseLogging` and Alice's `VerboseLogging` on, and compare the offer, the answer and the move for that stack's ZDOID.
