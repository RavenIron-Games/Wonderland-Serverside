using System.Collections.Generic;
using UnityEngine;

namespace Wonderland.Core.Data
{
    /// <summary>
    /// The only place any Wonderland code touches a Container-family ZDO's item blob
    /// (torches/smelters/fireplaces store fuel and ore as plain float/int/string fields instead -
    /// see ProductionSupplyEngine). Never touches a live Container/GameObject: on a dedicated
    /// server almost nothing near an actual base has one (see ZoneAnchor.md), so every read/write
    /// here operates purely on the ZDO's stored byte blob via a scratch Inventory instance, the
    /// same way Container.Load()/Save() do internally.
    ///
    /// Player character inventories are NOT stored this way - ZDOVars.s_items is written only by
    /// Container-family objects (confirmed against the decompile; a character's Humanoid.m_inventory
    /// lives in memory on whichever client owns that character and is never mirrored into its ZDO).
    /// Granting a connected player something is done with ground-spawned ItemDrop ZDOs at their
    /// character ZDO's position (see FirstSpawnGrant) - never through this class, and never through a
    /// Player instance, which a dedicated server never has (see ConnectedCharacters).
    /// </summary>
    public static class ZdoInventoryIO
    {
        /// <summary>
        /// A container the server has just handed to a player (Alice's OpenContainer: ForceSendZDO + SetOwner,
        /// the same two calls Container.RPC_RequestOpen makes). Between the hand-over and the new owner's game
        /// loading the chest and writing s_inUse = 1 there is a window of a few hundred milliseconds in which
        /// IsBusy alone would say "free": an engine writing s_items inside it would be overwritten by the
        /// owner's next Save() of its older in-memory copy - an item fed or vacuumed that is simply gone.
        /// Zero item loss is the rule, so the chest counts as busy until the owner has opened and closed it
        /// (s_inUse seen at 1 and then at 0), the owner disconnects, or HandoverSeconds pass.
        /// </summary>
        private sealed class Handover
        {
            public long Owner;
            public float Until;
            public bool SawInUse;
        }

        private const float HandoverSeconds = 8f;
        private static readonly Dictionary<ZDOID, Handover> _handovers = new Dictionary<ZDOID, Handover>();
        private static readonly List<ZDOID> _handoverDone = new List<ZDOID>();

        public static int HandoverCount => _handovers.Count;

        public static void BeginHandover(ZDOID container, long newOwner)
        {
            _handovers[container] = new Handover { Owner = newOwner, Until = Time.time + HandoverSeconds };
        }

        public static void OnPeerDisconnected(long uid)
        {
            if (_handovers.Count == 0)
            {
                return;
            }
            _handoverDone.Clear();
            foreach (KeyValuePair<ZDOID, Handover> entry in _handovers)
            {
                if (entry.Value.Owner == uid)
                {
                    _handoverDone.Add(entry.Key);
                }
            }
            foreach (ZDOID id in _handoverDone)
            {
                _handovers.Remove(id);
            }
        }

        /// <summary>Every frame: end a hand-over that ran its course (opened then closed) or timed out.</summary>
        public static void OnUpdate()
        {
            if (_handovers.Count == 0 || ZDOMan.instance == null)
            {
                return;
            }
            float now = Time.time;
            _handoverDone.Clear();
            foreach (KeyValuePair<ZDOID, Handover> entry in _handovers)
            {
                ZDO? zdo = ZDOMan.instance.GetZDO(entry.Key);
                if (zdo == null || now > entry.Value.Until)
                {
                    _handoverDone.Add(entry.Key);
                    continue;
                }
                bool inUse = zdo.GetInt(ZDOVars.s_inUse) == 1;
                if (inUse)
                {
                    entry.Value.SawInUse = true;
                }
                else if (entry.Value.SawInUse)
                {
                    _handoverDone.Add(entry.Key); // opened and closed: the owner's copy is current and written back
                }
            }
            foreach (ZDOID id in _handoverDone)
            {
                _handovers.Remove(id);
            }
        }

        /// <summary>True while some player has the container's interaction UI open, or the server has just handed it to one - skip it this tick.</summary>
        public static bool IsBusy(ZDO zdo)
        {
            if (zdo.GetInt(ZDOVars.s_inUse) == 1)
            {
                return true;
            }
            return _handovers.Count > 0 && _handovers.TryGetValue(zdo.m_uid, out Handover handover) && Time.time <= handover.Until;
        }

        /// <summary>
        /// Wider than any container's grid: the scratch a blob is first read into, so no stored column is refused.
        /// </summary>
        private const int LoadCeilingWidth = 64;

        private static readonly HashSet<ZDOID> _wideNoted = new HashSet<ZDOID>();

        /// <summary>
        /// Reads the fresh byte blob right now (nothing cached across ticks - there is nothing to go
        /// stale). Returns null if the ZDO is gone or currently in use; callers skip the tick rather
        /// than retry.
        ///
        /// WIDTH-SAFE (1.13.1). Vanilla's Inventory.Load adds every stored stack through
        /// AddItem(prefabHash, itemData, skipValidPositionCheck: true), which spares the ROW but still refuses
        /// x >= m_width (1.0.32 decompile, libs-Tools/1.0/DECOMPILED/assembly_valheim.decompiled.cs:68088 and the
        /// overload at :69002). Loading a blob into a scratch narrower than the blob was written at (a container
        /// whose template got narrower: Away from Home's Keeper Stone after an admin lowers StoreWidth, or any
        /// mod that shrinks a chest) silently dropped the outer columns, and the next Save wrote them away.
        /// So the blob is read into a scratch <see cref="LoadCeilingWidth"/> wide, then the scratch is set back
        /// to the asked width. Every stored stack stays in the list and Inventory.Save writes the whole list
        /// (:68881-68889), so nothing is lost; existing outer stacks can still be topped up (FindFreeStackItem
        /// walks the list), but a NEW stack only lands inside the asked width (FindEmptySlot walks x &lt; m_width).
        /// GridGrowth.EnforceOverflow then rehomes outer stacks of ordinary containers as before (a vanilla
        /// client would drop them on load); a container whose size its own mod owns (ContainerRows.IsSizeOwnedElsewhere)
        /// keeps them where they are.
        /// </summary>
        public static Inventory? Load(ZDO zdo, int width, int height)
        {
            if (zdo == null || !zdo.IsValid() || IsBusy(zdo))
            {
                return null;
            }

            Subsystems.Storage.ContainerRows.Judge(zdo.GetPosition());
            Inventory inventory = LoadBlob(zdo.GetByteArray(ZDOVars.s_items), width, height, out int widest);
            if (widest > width && _wideNoted.Add(zdo.m_uid))
            {
                WonderlandDebug.LogInfo($"[ZdoInventoryIO] {ZNetScene.instance?.GetPrefab(zdo.GetPrefab())?.name ?? zdo.GetPrefab().ToString()} at {zdo.GetPosition():F0} holds stacks out to column {widest - 1}, beyond its {width}-wide grid: kept (before 1.13.1 a save dropped them); no new stack goes there.");
            }
            return inventory;
        }

        /// <summary>The width-safe read itself, on a plain blob (no ZDO): <paramref name="widest"/> is one past the outermost stored column.</summary>
        public static Inventory LoadBlob(byte[]? bytes, int width, int height, out int widest)
        {
            var inventory = new Inventory("wonderland_scratch", null, System.Math.Max(width, LoadCeilingWidth), height);
            widest = width;
            if (bytes != null && bytes.Length > 0)
            {
                inventory.Load(new ZPackage(bytes));
                foreach (ItemDrop.ItemData item in inventory.GetAllItems())
                {
                    widest = System.Math.Max(widest, item.m_gridPos.x + 1);
                }
            }
            inventory.m_width = width; // publicized field: the list keeps every stack, new stacks stay inside the asked width
            return inventory;
        }

        /// <summary>
        /// Writes the inventory back to the ZDO's byte blob - and nothing else. Up to 0.8.1 this first did
        /// zdo.SetOwner(server), which was the "brief hiccup when placing an item into an expanded chest":
        /// ZDO.Set is not owner-gated (ZDO.Set(int, byte[]) -> IncreaseDataRevision, no owner check - the
        /// libs-Tools fact "only SetPosition is owner-gated"), so the write already landed and replicated to
        /// every peer in range without the claim. What the claim did was bump OwnerRevision on a chest a
        /// player had open: their client applies a newer OwnerRevision even when it rejects the data
        /// (ZDOMan.RPC_ZDOData), InventoryGui.UpdateContainer then takes its not-owner branch - the container
        /// half of the inventory panel SetActive(false), the drag cancelled - until ReleaseNearbyZDOS handed
        /// the ZDO back up to 2 s later, and because Container.SetInUse is owner-gated the player could no
        /// longer write s_inUse, the very flag IsBusy relies on. Grown chests felt it most because the
        /// ContainerRows sweep only visits grown chests. Same lesson ProductionSupplyEngine learned for
        /// stations in 0.8.0: the server never takes ownership of something a player is using. Ownership is
        /// left exactly as vanilla's ReleaseZDOS manages it. Wonderland still claims ZDOs where an owner-gated
        /// call genuinely needs it - ground items it destroys, buoyant items, culled spawns, swept pickables -
        /// never a container a player is using.
        /// </summary>
        public static void Save(ZDO zdo, Inventory inventory)
        {
            var pkg = new ZPackage();
            inventory.Save(pkg);
            zdo.Set(ZDOVars.s_items, pkg.GetArray());
        }

        /// <summary>
        /// Moves up to <paramref name="amount"/> of a matching item from <paramref name="from"/> to
        /// <paramref name="to"/>, honoring the destination's real capacity (grid space and per-stack
        /// max). Commits the destination add before the source removal (add-then-remove, never the
        /// reverse - the AwayFromHome OnAddOre-order lesson: a crash between the two steps must fail
        /// toward "nothing moved yet", never "vanished from the source with nowhere landed").
        /// Returns how many actually moved (0 if the destination had no room at all).
        /// </summary>
        public static int MoveMatchingItem(Inventory from, Inventory to, ItemDrop.ItemData sourceStack, int amount, string subsystem)
        {
            if (amount <= 0)
            {
                return 0;
            }

            string itemName = sourceStack.m_shared.m_name;
            int toMove = System.Math.Min(amount, sourceStack.m_stack);
            if (toMove <= 0)
            {
                return 0;
            }
            int room = to.CanAddItem(sourceStack, toMove) ? toMove : CountRoomFor(to, sourceStack, toMove);
            if (room <= 0)
            {
                ItemLedger.RecordRejection(subsystem, itemName, toMove, "destination has no room");
                return 0;
            }

            ItemDrop.ItemData clone = sourceStack.Clone();
            clone.m_stack = room;
            if (!to.AddItem(clone))
            {
                ItemLedger.RecordRejection(subsystem, itemName, room, "AddItem refused despite CanAddItem check");
                return 0;
            }

            from.RemoveItem(sourceStack, room);
            ItemLedger.RecordTransfer(subsystem, itemName, room);
            return room;
        }

        /// <summary>
        /// CanAddItem is all-or-nothing (it fails once the full amount will not fit), so a partial
        /// top-up needs its own room-remaining probe. CanAddItem's own formula (free space in existing
        /// stacks + empty slots * max stack size >= stack) is monotonic in the requested amount, so a
        /// binary search finds the largest amount that still fits in O(log amount) probes instead of
        /// walking down one item at a time.
        /// </summary>
        private static int CountRoomFor(Inventory to, ItemDrop.ItemData item, int amount)
        {
            int lo = 0;
            int hi = amount - 1;
            while (lo < hi)
            {
                int mid = lo + (hi - lo + 1) / 2;
                if (to.CanAddItem(item, mid))
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return to.CanAddItem(item, lo) ? lo : 0;
        }
    }
}
