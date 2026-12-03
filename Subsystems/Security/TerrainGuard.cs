using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.DiscordNotify;

namespace Wonderland.Subsystems.Security
{
    /// <summary>
    /// Stops bulk terrain edits from non-admin clients: World Edit Commands' <c>terrain</c>, an Infinity Hammer blueprint,
    /// an uncapped hoe (MyDirtyHoe), a scripted client spamming ops. Vanilla clients are untouched; adminlist admins are
    /// waved through whatever their client runs (TerrainGuardAdminBypass). Facts: libs-Tools/TERRAIN-EDIT-DEFENCE-FACTS.md
    /// (vanilla wire path, op geometry, pace) and 1.0/thirdparty/terrain-mods-2026-09-22/TERRAIN-MODS-ANALYSIS.md (how
    /// the mods write); line numbers below are the vanilla client decompile.
    ///
    /// Where an edit shows up: every terrain change ends in <c>TerrainComp.Save</c> (TerrainComp.cs:114-156) - the zone's
    /// whole modification set (op counter, last op point and radius, 65x65 height bits with a level and a smooth delta
    /// behind each, 65x65 paint bits with an RGBA behind each), gzipped, written to the <c>_TerrainCompiler</c> ZDO as
    /// <c>TCData</c>. The server applies the client's copy in <c>ZDOMan.RPC_ZDOData</c> -> <c>ZDO.Deserialize</c>
    /// (ZDOMan.cs:1150-1205, ZDO.cs:952-987; Deserialize has no other caller - world load is ZDO.Load), which replaces the
    /// stored byte array (<c>ZDOExtraData.Add</c>). The Harmony prefix on Deserialize keeps the array the server held and
    /// whether the server knew the ZDO as a compiler; the postfix decodes both copies and diffs them. The sender is the
    /// peer whose <c>RPC_ZDOData</c> call is on the stack, never the ZDO's owner field (a modded client can write TCData
    /// without owning the ZDO - <c>ZDO.Set</c> has no owner gate).
    ///
    /// What counts: a vertex whose modified bit flipped either way (a bulk "reset" that strips a base's ground is as much
    /// an edit as raising it), whose level/smooth delta moved, or whose paint RGB moved by more than a texture step
    /// (paint round-trips through an RGBA32 texture, 1/255 per channel; alpha is ignored - vanilla's <c>optterrain</c>
    /// rewrites every modified vertex's alpha with no op, Heightmap.cs:1198-1222).
    ///
    /// Per write, the blob's own op counter is the yardstick: vanilla increments <c>m_operations</c> once per op
    /// (TerrainComp.cs:372) and marks at most a disc of radius 3 plus a 7x7 paint square per op outside the Deep North
    /// (29 + 49 = 78; an Ashlands lava explosion 113 height), up to 454 in the Deep North (snow ops r10, fired by
    /// fireplaces and creatures with no player input). So a write may change <c>opsDelta x MarksPerOp</c> vertices, never
    /// more than TerrainGuardMaxVerticesPerWrite, and never with an op radius above what vanilla registers (6, Deep North
    /// 10). IH/WEC write the arrays directly and never touch the counter (opsDelta 0 with thousands changed); MyDirtyHoe
    /// rides the vanilla op path and shows its inflated radius in <c>m_lastOpRadius</c>. Vanilla's own zero-op writes are
    /// the edge strip an op copies into the neighbouring compiler (TerrainComp.cs:660-678, at most one row) - the
    /// ZeroOpFloor - and <c>optterrain</c>'s legacy-modifier fold on pre-1.0 worlds (documented in the config text).
    /// Per player per rolling minute: marks, ops and distinct zones, against ceilings above a hoe's hard cap (0.4 s per
    /// use = 150 ops/min = ~11,700 marks/min, TERRAIN-EDIT-DEFENCE-FACTS section 4); Deep North multiplies them (snow
    /// walking is one op per metre on the owner's client).
    ///
    /// Who is charged: an op placed in a zone whose compiler ANOTHER peer owns is applied and saved by that owner
    /// (<c>RPC_ApplyOperation</c> is owner-only, TerrainComp.cs:321-337), so the routed op the server forwards is noted
    /// per compiler (<see cref="NoteForwardedOperation"/>, sender verified against the socket by the RPC_RoutedRPC
    /// prefix - the packet's sender field is client-supplied) and the owner's next write on that compiler credits each
    /// noted placer one op and one op's marks; the owner is judged on the rest. A build party cannot get its host kicked,
    /// and a client spamming vanilla-shaped ops into a neighbour's zone is charged for them itself.
    ///
    /// Unreadable bytes (bad gzip, wrong vertex count, a short buffer) are hostile: vanilla <c>Load</c> accepts any version
    /// int (it only reads the 1.0.30+ snow timer when it is 2 or more; 1.0.31 TerrainComp.cs:256, 296-299) and a blob that
    /// fails to load leaves the zone blank for whoever loads it next, so they are
    /// reverted, never stored. A stored copy that itself does not decode (only possible from before this build) is not
    /// judged against: the write stands as the repair, once, with a log line.
    ///
    /// Revert (TerrainGuardRevert): the server takes the compiler, puts the previous bytes back (or an empty compiler for a
    /// zone that had none), restores the prefab and persistence flag if the packet touched them, leads the data revision
    /// by 4096 (saturating - a client that parks the revision near uint.MaxValue is trying to make the lead wrap) and
    /// force-sends it: every client with the zone loaded reloads and pokes the heightmap, the offender included
    /// (<c>CheckLoad</c> has no owner gate, TerrainComp.cs:158-169). If the offender was the owner the compiler is held
    /// server-side for HoldSeconds so <c>ReleaseNearbyZDOS</c> cannot hand it straight back; if an innocent owner was
    /// writing a placer's ops it is handed straight back to that owner. Then the kick (TerrainGuardKick) through
    /// ModEnforcement.KickClient; a kicked peer's packets still arrive for up to a second and are undone quietly.
    /// </summary>
    public static class TerrainGuard
    {
        public static readonly int TerrainCompilerPrefabHash = "_TerrainCompiler".GetStableHashCode();

        /// <summary>(Heightmap.m_width + 1)^2 for the 64 m zone every vanilla heightmap is; the only height count a
        /// client's TerrainComp accepts (TerrainComp.cs:197-201).</summary>
        private const int ZoneVertices = 65 * 65;
        /// <summary>Pre-paint-resolution-change worlds stored a 64x64 paint mask; Load converts it (TerrainComp.cs:218-253).</summary>
        private const int LegacyPaintVertices = 64 * 64;
        /// <summary>The TCData version vanilla writes since 1.0.30 (1.0.31 TerrainComp.cs:190): 2 = the snow-regrowth timer follows the paint.</summary>
        private const int TcDataVersion = 2;
        private const int MaxCompressedBytes = 256 * 1024;   // a fully modified zone is ~24 KB compressed
        private const int MaxRawBytes = 512 * 1024;          // ~110 KB raw
        private const int MarksPerOp = 130;                  // hoe 78, pickaxe 58, lava r6 113 (section 4)
        private const int MarksPerOpDeepNorth = 470;         // snow_increase r10 = 454
        private const int ZeroOpFloor = 65;                  // one edge row copied into a neighbour (no op counted there)
        private const int MaxOpsPerWriteScaling = 30;
        private const float MaxOpRadius = 6f;                // largest registered vanilla op outside the Deep North (lava)
        private const float MaxOpRadiusDeepNorth = 10f;      // snow_increase / snow_fire_big
        private const float ZoneHalfExtent = 42f;            // 32 m half-zone + the largest op radius: how far a last-op point can honestly sit from the zone centre
        private const float WindowSeconds = 60f;
        private const float HoldSeconds = 4f;                // two ReleaseZDOS passes
        private const float ForeignOpSeconds = 30f;          // a noted op waits for the owner's next write; a stall can delay that write for seconds
        private const float BurstWindowSeconds = 2f;
        private const int BurstPlacements = 8;               // vanilla: 2.5 tool placements/s hard cap; only tool and bomb ops count
        private const float PlacementCoalesceSeconds = 0.05f; // an op astride a zone edge is 2-4 routed RPCs in the same frame
        private const int MaxCompilerDestroysPerBatch = 8;

        /// <summary>The 1.0.15 op prefabs a player's tool places (TERRAIN-EDIT-DEFENCE-FACTS section 4; the pre-1.0 names stay
        /// registered for old worlds). Everything else the game registers is fired by the world - snow (Deep North only),
        /// lava (Ashlands only), house fires, bombs - on every client that has the instance, at rates no tool reaches.</summary>
        private static readonly HashSet<string> PlayerToolOps = new HashSet<string>(StringComparer.Ordinal)
        {
            "mud_road_v2", "raise_v2", "path_v2", "paved_road_v2", "cultivate_v2", "replant_v2", "digg_v3",
            "mud_road", "raise", "path", "paved_road", "cultivate", "replant", "digg",
        };
        private static readonly HashSet<string> BombOps = new HashSet<string>(StringComparer.Ordinal) { "digg_bombdynamite", "digg_siegebomb" };
        private static readonly HashSet<string> LavaOps = new HashSet<string>(StringComparer.Ordinal) { "digg_blobLavaExplosion", "digg_UnstableLavaRock" };
        /// <summary>World ops every client with the instance spawns (Fire.cs:101-103/163-173, Fireplace.cs:148-152/328-334,
        /// TreeLog.cs:88-108): the compiler's owner spawns and applies its own copy, so the routed copies from everyone
        /// else are duplicates - dropped, or a big house fire alone would bury the owner's op counter.</summary>
        private static readonly HashSet<string> EveryClientOps = new HashSet<string>(StringComparer.Ordinal) { "burn", "snow_fire", "snow_fire_big", "snow_tree" };
        private const int DeepNorthWriteCap = 2 * ZoneVertices;  // a lit hearth on a stalled owner: 25 melt ops of 441 in one write
        private const float BiomeMarginMetres = 64f;             // Heightmap.GetBiome blends a zone past the radial cuts (Heightmap.cs:478-498)
        private const float RepeatFlagCooldownSeconds = 10f;
        private const float LogThrottleSeconds = 1f;
        private const float HeightEpsilon = 0.005f;
        private const float PaintEpsilon = 0.006f;           // > 1/255, one RGBA32 texture step

        private sealed class Decoded
        {
            public int Operations;
            public Vector3 LastOpPoint;
            public float LastOpRadius;
            public int HeightCount;
            public bool[] Modified = Array.Empty<bool>();
            public float[] Level = Array.Empty<float>();
            public float[] Smooth = Array.Empty<float>();
            public int PaintCount;
            public bool[] PaintModified = Array.Empty<bool>();
            public Color[] Paint = Array.Empty<Color>();

            public void Ensure(int heights, int paints)
            {
                if (Modified.Length < heights)
                {
                    Modified = new bool[heights];
                    Level = new float[heights];
                    Smooth = new float[heights];
                }
                if (PaintModified.Length < paints)
                {
                    PaintModified = new bool[paints];
                    Paint = new Color[paints];
                }
            }
        }

        private readonly struct WriteRecord
        {
            public readonly float Time;
            public readonly int Marks;
            public readonly int HeightMarks;
            public readonly int Ops;
            public readonly Vector2s Zone;

            public WriteRecord(float time, int marks, int heightMarks, int ops, Vector2s zone)
            {
                Time = time;
                Marks = marks;
                HeightMarks = heightMarks;
                Ops = ops;
                Zone = zone;
            }
        }

        private sealed class PeerWindow
        {
            public readonly Queue<WriteRecord> Writes = new Queue<WriteRecord>();
            public float LastFlagAt = -1000f;
            public float LastLogAt = -1000f;
        }

        private readonly struct ForeignOp
        {
            public readonly long Sender;
            public readonly float At;
            public readonly int Marks;

            public ForeignOp(long sender, float at, int marks)
            {
                Sender = sender;
                At = at;
                Marks = marks;
            }
        }

        private static readonly Decoded _before = new Decoded();
        private static readonly Decoded _after = new Decoded();
        private static readonly Dictionary<long, PeerWindow> _windows = new Dictionary<long, PeerWindow>();
        private static readonly Dictionary<ZDOID, float> _holds = new Dictionary<ZDOID, float>();
        private static readonly Dictionary<ZDOID, List<ForeignOp>> _foreignOps = new Dictionary<ZDOID, List<ForeignOp>>();
        private static readonly HashSet<ZDOID> _repairedOnce = new HashSet<ZDOID>();
        private static readonly HashSet<long> _tailNoted = new HashSet<long>(); // (version, extra bytes) pairs already logged this session
        private static readonly Dictionary<long, Queue<float>> _placements = new Dictionary<long, Queue<float>>();
        private static readonly Dictionary<int, (int marks, OpClass cls, string name)> _opMarks = new Dictionary<int, (int marks, OpClass cls, string name)>();

        private enum OpClass { Unregistered, Tool, Bomb, Snow, Lava, World }
        private static readonly List<ZDO> _zdoScratch = new List<ZDO>();
        private static readonly HashSet<Vector2s> _zoneScratch = new HashSet<Vector2s>();
        private static readonly List<ZDOID> _purgeScratch = new List<ZDOID>();
        private static readonly List<long> _placerScratch = new List<long>();
        private static readonly List<int> _placerMarksScratch = new List<int>();
        private static readonly byte[] _inflateBuffer = new byte[16 * 1024];
        private static ZNetPeer? _packetSender;
        private static long _routedSender;
        private static float _purgeTimer;
        private static int _stoppedThisSession;

        public static bool IsEnabled => WonderlandConfig.TerrainGuardEnabled?.Value != false
            && GuardVersionGate.Allowed // paused on a game build it was not checked against (a format change reads as a bulk edit)
            && ZNet.instance != null && ZNet.instance.IsServer();

        /// <summary>True while a client's ZDO packet is being applied - the only time a Deserialize is an edit.</summary>
        public static bool InPacket => _packetSender != null;

        public static void BeginPacket(ZNetPeer? sender)
        {
            _packetSender = sender;
        }

        public static void EndPacket()
        {
            _packetSender = null;
        }

        /// <summary>The socket-verified sender of the routed RPC being handled right now (RPC_RoutedRPC prefix), 0 outside one.</summary>
        public static void BeginRoutedRpc(long verifiedSender)
        {
            _routedSender = verifiedSender;
        }

        public static void EndRoutedRpc()
        {
            _routedSender = 0L;
        }

        public static void OnWorldReady()
        {
            _windows.Clear();
            _holds.Clear();
            _foreignOps.Clear();
            _repairedOnce.Clear();
            _tailNoted.Clear();
            _placements.Clear();
            _opMarks.Clear();
            _stoppedThisSession = 0;
            if (!GuardVersionGate.Allowed)
            {
                WonderlandDebug.LogWarning($"[TerrainGuard] PAUSED: Valheim {GuardVersionGate.RunningVersion} is not a build this Wonderland was checked against - terrain edits are not judged.");
                return;
            }
            WonderlandDebug.LogInfo($"[TerrainGuard] watching _TerrainCompiler writes (prefab hash {TerrainCompilerPrefabHash}); per write {MarksPerOp} marks per op (Deep North {MarksPerOpDeepNorth}), at most {WonderlandConfig.TerrainGuardMaxVerticesPerWrite?.Value}; per minute {WonderlandConfig.TerrainGuardMaxVerticesPerMinute?.Value} marks / {WonderlandConfig.TerrainGuardMaxOpsPerMinute?.Value} ops / {WonderlandConfig.TerrainGuardMaxZonesPerMinute?.Value} zones; admin bypass {(WonderlandConfig.TerrainGuardAdminBypass?.Value != false ? "on" : "OFF")}.");
        }

        public static void OnUpdate(float dt)
        {
            _purgeTimer += dt;
            if (_purgeTimer < 5f)
            {
                return;
            }
            _purgeTimer = 0f;
            float now = Time.time;
            if (_holds.Count > 0)
            {
                _purgeScratch.Clear();
                foreach (KeyValuePair<ZDOID, float> kvp in _holds)
                {
                    if (now >= kvp.Value)
                    {
                        _purgeScratch.Add(kvp.Key);
                    }
                }
                for (int i = 0; i < _purgeScratch.Count; i++)
                {
                    _holds.Remove(_purgeScratch[i]);
                }
            }
            foreach (KeyValuePair<long, PeerWindow> kvp in _windows)
            {
                Trim(kvp.Value, now);
            }
            if (_foreignOps.Count > 0)
            {
                _purgeScratch.Clear();
                foreach (KeyValuePair<ZDOID, List<ForeignOp>> kvp in _foreignOps)
                {
                    List<ForeignOp> ops = kvp.Value;
                    ops.RemoveAll(op => now - op.At > ForeignOpSeconds);
                    if (ops.Count == 0)
                    {
                        _purgeScratch.Add(kvp.Key);
                    }
                }
                for (int i = 0; i < _purgeScratch.Count; i++)
                {
                    _foreignOps.Remove(_purgeScratch[i]);
                }
            }
        }

        public static void OnPeerDisconnected(ZNetPeer? peer)
        {
            if (peer != null)
            {
                _windows.Remove(peer.m_uid);
                _placements.Remove(peer.m_uid);
            }
        }

        /// <summary>From the RouteRPC prefix: a routed RPC_ApplyOperation is on its way to the owner of its target compiler.
        /// Returns false when the op must NOT be forwarded: its sender id is forged, or the sender is placing faster than a
        /// vanilla client can (a bot hammering someone else's zone - the owner would apply every one of them). The sender
        /// is the peer the routed packet arrived from (RPC_RoutedRPC prefix), not the id inside it.</summary>
        public static bool NoteForwardedOperation(ZRoutedRpc.RoutedRPCData data)
        {
            if (data == null || data.m_targetZDO.IsNone() || ZNet.instance == null)
            {
                return true;
            }
            long sender = _routedSender != 0L ? _routedSender : data.m_senderPeerID;
            if (sender == 0L)
            {
                return true; // the server's own routed op (there are none) - never charged
            }
            ZNetPeer? peer = ZNet.instance.GetPeer(sender);
            if (peer == null)
            {
                return true;
            }
            float now = Time.time;
            if (_routedSender != 0L && data.m_senderPeerID != _routedSender)
            {
                // A vanilla client always writes its own id (ZRoutedRpc.cs:124). Charged to the real sender, not
                // forwarded: the owner would apply it and carry the marks.
                PeerWindow forgedWindow = WindowFor(sender);
                if (now - forgedWindow.LastLogAt >= LogThrottleSeconds)
                {
                    forgedWindow.LastLogAt = now;
                    AuditLog.Flag("TerrainGuard", peer.m_playerName ?? "?", $"forged routed-RPC sender id {data.m_senderPeerID} on a terrain op - dropped", peer.m_playerID, peer.m_socket?.GetHostName());
                }
                return false;
            }

            ZDO? target = ZDOMan.instance?.GetZDO(data.m_targetZDO);
            if (target == null)
            {
                return true; // nothing on the server to apply it to; the owner (if any) resolves it
            }
            Vector3 centre = target.GetPosition();
            Vector2s zone = ZoneSystem.GetZone(centre);
            (int marks, OpClass cls, string name, Vector3 opPos) = ReadOp(data.m_parameters);
            if (cls == OpClass.Unregistered)
            {
                // A vanilla owner cancels a hash the game does not register (TerrainOp.cs:68-77) - vanilla clients DO send
                // them (a lit fire's child melt op is one) - so dropping it changes nothing for them, and a modded owner
                // (an oversized hoe's own op prefab) never gets to apply it. Never a kick: it is not evidence by itself.
                return IsAdminPeer(peer);
            }
            bool opInZone = Mathf.Abs(opPos.x - centre.x) <= ZoneHalfExtent && Mathf.Abs(opPos.z - centre.z) <= ZoneHalfExtent;
            Vector3 where = opInZone ? opPos : centre;
            if (cls == OpClass.Snow && !NearDeepNorth(where))
            {
                return IsAdminPeer(peer); // a snow op has no business outside the Deep North: dropped, not judged
            }
            if (cls == OpClass.Lava && !NearAshlands(where))
            {
                return IsAdminPeer(peer);
            }
            if (cls != OpClass.Tool && cls != OpClass.Bomb)
            {
                // World-fired ops: the owner's own client spawns and applies the every-client ones itself, so routed
                // copies of those are duplicates and go nowhere; the rest (a walker's snow steps, a creature's, a
                // sled's) are forwarded but neither counted as placements nor charged - the owner's op counter absorbs
                // them per write.
                return !EveryClientOps.Contains(name) || IsAdminPeer(peer);
            }

            // Burst: distinct tool placements per sender in the last 2 s (2-4 RPCs in one frame are one placement).
            if (!_placements.TryGetValue(sender, out Queue<float> placements))
            {
                placements = new Queue<float>();
                _placements[sender] = placements;
            }
            while (placements.Count > 0 && now - placements.Peek() > BurstWindowSeconds)
            {
                placements.Dequeue();
            }
            float last = -1f;
            foreach (float t in placements)
            {
                last = t;
            }
            if (last < 0f || now - last > PlacementCoalesceSeconds)
            {
                placements.Enqueue(now);
            }
            if (placements.Count > BurstPlacements)
            {
                string what = $"{placements.Count} tool placements in {BurstWindowSeconds:0} s into a zone another player owns (a vanilla tool manages {BurstPlacements / 2:0.#} a second)";
                if (IsExempt(peer, what, zone, centre))
                {
                    return true;
                }
                StopWithoutRevert(peer, zone, centre, what);
                return false;
            }

            if (marks > 0)
            {
                if (!_foreignOps.TryGetValue(data.m_targetZDO, out List<ForeignOp> ops))
                {
                    ops = new List<ForeignOp>();
                    _foreignOps[data.m_targetZDO] = ops;
                }
                if (ops.Count < 256)
                {
                    ops.Add(new ForeignOp(sender, now, marks));
                }
            }
            return true;
        }

        /// <summary>Reads a routed RPC_ApplyOperation's payload without disturbing it: the op position, and from the op
        /// prefab hash (the wire carries nothing else - pos, rotation flag, [forward], hash; TerrainComp.cs:308-319,
        /// TerrainOp.cs:62-66) the op's class and how many vertices it can mark, from the prefab's own settings through the
        /// server's ObjectDB. Height: the lattice disc of the largest enabled radius (Raise/Smooth mark every vertex within
        /// r, TerrainComp.cs:416-427 / 479-489); paint: the full (2 ceil(r) + 1)^2 square (PaintCleared 530-603).</summary>
        private static (int marks, OpClass cls, string name, Vector3 pos) ReadOp(ZPackage? parameters)
        {
            if (parameters == null || ObjectDB.instance == null)
            {
                return (0, OpClass.Unregistered, "", Vector3.zero);
            }
            int at = parameters.GetPos();
            try
            {
                parameters.SetPos(0);
                parameters.ReadInt();                     // inner package length
                Vector3 pos = parameters.ReadVector3();   // op position
                if (parameters.ReadBool())
                {
                    parameters.ReadVector3();             // forward
                }
                int hash = parameters.ReadInt();
                if (_opMarks.TryGetValue(hash, out (int marks, OpClass cls, string name) cached))
                {
                    return (cached.marks, cached.cls, cached.name, pos);
                }
                int marks = 0;
                OpClass cls = OpClass.Unregistered;
                string name = "";
                if (ObjectDB.instance.TryGetTerrainOp(hash, out TerrainOp op) && op != null && op.m_settings != null)
                {
                    name = Utils.GetPrefabName(op.gameObject.name);
                    cls = PlayerToolOps.Contains(name) ? OpClass.Tool
                        : BombOps.Contains(name) ? OpClass.Bomb
                        : LavaOps.Contains(name) ? OpClass.Lava
                        : name.StartsWith("snow_", StringComparison.Ordinal) ? OpClass.Snow
                        : OpClass.World;
                    TerrainOp.Settings st = op.m_settings;
                    float heightRadius = 0f;
                    if (st.m_level) heightRadius = Mathf.Max(heightRadius, st.m_levelRadius);
                    if (st.m_raise) heightRadius = Mathf.Max(heightRadius, st.m_raiseRadius);
                    if (st.m_smooth) heightRadius = Mathf.Max(heightRadius, st.m_smoothRadius);
                    if (heightRadius > 0f)
                    {
                        marks += st.m_square ? Square(heightRadius) : Disc(heightRadius);
                    }
                    if (st.m_paintCleared && st.m_paintRadius > 0f)
                    {
                        marks += Square(st.m_paintRadius);
                    }
                }
                _opMarks[hash] = (marks, cls, name);
                return (marks, cls, name, pos);
            }
            catch
            {
                return (0, OpClass.Unregistered, "", Vector3.zero);
            }
            finally
            {
                parameters.SetPos(at);
            }
        }

        /// <summary>IsDeepnorth / IsAshlands are radial cuts (WorldGenerator.cs:751-777) while Heightmap.GetBiome blends the
        /// corner biomes (Heightmap.cs:478-498): deep snow, hearths and lava exist up to a zone past the cut, so a position
        /// counts as in the biome when any point one zone around it is.</summary>
        private static bool NearDeepNorth(Vector3 p)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (WorldGenerator.IsDeepnorth(p.x + dx * BiomeMarginMetres, p.z + dz * BiomeMarginMetres))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool NearAshlands(Vector3 p)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (WorldGenerator.IsAshlands(p.x + dx * BiomeMarginMetres, p.z + dz * BiomeMarginMetres))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static int Disc(float r)
        {
            int n = Mathf.CeilToInt(r);
            float r2 = r * r;
            int count = 0;
            for (int y = -n; y <= n; y++)
            {
                for (int x = -n; x <= n; x++)
                {
                    if (x * x + y * y <= r2)
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        private static int Square(float r)
        {
            int n = 2 * Mathf.CeilToInt(r) + 1;
            return n * n;
        }

        /// <summary>From the HandleRoutedRPC prefix, for a client's routed "DestroyZDO": a vanilla client only ever destroys
        /// a compiler when its zone has TWO (TerrainComp.Awake removes the duplicate, TerrainComp.cs:55-62); the sole
        /// compiler of a zone is every edit that zone has, and destroying it is the cheapest wipe there is
        /// (RPC_DestroyZDO has no owner check, ZDOMan.cs:1019-1027). Such ids are removed from the batch inside
        /// <c>data.m_parameters</c> - the routed data itself, before the handler takes its copy of it and before
        /// RouteRPC broadcasts it to every other client (ZRoutedRpc.cs:175-187) - the compiler's revision is bumped and it
        /// is force-sent to everyone (the sender already dropped its copy), and the sender is stopped.</summary>
        public static void FilterDestroy(ZRoutedRpc.RoutedRPCData data)
        {
            if (!IsEnabled || data?.m_parameters == null || ZDOMan.instance == null || ZNet.instance == null)
            {
                return;
            }
            long sender = _routedSender != 0L ? _routedSender : data.m_senderPeerID;
            ZNetPeer? peer = sender != 0L ? ZNet.instance.GetPeer(sender) : null;
            if (peer == null)
            {
                return; // the server's own destroy (ZDOMan.DestroyZDO routes through here too)
            }
            ZPackage outer = data.m_parameters;
            int outerPos = outer.GetPos();
            List<ZDOID> keep = new List<ZDOID>();
            List<ZDO>? refused = null;
            int compilerChecks = 0;
            try
            {
                outer.SetPos(0);
                ZPackage inner = outer.ReadPackage();
                int count = inner.ReadInt();
                for (int i = 0; i < count; i++)
                {
                    ZDOID id = inner.ReadZDOID();
                    ZDO? zdo = ZDOMan.instance.GetZDO(id);
                    if (zdo != null && zdo.m_prefab == TerrainCompilerPrefabHash && (++compilerChecks > MaxCompilerDestroysPerBatch || IsSoleCompiler(zdo)))
                    {
                        (refused ??= new List<ZDO>()).Add(zdo);
                        continue;
                    }
                    keep.Add(id);
                }
            }
            catch
            {
                outer.SetPos(outerPos);
                return;
            }
            outer.SetPos(outerPos);
            if (refused == null)
            {
                return;
            }
            Vector3 at = refused[0].GetPosition();
            Vector2s zone = ZoneSystem.GetZone(at);
            string what = refused.Count == 1
                ? $"asked the server to destroy the zone's terrain data ({refused[0].m_uid})"
                : $"asked the server to destroy the terrain data of {refused.Count} zones";
            if (IsExempt(peer, what, zone, at))
            {
                return; // an admin's client did it on purpose
            }
            ZPackage filtered = new ZPackage();
            filtered.Write(keep.Count);
            for (int i = 0; i < keep.Count; i++)
            {
                filtered.Write(keep[i]);
            }
            outer.Clear();
            outer.Write(filtered);
            outer.SetPos(0);
            for (int i = 0; i < refused.Count; i++)
            {
                ZDO zdo = refused[i];
                zdo.DataRevision = zdo.DataRevision > uint.MaxValue - 8192u ? uint.MaxValue : zdo.DataRevision + 1u; // newer than any peer's record, so the force-send is not dropped
                ZDOMan.instance.ForceSendZDO(zdo.m_uid);                                                          // the sender's copy is gone
            }
            StopWithoutRevert(peer, zone, at, what);
        }

        private static bool IsSoleCompiler(ZDO zdo)
        {
            ZdoSpatialQuery.FindNear(zdo.GetPosition(), 2f, _zdoScratch);
            for (int i = 0; i < _zdoScratch.Count; i++)
            {
                ZDO other = _zdoScratch[i];
                if (other != null && other != zdo && other.IsValid() && other.m_prefab == TerrainCompilerPrefabHash)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Wired into the shared ZDO.SetOwner prefix: a compiler the server just took back stays the server's
        /// until the hold matures, whoever vanilla's ReleaseNearbyZDOS would give it to.</summary>
        public static bool ShouldBlockOwnerChange(ZDO zdo, long newOwner)
        {
            if (_holds.Count == 0 || zdo == null || newOwner == ZDOMan.GetSessionID())
            {
                return false;
            }
            return _holds.TryGetValue(zdo.m_uid, out float until) && Time.time < until && zdo.GetOwner() == ZDOMan.GetSessionID();
        }

        /// <summary>Called from the Deserialize postfix for every ZDO the server knew as a compiler before the packet, or that
        /// the packet made one. <paramref name="before"/> is the TCData array the server held (null: none), <paramref name="after"/>
        /// the one now stored. Never throws out: an exception here would abort the rest of the client's packet.</summary>
        public static void OnCompilerWrite(ZDO zdo, bool wasCompiler, byte[]? before, byte[]? after)
        {
            try
            {
                Judge(zdo, wasCompiler, before, after);
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[TerrainGuard] error judging a terrain write at {zdo?.GetPosition():F0}: {ex}");
            }
        }

        private static void Judge(ZDO zdo, bool wasCompiler, byte[]? before, byte[]? after)
        {
            if (!IsEnabled || zdo == null || ZDOMan.instance == null)
            {
                return;
            }
            ZNetPeer? sender = _packetSender;
            if (sender == null)
            {
                return;
            }
            if (ZDOMan.instance.m_deadZDOs.ContainsKey(zdo.m_uid))
            {
                return; // RPC_ZDOData re-destroys a resurrected ZDO right after this (ZDOMan.cs:1199-1203)
            }

            float now = Time.time;
            Vector3 at = zdo.GetPosition();
            Vector2s zone = ZoneSystem.GetZone(at);
            bool nowCompiler = zdo.m_prefab == TerrainCompilerPrefabHash;

            if (wasCompiler && !nowCompiler)
            {
                // The packet re-labelled the compiler. Every loaded TerrainComp still applies its data by revision, so
                // this is a bulk write wearing a disguise: restore the prefab with the previous ground.
                string what = "compiler ZDO re-labelled as another prefab";
                if (!IsExempt(sender, what, zone, at))
                {
                    Stop(sender, zdo, zone, at, before, what, restorePrefab: true, offenderOwnsIt: true);
                }
                return;
            }
            if (!zdo.Persistent)
            {
                zdo.Persistent = true; // a non-persistent compiler is dropped with its peer (ZDOMan.RemoveOrphanNonPersistentZDOS) - vanilla never sends one
            }
            if (after == null)
            {
                return; // a compiler with no data yet (nothing to judge) - or its data removed, which no vanilla path does
            }
            if (ReferenceEquals(before, after))
            {
                return;
            }

            if (!TryDecode(after, _after, out string afterError))
            {
                string what = $"unreadable terrain data ({afterError}) - no client can load it";
                if (!IsExempt(sender, what, zone, at))
                {
                    Stop(sender, zdo, zone, at, before, what, restorePrefab: false, offenderOwnsIt: true);
                }
                return;
            }
            bool haveBefore = before != null;
            if (haveBefore && !TryDecode(before!, _before, out string beforeError))
            {
                // The server's own copy is unreadable (stored before this build) - this write is the repair.
                if (_repairedOnce.Add(zdo.m_uid))
                {
                    WonderlandDebug.LogWarning($"[TerrainGuard] the stored terrain data at zone {zone} {at:F0} did not decode ({beforeError}); accepted {Describe(sender)}'s write as the repair, not judged.");
                }
                return;
            }
            Decoded? previous = haveBefore ? _before : null;

            // Forwarded tool ops: every placer noted on this compiler since its last write is credited that op's own
            // marks (from the op prefab's settings) and one op; the writer is judged on what is left. Consumed on
            // every write, judged or not, so nothing stale piles up.
            _placerScratch.Clear();
            _placerMarksScratch.Clear();
            int credited = 0;
            if (_foreignOps.TryGetValue(zdo.m_uid, out List<ForeignOp> foreign))
            {
                for (int i = 0; i < foreign.Count; i++)
                {
                    if (now - foreign[i].At <= ForeignOpSeconds && foreign[i].Sender != sender.m_uid)
                    {
                        _placerScratch.Add(foreign[i].Sender);
                        _placerMarksScratch.Add(foreign[i].Marks);
                        credited += foreign[i].Marks;
                    }
                }
                _foreignOps.Remove(zdo.m_uid);
            }

            int changed = CountChanges(previous, _after, out int heightChanged);
            if (changed == 0)
            {
                return; // a re-encode, an alpha-only rewrite, or paint noise below a texture step
            }

            // IsDeepnorth is a radial cut through the world (WorldGenerator.cs:773-777): a boundary zone can hold a hearth
            // whose r10 snow op is legitimate, so the op's own point decides too - bounded to the zone it can honestly be in.
            Vector3 opPoint = _after.LastOpPoint;
            bool opPointInZone = Mathf.Abs(opPoint.x - at.x) <= ZoneHalfExtent && Mathf.Abs(opPoint.z - at.z) <= ZoneHalfExtent;
            bool deepNorth = NearDeepNorth(at) || (opPointInZone && NearDeepNorth(opPoint));
            int marksPerOp = deepNorth ? MarksPerOpDeepNorth : MarksPerOp;
            float maxRadius = deepNorth ? MaxOpRadiusDeepNorth : MaxOpRadius;
            // In the Deep North a stalled owner with lit hearths bundles dozens of 441-vertex melts into one write, so the
            // absolute cap there is a whole zone; the op check and the height ceiling per minute carry the weight instead.
            int absoluteCap = deepNorth ? DeepNorthWriteCap : (WonderlandConfig.TerrainGuardMaxVerticesPerWrite?.Value ?? 1500);
            int opsDelta = Mathf.Clamp(_after.Operations - (previous?.Operations ?? 0), 0, MaxOpsPerWriteScaling);

            int placers = _placerScratch.Count;
            int ownOps = Mathf.Max(0, opsDelta - placers);
            int ownMarks = Mathf.Max(0, changed - credited);
            // One op of slack: vanilla's ownership hand-over race can un-modify one op's vertices while recording one
            // (TERRAIN-EDIT-DEFENCE-FACTS 7.8), so a write may carry one more op's marks than it counted.
            int allowance = Mathf.Min(absoluteCap, Mathf.Max((ownOps + 1) * marksPerOp, ZeroOpFloor));

            string? perWrite = null;
            if (_after.LastOpRadius > maxRadius + 0.01f)
            {
                perWrite = $"op radius {_after.LastOpRadius:0.#} m (vanilla tops out at {maxRadius:0})";
            }
            else if (ownMarks > absoluteCap)
            {
                perWrite = $"{ownMarks} vertices in one write (limit {absoluteCap})";
            }
            else if (ownMarks > allowance)
            {
                perWrite = ownOps == 0
                    ? $"{ownMarks} vertices rewritten with no op recorded (direct write)"
                    : $"{ownMarks} vertices for {ownOps} op(s) (vanilla marks at most {marksPerOp} per op)";
            }

            // Per-minute accounting for the placers first (their spam, their bill), then the writer.
            for (int i = 0; i < placers; i++)
            {
                ZNetPeer? placer = ZNet.instance!.GetPeer(_placerScratch[i]);
                if (placer == null)
                {
                    continue;
                }
                string? perMinute = Account(placer, Mathf.Min(_placerMarksScratch[i], changed), 0, 1, zone, deepNorth, now);
                if (perMinute != null && !IsExempt(placer, perMinute, zone, at))
                {
                    Stop(placer, zdo, zone, at, before, perMinute, restorePrefab: false, offenderOwnsIt: false);
                    return;
                }
            }
            string? writerMinute = Account(sender, ownMarks, Mathf.Min(heightChanged, ownMarks), ownOps, zone, deepNorth, now);
            string? reason = perWrite ?? writerMinute;
            if (reason == null)
            {
                return;
            }
            if (IsExempt(sender, reason, zone, at))
            {
                return;
            }
            Stop(sender, zdo, zone, at, before, reason, restorePrefab: false, offenderOwnsIt: true);
        }

        /// <summary>Adds a write to the peer's rolling window; returns the first ceiling it crosses, or null.</summary>
        private static string? Account(ZNetPeer peer, int marks, int heightMarks, int ops, Vector2s zone, bool deepNorth, float now)
        {
            PeerWindow window = WindowFor(peer.m_uid);
            Trim(window, now);
            if (marks > 0 || ops > 0)
            {
                window.Writes.Enqueue(new WriteRecord(now, marks, heightMarks, ops, zone));
            }
            int totalMarks = 0;
            int totalHeight = 0;
            int totalOps = 0;
            _zoneScratch.Clear();
            foreach (WriteRecord record in window.Writes)
            {
                totalMarks += record.Marks;
                totalHeight += record.HeightMarks;
                totalOps += record.Ops;
                _zoneScratch.Add(record.Zone);
            }
            int zones = _zoneScratch.Count;
            int maxZones = WonderlandConfig.TerrainGuardMaxZonesPerMinute?.Value ?? 30;
            int maxMarks = WonderlandConfig.TerrainGuardMaxVerticesPerMinute?.Value ?? 15000;
            if (deepNorth)
            {
                // The world itself paints the Deep North faster than any ceiling could sit above (a lit hearth melts a
                // 441-vertex square five times a second on every client that has it, snow_walk fires every quarter
                // metre) - all of it paint. Heights are what a bulk edit needs, and no world op moves more than 13.
                if (totalHeight > maxMarks)
                {
                    return $"{totalHeight} height vertices in the last minute (limit {maxMarks})";
                }
            }
            else
            {
                int maxOps = WonderlandConfig.TerrainGuardMaxOpsPerMinute?.Value ?? 600;
                if (totalMarks > maxMarks)
                {
                    return $"{totalMarks} vertices in the last minute (limit {maxMarks})";
                }
                if (totalOps > maxOps)
                {
                    return $"{totalOps} terrain ops in the last minute (limit {maxOps})";
                }
            }
            if (zones > maxZones)
            {
                return $"{zones} zones edited in the last minute (limit {maxZones})";
            }
            return null;
        }

        private static bool IsExempt(ZNetPeer peer, string what, Vector2s zone, Vector3 at)
        {
            if (WonderlandConfig.TerrainGuardAdminBypass?.Value == false || !IsAdminPeer(peer))
            {
                return false;
            }
            // Admin tooling is allowed in full; the write stands and is the new known-good ground.
            if (WonderlandConfig.TerrainGuardLogAdminEdits?.Value != false)
            {
                WonderlandDebug.LogInfo($"[TerrainGuard] admin {Describe(peer)}: {what} at zone {zone} {at:F0} - admin bypass, accepted.");
            }
            return true;
        }

        /// <summary>The write is stopped: undone (TerrainGuardRevert), flagged, and the peer kicked (TerrainGuardKick).</summary>
        private static void Stop(ZNetPeer peer, ZDO zdo, Vector2s zone, Vector3 at, byte[]? before, string what, bool restorePrefab, bool offenderOwnsIt)
        {
            float now = Time.time;
            PeerWindow window = WindowFor(peer.m_uid);
            bool revert = WonderlandConfig.TerrainGuardRevert?.Value != false;
            if (revert)
            {
                Revert(zdo, before, restorePrefab, offenderOwnsIt);
            }
            if (now - window.LastFlagAt < RepeatFlagCooldownSeconds)
            {
                // Same offender within the cooldown - a WEC command writes one zone after another in the same packet, a
                // kick is already on its way - so each further write is undone with one (throttled) line, not re-flagged
                // and re-kicked.
                if (now - window.LastLogAt >= LogThrottleSeconds)
                {
                    window.LastLogAt = now;
                    WonderlandDebug.LogInfo($"[TerrainGuard] {Describe(peer)}: {what} at zone {zone} {at:F0} - {(revert ? "also undone" : "also flagged")} ({now - window.LastFlagAt:0.0} s after the last flag).");
                }
                return;
            }
            window.LastFlagAt = now;
            window.LastLogAt = now;
            window.Writes.Clear(); // judged fresh from here; a kicked peer's window goes with the peer anyway
            _stoppedThisSession++;

            bool kick = WonderlandConfig.TerrainGuardKick?.Value != false;
            string reason = $"bulk terrain edit: {what} at zone {zone} {at:F0}" + (revert ? ", ground restored" : "");
            ModEnforcement.KickClient(peer.m_rpc, peer, reason,
                WonderlandConfig.TerrainGuardKickMessage?.Value ?? "Bulk terrain editing is not allowed on this server.",
                "TerrainGuard", "Bulk terrain edit stopped", honourAdminBypass: false, kickEnabled: kick,
                noticeSeconds: ModEnforcement.GuardKickNoticeSeconds, kickedStatus: true);
            if (!kick)
            {
                // Not kicked, but their ground just snapped back (or the op vanished): say why, once per flag cooldown.
                string notice = WonderlandConfig.TerrainGuardKickMessage?.Value ?? "Bulk terrain editing is not allowed on this server.";
                PlayerNotice.Send(peer, notice, notice);
            }
            NotifyDiscord(peer, what, at, kick);
        }

        /// <summary>A stop with nothing to revert (an op that was never forwarded, a destroy that was never applied).</summary>
        private static void StopWithoutRevert(ZNetPeer peer, Vector2s zone, Vector3 at, string what)
        {
            float now = Time.time;
            PeerWindow window = WindowFor(peer.m_uid);
            if (now - window.LastFlagAt < RepeatFlagCooldownSeconds)
            {
                if (now - window.LastLogAt >= LogThrottleSeconds)
                {
                    window.LastLogAt = now;
                    WonderlandDebug.LogInfo($"[TerrainGuard] {Describe(peer)}: {what} at zone {zone} {at:F0} - also dropped ({now - window.LastFlagAt:0.0} s after the last flag).");
                }
                return;
            }
            window.LastFlagAt = now;
            window.LastLogAt = now;
            window.Writes.Clear();
            _stoppedThisSession++;
            bool kick = WonderlandConfig.TerrainGuardKick?.Value != false;
            ModEnforcement.KickClient(peer.m_rpc, peer, $"bulk terrain edit: {what} at zone {zone} {at:F0}, dropped",
                WonderlandConfig.TerrainGuardKickMessage?.Value ?? "Bulk terrain editing is not allowed on this server.",
                "TerrainGuard", "Bulk terrain edit stopped", honourAdminBypass: false, kickEnabled: kick,
                noticeSeconds: ModEnforcement.GuardKickNoticeSeconds, kickedStatus: true);
            if (!kick)
            {
                // Not kicked, but their ground just snapped back (or the op vanished): say why, once per flag cooldown.
                string notice = WonderlandConfig.TerrainGuardKickMessage?.Value ?? "Bulk terrain editing is not allowed on this server.";
                PlayerNotice.Send(peer, notice, notice);
            }
            NotifyDiscord(peer, what, at, kick);
        }

        private static void Revert(ZDO zdo, byte[]? before, bool restorePrefab, bool offenderOwnsIt)
        {
            if (ZDOMan.instance == null || !zdo.IsValid())
            {
                return;
            }
            long session = ZDOMan.GetSessionID();
            long owner = zdo.GetOwner();
            zdo.SetOwner(session);
            if (restorePrefab)
            {
                zdo.SetPrefab(TerrainCompilerPrefabHash);
            }
            zdo.Persistent = true;
            byte[] restore = before != null && TryDecode(before, _before, out _) ? before : EmptyTcData();
            zdo.Set(ZDOVars.s_TCData, restore);
            zdo.DataRevision = zdo.DataRevision > uint.MaxValue - 8192u ? uint.MaxValue : zdo.DataRevision + 4096u;
            if (offenderOwnsIt || owner == 0L || owner == session || !ShipAttachment.IsConnectedPeer(owner))
            {
                _holds[zdo.m_uid] = Time.time + HoldSeconds;
            }
            else
            {
                zdo.SetOwner(owner); // an innocent owner was writing a placer's ops; it keeps its zone without a pause
            }
            ZDOMan.instance.ForceSendZDO(zdo.m_uid);
        }

        /// <summary>A compiler with nothing modified, in the exact layout TerrainComp.Save writes (1.0.31 TerrainComp.cs:189-218):
        /// version 2 and the Deep North snow-regrowth timer last, stamped with the current world time so a restored Deep North
        /// zone does not regrow its snow all at once on the next 60 s check (CheckSnow, TerrainComp.cs:359-383).</summary>
        private static byte[] EmptyTcData()
        {
            ZPackage pkg = new ZPackage();
            pkg.Write(TcDataVersion);
            pkg.Write(0);
            pkg.Write(Vector3.zero);
            pkg.Write(0f);
            pkg.Write(ZoneVertices);
            for (int i = 0; i < ZoneVertices; i++)
            {
                pkg.Write(false);
            }
            pkg.Write(ZoneVertices);
            for (int j = 0; j < ZoneVertices; j++)
            {
                pkg.Write(false);
            }
            pkg.Write(ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0.0);
            return Utils.Compress(pkg.GetArray());
        }

        /// <summary>Decodes a TCData blob the way TerrainComp.Load reads it (1.0.31 TerrainComp.cs:247-300), with a hard
        /// ceiling on both the compressed and the inflated size so a crafted blob cannot balloon on the server. Version 2
        /// (Valheim 1.0.30+, every vanilla write) ends with a double, the Deep North snow-regrowth timer; Load reads it when
        /// the version is 2 or more and ignores anything after it, so this does the same: bytes past the known layout are
        /// noted once and the write is judged on its heights and paint, which are all any client applies. Before 1.12.5 the
        /// timer read as "8 trailing bytes" and every vanilla terrain edit was refused.</summary>
        private static bool TryDecode(byte[] bytes, Decoded into, out string error)
        {
            error = "";
            if (bytes.Length > MaxCompressedBytes)
            {
                error = $"{bytes.Length} compressed bytes";
                return false;
            }
            byte[]? raw;
            try
            {
                raw = Inflate(bytes, out error);
                if (raw == null)
                {
                    return false;
                }
            }
            catch (Exception ex)
            {
                error = "not gzip (" + ex.GetType().Name + ")";
                return false;
            }
            try
            {
                ZPackage pkg = new ZPackage(raw);
                int version = pkg.ReadInt(); // never gate on it: Load accepts any version, it only decides whether the snow timer follows
                into.Operations = pkg.ReadInt();
                into.LastOpPoint = pkg.ReadVector3();
                into.LastOpRadius = pkg.ReadSingle();
                int n = pkg.ReadInt();
                if (n != ZoneVertices)
                {
                    error = $"height count {n}";
                    return false;
                }
                into.Ensure(n, ZoneVertices);
                into.HeightCount = n;
                for (int i = 0; i < n; i++)
                {
                    bool modified = pkg.ReadBool();
                    into.Modified[i] = modified;
                    if (modified)
                    {
                        into.Level[i] = pkg.ReadSingle();
                        into.Smooth[i] = pkg.ReadSingle();
                    }
                    else
                    {
                        into.Level[i] = 0f;
                        into.Smooth[i] = 0f;
                    }
                }
                int m = pkg.ReadInt();
                if (m != ZoneVertices && m != LegacyPaintVertices)
                {
                    error = $"paint count {m}";
                    return false;
                }
                into.PaintCount = m;
                for (int j = 0; j < m; j++)
                {
                    bool modified = pkg.ReadBool();
                    into.PaintModified[j] = modified;
                    if (modified)
                    {
                        Color c;
                        c.r = pkg.ReadSingle();
                        c.g = pkg.ReadSingle();
                        c.b = pkg.ReadSingle();
                        c.a = pkg.ReadSingle();
                        into.Paint[j] = c;
                    }
                    else
                    {
                        into.Paint[j] = default;
                    }
                }
                if (version >= 2)
                {
                    pkg.ReadDouble(); // m_lastSnowTimerIncrement; missing = a short buffer, which Load throws on too (caught below)
                }
                int extra = raw.Length - pkg.GetPos();
                if (extra > 0 && _tailNoted.Add(((long)version << 32) | (uint)extra))
                {
                    WonderlandDebug.LogWarning($"[TerrainGuard] terrain data version {version} carries {extra} byte(s) past the layout this build knows; " +
                        "the game ignores them, so the edit is judged on its heights and paint. If this follows a game update, check TerrainComp.Save for a format change.");
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "truncated (" + ex.GetType().Name + ")";
                return false;
            }
        }

        private static byte[]? Inflate(byte[] bytes, out string error)
        {
            error = "";
            using MemoryStream input = new MemoryStream(bytes);
            using GZipStream gzip = new GZipStream(input, CompressionMode.Decompress);
            using MemoryStream output = new MemoryStream(Math.Min(bytes.Length * 8, MaxRawBytes));
            int total = 0;
            int read;
            while ((read = gzip.Read(_inflateBuffer, 0, _inflateBuffer.Length)) > 0)
            {
                total += read;
                if (total > MaxRawBytes)
                {
                    error = $"inflates past {MaxRawBytes} bytes";
                    return null;
                }
                output.Write(_inflateBuffer, 0, read);
            }
            return output.ToArray();
        }

        /// <summary>Vertices whose modification state or value differs between the two copies. A null
        /// <paramref name="before"/> is a compiler with nothing modified. Paint compares RGB only, one texture step or more.</summary>
        private static int CountChanges(Decoded? before, Decoded after, out int heightChanged)
        {
            int changed = 0;
            for (int i = 0; i < after.HeightCount; i++)
            {
                bool wasModified = before != null && before.Modified[i];
                bool isModified = after.Modified[i];
                if (wasModified != isModified)
                {
                    changed++;
                }
                else if (isModified && before != null
                    && (Mathf.Abs(after.Level[i] - before.Level[i]) > HeightEpsilon || Mathf.Abs(after.Smooth[i] - before.Smooth[i]) > HeightEpsilon))
                {
                    changed++;
                }
            }
            heightChanged = changed;
            if (before != null && before.PaintCount != after.PaintCount)
            {
                // A paint array of a different size is TerrainComp.Load's legacy conversion (an old 64x64 mask
                // re-indexed to 65x65, TerrainComp.cs:218-253) being saved back, not an edit: every index moves.
                // Heights are still judged; the paint half of this one write is not.
                return changed;
            }
            for (int j = 0; j < after.PaintCount; j++)
            {
                bool wasModified = before != null && before.PaintModified[j];
                bool isModified = after.PaintModified[j];
                if (wasModified != isModified)
                {
                    changed++;
                }
                else if (isModified && before != null && !SameRgb(after.Paint[j], before.Paint[j]))
                {
                    changed++;
                }
            }
            return changed;
        }

        private static bool SameRgb(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) <= PaintEpsilon && Mathf.Abs(a.g - b.g) <= PaintEpsilon && Mathf.Abs(a.b - b.b) <= PaintEpsilon;
        }

        private static PeerWindow WindowFor(long peerUid)
        {
            if (!_windows.TryGetValue(peerUid, out PeerWindow window))
            {
                window = new PeerWindow();
                _windows[peerUid] = window;
            }
            return window;
        }

        private static void Trim(PeerWindow window, float now)
        {
            while (window.Writes.Count > 0 && now - window.Writes.Peek().Time > WindowSeconds)
            {
                window.Writes.Dequeue();
            }
        }

        /// <summary>Adminlist check on the socket host name (a bare Steam64 on a Steam socket, the platform-prefixed id on
        /// PlayFab), the same test every other guard uses - never ZDOID.UserID (PLAYER-IDENTITY-FACTS section 2). Goes
        /// through ZNet.IsAdmin so Server Devcommands' own admin override is honoured.</summary>
        private static bool IsAdminPeer(ZNetPeer peer)
        {
            string host = peer.m_socket?.GetHostName() ?? "";
            return !string.IsNullOrEmpty(host) && ZNet.instance != null && ZNet.instance.IsAdmin(host);
        }

        private static string Describe(ZNetPeer peer)
        {
            string host = peer.m_socket?.GetHostName() ?? "?";
            string name = string.IsNullOrEmpty(peer.m_playerName) ? host : peer.m_playerName;
            return $"{name} ({host})";
        }

        private static void NotifyDiscord(ZNetPeer peer, string what, Vector3 at, bool kicked)
        {
            if (WonderlandConfig.TerrainGuardDiscordNotify?.Value != true || WonderlandConfig.DiscordNotifyEnabled?.Value == false || !DiscordWebhook.IsConfigured())
            {
                return;
            }
            string template = WonderlandConfig.TerrainGuardDiscordTemplate?.Value ?? "";
            if (string.IsNullOrWhiteSpace(template))
            {
                return;
            }
            string name = string.IsNullOrEmpty(peer.m_playerName) ? "unknown" : peer.m_playerName;
            string line = template
                .Replace("{player}", name)
                .Replace("{platform}", PeerPlatform.Label(peer))
                .Replace("{what}", what)
                .Replace("{x}", Mathf.RoundToInt(at.x).ToString())
                .Replace("{z}", Mathf.RoundToInt(at.z).ToString())
                .Replace("{action}", kicked ? "kicked" : "flagged");
            DiscordWebhook.Send(line);
        }
    }
}
