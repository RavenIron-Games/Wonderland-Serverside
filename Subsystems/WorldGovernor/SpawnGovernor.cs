using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Wonderland.Core;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// Reactive spawn blocking in configured biomes: a night list (NightSpawnBlockedCreatures) and a
    /// day-and-night list (AlwaysBlockedCreatures); the rules themselves live in SpawnRules.cs.
    /// SpawnSystem.UpdateSpawning - vanilla's own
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
            Announce(critter.m_prefab.name, $"[SpawnGovernor] stopped '{critter.m_prefab.name}' spawning at {spawnPoint} (server-run spawner) - on a blocked-creature list for this biome.");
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

            Announce(prefab.name, $"[SpawnGovernor] destroyed newly-spawned '{prefab.name}' at {zdo.GetPosition()} - on a blocked-creature list for this biome.");
            BarrkBot.BarrkBotStats.OnSpawnCulled();
            zdo.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(zdo);
        }

        /// <summary>
        /// A creature of the day-and-night list is logged whatever VerboseLogging says (SpawnWatch explains why);
        /// the night list keeps its verbose-only line, as before.
        /// </summary>
        private static void Announce(string prefabName, string message)
        {
            if (CurrentRules().Always.ContainsKey(prefabName))
            {
                SpawnWatch.LogBlocked(message + (EnvMan.IsNight() ? " Night." : " Day."));
            }
            else
            {
                WonderlandDebug.LogInfo(message);
            }
        }

        /// <summary>
        /// The one rule both paths share: enabled, a listed creature (the day-and-night list, or the night
        /// list while it is night), in a biome that entry covers. The name is tested first, so the biome
        /// lookups only run for a creature that is on a list at all.
        /// </summary>
        internal static bool ShouldBlock(string prefabName, Vector3 position)
        {
            if (WonderlandConfig.NightSpawnBlockEnabled?.Value != true || WorldGenerator.instance == null)
            {
                return false;
            }
            SpawnRules rules = CurrentRules();
            bool night = EnvMan.IsNight();
            if (!rules.Lists(prefabName, night))
            {
                return false;
            }
            return rules.Blocks(prefabName, BiomesAt(position), night);
        }

        /// <summary>
        /// Every biome a point counts as, as a mask: the exact biome at the point (what the map and the HUD
        /// show, and all 1.12.10 looked at) OR the zone-corner biome vanilla's spawn test used for it (see
        /// <see cref="ZoneBiome"/>). Either being listed blocks the creature: the first keeps a Plains spawn
        /// off ground the map calls Meadows, the second catches a Meadows spawn on a strip the exact lookup
        /// calls Plains. RaidGovernor uses the same mask for a raid's centre.
        /// </summary>
        internal static int BiomesAt(Vector3 position)
        {
            WorldGenerator generator = WorldGenerator.instance;
            int mask = (int)generator.GetBiome(position);
            int corner = ZoneCornerBiome(generator, position);
            return mask | corner;
        }

        /// <summary>
        /// 0 when the sector grid cannot answer. GetBiomeSector hands back the shared placeholder sectors
        /// while the biome data is missing or still generating (1.0.32 WorldGenerator.cs:845-878:
        /// EmptyBlackForest / EmptyMeadows) - trusting one would call every point in the world Meadows and
        /// delete the Plains' Fulings, so any placeholder corner means "exact biome only".
        /// </summary>
        private static int ZoneCornerBiome(WorldGenerator generator, Vector3 position)
        {
            try
            {
                float x0 = ZoneBiome.ZoneIndex(position.x) * ZoneBiome.ZoneSize - ZoneBiome.ZoneSize * 0.5f;
                float z0 = ZoneBiome.ZoneIndex(position.z) * ZoneBiome.ZoneSize - ZoneBiome.ZoneSize * 0.5f;
                BiomeSector s0 = generator.GetBiomeSector(x0, z0);
                BiomeSector s1 = generator.GetBiomeSector(x0 + ZoneBiome.ZoneSize, z0);
                BiomeSector s2 = generator.GetBiomeSector(x0, z0 + ZoneBiome.ZoneSize);
                BiomeSector s3 = generator.GetBiomeSector(x0 + ZoneBiome.ZoneSize, z0 + ZoneBiome.ZoneSize);
                if (IsPlaceholder(s0) || IsPlaceholder(s1) || IsPlaceholder(s2) || IsPlaceholder(s3))
                {
                    return 0;
                }
                return ZoneBiome.CornerVote((int)s0.Biome, (int)s1.Biome, (int)s2.Biome, (int)s3.Biome,
                    ZoneBiome.Normalized(position.x), ZoneBiome.Normalized(position.z));
            }
            catch (System.Exception ex)
            {
                if (!_cornerLookupFailed)
                {
                    _cornerLookupFailed = true;
                    WonderlandDebug.LogWarning($"[SpawnGovernor] zone-corner biome lookup failed ({ex.GetType().Name}: {ex.Message}) - using the exact biome only. Logged once.");
                }
                return 0;
            }
        }

        private static bool _cornerLookupFailed;

        /// <summary>The biome a piece standing here sees (Heightmap.FindBiome: the zone-corner vote). 0 while the game's biome grid is not up yet.</summary>
        internal static int GroundBiomeAt(Vector3 position)
        {
            return WorldGenerator.instance != null ? ZoneCornerBiome(WorldGenerator.instance, position) : 0;
        }

        /// <summary>
        /// One line shortly after world start: what the two lists hold and whether the sector grid answers on
        /// this machine. The zone-corner half of <see cref="BiomesAt"/> falls back to the exact biome in silence
        /// while the grid is not there, so the log is where an admin (and the server test) can see which one is
        /// in force. The grid is built in the background after the world loads - on a 1.0.32 dedicated server it
        /// answered about 12 s after world start, and a report made at world start itself said "not available" -
        /// so the line waits for it, a second at a time, and gives up after five minutes. Sampled at the world
        /// centre (any biome: one test world had Meadows there, the next had Ocean).
        /// </summary>
        internal static void ReportOnWorldReady()
        {
            _reportPending = true;
            _reportWaited = 0f;
            _reportTimer = 0f;
        }

        private const float ReportGiveUpSeconds = 300f;
        private static bool _reportPending;
        private static float _reportWaited;
        private static float _reportTimer;

        internal static void OnUpdate(float dt)
        {
            if (!_reportPending)
            {
                return;
            }
            _reportTimer += dt;
            if (_reportTimer < 1f)
            {
                return;
            }
            _reportWaited += _reportTimer;
            _reportTimer = 0f;
            if (WonderlandConfig.NightSpawnBlockEnabled?.Value != true || WorldGenerator.instance == null)
            {
                return;
            }
            int corner = ZoneCornerBiome(WorldGenerator.instance, Vector3.zero);
            if (corner == 0 && _reportWaited < ReportGiveUpSeconds)
            {
                return;
            }
            _reportPending = false;
            SpawnRules rules = CurrentRules();
            int exact = (int)WorldGenerator.instance.GetBiome(Vector3.zero);
            string grid = corner != 0
                ? $"zone-corner biome lookup OK (world centre: exact {(Heightmap.Biome)exact}, zone-corner {(Heightmap.Biome)corner})"
                : $"zone-corner biome lookup NOT AVAILABLE after {ReportGiveUpSeconds:0} s (world centre: exact {(Heightmap.Biome)exact}) - the exact biome alone is used until the biome data is ready";
            WonderlandDebug.LogAlways($"[SpawnGovernor] {rules.Night.Count} night-list and {rules.Always.Count} day-and-night creature entries ({string.Join(", ", rules.Always.Keys)}); {grid}.");
        }

        private static bool IsPlaceholder(BiomeSector sector)
        {
            return sector == null || ReferenceEquals(sector, BiomeSector.Empty) || ReferenceEquals(sector, BiomeSector.EmptyMeadows)
                || ReferenceEquals(sector, BiomeSector.EmptyBlackForest) || ReferenceEquals(sector, BiomeSector.EmptyEdge);
        }

        /// <summary>
        /// Parsed lists (see <see cref="SpawnRules"/> for the entry forms). Re-parsed only when one of the
        /// three strings changes, so a cfg edit on the running server takes effect at the next spawn.
        /// </summary>
        private static SpawnRules _rules = new SpawnRules { NightSource = "\0", BiomeSource = "\0", AlwaysSource = "\0" };

        internal static SpawnRules CurrentRules()
        {
            string creatures = WonderlandConfig.NightSpawnBlockedCreatures?.Value ?? "";
            string biomes = WonderlandConfig.NightSpawnBlockedBiomes?.Value ?? "";
            string always = WonderlandConfig.AlwaysBlockedCreatures?.Value ?? "";
            SpawnRules current = _rules;
            if (current.NightSource == creatures && current.BiomeSource == biomes && current.AlwaysSource == always)
            {
                return current;
            }
            SpawnRules parsed = SpawnRules.Parse(creatures, biomes, always, BiomeByName, message => WonderlandDebug.LogWarning("[SpawnGovernor] " + message));
            _rules = parsed;
            return parsed;
        }

        /// <summary>Heightmap.Biome by name, case-insensitive (a number works too, for a biome another mod added). 0 = not a biome.</summary>
        internal static int BiomeByName(string name)
        {
            return System.Enum.TryParse(name, true, out Heightmap.Biome parsed) ? (int)parsed : 0;
        }
    }
}
