# TerrainGuard review - 2026-09-22 (read-only, adversarial)

Scope: `Subsystems/Security/TerrainGuard.cs` (TG), `TerrainGuardPatches.cs` (TGP), the shared pieces in
`ModEnforcement.cs` / `ModEnforcementPatches.cs` (ME/MEP), `SecuritySubsystem.cs`, `Core/WonderlandConfig.cs`
section 19, `WaterBuoyancyEngine.ZdoSetOwnerPatch`, `HullBorrow.cs`, `VacuumEngine.cs` (revert idiom).
Vanilla citations are `libs-Tools/OLD/Decompiled_1.0.15-ACTUALLY-1.0.12/assembly_valheim/<File>.cs` unless marked; `assembly_utils`
citations are `libs-Tools/1.0/DECOMPILED/assembly_utils_SERVER.decompiled.cs`. `TERRAIN-EDIT-DEFENCE-FACTS.md`
did not exist when I looked (the changelog already cites it); nothing here depends on it.

Live-world context used for severity: `VanillaBean01` was created 2026-09-09 (pre-Wonderland backup is a 146 KB
world) and the changelog's own scan found all 251 compilers at 4,225/4,225 - so old-format terrain data is not a
live-box issue, but the mod is distributed (HexiumDist) and findings say so where that matters.

Counts: 4 BLOCKER, 8 SHOULD-FIX, 13 NOTE.

---

## BLOCKERS

### 1. BLOCKER - Forwarded ops coalesce into the compiler OWNER's write; over the per-write ceiling the innocent owner is kicked and the zone reverted (build party, or a modded client spamming vanilla-shaped ops)

**Where:** TG.cs:259-282 (`overWrite` computed on `changed`; the credit branch is skipped when `overWrite`), TG.cs:123 + 201-207
(`_foreignOps` is ONE `(sender, at)` slot per compiler - a second forwarded op overwrites the first), TG.cs:43-51 class comment
("a write over the per-write ceiling is always the writer's own"), CHANGELOG 0.11.0 ("a scripted client spamming a neighbour's
zone cannot get the neighbour kicked").

**Decompile:** `TerrainComp.RPC_ApplyOperation` (TerrainComp.cs:321-337) applies EVERY routed op it receives while it is owner -
no rate limit, no sender check - and `DoOperation` (339-352) does one `Save` per op. The owner's client ships the compiler ZDO
as one snapshot per send tick: `ZDOMan.SendZDOs` (ZDOMan.cs:1076-1084) refuses to send at all while the socket holds more than
10,240 bytes, and `ZSteamSocket.GetSendQueueSize` (ZSteamSocket.cs:460-486) counts `m_cbSentUnackedReliable`, i.e. the previous
20-60 KB compiler blob stays "in the queue" until acked. So every op that lands between two acked sends is folded into ONE write.
`ZRoutedRpc.RPC_RoutedRPC` (ZRoutedRpc.cs:175-184) forwards a peer-targeted `RPC_ApplyOperation` without touching it, and
`RouteRPC` (140-170) also broadcasts a target-0 one to every peer, where the owner applies it.

**Failure scenarios:**
- Legit: a 6-10 player terraforming session in one zone. Only one peer owns the compiler; the others' strokes are routed to it
  (TerrainComp.cs:308-319 -> ZNetView.cs:331-334 routes to `GetOwner()`). At ~1.5 strokes/s each that is 10+ ops/s into the
  owner's client; with a 30 KB blob per write and one RTT of "queue too big" per write, 3-10 ops per write is normal, 40-98
  changed vertices each (see finding 2 for the per-op count) -> 200-900 per write. `changed > 400` -> `overWrite` -> the
  crediting branch (TG.cs:262) is skipped, the OWNER is judged (TG.cs:281), kicked, and the whole zone write reverted.
- Hostile: a modded client sends `RPC_ApplyOperation` with a vanilla op hash (`mud_road`) to any compiler another player
  owns, 20+/s. The victim's vanilla client applies them all (owner-only check passes), its next write is thousands of vertices,
  the VICTIM is kicked as a "bulk editor" and their zone restored to before their own work. Neither ModEnforcement patch sees
  it: peer-targeted routed RPCs never reach `HandleRoutedRPC` on the server (ZRoutedRpc.cs:179-184), and the name is
  whitelisted anyway.
- Even under the ceiling the single slot loses attribution: with N forwarded ops per write only the last sender is credited
  (<=150), the owner is charged `changed - 150` for the other N-1 ops.

**Fix:** (a) make `_foreignOps` a per-compiler list of `(sender, at)` for the last ForeignOpSeconds and count K = ops noted since
the owner's previous write; (b) per-write allowance for the owner = `maxWrite + K * VanillaOpVertexCap` (or, better, use the
blob's own op counter - finding 2 - `opsDelta = after.Operations - before.Operations`, which a vanilla owner cannot fake and
which already includes forwarded ops); credit each noted sender `min(remaining, VanillaOpVertexCap)`; (c) judge the SPAMMER on
its forwarded-op rate, which is the real bot signal and independent of any write: a vanilla client cannot place faster than
one op per 0.4 s (Player.cs:187 `m_placeDelay = 0.4f`, Player.cs:1373) - e.g. > 8 ops in 2 s from one peer -> flag/kick the
sender, and drop (skip the `RouteRPC` original) further ops from that peer for a cooldown so the owner's client is not hammered.
Also correct the class comment and the changelog sentence.

### 2. BLOCKER - A vanilla client's write coalesces every op since its last acked send; a few seconds of network stall while hoeing flat out trips the 400/write ceiling and the player is kicked with their work reverted

**Where:** TG.cs:258-259 (`maxWrite` compared with the raw `changed` of one write), config default 400 (WonderlandConfig.cs:301,
text "a vanilla tool op touches a few dozen; a write above this is a bulk edit"), `VanillaOpVertexCap = 150` (TG.cs:64).

**Decompile - what one vanilla op marks:** `LevelTerrain` (TerrainComp.cs:377-402): `num2 = CeilToInt(radius / scale)`
(382), loops `(2*num2+1)^2` cells (385-387), keeps `Distance <= num` unless `square` (389) -> r=2: 13 vertices, r=3: 29.
`SmoothTerrain` (466-493) same circle rule, r=3: 29. `RaiseTerrain` (404-464) same. `PaintCleared` (495-682): `num3 =
CeilToInt(paintRadius/scale)` (506), loops the FULL clamped square (530-537) with no distance test and sets
`m_modifiedPaint[num10] = true` for every cell (602) even where the lerp weight is 0 (548, `num7 = 0` outside the radius) ->
r=2: 25 flags, r=2.5 or 3: 49 flags, and at a zone edge `spread()` (660-678) writes one vertex into each neighbour compiler
and `neighbor.Save()`s it. The guard counts every flag flip and every delta/colour move > 0.001 (TG.cs:472-513), so one op on
fresh ground is up to 29 + 49 = 78 (98 with a square r=3 level) changed vertices; a re-stroke on worked ground is fewer
(level converges, paint saturates - `m_paintExp` weight ~1) but the smooth ring keeps moving. So 400 = roughly 4-5 fresh-ground
ops in ONE write.

**Decompile - how many ops one write holds:** `Player.UpdatePlacement` (Player.cs:1369-1375) allows one placement per
`m_placeDelay` 0.4 s = 2.5 ops/s. `ZDOMan.SendZDOToPeers2` (ZDOMan.cs:903-925) ticks every 50 ms, but `SendZDOs`
(1076-1084) returns without sending while `GetSendQueueSize() > 10240`, and that size includes unacked reliable bytes
(ZSteamSocket.cs:483). A busy zone's compiler blob is 20-60 KB (4,225 bools + 8 B per modified height + 16 B per modified paint,
gzip-fastest, TerrainComp.cs:126-153), so after every write the client is gated for at least one RTT; any Steam-relay stall,
packet loss burst or upload congestion of 2-4 s while the player keeps clicking = 5-10 ops in the next write = 300-900 changed
vertices. Kick + revert of a vanilla player who did nothing but hoe through a lag spike.

**Fix:** the blob carries vanilla's own op counter: `m_operations` is written at TerrainComp.cs:128, incremented once per op at
372, and the guard already decodes it (`into.Operations`, TG.cs:409) for both copies. Judge per write against
`allowance = clamp(after.Operations - before.Operations, 1, ~30) * VanillaOpVertexCap`, with the absolute
`TerrainGuardMaxVerticesPerWrite` raised to a true bulk figure (>= 1,500) as the outer bound. A vanilla client cannot fake
`opsDelta`; a modded one that does is still bounded by the absolute cap and by the per-minute cap. Bonus signals for free:
WEC/IH write the arrays directly and never touch `m_operations` (TERRAIN-MODS-ANALYSIS Part A: `Terrain.Save` calls
`TerrainComp.Save(false)` only), so `opsDelta == 0 && changed > 0` is a direct-array writer; MDH rides the vanilla op path so its
inflated radius shows up in `m_lastOpRadius` (TerrainComp.cs:130/374; the changelog measured the live world's largest at 3.0) -
`after` radius > 3.5 is a modded hoe.

### 3. BLOCKER - "Unreadable" writes are ignored but STORED: a version != 1 blob is an outright bypass (vanilla Load discards the version), and any undecodable/mismatched blob left in the server's copy turns the next innocent writer into a kick and re-installs the garbage

**Where:** TG.cs:243-247 (`!TryDecode(after) -> LogWarning ... - ignored, clients cannot load it either` and return), TG.cs:403-408
(`version != 1 -> return false`), TG.cs:248-250 (`haveBefore` false -> `CountChanges(null, _after)` counts every modified vertex
of `after`), TG.cs:369 (revert writes `before` back whatever it is), TG.cs:412-417 / 435-440 (any count up to 262,144 accepted).

**Decompile:** `TerrainComp.Load` (TerrainComp.cs:183-255): line 192 is `zPackage.ReadInt();` - the version is read and
DISCARDED, only `num != m_modifiedHeight.Length` (196-201) rejects. `ZDO.Deserialize` has already replaced the array
(ZDO.cs:985 -> ZDOExtraData.Add, ZDOExtraData.cs:179-182) before the postfix runs, and the server relays and saves whatever it
holds.

**Failure scenarios:**
- Bypass: a modded client sends the bulk blob with the version int set to 2 (or 7, or -1). `TryDecode` fails, the guard logs
  "unreadable ... ignored", every client `Load`s it fine and the ground changes for everyone; the server persists it. The
  "clients cannot load it either" premise is false for the version field.
- Trap: a hostile sends one blob that really is undecodable (bad gzip, truncated, or `n != 4225` which clients reject at
  TerrainComp.cs:197 but the guard accepts). It is stored. The next vanilla player who hoes that zone re-saves their good
  in-memory arrays: `before` fails to decode -> treated as "zone had no compiler" -> ALL of the zone's modified vertices count
  (any real base is > 400) -> that innocent is kicked and `Revert` puts the garbage back. Repeats for every later writer; an
  admin edit is the only way out. Same trap when `before` decodes with a different `HeightCount` (the `i >= before.HeightCount`
  branch at TG.cs:477 counts everything beyond it).

**Fix:** never keep bytes the clients would reject and never treat an undecodable `before` as empty. Concretely: decode without
the version test (or accept any version, matching Load); require `HeightCount == PaintCount == 4225` (the zone pitch^2 - the
server has no Heightmap but the constant is what every compiler on this world is; make it a config with 4225 default, or
learn it from the first compiler loaded from disk) and treat a mismatch as a hostile write: revert to `before` (or empty), flag
the sender. If `before` fails to decode, do not judge the sender at all - log it once, let the write stand (it is the good copy
coming back) - or better, treat the stored-garbage case as a one-off repair.

### 4. BLOCKER - The prefab check keys on the packet-supplied prefab; a compiler sent under another prefab hash carries a bulk TCData unjudged (every loaded TerrainComp still applies it), and the follow-up packet that restores the hash makes the guard revert the zone to EMPTY

**Where:** TGP.cs:50 (prefix: `__instance.m_prefab != hash -> __state = null`), TGP.cs:60 (postfix: same test on the value the
packet just wrote), TG.cs:369 (`before ?? EmptyTcData`).

**Decompile:** `ZDO.Deserialize` sets `m_prefab = pkg.ReadInt()` straight from the packet (ZDO.cs:958) - the client decides what
the server thinks the prefab is. On a client, `TerrainComp.Update -> CheckLoad` (TerrainComp.cs:74-80, 158-186) reads `TCData`
off its own ZDO by data revision and never looks at the prefab field; `ZNetScene` keeps an existing instance regardless of a
prefab change.

**Failure scenario:** packet 1: `_TerrainCompiler` ZDO, prefab hash = `Stone` (or 0), `TCData` = bulk edit, revision +1. Prefix:
server's prefab is the compiler, `__state` = good array. Postfix: prefab is now `Stone` -> return, no judgement. Server stores
and relays the bulk edit; every player with the zone loaded reloads it - the bulk edit is live and persisted (for later
visitors the ZDO now spawns a rock at the zone centre and the terrain edits are gone - griefing either way). Optional packet 2:
prefab back to `_TerrainCompiler`, same bulk bytes: prefix sees `Stone` -> `__state = null`; postfix sees compiler -> `before ==
null` -> everything counted -> `Revert(zdo, null, ...)` -> `EmptyTcData` -> the zone's ORIGINAL ground (the good array from
packet 1, which the guard already lost) is wiped by the guard's own revert. Two packets erase a base's terrain with the guard
on.

**Fix:** decide "is a compiler" from the SERVER's pre-packet knowledge, not the packet: capture in the prefix
`(wasCompiler = m_prefab == hash, oldArray = GetByteArray(TCData))` (cheap for every ZDO: one dictionary miss for the 99.9 % that
have no byte arrays) and judge in the postfix when `wasCompiler || nowCompiler` and the array reference changed. If
`wasCompiler && m_prefab != hash` after Deserialize, that is hostile by itself: put the prefab back (`SetPrefab`, ZDO.cs:554-560,
bumps the revision), revert the data, flag the sender. Keep `before` from the prefix in that case so the revert restores the
real ground.

---

## SHOULD-FIX

### 5. SHOULD-FIX - Old-format paint masks (width^2 = 4,096 entries) are diffed index-for-index against the 65x65 layout; on any world older than the paint-mask resolution change, the first hoe stroke in a previously painted zone counts every painted vertex twice and kicks a vanilla player, every time

**Where:** TG.cs:499-511 (paint diff by index `j` across both copies), TG.cs:441-460 (decode accepts any `m`).

**Decompile:** `TerrainComp.Load` (TerrainComp.cs:230-253): when `num2 == m_width * m_width` it REMAPS the old 64-pitch paint
arrays into the 65-pitch layout (`num6 = k - row` etc.), in memory only. The client's next `Save` (141-152) writes
`m_modifiedPaint.Length` = 4,225 with the remapped flags. Server `before` = 4,096-entry blob, `after` = 4,225-entry blob; every
painted vertex in rows >= 1 sits at index `r*64+c` before and `r*65+c` after -> one "was modified, now not" plus one "was not,
now is" per vertex. A 10x10 m cultivated patch is ~300 painted cells (7x7 squares) -> ~600 "changes" > 400 -> kick + revert to
the legacy blob -> the same happens to the next player, forever.

**Live impact:** none on VanillaBean01 (world created 2026-09-09; 251/251 compilers at 4,225). Real for any older world the
distributed mod lands on.

**Fix:** if `before.PaintCount == (isqrt(before.HeightCount) - 1)^2` and `after.PaintCount == before.HeightCount`, remap
`before`'s paint arrays with the same index rule as TerrainComp.cs:236-252 before diffing (or skip the paint diff for that write
and log it once). Cheap and exact.

### 6. SHOULD-FIX - The per-minute default (6,000) sits at or below what one vanilla client can produce, and the credit rule over-charges an innocent placer with the owner's own share

**Where:** WonderlandConfig.cs:302 (6000), TG.cs:64 (`VanillaOpVertexCap = 150`), TG.cs:270-272 (`credit = min(changed, 150)`
charged to the placer where `changed` includes the owner's own op(s) in the same write).

**Decompile/arithmetic:** 2.5 ops/s max (Player.cs:187, 1373) = 150 ops/min; 40-98 changed vertices per fresh-ground op
(finding 2) -> a road builder with good food and a fast hand is 6,000-14,700/min without any mod. Realistic stamina-bound rates
(~90-100/min) are 3,600-9,800. The window is 60 s rolling (TG.cs:60, 531-537), kick default on. Separately, when a write holds
the owner's own stroke plus a forwarded one, the placer is charged `min(changed,150)` = ~100 for a ~50-vertex op (TG.cs:270),
so a vanilla helper hoeing beside the owner at 60/min accumulates ~6,000 in the helper's window from 3,000 of their own work.

**Fix:** raise the default to >= 15,000 (the zones/min cap still bounds spread), or - with finding 2's `opsDelta` - count ops
rather than vertices per minute (vanilla ceiling 150 ops/min, hard to argue with); credit a placer `min(changed / opsDelta,
cap)` per forwarded op rather than a flat 150. Before enforcing on the live box, run a week in flag-only mode and log the
per-minute maxima of real players (`TerrainGuardKick=false` already exists for this).

### 7. SHOULD-FIX - `RoutedRPCData.m_senderPeerID` is taken from the client's bytes and never checked against the socket; a modded client can charge the credit to any victim

**Where:** TGP.cs:85 (`NoteForwardedOperation(rpcData.m_targetZDO, rpcData.m_senderPeerID)`), TG.cs:262-277 (the credited peer
is `GetPeer(foreign.sender)`).

**Decompile:** `RoutedRPCData.Deserialize` reads `m_senderPeerID = pkg.ReadLong()` (ZRoutedRpc.cs:33); `RPC_RoutedRPC`
(175-184) neither compares it with the `ZRpc` it arrived on nor overwrites it; `RouteRPC` (140-170) forwards it verbatim.

**Failure scenario:** attacker sends 60-100 `RPC_ApplyOperation` per minute (vanilla `mud_road` hash) to compilers owned by
various players, each stamped with the victim's `m_uid` as sender. Every owner applies and writes; each write credits the
"sender" `min(changed, 150)` -> the victim's window crosses 6,000 (or 15 zones, if the attacker spreads the targets) and the
victim is flagged/kicked with a Discord line, plus the owners' zones are reverted (TG.cs:272-275). Same hole lets a modded
client pass ModEnforcement's `HandleRoutedRPC` admin bypass by stamping an admin's uid (MEP.cs:119-133 looks the peer up by the
packet's sender id) - out of scope here but the same fix serves both.

**Fix:** add a prefix on `ZRoutedRpc.RPC_RoutedRPC(ZRpc rpc, ZPackage pkg)` that records the real sender
(`ZNet.instance.GetPeer(rpc).m_uid`) for the duration of the call, exactly like `BeginPacket`, and have the `RouteRPC` prefix
(and MEP's `HandleRoutedRPC` prefix) use that; ignore or kick on a mismatch (a vanilla client never sends a foreign sender id:
ZRoutedRpc.cs:124 sets it to `m_id`).

### 8. SHOULD-FIX - `TryDecode` runs `Utils.Decompress` unbounded on client-supplied bytes: a <= 512 KiB packet decompresses to hundreds of MB on the server, twice per write, repeatable every send tick

**Where:** TG.cs:402 (`new ZPackage(Utils.Decompress(bytes))`), called for `after` and `before`.

**Decompile:** `Utils.Decompress` (assembly_utils:12479-12486) is `GZipStream.CopyTo(MemoryStream)` with no limit; gzip's
ratio tops out near 1032:1, so a 400 KB blob (under the reliable-message cap noted in ZDO-WIRE-LIMITS-FACTS) expands to
~400 MB. The dedicated server never decompressed `TCData` before this guard; it is a new server-side DoS surface (the same bytes
would also hurt every vanilla client that loads the zone, which is an argument for reverting such a write, not for skipping it).

**Fix:** decompress with a hard ceiling (stream through `GZipStream.Read` into a fixed buffer, abort past ~1 MB - a full 4,225
compiler is ~110 KB raw) and treat "too big" as a hostile write (revert + flag), not as "unreadable, ignored".

### 9. SHOULD-FIX - `DataRevision += 4096` wraps when a modded client parks the revision near `uint.MaxValue`; the revert then goes out with a LOWER data revision and every connected client keeps the bulk data

**Where:** TG.cs:370.

**Decompile:** `ZDO.DataRevision` is `uint` (ZDO.cs:240). On a client, `RPC_ZDOData` takes a copy whose data revision is
`<=` its own only for the owner field (ZDOMan.cs:1176-1184) and skips `Deserialize`. The offender's packet sets the server's
revision to whatever it sent (1191) and the server relays it to the others at that value.

**Failure scenario:** offender sends the bulk edit at revision `uint.MaxValue - 100`; the server's `+4097` wraps to ~3,996; the
force-send reaches every peer with a newer OWNER revision (so `ShouldSend` is true, ZDOMan.cs:52-62) but an older data
revision -> they apply "owner = server" and keep the vandalised ground until they reconnect. The server's copy and the save are
correct; the screens are not.

**Fix:** saturate: `zdo.DataRevision = zdo.DataRevision > uint.MaxValue - 8192 ? uint.MaxValue : zdo.DataRevision + 4096`,
and log a revision that arrives above, say, `1u << 30` as hostile (vanilla revisions are small integers). The same wrap applies
to the VacuumEngine/HullBorrow idiom, but only a compiler is under a hostile client's direct revision control in practice.

### 10. SHOULD-FIX - After a flag the offender's window stays "over" for 60 s; in flag-only mode (`TerrainGuardKick=false`) that is a revert loop with a fresh audit line + Discord post every 10 s, and a falsely flagged vanilla player loses a whole minute of edits

**Where:** TG.cs:287-311 (the window still holds the flagged write's count; every later write, however small, is `overMinute`),
TG.cs:331-342 (cooldown reverts), TG.cs:343-358 (re-flag, re-kick, re-Discord after 10 s).

**Decompile:** the offender's client re-takes the compiler by packet (`ClaimOwnership`, ZNetView.cs:245-251 -> server
`SetOwnerInternal`, ZDOMan.cs:1180/1194 - the `ZDO.SetOwner` prefix never sees it), so the hold (TG.cs:219-226) only stops
`ReleaseNearbyZDOS` (ZDOMan.cs:967-993); it cannot stop the re-claim, and with kick off the loop is: write -> revert -> re-claim
-> write. Fine with kick on (gone in 1 s). With kick off, `AuditLog.Flag` + `NotifyDiscord` fire every 10 s per offender for
as long as they keep going, and an innocent who tripped the per-minute cap once gets every hoe stroke undone for 60 s.

**Fix:** on a flag, drop the flagged write's record (or clear the window) so subsequent writes are judged fresh; in flag-only
mode, rate-limit the audit/Discord path per peer (e.g. once per 5 min) and keep the per-write "also undone" line as the only
per-write output.

### 11. SHOULD-FIX - Unthrottled log lines per hostile packet

**Where:** TG.cs:245 (`LogWarning` per unreadable write - not gated by VerboseLogging), TG.cs:340 (`LogInfo` per cooldown
revert), TG.cs:325 (per admin write over a ceiling).

**Scenario:** a modded client can send a compiler write every 50 ms (ZDOMan.cs:903-925); 20 warnings/s into the BepInEx log
and `valheim_server.log` for as long as it likes, especially with kick disabled. Add a per-peer once-per-N-seconds gate for
the warning and the cooldown line (the audit file already carries the flag).

### 12. SHOULD-FIX - `Revert` on a compiler that is about to be re-destroyed, and a resurrected dead compiler judged against `before == null`

**Where:** TGP.cs:60-69 + TG.cs:231-283 run inside `zDO.Deserialize` at ZDOMan.cs:1197; the server's dead-ZDO check runs AFTER
it (ZDOMan.cs:1199-1203: `flag && m_deadZDOs.ContainsKey -> SetOwner(session); DestroyZDO`).

**Decompile:** a destroyed ZDO's id stays in `m_deadZDOs` (`HandleDestroyedZDO`, ZDOMan.cs:1060-1064); a client packet for it
goes through `CreateNewZDO(zDOID, vector)` (1189) -> `Initialize` -> `m_prefab = 0` (ZDO.cs:222, 242-250), so the prefix sees
prefab 0, `__state = null`, and the postfix judges the full content of a compiler the server had already destroyed. The
duplicate-compiler race in `TerrainComp.Awake` (TerrainComp.cs:57-62 destroys the incumbent via `ZNetScene.Destroy`, which sends
`DestroyZDO` only when the destroyer owns it, ZNetScene.cs:124-127) is the vanilla way to get here: peer B's last write of the
duplicate crosses A's destroy. Rare, but it is a false flag/kick of B for a compiler that never survives, and the guard's
`SetOwner`/`Set`/`ForceSendZDO`/`_holds` all run on a ZDO that is destroyed a few lines later.

**Fix:** in the postfix, skip judgement when `ZDOMan.instance.m_deadZDOs.ContainsKey(__instance.m_uid)` (publicized) - or
generally when the ZDO was created inside this packet AND the zone already has another compiler ZDO in its sector.

---

## NOTES

### 13. NOTE - Harmony correctness (Q1): all sound

- `Prefix(ZRpc rpc)` matches `RPC_ZDOData(ZRpc rpc, ZPackage pkg)` (ZDOMan.cs:1142); `Prefix(RoutedRPCData rpcData)` matches
  `RouteRPC(RoutedRPCData rpcData)` (ZRoutedRpc.cs:140); `ZdoSetOwnerPatch.Prefix(ZDO, long uid)` matches `SetOwner(long uid)`
  (ZDO.cs:1373). `[HarmonyPatch(typeof(ZDO), "Deserialize", typeof(ZPackage))]` is the only overload.
- `ZDO.Deserialize(ZPackage)` has exactly one caller in the assembly: ZDOMan.cs:1197 (world load uses `Load`/`LoadOldFormat`,
  the save path uses `Clone`). Nothing inside `RPC_ZDOData` pumps another RPC (`GetZDO`, `CreateNewZDO`, `AddIfPortal`,
  `DestroyZDO` only queues), so `_packetSender` can never be observed by a Deserialize outside the packet. The finalizer is
  belt-and-braces; it is correct (returns `__exception`, so `ZRpc.Update`'s `EndOfStreamException` -> `IncompatibleVersion`
  path at ZRpc.cs:149-160 is preserved). One consequence worth keeping in mind: ZRpc.Update catches every other exception per
  package (ZRpc.cs:158-161) and drops the REST of that ZDOData packet, so the postfix must never throw - it currently cannot
  (TryDecode is guarded, CountChanges is bounds-safe, KickClient has its own try/catch).
- New ZDO in the prefix: `ZDOPool.Create -> Initialize -> Valid = true -> m_prefab = 0` (ZDOPool.cs:12-17, ZDO.cs:222,
  242-250); `-1` is the invalid marker. So "prefab 0 in the prefix, hash in the postfix, old = null" is exactly right for 1.0.15.

### 14. NOTE - The diff mechanics (Q2/Q3): confirmed

- `ZDODataHelper.ReadData` (ZDODataHelper.cs:70-82) -> `ZDOExtraData.Add` (ZDOExtraData.cs:179-182) stores the NEW array from
  `pkg.ReadByteArray()`; the previous instance is never mutated. `Init` (ZDOHelper.cs:221-227) and `Reserve`
  (assembly_utils BinarySearchDictionary 351-357) never clear existing keys, so a packet without the TCData key (or with an
  empty byte-array section) leaves the old array in place -> `ReferenceEquals` -> no judgement. Correct.
- `ZDO.Set(int, byte[])` (ZDO.cs:454-460) -> `ZDOExtraData.Set` -> `InitAndSet` (ZDOHelper.cs:123-127) ->
  `BinarySearchDictionary.SetValue` (assembly_utils:321-344) compares with `m_values[num].Equals(value)` - reference equality for
  arrays - so putting the previous instance back (a different instance from the one Deserialize just stored) returns true and
  bumps the revision. `EmptyTcData` is a fresh instance. No silent no-send.
- `EmptyTcData` layout (TG.cs:377-395) is exactly `Load`'s read order (TerrainComp.cs:192-229): int, int, Vector3 (3 floats),
  float, int n, n bools, int m, m bools; `Load` returns true and zeroes level/smooth for every vertex; `m_paintMask` keeps stale
  colours but `ApplyToHeightmap` only applies flagged ones (TerrainComp.cs:300-303). Correct - given finding 3's count check.
- What the revert does downstream: every client, offender included, takes the copy (data revision newer -> full apply,
  ZDOMan.cs:1189-1197, owner applied unconditionally at 1194), `CheckLoad` reloads and pokes (TerrainComp.cs:158-181). The
  server's stored copy never holds the bulk edit across a send tick (the revert runs inside the same Deserialize call), so
  other peers only ever see the pre-write content at a higher revision - one harmless reload + grass reset. The offender's
  vanilla-path `Save` is a no-op (116) and its routed op goes to the server and is dropped (`HandleRoutedRPC` ->
  `FindInstance` null, ZRoutedRpc.cs:189-207, the lookup at 202). A WEC/IH client re-claims by packet - finding 10.
- `ShouldBlockOwnerChange` (TG.cs:219-226): only `ReleaseNearbyZDOS`'s peer pass can hand a server-owned compiler out (the
  server's own pass runs around its parked reference position, TERRAIN-COMPILER-AND-OPS-FACTS section 7, and finds nothing);
  the hold blocks it for 8 s, then vanilla gives it to the nearest peer. `newOwner == session` passes the guard's own
  `SetOwner`. The `zdo.GetOwner() == session` condition is right in the sense that once the offender re-took it by packet there
  is nothing left to hold.

### 15. NOTE - Attribution (Q4): RouteRPC runs for both target 0 and a target peer (ZRoutedRpc.cs:146-168), never for a
server-targeted RPC (183) - so an op to a server-owned compiler is not noted, which is fine (no write follows). A client
cannot launder a write by targeting itself: `foreign.sender != sender.m_uid` (TG.cs:265) refuses self-credit; targeting an
accomplice's op at its own compiler buys the accomplice at most 150 per write under the ceiling. The 3 s window and the
per-compiler purge are fine. Forgery of the sender is finding 7; the ceiling/coalescing gap is finding 1.

### 16. NOTE - Admin bypass (Q5): correct for the live adminlist. `ZNet.IsAdmin` (ZNet.cs:3072-3075) -> `ListContainsId`
(1383-1397): a Steam socket's `GetHostName()` is the bare Steam64 (ZSteamSocket.cs:441-447); `PlatformUserID.TryParse` fails
on it (no `_`, Splatform_PlatformUserID:98-120) so it is wrapped as Steam and matched against BOTH `Steam_7656...` and
`7656...` (1390). A PlayFab-backed socket returns `m_platformPlayerId.ToString()` = `Steam_7656...` (ZPlayFabSocket.cs:817-820),
which parses and matches the same two spellings. Console/Xbox ids go through `FilterPlatformUserID` (1391-1395). The identity
is the authenticated socket, not anything the packet carries; `TerrainGuard.IsAdminPeer` (TG.cs:541-545) does exactly this and
deliberately ignores `ModEnforcementAdminBypass` (its own switch) - matches the config text.

### 17. NOTE - Kick path (Q6): as designed. `KickClient` with `honourAdminBypass:false` (ME.cs:345-419) audits, sends
`RemotePrint` + `Error(ErrorVersion)` and sets `PeersToDisconnectAfterKick[peer] = now + 1` (ME.cs:413; vanilla reads it in
`ZNet.Update`, ZNet.cs:1270-1283). During that second the peer's further compiler writes hit the cooldown path and are undone
(TG.cs:331-342); small writes under the ceilings pass, harmlessly. `ZNet.Disconnect` (1239-1247) -> MEP `Patch_ZNet_Disconnect`
prefix -> `TerrainGuard.OnPeerDisconnected` removes the window (TG.cs:209-215); `RemovePeer` -> `RemoveOrphanNonPersistentZDOS`
(ZDOMan.cs:1472-1485) leaves persistent compilers alone. Reverted compilers stay server-owned with the reverted data until the
hold matures and `ReleaseNearbyZDOS` hands them to a nearby peer; the peer's other compilers keep a dead owner id until the
same pass reassigns them (`IsInPeerActiveArea` false for a departed uid). `ForceSendZDO(uid)` (ZDOMan.cs:1772-1778) queues the
blob to EVERY peer, including ones that never had the ZDO (`ShouldSend` is true for an unknown id, 52-62) - 20-60 KB x peers per
revert; harmless, but `ForceSendZDO(peerId, uid)` to the offender plus the normal sync for the rest would do.

### 18. NOTE - Cost (Q7): per received ZDO the prefix is a static null test and an int compare, plus one dictionary miss
(`GetByteArray`) only for compilers; nothing allocates per packet. Per compiler write: two gzip decodes (10-110 KB raw), two
4,225-iteration loops, well under a millisecond; the `Decoded` scratch is reused. Two caveats: a hostile count of 262,144
(TG.cs:66) grows the two static scratch sets to ~14 MB permanently - clamp `MaxVertexCount` to the zone pitch^2 (finding 3
makes that a rejection anyway) - and the unbounded gzip decode is finding 8.

### 19. NOTE - Position spoofing dodges the zones/min cap. The zone is derived from the ZDO position the packet supplied
(ZDOMan.cs:1195 `InternalSetPosition`; TG.cs:257). A modded client can stamp every compiler with one position (the loaded
`TerrainComp` instances on other clients still apply the data by revision; the server re-sectors the ZDO). It does not defeat
the per-minute vertex cap; note it in the config text or derive the zone from the compiler's first-seen position.

### 20. NOTE - Pacing under the caps is inherent: 399 vertices x 15 writes/min x 15 zones/min = 6,000/min = a zone and a half
flattened per minute, indefinitely, under the defaults. Finding 2's `opsDelta`/`m_lastOpRadius` signals shrink that a lot
(WEC/IH writes have `opsDelta == 0`; MDH writes carry the real radius), and they cost nothing extra to check.

### 21. NOTE - A one-packet terrain wipe the guard does not see (vanilla hole): `ZDO.Deserialize` takes `Persistent` from the
packet flags (ZDO.cs:955); a compiler sent with `Persistent = false` and the sender as owner is destroyed by
`RemoveOrphanNonPersistentZDOS` (ZDOMan.cs:1472-1485) the moment that peer disconnects, with `changed == 0` for the guard. Cheap
hardening in the same postfix: force `Persistent = true` back on any `_TerrainCompiler` (the setter is a flag write,
ZDO.cs:69-82; the server's copy is what the orphan sweep and the save read).

### 22. NOTE - `optterrain` is a non-cheat, network console command any vanilla client can run (Terminal.cs:510-514):
`TerrainComp.UpgradeTerrain` (TerrainComp.cs:800-894) folds legacy player `TerrainModifier`s into the compiler in ONE `Save`
(none exist on a 2026 world) and `Heightmap.UpdateTerrainAlpha` (Heightmap.cs:1198-1222) -> `UpdatePaintMask` (TerrainComp.cs:
755-772) rewrites the alpha of every modified paint vertex and `Save`s when any base alpha differs - both are `opsDelta == 0`
whole-zone writes by a vanilla client. Rare; worth a line in the config text and a reason to keep the absolute per-write cap
generous rather than tight.

### 23. NOTE - Innocent-owner side effect of a placer-triggered revert (TG.cs:272-275): the owner's compiler is taken by the
server for the 8 s hold and `ReleaseNearbyZDOS`'s 2 s cadence, so the owner's own strokes go nowhere for up to ~10 s (Save is
not-owner, routed ops hit the server and drop) and the owner's own ops inside the reverted write are lost. Acceptable, but the
class comment should say so; handing the compiler straight back to the owner peer (like `HullBorrow.HandBack`) instead of
holding it would remove the dead time when the offender was NOT the owner.

### 24. NOTE - Discord/config/migration (Q8): placeholders all replaced (TG.cs:566-574); `{zones}` is documented but not in
the default template; for a per-minute or per-zone flag the default line reads "... rewritten in one edit ... (limit
{limit})" with `{vertices}`=per-minute total and `{limit}`=per-minute limit (TG.cs:357) - wrong wording for two of the three
cases; give the template a `{what}` placeholder carrying the `what` string already built at TG.cs:313-317. Migration of the two
plant keys is right: `Bind` of the new keys runs first (WonderlandConfig.cs:297-298), `MigrateLegacyConfig` (379 -> 503-504)
lifts the old `12 - Security` orphans by exact definition, converts, clamps through the entry setter, saves. Hot-read is
consistent (`?.Value` at every use). `OnWorldReady` clears `_windows`/`_holds` but not `_foreignOps` (time-based, harmless).
All guard code runs on the main thread (RPC handling in `ZNet.Update`, `OnUpdate` from the plugin's Update); `DiscordWebhook.Send`
is fire-and-forget, `AuditLog.Flag` is try/caught.

### 25. NOTE - Out of scope but adjacent: ModEnforcement's `HandleRoutedRPC` whitelist never sees peer-targeted routed RPCs
(the server only forwards them, ZRoutedRpc.cs:179-184) and trusts the packet's `m_senderPeerID` for its admin bypass
(MEP.cs:119-133); finding 7's `RPC_RoutedRPC` prefix fixes the second and is the place to put a rate/whitelist check for the
first if wanted.

---

## Re-review of the rewritten build

Files re-read in full: `TerrainGuard.cs` (TG, 808 lines), `TerrainGuardPatches.cs` (TGP, 133 lines), `WonderlandConfig.cs`
section 19 (defaults 1500 / 15000 / 300 / 30, new `TerrainGuardMaxOpsPerMinute`), `SecuritySubsystem.cs` (4 TerrainGuard patch
classes at lines 25-28 - the RPC_ZDOData, Deserialize, RPC_RoutedRPC and RouteRPC hooks; the 5th in the message is presumably
`ZdoSetOwnerPatch`, unchanged), and `libs-Tools/TERRAIN-EDIT-DEFENCE-FACTS.md` (used for the op table and pace). The
scratchpad op dump (`terrainops.json`) confirms `m_placeDelay` 0.4, hoe/cultivator stamina 5, pickaxe 10.

Status of the original findings: 1, 2, 3, 4, 5, 6, 8, 9, 10, 11, 12 are addressed as described and I could not re-open them
by the original routes. 7 is addressed for attribution but its "forged -> ignore" choice re-opens finding 1 (R1 below).
Counts for this pass: 1 BLOCKER, 9 SHOULD-FIX, 8 NOTE.

### R1. BLOCKER - A forged-sender op is dropped from the credit but still forwarded; 25+ of them per write interval push the innocent owner over the absolute cap

**Where:** TG.cs:273-283 (`_routedSender != claimedSender` -> audit line, `return` - nothing noted), TGP.cs:121-129 (void
prefix - the op is still routed), TG.cs:404-407 + 414-416 (`placers` = 0 -> `ownMarks = changed`; `ownMarks > absoluteCap`).

**Decompile:** the owner's vanilla client applies every forwarded op with a registered hash (TerrainComp.cs:321-337), one
`Save` each, coalesced into one send (ZDOMan.cs:1076-1084). `mud_road_v2` on fresh ground marks 78 (fact sheet 4).

**Scenario:** a modded client sends 25 `RPC_ApplyOperation` per 50 ms at the victim's compiler with `m_senderPeerID` set to
any other uid. Every one is flagged in the audit file and forwarded; none is credited. The victim's next write:
`changed` ~ 25 x 60-78 = 1,500-1,950, `placers` 0, `ownOps` = min(opsDelta, 30) = 25, allowance = min(1500, 3250) = 1500,
`ownMarks` = changed > 1500 -> "vertices in one write (limit 1500)" -> the VICTIM is kicked and its zone reverted. This is
original finding 1 again with one byte changed in the packet.

**Fix:** credit the socket-verified peer - `NoteForwardedOperation(compiler, _routedSender)` whenever `_routedSender != 0`,
whatever the packet claims - and flag the forgery separately. Better still, make the RouteRPC prefix return `bool` and drop a
forged or over-rate forward (R9), so the victim's client is never hammered.

### R2. SHOULD-FIX - Placer credit lets an accomplice raise the per-write ceiling; the per-op test is unaffected but the absolute cap is

**Where:** TG.cs:405-407, 414, 418.

**Arithmetic:** with K placer entries, `ownOps = opsDelta - K`, `ownMarks = changed - 130K`, `allowance = (opsDelta - K) x 130`.
The per-op test `ownMarks <= allowance` reduces to `changed <= opsDelta x 130` - K cancels, no laundering there. The absolute
test is `changed - 130K <= 1500`, so K accomplice ops per write buy 130K extra vertices: K = 21 -> a full zone (4,225) in ONE
write from a modded owner that also fakes `opsDelta` = 30. The accomplice is charged 130 marks + 1 op per entry (TG.cs:433),
i.e. flagged after ~5 such writes per minute (15,000 / 2,730) and kicked - then reconnects with a fresh `m_uid` window.
Solo pacing is 1,500/write x 10/min; this raises it to ~5 zones/min per accomplice. Bounded, but it is exactly the "one
op's worth at most" rule the class comment promises, broken by count.

**Fix:** a per-sender burst rule at note time (R9): a vanilla client cannot exceed one op per 0.4 s (Player.cs:187, 1373), so
more than ~6 ops in 2 s from one peer to compilers is a bot - Stop that peer and stop noting its ops. With that, laundering
needs a separate vanilla-paced account per 2.5 ops/s and K = 21 needs eight of them.

### R3. SHOULD-FIX - Each placer entry is charged `min(marksPerOp, changed)` of the WHOLE write; in the Deep North that is 470 per routed op and a vanilla helper or walker is kicked

**Where:** TG.cs:433 (`Account(placer, Mathf.Min(marksPerOp, changed), 1, ...)`), TG.cs:80/386 (470 in Deep North).

**Decompile:** Deep North fireplaces instantiate `snow_fire`/`snow_fire_big` on EVERY client with the instance
(Fireplace.cs:148-151, 328-334; the interval is a prefab value the dumps do not include - please dump `m_snowMelterInterval`
for fire_pit / bonfire / hearth) and `snow_walk` fires once per metre on the walker's owner client (Character.cs:1692-1697);
every non-owner copy is routed to the compiler owner (TerrainOp.Awake -> ApplyOperation -> ZNetView.cs:331-334). A hearth
square is 441 paint marks (fact sheet 4), so any owner write that coalesces one has `changed >= 441`, and every OTHER routed
op noted in that window - a helper's 78-mark hoe stroke, a walker's 9-mark step - is charged 441-470.

**Scenario:** two players at a Deep North base with a burning hearth; the non-owner walks 65 m around it inside a minute
(65 `snow_walk` ops, 9 marks each) -> charged up to 65 x 470 = 30,550 > 30,000 -> kicked for walking, and the base's zone
reverted (`Stop(placer, ..., offenderOwnsIt:false)`). Outside the Deep North the same over-charge is 130 per op: a helper at
the 150/min hard cap in someone else's zone is billed 19,500 > 15,000 while the owner doing the same is billed ~11,700.

**Fix:** charge a routed op what THAT op can mark: the RouteRPC prefix has `rpcData.m_parameters` (fact sheet 5 gives the
exact read: int32 len, Vector3, bool [Vector3], int32 prefab hash -> `ObjectDB.instance.TryGetTerrainOp` -> radii -> the
table formula), store `marks` in `ForeignOp`, and credit/charge that. Cheap fallback: charge `changed / placers` capped at
`marksPerOp`. Rejecting an unregistered hash at the same spot (a modded op prefab) is free.

### R4. SHOULD-FIX - Deep North is decided at the zone centre; a snow op inside the biome lands in a compiler whose centre is outside and the owner is kicked for "op radius 10 m"

**Where:** TG.cs:385-387 (`WorldGenerator.IsDeepnorth(at.x, at.z)` on the compiler position), 410-412 (`LastOpRadius >
maxRadius + 0.01`), 386 (`marksPerOp` 130 vs 470).

**Decompile:** `IsDeepnorth` is a radial cut - distance from (0, -4000) > 12000 + 100 x angle noise (WorldGenerator.cs:773-777)
- and runs through zones. Fireplaces melt when THEIR position is Deep North (Fireplace.cs:148); `snow_fire_big` is r10
(`GetRadius` = the largest enabled radius, TerrainOp.cs:79-96), 441 marks; the compiler stores `m_lastOpRadius =
modifier.GetRadius()` and `m_lastOpPoint` (TerrainComp.cs:373-374). A hearth 20 m inside the boundary sits in a zone whose
centre can be 25 m outside it.

**Scenario:** the innocent owner of that boundary zone (a base on the Deep North's edge, exactly where players camp) gets
`maxRadius` 6 and `marksPerOp` 130 -> the first hearth tick is "op radius 10 m (vanilla tops out at 6)" -> kick + revert,
repeating every hearth interval for whoever owns the zone next.

**Fix:** decide Deep North from the OP: `IsDeepnorth(_after.LastOpPoint)` accepted only when the point is within 32 + radius
of the compiler centre (the blob carries the point; a modded client can only move it inside that box, which for a Meadows
zone is never Deep North) - or test the centre and the four zone corners and take the most permissive.

### R5. SHOULD-FIX - `ForeignOpSeconds` (3 s) is measured from the forward to the owner's write ARRIVAL; the stall that makes ops coalesce also delays the write past the window

**Where:** TG.cs:89, 397 (`now - foreign[i].At <= ForeignOpSeconds`), 244 (purge).

**Decompile:** coalescing happens while `GetSendQueueSize()` (unacked bytes, ZSteamSocket.cs:483) keeps `SendZDOs` from
sending (ZDOMan.cs:1076-1084) - i.e. exactly when the owner's link is stalled for seconds. Entries older than 3 s at arrival
are excluded, so their marks fall on the owner: `ownMarks = changed - 130 x recent`. The per-op test still passes (opsDelta
counts the stale ops), but the absolute cap does not: 20+ stale-only ops (a party hoeing for 3 s, then pausing, while the
owner's upload is stuck 6 s) -> `ownMarks` ~ 1,600 > 1500 -> innocent owner kicked.

**Fix:** keep entries until the owner's next write consumes them (the list is already purged on write, capped at 256) with a
generous age limit (20-30 s) rather than 3 s; nothing is lost by a longer window since credit is only ever one op's worth.

### R6. SHOULD-FIX - The vanilla handover race produces an `opsDelta` 1 write with two ops' marks plus one op's un-modify; that is 234 > 130 and a vanilla player is kicked

**Where:** TG.cs:389 (`opsDelta`), 407 (`allowance = ownOps x 130`), 713-716 and 734-737 (an un-modify flip counts 1, same
as a modify).

**Decompile (fact sheet 7.8):** A owns Z and hoes (rev 10 in flight); `ReleaseNearbyZDOS` (ZDOMan.cs:967-993) hands Z to B,
whose copy is rev 9; B clicks before A's rev 10 reaches it - B's local Save is rev 10 and the server's relay of A's rev 10 is
dropped at B (1176-1184: `<=`), so B's arrays never gain A's op; B's second click is rev 11 and is applied at the server:
`before` = A's rev 10, `after` = rev 9 + B's two ops -> 78 un-modify flips + 156 new = ~234 changed, `opsDelta` =
(N+2) - (N+1) = 1 -> "234 vertices for 1 op(s)" -> B kicked, both of B's ops reverted. Needs one click inside ~one RTT of a
handover; rare per handover, but handovers happen every time an owner walks out of a shared zone.

**Fix:** count `wasModified && !isModified` flips separately and keep them out of the per-op test (judge un-modifies only
against a looser bound, e.g. > 2 ops' worth, which still catches WEC `terrain reset`), or give the per-op test one op of
slack (`(ownOps + 1) x marksPerOp`). The absolute cap and per-minute caps are unaffected either way.

### R7. SHOULD-FIX - The Persistent pin is skipped by the postfix's early return; the DestroyZDO route needs no pin at all

**Where:** TGP.cs:86-89 (`WasCompiler == nowCompiler && ReferenceEquals(now, Before)` -> return before `OnCompilerWrite`),
TG.cs:349-352 (the pin lives inside `Judge`).

**Decompile:** `ZDO.Deserialize` takes `Persistent` from every packet (ZDO.cs:955); the setter is a pure flag write (69-82),
so the server's copy is what `RemoveOrphanNonPersistentZDOS` (ZDOMan.cs:1472-1485) and the save read. A packet for a known
compiler with the same prefab and NO TCData key (Deserialize is additive, so the old array reference survives) hits the early
return: `Persistent = false` sticks; the sender disconnects -> compiler destroyed, terrain history gone. The sender's own
client also destroys a non-persistent ZDO it owns when it walks out of range (ZNetScene.RemoveObjects 312-316) - and the
server never told it the flag went back, since the setter does not bump the revision.

**Fix:** pin `Persistent` in the postfix for every compiler ZDO before the early return (one bool test). Separately, note
that `RPC_DestroyZDO` -> `HandleDestroyedZDO` (ZDOMan.cs:1019-1065) has NO ownership check: one routed "DestroyZDO" from any
client deletes any compiler (or anything else) - a terrain wipe the guard cannot see. A ModEnforcement check "sender owns the
ZDO, or it is unowned" is vanilla-safe (`ZNetScene.Destroy` 116-130 and `RemoveObjects` only send destroys for owned ZDOs).
Out of the guard's scope, but it is the cheapest wipe left.

### R8. SHOULD-FIX - Two Stop paths bypass the admin exemption

**Where:** TG.cs:342-348 (re-label -> `Stop` directly), 362-366 (unreadable `after` -> `Stop` directly); `IsExempt` is only
consulted at 434 and 446.

**Scenario:** an admin's client mod that appends bytes to TCData (the decoder now rejects trailing bytes, TG.cs:669-673) or
re-labels a compiler gets the admin kicked, against `TerrainGuardAdminBypass`'s "accept every terrain edit from an adminlist
admin, whatever client mod produced it". No known mod does either today; the revert is still right for a non-admin.

**Fix:** run both through `IsExempt` (log and accept for an admin; for the unreadable case an admin's blob should still be
reverted rather than stored, since it breaks every client's Load - "accept, but restore the readable copy" is the honest
behaviour there).

### R9. SHOULD-FIX - No per-sender rate on forwarded ops; a spammer is only billed at the victim's next write and its ops are never dropped

**Where:** TG.cs:267-293 (note only), TGP.cs:121-129 (void prefix).

**Scenario:** 30 valid-hash ops per 50 ms at a victim-owned compiler: the victim's client does 30 `Save` + `Poke` per tick
(TerrainComp.cs:339-352 - a heightmap regenerate per op) until the spammer's per-minute bill (130 x 115 ops or 300 ops)
trips at one of the victim's writes, ~5-10 s later; then the spammer reconnects. With R1's forgery the victim is the one
kicked. A burst test at note time (> 6 ops / 2 s from one peer, or > 20 / 10 s) is the real bot signal, is independent of
anything the owner does, and lets the RouteRPC prefix (returning `false`) stop the forward before the victim's client sees it.

### Notes on the specific questions

- **(b)** `Prefix(ZRpc rpc)` matches `RPC_RoutedRPC(ZRpc rpc, ZPackage pkg)` (ZRoutedRpc.cs:175). `RouteRPC` is called
  synchronously inside it for `m_targetPeerID != m_id` (183-186), after the local `HandleRoutedRPC` for target 0 (179-182),
  so `_routedSender` is set for every forward that originates from a client packet. `RouteRPC` also runs from the server's
  own `InvokeRoutedRPC` (120-138; e.g. ClaimEcho's DestroyZDO echo, KickClient's Message) with `_routedSender` 0 - only an
  `RPC_ApplyOperation` would matter there and the server never sends one. `GetPeer(rpc)` cannot be null for a registered
  RoutedRPC (registered in `ZRoutedRpc.AddPeer` after PeerInfo). The finalizer clears it. Correct.
- **(c)** `ZDO.Persistent` set/clear is a flag write only (ZDO.cs:69-82): no revision bump, no dirty sector, not sent to
  clients until the next revision moves. `Deserialize` re-applies the packet's flag every time (955), so the pin has to run on
  every compiler packet - see R7 for the one path where it does not.
- **(d)** `Revert` order is right: `SetOwner` (owner rev +1), `SetPrefab` (`IncreaseDataRevision`, ZDO.cs:554-560 -> 578-585),
  `Set(TCData)` (+1), then the saturating `+4096` on the resulting value (TG.cs:549-557). A client's existing TerrainComp
  instance survives a prefab change: `ZNetScene` checks a ZDO's prefab only at creation (`IsPrefabZDOValid`/`CreateObject`,
  ZNetScene.cs:78-97) and `RemoveObjects` (300-320) removes by earmark, never by prefab; `CheckLoad` reads TCData by revision
  (TerrainComp.cs:158-169). So the original bypass was real and the re-label Stop is the right answer; the restored prefab
  reaches clients with the reverted data in the same force-send.
- **(e)** `Revert(offenderOwnsIt:false)`: `SetOwner(session)` passes `ZdoSetOwnerPatch` (`newOwner == session` -> not
  blocked, TG.cs:299); `SetOwner(owner)` passes when the compiler is not in `_holds` (this path never adds it) and is vetoed if
  an earlier Stop on the same compiler within HoldSeconds did add it - in which case it stays server-held, which is safe.
  Owner revision ends +2, `ForceSendZDO` serialises the ZDO's current owner (ZDOMan.cs:1125) so peers get owner = the innocent
  with the reverted data and a newer data revision; `RPC_ZDOData` applies the owner unconditionally on newer data (1194).
  Correct. Side effect worth a line in the comment: the packet's owner field is the WRITER's claim (fact sheet 2), so a modded
  writer can name any connected peer as "owner" and have the compiler handed to them - harmless.
- **(f)** Zero-op writes over 65 in vanilla besides `optterrain`'s legacy fold: none found. `UpdateTerrainAlpha` is alpha-only
  and the RGB-only compare ignores it (Heightmap.cs:1198-1222, TerrainComp.cs:755-772, TG.cs:746-749); the neighbour spread
  is <= one op's edge (TerrainComp.cs:604-639, 660-678, at most 21 for an r10 square); a spread-created neighbour compiler's
  first write is the same size with `before` null; paint-only Saves skipped by the hash (TerrainComp.cs:120-124) only make
  the next write's `opsDelta` larger; `SetSnowMask` has no caller. The one vanilla write that exceeds its op count is the
  handover race, R6 - `opsDelta` 1, not 0.

### Remaining NOTES

- N1. Absolute cap 1500 is the last false-positive path for a long stall (a 20+ op coalesce = 8+ s of flat-out hoeing, or
  ~13-19 s at sustained pace); a modded client already reaches 1500/write by faking `opsDelta`, so raising it to ~3000 costs
  no security (the per-minute cap is the real bound) and buys vanilla headroom.
- N2. Re-label INTO a compiler (`!wasCompiler && nowCompiler` on a foreign ZDO) or any second compiler ZDO with data in a
  zone that already has one: judged as a new compiler (fine), but on the next zone load vanilla's `TerrainComp.Awake`
  (57-62) destroys the incumbent instance and, if the loader owns it, the ZDO. Vanilla hole (a modded client can also just
  `CreateNewZDO`); worth a flag line when a second compiler ZDO with data appears in a populated zone, never a delete.
- N3. Log volume: the forged-sender `AuditLog.Flag` fires per op (TG.cs:280 - a file append per packet at 20/s), and the
  `OnCompilerWrite` catch logs a full stack per write (317). Throttle both per peer.
- N4. `Account(placer, ...)` is evaluated before the writer's exemption, so a vanilla helper who trips their per-minute inside
  an ADMIN's bulk write reverts the admin's write (TG.cs:426-439). Edge case; skip the placer revert when the writer is exempt.
- N5. `Stop` on the cooldown path reverts but does not re-check `kick` - fine; the Discord default template ends "Ground
  restored." even with `TerrainGuardRevert=false` (`{action}` covers kicked/flagged only).
- N6. `ops.RemoveAll(lambda)` in `OnUpdate` allocates a closure per compiler list every 5 s - negligible, but a `for` loop
  matches the rest of the file.
- N7. Per-write `changed == 0` returns before the radius test (TG.cs:380-383, 410): a blob with a 30 m radius and no data change
  is ignored, which is fine, but a re-encode carrying a modded `m_lastOpRadius` will be judged on its next real change - the
  radius is then the previous op's, not this write's. Cosmetic in the log line only.
- N8. Wiring: `SecuritySubsystem` registers the four TerrainGuard patch classes plus `ZdoSetOwnerPatch` via WaterBuoyancy; a
  failed `SafePatch` is a warning and the guard degrades silently (RPC_ZDOData missing -> nothing judged; RPC_RoutedRPC
  missing -> `_routedSender` always 0 -> R1's forgery check never fires). A one-line boot assertion that all four applied
  would make that visible.

---

## Third pass (build eaa39916)

Re-read in full: `TerrainGuard.cs` (1097 lines), `TerrainGuardPatches.cs` (152), `SecuritySubsystem.cs` (five TerrainGuard patch
classes, lines 25-29), `Core/Data/ZdoSpatialQuery.cs`. New prefab facts were read out of the 1.0.15 server bundle with the
documented UnityPy venv (`~/upy`, read-only; scratchpad `dump_fireplaces.py` / `fireplaces.json`), because the answers to
(d)/(e) depend on them:

| prefab | field | value |
|---|---|---|
| `fire_pit`, `bonfire`, `hearth` | `m_snowMelterInterval` (`snow_fire` r5 = 121 marks / `snow_fire_big` r10 = 441) | **0.2 s** |
| `fire_pit_iron` | same (`snow_fire`) | 2.5 s |
| `Player` | `m_deepSnowWalkObjDist` (`snow_walk` r1 = 9 marks) | **0.25 m** (the C# default is 1 m - the fact sheet's "one op per metre" is 4x off) |
| `Lox` / `Moose` / `Asksvin` | `m_deepSnowWalkObjDist`, run speed | 0.5 m; 7 / 12.6 / 9 m/s |
| `Sled` | `m_deepSnowWalkObj` (`snow_walk_medium` r3.2 = 49), every client | 1 m |
| `HouseFire` / `Fire` | `m_terrainHitSpawn` = `burn` (r3 = 49), once per fire object 5 s after Awake, every client | biomes 895 (all) / 607 (not Ashlands, Ocean) |

R1, R2, R4, R5, R6, R8 are closed as described. R3, R7 and R9 are implemented but each leaves a gap below. Counts for this
pass: 2 BLOCKER, 3 SHOULD-FIX, 6 NOTE.

### T1. BLOCKER - Deep North vanilla traffic exceeds every per-minute and burst ceiling: a sprinting owner, five lit fires, or any non-owner walking in a boundary zone is kicked

**Where:** TG.cs:92-93 (`BurstPlacements` 8 / 40), 316 (`deepNorth` for the burst from the TARGET's centre only), 337-347
(burst Stop), 634-637 (`changed == 0` returns BEFORE `_foreignOps` is consumed at 654-666), 691-704 (placer charge), 705
(owner `Account`), 737-740 (Deep North x3 marks / x5 ops), 85-86.

**Decompile + bundle:**
- Owner sprinting: `Character.cs:1692-1697` spawns `snow_walk` every `m_deepSnowWalkObjDist` = 0.25 m in deep snow on the
  character's owner client -> at 7 m/s that is 28 ops/s, each `DoOperation` (+1 `m_operations`, 9 marks while the snow
  channel still changes). The owner's own writes: 1,680 ops/min > the Deep North ops cap 1,500 (TG.cs:740) -> "terrain ops
  in the last minute" -> the zone OWNER is kicked and the zone reverted for running in their own snow.
- Owner with fires: `Fireplace.Awake` (148-151) `InvokeRepeating(UpdateSnowMelt, ..., 0.2 s)` on EVERY client with the
  instance, no owner gate; each tick is a `snow_fire`/`snow_fire_big` op (`TerrainOp.Awake -> ApplyOperation`), applied and
  saved locally by the compiler owner: 300 ops/min per lit fire pit, bonfire or hearth -> five lit fires = the 1,500 cap;
  marks 121-441 per tick while snow is melting or being re-laid (`snow_increase` weather ops) -> 132,000 marks/min per hearth
  against the 45,000 cap.
- Non-owner beside those fires: every client's tick is routed to the owner (ZNetView.cs:331-334), noted with the table marks
  (TG.cs:349-361) and charged at the owner's next write: 5 ticks/s x 441 = 132,300/min per hearth per spectator. Worse: a write
  with `changed == 0` (a fully melted square) returns at TG.cs:636 WITHOUT consuming the list, so up to 256 entries (TG.cs:357)
  pile up and land on the next write that changes anything - 256 x 441 = 112,896 in one go. The burst rule alone kicks a
  spectator at four lit fires: 5 ticks/s x 4 = 20 distinct frames/s = 40 placements in 2 s (TG.cs:338).
- Non-owner walking: 0.25 m spacing -> 16-28 ops/s; `PlacementCoalesceSeconds` merges those within 50 ms of the LAST ENQUEUED
  one (TG.cs:333), so a sprinter records a placement every ~72 ms = 28 per 2 s, a walker 32 per 2 s. Under 40 in a zone whose
  CENTRE passes `IsDeepnorth` (TG.cs:316); in a boundary zone (the coast every expedition lands on; `IsDeepnorth` is the radial
  cut at WorldGenerator.cs:773-777, the deep snow follows `Heightmap.FindBiome` per vertex) the limit is 8 -> every non-owner
  who walks is kicked within 2 s, and the R4 op-point test at TG.cs:641-643 does not reach the burst path. A rider (Moose 12.6
  m/s at 0.5 m + the player + a sled) is 35-40 placements per 2 s even in a true Deep North zone.

**Fix (three parts):**
1. Per-minute ops and marks do not describe the Deep North (fires, weather, creatures and footsteps are unbounded by player
   input). Skip both there - keep the per-write test (`opsDelta x 470`, radius <= 10), the absolute cap and zones/min - using
   the same op-point-or-centre test as Judge, and decide `deepNorth` in the burst path from the op position that
   `OpMarks` already reads (`parameters.ReadVector3()`), not the target's centre.
2. Burst-count and charge only player-tool op hashes (`mud_road_v2`, `raise_v2`, `path_v2`, `paved_road_v2`, `cultivate_v2`,
   `replant_v2`, `digg_v3`, `snow_shovel`, `snow_shovel_big`); note every other hash for credit only. The hash is in hand at
   TG.cs:386.
3. Consume `_foreignOps` on every write of that compiler, including `changed == 0` ones (the charge is already
   `min(marks, changed)` = 0 then).
Bonus worth taking: `snow_fire*`, `snow_tree` and `burn` are spawned on EVERY client, so the routed copies are exact duplicates
of the owner's own op - the server can drop them (return false) with no visible change and spare the owner's client a Save and
a heightmap regenerate per spectator per tick (five spectators = 30 Saves/s per hearth today). `snow_walk*` must still be
forwarded (a non-owner's trail exists only through routing).

### T2. BLOCKER - The DestroyZDO filter protects the server's copy but every OTHER client still destroys theirs, and nobody gets the compiler back

**Where:** TGP.cs:138-150 (prefix on `RPC_DestroyZDO`, replaces the local `pkg`), TG.cs:496 (`ForceSendZDO(peer.m_uid,
refused.m_uid)` with no revision change), 450-511.

**Decompile:** the client's batch is `InvokeRoutedRPC(0L, "DestroyZDO", pkg)` (ZDOMan.cs:1016). On the server `RPC_RoutedRPC`
(ZRoutedRpc.cs:175-187) runs `HandleRoutedRPC` first - where the prefix filters the INNER package handed to `RPC_DestroyZDO`
- and then `RouteRPC(routedRPCData)` (183-186), which serialises `data.m_parameters` (RoutedRPCData.Serialize 20-28 ->
`Write(ZPackage)` 65-70, a fresh `GetArray()`), i.e. the ORIGINAL batch, to every other peer. Their `RPC_DestroyZDO` ->
`HandleDestroyedZDO` (1031-1065) removes the compiler from their table and `ZNetScene.OnZDODestroyed` destroys the instance.
The force-send does not repair anyone: `AddForceSendZdos` (1327-1348) only inserts a ZDO the peer `ShouldSend` (52-62), and
the server's `ZDOPeer.m_zdos` still records the compiler at its current revisions (the server-side `HandleDestroyedZDO` that
would have cleared those entries was skipped by the filter) -> `ShouldSend` false -> removed from `m_forceSend` unsent. So
after a hostile destroy: the save is safe, the offender is kicked, and every player in the zone watches the ground go back to
base on the next heightmap regenerate until they relog. That is the grief, delivered.

**Fix:** filter at the `RoutedRPCData` level, before `RouteRPC` sees it - a prefix on `HandleRoutedRPC(RoutedRPCData data)`
(or on `RPC_RoutedRPC` with `ref ZPackage pkg`) that, for `m_methodHash == "DestroyZDO"`, rebuilds `data.m_parameters` as
`[int32 len][filtered inner]` so both the local handler and the broadcast carry the filtered batch; then bump the refused
compiler's `DataRevision` (saturating, as in `Revert`) and `ForceSendZDO(uid)` to ALL peers so anyone who lost it - including
the offender, if it turns out to be a vanilla client - re-creates it. Also force-send every refused id, not only the first
(TG.cs:475 `refused ??=`).

### T3. SHOULD-FIX - `burn` ops from a house fire count toward the spectators' burst

**Where:** TG.cs:318-347 (burst counts every routed op hash), bundle: `HouseFire.m_terrainHitBiomes` = all biomes,
`m_terrainHitDelay` 5 s, `Fire.Awake` (Fire.cs:101-104) on every client, no owner gate, `HitTerrain` (163-173) one `burn`
per fire object.

**Scenario:** a wooden base catching fire (vanilla 1.0 structure fires): every burning piece spawns one `burn` op on every
client 5 s after it ignited, at the ignition frame's phase. A blaze igniting more than eight pieces in any 2 s window has every
non-owner in the zone over the 8-placement burst -> `StopWithoutRevert` -> kicked for watching a fire. Same fix as T1 part 2
(tool hashes only), or the duplicate-drop.

### T4. SHOULD-FIX - Placer charge still bills the whole op's table marks per routed copy; outside the Deep North a hostile can also use environmental hashes as a 441-mark brush

**Where:** TG.cs:349 (`OpMarks` from the prefab settings, biome-blind), 698 (`min(marks, changed)`).

**Decompile:** `TryGetTerrainOp` (ObjectDB.cs:291-294) resolves any of the 28 registered hashes anywhere; the owner's vanilla
client applies `snow_fire_big` in a Meadows zone as a 21x21 Cultivate square (`PaintCleared`, `isChangingSnow` false at
TerrainComp.cs:502 -> ordinary lerp to `m_paintMaskCultivated`). A modded client sends 34 of them (8 per 2 s under the burst
rule = ~9 s) at a victim's compiler before its 15,000 marks trip, then reconnects: ~15,000 vertices cultivated per cycle in
someone else's base, the victim's write reverted each time it trips. Bounded, but the environmental hashes have no business
arriving from a client for a zone outside the biome that spawns them: refuse (return false) an environmental op whose target
zone is not Deep North (`snow_*`) / a fire-bearing biome (`burn`), and drop the every-client duplicates (T1 bonus).

### T5. SHOULD-FIX - `IsSoleCompiler` allocates and sweeps 3x3 sectors per compiler id in a destroy batch; `FindNear` builds a new `List<ZDO>` each call

**Where:** TG.cs:527-539, `ZdoSpatialQuery.FindNear` (Core/Data/ZdoSpatialQuery.cs:25-69: `new List<ZDO>()` per call,
`FindSectorObjects` over the 3x3 near sectors).

**Cost:** only for compiler ids, so normally never; but a modded client can send a batch of 10,000 compiler ids (any
`_TerrainCompiler` ZDOID it knows) per packet at 20 packets/s - each a sector sweep of the base's densest sectors. Cap the
number of compiler checks per batch (a vanilla batch never holds more than one or two) and reuse the raw list.

### Notes on the specific questions

- **(a)** `OpMarks` matches the wire exactly: client `InvokeRoutedRPC` -> `ZRpc.Serialize` writes the one `ZPackage` argument
  via `pkg.Write(ZPackage)` = int32 length + bytes (ZRpc.cs:329-331, ZPackage.cs:65-70); inner = Vector3, bool, [Vector3],
  int32 hash (TerrainComp.cs:310-317, TerrainOp.cs:62-66). On the server `m_parameters` is the product of `ReadPackage()`
  (ZPackage.cs:365-369, a new stream at position 0). Position safety: for a peer-targeted op nothing reads `m_parameters`
  before the RouteRPC prefix; for target 0 the server's `HandleRoutedRPC` runs first but `FindInstance` is null on a dedicated
  server so `ZRpc.Deserialize` (ZRpc.cs:411-413, `ReadPackage` from the current position) never runs; `RouteRPC` serialises
  with `GetArray()` (396-401), position-independent; the `finally SetPos(pos)` restores anyway. Correct. The table marks are
  >= the real footprint (the Raise/Smooth discs share a centre, `PaintCleared` marks the full square), so credit never
  under-covers an honest owner.
- **(b)** `Prefix(long sender, ref ZPackage pkg)` matches `RPC_DestroyZDO(long sender, ZPackage pkg)` (ZDOMan.cs:1019) and
  Harmony honours `ref` on a prefix parameter; the routed delegate (`Register<ZPackage>("DestroyZDO", RPC_DestroyZDO)`,
  ZDOMan.cs:204 -> `RoutedMethod<T>.Invoke`) calls the detoured method, so the replacement is seen. A client's batch always
  arrives through `RPC_RoutedRPC -> HandleRoutedRPC` (target 0, ZRoutedRpc.cs:179-182), inside the `_routedSender` window;
  `sender` is then the packet's `m_senderPeerID` (forgeable, correctly ignored). The server's own `SendDestroyed` (ZDOMan.cs:
  1003-1017: ClaimEcho's re-destroy, the plant guard, the vacuum) is `InvokeRoutedRPC(0L, ...)` handled locally OUTSIDE
  `RPC_RoutedRPC` with `sender` = the server's `m_id`; `GetPeer` returns null for it -> passed untouched (TG.cs:456-461).
  ClaimEcho's echo to a peer is peer-targeted -> `RouteRPC` only, never the server's handler. Correct - but see T2 for the
  broadcast and the force-send.
- **(c)** No vanilla compiler destroy reaches the refusal. `TerrainComp.Awake` (57-62) destroys the OTHER instance and, via
  `ZNetScene.Destroy` (116-130, owner-gated), the ZDO only when this client owns it; in every ordering the server then either
  already holds both ZDOs (the duplicate was created a send tick or more earlier - `IsSoleCompiler` false) or does not yet know
  the destroyed one (`GetZDO` null - not filtered; note `HandleDestroyedZDO` returns before `m_deadZDOs` for an unknown id,
  ZDOMan.cs:1037-1040, so the late `ZDOData` then resurrects the duplicate - vanilla, harmless). `ZNetScene.RemoveObjects`
  (300-320) destroys only non-persistent owned ZDOs; the server-side "invalid prefab" destroy (262-274) is the server's own;
  no client-side ZDO GC exists; `Destructible`/`WearNTear` are never on the compiler. WEC `object remove` is admin-only here.
- **(d)** Numbers above: sprint 28 ops/s (28 placements/2 s after coalescing), walk 32/2 s, Moose 25/2 s, rider+sled 35-40/2 s,
  a creature herd owned by the same peer 2-4 ops/m each. 40 is at the edge for a rider; 8 in a boundary zone kicks everyone.
  Creature ops are usually local (the same peer owns the zone and its creatures, ZDOMan.cs:967-993 gives both to the first
  peer in `m_peers` whose area contains them); a non-owner's own character is always its own, so its footsteps always route.
- **(e)** Yes, by a wide margin: interval 0.2 s (hearth/bonfire/fire_pit; 2.5 s for fire_pit_iron), 441 marks per
  `snow_fire_big` tick while snow changes = 132,300/min per hearth per spectator, plus the 256-entry backlog from
  `changed == 0` writes. See T1.
- **(f)** The remaining innocent-owner kicks are all in T1 (Deep North own-ops per minute, fires, sprinting); outside the
  Deep North I found none: forged and burst ops are no longer forwarded, credit is per-op and 30 s, un-modifies have one op of
  slack, and the absolute cap needs 20+ coalesced ops. The one non-owner false kick outside the Deep North is T3 (house fire).

### Remaining NOTES

- N1. The fact sheet's "one op per metre" for `snow_walk` should read 0.25 m for the player (0.5 m for creatures) - it changes
  its section 4 pace figures 4x.
- N2. `NoteForwardedOperation` looks the target up with `GetZDO` and falls back to `Vector3.zero` when the server does not know
  it yet (TG.cs:314-316): the op is then non-Deep-North for the burst test. Use the op position from the parameters.
- N3. The burst `StopWithoutRevert` keeps firing (quietly, cooldown) for as long as the queue stays over the limit, and every
  such op is dropped - after T1 this only affects real bots.
- N4. `FilterDestroy` reads the batch twice for the `keep` list (TG.cs:474, 513-525) - fine; but `refused` is only the first
  id, and a 2 m `IsSoleCompiler` radius assumes both compilers sit at the zone centre, which holds for vanilla
  (`Heightmap.GetAndCreateTerrainCompiler` instantiates at `transform.position`, Heightmap.cs:1357-1365).
- N5. `SecuritySubsystem` registers all five TerrainGuard classes; the boot assertion from the previous pass (N8) still applies
  - with `Patch_ZRoutedRpc_RPC_RoutedRPC_TerrainGuard` missing, `_routedSender` is 0 and a forged id is charged to whatever the
  packet claims (TG.cs:290).
- N6. Log volume is fine now; the one unthrottled line left is the `OnCompilerWrite` catch (TG.cs:563).

---

## Fourth pass (build 978810d9)

Re-read in full: `TerrainGuard.cs` (1171 lines), `TerrainGuardPatches.cs` (152), `SecuritySubsystem.cs` (five classes). Bundle
reads (read-only, `~/upy`, scratchpad `objdb_ops.py` / `op_parents.py`): `ObjectDB.m_terrainOps` on the server is exactly the
28 named ops; the bundle holds 31 `TerrainOp` components - the 28, a second `snow_increase` (same name, same hash), and TWO on
child objects literally named `GameObject` inside `snow_fire_big` (path 4143426320679960840) and `snow_fire`
(7949587282211095653): paint r4, Cultivate, strength -0.2, the melt core under the r10/r5 parent. T1, T3, T5 closed; T2 is
repaired by a different mechanism than described; T4's kick-on-classification opens two vanilla false kicks. Counts: 2
BLOCKER, 4 SHOULD-FIX, 6 NOTE.

### F1. BLOCKER - The unregistered-hash refusal kicks every vanilla client near a lit fire in the Deep North

**Where:** TG.cs:333-344 (`cls == OpClass.Unregistered` -> `StopWithoutRevert`), 425-481 (`ReadOp`), class comment at 291-294.

**Decompile + bundle:** `Fireplace.UpdateSnowMelt` instantiates `snow_fire`/`snow_fire_big` every 0.2 s on every client with the
instance (Fireplace.cs:148-151, 328-334). `Instantiate` runs `Awake` on the whole hierarchy, so the child's `TerrainOp.Awake`
(TerrainOp.cs:118-136) also calls `ApplyOperation`, and `Settings.Serialize` hashes the CHILD's own name (62-66:
`Utils.GetPrefabName(prefab.name)` -> "GameObject"). That hash is not in `m_terrainOpsByHash` (ObjectDB.cs:63-67), so vanilla
owners cancel it (TerrainOp.cs:68-77 - that is the "Failed to deserialize TerrainOp settings for prefab hash ... cancelling"
error a Deep North owner's log shows five times a second per lit fire). A NON-owner's copy is routed to the compiler owner
first: `ReadOp` -> `TryGetTerrainOp` false -> `Unregistered` -> the spectator is stopped and kicked, within 0.2 s of standing
near any lit fire_pit, bonfire, hearth or fire_pit_iron in someone else's Deep North zone. "A vanilla client never sends one"
is false.

**Fix:** never kick on a classification - drop the forward (return false, throttled log) and keep kicks for rates and writes.
If a modded op must be punished, punish the resulting WRITE (radius / marks), not the RPC.

### F2. BLOCKER - Deep snow, fireplaces and lava exist up to a zone beyond `IsDeepnorth` / `IsAshlands`; the biome checks kick the walker or spectator at every coastal base

**Where:** TG.cs:345-366 (`Snow && !IsDeepnorth(where)` / `Lava && !IsAshlands(where)` -> `StopWithoutRevert`).

**Decompile:** `Heightmap.GetBiome(point)` (Heightmap.cs:478-498) returns the corner biome with the largest distance weight, and
zone corners sit 32 m from the centre - so `FindBiome` says DeepNorth for points up to a zone past the radial cut at
WorldGenerator.cs:773-777 (`GetBiome(wx, wy)` at 779-833 puts DeepNorth strictly inside `IsDeepnorth`, but no runtime caller uses
that for snow). Deep snow spawns on `m_lastBiome == DeepNorth` (Character.cs:1685-1697; Vagon.cs:245-250), snow logs on
`m_biome == DeepNorth` (TreeLog.cs:94), fireplaces melt on `FindBiome(position) == DeepNorth` (Fireplace.cs:148) - all from the
corner-blended biome. Their ops carry a position where `IsDeepnorth` is false; the routed copies from a non-owner (walker,
sled, spectator of a fire) fail the check and the sender is kicked. Same shape for `digg_blobLavaExplosion` /
`digg_UnstableLavaRock` (Aoe on the explosion's owner client, Aoe.cs:632-639) at the Ashlands fringe (`IsAshlands`,
WorldGenerator.cs:751-755). The Deep North is reached by sea and its coast IS the fringe.

**Fix:** as F1 - drop, never kick; and make the biome test generous (op position OR any of the target zone's corners passes).

### F3. SHOULD-FIX - (i) The in-place batch edit never reaches the broadcast; the +1 bump and force-send are what repair the other clients

**Where:** TGP.cs:142-148, TG.cs:507-579 (comment "the same ZPackage instance is what RouteRPC broadcasts").

**Decompile:** `HandleRoutedRPC` -> `RoutedMethod<T>.Invoke(rpc, pkg)` -> `ZNetView.Deserialize` -> `ZRpc.Deserialize`
(RoutedMethod.cs:24-27, ZNetView.cs:336-342, ZRpc.cs:411-413): the `ZPackage` argument is `pkg.ReadPackage()`, a NEW ZPackage
over a copy of the inner bytes (ZPackage.cs:365-369). `RPC_DestroyZDO` therefore edits a copy; `data.m_parameters` is untouched
and `RouteRPC` (ZRoutedRpc.cs:183-186) serialises it unfiltered to every other peer, who destroy their compiler. What saves it:
`DataRevision + 1` makes `ShouldSend` true for every peer's stale record (ZDOMan.cs:52-62, 1327-1348), the destroy precedes the
resend on each ordered connection, and clients do not mark `m_deadZDOs` (1060-1064 is server-only), so they re-create it on the
next send tick; `TerrainComp.Awake -> CheckLoad -> Poke` restores the same data. Cost: a <=100 ms window in which any Poke shows
base terrain, and an owner op placed in that window makes a duplicate compiler that vanilla cleans up later (the duplicate
destroy then passes `IsSoleCompiler`). Acceptable, but the comment is wrong and the filter can be real: prefix
`HandleRoutedRPC(RoutedRPCData data)` for the DestroyZDO hash and assign `data.m_parameters = outer` (a class field;
`Write(ZPackage)` of the filtered inner), which the later `RouteRPC` then serialises.

### F4. SHOULD-FIX - (iv) With no per-minute ceiling in the Deep North a modded client flattens 30 zones a minute, or erases one base's ground continuously

**Where:** TG.cs:808-823 (marks and ops skipped when `deepNorth`), 742 (`allowance = min(1500, (ownOps+1) x 470)`), 735
(`opsDelta` from the client's own counter).

**Arithmetic:** a modded writer sets `m_operations += 3` per write -> allowance 1,500 marks per write, radius <= 10, at the
50 ms send cadence = 30,000 marks/s; a full zone in three writes, bounded only by 30 zones/min - or the same zone rewritten
forever (a base's ground wiped 1,500 vertices at a time, never tripping anything). Outside the Deep North the same client is
held to 15,000/min.

**Fix:** keep a per-minute ceiling on HEIGHT changes in the Deep North (every Deep North world op is paint-only except the
13-vertex smooth of `snow_increase*` - bundle settings; fires, walking, logs, shovels have `m_smooth`/`m_raise` off), and skip
only paint marks and ops there. `CountChanges` already walks the two halves separately (TG.cs:996-1034); return them as two
numbers. Paint-only griefing (cultivating/snowing a zone) stays bounded by zones/min - say so in the config text.

### F5. SHOULD-FIX - Deep North absolute per-write cap (1,500) trips on five melting fires in one coalesced write

**Where:** TG.cs:734, 749-752.

**Arithmetic:** each lit fire ticks every 0.2 s (bundle) on a distinct 21x21 square; while snow is on the ground every tick
changes up to 441 vertices. Any send gap >= 0.2 s (one RTT of `SendZDOs` back-pressure, ZDOMan.cs:1076-1084) folds one tick of
every fire into a single write: five fires = 2,205 changed, `credited` 0 (the owner's own copies), `ownMarks` 2,205 > 1,500 ->
"vertices in one write" -> the owner kicked during snowfall. Raise the Deep North per-write ceiling to a zone (4,500); F4's
height cap carries the security.

### F6. SHOULD-FIX - A house fire still kicks the owner on ops/min outside the Deep North

**Where:** TG.cs:367-373 (world ops "neither counted nor charged" - and not credited), 775 + 819-822 (owner charged `ownOps` =
`opsDelta - placers`, placers = tool ops only).

**Decompile + bundle:** `Fire.Awake` (Fire.cs:101-104) schedules one `burn` op per fire object 5 s in, on EVERY client with the
instance, `HouseFire` in all biomes. A non-owner's copy is routed and applied by the owner (a second `DoOperation`, +1
`m_operations`; the paint lerp saturates so `changed` stays ~49 per fire). With four spectators, 100 burning pieces in a minute
= 100 own + 400 routed = 500 ops in the owner's counter > 300 -> the OWNER kicked, its zone reverted mid-blaze.

**Fix:** drop routed `burn` (and `snow_tree`, `snow_fire*`) - they are exact duplicates of the op the owner's own client already
ran (every-client spawn), so nothing visible is lost and the owner's client is spared a Save per spectator per fire; and lift
`TerrainGuardMaxOpsPerMinute` to ~600 (still 4x a tool's hard cap) for large single-client blazes.

### Notes on the specific questions

- **(i)** Covered in F3: the handler reads a copy at position 0 (`ReadPackage` builds a fresh stream), the local filter works,
  the broadcast is unfiltered, the resend repairs it.
- **(ii)** Yes - F1 (vanilla's own fireplace child op) and F2 (biome fringe). Client/server ObjectDB mismatch is otherwise
  impossible (same bundle, network version gate); a modded op prefab is the intended case. Also `ReadOp` returns
  `Unregistered` when `ObjectDB.instance` is null or on any exception (TG.cs:427-430, 473-476) - make "cannot classify" a
  drop, not a kick.
- **(iii)** Bombs are safe under 8/2 s: `digg_siegebomb` / `digg_bombdynamite` spawn from `Aoe.m_spawnOnHitTerrain` on the
  explosion owner's client (Aoe.cs:632-639, `Attack.SpawnOnHitTerrain`), one per explosion, `m_hitTerrainOnlyOnce`; a thrower
  manages ~1/s, a catapult one per several seconds. Coalescing at 50 ms merges the 2-4 zone-edge copies.
- **(iv)** Yes - F4 and F5.
- **(v)** Remaining innocent kicks: F1, F2 (non-owners), F5, F6 (owners). Tool-op bursts, placer credit, forged senders, the
  30 s window and the one-op slack are sound; I found no innocent-placer kick from tool ops.

### Remaining NOTES

- N1. `snow_increase` (weather) and `snow_decrease*` have no first-level script reference in the bundle (EffectList entries);
  their spawn positions relative to the player are unverified. If they spawn beyond 42 m of the target centre the fallback to
  the centre (TG.cs:345-346) is fine; at the fringe they hit F2.
- N2. Vanilla logs "Failed to deserialize TerrainOp settings" every 0.2 s per lit Deep North fire on the compiler owner (the
  child op) - a vanilla bug worth a line in the fact sheet; the melt core never applies anywhere.
- N3. `PlayerToolOps` lists the pre-1.0 `TerrainModifier` piece names (`mud_road`, `raise`, ...) - those are pieces, never
  `TerrainOp`s, so the entries are inert; harmless.
- N4. `FilterDestroy` `pkg.Clear()`/rewrite on the handler's copy is correct for the local handler (ZPackage.Clear resets the
  stream; `SetPos(0)` before the original reads).
- N5. `ZdoSpatialQuery.FindNear` still allocates its `raw` list per call (Core/Data/ZdoSpatialQuery.cs:35) - <= 8 per batch
  now, fine.
- N6. The class comment (TG.cs:291-294) and the changelog should say that world ops from clients are dropped/credited, not
  "not forwarded + stop", once F1/F2 are in.

---

## Fifth pass (build 89a9b888)

Re-read in full: `TerrainGuard.cs` (1199 lines), `TerrainGuardPatches.cs` (155; the `RPC_DestroyZDO` prefix is gone, a
`HandleRoutedRPC` prefix filters `DestroyZDO`), `SecuritySubsystem.cs` (five classes), config (`TerrainGuardMaxOpsPerMinute` 600).
Bundle (read-only, scratchpad `op_refs_deep.py`, nested references included): `snow_increase`, `snow_decrease`, `snow_walk_big`,
`snow_walk_huge` and `digg_bombdynamite` are Piece prefabs with NO reference anywhere in the bundle - there is no weather snow
op; `snow_decrease_firepit_placed_large/small` are the `Piece.m_placeEffect` of hearth/bonfire and fire_pit (spawned once, on
the placing client). F1-F6 are closed. Counts: 0 BLOCKER, 1 SHOULD-FIX, 4 NOTE.

**Plainly: I found no remaining false-kick path for a vanilla client, and no innocent-placer kick. The only innocent-owner
exposure left is the one the author accepted in the third pass - the non-Deep-North absolute per-write cap (1,500) on a vanilla
client whose upload stalls 8+ s while hoeing at the hard cap - plus a blaze of more than 600 pieces igniting inside one
minute against the 600 ops/min ceiling (the owner's own `burn` copies only, now that spectators' are dropped).**

### G1. SHOULD-FIX - A peer-targeted `DestroyZDO` bypasses the filter: the server never handles it, only forwards it

**Where:** TGP.cs:139-153 (the filter runs in `HandleRoutedRPC`, which the server reaches only for `m_targetPeerID == 0` or
== its own id, ZRoutedRpc.cs:179-182); TGP.cs:123-137 (the `RouteRPC` prefix handles `RPC_ApplyOperation` only).

**Decompile:** a routed packet with `m_targetPeerID` = another peer is forwarded verbatim (183-186 -> 146-153); the receiving
client's `RPC_RoutedRPC` handles any global routed method, `DestroyZDO` included (ZDOMan.cs:204), and `HandleDestroyedZDO`
(1031-1065) removes the ZDO and its instance. A modded client can therefore send one `DestroyZDO` batch per connected peer
naming the compiler (or anything): every victim drops its copy and sees base terrain at the next regenerate; the server's copy
and the save are untouched and nothing bumps the revision, so the victims get it back only on the next edit of that compiler
or a relog. Same family as T2, one hop sideways.

**Fix:** in the `RouteRPC` prefix, for `m_methodHash == DestroyZDO` from a non-admin socket peer, run the same `FilterDestroy`
on `rpcData` (rewrite `m_parameters` before `Serialize`); no bump or force-send is needed because nobody destroyed anything.

### Notes on the specific questions

- **(1)** Correct. `RoutedRPCData.Deserialize` builds `m_parameters` with `ReadPackage()` = `new ZPackage(bytes)`, position 0
  (ZRoutedRpc.cs:37, ZPackage.cs:32-38, 365-369); nothing reads it before `HandleRoutedRPC`; the handler's copy is
  `ZRpc.Deserialize -> pkg.ReadPackage()` from the CURRENT position (RoutedMethod.cs:24-27, ZNetView.cs:336-342,
  ZRpc.cs:411-413), which the prefix leaves at 0 after `Clear()` (length 0, position 0, ZPackage.cs:426-431) + `Write(filtered)`
  + `SetPos(0)`; `RouteRPC` then serialises `GetArray()` of the same instance (ZPackage.cs:65-70, 396-401) - the rewritten
  bytes. The server's own `SendDestroyed` reaches the prefix with `_routedSender` 0 and `m_senderPeerID` = its session id,
  `GetPeer` null, untouched.
- **(2)** The drop is safe. Ownership needs the compiler inside the peer's 1.5-zone active square (`PointInsideActiveArea`,
  ZNetScene.cs:390-405; 1 zone when the synced near distance is 1), i.e. the compiler's zone within +-1 of the peer's; the
  spawner (Fire, Fireplace, TreeLog - all networked near objects) sits in that zone or one over (op reach <= 10 m); and
  instances exist for everything within the near simulation distance, 2 zones at the shipped default (ZNetScene.cs:165/365 ->
  `FindSectorObjects`). So the owner always has the spawner's instance and runs its own copy. The one exception is a server
  run at simulation distance 1 (3x3 instances, +-1 ownership) with a fire in the zone beyond: that owner lacks the instance,
  and the routed copies it would have needed are now dropped - a missing melt (self-heals next 0.2 s tick once anyone closer
  owns the compiler) or a missing one-shot `burn` / `snow_tree` mark. Cosmetic; if it matters, forward every-client ops only
  when the op position's zone differs from the compiler's.
- **(3)** 15,000 holds with a huge margin. The only height-moving Deep North world ops are `snow_increase_roller`
  (SnowRoller `m_spawnWhenDestroyed`), `snow_increase_tree` (snowballbig_projectile `m_randomSpawnOnHit`) and
  `snow_increase_treesmall` (SnowFirTree_small `m_spawnWhenDamaged`) - smooth r2 = 13 vertices each, one per event; the
  weather spawns nothing (bundle). A hundred such events a minute is 1,300; a hoe smoothing at the hard cap is 4,350. Fires,
  walking, sleds, logs and shovels are paint-only.
- **(4)** Every kick site re-traced (TG.cs:393 tool burst, 608 sole-compiler destroy, 679 re-label, 701 unreadable, 789 placer
  per-minute, 803 writer): tool burst needs > 8 distinct placements in 2 s from one socket peer (hoe 5 + bombs 2 at the hard
  caps; zone-edge copies share a frame and coalesce); the destroy refusal is unreachable from vanilla (`TerrainComp.Awake`
  removes the client-created duplicate, which the server already holds beside the real one, or does not know at all);
  re-label/unreadable need a non-vanilla packet; the placer per-minute now counts only tool ops (<= 150/min x 78);
  the writer per-write has the one-op slack and the Deep North zone-sized cap, per-minute is height-only there and
  15,000/600 elsewhere. `NearDeepNorth` (TG.cs:479-492) samples +-64 m in the eight directions, which reaches past the 45 m
  corner-blend fringe from any direction of the radial cut (worst case 64 x cos 22.5 = 59 m).

### Remaining NOTES

- N1. Deep North paint-only griefing remains by design: a modded client can rewrite a zone's snow/cultivate channel (deep
  snow slows movement) at up to a zone per write, bounded only by 30 zones/min. Say so in the config text.
- N2. The `HandleRoutedRPC` prefix order relative to ModEnforcement's (which returns false for unwhitelisted methods) does
  not matter - `DestroyZDO` is whitelisted; a false-returning prefix would only skip a batch that is being kicked anyway.
- N3. `_opMarks` caches `(marks, cls, name)` per hash for the session; `OnWorldReady` clears it - fine.
- N4. The fact sheet should record: no weather snow op exists; `snow_decrease_firepit_placed_*` are placement effects; the
  fireplace melt prefabs carry an unregistered child op that vanilla cancels; player snow_walk spacing is 0.25 m.
