using System;
using System.Collections.Generic;
using UnityEngine;
using Wonderland.Core;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// Evidence for the day-and-night list (AlwaysBlockedCreatures), in the log whatever VerboseLogging says.
    /// It LOGS ONLY: nothing here removes, moves or changes a creature.
    ///
    ///  - Every creature of that list the block stops is logged (at most 30 lines a minute, the rest counted).
    ///  - Every BlockedCreatureWatchMinutes the server looks for creatures of that list that are standing in
    ///    their blocked biomes anyway, and logs each one once with what its own flags say about where it came
    ///    from. Vanilla writes those flags when it spawns the creature (1.0.32 SpawnSystem.cs:294-329):
    ///    "huntplayer" for a hunting spawn, "DespawnInDay" for an entry that does not spawn by day,
    ///    "EventCreature" for a raid spawn. A night pack (_SpawnList_base #28) has the first two, a raid Fuling
    ///    the first and the third, a Plains night spawn only the second, a camp villager or a Plains day spawn
    ///    none.
    ///
    /// Why it exists: on the server this was written for, Fuling packs were seen at night deep in the Meadows
    /// with 1.12.10 installed and its list in place, and with VerboseLogging off nothing in the log could say
    /// whether the block had fired, or by which path the creatures had arrived.
    /// </summary>
    internal static class SpawnWatch
    {
        // ---- blocked-creature lines -------------------------------------------------------------------
        private const int MaxLinesPerMinute = 30;
        private static float _windowStart = -1000f;
        private static int _linesThisWindow;
        private static int _suppressed;

        internal static void LogBlocked(string message)
        {
            float now = Time.realtimeSinceStartup;
            if (now - _windowStart >= 60f)
            {
                if (_suppressed > 0)
                {
                    WonderlandDebug.LogAlways($"[SpawnGovernor] (+{_suppressed} more blocked creature(s) not listed in the last minute)");
                }
                _windowStart = now;
                _linesThisWindow = 0;
                _suppressed = 0;
            }
            if (_linesThisWindow >= MaxLinesPerMinute)
            {
                _suppressed++;
                return;
            }
            _linesThisWindow++;
            WonderlandDebug.LogAlways(message);
        }

        // ---- the census ---------------------------------------------------------------------------------
        private const int MaxNewLinesPerPass = 12;
        private const int ReportedCap = 4096;
        private static float _timer;
        private static bool _scanning;
        private static List<string> _prefabs = new List<string>();
        private static int _prefabIndex;
        private static int _sectorIndex;
        private static readonly List<ZDO> _found = new List<ZDO>();
        private static readonly Dictionary<ZDOID, string> _standing = new Dictionary<ZDOID, string>();
        private static readonly HashSet<ZDOID> _reported = new HashSet<ZDOID>();
        private static int _lastStanding = -1;

        /// <summary>Totals since start, for the server test: creatures found standing in a blocked biome, and passes completed.</summary>
        internal static int SeenTotal;
        internal static int PassesCompleted;
        internal static string LastLine = "";

        internal static void OnUpdate(float dt)
        {
            float minutes = WonderlandConfig.BlockedCreatureWatchMinutes?.Value ?? 0f;
            if (minutes <= 0f || WonderlandConfig.NightSpawnBlockEnabled?.Value != true || ZDOMan.instance == null || ZNetScene.instance == null || WorldGenerator.instance == null)
            {
                _scanning = false;
                _timer = 0f;
                return;
            }
            if (!_scanning)
            {
                _timer += dt;
                if (_timer < minutes * 60f)
                {
                    return;
                }
                _timer = 0f;
                _prefabs = new List<string>(SpawnGovernor.CurrentRules().Always.Keys);
                if (_prefabs.Count == 0)
                {
                    return;
                }
                _prefabIndex = 0;
                _sectorIndex = 0;
                _found.Clear();
                _standing.Clear();
                _scanning = true;
            }

            // One slice a frame: vanilla's own scan helper walks 400 occupied sectors per call (1.0.32 ZDOMan.cs:1493-1546).
            bool prefabDone = ZDOMan.instance.GetAllZDOsWithPrefabIterative(_prefabs[_prefabIndex], _found, ref _sectorIndex);
            if (!prefabDone)
            {
                return;
            }
            Judge(_prefabs[_prefabIndex]);
            _found.Clear();
            _sectorIndex = 0;
            _prefabIndex++;
            if (_prefabIndex < _prefabs.Count)
            {
                return;
            }
            _scanning = false;
            Report();
        }

        private static void Judge(string prefab)
        {
            SpawnRules rules = SpawnGovernor.CurrentRules();
            if (!rules.Always.TryGetValue(prefab, out int scope))
            {
                return;
            }
            foreach (ZDO zdo in _found)   // the helper can hand a sector's objects back twice: the dictionary takes each once
            {
                if (zdo == null || !zdo.IsValid() || _standing.ContainsKey(zdo.m_uid))
                {
                    continue;
                }
                Vector3 position = zdo.GetPosition();
                int biomes = SpawnGovernor.BiomesAt(position);
                if ((biomes & scope) == 0)
                {
                    continue;
                }
                _standing[zdo.m_uid] = Describe(prefab, zdo, position, biomes);
            }
        }

        private static string Describe(string prefab, ZDO zdo, Vector3 position, int biomes)
        {
            bool hunt = zdo.GetBool(ZDOVars.s_huntPlayer);
            bool leavesAtDawn = zdo.GetBool(ZDOVars.s_despawnInDay);
            bool raid = zdo.GetBool(ZDOVars.s_eventCreature);
            string origin =
                raid ? "raid creature (EventCreature" + (hunt ? ", hunting" : "") + ")"
                : hunt && leavesAtDawn ? "night pack (hunting, leaves at dawn)"
                : leavesAtDawn ? "night spawn that does not hunt (leaves at dawn)"
                : hunt ? "hunting, no night or raid flag"
                : "no spawn flags (camp villager, day spawn, or made by another mod or an admin)";
            long spawnTicks = zdo.GetLong(ZDOVars.s_spawnTime, 0L);
            string age = "age unknown";
            if (spawnTicks > 0L && ZNet.instance != null)
            {
                double seconds = (ZNet.instance.GetTime() - new DateTime(spawnTicks)).TotalSeconds;
                age = seconds >= 0 ? $"spawned {seconds:0} game-s ago" : "spawn time in the future";
            }
            long owner = zdo.GetOwner();
            string held =
                owner == 0L ? "nobody"
                : owner == ZDOMan.GetSessionID() ? "the server"
                : ZNet.instance?.GetPeer(owner)?.m_playerName is string name && name.Length > 0 ? "player " + name
                : "a peer";
            return $"'{prefab}' at ({position.x:0}, {position.z:0}), biome here {(Heightmap.Biome)biomes}: {origin}; level {zdo.GetInt(ZDOVars.s_level, 1)}; {age}; simulated by {held}";
        }

        private static void Report()
        {
            PassesCompleted++;
            int fresh = 0, listed = 0;
            foreach (KeyValuePair<ZDOID, string> entry in _standing)
            {
                if (_reported.Contains(entry.Key))
                {
                    continue;
                }
                if (_reported.Count >= ReportedCap)
                {
                    _reported.Clear();
                }
                _reported.Add(entry.Key);
                fresh++;
                SeenTotal++;
                if (listed < MaxNewLinesPerPass)
                {
                    listed++;
                    LastLine = $"[SpawnGovernor] watch: {entry.Value}. Not removed: it did not come through a spawn the block sees, or it walked here.";
                    WonderlandDebug.LogAlways(LastLine);
                }
            }
            if (fresh > listed)
            {
                WonderlandDebug.LogAlways($"[SpawnGovernor] watch: (+{fresh - listed} more new one(s) not listed)");
            }
            if (_standing.Count != _lastStanding && (_standing.Count > 0 || _lastStanding > 0))
            {
                WonderlandDebug.LogAlways($"[SpawnGovernor] watch: {_standing.Count} creature(s) of the day-and-night list standing in their blocked biomes now ({fresh} new since the last look).");
            }
            _lastStanding = _standing.Count;
        }
    }
}
