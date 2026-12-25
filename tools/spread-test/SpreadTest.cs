// SpreadTest (Wonderland 1.13.2): the repair pass and the harvest sweep are spread over frames, and nothing is lost by it.
// A headless server, three stand-in players on sockets that hold the server up SendMs per routed message, so that a repaired piece
// costs what it costs on the live server (Scoop, 2026-12-23: 182 pieces, three players, 334 to 759 ms = 2 to 4 ms a piece).
// The "before" is that live log (the owner's word); this rig only runs the new build.
//   R  182 worn pieces near the players    M  one hit again and one destroyed in mid-pass    B  600 at once    H  40 flax and a chest
//   S  (1.13.3) the Moder buff at a ship's wheel and the nearby search behind it. SPREAD_ONLY=S runs that part alone, for before and after.
// Prints "SPREAD PASS|FAIL <check>" and "SPREAD DONE n of m". Not shown here: what a real client draws, and the real network.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("wubarrk.wonderland.spreadtest", "SpreadTest", "1.0.0")]
public class SpreadTest : BaseUnityPlugin
{
    private const double SendMs = 0.5;          // 1 RPC_Repair + 3 RPC_HealthChanged a piece = 2 ms
    private const double FrameLimitMs = 25;     // what the mod may take of one frame here: its budget, one repair or plant, and slack
    private static readonly long[] Uids = { 900000001L, 900000002L, 900000003L };
    private static readonly Dictionary<(ZDOID, int), int> Sent = new Dictionary<(ZDOID, int), int>();
    private static readonly int Routed = "RoutedRPC".GetStableHashCode(), RepairRpc = "RPC_Repair".GetStableHashCode(),
        HealthRpc = "RPC_HealthChanged".GetStableHashCode(), PickedRpc = "RPC_SetPicked".GetStableHashCode();
    private int _passed, _run;
    private Vector3 _base;
    private float _max;

    private void Check(string what, bool ok, string detail = "")
    {
        _run++; if (ok) _passed++;
        Logger.LogMessage($"SPREAD {(ok ? "PASS" : "FAIL")} {what}{(detail == "" ? "" : ": " + detail)}");
    }

    private void Awake() => StartCoroutine(Run());

    // Wonderland's own per-subsystem stopwatch, the same numbers TickProfiler prints on the live server.
    private static Dictionary<string, double> ModMs;
    private static double Longest(string subsystem) => ModMs.TryGetValue(subsystem, out double ms) ? ms : 0;

    private IEnumerator Run()
    {
        while (ZNet.instance == null || ZDOMan.instance == null || ZNetScene.instance == null || ObjectDB.instance == null || ZoneSystem.instance == null ||
               !ZoneSystem.instance.LocationsGenerated) yield return new WaitForSeconds(1f);
        yield return new WaitForSeconds(10f);
        ModMs = (Dictionary<string, double>)AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Wonderland.Core.TickProfiler")).First(t => t != null)
            .GetField("_windowMaxMs", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        _base = ZoneSystem.GetZonePos(new Vector2s(12, 12)) + Vector3.up * 40f;
        for (int i = 0; i < Uids.Length; i++) AddPlayer(Uids[i], "Tester" + i, _base + new Vector3(i * 3f, 0f, 0f));
        _max = ZNetScene.instance.GetPrefab("woodwall").GetComponent<WearNTear>().m_health;

        yield return Boat();
        if (Environment.GetEnvironmentVariable("SPREAD_ONLY") == "S") { Logger.LogMessage($"SPREAD DONE {_passed} of {_run}"); yield break; }

        // R
        List<ZDO> walls = Walls(182, 0f);
        ZDO ruin = Make("woodwall", _base + new Vector3(-20f, 0f, 0f)); ruin.Set(ZDOVars.s_health, _max * 0.5f);
        ZDO whole = Make("woodwall", _base + new Vector3(-22f, 0f, 0f)); whole.Set(ZDOVars.s_creator, 1L); whole.Set(ZDOVars.s_health, _max);
        uint wholeRevision = whole.DataRevision;
        yield return Watch(walls, 90f);
        Check("R all 182 repaired", walls.All(Full), $"{walls.Count(Full)} in {_frames} frames, {_seconds:0.0} s");
        Check("R spread: few pieces in any one frame", _mostInOne <= 8 && _frames > 20, $"most in one frame {_mostInOne}");
        Check($"R the mod's longest frame under {FrameLimitMs} ms", Longest("WorldGovernor") < FrameLimitMs, $"{Longest("WorldGovernor"):0.0} ms; longest server frame {_longest:0} ms");
        Check("R every piece: 1 repair to its owner, 1 health message to each player", walls.All(w => Count(w.m_uid, RepairRpc) == 1 && Count(w.m_uid, HealthRpc) == 3));
        Check("R a ruin nobody built stays worn", Mathf.Approximately(ruin.GetFloat(ZDOVars.s_health, _max), _max * 0.5f));
        Check("R a whole piece is not written", whole.DataRevision == wholeRevision);

        // M
        Wear(walls);
        ZDO hit = null; ZDOID gone = ZDOID.None;
        yield return Watch(walls, 90f, () =>
        {
            if (hit != null || walls.Count(Full) < 60) return;
            hit = walls.First(Full); hit.Set(ZDOVars.s_health, _max * 0.3f);
            ZDO last = walls.Last(w => !Full(w)); gone = last.m_uid; walls.Remove(last); Destroy(last);
        });
        Check("M a hit and a destroyed piece came in mid-pass", hit != null && !gone.IsNone());
        Check("M the piece hit again is whole after the next pass", hit != null && Full(hit), $"{walls.Count(Full)} of {walls.Count} whole after {_seconds:0.0} s");
        Check("M the destroyed piece is gone", !gone.IsNone() && ZDOMan.instance.GetZDO(gone) == null);

        // B
        foreach (ZDO w in walls) Destroy(w);
        yield return new WaitForSeconds(3f);
        List<ZDO> many = Walls(600, 30f);
        yield return Watch(many, 120f);
        Check("B all 600 repaired", many.All(Full), $"{many.Count(Full)} in {_frames} frames, {_seconds:0.0} s");
        Check("B every one got its messages (1.13.1 stopped at 256)", many.All(w => Count(w.m_uid, HealthRpc) == 3), $"{many.Count(w => Count(w.m_uid, HealthRpc) == 3)} of 600");
        Check($"B the mod's longest frame under {FrameLimitMs} ms", Longest("WorldGovernor") < FrameLimitMs, $"{Longest("WorldGovernor"):0.0} ms");
        foreach (ZDO w in many) Destroy(w);
        yield return new WaitForSeconds(3f);

        yield return Harvest();
        Logger.LogMessage($"SPREAD DONE {_passed} of {_run}");
    }

    private static int _lookups;
    private static void CountLookup() => _lookups++;
    private static readonly int Moder = "GP_Moder".GetStableHashCode(), AddEffect = "RPC_AddStatusEffect".GetStableHashCode();
    private static readonly List<(ZDOID Who, float At)> ModerGrants = new List<(ZDOID, float)>();

    /// <summary>Who got the Moder buff in the next seconds, and how long after now the first one came.</summary>
    private readonly List<ZDOID> _got = new List<ZDOID>(); private float _after;
    private IEnumerator Listen(float seconds)
    {
        ModerGrants.Clear(); float t = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t < seconds) yield return null;
        _got.Clear(); _got.AddRange(ModerGrants.Select(g => g.Who)); _after = ModerGrants.Count > 0 ? ModerGrants[0].At - t : -1f;
    }

    private IEnumerator Boat()
    {
        Assembly mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Wonderland");
        MethodInfo steering = mod.GetType("Wonderland.Core.Data.ShipAttachment", true).GetMethod("IsSteeringShip");
        new Harmony("spreadtest").Patch(steering, prefix: new HarmonyMethod(typeof(SpreadTest), nameof(CountLookup)));
        var near = (Func<Vector3, float, List<ZDO>, List<ZDO>>)Delegate.CreateDelegate(typeof(Func<Vector3, float, List<ZDO>, List<ZDO>>),
            mod.GetType("Wonderland.Core.Data.ZdoSpatialQuery", true).GetMethod("FindNear"));

        // The search: the same objects in the same order as the game's own sector call with the distance filter, over a base of 3,000 pieces.
        var random = new System.Random(23); var pieces = new List<ZDO>();
        Vector3 Somewhere(double reach) => _base + new Vector3((float)((random.NextDouble() - 0.5) * reach), 0f, (float)((random.NextDouble() - 0.5) * reach));
        for (int i = 0; i < 3000; i++) { ZDO w = Make("woodwall", Somewhere(260)); w.Set(ZDOVars.s_creator, 1L); pieces.Add(w); }
        yield return null;
        int same = 0; long found = 0; var buffer = new List<ZDO>();
        for (int i = 0; i < 400; i++)
        {
            Vector3 at = Somewhere(400); float radius = (float)(2 + random.NextDouble() * 150);
            var raw = new List<ZDO>(); int area = Mathf.Max(1, Mathf.CeilToInt(radius / ZoneSystem.c_ZoneSize));
            ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(at), new SimulationDistance(area, 0, classic: true), raw);
            List<ZDO> want = raw.Where(z => z.IsValid() && (z.GetPosition() - at).sqrMagnitude <= radius * radius).ToList(), got = near(at, radius, i % 2 == 0 ? buffer : null);
            if (got.SequenceEqual(want)) same++; found += want.Count;
        }
        Check("S the search finds the same as the game's own, 400 places", same == 400 && found > 10000, $"{same} of 400, {found:N0} objects");
        List<ZDO> first = near(_base, 60f, null), copy = first.ToList(), second = near(_base + new Vector3(50f, 0f, 0f), 90f, null);
        Check("S two answers do not share a list", !ReferenceEquals(first, second) && first.Count > 0 && first.SequenceEqual(copy) && !first.SequenceEqual(second));
        near(_base, 40f, buffer); long m0 = GC.GetTotalMemory(false); int c0 = GC.CollectionCount(0);
        for (int i = 0; i < 200; i++) near(_base, 40f, buffer);
        long made = GC.GetTotalMemory(false) - m0; bool clean = GC.CollectionCount(0) == c0;
        Check("S 200 searches beside the base throw away under 256 KB", clean && made < 262144, $"{made / 1024:N0} KB{(clean ? "" : ", and a collection ran in it")}");
        foreach (ZDO w in pieces) Destroy(w);
        yield return new WaitForSeconds(3f);

        // The buff: three players stand by, one of them takes the wheel.
        ZDOID one = ZNet.instance.m_peers.First(p => p.m_uid == Uids[1]).m_characterID;
        yield return Listen(2f);
        Check("S no ship: nobody gets it", _got.Count == 0);
        ZDO ship = Make("Karve", _base + new Vector3(8f, 0f, 8f));
        yield return Listen(2f);
        Check("S a ship nobody steers: nobody gets it", _got.Count == 0);
        ship.Set(ZDOVars.s_user, Uids[1]); yield return Listen(2f);
        Check("S at the wheel: that player, once, within 0.35 s", _got.Count == 1 && _got[0] == one && _after <= 0.35f, $"{_got.Count} grant(s), after {_after:0.00} s");
        yield return Listen(3f);
        Check("S still at the wheel: not again before its time", _got.Count == 0);
        ship.Set(ZDOVars.s_user, 0L); yield return Listen(2f);
        Check("S let go: nothing more", _got.Count == 0);
        ship.Set(ZDOVars.s_user, Uids[1]); yield return Listen(2f);
        Check("S back at the wheel: again at once", _got.Count == 1 && _got[0] == one && _after <= 0.35f, $"{_got.Count} grant(s), after {_after:0.00} s");
        ship.Set(ZDOVars.s_user, Uids[2]); yield return Listen(2f);
        Check("S another takes over: that one gets it", _got.Count == 1 && _got[0] == ZNet.instance.m_peers.First(p => p.m_uid == Uids[2]).m_characterID && _after <= 0.35f, $"after {_after:0.00} s");
        _lookups = 0; int frames = Time.frameCount; yield return Listen(5f); frames = Time.frameCount - frames;
        Check("S three players for 5 s: at most 66 look-ups, not one a frame each", _lookups >= 30 && _lookups <= 66, $"{_lookups} in {frames} frames");
        Destroy(ship); yield return new WaitForSeconds(2f);
    }

    private IEnumerator Harvest()
    {
        Vector3 field = _base + new Vector3(6f, 0f, 10f);
        var plants = new List<ZDO>();
        for (int x = -4; x <= 4; x++) for (int z = -4; z <= 4; z++)
            if (plants.Count < 41 && new Vector2(x, z).magnitude * 0.9f < 4.2f) plants.Add(Make("Pickable_Flax", field + new Vector3(x * 0.9f, 0f, z * 0.9f)));
        ZDO picked = plants.OrderBy(p => (p.GetPosition() - field).sqrMagnitude).First();
        plants.Remove(picked);
        ZDO chest = Make("piece_chest_wood", field + new Vector3(0f, 0f, 6f)); chest.Set(ZDOVars.s_creator, 1L);
        var inventory = new Inventory("spread", null, 5, 2);
        inventory.AddItem(ObjectDB.instance.GetItemPrefab("Flax"), 1);
        var pkg = new ZPackage(); inventory.Save(pkg); chest.Set(ZDOVars.s_items, pkg.GetArray());
        Pickable template = ZNetScene.instance.GetPrefab("Pickable_Flax").GetComponent<Pickable>();
        int each = Mathf.Max(template.m_minAmountScaled, Game.instance.ScaleDrops(template.m_itemPrefab, template.m_amount));
        yield return new WaitForSeconds(3f);

        ModMs.Clear(); Sent.Clear();
        var data = new ZRoutedRpc.RoutedRPCData { m_senderPeerID = Uids[0], m_targetZDO = picked.m_uid, m_methodHash = PickedRpc };
        data.m_parameters.Write(true); data.m_parameters.SetPos(0);
        List<ZDOID> ids = plants.Select(p => p.m_uid).ToList();
        ZRoutedRpc.instance.HandleRoutedRPC(data);
        Destroy(picked);
        float start = Time.realtimeSinceStartup, all = -1f; int before = ids.Count, most = 0;
        while (Time.realtimeSinceStartup - start < 20f)
        {
            yield return null;
            int left = ids.Count(id => Count(id, PickedRpc) == 0);
            most = Math.Max(most, before - left); before = left;
            if (left == 0 && all < 0f) all = Time.realtimeSinceStartup - start;
        }
        Check($"H all {ids.Count} other plants harvested", before == 0 && ids.All(id => ZDOMan.instance.GetZDO(id) == null), $"after {all:0.0} s, most in one frame {most}");
        Check("H each plant once", ids.All(id => Count(id, PickedRpc) == 3));
        var near = new List<ZDO>();
        ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(field), new SimulationDistance(1, 0, classic: true), near);
        int ground = near.Where(z => z.IsValid() && z.GetPrefab() == "Flax".GetStableHashCode()).Sum(z => z.GetInt(ZDOVars.s_stack, 1));
        inventory = new Inventory("spread", null, 5, 2); inventory.Load(new ZPackage(chest.GetByteArray(ZDOVars.s_items)));
        int inChest = inventory.GetAllItems().Sum(i => i.m_stack), want = ids.Count * each + 1;
        Check("H not one flax lost or doubled", ground + inChest == want, $"{inChest} in the chest + {ground} on the ground, want {want}");
        Check("H the chest filled", inChest > 1, $"{inChest}");
        Check($"H the mod's longest frame under {FrameLimitMs + 10} ms", Longest("ItemFlow") < FrameLimitMs + 10, $"{Longest("ItemFlow"):0.0} ms");
    }

    private int _frames, _mostInOne; private float _seconds, _longest;
    /// <summary>Until every piece is whole again (or the time is up): in how many frames, and how many at once.</summary>
    private IEnumerator Watch(List<ZDO> pieces, float limit, Action eachFrame = null)
    {
        ModMs.Clear(); Sent.Clear(); _frames = _mostInOne = 0; _longest = 0f; _seconds = 0f;
        int before = pieces.Count(Full); float first = -1f, start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < limit)
        {
            yield return null;
            int now = pieces.Count(Full);
            if (now > before) { if (first < 0f) first = Time.realtimeSinceStartup; _frames++; _mostInOne = Math.Max(_mostInOne, now - before); }
            if (first >= 0f) _longest = Math.Max(_longest, Time.unscaledDeltaTime * 1000f);
            eachFrame?.Invoke();
            before = pieces.Count(Full);
            if (before == pieces.Count) break;
        }
        _seconds = first < 0f ? 0f : Time.realtimeSinceStartup - first;
        yield return null; yield return null;
    }

    private bool Full(ZDO z) => z.GetFloat(ZDOVars.s_health, _max) >= _max - 0.01f;
    private void Wear(List<ZDO> pieces) { foreach (ZDO z in pieces) z.Set(ZDOVars.s_health, _max * 0.95f); }   // what a minute of rain does
    private static int Count(ZDOID id, int method) => Sent.TryGetValue((id, method), out int n) ? n : 0;

    private List<ZDO> Walls(int count, float z)
    {
        var walls = new List<ZDO>();
        for (int i = 0; i < count; i++)
        {
            ZDO w = Make("woodwall", _base + new Vector3(i % 30, 0f, z + i / 30));
            w.Set(ZDOVars.s_creator, 1L); walls.Add(w);
        }
        Wear(walls);
        return walls;
    }

    /// <summary>The game only destroys what the caller owns (ZDOMan.DestroyZDO), so the server takes it first.</summary>
    private static void Destroy(ZDO z) { z.SetOwner(ZDOMan.GetSessionID()); ZDOMan.instance.DestroyZDO(z); }

    private static ZDO Make(string prefab, Vector3 pos)
    {
        int hash = prefab.GetStableHashCode();
        ZDO z = ZDOMan.instance.CreateNewZDO(pos, hash);
        z.Persistent = true; z.SetPrefab(hash); z.SetOwner(Uids[0]);
        return z;
    }

    private static void AddPlayer(long uid, string name, Vector3 pos)
    {
        ZDO body = Make("Player", pos); body.Persistent = false; body.SetOwner(uid);
        body.Set(ZDOVars.s_playerID, uid); body.Set(ZDOVars.s_playerName, name);
        var peer = new ZNetPeer(new SlowSocket("Steam_" + (76561190000000000L + uid)), false)
        {
            m_uid = uid, m_playerName = name, m_refPos = pos, m_characterID = body.m_uid, m_simulationDistance = ZNet.instance.GetSyncedSimulationDistance()
        };
        ZNet.instance.m_peers.Add(peer); ZDOMan.instance.AddPeer(peer); ZRoutedRpc.instance.AddPeer(peer);
    }

    /// <summary>Answers the game's ping, counts the routed messages and takes SendMs for each.</summary>
    private sealed class SlowSocket : ISocket
    {
        private readonly string _host; private readonly Queue<ZPackage> _pongs = new Queue<ZPackage>();
        public SlowSocket(string host) { _host = host; }
        public void Send(ZPackage pkg)
        {
            var read = new ZPackage(pkg.GetArray());
            int method = read.ReadInt();
            if (method == 0) { if (read.ReadBool()) { var pong = new ZPackage(); pong.Write(0); pong.Write(false); pong.SetPos(0); _pongs.Enqueue(pong); } return; }
            if (method != Routed) return;
            var data = new ZRoutedRpc.RoutedRPCData(); data.Deserialize(read.ReadPackage());
            if (data.m_methodHash == AddEffect && new ZPackage(data.m_parameters.GetArray()).ReadInt() == Moder) ModerGrants.Add((data.m_targetZDO, Time.realtimeSinceStartup));
            var key = (data.m_targetZDO, data.m_methodHash); Sent.TryGetValue(key, out int n); Sent[key] = n + 1;
            if (data.m_methodHash != RepairRpc && data.m_methodHash != HealthRpc && data.m_methodHash != PickedRpc) return;
            var clock = Stopwatch.StartNew(); while (clock.Elapsed.TotalMilliseconds < SendMs) { }
        }
        public ZPackage Recv() => _pongs.Count > 0 ? _pongs.Dequeue() : null;
        public bool GotNewData() => _pongs.Count > 0;
        public bool IsConnected() => true;
        public int GetSendQueueSize() => 0;
        public int GetCurrentSendRate() => 0;
        public bool IsHost() => false;
        public void Dispose() { }
        public void Close() { }
        public string GetEndPointString() => _host;
        public string GetHostName() => _host;
        public void GetAndResetStats(out int totalSent, out int totalRecv) { totalSent = 0; totalRecv = 0; }
        public void GetConnectionQuality(out float localQuality, out float remoteQuality, out int ping, out float outByteSec, out float inByteSec)
        { localQuality = remoteQuality = 1f; ping = 30; outByteSec = inByteSec = 0f; }
        public ISocket Accept() => null;
        public int GetHostPort() => 0;
        public bool Flush() => true;
        public void VersionMatch() { }
    }
}
