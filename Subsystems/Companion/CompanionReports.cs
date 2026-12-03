using AliceLink;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.BarrkBot;
using Wonderland.Subsystems.Security;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// The server end of Alice's player-reported statistics (R2; wire: ALICE/docs/R2-REPORTED-STATS-WIRE.md). The client takes a
    /// baseline of the game's own per-character counters when it connects here and, only for a player who said yes to sharing,
    /// sends DELTAS at most once per BarrkBotReportMinSeconds. All the judgement lives in <see cref="BarrkBotReported"/>; this
    /// class decodes, gates and answers:
    ///   Disabled   the feature is not on (BarrkBotReportedExport) or the registry is off - the client stops for the session;
    ///   Busy       no stable player id yet (the character has not spawned) or the registry has not loaded - the client keeps its
    ///              baseline and the next report carries the sum;
    ///   RateLimited (by CompanionLink.MinInterval) a report sooner than 80% of the interval;
    ///   BadRequest a delta over one million, or the same stat twice - the client advances its baseline so a malformed report is
    ///              never resent forever;
    ///   Ok         a well-formed report, EVEN WHEN the plausibility caps drop it (dropped whole and audited): the client's baseline
    ///              moves on, a dropped window is lost rather than retried.
    /// A stat number this build does not know is ignored, so a newer client can report more than an older server stores.
    /// </summary>
    internal static class CompanionReports
    {
        public static Status Report(CompanionLink.LinkSession s, ConnectedCharacter who, LinkReader r)
        {
            ReportStatsReq req = ReportStatsReq.Read(r);
            if (!BarrkBotReported.Offered)
            {
                return Status.Disabled;
            }
            long playerId = who.PlayerId;
            if (playerId == 0L || !BarrkBotStats.Loaded)
            {
                return Status.Busy;
            }

            long crafts = 0, builds = 0, trees = 0, bossLastHits = 0, kills = 0, bossKills = 0;
            bool sawCrafts = false, sawBuilds = false, sawTrees = false, sawBoss = false, sawKills = false, sawBossKills = false;
            foreach (ReportedStatDelta d in req.Deltas)
            {
                if (d.Delta > BarrkBotReported.MaxDelta)
                {
                    return Status.BadRequest;
                }
                switch (d.Stat)
                {
                    case ReportedStat.Crafts:
                        if (sawCrafts) return Status.BadRequest;
                        sawCrafts = true;
                        crafts = d.Delta;
                        break;
                    case ReportedStat.Builds:
                        if (sawBuilds) return Status.BadRequest;
                        sawBuilds = true;
                        builds = d.Delta;
                        break;
                    case ReportedStat.Trees:
                        if (sawTrees) return Status.BadRequest;
                        sawTrees = true;
                        trees = d.Delta;
                        break;
                    case ReportedStat.BossLastHits:
                        if (sawBoss) return Status.BadRequest;
                        sawBoss = true;
                        bossLastHits = d.Delta;
                        break;
                    case ReportedStat.Kills:
                        if (sawKills) return Status.BadRequest;
                        sawKills = true;
                        kills = d.Delta;
                        break;
                    case ReportedStat.BossKills:
                        if (sawBossKills) return Status.BadRequest;
                        sawBossKills = true;
                        bossKills = d.Delta;
                        break;
                    default:
                        break; // a stat this build does not know: ignored
                }
            }

            float now = Time.realtimeSinceStartup;
            float since = s.LastReportAt >= 0f ? s.LastReportAt : s.WelcomedAt;
            float window = Mathf.Max(0f, now - since);
            s.LastReportAt = now;

            BarrkBotReported.Outcome outcome = BarrkBotReported.Apply(playerId, who.Name, crafts, builds, trees, bossLastHits, kills, bossKills,
                req.TopSkill, req.TopSkillLevel, req.SkillLevelsSum, window, out string why);
            if (outcome == BarrkBotReported.Outcome.Dropped)
            {
                // Dropped whole and audited (at most once a minute per player), never a kick; Ok so the client's baseline moves on.
                RoutedRpcGate.FlagThrottled("StatReport", s.Peer, $"reported figures dropped: {why}");
            }
            else
            {
                WonderlandDebug.LogInfo($"[Alice] {who.Name} reported crafts +{crafts}, builds +{builds}, trees +{trees}, boss last hits +{bossLastHits}, kills +{kills}, boss kills +{bossKills}, top skill '{req.TopSkill}' {req.TopSkillLevel}, skill sum {req.SkillLevelsSum} ({window:0} s window).");
            }
            return Status.Ok;
        }

        public static Status Clear(ConnectedCharacter who)
        {
            if (!BarrkBotReported.Offered)
            {
                return Status.Disabled;
            }
            if (who.PlayerId == 0L)
            {
                return Status.Busy;
            }
            if (BarrkBotReported.Clear(who.PlayerId))
            {
                WonderlandDebug.LogAlways($"[Alice] {who.Name} withdrew their shared statistics - their reported row is removed.");
            }
            return Status.Ok;
        }
    }
}
