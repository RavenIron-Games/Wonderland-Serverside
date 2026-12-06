using HarmonyLib;
using UnityEngine;
using Wonderland.Core;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// Blocks configured raid events from triggering in configured biomes. One of the few pieces of
    /// the old mod that was already architecturally sound: RandEventSystem.UpdateRandomEvent/
    /// SetRandomEvent is gated on ZNet.instance.IsServer(), genuinely server-authoritative, unlike
    /// almost everything else in the old codebase.
    /// </summary>
    [HarmonyPatch]
    public static class RaidGovernor
    {
        [HarmonyPatch(typeof(RandEventSystem), "SetRandomEvent")]
        [HarmonyPrefix]
        public static bool Prefix_SetRandomEvent(RandomEvent ev, Vector3 pos)
        {
            if (WonderlandConfig.RaidBlockEnabled?.Value != true || ev == null || WorldGenerator.instance == null)
            {
                return true;
            }

            if (!IsEventBlocked(ev.m_name))
            {
                return true;
            }

            // The raid's centre is a player's position. Same mask as the spawn block: the exact biome there,
            // or the zone-corner biome the game's spawn rule uses, so a base within a zone of the border of a
            // blocked biome counts as inside it (SpawnGovernor.BiomesAt).
            int biomes = SpawnGovernor.BiomesAt(pos);
            if (!IsBiomeBlocked(biomes))
            {
                return true;
            }

            WonderlandDebug.LogInfo($"[RaidGovernor] blocked raid event '{ev.m_name}' in biome '{(Heightmap.Biome)biomes}'.");
            BarrkBot.BarrkBotStats.OnRaidBlocked();
            return false;
        }

        private static bool IsBiomeBlocked(int biomesAtPoint)
        {
            string list = WonderlandConfig.RaidBlockedBiomes?.Value ?? "";
            foreach (string entry in list.Split(','))
            {
                if ((SpawnGovernor.BiomeByName(entry.Trim()) & biomesAtPoint) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsEventBlocked(string eventName)
        {
            string list = WonderlandConfig.RaidBlockedEvents?.Value ?? "";
            string lowerEvent = eventName.ToLowerInvariant();
            foreach (string entry in list.Split(','))
            {
                string trimmed = entry.Trim();
                if (trimmed.Length > 0 && lowerEvent.Contains(trimmed.ToLowerInvariant()))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
