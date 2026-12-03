using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Wonderland.Core;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// Raises (or lowers) the vanilla dedicated-server player cap. Verified directly against the
    /// decompile: ZNet.RPC_PeerInfo does not read the limit from any field or launch argument - it is
    /// a bare `if (GetNrOfPlayers() >= 10)` literal in the middle of the connection handshake, which
    /// also checks password/version/ban/duplicate-connection state before and after it. A prefix that
    /// sometimes skips the original method can't work here: skipping past the vanilla check to admit
    /// an 11th player would also skip the rest of that handshake (password check, duplicate-connection
    /// check) for everyone, real risk for a surgical "just raise the number" feature. A transpiler that
    /// only replaces the literal 10 leaves every surrounding check completely untouched.
    /// This is the most likely-to-drift piece in the whole mod if a future game patch reshapes
    /// RPC_PeerInfo - the "pattern not found" log line below is not decorative, it is the signal that
    /// this needs re-verification against a new build.
    /// </summary>
    [HarmonyPatch]
    public static class PlayerCapGovernor
    {
        [HarmonyPatch(typeof(ZNet), "RPC_PeerInfo")]
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getNrOfPlayers = AccessTools.Method(typeof(ZNet), "GetNrOfPlayers");
            var matcher = new CodeMatcher(instructions)
                .MatchForward(false, new CodeMatch(ci => ci.Calls(getNrOfPlayers)));

            if (!matcher.IsValid)
            {
                WonderlandDebug.LogWarning("[PlayerCapGovernor] could not find GetNrOfPlayers() call in RPC_PeerInfo - player cap left at vanilla default. Needs re-verification against this game build.");
                return matcher.InstructionEnumeration();
            }

            matcher.Advance(1);
            if (!matcher.IsValid || matcher.Opcode != OpCodes.Ldc_I4_S && matcher.Opcode != OpCodes.Ldc_I4)
            {
                WonderlandDebug.LogWarning("[PlayerCapGovernor] GetNrOfPlayers() call found, but the following instruction was not the expected constant - player cap left at vanilla default. Needs re-verification against this game build.");
                return matcher.InstructionEnumeration();
            }

            matcher.SetInstruction(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PlayerCapGovernor), nameof(GetConfiguredCap))));
            WonderlandDebug.LogInfo("[PlayerCapGovernor] patched RPC_PeerInfo's player-count check to read the configured cap.");
            return matcher.InstructionEnumeration();
        }

        /// <summary>
        /// The second vanilla 10. ZSteamMatchmaking.RegisterServer hardcodes SteamGameServer.SetMaxPlayerCount(10),
        /// which is the "x / 10" the Steam server browser, A2S queries and every status page show. The handshake
        /// cap above never touched it, so a server that admits 40 still advertised 10 (Azumatt-MaxPlayerCount used
        /// to cover this half until it was retired in favour of this mod). A postfix re-sets it to the configured
        /// cap right after vanilla's call. Steamworks is not referenced by this project, so it goes through
        /// reflection; on a crossplay server the Steam call is harmless (PlayFab keeps its own fixed 10).
        /// </summary>
        [HarmonyPatch(typeof(ZSteamMatchmaking), nameof(ZSteamMatchmaking.RegisterServer))]
        [HarmonyPostfix]
        public static void Postfix_RegisterServer()
        {
            ApplySteamMaxPlayers("server registered");
        }

        private static MethodInfo? _setMaxPlayerCount;
        private static bool _setMaxPlayerCountLooked;

        /// <summary>Tells Steam the configured cap. Also called when MaxPlayerCount changes while running.</summary>
        public static void ApplySteamMaxPlayers(string reason)
        {
            if (ZNet.instance == null || !ZNet.instance.IsDedicated())
            {
                return;
            }
            if (!_setMaxPlayerCountLooked)
            {
                _setMaxPlayerCountLooked = true;
                _setMaxPlayerCount = AccessTools.TypeByName("Steamworks.SteamGameServer")?.GetMethod("SetMaxPlayerCount", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(int) }, null);
                if (_setMaxPlayerCount == null)
                {
                    WonderlandDebug.LogWarning("[PlayerCapGovernor] Steamworks SteamGameServer.SetMaxPlayerCount not found - the server browser keeps showing vanilla's 10 (joins still use MaxPlayerCount).");
                }
            }
            if (_setMaxPlayerCount == null)
            {
                return;
            }
            int cap = GetConfiguredCap();
            try
            {
                _setMaxPlayerCount.Invoke(null, new object[] { cap });
                WonderlandDebug.LogAlways($"[PlayerCapGovernor] Steam server listing max players set to {cap} ({reason}).");
            }
            catch (System.Exception ex)
            {
                WonderlandDebug.LogWarning($"[PlayerCapGovernor] could not set the Steam listing's max players ({reason}): {ex.GetBaseException().Message}");
            }
        }

        // Called from the patched IL in place of the vanilla literal 10.
        public static int GetConfiguredCap()
        {
            return WonderlandConfig.MaxPlayerCount?.Value ?? 10;
        }

        /// <summary>
        /// This transpiler raises ZNet's own connection-handshake cap, but on a crossplay server that
        /// is only half the gate. Confirmed against the decompile (`ZPlayFabMatchmaking.MaxPlayers`,
        /// `CreateLobbyRequest.MaxPlayers`): PlayFab's own lobby registration is hardcoded to 10
        /// players, entirely independent of ZNet's check, whenever `-crossplay` is active
        /// (`ZNet.m_onlineBackend == OnlineBackendType.PlayFab` - which routes *every* connected
        /// client through PlayFab Party, not just Xbox players, once crossplay is on). Raising
        /// MaxPlayerCount above 10 on such a server still lets Steam-direct joins in past 10, but
        /// PlayFab-registered (Xbox, crossplay-joined) players past the 10th are rejected by PlayFab
        /// itself regardless of what this mod does - there is no server-side lever for that half.
        /// </summary>
        public static void WarnIfCrossplayCapMismatch()
        {
            int cap = GetConfiguredCap();
            if (cap <= 10)
            {
                return;
            }
            if (ZNet.m_onlineBackend == OnlineBackendType.PlayFab)
            {
                WonderlandDebug.LogWarning($"[PlayerCapGovernor] MaxPlayerCount is {cap}, but this server is running crossplay (PlayFab). PlayFab's own lobby cap is hardcoded to 10 players and is not something any mod can raise - Steam-direct joins can exceed 10, but PlayFab-registered joins (including all Xbox players) past the 10th will still be rejected by PlayFab itself.");
            }
        }
    }
}
