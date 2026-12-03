using System;
using HarmonyLib;

namespace Wonderland.Subsystems.Security
{
    /// <summary>
    /// The hooks TerrainGuard needs (see its class comment for the wire path):
    /// <list type="bullet">
    /// <item>ZDOMan.RPC_ZDOData (ZDOMan.cs:1142) - the one place a client's ZDO copies are applied; the prefix names the
    /// sending peer for the duration of the call, the finalizer clears it whatever happens, so a Deserialize from anywhere
    /// else (world load is ZDO.Load, not Deserialize) is never mistaken for an edit.</item>
    /// <item>ZDO.Deserialize (ZDO.cs:952) - runs once per applied ZDO inside that call. The prefix remembers whether the
    /// SERVER knew the ZDO as a _TerrainCompiler (its prefab before the packet - the packet's own prefab field is
    /// client-supplied) and keeps the TCData array it held; Deserialize replaces it (ZDOExtraData.Add), and the postfix
    /// hands both to the guard whenever the ZDO was or has become a compiler. A brand-new ZDO has prefab 0 in the prefix
    /// (set inside Deserialize) and arrives at the postfix with no previous copy.</item>
    /// <item>ZRoutedRpc.RPC_RoutedRPC / RouteRPC - every routed RPC the server forwards between peers; an
    /// RPC_ApplyOperation on its way to a compiler's owner is noted so the owner's resulting write is charged to the
    /// placer. The sender id inside the routed packet is whatever the client wrote (ZRoutedRpc.cs:124 for vanilla), so
    /// RPC_RoutedRPC's prefix records the peer the packet actually arrived from and NoteForwardedOperation checks the
    /// claim against it; a forged id or a burst faster than a vanilla tool is not forwarded at all.</item>
    /// <item>ZRoutedRpc.HandleRoutedRPC and RouteRPC for "DestroyZDO" - the sole compiler of a zone is removed from a
    /// non-admin client's destroy batch inside the routed data, before the handler copies it and before it is
    /// broadcast or forwarded to a single peer (RPC_DestroyZDO has no owner check; destroying it would erase every
    /// edit in the zone).</item>
    /// </list>
    /// </summary>
    public static class TerrainGuardPatches
    {
        public readonly struct DeserializeState
        {
            public readonly bool WasCompiler;
            public readonly byte[]? Before;

            public DeserializeState(bool wasCompiler, byte[]? before)
            {
                WasCompiler = wasCompiler;
                Before = before;
            }
        }

        [HarmonyPatch(typeof(ZDOMan), "RPC_ZDOData")]
        public static class Patch_ZDOMan_RPC_ZDOData
        {
            [HarmonyPrefix]
            public static void Prefix(ZRpc rpc)
            {
                if (!TerrainGuard.IsEnabled || rpc == null)
                {
                    return;
                }
                TerrainGuard.BeginPacket(ZNet.instance.GetPeer(rpc));
            }

            [HarmonyFinalizer]
            public static Exception? Finalizer(Exception? __exception)
            {
                TerrainGuard.EndPacket();
                return __exception;
            }
        }

        [HarmonyPatch(typeof(ZDO), "Deserialize", typeof(ZPackage))]
        public static class Patch_ZDO_Deserialize_TerrainGuard
        {
            [HarmonyPrefix]
            public static void Prefix(ZDO __instance, out DeserializeState __state)
            {
                if (!TerrainGuard.InPacket || __instance.m_prefab != TerrainGuard.TerrainCompilerPrefabHash)
                {
                    __state = default;
                    return;
                }
                __state = new DeserializeState(true, __instance.GetByteArray(ZDOVars.s_TCData));
            }

            [HarmonyPostfix]
            public static void Postfix(ZDO __instance, DeserializeState __state)
            {
                if (!TerrainGuard.InPacket)
                {
                    return;
                }
                bool nowCompiler = __instance.m_prefab == TerrainGuard.TerrainCompilerPrefabHash;
                if (!__state.WasCompiler && !nowCompiler)
                {
                    return;
                }
                if (nowCompiler && !__instance.Persistent)
                {
                    __instance.Persistent = true; // a non-persistent compiler dies with its peer (ZDOMan.RemoveOrphanNonPersistentZDOS); vanilla never sends one
                }
                byte[]? now = __instance.GetByteArray(ZDOVars.s_TCData);
                if (__state.WasCompiler == nowCompiler && ReferenceEquals(now, __state.Before))
                {
                    return; // no data change and no re-labelling: nothing happened to the terrain
                }
                TerrainGuard.OnCompilerWrite(__instance, __state.WasCompiler, __state.Before, now);
            }
        }

        [HarmonyPatch(typeof(ZRoutedRpc), "RPC_RoutedRPC")]
        public static class Patch_ZRoutedRpc_RPC_RoutedRPC_TerrainGuard
        {
            [HarmonyPrefix]
            public static void Prefix(ZRpc rpc)
            {
                if (!TerrainGuard.IsEnabled || rpc == null)
                {
                    return;
                }
                ZNetPeer? peer = ZNet.instance.GetPeer(rpc);
                TerrainGuard.BeginRoutedRpc(peer?.m_uid ?? 0L);
            }

            [HarmonyFinalizer]
            public static Exception? Finalizer(Exception? __exception)
            {
                TerrainGuard.EndRoutedRpc();
                return __exception;
            }
        }

        [HarmonyPatch(typeof(ZRoutedRpc), "RouteRPC")]
        public static class Patch_ZRoutedRpc_RouteRPC_TerrainGuard
        {
            private static readonly int ApplyOperationHash = "RPC_ApplyOperation".GetStableHashCode();
            private static readonly int DestroyZdoHash = "DestroyZDO".GetStableHashCode();

            [HarmonyPrefix]
            public static bool Prefix(ZRoutedRpc.RoutedRPCData rpcData)
            {
                if (rpcData == null || !TerrainGuard.IsEnabled)
                {
                    return true;
                }
                if (rpcData.m_methodHash == DestroyZdoHash && rpcData.m_targetZDO.IsNone())
                {
                    // A destroy aimed at one peer (m_targetPeerID = that client) is never handled on the server, only
                    // forwarded: the same filter runs here so the victim never receives the compiler's id. For a
                    // broadcast (target 0) HandleRoutedRPC's prefix already rewrote the batch; this pass finds nothing.
                    TerrainGuard.FilterDestroy(rpcData);
                    return true;
                }
                if (rpcData.m_methodHash != ApplyOperationHash || rpcData.m_targetZDO.IsNone())
                {
                    return true;
                }
                return TerrainGuard.NoteForwardedOperation(rpcData); // false: forged sender or a burst - not forwarded
            }
        }

        [HarmonyPatch(typeof(ZRoutedRpc), "HandleRoutedRPC")]
        public static class Patch_ZRoutedRpc_HandleRoutedRPC_TerrainGuard
        {
            private static readonly int DestroyZdoHash = "DestroyZDO".GetStableHashCode();

            [HarmonyPrefix]
            public static void Prefix(ZRoutedRpc.RoutedRPCData data)
            {
                if (data == null || data.m_methodHash != DestroyZdoHash || !data.m_targetZDO.IsNone() || !TerrainGuard.IsEnabled)
                {
                    return;
                }
                TerrainGuard.FilterDestroy(data); // edits the routed data itself: the handler copies it after this, RouteRPC broadcasts it after that
            }
        }
    }
}
