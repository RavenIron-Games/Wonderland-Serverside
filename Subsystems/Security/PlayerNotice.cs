using System;
using UnityEngine;
using Wonderland.Core;

namespace Wonderland.Subsystems.Security
{
    /// <summary>
    /// Tells a player in the world why a guard is acting, in a way a VANILLA client shows (Scoop of Vanilla's players run no
    /// mods, so the game's kick screen can never carry a reason - MOD-LIST-ENFORCEMENT-FACTS section 4 needs a client patch).
    ///
    /// Two channels. A centre banner: the "Message" RPC on the player's own character (Player.RPC_Message), localized on
    /// their client (MessageHud.ShowMessage, 1.0.31 MessageHud.cs:163), so an item's $token reads in their language. A chat
    /// line, so the reason is still there after the banner fades: vanilla's "ChatMessage" routed RPC as a whisper, sent under
    /// the player's OWN platform id from the server's player list. The receiving client prints a line only for a sender it
    /// can find in its player list and skips the permission check when the sender is itself (Chat.OnNewChatMessage,
    /// Terminal.AddString); the "Server" user with PlatformUserID("0") that KickClient sent before 1.12.5 is invalid and
    /// never showed. Same method as GetOffMyLawn 0.3.4's trespass whisper. Chat does not localize ($tokens would print raw), so
    /// callers pass a plain chat text; vanilla lower-cases whispers.
    /// </summary>
    public static class PlayerNotice
    {
        /// <summary><paramref name="banner"/> may carry $tokens (localized on the client); <paramref name="chatText"/> must be
        /// plain text, null for no chat line.</summary>
        public static void Send(ZNetPeer peer, string banner, string? chatText)
        {
            if (peer == null || peer.m_uid == 0 || ZRoutedRpc.instance == null || string.IsNullOrEmpty(banner))
            {
                return;
            }
            try
            {
                if (peer.m_characterID != ZDOID.None)
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, peer.m_characterID, "Message", (int)MessageHud.MessageType.Center, banner, 0);
                }
                if (!string.IsNullOrEmpty(chatText) && TryOwnUser(peer, out UserInfo self))
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, "ChatMessage", peer.GetRefPos() + Vector3.up * 2f,
                        (int)Talker.Type.Whisper, self, "[server] " + chatText);
                }
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[PlayerNotice] notice to {peer.m_playerName} failed: {ex.Message}");
            }
        }

        private static bool TryOwnUser(ZNetPeer peer, out UserInfo self)
        {
            self = default!;
            if (ZNet.instance == null)
            {
                return false;
            }
            foreach (ZNet.PlayerInfo info in ZNet.instance.GetPlayerList())
            {
                if (info.m_characterID == peer.m_characterID && info.m_userInfo.m_id.IsValid)
                {
                    self = new UserInfo { Name = info.m_name, UserId = info.m_userInfo.m_id };
                    return true;
                }
            }
            return false;
        }
    }
}
