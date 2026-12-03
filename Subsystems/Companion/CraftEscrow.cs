using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AliceLink;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Subsystems.BarrkBot;
using Wonderland.Core.Data;
using Wonderland.Subsystems.ItemFlow;
using Wonderland.Subsystems.Security;
using Wonderland.Subsystems.Storage;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>Stacks taken from ONE chest for a reservation, held until the reservation is spent or handed back.</summary>
    internal sealed class HeldStacks
    {
        public ZDOID Chest;
        public Vector3 ChestPos;

        /// <summary>What is still owed to the world from this chest. Emptied as the refund lands.</summary>
        public List<ItemDrop.ItemData> Items = new List<ItemDrop.ItemData>();
    }

    internal sealed class Escrow
    {
        public uint Id;
        public long PeerUid;
        public long PlayerId;
        public string PlayerName = "";
        public CraftPurpose Purpose;
        public long DebitUtcTicks;
        public float ExpiresAt;
        public readonly List<HeldStacks> Held = new List<HeldStacks>();

        /// <summary>realtimeSinceStartup at which the refund began; negative while the ticket is live.</summary>
        public float RefundSince = -1f;

        public float NextRefundTry;
        public string Reason = "";

        public bool Refunding => RefundSince >= 0f;

        public int TotalItems()
        {
            int n = 0;
            foreach (HeldStacks h in Held)
            {
                foreach (ItemDrop.ItemData item in h.Items)
                {
                    n += item.m_stack;
                }
            }
            return n;
        }
    }

    /// <summary>
    /// Escrow for crafting and building from chests. ZERO ITEM LOSS is the rule every line here answers to.
    ///
    /// A reservation takes the materials out of the chests in ONE step (CompanionCrafting) and holds exactly what it
    /// took, per source chest, here. The client never receives them: it counts bag + escrow, consumes its own share
    /// of the bag when vanilla spends the materials, and then Commits - "the escrowed share was used, forget it".
    /// Anything else - Cancel, the ticket's expiry, the player disconnecting, the server shutting down, the link being
    /// switched off - hands the stacks back:
    ///   1. the chest they came from, when it still exists and nobody has it open (a refund never writes a chest a
    ///      player is using: it waits, up to RefundDeferSeconds, then moves on);
    ///   2. otherwise the nearest sibling container within SiblingRadius that has room;
    ///   3. otherwise the ItemCache, which never says no (and /comehere or the Alice key brings it home).
    /// Add-then-remove, always: the escrow (memory AND the journal file) exists before the first chest is written,
    /// and a refund removes a stack from the escrow only after the chest write that took it. A refund that cannot
    /// complete stays in the escrow and is retried, it is never dropped.
    ///
    /// The journal (Wonderland.CraftEscrow.&lt;world&gt;.dat, rewritten whole on every change) records each open
    /// ticket's stacks per chest with the UTC time of the debit. It exists for one situation, a server crash. The
    /// world save and this file are separate: after a crash the world comes back as of its last save. ZNet.WorldSaveStarted
    /// stamps the journal with the moment the latest save began (a save is a snapshot taken at its start). On the next
    /// boot an entry debited at or before that stamp is in the saved world - the chests lack the items - so it is
    /// refunded (chest, sibling, cache); an entry debited after it was never saved - the chests still hold the items -
    /// so it is dropped, and refunding it would DUPLICATE. The one case left is a crash during a save that never
    /// finished: the stamp is of that unfinished save, so an entry debited just before it is refunded although the
    /// older world still has the items - a duplicate, never a loss, by choice.
    ///
    /// The journal names each chest by its POSITION, never by its ZDOID: a ZDOID is renumbered every time the world is
    /// loaded (ZDO.Load), so after the restart the id in the file names some other object - a tree, another player's chest -
    /// and a refund written there would be lost or misdelivered. The id is still written (for whoever reads the file) and is
    /// not read back; Recover finds the container within a quarter metre of the recorded position (ZdoPersistKey), and a chest
    /// that is not there (destroyed, a hull that has sailed off) sends its stacks to a neighbour or the item cache.
    ///
    /// The residue of the whole design, stated once: a craft that finished and was committed in the instant the
    /// connection died is refunded when the escrow is not found committed - a duplicate of one craft's escrowed
    /// share, logged with the player and items. Never a loss.
    /// </summary>
    internal static class CraftEscrow
    {
        private const float TickInterval = 0.25f;
        private const float ExpiryGraceSeconds = 2f;
        private const float RefundDeferSeconds = 10f;
        private const float RefundRetrySeconds = 1f;
        private const float SiblingRadius = 25f;
        private const int InventoryWidth = 16;
        private const int InventoryHeight = 64;
        private const float FlagWindowSeconds = 600f;
        private const int FlagAfterExpiries = 8;

        private static readonly Dictionary<uint, Escrow> _open = new Dictionary<uint, Escrow>();
        private static readonly List<uint> _scratch = new List<uint>();
        private static readonly Dictionary<long, List<float>> _expiries = new Dictionary<long, List<float>>();
        private static uint _nextId = (uint)(Environment.TickCount & 0x7FFF0000) | 1u;
        private static long _lastSaveStartTicks;
        private static float _timer;
        private static bool _journalFailedLogged;
        private static bool _recoverPending;

        public static int OpenCount => _open.Count;

        public static int OpenCountFor(long peerUid)
        {
            int n = 0;
            foreach (Escrow e in _open.Values)
            {
                if (e.PeerUid == peerUid && !e.Refunding)
                {
                    n++;
                }
            }
            return n;
        }

        public static uint NextId()
        {
            uint id = _nextId++;
            if (id == 0u)
            {
                id = _nextId++;
            }
            return id;
        }

        // ---------------------------------------------------------------------------------------- lifecycle

        /// <summary>Registers a reservation. Called BEFORE the first chest is written; the journal has it on disk when this returns.</summary>
        public static void Open(Escrow e)
        {
            _open[e.Id] = e;
            WriteJournal();
        }

        /// <summary>
        /// A reservation failed part-way through writing its chests: forget the shares of every chest whose write never
        /// started. Those chests still hold their items, so handing the share back would add them a second time. The
        /// journal is rewritten before the refund begins.
        /// </summary>
        public static void DropUntouched(Escrow e, HashSet<ZDOID> writeStarted)
        {
            e.Held.RemoveAll(h => !writeStarted.Contains(h.Chest));
            WriteJournal();
        }

        /// <summary>The escrowed share was used: forget it. Only the ticket's own player may; a ticket already being handed back is gone.</summary>
        public static bool Commit(uint id, long peerUid)
        {
            if (!_open.TryGetValue(id, out Escrow e) || e.PeerUid != peerUid || e.Refunding)
            {
                return false;
            }
            _open.Remove(id);
            WriteJournal();
            int spent = e.TotalItems();
            WonderlandDebug.LogInfo($"[CraftEscrow] #{id} {e.PlayerName} ({e.Purpose}): committed, {spent} item(s) spent.");
            try
            {
                BarrkBotActivity.OnMaterialsUsed(e.PlayerId, e.PlayerName, spent); // the server's own action: a server-measured figure
            }
            catch (System.Exception ex)
            {
                WonderlandDebug.LogWarning($"[CraftEscrow] statistics hook failed: {ex.Message}");
            }
            return true;
        }

        /// <summary>The craft or placement did not happen: hand the escrow back. Idempotent for a ticket already on its way back.</summary>
        public static bool Cancel(uint id, long peerUid)
        {
            if (!_open.TryGetValue(id, out Escrow e) || e.PeerUid != peerUid)
            {
                return false;
            }
            if (!e.Refunding)
            {
                StartRefund(e, "cancelled");
            }
            return true;
        }

        public static void OnPeerDisconnected(long peerUid)
        {
            if (_open.Count == 0)
            {
                return;
            }
            _scratch.Clear();
            foreach (Escrow e in _open.Values)
            {
                if (e.PeerUid == peerUid && !e.Refunding)
                {
                    _scratch.Add(e.Id);
                }
            }
            foreach (uint id in _scratch)
            {
                StartRefund(_open[id], "player disconnected");
            }
            _expiries.Remove(peerUid);
        }

        public static void OnUpdate(float dt)
        {
            if (_recoverPending && ZdoPersistKey.WorldReady)
            {
                Recover(); // the world was not queryable when the world-ready hook fired: the journal is read now
            }
            if (_open.Count == 0)
            {
                return;
            }
            _timer += dt;
            if (_timer < TickInterval)
            {
                return;
            }
            _timer = 0f;
            float now = Time.realtimeSinceStartup;
            _scratch.Clear();
            _scratch.AddRange(_open.Keys);
            foreach (uint id in _scratch)
            {
                if (!_open.TryGetValue(id, out Escrow e))
                {
                    continue;
                }
                if (e.Refunding)
                {
                    if (now >= e.NextRefundTry)
                    {
                        TryRefund(e, now, force: false);
                    }
                }
                else if (now > e.ExpiresAt + ExpiryGraceSeconds)
                {
                    NoteExpiry(e, now);
                    StartRefund(e, "expired");
                }
            }
        }

        /// <summary>Hands back every open ticket at once, for a shutdown or the link being switched off. A chest that is busy
        /// is not waited for: its stacks go to a sibling or the cache straight away.</summary>
        public static void RefundAllNow(string reason)
        {
            if (_open.Count == 0)
            {
                return;
            }
            float now = Time.realtimeSinceStartup;
            _scratch.Clear();
            _scratch.AddRange(_open.Keys);
            int n = 0;
            foreach (uint id in _scratch)
            {
                if (_open.TryGetValue(id, out Escrow e))
                {
                    if (!e.Refunding)
                    {
                        e.RefundSince = now - RefundDeferSeconds - 1f; // no waiting: past the deferral window
                        e.Reason = reason;
                    }
                    TryRefund(e, now, force: true);
                    n++;
                }
            }
            WonderlandDebug.LogAlways($"[CraftEscrow] {reason}: {n} open reservation(s) handed back.");
        }

        private static void NoteExpiry(Escrow e, float now)
        {
            if (e.PlayerId == 0L)
            {
                return;
            }
            if (!_expiries.TryGetValue(e.PeerUid, out List<float> times))
            {
                times = new List<float>();
                _expiries[e.PeerUid] = times;
            }
            times.RemoveAll(t => now - t > FlagWindowSeconds);
            times.Add(now);
            if (times.Count == FlagAfterExpiries)
            {
                AuditLog.Flag("CraftEscrow", e.PlayerName, $"{FlagAfterExpiries} crafting/building reservations expired uncommitted within {FlagWindowSeconds / 60f:0} minutes (a client that reserves and never spends or cancels) - each was handed back to the chests", e.PlayerId, ZNet.instance?.GetPeer(e.PeerUid)?.m_socket?.GetHostName());
            }
        }

        // ------------------------------------------------------------------------------------------ refund

        private static void StartRefund(Escrow e, string reason)
        {
            e.RefundSince = Time.realtimeSinceStartup;
            e.Reason = reason;
            e.NextRefundTry = 0f;
            TryRefund(e, e.RefundSince, force: false);
        }

        private static void TryRefund(Escrow e, float now, bool force)
        {
            bool pastDeferral = force || now - e.RefundSince >= RefundDeferSeconds;
            int refundedToChest = 0;
            int toSibling = 0;
            int toCache = 0;

            for (int i = e.Held.Count - 1; i >= 0; i--)
            {
                HeldStacks h = e.Held[i];
                if (h.Items.Count == 0)
                {
                    e.Held.RemoveAt(i);
                    continue;
                }

                ZDO chest = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(h.Chest) : null;
                if (chest != null && chest.IsValid())
                {
                    if (ZdoInventoryIO.IsBusy(chest) && !pastDeferral)
                    {
                        continue; // someone has it open: not written, retried
                    }
                    if (!ZdoInventoryIO.IsBusy(chest))
                    {
                        refundedToChest += PutBack(chest, h.Items);
                    }
                }

                if (h.Items.Count > 0)
                {
                    toSibling += PutInSiblings(h, chest, e.PlayerId);
                }
                if (h.Items.Count > 0)
                {
                    toCache += SendToCache(h, e);
                }
                if (h.Items.Count == 0)
                {
                    e.Held.RemoveAt(i);
                }
            }

            if (e.Held.Count == 0)
            {
                _open.Remove(e.Id);
                WriteJournal();
                WonderlandDebug.LogAlways($"[CraftEscrow] #{e.Id} {e.PlayerName} ({e.Purpose}): handed back ({e.Reason}) - {refundedToChest} item(s) to their chest, {toSibling} to a neighbouring chest, {toCache} to the item cache.");
                return;
            }

            WriteJournal(); // some stacks landed: the file must not offer them again
            e.NextRefundTry = now + RefundRetrySeconds;
        }

        /// <summary>Adds the stacks to a chest; what did not fit stays in <paramref name="items"/>. Returns how many items landed.</summary>
        private static int PutBack(ZDO chest, List<ItemDrop.ItemData> items)
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(chest.GetPrefab()) : null;
            Container template = prefab != null ? ContainerRegistry.ResolveTemplate(prefab) : null;
            if (template == null)
            {
                return 0;
            }
            (int width, int height) = ContainerRows.GetGridSize(prefab, template);
            Inventory inventory = ZdoInventoryIO.Load(chest, width, height);
            if (inventory == null)
            {
                return 0;
            }

            int landed = 0;
            List<ItemDrop.ItemData> leftovers = new List<ItemDrop.ItemData>();
            foreach (ItemDrop.ItemData item in items)
            {
                ItemDrop.ItemData clone = item.Clone();
                int before = clone.m_stack;
                int placed;
                if (inventory.AddItem(clone))
                {
                    placed = before;
                }
                else
                {
                    placed = before - Mathf.Max(0, clone.m_stack); // a failed add leaves the unplaced remainder in the clone
                    if (clone.m_stack > 0)
                    {
                        leftovers.Add(clone);
                    }
                }
                if (placed > 0)
                {
                    landed += placed;
                    ItemLedger.RecordTransfer("CraftEscrow:Refund", item.m_shared.m_name, placed);
                }
            }
            if (landed > 0)
            {
                ZdoInventoryIO.Save(chest, inventory);
                VacuumEngine.RememberContainerNames(chest, inventory);
            }
            items.Clear();
            items.AddRange(leftovers);
            return landed;
        }

        private static int PutInSiblings(HeldStacks h, ZDO? original, long playerId)
        {
            int landed = 0;
            foreach (ZDO candidate in ZdoSpatialQuery.FindNear(h.ChestPos, SiblingRadius))
            {
                if (h.Items.Count == 0)
                {
                    break;
                }
                if (!ContainerRegistry.IsContainerPrefab(candidate.GetPrefab()) || (original != null && candidate.m_uid == original.m_uid) || ZdoInventoryIO.IsBusy(candidate))
                {
                    continue;
                }
                GameObject prefab = ZNetScene.instance.GetPrefab(candidate.GetPrefab());
                if (prefab == null || (prefab.GetComponent<Ship>() != null && ShipAttachment.IsSimulatedByClient(candidate)) || HullBorrow.IsPending(candidate.m_uid))
                {
                    continue;
                }
                // Only where the ticket's player could have opened the chest themselves: never a tombstone, a treasure
                // chest, or someone else's private chest. What cannot land here goes to the item cache, which they can claim.
                Container? template = ContainerRegistry.ResolveTemplate(prefab);
                if (template == null || !ContainerRows.IsPlayerBuilt(prefab) || !ContainerAccess.Allows(candidate, template, playerId))
                {
                    continue;
                }
                landed += PutBack(candidate, h.Items);
            }
            return landed;
        }

        private static int SendToCache(HeldStacks h, Escrow e)
        {
            int n = 0;
            foreach (ItemDrop.ItemData item in h.Items)
            {
                ItemCache.Store(h.ChestPos, item, $"CraftEscrow:{e.PlayerName}:{e.Reason}");
                n += item.m_stack;
            }
            h.Items.Clear();
            return n;
        }

        // ----------------------------------------------------------------------------------------- journal

        private static string JournalPath()
        {
            string world = ZNet.instance != null ? ZNet.instance.GetWorldName() : "default";
            return Path.Combine(BepInEx.Paths.ConfigPath, $"Wonderland.CraftEscrow.{world}.dat");
        }

        /// <summary>ZNet.WorldSaveStarted: the world snapshot is being taken now. Stamps the journal when anything is open.</summary>
        public static void OnWorldSaveStarted()
        {
            _lastSaveStartTicks = DateTime.UtcNow.Ticks;
            if (_open.Count > 0)
            {
                WriteJournal();
            }
        }

        private static string Pack(List<ItemDrop.ItemData> items)
        {
            Inventory inventory = new Inventory("wonderland_escrow", null, InventoryWidth, InventoryHeight);
            foreach (ItemDrop.ItemData item in items)
            {
                inventory.AddItem(item.Clone());
            }
            ZPackage pkg = new ZPackage();
            inventory.Save(pkg);
            return Convert.ToBase64String(pkg.GetArray());
        }

        private static List<ItemDrop.ItemData> Unpack(string base64)
        {
            Inventory inventory = new Inventory("wonderland_escrow", null, InventoryWidth, InventoryHeight);
            inventory.Load(new ZPackage(Convert.FromBase64String(base64)));
            return new List<ItemDrop.ItemData>(inventory.GetAllItems());
        }

        private static void WriteJournal()
        {
            try
            {
                string path = JournalPath();
                if (_open.Count == 0)
                {
                    // nothing open = nothing a crash could lose: the file (and its save stamp) has no use

                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    if (File.Exists(path + ".tmp"))
                    {
                        File.Delete(path + ".tmp");
                    }
                    return;
                }
                StringBuilder sb = new StringBuilder();
                sb.Append("V1\n");
                sb.Append("SAVESTART ").Append(_lastSaveStartTicks).Append('\n');
                foreach (Escrow e in _open.Values)
                {
                    sb.Append("E ").Append(e.Id).Append(' ').Append(e.DebitUtcTicks).Append(' ').Append(e.PlayerId).Append(' ').Append((int)e.Purpose).Append(' ')
                        .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(e.PlayerName ?? ""))).Append('\n');
                    foreach (HeldStacks h in e.Held)
                    {
                        if (h.Items.Count == 0)
                        {
                            continue;
                        }
                        sb.Append("H ").Append(h.Chest.UserID).Append(':').Append(h.Chest.ID).Append(' ')
                            .Append(h.ChestPos.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                            .Append(h.ChestPos.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                            .Append(h.ChestPos.z.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(' ')
                            .Append(Pack(h.Items)).Append('\n');
                    }
                }
                string temp = path + ".tmp";
                File.WriteAllText(temp, sb.ToString());
                if (File.Exists(path))
                {
                    // One step where the platform has it: there is no instant at which neither file is the journal.
                    // The fallback leaves a window between Delete and Move, which Recover covers by reading the .tmp.
                    try
                    {
                        File.Replace(temp, path, null);
                        return;
                    }
                    catch (Exception)
                    {
                        File.Delete(path);
                    }
                }
                File.Move(temp, path);
            }
            catch (Exception ex)
            {
                if (!_journalFailedLogged)
                {
                    _journalFailedLogged = true;
                    WonderlandDebug.LogError($"[CraftEscrow] journal write failed ({ex.GetType().Name}: {ex.Message}); open reservations are still held in memory and handed back normally, but a crash now could not recover them.");
                }
            }
        }

        /// <summary>Once, when the world is up: hand back what a crash left in the journal (see the class summary for which entries).</summary>
        public static void Recover()
        {
            if (!ZdoPersistKey.WorldReady)
            {
                _recoverPending = true; // the chests are found by position, which needs the world's sector index: OnUpdate calls this again
                return;
            }
            _recoverPending = false;
            try
            {
                string path = JournalPath();
                if (!File.Exists(path))
                {
                    // A crash between the old file's delete and the new one's move leaves only the .tmp, and it is whole:
                    // the delete only ever follows a finished write of it.
                    if (!File.Exists(path + ".tmp"))
                    {
                        return;
                    }
                    WonderlandDebug.LogAlways("[CraftEscrow] the journal was caught between two writes by a crash; reading its replacement.");
                    path += ".tmp";
                }
                string[] lines = File.ReadAllLines(path);
                long saveStart = 0L;
                List<Escrow> entries = new List<Escrow>();
                Escrow? current = null;
                foreach (string line in lines)
                {
                    if (line.StartsWith("SAVESTART ", StringComparison.Ordinal))
                    {
                        long.TryParse(line.Substring(10).Trim(), out saveStart);
                    }
                    else if (line.StartsWith("E ", StringComparison.Ordinal))
                    {
                        string[] f = line.Split(' ');
                        current = new Escrow
                        {
                            Id = uint.Parse(f[1]),
                            DebitUtcTicks = long.Parse(f[2]),
                            PlayerId = long.Parse(f[3]),
                            Purpose = (CraftPurpose)int.Parse(f[4]),
                            PlayerName = Encoding.UTF8.GetString(Convert.FromBase64String(f.Length > 5 ? f[5] : "")),
                        };
                        entries.Add(current);
                    }
                    else if (line.StartsWith("H ", StringComparison.Ordinal) && current != null)
                    {
                        string[] f = line.Split(' ');
                        string[] pos = f[2].Split(',');
                        // f[1] is the chest's ZDOID as it was in the session that wrote the line. It is kept in the file for whoever reads it,
                        // and not used: a ZDOID is renumbered every time the world is loaded, so after a restart that number names some other
                        // object (a tree, another player's chest). The chest is found again by its position, below.
                        HeldStacks h = new HeldStacks
                        {
                            Chest = ZDOID.None,
                            ChestPos = new Vector3(
                                float.Parse(pos[0], System.Globalization.CultureInfo.InvariantCulture),
                                float.Parse(pos[1], System.Globalization.CultureInfo.InvariantCulture),
                                float.Parse(pos[2], System.Globalization.CultureInfo.InvariantCulture)),
                            Items = Unpack(f[3]),
                        };
                        current.Held.Add(h);
                    }
                }

                // A chest that is not there any more (destroyed, a hull that has sailed off) stays ZDOID.None, and its stacks go to a neighbour or the cache.
                foreach (Escrow e in entries)
                {
                    foreach (HeldStacks h in e.Held)
                    {
                        ZDO? chest = ZdoPersistKey.FindContainer(h.ChestPos);
                        h.Chest = chest != null ? chest.m_uid : ZDOID.None;
                        WonderlandDebug.LogInfo($"[CraftEscrow] #{e.Id}: the chest at ({h.ChestPos.x:F1}, {h.ChestPos.y:F1}, {h.ChestPos.z:F1}) {(chest != null ? "is in the loaded world" : "is NOT in the loaded world")}; {h.Items.Count} stack(s) to hand back.");
                    }
                }

                _lastSaveStartTicks = saveStart;
                int refunded = 0;
                int dropped = 0;
                foreach (Escrow e in entries)
                {
                    if (e.Held.Count == 0)
                    {
                        continue;
                    }
                    if (e.DebitUtcTicks <= saveStart)
                    {
                        e.PeerUid = 0L;
                        _open[e.Id] = e;
                        e.RefundSince = Time.realtimeSinceStartup;
                        e.Reason = "recovered after a server restart";
                        refunded++;
                    }
                    else
                    {
                        dropped++;
                        WonderlandDebug.LogAlways($"[CraftEscrow] #{e.Id} {e.PlayerName}: reservation of {e.TotalItems()} item(s) was debited after the last world save, so the restored chests still hold them - nothing to hand back.");
                    }
                }
                WonderlandDebug.LogAlways($"[CraftEscrow] journal read: {refunded} reservation(s) handed back, {dropped} dropped as never saved.");
                float now = Time.realtimeSinceStartup;
                foreach (uint id in new List<uint>(_open.Keys))
                {
                    TryRefund(_open[id], now, force: false);
                }
                WriteJournal();
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogError($"[CraftEscrow] could not read the journal ({ex.GetType().Name}: {ex.Message}); the file is left in place for inspection: {JournalPath()}");
            }
        }
    }
}
