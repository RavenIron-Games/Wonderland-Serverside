using System;
using System.Collections.Generic;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;

namespace Wonderland.Subsystems.Security
{
    /// <summary>
    /// Monitors connected players for equipped gear anomalies.
    /// Reads the VisEquipment item hashes and quality integers off each player's character ZDO - the owning
    /// client writes them itself (VisEquipment.SetRightItemVisual and friends: prefab-name stable hash plus
    /// the item's m_quality, server decompile line ~20599) - and checks every equipped prefab against the
    /// banned list, the server's progression tier ceiling and quality sanity. Tiers come from
    /// ItemTierClassifier, which derives them from the game's own recipe/smelter/station data and honours the
    /// admin pins in ProgressionItemExemptions. Authenticated admins (AdminRegistry) bypass every check.
    /// Violations go to AuditLog (the dedicated security log) with per-player anti-spam suppression keyed on
    /// the profile id (ZDO s_playerID); the cache is cleared on disconnect and whenever the tier ceiling moves.
    ///
    /// There is deliberately no Eitr check. Eitr on the player ZDO (s_eitr) comes only from food -
    /// Player.GetTotalFoodValue starts at 0 and sums food.m_eitr - and Eitr food is cooked from raw Mistlands
    /// pickables (Magecap, Jotun Puffs, Royal Jelly...) which the recipe-derived rule leaves unrestricted:
    /// carrying a biome's raw drops home is exploration, not twinking, so a full Eitr bar proves nothing the
    /// equipped-item check does not already cover. Magic gear proper (staves, robes) is a VisEquipment hash
    /// like any other weapon and is caught there.
    /// </summary>
    public static class EquipmentGuard
    {
        private static float _timer;
        private static bool _lastKickEnabled;
        private static readonly Dictionary<long, HashSet<int>> _flaggedHashesPerPlayer = new Dictionary<long, HashSet<int>>();
        /// <summary>One wear clock per player (keyed like the flag cache): seconds of flagged gear worn, added up over every
        /// flagged item - 5 s of a helmet, 10 s of a sword and 5 s of a chest piece is 20 s. It runs while any flagged item is
        /// worn, pauses while none is, carries over a reconnect (logging out does not reset it) and is cleared by a kick, so a
        /// player who comes back after one gets the full time to take their gear off.</summary>
        private static readonly Dictionary<long, WearClock> _clocks = new Dictionary<long, WearClock>();
        /// <summary>Players kicked and not yet gone (the 5 s notice): left alone until they disconnect.</summary>
        private static readonly HashSet<long> _kicking = new HashSet<long>();

        private sealed class WearClock
        {
            public float Used;
            public float LastSeen;
            public bool Running;
            public int WarnedHash;
        }

        private sealed class Violation
        {
            public int Hash;
            public string Reason = "";
            public string LogLine = "";
            public string Item = "";
            public string ItemPlain = "";
            public string Slot = "";
        }

        private struct SlotCheck
        {
            public int HashKey;
            public int QualityKey;
            public string SlotName;

            public SlotCheck(int hashKey, int qualityKey, string slotName)
            {
                HashKey = hashKey;
                QualityKey = qualityKey;
                SlotName = slotName;
            }
        }

        private static readonly SlotCheck[] Slots = new[]
        {
            new SlotCheck(ZDOVars.s_rightItem, ZDOVars.s_rightItemQuality, "Right Hand"),
            new SlotCheck(ZDOVars.s_leftItem, ZDOVars.s_leftItemQuality, "Left Hand"),
            new SlotCheck(ZDOVars.s_chestItem, 0, "Chest"),
            new SlotCheck(ZDOVars.s_legItem, 0, "Legs"),
            new SlotCheck(ZDOVars.s_helmetItem, 0, "Helmet"),
            new SlotCheck(ZDOVars.s_shoulderItem, ZDOVars.s_shoulderItemQuality, "Shoulder"),
            new SlotCheck(ZDOVars.s_utilityItem, 0, "Utility"),
            new SlotCheck(ZDOVars.s_rightBackItem, ZDOVars.s_rightBackItemQuality, "Back Right"),
            new SlotCheck(ZDOVars.s_leftBackItem, ZDOVars.s_leftBackItemQuality, "Back Left"),
            new SlotCheck(ZDOVars.s_trinketItem, 0, "Trinket")
        };

        public static void OnWorldReady()
        {
            ResetPlayerCache();
        }

        public static void ResetPlayerCache()
        {
            _flaggedHashesPerPlayer.Clear();
            _clocks.Clear();
            _kicking.Clear();
        }

        /// <summary>
        /// Drops the anti-spam cache for a departing peer so the same gear is logged again next session.
        /// The scan keys on ConnectedCharacter.PlayerId (ZDO s_playerID, the PlayerProfile id), and the peer
        /// carries that very number: ZNet.RPC_PlayerID stores the id the client sends on connect in
        /// ZNetPeer.m_playerID (server decompile line ~80962), the same value Player.SetPlayerID later writes
        /// into the ZDO. Not peer.m_characterID.UserID - a ZDOID's user is the ZDOMan session
        /// (Utils.GenerateUID(), new every launch), not a player - and not peer.m_uid, which is the connection.
        /// A peer that disconnects before its PlayerID RPC arrived never got a cache entry, so there is nothing
        /// to clear.
        /// </summary>
        public static void OnPeerDisconnected(ZNetPeer peer)
        {
            if (peer == null) return;
            long playerId = peer.m_playerID;
            if (playerId == 0L) return;
            _flaggedHashesPerPlayer.Remove(playerId);
            _kicking.Remove(playerId);
            if (_clocks.TryGetValue(playerId, out WearClock clock) && clock.Running)
            {
                clock.Used += Time.time - clock.LastSeen; // worn up to the moment they left; offline time never counts
                clock.Running = false;
                clock.WarnedHash = 0;
            }
        }

        public static void OnUpdate(float dt)
        {
            if (WonderlandConfig.EquipmentGuardEnabled?.Value == false || !GuardVersionGate.Allowed)
            {
                return;
            }

            _timer += dt;
            if (_timer < (WonderlandConfig.EquipmentGuardInterval?.Value ?? 5f))
            {
                return;
            }
            _timer = 0f;

            if (ObjectDB.instance == null)
            {
                return;
            }

            ItemTier maxTier = ItemTierClassifier.GetEffectiveMaxTier();
            bool kickEnabled = WonderlandConfig.EquipmentGuardKick?.Value == true;
            if (kickEnabled != _lastKickEnabled)
            {
                // Turned on (or off) on a running server: gear already logged under the old setting is judged again, so a
                // player online when kicking is switched on gets the countdown now rather than at their next join.
                _lastKickEnabled = kickEnabled;
                ResetPlayerCache();
            }
            bool checkQuality = WonderlandConfig.EquipmentGuardEnforceQuality?.Value != false;

            foreach (ConnectedCharacter character in ConnectedCharacters.All())
            {
                if (character.Zdo == null || !character.Zdo.IsValid())
                {
                    continue;
                }

                // Admin bypass: authenticated server admins on adminlist.txt bypass all equipment, cheat, and tier checks
                if (WonderlandConfig.EquipmentGuardAdminBypass?.Value != false && AdminRegistry.IsAdmin(character))
                {
                    continue;
                }

                long key = character.PlayerId != 0L ? character.PlayerId : character.Zdo.m_uid.GetHashCode();

                if (!_flaggedHashesPerPlayer.TryGetValue(key, out HashSet<int> flaggedHashes))
                {
                    flaggedHashes = new HashSet<int>();
                    _flaggedHashesPerPlayer[key] = flaggedHashes;
                }

                if (_kicking.Contains(key))
                {
                    continue; // already kicked, on their way out
                }

                // Every slot, every scan: the clock needs to know whether anything flagged is worn right now. The security
                // log still gets one line per item per session (flaggedHashes).
                Violation? worst = null;
                for (int i = 0; i < Slots.Length; i++)
                {
                    Violation? v = Judge(character, Slots[i], maxTier, checkQuality);
                    if (v == null)
                    {
                        continue;
                    }
                    if (flaggedHashes.Add(v.Hash))
                    {
                        AuditLog.Flag("EquipmentGuard", character, v.LogLine);
                    }
                    worst ??= v; // the first flagged slot is the one the notice names
                }

                if (kickEnabled)
                {
                    TickClock(character, key, worst);
                }
            }
        }

        /// <summary>The checks for one slot: unknown/modded item, cheat or banned item, above the tier ceiling, impossible
        /// quality. Null when the slot is empty or fine.</summary>
        private static Violation? Judge(ConnectedCharacter character, SlotCheck slot, ItemTier maxTier, bool checkQuality)
        {
            int hash = character.Zdo.GetInt(slot.HashKey, 0);
            if (hash == 0)
            {
                return null;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(hash);
            if (prefab == null)
            {
                return new Violation
                {
                    Hash = hash, Slot = slot.SlotName, Item = "an unknown item", ItemPlain = "an unknown item",
                    Reason = $"unknown/modded item hash 0x{hash:X8} in slot {slot.SlotName}",
                    LogLine = $"equipped unknown/modded item hash 0x{hash:X8} ({hash}) in slot {slot.SlotName}",
                };
            }

            ItemDrop itemDrop = prefab.GetComponent<ItemDrop>();
            ItemDrop.ItemData? itemData = itemDrop?.m_itemData;

            // 1. Cheat / Banned items
            bool isBanned = ItemTierClassifier.IsBanned(prefab.name);
            ItemTier tier = ItemTierClassifier.GetTier(prefab, itemData);
            if (isBanned || tier == ItemTier.Cheat)
            {
                return new Violation
                {
                    Hash = hash, Slot = slot.SlotName, Item = ItemLabel(prefab, itemData), ItemPlain = PlainName(prefab),
                    Reason = $"cheat/banned item '{prefab.name}' in slot {slot.SlotName}",
                    LogLine = $"equipped cheat/banned item '{prefab.name}' in slot {slot.SlotName}",
                };
            }

            // 2. Progression tier ceiling
            if (maxTier != ItemTier.None && ItemTierClassifier.ExceedsTier(tier, maxTier))
            {
                return new Violation
                {
                    Hash = hash, Slot = slot.SlotName, Item = ItemLabel(prefab, itemData), ItemPlain = PlainName(prefab),
                    Reason = $"'{prefab.name}' (Tier: {tier}) above the server ceiling '{maxTier}' in slot {slot.SlotName}",
                    LogLine = $"equipped item '{prefab.name}' (Tier: {tier}) exceeding server ceiling '{maxTier}' in slot {slot.SlotName}",
                };
            }

            // 3. Quality sanity
            // m_maxQuality is only a ceiling at ordinary stations. Valheim 1.0's upgrader stations
            // (CraftingStation.m_upgrader) let a recipe with an m_upgraderResource requirement keep
            // upgrading past it - InventoryGui.UpdateRecipe accepts the next quality when
            // "num <= m_maxQuality || currentCraftingStation.m_upgrader" (server decompile line ~51318).
            // A PlayStation player was flagged at quality 10 for exactly this, so such items are exempt.
            if (checkQuality && slot.QualityKey != 0 && itemData?.m_shared != null && itemData.m_shared.m_maxQuality > 0 && !ItemTierClassifier.CanExceedMaxQuality(prefab))
            {
                int quality = character.Zdo.GetInt(slot.QualityKey, 1);
                if (quality > itemData.m_shared.m_maxQuality)
                {
                    return new Violation
                    {
                        Hash = hash, Slot = slot.SlotName, Item = ItemLabel(prefab, itemData), ItemPlain = PlainName(prefab),
                        Reason = $"'{prefab.name}' at impossible quality {quality} (max {itemData.m_shared.m_maxQuality}) in slot {slot.SlotName}",
                        LogLine = $"equipped item '{prefab.name}' with impossible quality {quality} (max: {itemData.m_shared.m_maxQuality}) in slot {slot.SlotName}",
                    };
                }
            }
            return null;
        }

        /// <summary>Advances a player's wear clock by one scan. <paramref name="worst"/> null = nothing flagged worn: the clock
        /// pauses. Otherwise it runs, the banner shows the time left (the chat line only when a new item starts it), and at
        /// EquipmentGuardKickGraceSeconds of total wear the player is kicked. The clock counts in scan steps
        /// (EquipmentGuardInterval): gear seen at a scan counts as worn until the next one.</summary>
        private static void TickClock(ConnectedCharacter character, long key, Violation? worst)
        {
            float grace = WonderlandConfig.EquipmentGuardKickGraceSeconds?.Value ?? 20f;
            float now = Time.time;
            _clocks.TryGetValue(key, out WearClock clock);

            if (worst == null)
            {
                if (clock != null && clock.Running)
                {
                    clock.Used += now - clock.LastSeen;
                    clock.Running = false;
                    clock.WarnedHash = 0;
                    WonderlandDebug.LogAlways($"[EquipmentGuard] {character.Name} took the flagged gear off - clock paused at {clock.Used:0} of {grace:0} s.");
                }
                return;
            }

            if (clock == null)
            {
                clock = new WearClock();
                _clocks[key] = clock;
            }
            if (clock.Running)
            {
                clock.Used += now - clock.LastSeen;
            }
            bool started = !clock.Running;
            clock.Running = true;
            clock.LastSeen = now;

            float left = grace - clock.Used;
            if (grace <= 0f || left <= 0.01f)
            {
                _clocks.Remove(key); // a kick clears the clock: the next session starts with the full time
                _kicking.Add(key);
                Kick(character, worst.Reason, worst.Item, worst.ItemPlain, worst.Slot);
                return;
            }

            bool newItem = clock.WarnedHash != worst.Hash;
            if (started || newItem)
            {
                WonderlandDebug.LogAlways($"[EquipmentGuard] {character.Name}: {worst.Reason} - warned, {left:0} of {grace:0} s of flagged gear left before a kick.");
            }
            clock.WarnedHash = worst.Hash;
            Warn(character, worst.Item, worst.ItemPlain, worst.Slot, left, first: newItem);
        }

        /// <summary>{item}, {slot} and {seconds} filled in. The banner is localized on the player's client
        /// (MessageHud.ShowMessage, 1.0.31 MessageHud.cs:163), so the item's $token arrives in their own language.</summary>
        private static string FormatMessage(string item, string slot, float secondsLeft)
        {
            return (WonderlandConfig.EquipmentGuardKickMessage?.Value ?? "Security violation: Unauthorized or high-tier equipment detected")
                .Replace("{item}", item).Replace("{slot}", slot).Replace("{seconds}", Mathf.CeilToInt(Mathf.Max(0f, secondsLeft)).ToString());
        }

        /// <summary>The countdown notice (PlayerNotice): the banner every scan with the time left, the chat line only when an
        /// item starts or takes over the countdown, so the chat is not flooded.</summary>
        private static void Warn(ConnectedCharacter character, string item, string itemPlain, string slot, float secondsLeft, bool first)
        {
            ZNetPeer? peer = character.Peer;
            if (peer == null) return;
            PlayerNotice.Send(peer, FormatMessage(item, slot, secondsLeft), first ? FormatMessage(itemPlain, slot, secondsLeft) : null);
        }

        /// <summary>Kicks through ModEnforcement.KickClient, the path TerrainGuard and mod enforcement use: the security log
        /// records the kick, the message goes out as a banner and a console line, and the disconnect follows a second later.
        /// Before 1.12.5 this sent the "Incompatible version" error and disconnected in the same frame, with no warning and
        /// without EquipmentGuardKickMessage, so a player could not tell which item to take off.</summary>
        private static void Kick(ConnectedCharacter character, string reason, string item, string itemPlain, string slot)
        {
            ZNetPeer? peer = character.Peer;
            if (peer == null || peer.m_rpc == null) return;
            ModEnforcement.KickClient(peer.m_rpc, peer, reason, FormatMessage(item, slot, 0f), "EquipmentGuard", "Equipment guard kick",
                honourAdminBypass: false, kickEnabled: true, noticeSeconds: ModEnforcement.GuardKickNoticeSeconds, kickedStatus: true,
                chatMessage: FormatMessage(itemPlain, slot, 0f));
        }

        /// <summary>A prefab name spaced for the chat line, which cannot localize: "HelmetFlametal" -> "Helmet Flametal".</summary>
        private static string PlainName(GameObject prefab)
        {
            string n = prefab.name;
            var sb = new System.Text.StringBuilder(n.Length + 8);
            for (int i = 0; i < n.Length; i++)
            {
                if (i > 0 && char.IsUpper(n[i]) && !char.IsUpper(n[i - 1]))
                {
                    sb.Append(' ');
                }
                sb.Append(n[i]);
            }
            return sb.ToString();
        }

        /// <summary>The item's display token ($item_...), which the client localizes; the prefab name when it has none.</summary>
        private static string ItemLabel(GameObject prefab, ItemDrop.ItemData? itemData)
        {
            string? token = itemData?.m_shared?.m_name;
            return string.IsNullOrEmpty(token) ? prefab.name : token!;
        }
    }
}
