using System;
using System.Collections.Generic;
using AliceLink;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.Companion;
using Wonderland.Subsystems.WorldGovernor;

namespace Wonderland.Subsystems.ItemFlow
{
    /// <summary>
    /// Bees in every biome (section 21).
    ///
    /// Beehive.CheckBiome runs in the player's own game, and Beehive.m_biome is an enum, which ZNetView.LoadFields does not
    /// read (1.0.32 ZNetView.cs:145-215), so a server cannot unlock a hive for a vanilla client. Two halves instead:
    ///   - without Alice: where the game refuses the biome nobody's game runs the hive, so this engine makes the honey, at the
    ///     hive's own rate and cap, straight into its ZDO. Beehive.Interact tests the honey level BEFORE the biome, so the
    ///     player collects it as always. An EMPTY hive still says the bees do not like the biome.
    ///   - with Alice (Feature.BeesAnywhere): her game accepts the biome and runs the hive itself, message and bees included.
    ///     A hive her game owns and has loaded is left to her.
    /// Both use the hive's own clock (s_lastTime + s_product), so the same time is never paid twice - see HiveRules.Tick.
    ///
    /// The server never takes ownership: RPC_Extract goes to the owner, and a dedicated server has no Beehive to answer it.
    /// </summary>
    public static class HiveEngine
    {
        private const string Tag = "HiveEngine";
        private const float Interval = 5f;
        private const int ChunksPerInterval = 20;

        /// <summary>A game that runs a hive stamps its clock every 10 s; a minute of silence means nobody does.</summary>
        private const double MinIdleSeconds = 60.0;

        /// <summary>A write that crosses a player's own "take honey" could hand the honey out twice, so a due hive waits while
        /// somebody is in reach - but never longer than this, or a hive beside a workbench would look dead.</summary>
        private const float ReachMetres = 6f;
        private const double ReachGraceSeconds = 60.0;

        private struct Hive
        {
            public string Name;
            public int Biomes;
            public float SecondsPerHoney;
            public int MaxHoney;
        }

        private static readonly Dictionary<int, Hive> Hives = new Dictionary<int, Hive>();
        private static readonly Action<ZDO> Visit = Process;
        private static BudgetedSweep? _sweep;
        private static float _timer;
        private static string? _maskRaw;
        private static int _mask;
        private static int _made;
        private static float _azuSeconds;
        private static int _azuMax;

        /// <summary>The biomes the admin unlocked, 0 when the feature is off. Alice gets this value.</summary>
        public static int UnlockedBiomes
        {
            get
            {
                if (WonderlandConfig.BeehivesAnywhere?.Value != true)
                {
                    return 0;
                }
                string raw = WonderlandConfig.BeehiveBiomes?.Value ?? "All";
                if (!string.Equals(raw, _maskRaw, StringComparison.Ordinal))
                {
                    _maskRaw = raw;
                    List<string> unknown = new List<string>();
                    _mask = HiveRules.ParseBiomes(raw, unknown);
                    if (unknown.Count > 0)
                    {
                        WonderlandDebug.LogWarning($"[{Tag}] BeehiveBiomes: no biome is called {string.Join(", ", unknown)} - ignored.");
                    }
                }
                return _mask;
            }
        }

        /// <summary>Honey the server has made since it started.</summary>
        public static int Made => _made;

        public static void Initialize()
        {
            Hives.Clear();
            List<string> names = new List<string>();
            if (ZNetScene.instance != null)
            {
                foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
                {
                    Beehive hive = prefab != null ? prefab.GetComponent<Beehive>() : null;
                    if (hive == null || hive.m_honeyItem == null || hive.m_honeyItem.gameObject.name != HiveRules.HoneyPrefab)
                    {
                        continue;
                    }
                    names.Add(prefab.name);
                    Hives[prefab.name.GetStableHashCode()] = new Hive
                    {
                        Name = prefab.name,
                        Biomes = (int)hive.m_biome,
                        SecondsPerHoney = hive.m_secPerUnit,
                        MaxHoney = hive.m_maxHoney,
                    };
                }
            }
            _sweep = new BudgetedSweep(names);
            ReadRates();
            foreach (Hive hive in Hives.Values)
            {
                Rates(hive, out float seconds, out int max);
                WonderlandDebug.LogAlways($"[{Tag}] {hive.Name}: the game allows {(Heightmap.Biome)hive.Biomes}; {seconds:0} s per honey, {max} at most; unlocked here: {Describe(UnlockedBiomes)}.");
            }
        }

        private static string Describe(int mask) => mask == 0 ? "nothing (off)" : mask == HiveRules.AllBiomes ? "every biome" : ((Heightmap.Biome)mask).ToString();

        public static void OnUpdate(float dt)
        {
            if (_sweep == null || UnlockedBiomes == 0)
            {
                return;
            }
            _timer += dt;
            if (_timer >= Interval)
            {
                _timer = 0f;
                ReadRates();
                _sweep.Grant(ChunksPerInterval);
            }
            _sweep.Run(WonderlandConfig.SweepBudgetMs?.Value ?? 2f, Visit);
        }

        /// <summary>AzuMiscPatches sets a hive's rate and cap in Beehive.Awake, on live hives only, which a dedicated server never
        /// has. Its settings are read here so both halves make honey at the same speed.</summary>
        private static void ReadRates()
        {
            _azuSeconds = 0f;
            _azuMax = 0;
            if (!Chainloader.PluginInfos.TryGetValue("Azumatt.AzuMiscPatches", out BepInEx.PluginInfo azu) || azu.Instance == null)
            {
                return;
            }
            foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> entry in azu.Instance.Config)
            {
                if (entry.Key.Key == "Honey Speed" && entry.Value.BoxedValue is int speed)
                {
                    _azuSeconds = speed;
                }
                else if (entry.Key.Key == "Honey Count Per Hive" && entry.Value.BoxedValue is int count)
                {
                    _azuMax = count;
                }
            }
        }

        private static void Rates(Hive hive, out float seconds, out int max)
        {
            seconds = _azuSeconds > 0f ? _azuSeconds : hive.SecondsPerHoney;
            max = _azuMax > 0 ? _azuMax : hive.MaxHoney;
        }

        private static void Process(ZDO zdo)
        {
            if (!zdo.IsValid() || ZNet.instance == null || !Hives.TryGetValue(zdo.GetPrefab(), out Hive hive))
            {
                return;
            }
            DateTime now = ZNet.instance.GetTime();
            long stamp = zdo.GetLong(ZDOVars.s_lastTime, 0L);
            if (stamp <= 0L)
            {
                return; // the game that placed it has not started its clock yet
            }
            Rates(hive, out float seconds, out int max);
            double idle = (now.Ticks - stamp) / (double)TimeSpan.TicksPerSecond;
            HiveRules.Credit credit = HiveRules.Tick(idle, zdo.GetFloat(ZDOVars.s_product), zdo.GetInt(ZDOVars.s_level), max, seconds, MinIdleSeconds);
            if (!credit.Write)
            {
                return;
            }

            Vector3 position = zdo.GetPosition();
            int biome = SpawnGovernor.GroundBiomeAt(position);
            if (HiveRules.Allows(hive.Biomes, biome) || !HiveRules.Allows(UnlockedBiomes, biome))
            {
                return; // the game runs this one itself, or the admin did not unlock this biome (or the ground is not known yet)
            }

            long owner = zdo.GetOwner();
            ZNetPeer ownerPeer = owner != 0L ? ZNet.instance.GetPeer(owner) : null;
            bool ownerHere = ownerPeer != null && ProductionSupplyEngine.PeerSimulates(ownerPeer, position);
            if (ownerHere && CompanionLink.PeerHas(owner, Feature.BeesAnywhere))
            {
                return; // Alice runs it
            }
            if (idle - seconds < ReachGraceSeconds && PlayerInReach(position))
            {
                return;
            }

            int before = zdo.GetInt(ZDOVars.s_level);
            zdo.Set(ZDOVars.s_lastTime, now.Ticks - (long)(credit.ClockBack * TimeSpan.TicksPerSecond));
            zdo.Set(ZDOVars.s_product, 0f);
            zdo.Set(ZDOVars.s_level, credit.Level);
            if (ownerPeer != null && !ownerHere)
            {
                ZDOMan.instance.ForceSendZDO(owner, zdo.m_uid); // an owner far away must not come back with the old numbers
            }
            if (credit.Level > before)
            {
                _made += credit.Level - before;
                WonderlandDebug.LogInfo($"[{Tag}] {hive.Name} at ({position.x:0}, {position.z:0}) in {(Heightmap.Biome)biome}: honey {before} -> {credit.Level} of {max}.");
            }
        }

        private static bool PlayerInReach(Vector3 position)
        {
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                ZDO character = peer.m_characterID.IsNone() ? null : ZDOMan.instance.GetZDO(peer.m_characterID);
                if (character != null && (character.GetPosition() - position).sqrMagnitude < ReachMetres * ReachMetres)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
