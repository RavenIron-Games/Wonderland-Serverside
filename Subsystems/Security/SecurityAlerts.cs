using System;
using System.Collections.Generic;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Subsystems.DiscordNotify;

namespace Wonderland.Subsystems.Security
{
    /// <summary>
    /// 1.12.6: every security-log entry (AuditLog.Flag) also goes to a PRIVATE admins-only Discord webhook,
    /// SecurityWebhookUrl - kept apart from DiscordWebhookUrl, which on a public server is the players' world feed.
    /// Two limits keep a busy moment (a first container sweep, a modded client tripping the terrain guard again and again)
    /// from flooding the channel: per player (or place) and category, SecurityWebhookCooldownSeconds between posts, the ones
    /// held back counted into the next; and the whole feed at most 10 posts a minute, the overflow summed into the next post.
    /// Nothing in an alert can ping except SecurityWebhookMention (DiscordWebhook.BuildAllowedMentions). The URL is never logged.
    /// </summary>
    public static class SecurityAlerts
    {
        private const int PostsPerMinute = 10;
        private static readonly Dictionary<string, (float last, int held)> _perKey = new Dictionary<string, (float, int)>();
        private static float _windowStart = -999f;
        private static int _sentInWindow;
        private static int _heldGlobal;

        public static bool IsConfigured => !string.IsNullOrWhiteSpace(WonderlandConfig.SecurityWebhookUrl?.Value);

        public static void OnWorldReady()
        {
            _perKey.Clear();
            _sentInWindow = 0;
            _heldGlobal = 0;
            WonderlandDebug.LogInfo(IsConfigured
                ? $"[SecurityAlerts] admin webhook set - security-log entries are posted there (cooldown {WonderlandConfig.SecurityWebhookCooldownSeconds?.Value ?? 60f:0} s per player and category, at most {PostsPerMinute} a minute)."
                : "[SecurityAlerts] no admin webhook (SecurityWebhookUrl empty) - security-log entries go to the log file only.");
        }

        public static void Post(string category, string identity, string detail, long playerId, Vector3? location)
        {
            if (!IsConfigured)
            {
                return;
            }
            try
            {
                float now = Time.realtimeSinceStartup;
                float cooldown = WonderlandConfig.SecurityWebhookCooldownSeconds?.Value ?? 60f;
                string key = category + "|" + (playerId != 0L ? playerId.ToString() : identity);
                int heldHere = 0;
                if (_perKey.TryGetValue(key, out var entry))
                {
                    if (now - entry.last < cooldown)
                    {
                        _perKey[key] = (entry.last, entry.held + 1);
                        return;
                    }
                    heldHere = entry.held;
                }
                if (now - _windowStart >= 60f)
                {
                    _windowStart = now;
                    _sentInWindow = 0;
                }
                if (_sentInWindow >= PostsPerMinute)
                {
                    _heldGlobal++;
                    _perKey[key] = (entry.last, entry.held + 1); // keep its count for the next post about it
                    return;
                }
                _sentInWindow++;
                _perKey[key] = (now, 0);

                string where = location.HasValue ? $" at ({location.Value.x:F0}, {location.Value.z:F0})" : "";
                string line = $":shield: **{category}** - {Clean(identity)}{where}: {Clean(detail)}";
                if (heldHere > 0)
                {
                    line += $" *(+{heldHere} more about them in this category since the last alert)*";
                }
                if (_heldGlobal > 0)
                {
                    line += $" *(+{_heldGlobal} other alert(s) held back by the 10-a-minute limit; see the security log)*";
                    _heldGlobal = 0;
                }
                string mention = WonderlandConfig.SecurityWebhookMention?.Value ?? "";
                if (!string.IsNullOrWhiteSpace(mention))
                {
                    line = mention.Trim() + " " + line;
                }
                DiscordWebhook.SendTo(WonderlandConfig.SecurityWebhookUrl!.Value, line, mention);
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[SecurityAlerts] alert not sent: {ex.Message}");
            }
        }

        /// <summary>Player-supplied text (names) must not break the line's markdown.</summary>
        private static string Clean(string s) => (s ?? "").Replace("`", "'").Replace("\r", " ").Replace("\n", " ");
    }
}
