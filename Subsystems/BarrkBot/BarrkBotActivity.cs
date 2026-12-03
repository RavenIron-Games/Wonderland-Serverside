using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.Companion;

namespace Wonderland.Subsystems.BarrkBot
{
    /// <summary>
    /// What the server can MEASURE about how each connected player plays, for every player, console included, with nothing
    /// installed on their side: ground covered, time at the wheel of a ship, biomes visited and time spent in each, boss
    /// defeats they were standing at, materials the server took from chests for them, and which client they connect with.
    /// Written to barrkbot_wonderland_activity.json (BarrkBotActivityExport, off by default) beside - never inside - the main
    /// export, which is already at the size the local BarrkBOT provider can read (BARRKBOT_CONTRACT.md).
    ///
    /// Everything here comes from the character ZDO's position (refreshed by the owning client's sync every physics tick), the
    /// ship ZDOs' steering field, the world generator, the defeated_* global keys and the server's own escrow - never from a
    /// client's word. KILLS ARE NOT HERE and cannot be: Character.OnDeath makes the owner's own kill credit a LOCAL call
    /// (Game.RPC_RegisterKill(0L, ...), Character.cs:2946), so the server only ever sees the kills credited to players who
    /// did not own the creature - a figure that ranks by who happened to own it. Kills come from the player's own game
    /// (the opt-in reported file) or not at all.
    ///
    /// Tracking only runs while the file is switched on; switching it on later starts the counters then (tracking_since).
    /// </summary>
    public static class BarrkBotActivity
    {
        public const string FileName = "barrkbot_wonderland_activity.json";

        /// <summary>One sweep (5 s) never legitimately covers more than this per second: a fast ship under a full wind is about
        /// 15 m/s. A bigger step is a teleport, a portal or a respawn and is skipped, not added to the distance.</summary>
        private const float MaxMetresPerSecond = 30f;

        /// <summary>A boss is "fought" by whoever stood within this many metres of where it was last seen when its defeat was recorded.</summary>
        private const float BossFightRadius = 60f;
        private const float BossSeenForgetSeconds = 900f;
        private const float BossScanRadius = 120f;
        private const int BossScansPerSweep = 4;
        private static int _bossScanCursor;

        public static bool On => BarrkBotStats.Enabled && WonderlandConfig.BarrkBotActivityExport?.Value == true;

        private static readonly Dictionary<long, Vector3> LastPosition = new Dictionary<long, Vector3>();

        /// <summary>The characters the latest sweep saw (at most 5 s old; their positions are read live from their ZDOs). A boss defeat arrives
        /// from a Harmony postfix, long after the sweep that last looked at the players.</summary>
        private static IReadOnlyList<ConnectedCharacter>? _lastCharacters;

        // Defeat display name (BossDefeatWatch) -> the boss's prefab.
        private static readonly Dictionary<string, string> BossPrefabByName = new Dictionary<string, string>
        {
            { "Eikthyr", "Eikthyr" },
            { "The Elder", "gd_king" },
            { "Bonemass", "Bonemass" },
            { "Moder", "Dragon" },
            { "Yagluth", "GoblinKing" },
            { "The Queen", "SeekerQueen" },
            { "Fader", "Fader" },
        };

        private static readonly Dictionary<int, string> BossNameByHash = new Dictionary<int, string>();
        private static readonly Dictionary<string, (Vector3 At, float SeenAt)> BossLastSeen = new Dictionary<string, (Vector3, float)>();
        private static readonly List<ZDO> Scratch = new List<ZDO>();

        /// <summary>Called from BarrkBotStats.Sweep every 5 s with the seconds since the previous one.</summary>
        public static void Sweep(float elapsedSeconds, IReadOnlyList<ConnectedCharacter> characters)
        {
            if (!On || !BarrkBotStats.Loaded)
            {
                if (LastPosition.Count > 0)
                {
                    LastPosition.Clear(); // switched off: the next tracking starts from a fresh baseline, no phantom jump
                }
                return;
            }
            if (string.IsNullOrEmpty(BarrkBotStats.Current.activity_since))
            {
                BarrkBotStats.Current.activity_since = BarrkBotStats.Now();
                BarrkBotStats.MarkDirty();
            }
            _lastCharacters = characters;
            if (elapsedSeconds <= 0f)
            {
                return; // the resync sweep: it only binds, it credits no time
            }

            long elapsed = (long)Math.Round(elapsedSeconds);
            var present = new HashSet<long>();
            foreach (ConnectedCharacter c in characters)
            {
                long id = c.PlayerId;
                if (id == 0L || c.Peer == null)
                {
                    continue;
                }
                BarrkBotStats.PlayerRow row = BarrkBotStats.EnsureRow(id, c.Name);
                if (row == null)
                {
                    continue;
                }
                present.Add(id);
                Vector3 pos = c.Position;

                // Distance: horizontal ground covered since the previous sweep, a teleport-sized step skipped.
                if (LastPosition.TryGetValue(id, out Vector3 previous))
                {
                    float dx = pos.x - previous.x, dz = pos.z - previous.z;
                    float step = Mathf.Sqrt(dx * dx + dz * dz);
                    if (step <= MaxMetresPerSecond * elapsedSeconds)
                    {
                        row.distance_metres += step;
                    }
                }
                LastPosition[id] = pos;

                // Biome: seconds in the biome under the character, and with it the set of biomes ever visited.
                if (WorldGenerator.instance != null)
                {
                    string biome = WorldGenerator.instance.GetBiome(pos).ToString();
                    if (biome != "None")
                    {
                        row.biome_seconds ??= new Dictionary<string, long>();
                        row.biome_seconds[biome] = (row.biome_seconds.TryGetValue(biome, out long b) ? b : 0L) + elapsed;
                    }
                }

                // Sailing: seconds as the steering user of a hull (ShipControlls writes the stable player id to the ship ZDO's s_user).
                if (ShipAttachment.IsSteeringShip(c))
                {
                    row.sailing_seconds += elapsed;
                }

                string label = CompanionLink.ClientLabel(c.Peer.m_uid);
                if (label != null && row.client != label)
                {
                    row.client = label;
                }
                BarrkBotStats.MarkDirty();
            }

            // A player who left (or is between lives) starts from a new baseline when they are seen again.
            if (LastPosition.Count > present.Count)
            {
                var gone = new List<long>();
                foreach (long id in LastPosition.Keys)
                {
                    if (!present.Contains(id)) gone.Add(id);
                }
                foreach (long id in gone) LastPosition.Remove(id);
            }

            NoteBosses(characters);
        }

        // ---- bosses ------------------------------------------------------------------------------------

        /// <summary>Remembers where each boss was last seen alive: a boss that dies leaves nothing the defeat key could name a
        /// position from, so the sweep keeps the last position any connected player's surroundings showed.</summary>
        private static void NoteBosses(IReadOnlyList<ConnectedCharacter> characters)
        {
            if (ZNetScene.instance == null)
            {
                return;
            }
            if (BossNameByHash.Count == 0)
            {
                foreach (string prefab in BossPrefabByName.Values)
                {
                    BossNameByHash[prefab.GetStableHashCode()] = prefab;
                }
            }
            // A few players per sweep, rotating: a 120 m query per player is cheap alone and adds up to tens of thousands of lookups at once
            // for a dozen players in dense bases. Every player is still looked at every few sweeps, which is plenty for "where was the boss".
            int n = characters.Count;
            if (n == 0)
            {
                return;
            }
            int scans = Math.Min(n, BossScansPerSweep);
            float now = Time.realtimeSinceStartup;
            for (int k = 0; k < scans; k++)
            {
                ConnectedCharacter c = characters[(_bossScanCursor + k) % n];
                if (c.Zdo == null || !c.Zdo.IsValid())
                {
                    continue;
                }
                ZdoSpatialQuery.FindNear(c.Position, BossScanRadius, Scratch);
                foreach (ZDO zdo in Scratch)
                {
                    if (BossNameByHash.TryGetValue(zdo.GetPrefab(), out string prefab))
                    {
                        BossLastSeen[prefab] = (zdo.GetPosition(), now);
                    }
                }
            }
            _bossScanCursor = (_bossScanCursor + scans) % n;
        }

        /// <summary>BarrkBotStats.OnBossDefeated: the players standing within BossFightRadius of the boss's last known position
        /// each get a boss fight. A FIGHT, not a kill: the server cannot tell who landed the last hit.</summary>
        public static void OnBossDefeated(string bossDisplayName)
        {
            if (!On || !BarrkBotStats.Loaded || !BossPrefabByName.TryGetValue(bossDisplayName, out string prefab))
            {
                return;
            }
            if (!BossLastSeen.TryGetValue(prefab, out (Vector3 At, float SeenAt) seen) || Time.realtimeSinceStartup - seen.SeenAt > BossSeenForgetSeconds)
            {
                return;
            }
            int credited = 0;
            foreach (ConnectedCharacter c in _lastCharacters ?? ConnectedCharacters.All())
            {
                if (c.Zdo == null || !c.Zdo.IsValid() || c.PlayerId == 0L || (c.Position - seen.At).sqrMagnitude > BossFightRadius * BossFightRadius)
                {
                    continue;
                }
                BarrkBotStats.PlayerRow row = BarrkBotStats.EnsureRow(c.PlayerId, c.Name);
                if (row != null)
                {
                    row.boss_fights++;
                    credited++;
                }
            }
            BossLastSeen.Remove(prefab);
            if (credited > 0)
            {
                BarrkBotStats.MarkDirty();
                WonderlandDebug.LogInfo($"[BarrkBot] {bossDisplayName} defeated: {credited} player(s) within {BossFightRadius:0} m of it credited with a boss fight.");
            }
        }

        // ---- chest materials ---------------------------------------------------------------------------

        /// <summary>CraftEscrow.Commit: the escrowed share was spent. The server's own action, so it is a server-measured figure -
        /// but only for players who could do it (Alice), which is why the row stays null for everyone else.</summary>
        public static void OnMaterialsUsed(long playerId, string playerName, int items)
        {
            if (items <= 0 || playerId == 0L || !BarrkBotStats.Loaded || !BarrkBotStats.Enabled)
            {
                return;
            }
            BarrkBotStats.Current.chest_materials_used_count += items; // global, even while the per-player file is off
            if (On)
            {
                BarrkBotStats.PlayerRow row = BarrkBotStats.EnsureRow(playerId, playerName);
                if (row != null)
                {
                    row.chest_materials_used = (row.chest_materials_used ?? 0L) + items;
                }
            }
            BarrkBotStats.MarkDirty();
        }

        // ---- Alice-vacuum counter ----------------------------------------------------------------------

        public static void OnOwnerRelease()
        {
            if (!BarrkBotStats.Loaded || !BarrkBotStats.Enabled)
            {
                return;
            }
            BarrkBotStats.Current.owner_releases_count++;
            BarrkBotStats.MarkDirty();
        }
    }

    /// <summary>
    /// Writes BepInEx/config/Wonderland/barrkbot_wonderland_activity.json. Flat scalar rows with `name`, units in the names,
    /// `*_alltime` for cumulative figures, `null` for not measured, single-string `_notes`; no `online`, no roster and no copy of
    /// anything the main file carries (one fact, one file); no live position (that would invite griefing in a Discord channel).
    /// </summary>
    public static class BarrkBotActivityExport
    {
        public static string FilePath() => Path.Combine(BepInEx.Paths.ConfigPath, "Wonderland", BarrkBotActivity.FileName);

        public static void Write()
        {
            string path = FilePath();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                BarrkBotStats.WriteAtomic(path, JsonConvert.SerializeObject(Build(), Formatting.Indented));
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[BarrkBot] activity export write failed: {ex.Message}");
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

        public static Dictionary<string, object> Build()
        {
            BarrkBotStats.Registry reg = BarrkBotStats.Current;
            string now = BarrkBotStats.Now();
            var players = new Dictionary<string, object>();
            foreach (KeyValuePair<string, BarrkBotStats.PlayerRow> kv in reg.players.OrderBy(p => p.Value.name, StringComparer.OrdinalIgnoreCase))
            {
                BarrkBotStats.PlayerRow r = kv.Value;
                if (string.IsNullOrEmpty(r.name))
                {
                    continue;
                }
                // A row exists only for a player the tracking has seen since it was switched on.
                if (r.distance_metres <= 0d && r.sailing_seconds <= 0L && (r.biome_seconds == null || r.biome_seconds.Count == 0) && r.boss_fights == 0 && r.chest_materials_used == null)
                {
                    continue;
                }
                string mostTime = "";
                long most = 0L;
                int visited = 0;
                if (r.biome_seconds != null)
                {
                    foreach (KeyValuePair<string, long> b in r.biome_seconds)
                    {
                        visited++;
                        if (b.Value > most) { most = b.Value; mostTime = b.Key; }
                    }
                }
                players[kv.Key] = new Dictionary<string, object>
                {
                    ["name"] = r.name,
                    ["distance_travelled_metres_alltime"] = (long)Math.Round(r.distance_metres),
                    ["sailing_seconds_alltime"] = r.sailing_seconds,
                    ["biomes_visited"] = visited,
                    ["most_time_biome"] = mostTime.Length == 0 ? null! : mostTime,
                    ["boss_fights_alltime"] = r.boss_fights,
                    ["chest_materials_used_alltime"] = r.chest_materials_used.HasValue ? (object)r.chest_materials_used.Value : null!,
                    ["client"] = string.IsNullOrEmpty(r.client) ? null! : r.client,
                };
            }

            return new Dictionary<string, object>
            {
                ["schema_version"] = 1,
                ["generated_at"] = now,
                ["source"] = $"{WonderlandPlugin.ModName} {WonderlandPlugin.ModVersion}",
                ["intervals"] = new Dictionary<string, object> { ["write_seconds"] = (int)BarrkBotSubsystem.EffectiveWriteSeconds() },
                ["tracking_since"] = string.IsNullOrEmpty(reg.activity_since) ? now : reg.activity_since,
                ["export_notes"] =
                    "Measured by the server itself for every player, console included, from where the character stands and what the " +
                    "server does - never reported by a client. Figures are cumulative since tracking_since (when this file was switched " +
                    "on) and do not reset when the server restarts. An empty players map means nothing recorded yet, not nobody.",
                ["players"] = players,
                ["players_notes"] =
                    "distance_travelled_metres_alltime is horizontal ground covered on foot, by ship or by any other means, sampled " +
                    "every few seconds; portals, respawns and teleports are not counted, and it shares no base with any other mod's " +
                    "distance counter - never sum, rank or compare them together. sailing_seconds_alltime is time spent steering a ship. " +
                    "biomes_visited is how many different biomes the character has been seen in; most_time_biome is the one with the most " +
                    "connected seconds (a name, not ranked). boss_fights_alltime counts boss defeats the player was standing near " +
                    "(within 60 m) - a fight, not a kill: the server cannot tell who landed the last hit. chest_materials_used_alltime is " +
                    "how many items the server took from chests for that player's crafts, upgrades and placements, null for a player who " +
                    "has never been able to (not zero). client is what their last connection used, 'vanilla' or 'Alice <version>'. " +
                    "Kills are not here: the server cannot measure them (the owner of a creature credits its own kill locally).",
            };
        }
    }
}
