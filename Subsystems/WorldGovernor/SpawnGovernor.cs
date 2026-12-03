using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Wonderland.Core;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// Reactive night-spawn blocking in configured biomes. SpawnSystem.UpdateSpawning - vanilla's own
    /// ambient-spawn driver - is gated on Player.m_localPlayer, so it runs on each connected player's
    /// own client, never on the dedicated server; there is nothing server-side to prevent there. What
    /// the server *does* see is every ZDO a client creates, the moment it arrives in ZDOMan.RPC_ZDOData.
    /// Destroying a freshly-registered hostile creature's ZDO right there is the server-side equivalent
    /// of "this never spawned", without ever intercepting the spawn decision itself.
    ///
    /// Two hooks, not one, because of the order RPC_ZDOData does things (read straight from vanilla
    /// ZDOMan.RPC_ZDOData): for an unknown ZDOID it calls the private CreateNewZDO(ZDOID, Vector3, int)
    /// overload with prefabHash 0, and only afterwards sets the owner, the position, and finally calls
    /// zdo.Deserialize(pkg) - which is where the prefab hash actually arrives. A postfix on CreateNewZDO
    /// alone therefore always sees GetPrefab() == 0 and can never act (the first version of this file had
    /// exactly that bug). So CreateNewZDO's postfix only *remembers* the new ZDOID, and ZDO.Deserialize's
    /// postfix - the first moment the prefab is known - does the actual check, for that ZDOID only.
    /// prefabHash 0 is what distinguishes the network-receive path from the server's own public
    /// CreateNewZDO(Vector3, int) wrapper, which always passes a real hash.
    ///
    /// The destroy itself mirrors vanilla's own dead-ZDO branch in the same method: SetOwner to this
    /// session first, then DestroyZDO. DestroyZDO is a no-op unless the caller owns the ZDO, and by the
    /// time Deserialize runs RPC_ZDOData has already handed ownership to the client that spawned it.
    /// </summary>
    [HarmonyPatch]
    public static class SpawnGovernor
    {
        /// <summary>ZDOIDs created via the network-receive path, awaiting the Deserialize that names their prefab.</summary>
        private static readonly HashSet<ZDOID> _pendingNew = new HashSet<ZDOID>();

        /// <summary>
        /// RPC_ZDOData always Deserializes immediately after CreateNewZDO, so this set is drained within
        /// the same call and never grows in practice. The cap is a belt-and-braces bound so an unexpected
        /// code path can never turn it into a leak.
        /// </summary>
        private const int PendingCap = 4096;

        [HarmonyPatch(typeof(ZDOMan), "CreateNewZDO", typeof(ZDOID), typeof(Vector3), typeof(int))]
        [HarmonyPostfix]
        public static void Postfix_CreateNewZDO(ZDO __result, [HarmonyArgument(2)] int prefabHash)
        {
            if (__result == null || prefabHash != 0 || WonderlandConfig.NightSpawnBlockEnabled?.Value != true)
            {
                return;
            }
            if (_pendingNew.Count >= PendingCap)
            {
                _pendingNew.Clear();
            }
            _pendingNew.Add(__result.m_uid);
        }

        [HarmonyPatch(typeof(ZDO), "Deserialize", typeof(ZPackage))]
        [HarmonyPostfix]
        public static void Postfix_Deserialize(ZDO __instance)
        {
            // Fast path for the overwhelmingly common case - an update to a ZDO the server already knew.
            if (_pendingNew.Count == 0 || !_pendingNew.Remove(__instance.m_uid))
            {
                return;
            }
            Evaluate(__instance);
        }

        /// <summary>
        /// The second path. The network hooks above only see creatures a CLIENT spawned and sent up.
        /// When the server itself runs a zone's SpawnSystem (NoodlesMcDoodles ServerRunsWorld, or any
        /// mod that hands spawning to the server), the creature is instantiated locally and its ZDO is
        /// made through the public CreateNewZDO(Vector3, int) with a real prefab hash, so the network
        /// hooks never fire. SpawnSystem.Spawn is the one place every ambient and raid spawn goes
        /// through on whichever machine runs it (vanilla UpdateSpawnList -> Spawn), so a prefix here
        /// stops the creature before it exists, with the same rules. On a machine that never runs a
        /// SpawnSystem this simply never fires.
        /// </summary>
        [HarmonyPatch(typeof(SpawnSystem), "Spawn")]
        [HarmonyPrefix]
        public static bool Prefix_SpawnSystemSpawn(SpawnSystem.SpawnData critter, Vector3 spawnPoint)
        {
            if (critter?.m_prefab == null || !ShouldBlock(critter.m_prefab.name, spawnPoint))
            {
                return true;
            }
            WonderlandDebug.LogInfo($"[SpawnGovernor] stopped '{critter.m_prefab.name}' spawning at {spawnPoint} (server-run spawner) - blocked nighttime tier in a blocked biome.");
            BarrkBot.BarrkBotStats.OnSpawnCulled();
            return false;
        }

        private static void Evaluate(ZDO zdo)
        {
            if (ZNetScene.instance == null || ZDOMan.instance == null)
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            if (prefab == null || !ShouldBlock(prefab.name, zdo.GetPosition()))
            {
                return;
            }

            WonderlandDebug.LogInfo($"[SpawnGovernor] destroyed newly-spawned '{prefab.name}' at {zdo.GetPosition()} - blocked nighttime tier in a blocked biome.");
            BarrkBot.BarrkBotStats.OnSpawnCulled();
            zdo.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(zdo);
        }

        /// <summary>The one rule both paths share: enabled, night, a listed creature, in a biome that entry covers.</summary>
        internal static bool ShouldBlock(string prefabName, Vector3 position)
        {
            if (WonderlandConfig.NightSpawnBlockEnabled?.Value != true || !EnvMan.IsNight() || WorldGenerator.instance == null)
            {
                return false;
            }
            if (!CurrentRules().Creatures.TryGetValue(prefabName, out Heightmap.Biome blockedIn))
            {
                return false;
            }
            return (blockedIn & WorldGenerator.instance.GetBiome(position)) != 0;
        }

        /// <summary>
        /// Parsed creature list. An entry is either a bare prefab name (blocked in every biome of
        /// NightSpawnBlockedBiomes) or "Prefab:Biome|Biome" (blocked only in the biomes named after the
        /// colon, whatever the shared list says). The scoped form exists because one shared biome list
        /// cannot express "Fulings out of the Meadows but still at home in the Plains": the Plains is on
        /// the shared list for the Seekers, Charred and Fenrings. Re-parsed only when either string changes.
        /// </summary>
        private sealed class Rules
        {
            public string CreatureSource = "";
            public string BiomeSource = "";
            public Heightmap.Biome DefaultBiomes;
            public readonly Dictionary<string, Heightmap.Biome> Creatures = new Dictionary<string, Heightmap.Biome>(System.StringComparer.OrdinalIgnoreCase);
        }

        private static Rules _rules = new Rules { CreatureSource = "\0", BiomeSource = "\0" };

        private static Rules CurrentRules()
        {
            string creatures = WonderlandConfig.NightSpawnBlockedCreatures?.Value ?? "";
            string biomes = WonderlandConfig.NightSpawnBlockedBiomes?.Value ?? "";
            Rules current = _rules;
            if (current.CreatureSource == creatures && current.BiomeSource == biomes)
            {
                return current;
            }
            Rules parsed = Parse(creatures, biomes);
            _rules = parsed;
            return parsed;
        }

        internal static Heightmap.Biome ParseBiomes(string list, char separator)
        {
            Heightmap.Biome result = Heightmap.Biome.None;
            foreach (string entry in list.Split(separator))
            {
                string name = entry.Trim();
                if (name.Length > 0 && System.Enum.TryParse(name, true, out Heightmap.Biome parsed))
                {
                    result |= parsed;
                }
                else if (name.Length > 0)
                {
                    WonderlandDebug.LogWarning($"[SpawnGovernor] '{name}' is not a biome name - ignored. Use: Meadows, BlackForest, Swamp, Mountain, Plains, Mistlands, AshLands, DeepNorth, Ocean.");
                }
            }
            return result;
        }

        private static Rules Parse(string creatures, string biomes)
        {
            var rules = new Rules
            {
                CreatureSource = creatures,
                BiomeSource = biomes,
                DefaultBiomes = ParseBiomes(biomes, ','),
            };
            foreach (string raw in creatures.Split(','))
            {
                string entry = raw.Trim();
                if (entry.Length == 0)
                {
                    continue;
                }
                Heightmap.Biome scope = rules.DefaultBiomes;
                int colon = entry.IndexOf(':');
                if (colon >= 0)
                {
                    scope = ParseBiomes(entry.Substring(colon + 1), '|');
                    entry = entry.Substring(0, colon).Trim();
                    if (scope == Heightmap.Biome.None)
                    {
                        WonderlandDebug.LogWarning($"[SpawnGovernor] '{raw.Trim()}' names no valid biome after ':' - entry ignored.");
                        continue;
                    }
                }
                if (entry.Length == 0)
                {
                    continue;
                }
                // Stored resolved: a bare entry holds the shared biomes, a scoped one its own. A creature
                // listed twice is blocked in the union of both.
                rules.Creatures[entry] = rules.Creatures.TryGetValue(entry, out Heightmap.Biome existing) ? existing | scope : scope;
            }
            return rules;
        }
    }
}
