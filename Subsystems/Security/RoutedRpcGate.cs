using System;
using System.Collections.Generic;
using AliceLink;
using HarmonyLib;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Subsystems.Companion;

namespace Wonderland.Subsystems.Security
{
    /// <summary>
    /// The one door every client-sent routed RPC walks through on the server: ZRoutedRpc.RPC_RoutedRPC
    /// (decompile line 83707), which deserializes the packet, runs HandleRoutedRPC for it
    /// when it is aimed at the server (or at everybody) and RouteRPC to forward it to other peers. Two jobs,
    /// in this order, in ONE prefix (so no Harmony ordering between two prefixes on the same method has to be
    /// trusted):
    ///
    /// 1. The sender check. RoutedRPCData.m_senderPeerID is whatever the client wrote - vanilla writes its own
    ///    session id (ZRoutedRpc.InvokeRoutedRPC, line 83652), which is also the uid it sent in RPC_PeerInfo
    ///    (SendPeerInfo writes ZNet.GetUID() == ZDOMan.GetSessionID(), line 80941) and so equals ZNetPeer.m_uid
    ///    on the server. Nothing in vanilla compares the two, so a modded client could (a) name an innocent
    ///    player as the sender of an unknown routed RPC and have ModEnforcement kick THAT player, (b) name
    ///    itself 0, which ModEnforcement treats as 'a local server RPC' and skips, and (c) feed the pickup and
    ///    auto-harvest handlers (WaterBuoyancyEngine, VacuumEngine) a peer id of its choosing. A packet whose
    ///    claimed sender is not the connection it arrived on is dropped before any of that runs and the REAL
    ///    sender is audited (once a minute per player: a flood must not become a log flood). It is not a kick:
    ///    a false positive would cost a player their session, a drop costs one packet. Admins are not checked
    ///    (the same bypass as every other guard). RoutedSenderGuardEnabled turns it off.
    ///
    /// 2. The Alice link (section 20). ALICE_C2S / ALICE_S2C are consumed here, with the REAL peer, and never
    ///    reach HandleRoutedRPC (where ModEnforcement would kick an unknown hash from a non-admin) or RouteRPC
    ///    (a client could otherwise relay a forged 'server' message to another player). A client-sent
    ///    ALICE_S2C is dropped and audited. With the link off both hashes fall through untouched - exactly
    ///    today's behaviour, including enforcement's verdict on an unknown hash - EXCEPT for a peer whose link
    ///    the server ended (the section 20 switch going off) less than half a minute ago: a request the client
    ///    had already sent crosses the "link off" Welcome on the wire, and enforcement would kick that player
    ///    for an unknown hash (found by the Alice live-test rig, 2026-10-11). Those packets are dropped here,
    ///    silently (CompanionLink.NoteCrossedPacket: one Info line per peer, never a flag, never a kick). The
    ///    sender check above still comes first, so a forged sender is dropped and audited even then.
    ///
    /// The header is peeked, not parsed: five fixed-size reads and a restore of the read position, no
    /// allocation, on a method that runs for every routed RPC every client sends.
    /// </summary>
    public static class RoutedRpcGate
    {
        private static readonly int AliceToServer = LinkProtocol.RpcToServer.GetStableHashCode();
        private static readonly int AliceToClient = LinkProtocol.RpcToClient.GetStableHashCode();

        private const float LogIntervalSeconds = 60f;

        private static readonly Dictionary<long, float> _lastLogAt = new Dictionary<long, float>();
        private static readonly Dictionary<long, int> _dropped = new Dictionary<long, int>();

        public static int AliceToServerHash => AliceToServer;

        public static int AliceToClientHash => AliceToClient;

        public static void OnPeerDisconnected(ZNetPeer? peer)
        {
            if (peer != null)
            {
                _lastLogAt.Remove(peer.m_uid);
                _dropped.Remove(peer.m_uid);
            }
        }

        /// <summary>The stable player id of a connected peer (their character ZDO's s_playerID) - ZNetPeer.m_playerID is never filled.</summary>
        public static long PlayerIdOf(ZNetPeer? peer)
        {
            if (peer == null || peer.m_characterID.IsNone() || ZDOMan.instance == null)
            {
                return 0L;
            }
            ZDO? character = ZDOMan.instance.GetZDO(peer.m_characterID);
            return character != null && character.IsValid() ? character.GetLong(ZDOVars.s_playerID, 0L) : 0L;
        }

        /// <summary>Flags something a peer did, at most once a minute per player and category; the count
        /// since the last line is in it. Returns true when a line was written.</summary>
        public static bool FlagThrottled(string category, ZNetPeer peer, string detail)
        {
            long key = peer.m_uid;
            _dropped[key] = (_dropped.TryGetValue(key, out int n) ? n : 0) + 1;
            float now = Time.realtimeSinceStartup;
            if (_lastLogAt.TryGetValue(key, out float last) && now - last < LogIntervalSeconds)
            {
                return false;
            }
            _lastLogAt[key] = now;
            int count = _dropped[key];
            _dropped[key] = 0;
            AuditLog.Flag(category, peer.m_playerName ?? "?", count > 1 ? $"{detail} ({count} such packets since the last report)" : detail, PlayerIdOf(peer), peer.m_socket?.GetHostName());
            return true;
        }

        private static bool _peekVerified;

        /// <summary>The start-up self-test passed, so the gate is working (and the Alice link may speak).</summary>
        public static bool PeekVerified => _peekVerified;

        /// <summary>
        /// A canary for the two byte-level assumptions the gate rests on, run once at start-up against the real
        /// ZPackage / RoutedRPCData code: (1) the five header reads in TryPeekHeader land on the sender id and the
        /// method hash of a serialized RoutedRPCData and leave the package where they found it; (2) the framing
        /// Alice uses - one ZPackage argument whose raw content is the message - round-trips through
        /// ZRpc.Serialize / RoutedRPCData / ReadPackage / GetArray exactly. If either fails the gate does nothing
        /// at all (every packet goes to vanilla untouched) and says so loudly: a wrong offset here would otherwise
        /// make every routed RPC look forged.
        /// </summary>
        public static bool SelfTest()
        {
            try
            {
                const long sender = 0x1122334455667788L;
                byte[] message = { 0xA1, 0x81, 1, 2, 3, 0, 255, 128 };
                int hash = LinkProtocol.RpcToServer.GetStableHashCode();

                ZRoutedRpc.RoutedRPCData data = new ZRoutedRpc.RoutedRPCData
                {
                    m_msgID = 99L,
                    m_senderPeerID = sender,
                    m_targetPeerID = 4242L,
                    m_targetZDO = ZDOID.None,
                    m_methodHash = hash,
                };
                ZRpc.Serialize(new object[] { new ZPackage(message) }, ref data.m_parameters);
                data.m_parameters.SetPos(0);
                ZPackage wire = new ZPackage();
                data.Serialize(wire);
                wire.SetPos(0);

                if (!TryPeekHeader(wire, out long peekedSender, out int peekedHash) || peekedSender != sender || peekedHash != hash || wire.GetPos() != 0)
                {
                    WonderlandDebug.LogError($"[RoutedRpcGate] SELF-TEST FAILED: header peek read sender {peekedSender:X} hash {peekedHash:X} (expected {sender:X} / {hash:X}), position {wire.GetPos()}. The gate is OFF.");
                    return false;
                }

                ZRoutedRpc.RoutedRPCData round = new ZRoutedRpc.RoutedRPCData();
                round.Deserialize(wire);
                byte[] roundTripped = round.m_parameters.ReadPackage().GetArray();
                if (round.m_senderPeerID != sender || round.m_methodHash != hash || roundTripped.Length != message.Length)
                {
                    WonderlandDebug.LogError("[RoutedRpcGate] SELF-TEST FAILED: the Alice framing did not round-trip through RoutedRPCData. The gate is OFF.");
                    return false;
                }
                for (int i = 0; i < message.Length; i++)
                {
                    if (roundTripped[i] != message[i])
                    {
                        WonderlandDebug.LogError("[RoutedRpcGate] SELF-TEST FAILED: the Alice framing came back changed. The gate is OFF.");
                        return false;
                    }
                }
                WonderlandDebug.LogInfo("[RoutedRpcGate] self-test passed: header layout and the Alice framing match the game's own ZPackage code.");
                return true;
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogError($"[RoutedRpcGate] SELF-TEST FAILED with {ex.GetType().Name}: {ex.Message}. The gate is OFF.");
                return false;
            }
        }

        public static void RunSelfTest()
        {
            _peekVerified = SelfTest();
        }

        private static bool TryPeekHeader(ZPackage pkg, out long claimedSender, out int methodHash)
        {
            int pos = pkg.GetPos();
            try
            {
                pkg.ReadLong();               // m_msgID
                claimedSender = pkg.ReadLong(); // m_senderPeerID
                pkg.ReadLong();               // m_targetPeerID
                pkg.ReadZDOID();              // m_targetZDO
                methodHash = pkg.ReadInt();   // m_methodHash
                return true;
            }
            catch (Exception)
            {
                claimedSender = 0L;
                methodHash = 0;
                return false; // a truncated header: vanilla's own Deserialize will reject it as it always did
            }
            finally
            {
                pkg.SetPos(pos);
            }
        }

        [HarmonyPatch(typeof(ZRoutedRpc), "RPC_RoutedRPC")]
        public static class Patch_ZRoutedRpc_RPC_RoutedRPC_Gate
        {
            [HarmonyPriority(Priority.First)]
            [HarmonyPrefix]
            public static bool Prefix(ZRpc rpc, ZPackage pkg)
            {
                // This runs for every routed RPC every client sends. Whatever goes wrong in here, vanilla's own
                // handling must still happen: a bug in a guard must never be able to stall the game's traffic.
                try
                {
                    return Gate(rpc, pkg);
                }
                catch (Exception ex)
                {
                    if (!_faulted)
                    {
                        _faulted = true;
                        WonderlandDebug.LogError($"[RoutedRpcGate] {ex.GetType().Name}: {ex.Message} - passing the packet to vanilla (further faults are not logged).\n{ex.StackTrace}");
                    }
                    return true;
                }
            }

            private static bool _faulted;

            private static bool Gate(ZRpc rpc, ZPackage pkg)
            {
                ZNet? znet = ZNet.instance;
                if (!_peekVerified || znet == null || !znet.IsServer() || rpc == null || pkg == null)
                {
                    return true;
                }

                bool checkSender = WonderlandConfig.RoutedSenderGuardEnabled?.Value != false;
                bool alice = CompanionLink.IsActive;
                bool ended = !alice && CompanionLink.AnyEndedGrace; // the link was switched off a moment ago: a packet may still be on its way
                if (!checkSender && !alice && !ended)
                {
                    return true;
                }

                ZNetPeer? peer = znet.GetPeer(rpc);
                if (peer == null || !TryPeekHeader(pkg, out long claimed, out int hash))
                {
                    return true;
                }

                return Decide(peer, claimed, hash, pkg, checkSender, alice, ended);
            }
        }

        /// <summary>
        /// What the gate does with one routed packet whose sender and method are known: true = hand it to vanilla (and so to
        /// enforcement), false = consumed here. Separate from the Harmony prefix so the decision can be driven without a socket.
        /// </summary>
        internal static bool Decide(ZNetPeer peer, long claimed, int hash, ZPackage pkg, bool checkSender, bool alice, bool ended)
        {
            if (checkSender && claimed != peer.m_uid && !ModEnforcement.IsAdmin(peer))
            {
                FlagThrottled("RoutedSender", peer, $"routed RPC 0x{hash:X8} claims sender {claimed} but arrived on connection {peer.m_uid} - dropped (a vanilla client always writes its own id)");
                return false;
            }

            if (hash == AliceToServer || hash == AliceToClient)
            {
                if (alice)
                {
                    try
                    {
                        CompanionLink.OnRoutedPacket(peer, hash, pkg);
                    }
                    catch (Exception ex)
                    {
                        WonderlandDebug.LogWarning($"[Alice] routed packet from {peer.m_playerName} threw {ex.GetType().Name}: {ex.Message}");
                    }
                    return false; // consumed: never handled as an unknown hash, never relayed
                }

                if (ended && CompanionLink.NoteCrossedPacket(peer))
                {
                    return false; // crossed the "link off" Welcome on the wire: dropped without a verdict
                }
            }

            return true;
        }
    }
}
