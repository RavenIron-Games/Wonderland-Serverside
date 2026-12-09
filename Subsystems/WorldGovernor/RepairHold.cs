using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Wonderland.Core;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// "No heal under attack" (1.12.12): structure and boat upkeep leave a piece alone until it has gone
    /// StructureUpkeepQuietSeconds without losing health. Without it, upkeep reset every damaged piece near ANY player
    /// (attackers included) to full on each pass, so a raid's damage never added up past one interval and a piece
    /// with more health than a group can deal in one interval could not be broken (Blood Fury, 2026-12-09).
    ///
    /// THE SIGNAL. Every kind of damage ends in WearNTear.ApplyDamage on the piece's OWNER, which writes the lower
    /// health into its ZDO (WEARNTEAR-DAMAGE-AND-PROTECTION-FACTS.md section 1; WearNTear.cs:1250). The owner's next
    /// ZDO packet carries it to the server, where ZDOMan.RPC_ZDOData applies it through ZDO.Deserialize - the only
    /// caller of Deserialize (TERRAIN-EDIT-DEFENCE-FACTS.md; world load is ZDO.Load). So a prefix that reads s_health
    /// before the packet and a postfix that reads it after see EVERY loss, including a hit by the piece's own owner,
    /// whose RPC_Damage never leaves its machine (ZRoutedRpc runs a call to yourself locally) and which a routed-RPC
    /// watch would miss.
    ///
    /// WHAT COUNTS. Any drop. Weather and support wear drop health too (rain 5% a minute while above half, ash, lava,
    /// snow: WearNTear.UpdateWear 549-690), and their chunks are percentages of max just as a hit's can be any size, so
    /// size cannot tell a hit from wear. The rule is honest instead: a piece losing health is not healed until it has
    /// stopped losing it. Rain stops wearing at half health, so a rained-on wall is healed one quiet window after the
    /// rain or the 50% floor; an unroofed piece in the Ashlands keeps wearing and is left to vanilla.
    /// A rise (a hammer repair, this mod's own repair) is never a drop. A brand-new ZDO (prefab 0 in the prefix,
    /// TERRAIN-EDIT-DEFENCE-FACTS) has no "before" and is never a drop. An absent key reads as the piece's max
    /// (WearNTear.Awake's default, StructureUpkeep.MaxHealth), so writing full health over an absent key is no drop.
    ///
    /// COST. One hash-set lookup per incoming ZDO, two float reads for a tracked piece, a dictionary write per drop.
    /// Entries are keyed by ZDOID (a session handle, never saved: fine for a memory of the last few minutes) and pruned
    /// once a minute. Everything inside the patches is caught: an exception escaping a Deserialize patch would abort
    /// the rest of that client's ZDO packet (ZRpc.Update, TERRAIN-EDIT-DEFENCE-FACTS).
    /// </summary>
    public static class RepairHold
    {
        private static readonly Dictionary<ZDOID, float> _lastDrop = new Dictionary<ZDOID, float>();
        private static readonly List<ZDOID> _expired = new List<ZDOID>();
        private static float _pruneTimer;
        private const float PruneSeconds = 60f;
        private const float NotTracked = float.NaN;

        private static float QuietSeconds => WonderlandConfig.StructureUpkeepQuietSeconds?.Value ?? 0f;

        /// <summary>Forget every recorded drop (a new world).</summary>
        public static void Reset()
        {
            _lastDrop.Clear();
            _pruneTimer = 0f;
        }

        /// <summary>Number of pieces currently remembered as recently damaged (for the upkeep summary line).</summary>
        public static int Count => _lastDrop.Count;

        /// <summary>
        /// True when upkeep must leave this ZDO alone: the hold is on and the ZDO lost health less than
        /// StructureUpkeepQuietSeconds ago. A hold that has run out is forgotten here.
        /// </summary>
        public static bool IsHeld(ZDO zdo)
        {
            float quiet = QuietSeconds;
            if (quiet <= 0f || zdo == null || !_lastDrop.TryGetValue(zdo.m_uid, out float at))
            {
                return false;
            }
            if (Time.time - at < quiet)
            {
                return true;
            }
            _lastDrop.Remove(zdo.m_uid);
            return false;
        }

        /// <summary>Records a loss of health on this ZDOID at the current time. Public for tests.</summary>
        public static void NoteDrop(ZDOID id)
        {
            _lastDrop[id] = Time.time;
        }

        /// <summary>The pure rule: did health go down between the two readings (both read with the max as default)?</summary>
        public static bool IsDrop(float before, float after)
        {
            return after < before - 0.01f;
        }

        public static void OnUpdate(float dt)
        {
            _pruneTimer += dt;
            if (_pruneTimer < PruneSeconds)
            {
                return;
            }
            _pruneTimer = 0f;
            if (_lastDrop.Count == 0)
            {
                return;
            }
            float quiet = QuietSeconds;
            float now = Time.time;
            _expired.Clear();
            foreach (KeyValuePair<ZDOID, float> pair in _lastDrop)
            {
                if (quiet <= 0f || now - pair.Value >= quiet)
                {
                    _expired.Add(pair.Key);
                }
            }
            for (int i = 0; i < _expired.Count; i++)
            {
                _lastDrop.Remove(_expired[i]);
            }
        }

        [HarmonyPatch(typeof(ZDO), "Deserialize", typeof(ZPackage))]
        public static class Patch_ZDO_Deserialize_RepairHold
        {
            [HarmonyPrefix]
            public static void Prefix(ZDO __instance, out float __state)
            {
                __state = NotTracked;
                try
                {
                    if (QuietSeconds <= 0f || __instance == null || !StructureUpkeep.IsTracked(__instance.m_prefab))
                    {
                        return;
                    }
                    __state = __instance.GetFloat(ZDOVars.s_health, StructureUpkeep.MaxHealth(__instance.m_prefab));
                }
                catch (Exception ex)
                {
                    __state = NotTracked;
                    WonderlandDebug.LogWarning($"[StructureUpkeep] repair hold: reading health before a packet failed: {ex.Message}");
                }
            }

            [HarmonyPostfix]
            public static void Postfix(ZDO __instance, float __state)
            {
                if (float.IsNaN(__state))
                {
                    return;
                }
                try
                {
                    if (!StructureUpkeep.IsTracked(__instance.m_prefab))
                    {
                        return; // the packet changed what this ZDO is: not a piece's health any more
                    }
                    float after = __instance.GetFloat(ZDOVars.s_health, StructureUpkeep.MaxHealth(__instance.m_prefab));
                    if (IsDrop(__state, after))
                    {
                        NoteDrop(__instance.m_uid);
                    }
                }
                catch (Exception ex)
                {
                    WonderlandDebug.LogWarning($"[StructureUpkeep] repair hold: reading health after a packet failed: {ex.Message}");
                }
            }
        }
    }
}
