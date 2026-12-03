using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.Companion;
using Wonderland.Subsystems.ItemFlow;
using Wonderland.Subsystems.Storage;

namespace Wonderland.Subsystems.BarrkBot
{
    /// <summary>
    /// The world's state as the server can read it, for barrkbot_wonderland_base.json (BarrkBotBaseExport, off by default): what
    /// the player-built chests hold, how the automatic station feeding is doing, the last 24 hours of the automation and Alice's
    /// counters. Everything is read from ZDOs and the mod's own ledgers - nothing a client says.
    ///
    /// The stock is a SNAPSHOT: one resumable pass over every sector (<see cref="ZdoSpatialQuery.PrefabSetSweeper"/>) finds the
    /// player-built containers, which are then visited in slices of at most SweepBudgetMs per frame; a chest whose contents the
    /// vacuum's per-revision names cache already knows at its current DataRevision is counted WITHOUT being loaded, any other is
    /// loaded once per pass. Reading never writes, so a chest a player has open is counted too. A pass starts every ten minutes;
    /// stock_measured_at is when the last pass FINISHED and the notes call the figures a snapshot from then, never live.
    /// </summary>
    public static class BarrkBotBase
    {
        public const string FileName = "barrkbot_wonderland_base.json";

        private const float PassIntervalSeconds = 600f;
        private const int SectorsPerStep = 120;
        private const float CensusAgeSeconds = 600f;

        public static bool On => BarrkBotStats.Enabled && WonderlandConfig.BarrkBotBaseExport?.Value == true;

        // ---- stock pass state ----
        private static ZdoSpatialQuery.PrefabSetSweeper? _sweeper;
        private static readonly List<ZDO> Chunk = new List<ZDO>();
        private static readonly Queue<ZDOID> Queue = new Queue<ZDOID>();
        private static readonly Stopwatch Clock = new Stopwatch();
        private static readonly Dictionary<string, long> PassTotals = new Dictionary<string, long>();
        private static readonly Dictionary<int, bool> PlayerBuiltByPrefab = new Dictionary<int, bool>();
        private static bool _sweeping;
        private static bool _wrapped;
        private static float _nextPassAt;
        private static long _passItems;
        private static int _passContainers;

        // ---- the published snapshot ----
        private static Dictionary<string, long> _stock = new Dictionary<string, long>();
        private static long _stockItems;
        private static int _stockContainers;
        private static string _stockMeasuredAt = "";

        public static int ContainersCounted => _stockContainers;

        /// <summary>Called every frame by the BarrkBot subsystem while the export is on.</summary>
        public static void OnUpdate()
        {
            if (!On)
            {
                Reset();
                return;
            }
            if (ZDOMan.instance == null || ZNetScene.instance == null || ZoneSystem.instance == null || !BarrkBotStats.Loaded)
            {
                return;
            }
            if ((WonderlandConfig.BarrkBotStockTopItems?.Value ?? 40) <= 0)
            {
                return; // stock block switched off by the admin: no pass at all
            }
            float now = Time.realtimeSinceStartup;
            if (!_sweeping)
            {
                if (now < _nextPassAt)
                {
                    return;
                }
                BeginPass(now);
                if (!_sweeping)
                {
                    return;
                }
            }

            long budgetTicks = (long)(Math.Max(0.5f, WonderlandConfig.SweepBudgetMs?.Value ?? 2f) * Stopwatch.Frequency / 1000f);
            Clock.Restart();
            while (true)
            {
                if (Queue.Count == 0)
                {
                    if (_wrapped)
                    {
                        FinishPass(now);
                        return;
                    }
                    Chunk.Clear();
                    _wrapped = _sweeper!.Advance(SectorsPerStep, Chunk);
                    for (int i = 0; i < Chunk.Count; i++)
                    {
                        Queue.Enqueue(Chunk[i].m_uid);
                    }
                    Chunk.Clear();
                }
                else
                {
                    ZDO? zdo = ZDOMan.instance.GetZDO(Queue.Dequeue());
                    if (zdo != null && zdo.IsValid())
                    {
                        Visit(zdo);
                    }
                }
                if (Clock.ElapsedTicks >= budgetTicks)
                {
                    return;
                }
            }
        }

        /// <summary>Forgets the pass in progress and the published snapshot (the export was switched off): a snapshot kept across an off/on
        /// would be served as current for up to a pass interval.</summary>
        public static void Reset()
        {
            if (_sweeping || _stock.Count > 0 || _stockMeasuredAt.Length > 0)
            {
                _sweeping = false;
                _wrapped = false;
                Queue.Clear();
                PassTotals.Clear();
                _stock = new Dictionary<string, long>();
                _stockItems = 0;
                _stockContainers = 0;
                _stockMeasuredAt = "";
                _sweeper = null;
            }
            _nextPassAt = 0f;
        }

        private static void BeginPass(float now)
        {
            var hashes = new List<int>();
            foreach (string name in ContainerRegistry.PrefabNames)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(name);
                if (prefab != null && ContainerRows.IsPlayerBuilt(prefab))
                {
                    hashes.Add(name.GetStableHashCode());
                }
            }
            PlayerBuiltByPrefab.Clear();
            foreach (int h in hashes) PlayerBuiltByPrefab[h] = true;
            _sweeper = new ZdoSpatialQuery.PrefabSetSweeper(hashes);
            Queue.Clear();
            PassTotals.Clear();
            _passItems = 0;
            _passContainers = 0;
            _wrapped = false;
            _sweeping = hashes.Count > 0;
            _nextPassAt = now + PassIntervalSeconds;
        }

        private static void Visit(ZDO zdo)
        {
            if (!PlayerBuiltByPrefab.ContainsKey(zdo.GetPrefab()))
            {
                return;
            }
            IReadOnlyDictionary<string, int>? cached = VacuumEngine.TryGetCachedItemCounts(zdo);
            if (cached != null)
            {
                foreach (KeyValuePair<string, int> kv in cached)
                {
                    Add(kv.Key, kv.Value);
                }
                _passContainers++;
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            Container template = prefab != null ? ContainerRegistry.ResolveTemplate(prefab) : null;
            if (template == null)
            {
                return;
            }
            (int width, int height) = ContainerRows.GetGridSize(prefab, template);
            Inventory? inventory = ZdoInventoryIO.Load(zdo, width, height);
            if (inventory == null)
            {
                return;
            }
            foreach (ItemDrop.ItemData item in inventory.GetAllItems())
            {
                string? name = item?.m_shared?.m_name;
                if (!string.IsNullOrEmpty(name))
                {
                    Add(name!, item!.m_stack);
                }
            }
            _passContainers++;
        }

        private static void Add(string sharedName, int count)
        {
            if (count <= 0)
            {
                return;
            }
            string key = VacuumEngine.PrefabNameForSharedName(sharedName) ?? FallbackName(sharedName);
            PassTotals[key] = (PassTotals.TryGetValue(key, out long have) ? have : 0L) + count;
            _passItems += count;
        }

        /// <summary>"$item_ironscrap" -> "ironscrap" for a shared name no loose-item prefab claims (an item that cannot lie on the ground).</summary>
        private static string FallbackName(string sharedName)
        {
            string s = sharedName.StartsWith("$item_", StringComparison.OrdinalIgnoreCase) ? sharedName.Substring(6) : sharedName.TrimStart('$');
            return s.Length == 0 ? "unknown" : s;
        }

        private static void FinishPass(float now)
        {
            _stock = new Dictionary<string, long>(PassTotals);
            _stockItems = _passItems;
            _stockContainers = _passContainers;
            _stockMeasuredAt = BarrkBotStats.Now();
            _sweeping = false;
            _wrapped = false;
            PassTotals.Clear();
            WonderlandDebug.LogInfo($"[BarrkBot] chest stock pass finished: {_stockContainers} player-built container(s), {_stockItems} item(s) of {_stock.Count} type(s).");
        }

        // ---- the document ------------------------------------------------------------------------------

        public static Dictionary<string, object> Build()
        {
            BarrkBotStats.Registry reg = BarrkBotStats.Current;
            string now = BarrkBotStats.Now();
            int topItems = Math.Max(0, WonderlandConfig.BarrkBotStockTopItems?.Value ?? 40);

            var doc = new Dictionary<string, object>
            {
                ["schema_version"] = 1,
                ["generated_at"] = now,
                ["source"] = $"{WonderlandPlugin.ModName} {WonderlandPlugin.ModVersion}",
                ["intervals"] = new Dictionary<string, object> { ["write_seconds"] = (int)BarrkBotSubsystem.EffectiveWriteSeconds() },
                ["tracking_since"] = reg.tracking_since,
                ["export_notes"] =
                    "Measured by the server itself from the world's containers and stations and from the mod's own ledgers - never reported " +
                    "by a client. stock is a snapshot from the last completed pass (stock_measured_at), not live; the *_last_24h figures are " +
                    "rolling windows of the last 24 hours (including the hour still running) and are the same automation counted in " +
                    "barrkbot_wonderland.json's lifetime block over a different period; the companion block counts Alice's extras. " +
                    "The server's online state and roster live in barrkbot_wonderland.json only.",
            };

            if (topItems > 0)
            {
                var top = new SortedDictionary<string, long>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, long> kv in _stock.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(topItems))
                {
                    top[kv.Key] = kv.Value;
                }
                doc["stock"] = new Dictionary<string, object>
                {
                    ["stock_by_item"] = top,
                    ["stock_item_types"] = _stock.Count,
                    ["stock_items_total"] = _stockItems,
                    ["stock_containers_counted"] = _stockContainers,
                    ["stock_measured_at"] = _stockMeasuredAt.Length == 0 ? null! : _stockMeasuredAt,
                };
                doc["stock_notes"] =
                    "stock_by_item is what the world's player-built chests and ship holds contain, by prefab name (Wood, IronScrap), the most " +
                    "plentiful first; tombstones and world loot are not counted. It is a snapshot from stock_measured_at (null until the first " +
                    "pass has finished after a start), never live, and it counts items sitting in chests - not what players carry. " +
                    "stock_items_total and stock_item_types cover every type, not only the listed ones.";
            }

            ProductionSupplyEngine.Census(CensusAgeSeconds, out int visited, out int fed, out int waitingFuel, out int waitingInput);
            doc["production"] = new Dictionary<string, object>
            {
                ["stations_visited_recently"] = visited,
                ["stations_fed_recently"] = fed,
                ["stations_waiting_fuel"] = waitingFuel,
                ["stations_waiting_input"] = waitingInput,
                ["production_items_fed_last_24h"] = BarrkBotStats.Last24h("ProductionSupply"),
            };
            doc["production_notes"] =
                "The automatic feeding of kilns, smelters and fires, as the server last saw each station within the past ten minutes: " +
                "stations_visited_recently is how many it looked at, stations_fed_recently how many it gave something to on their latest visit, " +
                "stations_waiting_fuel and stations_waiting_input how many it could not feed for want of a chest with fuel or the right material in " +
                "reach. Counts since the server last started; stations switched off are in barrkbot_wonderland.json. These are Wonderland's " +
                "automation, never a player's own actions.";

            doc["automation_last_24h"] = new Dictionary<string, object>
            {
                ["vacuum_items_moved_last_24h"] = BarrkBotStats.Last24h(VacuumEngine.VacuumTag),
                ["auto_harvest_items_last_24h"] = BarrkBotStats.Last24h(VacuumEngine.HarvestTag),
            };
            doc["automation_notes"] =
                "Items the vacuum put into chests and the auto-harvest picked in the last 24 hours (the hour still running included, so 23 to 24 hours " +
                "of history). Automation, not player actions: never sum, rank or compare them across mods or against a player.";

            bool linkOn = CompanionLink.IsActive;
            doc["companion"] = new Dictionary<string, object>
            {
                ["companion_players_online"] = linkOn ? (object)CompanionLink.PairedCount : null!,
                ["chests_with_vacuum_settings"] = ContainerPrefs.Count,
                ["catch_all_chests"] = ContainerPrefs.SinkCount,
                ["stations_customised"] = SupplySwitch.PartialCount,
                ["vacuum_owner_releases_alltime"] = reg.owner_releases_count,
                ["chest_materials_used_total_alltime"] = reg.chest_materials_used_count,
            };
            doc["companion_notes"] =
                "Alice is the optional PC client mod. companion_players_online is how many connected players are using it right now (null while the link " +
                "is switched off). chests_with_vacuum_settings and catch_all_chests are chests a player has set up (a catch-all takes whatever no other " +
                "chest wants), stations_customised is stations whose fuel or ore feeding a player switched separately. vacuum_owner_releases_alltime counts " +
                "ground stacks a player's own game handed over to the server for a chest, chest_materials_used_total_alltime the items the server took " +
                "from chests for players' crafts, upgrades and placements. Counted since tracking_since.";
            return doc;
        }
    }

    /// <summary>Writes BepInEx/config/Wonderland/barrkbot_wonderland_base.json (same rules as the other exports: temp-then-rename, removed when switched off).</summary>
    public static class BarrkBotBaseExport
    {
        public static string FilePath() => Path.Combine(BepInEx.Paths.ConfigPath, "Wonderland", BarrkBotBase.FileName);

        public static void Write()
        {
            string path = FilePath();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                BarrkBotStats.WriteAtomic(path, JsonConvert.SerializeObject(BarrkBotBase.Build(), Formatting.Indented));
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[BarrkBot] base export write failed: {ex.Message}");
            }
        }

        public static void Remove()
        {
            string path = FilePath();
            try
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[BarrkBot] could not remove {path}: {ex.Message}");
            }
        }
    }
}
