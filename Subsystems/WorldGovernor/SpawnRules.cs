using System;
using System.Collections.Generic;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// The spawn-block rules with no game, Unity or BepInEx type in them, so a plain test host can load
    /// this class from the shipped DLL and run it (../WonderlandTests/spawn-rules-test). Biomes are the
    /// integer values of Heightmap.Biome; the caller supplies the name -> value resolver.
    ///
    /// Two lists, same entry syntax:
    ///  - NIGHT: a bare prefab name (blocked in the shared biome list) or "Prefab:Biome|Biome" (blocked
    ///    only in the biomes after the colon). Applied only while it is night.
    ///  - ALWAYS: scoped entries only, applied day and night. A bare name is refused there on purpose:
    ///    it would inherit the shared list, which holds the Plains for the Seeker/Charred/Fenring
    ///    families, and "Goblin" bare would then empty the Fulings' home biome around the clock.
    ///
    /// Why ALWAYS exists (vanilla 1.0.32 data, server bundles c4210710 and d59cfac, extracted 2026-12-06):
    /// the night gate was inherited from the original night-spawn feature, but Fulings reach the starter
    /// lands by day through three vanilla paths - the army_goblin raid (its three spawners are day AND
    /// night, any biome, hunting, and only the raid's CENTRE is biome-checked), the Plains day spawner
    /// (_SpawnList_base #43) and the Goblin Plains alt biome (day and night, groups of 5-7) in a zone the
    /// game calls Plains while the map calls the ground Meadows, and one-shot camp spawners
    /// (GoblinCamp2 / StoneTower / StoneHenge / Ruin3 are placed with biomeArea Everything, i.e. on Plains
    /// edges too) when the zone is first visited by day.
    /// </summary>
    public sealed class SpawnRules
    {
        public string NightSource = "";
        public string BiomeSource = "";
        public string AlwaysSource = "";

        /// <summary>Shared biome mask for bare NIGHT entries.</summary>
        public int DefaultBiomes;

        /// <summary>Prefab -> biome mask, applied at night only.</summary>
        public readonly Dictionary<string, int> Night = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Prefab -> biome mask, applied day and night.</summary>
        public readonly Dictionary<string, int> Always = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>True when the prefab is on either list at all - the cheap test to run before any biome lookup.</summary>
        public bool Lists(string prefabName, bool isNight)
        {
            return Always.ContainsKey(prefabName) || (isNight && Night.ContainsKey(prefabName));
        }

        /// <summary>
        /// The one decision. <paramref name="biomesAtPoint"/> is a MASK: every biome the point counts as
        /// (see <see cref="ZoneBiome"/> - the exact biome and the zone-corner biome vanilla's own spawn
        /// test used can differ within a zone of a border, and a creature is blocked when either is listed).
        /// </summary>
        public bool Blocks(string prefabName, int biomesAtPoint, bool isNight)
        {
            if (Always.TryGetValue(prefabName, out int always) && (always & biomesAtPoint) != 0)
            {
                return true;
            }
            return isNight && Night.TryGetValue(prefabName, out int night) && (night & biomesAtPoint) != 0;
        }

        /// <summary>Parses a biome list ("Meadows,BlackForest" or "Meadows|BlackForest") into a mask. Unknown names are reported and skipped.</summary>
        public static int ParseBiomes(string list, char separator, Func<string, int> biomeByName, Action<string>? warn)
        {
            int result = 0;
            foreach (string entry in (list ?? "").Split(separator))
            {
                string name = entry.Trim();
                if (name.Length == 0)
                {
                    continue;
                }
                int value = biomeByName(name);
                if (value != 0)
                {
                    result |= value;
                }
                else
                {
                    warn?.Invoke($"'{name}' is not a biome name - ignored. Use: Meadows, BlackForest, Swamp, Mountain, Plains, Mistlands, AshLands, DeepNorth, Ocean.");
                }
            }
            return result;
        }

        public static SpawnRules Parse(string nightCreatures, string sharedBiomes, string alwaysCreatures, Func<string, int> biomeByName, Action<string>? warn)
        {
            var rules = new SpawnRules
            {
                NightSource = nightCreatures ?? "",
                BiomeSource = sharedBiomes ?? "",
                AlwaysSource = alwaysCreatures ?? "",
            };
            rules.DefaultBiomes = ParseBiomes(rules.BiomeSource, ',', biomeByName, warn);
            ParseList(rules.NightSource, rules.Night, rules.DefaultBiomes, true, biomeByName, warn);
            ParseList(rules.AlwaysSource, rules.Always, 0, false, biomeByName, warn);
            return rules;
        }

        private static void ParseList(string source, Dictionary<string, int> into, int bareScope, bool bareAllowed, Func<string, int> biomeByName, Action<string>? warn)
        {
            foreach (string raw in source.Split(','))
            {
                string entry = raw.Trim();
                if (entry.Length == 0)
                {
                    continue;
                }
                int scope = bareScope;
                int colon = entry.IndexOf(':');
                if (colon >= 0)
                {
                    scope = ParseBiomes(entry.Substring(colon + 1), '|', biomeByName, warn);
                    entry = entry.Substring(0, colon).Trim();
                    if (scope == 0)
                    {
                        warn?.Invoke($"'{raw.Trim()}' names no valid biome after ':' - entry ignored.");
                        continue;
                    }
                }
                else if (!bareAllowed)
                {
                    warn?.Invoke($"'{entry}' in AlwaysBlockedCreatures has no ':Biome' part - entry ignored. This list only takes scoped entries such as Goblin:Meadows|BlackForest, so a creature can never be removed from its home biome by a missing colon.");
                    continue;
                }
                if (entry.Length == 0)
                {
                    continue;
                }
                // Stored resolved: a bare entry holds the shared biomes, a scoped one its own. A creature
                // listed twice is blocked in the union of both.
                into[entry] = into.TryGetValue(entry, out int existing) ? existing | scope : scope;
            }
        }
    }

    /// <summary>
    /// The biome vanilla's spawn test sees, reproduced without a Heightmap (a dedicated server has none
    /// loaded for a zone only a client is simulating).
    ///
    /// SpawnSystem.IsSpawnPointGood (1.0.32 SpawnSystem.cs:332-337) takes its biome from
    /// ZoneSystem.GetGroundData -> Heightmap.GetBiome(point) (ZoneSystem.cs:2903-2918, Heightmap.cs:477-509):
    /// when the zone's four corner biomes agree the whole 64 m zone IS that biome, otherwise each corner
    /// votes with weight (1.414 - distance)^3 in normalised zone coordinates and the heaviest biome wins.
    /// The corners come from the 12 m sector grid (HeightmapBuilder.cs:153-158, WorldGenerator.GetBiomeSector).
    /// WorldGenerator.GetBiome(x, z) - what 1.12.10 used, and what the minimap and the HUD biome name follow -
    /// is the exact noise answer at the point. The two disagree up to a zone's width from any border: a zone
    /// with four Meadows corners spawns Meadows creatures on a strip the exact lookup calls Plains, and a
    /// zone with four Plains corners spawns Plains creatures on ground the map calls Meadows.
    /// </summary>
    public static class ZoneBiome
    {
        public const float ZoneSize = 64f;

        /// <summary>Zone index along one axis, as ZoneSystem.GetZone (ZoneSystem.cs:2977-2982).</summary>
        public static int ZoneIndex(float coordinate)
        {
            return (int)Math.Floor((float)(((double)coordinate + 32.0) / 64.0));
        }

        /// <summary>Position inside the zone along one axis, 0..1, as Heightmap.WorldToNormalizedHM (Heightmap.cs:1027-1033).</summary>
        public static float Normalized(float coordinate)
        {
            return (coordinate - ZoneIndex(coordinate) * ZoneSize) / ZoneSize + 0.5f;
        }

        /// <summary>
        /// Heightmap.GetBiome's corner vote. Corners in vanilla order: c0 (x0,z0), c1 (x1,z0), c2 (x0,z1),
        /// c3 (x1,z1). A tie goes to the lower Heightmap.BiomeIndex, as vanilla's strictly-greater scan does.
        /// </summary>
        public static int CornerVote(int c0, int c1, int c2, int c3, float nx, float ny)
        {
            if (c0 == c1 && c0 == c2 && c0 == c3)
            {
                return c0;
            }
            int[] biome = { c0, c1, c2, c3 };
            float[] weight = { Weight(nx, ny, 0f, 0f), Weight(nx, ny, 1f, 0f), Weight(nx, ny, 0f, 1f), Weight(nx, ny, 1f, 1f) };
            int best = 0;
            float bestWeight = -99999f;
            int bestIndex = int.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                float total = 0f;
                for (int j = 0; j < 4; j++)
                {
                    if (biome[j] == biome[i])
                    {
                        total += weight[j];
                    }
                }
                int index = BiomeIndex(biome[i]);
                if (total > bestWeight || (total == bestWeight && index < bestIndex))
                {
                    best = biome[i];
                    bestWeight = total;
                    bestIndex = index;
                }
            }
            return best;
        }

        /// <summary>Heightmap.Distance (Heightmap.cs:459-466), same float steps.</summary>
        private static float Weight(float x, float y, float rx, float ry)
        {
            float dx = (float)((double)x - (double)rx);
            float dy = (float)((double)y - (double)ry);
            float distance = (float)Math.Sqrt((float)((double)dx * (double)dx + (double)dy * (double)dy));
            float left = (float)(1.4140000343322754 - (double)distance);
            return (float)((double)left * (double)left * (double)left);
        }

        /// <summary>Heightmap.BiomeIndex order (Heightmap.cs:32-45). A biome a mod added sorts after the vanilla ones.</summary>
        private static int BiomeIndex(int biome)
        {
            switch (biome)
            {
                case 1: return 1;      // Meadows
                case 2: return 2;      // Swamp
                case 4: return 3;      // Mountain
                case 8: return 4;      // BlackForest
                case 16: return 5;     // Plains
                case 32: return 6;     // AshLands
                case 64: return 7;     // DeepNorth
                case 256: return 8;    // Ocean
                case 512: return 9;    // Mistlands
                default: return 100;
            }
        }
    }
}
