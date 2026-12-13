using System;
using System.Collections.Generic;
using AliceLink;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.BarrkBot;
using Wonderland.Subsystems.ItemFlow;
using Wonderland.Subsystems.Security;
using Wonderland.Subsystems.Storage;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// The server end of the link to Alice, the optional PC-only client companion mod (../ALICE). The wire
    /// contract is ALICE/Protocol/*.cs, compiled into this DLL by Wonderland.csproj (namespace AliceLink);
    /// that folder is the source of truth, this file only speaks it.
    ///
    /// GROUND RULE (Rohan, 2026-10-10): Wonderland behaves exactly as it does today with or without Alice.
    ///   - Section 20 switch off (the default): nothing here runs. No advertise, no session, no reply, and the
    ///     two Alice hashes fall through RoutedRpcGate to enforcement like any unknown hash. The one exception is
    ///     the half minute after the link is SWITCHED OFF while clients are paired or advertised to: a request
    ///     that was already on the wire when they were told "link off" crosses that Welcome, and enforcement
    ///     would kick its sender for an unknown hash (alice-ce's rig, 2026-10-11: a player building when an
    ///     admin hot-edited section 20 got "Incompatible version"). Inside that window (EndedGraceSeconds, per
    ///     peer, only for peers that had a session with an Advertise or a Welcome behind it) the gate drops
    ///     those two hashes silently - one Info line per peer, never a flag, never a kick. A peer that never
    ///     had a session, or whose window is over, is judged exactly as before.
    ///   - On, but the player has no Alice: the one Advertise (and two repeats) is a routed RPC their client has
    ///     no handler for; vanilla ignores an unregistered hash (ZRoutedRpc.HandleRoutedRPC TryGetValue), so
    ///     nothing happens and nothing is logged. Console peers are never advertised to.
    ///   - Alice present: it asks to SEE or SWITCH things the server already does. Every default is today's
    ///     behaviour (SupplySwitch, ContainerRows), so a player without Alice is served identically.
    ///
    /// Flow. The SERVER speaks first: a client that was never advertised to never speaks, because ModEnforcement
    /// kicks unknown routed hashes from a non-admin. About 3 s after a PC peer is ready the server sends
    /// Advertise (a random nonce); with no Hello it repeats at +10 s and +20 s, then gives up. The client
    /// answers Hello (nonce echoed, feature bits it implements); the server answers Welcome with the version
    /// both speak, the features BOTH sides have (client AND server), and the ParamBag of server settings. No
    /// common version = Welcome with proto 0, never a kick. Requests are served only after a Welcome.
    ///
    /// Transport. Two routed RPC names, ALICE_S2C / ALICE_C2S, one ZPackage argument each; the framed message
    /// bytes are that ZPackage's raw content (new ZPackage(bytes) out, pkg.GetArray() in). RoutedRpcGate hands
    /// every ALICE_C2S here with the REAL peer (ZNet.GetPeer(rpc)) - the sender id inside the packet is never
    /// consulted - and never relays it. The player a request acts for, and where they stand, come from the
    /// peer's character ZDO, never from anything the client says.
    ///
    /// Abuse. Everything off the wire is hostile: a per-player token bucket (AliceLinkRequestsPerSecond /
    /// AliceLinkBurst), a minimum interval per op for the expensive ones, strict reader limits in the protocol
    /// (LinkFormatException is the only way a bad packet ends), and malformed or misdirected messages are
    /// dropped and audited (once a minute per player) - never a kick, because a false positive would cost a
    /// player their session for a bug in an optional mod.
    ///
    /// Config changes while players are connected: the server's settings are re-read every 2 s. A changed
    /// ParamBag goes out as Push Config; a changed feature set (an admin switched a section off) goes out as a
    /// fresh Welcome, which Alice treats as replacing its state; switching the whole link off sends every paired
    /// client a Welcome with proto 0 and forgets them.
    /// </summary>
    public static class CompanionLink
    {
        private const float FirstAdvertiseDelay = 3f;
        private const float AdvertiseRepeatDelay = 10f;
        private const int MaxAdvertises = 3;
        private const float ScanInterval = 1f;
        private const float SettingsInterval = 2f;
        private const float PushRange = 128f;
        private const int MaxContainerSpecs = 400;

        /// <summary>How long after the server ends a peer's link (the section 20 switch going off) packets the client had already sent are
        /// treated as crossing the Welcome rather than as an unknown routed RPC. A conforming client stops sending the moment it
        /// processes Welcome(proto 0), so the real window is one round trip plus a frame; this is generous on purpose.</summary>
        private const float EndedGraceSeconds = 30f;

        /// <summary>Set by CompanionSubsystem once the RoutedRpcGate patch is applied. Without it Alice's hashes
        /// would reach enforcement, so the link stays dark rather than getting players kicked.</summary>
        public static bool PatchReady;

        public static bool IsActive => PatchReady
            && RoutedRpcGate.PeekVerified
            && WonderlandConfig.AliceLinkEnabled?.Value == true
            && ZNet.instance != null
            && ZNet.instance.IsServer();

        internal sealed class LinkSession
        {
            public ZNetPeer Peer = null!;
            public uint Nonce;
            public int Adverts;
            public float NextAdvertAt;
            public bool Welcomed;
            public bool Refused;
            public ushort Proto;
            public Feature ClientFeatures;
            public Feature Features;
            public string ClientVersion = "";
            public double Tokens;
            public float TokensAt;
            public float LimitedReplyAt = -100f;
            public float WelcomedAt;
            public float LastReportAt = -1f;
            public readonly float[] LastOpAt = new float[256];
        }

        private sealed class EndedLink
        {
            public float At;
            public int Packets;
            public string Name = "";
        }

        // Peers whose link the SERVER ended (switched off) within EndedGraceSeconds: uid -> when, and how many crossing packets were dropped.
        private static readonly Dictionary<long, EndedLink> _ended = new Dictionary<long, EndedLink>();

        private static readonly Dictionary<long, LinkSession> _sessions = new Dictionary<long, LinkSession>();
        private static readonly List<long> _scratchUids = new List<long>();
        private static readonly HashSet<long> _seenUids = new HashSet<long>();

        private static bool _wasActive;
        private static float _scanTimer;
        private static float _settingsTimer = SettingsInterval;
        private static Feature _serverFeatures;
        private static ParamBag _serverBag = new ParamBag();
        private static string _bagSignature = "";

        public static int PairedCount
        {
            get
            {
                int n = 0;
                foreach (LinkSession s in _sessions.Values)
                {
                    if (s.Welcomed)
                    {
                        n++;
                    }
                }
                return n;
            }
        }

        // ------------------------------------------------------------------------------------------------ update

        public static void OnUpdate(float dt)
        {
            ZdoInventoryIO.OnUpdate(); // ends container hand-overs that ran their course; empty unless Alice opened a chest
            CraftEscrow.OnUpdate(dt); // expiries and retried refunds; empty unless a reservation is open
            CompanionVacuum.OnUpdate(dt); // hand-over offers, nudges, toasts; also keeps ContainerPrefs.Enabled in step with the link
            if (_ended.Count > 0)
            {
                PruneEnded(Time.realtimeSinceStartup);
            }
            bool active = IsActive;
            if (!active)
            {
                if (_wasActive)
                {
                    Deactivate();
                }
                _wasActive = false;
                return;
            }
            _wasActive = true;
            float now = Time.realtimeSinceStartup;

            _scanTimer += dt;
            if (_scanTimer >= ScanInterval)
            {
                _scanTimer = 0f;
                ScanPeers(now);
            }

            _settingsTimer += dt;
            if (_settingsTimer >= SettingsInterval)
            {
                _settingsTimer = 0f;
                RefreshSettings(false);
            }

            foreach (LinkSession s in _sessions.Values)
            {
                if (!s.Welcomed && !s.Refused && s.Adverts < MaxAdvertises && now >= s.NextAdvertAt)
                {
                    Advertise(s, now);
                }
            }
        }

        public static void OnPeerDisconnected(ZNetPeer? peer)
        {
            if (peer != null)
            {
                _sessions.Remove(peer.m_uid);
                _ended.Remove(peer.m_uid);
                ZdoInventoryIO.OnPeerDisconnected(peer.m_uid);
                CraftEscrow.OnPeerDisconnected(peer.m_uid);
                CompanionVacuum.OnPeerGone(peer.m_uid);
            }
        }

        public static void Shutdown()
        {
            CraftEscrow.RefundAllNow("Wonderland shutting down");
            CompanionVacuum.Clear("Wonderland shutting down");
            _sessions.Clear();
        }

        private static void Deactivate()
        {
            int told = 0;
            float now = Time.realtimeSinceStartup;
            foreach (LinkSession s in _sessions.Values)
            {
                if (s.Welcomed)
                {
                    SendWelcome(s, 0, Feature.None, new ParamBag());
                    told++;
                }
                // A paired client (or one that was advertised to and may be answering) can have a packet on the wire that arrives AFTER the link is off.
                if (s.Peer != null && (s.Welcomed || s.Adverts > 0))
                {
                    _ended[s.Peer.m_uid] = new EndedLink { At = now, Name = s.Peer.m_playerName ?? "?" };
                }
            }
            _sessions.Clear();
            CompanionVacuum.Clear("Alice link switched off");
            CraftEscrow.RefundAllNow("Alice link switched off");
            _bagSignature = "";
            _serverFeatures = Feature.None;
            WonderlandDebug.LogAlways($"[Alice] link switched off - {told} paired client(s) told to go back to vanilla.");
        }

        /// <summary>True while the server ended this peer's link (the section 20 switch going off) less than EndedGraceSeconds ago.</summary>
        public static bool InEndedGrace(long peerUid)
        {
            return _ended.Count > 0 && _ended.TryGetValue(peerUid, out EndedLink? e) && e != null && Time.realtimeSinceStartup - e.At < EndedGraceSeconds;
        }

        /// <summary>Some peer's link ended recently: RoutedRpcGate has to look at Alice's hashes even though the link is off.</summary>
        public static bool AnyEndedGrace => _ended.Count > 0;

        /// <summary>RoutedRpcGate, for an Alice hash from a peer whose link was just switched off: true = inside the window, the packet is dropped
        /// (and counted; the first one per peer is logged). False = not inside it: the packet is judged like any unknown routed RPC.</summary>
        public static bool NoteCrossedPacket(ZNetPeer peer)
        {
            if (!InEndedGrace(peer.m_uid))
            {
                return false;
            }
            EndedLink e = _ended[peer.m_uid];
            e.Packets++;
            if (e.Packets == 1)
            {
                WonderlandDebug.LogInfo($"[Alice] {peer.m_playerName}: a link packet that was already on the wire when the link was switched off {Time.realtimeSinceStartup - e.At:0.0} s ago arrived after it - ignored (not a violation, not a kick; further ones are counted).");
            }
            return true;
        }

        private static void PruneEnded(float now)
        {
            _scratchUids.Clear();
            foreach (KeyValuePair<long, EndedLink> entry in _ended)
            {
                if (now - entry.Value.At >= EndedGraceSeconds)
                {
                    _scratchUids.Add(entry.Key);
                }
            }
            foreach (long uid in _scratchUids)
            {
                EndedLink e = _ended[uid];
                if (e.Packets > 1)
                {
                    WonderlandDebug.LogInfo($"[Alice] {e.Name}: {e.Packets} link packets crossed the switch-off of the link and were ignored.");
                }
                _ended.Remove(uid);
            }
        }

        /// <summary>Once a second: every ready PC peer without a session gets one (and will be advertised to);
        /// sessions of peers that have gone are dropped.</summary>
        private static void ScanPeers(float now)
        {
            ZNet znet = ZNet.instance;
            _seenUids.Clear();
            foreach (ZNetPeer peer in znet.GetPeers())
            {
                if (peer == null || !peer.IsReady() || peer.m_uid == 0L)
                {
                    continue;
                }
                _seenUids.Add(peer.m_uid);
                if (_sessions.ContainsKey(peer.m_uid) || IsConsole(peer) || ZNet.PeersToDisconnectAfterKick.ContainsKey(peer))
                {
                    continue;
                }
                _sessions[peer.m_uid] = new LinkSession
                {
                    Peer = peer,
                    Nonce = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0), // per connection; only proves the Hello answers THIS advertise
                    NextAdvertAt = now + FirstAdvertiseDelay,
                    Tokens = Math.Max(1, WonderlandConfig.AliceLinkBurst?.Value ?? 40),
                    TokensAt = now,
                };
            }

            _scratchUids.Clear();
            foreach (long uid in _sessions.Keys)
            {
                if (!_seenUids.Contains(uid))
                {
                    _scratchUids.Add(uid);
                }
            }
            foreach (long uid in _scratchUids)
            {
                _sessions.Remove(uid);
            }
        }

        /// <summary>Xbox, PlayStation and Switch players cannot run a BepInEx mod; they are never advertised to.
        /// A peer whose platform is unknown (blank) is treated as a PC.</summary>
        private static bool IsConsole(ZNetPeer peer)
        {
            string label = PeerPlatform.Label(peer);
            return label.Length > 0 && label != "PC";
        }

        // --------------------------------------------------------------------------------------------- settings

        private static Feature ComputeServerFeatures()
        {
            Feature f = Feature.None;
            if (WonderlandConfig.AliceLinkProduction?.Value == true && WonderlandConfig.ProductionSupplyEnabled?.Value == true)
            {
                f |= Feature.Production;
            }
            if (WonderlandConfig.AliceLinkContainers?.Value == true)
            {
                f |= Feature.ReliableOpen;
                if (ContainerRows.IsEnabled)
                {
                    f |= Feature.ContainerRows;
                }
            }
            if (WonderlandConfig.AliceLinkCrafting?.Value == true)
            {
                f |= Feature.CraftFromChests;
            }
            if (WonderlandConfig.AliceLinkBuildFromChests?.Value == true)
            {
                f |= Feature.BuildFromChests;
            }
            if (CompanionVacuum.VacuumOn)
            {
                f |= Feature.VacuumCoop; // "this client answers hand-over offers"; nudge, settings and toasts follow the VacuumFlags param
            }
            if (BarrkBotReported.Offered)
            {
                f |= Feature.ReportedStats; // BarrkBotReportedExport: players who agreed may tell the server their own statistics
            }
            if (HiveEngine.UnlockedBiomes != 0)
            {
                f |= Feature.BeesAnywhere;
            }
            if (WonderlandConfig.PlayerBagRows?.Value > 4)
            {
                f |= Feature.BagRows;
            }
            return f;
        }

        private static string ComputeSignature(Feature features)
        {
            return string.Join("|",
                (uint)features,
                WonderlandConfig.AliceLinkStationRange?.Value,
                WonderlandConfig.AliceLinkAreaRadius?.Value,
                WonderlandConfig.AliceLinkAreaMaxRows?.Value,
                WonderlandConfig.AliceLinkOpenRange?.Value,
                WonderlandConfig.AliceLinkCraftRange?.Value,
                CompanionCrafting.CheatedCounts,
                CompanionVacuum.Flags(),
                BarrkBotReported.Offered,
                BarrkBotReported.MinSeconds,
                HiveEngine.UnlockedBiomes,
                WonderlandConfig.PlayerBagRows?.Value,
                WonderlandConfig.VacuumRadius?.Value,
                ContainerRows.IsEnabled,
                ContainerRows.Multiplier,
                WonderlandConfig.ContainerRowsExcludedContainers?.Value,
                ContainerRegistry.PrefabNames.Count);
        }

        private static ParamBag BuildBag(Feature features)
        {
            ParamBag bag = new ParamBag();
            bag.SetF32(ParamKey.StationRange, StationRange);
            bag.SetF32(ParamKey.AreaRadiusMax, AreaRadius);
            bag.SetU16(ParamKey.AreaMaxRows, (ushort)AreaMaxRows);
            bag.SetF32(ParamKey.OpenRange, OpenRange);
            bag.SetF32(ParamKey.CraftRange, CompanionCrafting.CraftRange);
            if ((features & (Feature.CraftFromChests | Feature.BuildFromChests)) != 0)
            {
                // What the client may count, so its menus promise only what Reserve will take (1.13.1).
                bag.SetU16(ParamKey.CraftRules, (ushort)(CompanionCrafting.CheatedCounts ? CraftRules.CheatedCounts : CraftRules.None));
                bag.SetHashes(ParamKey.CraftSources, CraftSourceHashes());
            }
            if ((features & Feature.ContainerRows) != 0)
            {
                bag.SetSpecs(BuildSpecs());
            }
            if ((features & Feature.ReportedStats) != 0)
            {
                bag.SetU16(ParamKey.ReportMinSeconds, (ushort)BarrkBotReported.MinSeconds);
            }
            if ((features & Feature.BeesAnywhere) != 0)
            {
                bag.SetI32(ParamKey.HiveBiomes, HiveEngine.UnlockedBiomes);
            }
            if ((features & Feature.BagRows) != 0)
            {
                bag.SetU16(ParamKey.BagRows, (ushort)(WonderlandConfig.PlayerBagRows?.Value ?? 4));
            }
            if ((features & Feature.VacuumCoop) != 0)
            {
                bag.SetU16(ParamKey.VacuumFlags, CompanionVacuum.Flags());
                bag.SetF32(ParamKey.VacuumRadius, WonderlandConfig.VacuumRadius?.Value ?? 10f);
                bag.SetU16(ParamKey.PrefsFilterMax, (ushort)ContainerPrefs.MaxFilter);
            }
            return bag;
        }

        /// <summary>Every container prefab CompanionCrafting.Reserve takes materials from: in the registry, with a template, player-built
        /// (row-growth exclusions, ship holds and carts included). The same test Reserve applies per ZDO, so the two cannot drift.</summary>
        private static List<int> CraftSourceHashes()
        {
            List<int> hashes = new List<int>();
            if (ZNetScene.instance == null)
            {
                return hashes;
            }
            foreach (string name in ContainerRegistry.PrefabNames)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(name);
                if (CompanionCrafting.IsSourcePrefab(prefab))
                {
                    hashes.Add(name.GetStableHashCode());
                    if (hashes.Count >= LinkLimits.MaxList)
                    {
                        break;
                    }
                }
            }
            return hashes;
        }

        /// <summary>Every eligible player-built container and the grid it really has now (ContainerRows.GetGridSize).</summary>
        private static List<ContainerSpec> BuildSpecs()
        {
            List<ContainerSpec> specs = new List<ContainerSpec>();
            if (ZNetScene.instance == null)
            {
                return specs;
            }
            foreach (string name in ContainerRegistry.PrefabNames)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(name);
                Container template = prefab != null ? ContainerRegistry.ResolveTemplate(prefab) : null;
                if (template == null || !ContainerRows.IsEligible(prefab, template) || name.Length > 90)
                {
                    continue;
                }
                (int width, int height) = ContainerRows.GetGridSize(prefab, template);
                specs.Add(new ContainerSpec(name, (byte)Mathf.Clamp(width, 1, 255), (byte)Mathf.Clamp(height, 1, 255)));
                if (specs.Count >= MaxContainerSpecs)
                {
                    break;
                }
            }
            return specs;
        }

        /// <summary>Re-reads the settings the clients depend on. A changed feature set re-sends Welcome to the
        /// paired clients it affects; a changed bag with the same features goes out as Push Config.</summary>
        private static void RefreshSettings(bool force)
        {
            Feature features = ComputeServerFeatures();
            string signature = ComputeSignature(features);
            if (!force && signature == _bagSignature)
            {
                return;
            }
            bool first = _bagSignature.Length == 0;
            _bagSignature = signature;
            _serverFeatures = features;
            _serverBag = BuildBag(features);
            if (first)
            {
                return; // nobody was told anything before: the next Hello gets the current values
            }

            foreach (LinkSession s in _sessions.Values)
            {
                if (!s.Welcomed)
                {
                    continue;
                }
                Feature negotiated = s.ClientFeatures & features;
                if (negotiated != s.Features)
                {
                    s.Features = negotiated;
                    SendWelcome(s, s.Proto, negotiated, _serverBag);
                }
                else
                {
                    Send(s, LinkEnvelope.EncodePush(PushEvent.Config, w => _serverBag.Write(w)));
                }
            }
        }

        public static float StationRange => Mathf.Clamp(WonderlandConfig.AliceLinkStationRange?.Value ?? 12f, 2f, 40f);

        public static float AreaRadius => Mathf.Clamp(WonderlandConfig.AliceLinkAreaRadius?.Value ?? 32f, 4f, 100f);

        public static int AreaMaxRows => Mathf.Clamp(WonderlandConfig.AliceLinkAreaMaxRows?.Value ?? 128, 8, 400);

        public static float OpenRange => Mathf.Clamp(WonderlandConfig.AliceLinkOpenRange?.Value ?? 8f, 2f, 20f);

        // ------------------------------------------------------------------------------------------------ send

        private static bool Send(LinkSession s, byte[] bytes)
        {
            ZNetPeer peer = s.Peer;
            if (ZRoutedRpc.instance == null || peer == null || !peer.IsReady() || peer.m_rpc == null || !peer.m_rpc.IsConnected())
            {
                return false;
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, LinkProtocol.RpcToClient, new ZPackage(bytes));
            return true;
        }

        private static void SendWelcome(LinkSession s, ushort proto, Feature features, ParamBag bag)
        {
            Send(s, LinkEnvelope.EncodeWelcome(new WelcomeMsg { Proto = proto, Features = features, Params = bag }));
        }

        private static void Advertise(LinkSession s, float now)
        {
            ZNetPeer peer = s.Peer;
            if (peer == null || !peer.IsReady() || ZNet.PeersToDisconnectAfterKick.ContainsKey(peer))
            {
                s.Adverts = MaxAdvertises; // on its way out: never speak to it
                return;
            }
            s.Adverts++;
            s.NextAdvertAt = now + AdvertiseRepeatDelay;
            Send(s, LinkEnvelope.EncodeAdvertise(new AdvertiseMsg { ServerVersion = WonderlandPlugin.ModVersion, Nonce = s.Nonce }));
        }

        // ---------------------------------------------------------------------------------------------- receive

        /// <summary>A routed packet carrying one of the two Alice hashes, from the REAL peer (RoutedRpcGate).</summary>
        public static void OnRoutedPacket(ZNetPeer peer, int methodHash, ZPackage pkg)
        {
            if (!_sessions.TryGetValue(peer.m_uid, out LinkSession? s) || s == null)
            {
                return; // never advertised to (console, or the link was just switched on): not ours to answer
            }
            if (methodHash == RoutedRpcGate.AliceToClientHash)
            {
                RoutedRpcGate.FlagThrottled("AliceLink", peer, "sent a server-to-client Alice message (ALICE_S2C) - dropped, not relayed");
                return;
            }

            // The read position goes back where it was, whatever happens. Returning false from the gate skips the game's
            // own handler, not the other mods' prefixes on it: HarmonyX still runs them, on this same package, and one
            // that reads the header from the current position (YouAreBeingLogged 1.1.1) threw EndOfStreamException on
            // every Alice message while the package was left at its end.
            byte[] bytes;
            int start = pkg.GetPos();
            try
            {
                ZRoutedRpc.RoutedRPCData data = new ZRoutedRpc.RoutedRPCData();
                data.Deserialize(pkg);
                if (!data.m_targetZDO.IsNone())
                {
                    return; // ours is never aimed at an object
                }
                bytes = data.m_parameters.ReadPackage().GetArray();
            }
            catch (Exception ex)
            {
                Malformed(s, "unreadable routed packet: " + ex.GetType().Name);
                return;
            }
            finally
            {
                pkg.SetPos(start);
            }

            HandleMessage(s, bytes);
        }

        private static void HandleMessage(LinkSession s, byte[] bytes)
        {
            float now = Time.realtimeSinceStartup;
            MsgKind kind;
            LinkReader r;
            try
            {
                r = LinkEnvelope.Open(bytes, out kind);
            }
            catch (LinkFormatException ex)
            {
                Malformed(s, ex.Message);
                return;
            }

            if (!TakeToken(s, now))
            {
                if (kind == MsgKind.Request && now - s.LimitedReplyAt >= 0.5f)
                {
                    s.LimitedReplyAt = now;
                    try
                    {
                        uint id = r.U32();
                        Send(s, LinkEnvelope.EncodeReply(id, Status.RateLimited));
                    }
                    catch (LinkFormatException)
                    {
                    }
                }
                RoutedRpcGate.FlagThrottled("AliceLink", s.Peer, $"is sending Alice messages faster than {WonderlandConfig.AliceLinkRequestsPerSecond?.Value ?? 20}/s (burst {WonderlandConfig.AliceLinkBurst?.Value ?? 40}) - excess dropped");
                return;
            }

            try
            {
                switch (kind)
                {
                    case MsgKind.Hello:
                        HandleHello(s, r);
                        break;
                    case MsgKind.Request:
                        HandleRequest(s, r, now);
                        break;
                    default:
                        Malformed(s, "unexpected message kind 0x" + ((byte)kind).ToString("X2"));
                        break;
                }
            }
            catch (LinkFormatException ex)
            {
                Malformed(s, ex.Message);
            }
        }

        private static bool TakeToken(LinkSession s, float now)
        {
            double rate = Math.Max(1, WonderlandConfig.AliceLinkRequestsPerSecond?.Value ?? 20);
            double burst = Math.Max(1, WonderlandConfig.AliceLinkBurst?.Value ?? 40);
            s.Tokens = Math.Min(burst, s.Tokens + Math.Max(0f, now - s.TokensAt) * rate);
            s.TokensAt = now;
            if (s.Tokens < 1d)
            {
                return false;
            }
            s.Tokens -= 1d;
            return true;
        }

        private static void Malformed(LinkSession s, string detail)
        {
            RoutedRpcGate.FlagThrottled("AliceLink", s.Peer, "sent a malformed Alice message (" + detail + ") - dropped");
        }

        // ----------------------------------------------------------------------------------------------- hello

        private static void HandleHello(LinkSession s, LinkReader r)
        {
            HelloMsg hello = HelloMsg.Read(r);
            if (hello.Nonce != s.Nonce)
            {
                return; // not an answer to OUR advertise on this connection
            }
            RefreshSettings(_bagSignature.Length == 0);
            int proto = LinkProtocol.Negotiate(hello.ProtoMin, hello.ProtoMax, LinkProtocol.MinVersion, LinkProtocol.Version);
            string who = s.Peer.m_playerName ?? "?";
            bool already = s.Welcomed;
            s.ClientVersion = hello.ClientVersion;
            if (proto == 0)
            {
                s.Refused = true;
                s.Welcomed = false;
                SendWelcome(s, 0, Feature.None, new ParamBag());
                WonderlandDebug.LogAlways($"[Alice] {who}: Alice {hello.ClientVersion} speaks link protocol {hello.ProtoMin}-{hello.ProtoMax}, this server {LinkProtocol.MinVersion}-{LinkProtocol.Version} - not paired, nothing changes for them.");
                return;
            }

            s.ClientFeatures = hello.Features;
            s.Features = hello.Features & _serverFeatures;
            s.Proto = (ushort)proto;
            if (!s.Welcomed)
            {
                s.WelcomedAt = Time.realtimeSinceStartup; // the window of the first stats report runs from here
            }
            s.Welcomed = true;
            SendWelcome(s, s.Proto, s.Features, _serverBag);
            if (!already)
            {
                WonderlandDebug.LogAlways($"[Alice] {who} ({PeerPlatform.Label(s.Peer)}): paired with Alice {hello.ClientVersion}, link protocol {proto}, features {s.Features} (client offered {hello.Features}).");
            }
        }

        // --------------------------------------------------------------------------------------------- requests

        private static float MinInterval(Op op)
        {
            switch (op)
            {
                case Op.QueryStations: return 0.25f;
                case Op.SetStationPrefs: return 0.1f;
                case Op.SetStationsInArea: return 1f;
                case Op.OpenContainer: return 0.5f;
                case Op.RecoverCache: return 2f;
                case Op.CraftReserve: return 0.05f; // building reserves a placement ahead, a few a second; commit and cancel are never limited
                case Op.ReportStats: return 0.8f * BarrkBotReported.MinSeconds; // sooner than 80% of the interval is RateLimited
                case Op.ClearReportedStats: return 1f;
                case Op.VacuumNudge: return 0.2f;
                case Op.QueryContainerPrefs: return 0.25f;
                case Op.SetContainerPrefs: return 0.1f;
                default: return 0f; // ReleaseAnswer follows every push at the speed of the offers: only the shared token bucket limits it
            }
        }

        private static void HandleRequest(LinkSession s, LinkReader r, float now)
        {
            uint id = r.U32();
            Op op = (Op)r.U8();
            if (!s.Welcomed)
            {
                return; // no Hello yet: nothing to answer
            }

            Feature need;
            switch (op)
            {
                case Op.QueryStations:
                case Op.SetStationPrefs:
                case Op.SetStationsInArea:
                    need = Feature.Production;
                    break;
                case Op.OpenContainer:
                case Op.RecoverCache:
                    need = Feature.ReliableOpen;
                    break;
                case Op.CraftReserve:
                case Op.CraftCommit:
                case Op.CraftCancel:
                    need = Feature.None; // Reserve checks the feature for its own purpose; Commit and Cancel are never refused (see below)
                    break;
                case Op.ReleaseAnswer:
                case Op.VacuumNudge:
                case Op.QueryContainerPrefs:
                case Op.SetContainerPrefs:
                    need = Feature.VacuumCoop;
                    break;
                case Op.ReportStats:
                case Op.ClearReportedStats:
                    need = Feature.ReportedStats;
                    break;
                default:
                    Send(s, LinkEnvelope.EncodeReply(id, Status.BadRequest));
                    return;
            }
            if (need != Feature.None && (s.Features & need) == 0)
            {
                Send(s, LinkEnvelope.EncodeReply(id, Status.Disabled));
                return;
            }
            if (now - s.LastOpAt[(byte)op] < MinInterval(op))
            {
                Send(s, LinkEnvelope.EncodeReply(id, Status.RateLimited));
                return;
            }
            s.LastOpAt[(byte)op] = now;

            Status status;
            Action<LinkWriter>? body = null;
            if (op == Op.CraftCommit || op == Op.CraftCancel)
            {
                // Settling a ticket needs no character (a player who died mid-craft must still be able to cancel) and
                // is never refused for a feature: an admin switching crafting off must not strand an open reservation.
                try
                {
                    status = op == Op.CraftCommit ? CompanionCrafting.Commit(s.Peer, r) : CompanionCrafting.Cancel(s.Peer, r);
                }
                catch (LinkFormatException)
                {
                    Send(s, LinkEnvelope.EncodeReply(id, Status.BadRequest));
                    throw;
                }
                Send(s, LinkEnvelope.EncodeReply(id, status));
                return;
            }
            if (op == Op.ReleaseAnswer)
            {
                // An answer to an offer the server itself made. It acts on nothing but the server's own offer table and the stack's
                // ZDO, so a player who died or is loading in still gets it processed; the proof is the server's copy, not the sender.
                try
                {
                    CompanionVacuum.OnAnswers(s.Peer, ReleaseAnswers(r));
                }
                catch (LinkFormatException)
                {
                    Send(s, LinkEnvelope.EncodeReply(id, Status.BadRequest));
                    throw;
                }
                Send(s, LinkEnvelope.EncodeReply(id, Status.Ok));
                return;
            }
            if (!TryGetCharacter(s.Peer, out ConnectedCharacter who))
            {
                status = Status.Busy; // dead or still loading in: no character to act for - try again shortly
            }
            else
            {
                try
                {
                    switch (op)
                    {
                        case Op.QueryStations:
                            status = CompanionStations.Query(who, r, out body);
                            break;
                        case Op.SetStationPrefs:
                            status = CompanionStations.SetPrefs(who, r, out body);
                            break;
                        case Op.SetStationsInArea:
                            status = CompanionStations.SetArea(who, r, out body);
                            break;
                        case Op.OpenContainer:
                            status = CompanionContainers.Open(who, r);
                            break;
                        case Op.CraftReserve:
                            status = CompanionCrafting.Reserve(who, r, s.Features, out body);
                            break;
                        case Op.ReportStats:
                            status = CompanionReports.Report(s, who, r);
                            break;
                        case Op.ClearReportedStats:
                            status = CompanionReports.Clear(who);
                            break;
                        case Op.VacuumNudge:
                            status = CompanionVacuum.HandleNudge(who, r, out body);
                            break;
                        case Op.QueryContainerPrefs:
                            status = CompanionVacuum.HandleQuery(who, r, out body);
                            break;
                        case Op.SetContainerPrefs:
                            status = CompanionVacuum.HandleSet(who, r, out body);
                            break;
                        default:
                            status = CompanionContainers.Recover(who, out body);
                            break;
                    }
                }
                catch (LinkFormatException)
                {
                    Send(s, LinkEnvelope.EncodeReply(id, Status.BadRequest));
                    throw;
                }
                catch (Exception ex)
                {
                    WonderlandDebug.LogWarning($"[Alice] {op} from {who.Name} threw {ex.GetType().Name}: {ex.Message}");
                    status = Status.BadRequest;
                    body = null;
                }
            }
            Send(s, LinkEnvelope.EncodeReply(id, status, body)); // handlers set a body only for Ok (and Insufficient's per-line totals)
        }

        internal static bool TryGetCharacter(ZNetPeer peer, out ConnectedCharacter who)
        {
            who = default;
            if (peer == null || peer.m_characterID.IsNone() || ZDOMan.instance == null)
            {
                return false;
            }
            ZDO? zdo = ZDOMan.instance.GetZDO(peer.m_characterID);
            if (zdo == null || !zdo.IsValid())
            {
                return false;
            }
            who = new ConnectedCharacter(peer, zdo);
            return true;
        }

        /// <summary>What a connected peer is playing with, for the activity export: "Alice 0.12.0" once it has said Hello, "vanilla" once
        /// the Alice link is active and the peer either cannot run Alice (a console player) or has had every advertise and answered none
        /// (about 40 s), and null while that is not known yet or the link is off. Never a guess.</summary>
        internal static string? ClientLabel(long peerUid)
        {
            if (!IsActive)
            {
                return null;
            }
            if (_sessions.TryGetValue(peerUid, out LinkSession? s) && s != null)
            {
                if (s.ClientVersion.Length > 0)
                {
                    return "Alice " + s.ClientVersion;
                }
                return s.Adverts >= MaxAdvertises && Time.realtimeSinceStartup > s.NextAdvertAt + 20f ? "vanilla" : null;
            }
            ZNetPeer? peer = ZNet.instance != null ? ZNet.instance.GetPeer(peerUid) : null;
            return peer != null && IsConsole(peer) ? "vanilla" : null;
        }

        // ------------------------------------------------------------------------------------------ vacuum host

        /// <summary>The paired peer negotiated all of <paramref name="feature"/>.</summary>
        internal static bool PeerHas(long peerUid, Feature feature)
        {
            return _sessions.TryGetValue(peerUid, out LinkSession? s) && s != null && s.Welcomed && (s.Features & feature) == feature;
        }

        /// <summary>The peer has the feature, or it is too early to say: a joining Alice needs a few seconds to pair and must not be taken for a player without her.</summary>
        internal static bool PeerHasOrMayStill(ZNetPeer peer, Feature feature)
        {
            if (IsConsole(peer))
            {
                return false;
            }
            if (!_sessions.TryGetValue(peer.m_uid, out LinkSession? s) || s == null)
            {
                return true; // connected within the last second
            }
            return s.Welcomed ? (s.Features & feature) == feature : !s.Refused && s.Adverts < MaxAdvertises;
        }

        private static List<OfferAnswer> ReleaseAnswers(LinkReader r)
        {
            List<ReleaseAnswerEntry> entries = ReleaseAnswerEntry.ReadList(r);
            var answers = new List<OfferAnswer>(entries.Count);
            foreach (ReleaseAnswerEntry e in entries)
            {
                answers.Add(new OfferAnswer(e.OfferId, new ZDOID(e.Id.User, e.Id.Id), e.Released, e.OwnerRevision, e.DataRevision, (byte)e.Reason));
            }
            return answers;
        }

        private static bool SendVacuumOffers(LinkSession s, List<OfferItem> offers)
        {
            var list = new List<ReleaseOfferEntry>(offers.Count);
            foreach (OfferItem o in offers)
            {
                list.Add(new ReleaseOfferEntry { OfferId = o.Id, Id = new ZdoRef(o.Stack.UserID, o.Stack.ID) });
            }
            return Send(s, LinkEnvelope.EncodePush(PushEvent.ReleaseOffer, w => ReleaseOfferEntry.WriteList(w, list)));
        }

        private static bool SendVacuumMoved(LinkSession s, List<MovedItem> items)
        {
            var list = new List<VacuumMovedEntry>(items.Count);
            foreach (MovedItem m in items)
            {
                if (System.Text.Encoding.UTF8.GetByteCount(m.Item) > ContainerPrefsMsg.MaxTokenBytes)
                {
                    continue; // a mod item with a very long shared name: not worth a toast
                }
                list.Add(new VacuumMovedEntry { Item = m.Item, Amount = m.Amount, ChestPrefab = m.ChestPrefab, DistanceMetres = m.Distance });
            }
            if (list.Count == 0)
            {
                return true;
            }
            return Send(s, LinkEnvelope.EncodePush(PushEvent.VacuumMoved, w => VacuumMovedEntry.WriteList(w, list)));
        }

        /// <summary>CompanionVacuum's view of the link.</summary>
        private sealed class LinkHost : IVacuumHost
        {
            public bool PeerOffers(long peerUid) => PeerHas(peerUid, Feature.VacuumCoop);

            public bool TryGetPosition(long peerUid, out Vector3 position)
            {
                position = default;
                if (!_sessions.TryGetValue(peerUid, out LinkSession? s) || s == null || !TryGetCharacter(s.Peer, out ConnectedCharacter who))
                {
                    return false;
                }
                position = who.Position;
                return true;
            }

            public bool TryCharacterPosition(long peerUid, out Vector3 position) => TryGetPosition(peerUid, out position);

            public bool SendOffers(long peerUid, List<OfferItem> offers)
            {
                return _sessions.TryGetValue(peerUid, out LinkSession? s) && s != null && SendVacuumOffers(s, offers);
            }

            public void ToastPeers(List<KeyValuePair<long, Vector3>> into)
            {
                foreach (KeyValuePair<long, LinkSession> entry in _sessions)
                {
                    LinkSession s = entry.Value;
                    if (s.Welcomed && (s.Features & Feature.VacuumCoop) != 0 && TryGetCharacter(s.Peer, out ConnectedCharacter who))
                    {
                        into.Add(new KeyValuePair<long, Vector3>(entry.Key, who.Position));
                    }
                }
            }

            public bool SendMoved(long peerUid, List<MovedItem> items)
            {
                return _sessions.TryGetValue(peerUid, out LinkSession? s) && s != null && SendVacuumMoved(s, items);
            }

            public bool SendPrefsChanged(long peerUid, ZDOID chest, ContainerPrefsData? prefs)
            {
                if (!_sessions.TryGetValue(peerUid, out LinkSession? s) || s == null)
                {
                    return false;
                }
                var msg = new ContainerPrefsChangedMsg { Id = new ZdoRef(chest.UserID, chest.ID), Prefs = CompanionVacuum.ToMsg(prefs ?? ContainerPrefsData.Default) };
                return Send(s, LinkEnvelope.EncodePush(PushEvent.ContainerPrefsChanged, w => msg.Write(w)));
            }
        }

        static CompanionLink()
        {
            CompanionVacuum.Host = new LinkHost();
        }

        // ------------------------------------------------------------------------------------------------ push

        /// <summary>SupplySwitch.Changed: tell the paired Alice players standing near the station.</summary>
        public static void OnStationChanged(ZDOID station, StationFlags flags)
        {
            if (!IsActive || _sessions.Count == 0 || ZDOMan.instance == null)
            {
                return;
            }
            ZDO? zdo = ZDOMan.instance.GetZDO(station);
            if (zdo == null)
            {
                return;
            }
            byte[]? message = null;
            Vector3 at = zdo.GetPosition();
            foreach (LinkSession s in _sessions.Values)
            {
                if (!s.Welcomed || (s.Features & Feature.Production) == 0 || !TryGetCharacter(s.Peer, out ConnectedCharacter who))
                {
                    continue;
                }
                if ((who.Position - at).sqrMagnitude > PushRange * PushRange)
                {
                    continue;
                }
                if (message == null)
                {
                    StationStatus status = CompanionStations.Describe(zdo);
                    message = LinkEnvelope.EncodePush(PushEvent.StationChanged, w => status.Write(w));
                }
                Send(s, message);
            }
        }
    }
}
