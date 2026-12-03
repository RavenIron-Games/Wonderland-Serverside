using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Wonderland.Core;
using Wonderland.Core.Data;

namespace Wonderland.Subsystems.BarrkBot
{
    /// <summary>
    /// Player-reported statistics (Alice, R2): the only numbers in the BarrkBOT exports that are a CLIENT's word. They are
    /// kept apart on purpose - a block of their own in the registry (<see cref="BarrkBotStats.ReportedBlock"/>), a file of
    /// their own (barrkbot_wonderland_reported.json), `_reported` in every figure's name - so the server-measured file keeps
    /// its promise that nothing in it is ever reported by a client (BARRKBOT_CONTRACT.md).
    ///
    /// What is trusted, and how little: a paired Alice client that its player told to share sends DELTAS since a baseline it
    /// took when it connected here (the game's per-character counters span every world), at most once per
    /// BarrkBotReportMinSeconds. The server adds them to the player's block. A report whose deltas exceed what that much
    /// play could plausibly produce is dropped WHOLE (audited, never exported, nobody kicked) - the caps keep a leaderboard
    /// sane, they are not a security boundary: a bag is client-authoritative in Valheim, so a cheater can already fake
    /// far more than a counter. Rows exist only for players who shared; ClearReportedStats removes the block.
    /// </summary>
    public static class BarrkBotReported
    {
        public const string FileName = "barrkbot_wonderland_reported.json";

        /// <summary>Per-minute ceilings per counter (see class summary). A window shorter than a minute counts as a minute.</summary>
        public const int CraftsPerMinute = 60;
        public const int BuildsPerMinute = 300;
        public const int TreesPerMinute = 40;
        public const int BossLastHitsPerMinute = 30;
        public const int KillsPerMinute = 200;
        public const int BossKillsPerMinute = 10;

        /// <summary>Hard ceiling of one delta, whatever the window. The wire carries a u32; nothing real comes near this.</summary>
        public const uint MaxDelta = 1_000_000;

        public const int MaxSkillBytes = 32;
        public const int MaxSkillLevel = 100;
        public const int MaxSkillSum = 5000;

        /// <summary>The server accepts reports and offers Feature.ReportedStats: the switch is on and the registry it writes to is live.</summary>
        public static bool Offered => BarrkBotStats.Enabled && WonderlandConfig.BarrkBotReportedExport?.Value == true;

        /// <summary>The Welcome param ReportMinSeconds: the least seconds between two reports from one client.</summary>
        public static int MinSeconds => Math.Max(30, WonderlandConfig.BarrkBotReportMinSeconds?.Value ?? 60);

        public enum Outcome
        {
            Applied,
            Dropped,
        }

        /// <summary>A skill name as Valheim spells it ("Swords", "Wood cutting"): letters, spaces, apostrophes and hyphens, at most
        /// <see cref="MaxSkillBytes"/> bytes of UTF-8. Anything else is "" - exported as null - so a modded skill with odd
        /// characters cannot put markup into a Discord line.</summary>
        public static string SanitizeSkill(string? raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0 || Encoding.UTF8.GetByteCount(s) > MaxSkillBytes)
            {
                return "";
            }
            foreach (char c in s)
            {
                if (!(char.IsLetter(c) || c == ' ' || c == '\'' || c == '-'))
                {
                    return "";
                }
            }
            return s;
        }

        /// <summary>
        /// Adds one report to the player's block. <paramref name="windowSeconds"/> is the time the deltas span (since the previous
        /// report, or since the client connected for the first one); the caps scale with it, with a one-minute floor.
        /// Returns Dropped (and says why) when a delta is over its cap, nothing at all is changed then.
        /// </summary>
        public static Outcome Apply(long playerId, string playerName, long crafts, long builds, long trees, long bossLastHits, long kills, long bossKills,
            string topSkill, int topSkillLevel, int skillLevelsSum, float windowSeconds, out string why)
        {
            why = "";
            double minutes = Math.Max(1.0, windowSeconds / 60.0);
            string? over = Over("crafts", crafts, CraftsPerMinute, minutes)
                ?? Over("pieces built", builds, BuildsPerMinute, minutes)
                ?? Over("trees", trees, TreesPerMinute, minutes)
                ?? Over("boss last hits", bossLastHits, BossLastHitsPerMinute, minutes)
                ?? Over("kills", kills, KillsPerMinute, minutes)
                ?? Over("boss kills", bossKills, BossKillsPerMinute, minutes);
            if (over != null)
            {
                why = over;
                return Outcome.Dropped;
            }
            BarrkBotStats.PlayerRow row = BarrkBotStats.EnsureRow(playerId, playerName);
            if (row == null)
            {
                why = "the registry is not loaded";
                return Outcome.Dropped;
            }

            string now = BarrkBotStats.Now();
            BarrkBotStats.ReportedBlock block = row.reported ??= new BarrkBotStats.ReportedBlock { first_reported_at = now };
            block.crafts += crafts;
            block.builds += builds;
            block.trees += trees;
            block.boss_last_hits += bossLastHits;
            block.kills += kills;
            block.boss_kills += bossKills;
            string skill = SanitizeSkill(topSkill);
            block.skill_top = skill;
            block.skill_top_level = skill.Length == 0 ? 0 : Math.Max(0, Math.Min(MaxSkillLevel, topSkillLevel));
            block.skill_levels_sum = Math.Max(0, Math.Min(MaxSkillSum, skillLevelsSum));
            block.reported_at = now;
            if (string.IsNullOrEmpty(BarrkBotStats.Current.reported_since))
            {
                BarrkBotStats.Current.reported_since = now;
            }
            BarrkBotStats.MarkDirty();
            return Outcome.Applied;
        }

        private static string? Over(string what, long delta, int perMinute, double minutes)
        {
            if (delta <= 0)
            {
                return null;
            }
            long cap = (long)Math.Ceiling(perMinute * minutes);
            return delta > cap ? $"{delta} {what} in {minutes:0.#} minute(s) is over the {cap} that could be done" : null;
        }

        /// <summary>The player withdrew consent (ClearReportedStats): their block goes, the rest of the row is untouched.</summary>
        public static bool Clear(long playerId)
        {
            if (!BarrkBotStats.Loaded || playerId == 0L)
            {
                return false;
            }
            if (!BarrkBotStats.Current.players.TryGetValue(playerId.ToString(), out BarrkBotStats.PlayerRow row) || row.reported == null)
            {
                return false;
            }
            row.reported = null;
            BarrkBotStats.MarkDirty();
            return true;
        }

        /// <summary>Players with a block (the rows of the file).</summary>
        public static int Count => BarrkBotStats.Current.players.Values.Count(r => r.reported != null);
    }

    /// <summary>
    /// Writes BepInEx/config/Wonderland/barrkbot_wonderland_reported.json, in the same shape rules as the main export
    /// (BARRKBOT_CONTRACT.md): flat scalar rows with `name`, ids as strings, units and provenance in the names
    /// (`*_reported_alltime`), `null` for not measured, every `_notes` key one string, no `online` and no roster (the main
    /// file owns those - one fact, one file). Switching the feature off deletes the file, like the main export.
    /// </summary>
    public static class BarrkBotReportedExport
    {
        public static string FilePath() => Path.Combine(BepInEx.Paths.ConfigPath, "Wonderland", BarrkBotReported.FileName);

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
                WonderlandDebug.LogWarning($"[BarrkBot] reported-stats export write failed: {ex.Message}");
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
                if (r.reported == null || string.IsNullOrEmpty(r.name))
                {
                    continue; // a row without a name would stop the whole map being read as per-player
                }
                BarrkBotStats.ReportedBlock b = r.reported;
                players[kv.Key] = new Dictionary<string, object>
                {
                    ["name"] = r.name,
                    ["crafts_reported_alltime"] = b.crafts,
                    ["pieces_built_reported_alltime"] = b.builds,
                    ["trees_chopped_reported_alltime"] = b.trees,
                    ["boss_last_hits_reported_alltime"] = b.boss_last_hits,
                    ["enemies_killed_reported_alltime"] = b.kills,
                    ["boss_kills_reported_alltime"] = b.boss_kills,
                    // A string rides along unranked. null = never reported a skill (not measured), never a made-up zero.
                    ["skill_top_reported"] = b.skill_top.Length == 0 ? null! : b.skill_top + " " + b.skill_top_level,
                    ["skill_levels_sum_reported"] = b.skill_levels_sum,
                    ["reported_at"] = b.reported_at,
                };
            }

            return new Dictionary<string, object>
            {
                ["schema_version"] = 1,
                ["generated_at"] = now,
                ["source"] = $"{WonderlandPlugin.ModName} {WonderlandPlugin.ModVersion}",
                ["intervals"] = new Dictionary<string, object> { ["write_seconds"] = (int)BarrkBotSubsystem.EffectiveWriteSeconds() },
                // No session_started_at: every figure here is a lifetime total (BarrkBOTExports.md section 3 - declare it only
                // when counters reset on restart, which would make the reader doubt the _alltime names).
                ["tracking_since"] = string.IsNullOrEmpty(reg.reported_since) ? now : reg.reported_since,
                ["export_notes"] =
                    "Reported by players' own Alice clients from the game's own character statistics, and NOT verified by the server - " +
                    "every figure carries _reported for that reason, and nothing in barrkbot_wonderland.json ever comes from a client. " +
                    "Only players who chose to share appear: a missing player is not a zero, console players cannot install Alice, and " +
                    "this file must never be ranked against another. Figures are cumulative since tracking_since and do not reset when " +
                    "the server restarts; they count what happened on THIS world from the moment the player's client connected here. " +
                    "A crash or logout can lose up to one report interval, and a report far larger than the time since the previous one " +
                    "could explain is dropped whole. An empty players map means nobody has shared yet, not nobody.",
                ["players"] = players,
                ["players_notes"] =
                    "crafts_reported_alltime counts crafting and upgrade actions, pieces_built_reported_alltime pieces placed, " +
                    "trees_chopped_reported_alltime trees felled (not axe hits), boss_last_hits_reported_alltime last hits on bosses, " +
                    "enemies_killed_reported_alltime enemies the player was credited with killing (everyone who damaged a creature is credited) and " +
                    "boss_kills_reported_alltime bosses likewise. " +
                    "skill_top_reported is the player's highest skill with its level, for example 'Swords 54', and null when none was " +
                    "reported; skill_levels_sum_reported is the sum of every skill's current level, so it can go down and is not cumulative. " +
                    "Kills can only be counted by the player's own game (the server cannot see a kill its owner credits locally), which is why they live here and nowhere else.",
            };
        }
    }
}
