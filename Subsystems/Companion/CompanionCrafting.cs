using System;
using System.Collections.Generic;
using AliceLink;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.ItemFlow;
using Wonderland.Subsystems.Storage;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// Crafting, upgrading and building from the chests around a player: CraftReserve, CraftCommit, CraftCancel.
    ///
    /// The server is the only writer of any chest, and the client never receives the materials (Rohan: no top-up).
    /// CraftReserve takes every line of the request out of the chests in ONE step and holds exactly that in escrow
    /// (CraftEscrow); the client counts bag + escrow, consumes its own bag share when vanilla spends the materials,
    /// then Commits ("the escrowed share was used"). Cancel, a disconnect, the expiry, a shutdown: handed back.
    ///
    /// Which chests: containers within AliceLinkCraftRange of the crafting station - or of the player's character
    /// for building and for a recipe with no station (the station must be a real crafting station within its own
    /// m_rangeBuild of the player) - that were built by a player (listed in a build table), that the player may open
    /// (ContainerAccess: privacy and guard stones), that nobody has open (ZdoInventoryIO.IsBusy), and that are not a
    /// hull a client is simulating. Never a tombstone, a treasure or dungeon chest, a cargo crate.
    ///
    /// Which stacks: the same on both sides - stackable (max stack above 1), quality 1, no crafter, no custom data,
    /// not cheated (a cheated stack handed to a bag as a clean one would launder it; AliceLinkCraftCheated lifts this per server), world level not below the
    /// game's (what Inventory.CountItems counts). Never a sword, never a stack a recipe could not have asked for.
    ///
    /// All or nothing: every line is planned against what the chests hold BEFORE anything is written; one short line
    /// and nothing changes (Insufficient, with the chests' total for every line; Busy instead when the shortfall could
    /// be a chest someone has open). Nearest chest first, smallest stack first, so a debit also consolidates.
    /// The escrow (memory and journal) exists before the first chest is written; a failure part-way hands back what
    /// was already taken.
    /// </summary>
    internal static class CompanionCrafting
    {
        private const int MaxChestsLoaded = 48;
        private const int MaxOpenTicketsPerPlayer = 8;
        private const float StationSlack = 4f;
        private const float StationReachCap = 30f;

        private struct Source
        {
            public ZDO Zdo;
            public GameObject Prefab;
            public Container Template;
            public float DistanceSqr;
        }

        private sealed class Take
        {
            public ZDO Chest;
            public Inventory Inventory;
            public readonly List<(ItemDrop.ItemData stack, int amount)> Stacks = new List<(ItemDrop.ItemData, int)>();
        }

        public static int EscrowSeconds(CraftPurpose purpose)
        {
            return purpose == CraftPurpose.Build
                ? Mathf.Clamp(WonderlandConfig.AliceLinkBuildEscrowSeconds?.Value ?? 60, 20, 300)
                : Mathf.Clamp(WonderlandConfig.AliceLinkEscrowSeconds?.Value ?? 20, 10, 120);
        }

        public static float CraftRange => Mathf.Clamp(WonderlandConfig.AliceLinkCraftRange?.Value ?? 20f, 4f, 50f);

        private static bool Eligible(ItemDrop.ItemData item, string token)
        {
            return item.m_shared.m_name == token
                && item.m_shared.m_maxStackSize > 1
                && item.m_quality == 1
                && item.m_crafterID == 0L
                && (!item.m_cheated || WonderlandConfig.AliceLinkCraftCheated?.Value == true)
                && item.m_worldLevel >= Game.m_worldLevel
                && (item.m_customData == null || item.m_customData.Count == 0)
                && item.m_stack > 0;
        }

        public static Status Reserve(ConnectedCharacter who, LinkReader r, Feature features, out Action<LinkWriter>? body)
        {
            body = null;
            CraftReserveReq req = CraftReserveReq.Read(r);
            if (!Enum.IsDefined(typeof(CraftPurpose), req.Purpose))
            {
                return Status.BadRequest;
            }
            bool build = req.Purpose == CraftPurpose.Build;
            if ((features & (build ? Feature.BuildFromChests : Feature.CraftFromChests)) == 0)
            {
                return Status.Disabled;
            }
            if (ZDOMan.instance == null || ZNetScene.instance == null || ZNet.instance == null)
            {
                return Status.Busy;
            }

            // The request: distinct shared-name tokens with positive amounts.
            List<(string token, int amount)> needs = new List<(string, int)>();
            foreach (CraftNeed line in req.Needs)
            {
                if (line == null || string.IsNullOrEmpty(line.Item) || line.Item[0] != '$' || line.Amount == 0)
                {
                    return Status.BadRequest;
                }
                int at = needs.FindIndex(n => n.token == line.Item);
                if (at >= 0)
                {
                    needs[at] = (line.Item, needs[at].amount + line.Amount);
                }
                else
                {
                    needs.Add((line.Item, line.Amount));
                }
            }
            if (needs.Count == 0)
            {
                return Status.BadRequest;
            }
            if (CraftEscrow.OpenCountFor(who.Peer.m_uid) >= MaxOpenTicketsPerPlayer)
            {
                return Status.Busy;
            }

            // Where to look: the station (crafting, upgrading) or the player (building, or no station).
            Vector3 centre = who.Position;
            if (!req.Station.IsNone)
            {
                if (build)
                {
                    return Status.BadRequest; // a placement has no station
                }
                ZDO? station = ZDOMan.instance.GetZDO(new ZDOID(req.Station.User, req.Station.Id));
                GameObject? stationPrefab = station != null && station.IsValid() ? ZNetScene.instance.GetPrefab(station.GetPrefab()) : null;
                CraftingStation? craftingStation = stationPrefab != null ? stationPrefab.GetComponent<CraftingStation>() : null;
                if (station == null || craftingStation == null)
                {
                    return Status.NotFound;
                }
                float reach = Mathf.Min(craftingStation.m_rangeBuild + StationSlack, StationReachCap);
                if ((station.GetPosition() - who.Position).sqrMagnitude > reach * reach)
                {
                    return Status.OutOfRange;
                }
                centre = station.GetPosition();
            }

            // Sources.
            long playerId = who.PlayerId;
            float range = CraftRange;
            List<Source> sources = new List<Source>();
            bool busySkipped = false;
            WardAccess.WardSet? wards = null;
            foreach (ZDO zdo in ZdoSpatialQuery.FindNear(centre, range))
            {
                if (!ContainerRegistry.IsContainerPrefab(zdo.GetPrefab()))
                {
                    continue;
                }
                GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                Container template = prefab != null ? ContainerRegistry.ResolveTemplate(prefab) : null;
                if (template == null || !ContainerRows.IsPlayerBuilt(prefab))
                {
                    continue;
                }
                if (template.m_checkGuardStone && wards == null)
                {
                    wards = WardAccess.Around(centre, range); // once per request, not once per chest
                }
                if (!ContainerAccess.Allows(zdo, template, playerId, wards))
                {
                    continue;
                }
                if (ZdoInventoryIO.IsBusy(zdo) || HullBorrow.IsPending(zdo.m_uid))
                {
                    busySkipped = true;
                    continue;
                }
                if (prefab.GetComponent<Ship>() != null && ShipAttachment.IsSimulatedByClient(zdo))
                {
                    continue;
                }
                sources.Add(new Source { Zdo = zdo, Prefab = prefab, Template = template, DistanceSqr = (zdo.GetPosition() - centre).sqrMagnitude });
            }
            sources.Sort((a, b) => a.DistanceSqr.CompareTo(b.DistanceSqr));

            // Plan: nothing is written here. Pass 1 takes each line from the nearest chests and stops at the first chest
            // that completes it - a base full of chests costs one or two loads, not all of them.
            Dictionary<ZDOID, Take> takes = new Dictionary<ZDOID, Take>();
            List<ZDOID> takeOrder = new List<ZDOID>();
            bool enough = true;
            int loaded = 0;
            foreach ((string token, int amount) in needs)
            {
                int remaining = amount;
                foreach (Source source in sources)
                {
                    Take? take = LoadSource(source, token, takes, takeOrder, ref loaded, ref busySkipped);
                    if (take == null)
                    {
                        continue;
                    }
                    foreach (ItemDrop.ItemData stack in EligibleStacks(take.Inventory, token))
                    {
                        int fromStack = Math.Min(remaining, stack.m_stack);
                        take.Stacks.Add((stack, fromStack));
                        remaining -= fromStack;
                        if (remaining <= 0)
                        {
                            break;
                        }
                    }
                    if (remaining <= 0)
                    {
                        break;
                    }
                }
                if (remaining > 0)
                {
                    enough = false;
                    break;
                }
            }

            if (!enough)
            {
                if (busySkipped)
                {
                    return Status.Busy; // the shortfall may be a chest someone has open
                }
                // Pass 2, only on a failure: what the chests hold of every line, so the client can say "12 (+7 in chests)".
                List<CraftNeed> available = new List<CraftNeed>(needs.Count);
                foreach ((string token, int amount) in needs)
                {
                    long total = 0;
                    foreach (Source source in sources)
                    {
                        Take? take = LoadSource(source, token, takes, takeOrder, ref loaded, ref busySkipped);
                        if (take == null)
                        {
                            continue;
                        }
                        foreach (ItemDrop.ItemData stack in EligibleStacks(take.Inventory, token))
                        {
                            total += stack.m_stack;
                        }
                    }
                    available.Add(new CraftNeed { Item = token, Amount = (ushort)Math.Min(total, ushort.MaxValue) });
                }
                body = w => CraftNeed.WriteList(w, available);
                return Status.Insufficient;
            }

            // Commit: escrow first (memory and journal), then the chests, then the reply.
            Escrow escrow = new Escrow
            {
                Id = CraftEscrow.NextId(),
                PeerUid = who.Peer.m_uid,
                PlayerId = playerId,
                PlayerName = who.Name,
                Purpose = req.Purpose,
                DebitUtcTicks = DateTime.UtcNow.Ticks,
                ExpiresAt = Time.realtimeSinceStartup + EscrowSeconds(req.Purpose),
            };
            foreach (ZDOID id in takeOrder)
            {
                Take take = takes[id];
                if (take.Stacks.Count == 0)
                {
                    continue;
                }
                HeldStacks held = new HeldStacks { Chest = id, ChestPos = take.Chest.GetPosition() };
                foreach ((ItemDrop.ItemData stack, int amount) in take.Stacks)
                {
                    ItemDrop.ItemData copy = stack.Clone();
                    copy.m_stack = amount;
                    held.Items.Add(copy);
                }
                escrow.Held.Add(held);
            }
            CraftEscrow.Open(escrow);

            // Chests whose write was started. The escrow holds every chest's share from the start, so a failure part-way
            // must not hand back a share whose chest was never written: that chest still holds its items, and the refund
            // would add them a second time.
            HashSet<ZDOID> writeStarted = new HashSet<ZDOID>();
            try
            {
                foreach (ZDOID id in takeOrder)
                {
                    Take take = takes[id];
                    if (take.Stacks.Count == 0)
                    {
                        continue;
                    }
                    foreach ((ItemDrop.ItemData stack, int amount) in take.Stacks)
                    {
                        take.Inventory.RemoveItem(stack, amount); // in memory only: the chest's ZDO is untouched until Save
                        ItemLedger.RecordTransfer("CraftEscrow:Reserve", stack.m_shared.m_name, amount);
                    }
                    writeStarted.Add(id); // from here the chest MAY hold the debit; if Save itself throws, a duplicate beats a loss
                    ZdoInventoryIO.Save(take.Chest, take.Inventory);
                    VacuumEngine.RememberContainerNames(take.Chest, take.Inventory);
                }
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogError($"[CraftEscrow] #{escrow.Id} {who.Name}: writing the chests failed ({ex.GetType().Name}: {ex.Message}) - handing the reservation back.");
                CraftEscrow.DropUntouched(escrow, writeStarted);
                CraftEscrow.Cancel(escrow.Id, who.Peer.m_uid);
                return Status.BadRequest;
            }

            List<CraftNeed> taken = new List<CraftNeed>(needs.Count);
            foreach ((string token, int amount) in needs)
            {
                taken.Add(new CraftNeed { Item = token, Amount = (ushort)Math.Min(amount, ushort.MaxValue) });
            }
            CraftReserveReply reply = new CraftReserveReply { Id = escrow.Id, ExpiresSeconds = (ushort)EscrowSeconds(req.Purpose), Taken = taken };
            body = w => reply.Write(w);
            WonderlandDebug.LogInfo($"[CraftEscrow] #{escrow.Id} {who.Name} ({req.Purpose}): reserved {escrow.TotalItems()} item(s) from {escrow.Held.Count} chest(s) around {centre:F0}, held {reply.ExpiresSeconds} s.");
            return Status.Ok;
        }

        /// <summary>The chest's loaded inventory (loaded once per request), or null when the names cache proves it lacks
        /// the item, it is busy, or the per-request load budget is spent.</summary>
        private static Take? LoadSource(Source source, string token, Dictionary<ZDOID, Take> takes, List<ZDOID> takeOrder, ref int loaded, ref bool busySkipped)
        {
            if (VacuumEngine.KnownToHoldAtMost(source.Zdo, token, 0))
            {
                return null; // its contents at this revision are on record: none of this
            }
            if (takes.TryGetValue(source.Zdo.m_uid, out Take existing))
            {
                return existing;
            }
            if (loaded >= MaxChestsLoaded)
            {
                return null;
            }
            (int width, int height) = ContainerRows.GetGridSize(source.Prefab, source.Template);
            Inventory? inventory = ZdoInventoryIO.Load(source.Zdo, width, height);
            loaded++;
            if (inventory == null)
            {
                busySkipped = true;
                return null;
            }
            VacuumEngine.RememberContainerNames(source.Zdo, inventory);
            Take take = new Take { Chest = source.Zdo, Inventory = inventory };
            takes[source.Zdo.m_uid] = take;
            takeOrder.Add(source.Zdo.m_uid);
            return take;
        }

        /// <summary>The eligible stacks of one item in a loaded chest, smallest first (so a debit consolidates).</summary>
        private static List<ItemDrop.ItemData> EligibleStacks(Inventory inventory, string token)
        {
            List<ItemDrop.ItemData> stacks = new List<ItemDrop.ItemData>();
            foreach (ItemDrop.ItemData item in inventory.GetAllItems())
            {
                if (Eligible(item, token))
                {
                    stacks.Add(item);
                }
            }
            stacks.Sort((a, b) => a.m_stack.CompareTo(b.m_stack));
            return stacks;
        }

        public static Status Commit(ZNetPeer peer, LinkReader r)
        {
            return CraftEscrow.Commit(CraftTicketReq.Read(r).Id, peer.m_uid) ? Status.Ok : Status.NotFound;
        }

        public static Status Cancel(ZNetPeer peer, LinkReader r)
        {
            return CraftEscrow.Cancel(CraftTicketReq.Read(r).Id, peer.m_uid) ? Status.Ok : Status.NotFound;
        }
    }
}
