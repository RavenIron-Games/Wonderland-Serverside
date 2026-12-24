using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;

namespace Wonderland.Subsystems.WorldGovernor
{
    /// <summary>
    /// No-decay / auto-repair for building pieces: a ZDO-layer correction pass that resets WearNTear
    /// health back to its prefab max, rather than trying to intercept the decay tick itself
    /// (WearNTear.UpdateWear only ever runs on whichever client owns the piece, same client-owned-
    /// simulation constraint as everything else this plan works around). Harmless no-op for
    /// non-decaying pieces (stone/core wood already report health == max) and correct for the wood
    /// pieces that do take weather/support wear.
    ///
    /// Two passes, because a full-map scan on its own is far too slow to keep up with decay:
    ///  - a per-player pass over the only ground decay can happen on (UpdateWear early-outs on
    ///    ZNetScene.OutsideActiveArea, a 1.5-zone Chebyshev box around the owning client), which is
    ///    what actually makes the feature keep up; and
    ///  - a resumable background sweep of the whole sector array, to clear damage that predates the
    ///    feature or happened in a zone nobody has visited since.
    ///
    /// Since 1.13.2 a pass is a coroutine that works SweepBudgetMs per frame. Until then it did everything in one
    /// frame, and in rain that is a lot: vanilla wears every unroofed piece 5% each 60 s (WearNTear.UpdateWear), so
    /// the 60 s pass found the same pieces again every minute, and each repair is several packets to every player.
    /// 182 pieces with three players on were one frame of up to 0.6-0.76 s, every minute (live, 2026-12-23).
    /// The coroutine is stepped from OnUpdate, not by Unity: so TickProfiler still counts it, an error in it is
    /// reported like any other, and it cannot outlive the world it was started in.
    /// </summary>
    public static class StructureUpkeep
    {
        /// <summary>Prefab name hash -> that prefab's BASE WearNTear.m_health (no world-level bonus).</summary>
        private static readonly Dictionary<int, float> _baseHealth = new Dictionary<int, float>();
        private static ZdoSpatialQuery.PrefabSetSweeper _sweep;
        private static float _timer;
        private static IEnumerator? _pass;
        private static IEnumerator? _boatPass;
        private static readonly Stopwatch _clock = new Stopwatch();
        private static long _budgetTicks;
        /// <summary>Populated sectors the background sweep collects between two looks at the clock.</summary>
        private const int SectorsPerStep = 16;

        // Boats: their own loop and rate (section 18, 0.10.11), and it works at sea. Four hull prefabs, so
        // the world sweep is a few dozen chunks per pass, on the frame budget like every other sweep; the
        // near-player pass uses the structure radius, and the pilot is always inside it of their own hull.
        // A hull a client is simulating is repaired through that client (vanilla RPC_Repair - its WearNTear
        // sets full health on the authoritative copy and broadcasts the visual), a hull nobody simulates is
        // written by the server. No steered/velocity gate: up to 0.10.10 that gate (s_user, 0.03 m/s) left
        // only beached boats ever repaired.
        private static readonly HashSet<int> _shipPrefabHashes = new HashSet<int>();
        private static BudgetedSweep? _boatSweep;
        private static float _boatTimer;
        private static readonly Action<ZDO> RepairBoatDelegate = RepairBoatFromSweep;
        private const int BoatSweepChunksPerPass = 128;
        private static readonly List<ZDO> _buffer = new List<ZDO>();
        private static readonly List<ZDO> _scratch = new List<ZDO>();
        private static readonly List<ZDO> _boatScratch = new List<ZDO>();

        private static int _held;

        /// <summary>Is this prefab hash a WearNTear piece upkeep knows (boats included)? Read by RepairHold per incoming ZDO.</summary>
        public static bool IsTracked(int prefabHash)
        {
            return prefabHash != 0 && _baseHealth.ContainsKey(prefabHash);
        }

        /// <summary>The piece's full health as its own game has it (base x world level), or 0 for an untracked prefab.</summary>
        public static float MaxHealth(int prefabHash)
        {
            return _baseHealth.TryGetValue(prefabHash, out float baseHealth) ? baseHealth * WorldLevelMultiplier() : 0f;
        }

        public static void Initialize()
        {
            _baseHealth.Clear();
            _shipPrefabHashes.Clear();
            _sweep = null;
            _boatSweep = null;
            _pass = null;
            _boatPass = null;
            RepairHold.Reset();
            if (ZNetScene.instance == null)
            {
                return;
            }

            var shipNames = new List<string>();
            foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
            {
                if (prefab == null)
                {
                    continue;
                }
                WearNTear wear = prefab.GetComponent<WearNTear>();
                if (wear == null || wear.m_health <= 0f)
                {
                    continue;
                }
                _baseHealth[prefab.name.GetStableHashCode()] = wear.m_health;
                if (prefab.GetComponent<Ship>() != null)
                {
                    _shipPrefabHashes.Add(prefab.name.GetStableHashCode());
                    shipNames.Add(prefab.name);
                }
            }

            _sweep = new ZdoSpatialQuery.PrefabSetSweeper(_baseHealth.Keys);
            _boatSweep = new BudgetedSweep(shipNames);
            WonderlandDebug.LogInfo($"[StructureUpkeep] tracking {_baseHealth.Count} WearNTear-bearing prefab types; boats on their own loop: {string.Join(", ", shipNames)}.");
        }

        public static void OnUpdate(float dt)
        {
            if (_sweep == null)
            {
                return;
            }
            RepairHold.OnUpdate(dt);
            UpdateBoats(dt);
            if (WonderlandConfig.StructureUpkeepEnabled?.Value != true)
            {
                _pass = null;
                return;
            }

            _timer += dt;
            if (_pass == null && _timer >= (WonderlandConfig.StructureUpkeepInterval?.Value ?? 60f))
            {
                _timer = 0f; // from start to start: a pass longer than the interval is followed by the next at once
                _pass = RepairPass();
            }
            RunSlice(ref _pass);
        }

        /// <summary>One frame's share of a pass. The pass is only kept if it got through its slice: an exception ends
        /// it (SubsystemRegistry logs it) and the next interval starts a fresh one.</summary>
        private static void RunSlice(ref IEnumerator? pass)
        {
            IEnumerator? running = pass;
            pass = null;
            if (running == null || ZDOMan.instance == null)
            {
                return;
            }
            _budgetTicks = (long)(Mathf.Max(0.05f, WonderlandConfig.SweepBudgetMs?.Value ?? 2f) * Stopwatch.Frequency / 1000f);
            _clock.Restart();
            if (running.MoveNext())
            {
                pass = running;
            }
        }

        private static bool FrameSpent => _clock.ElapsedTicks >= _budgetTicks;

        /// <summary>
        /// One upkeep pass: the ground around every player, then the background sweep's share. The clock is looked at
        /// after every piece, so a frame overruns its budget by one repair at most.
        ///
        /// The lists hold ZDOs across frames, and ZDOPool may hand a destroyed one out again as another object. That is
        /// safe here because Repair takes nothing from the list but the reference: whether it is a piece, who built it,
        /// its health and its hold are all read at the moment of the repair.
        /// </summary>
        private static IEnumerator RepairPass()
        {
            _held = 0;
            int nearPlayers = 0;
            int background = 0;
            int frames = 1;
            float multiplier = WorldLevelMultiplier();
            bool playerBuiltOnly = WonderlandConfig.StructureUpkeepPlayerBuiltOnly?.Value != false;

            // The pass that does the real work. Decay is only ever applied by the client that owns the piece, and only
            // inside ZNetScene's active area - a 1.5-zone Chebyshev box measured from the player's ZONE origin, so at
            // most 96m + a 32m half-zone offset from the player themselves. Every piece that can have lost health since
            // the last pass is therefore within one short radius query of somebody, which is a few sectors rather than
            // a quarter-million. Each player's query gets a frame of its own.
            float radius = WonderlandConfig.StructureUpkeepPlayerRadius?.Value ?? 128f;
            foreach (Vector3 position in PlayerPositions())
            {
                ZdoSpatialQuery.FindNear(position, radius, _scratch);
                for (int i = 0; i < _scratch.Count; i++)
                {
                    if (Repair(_scratch[i], multiplier, playerBuiltOnly))
                    {
                        nearPlayers++;
                    }
                    if (FrameSpent)
                    {
                        frames++;
                        yield return null;
                    }
                }
                frames++;
                yield return null;
            }
            _scratch.Clear();

            int sectors = Mathf.Max(1, WonderlandConfig.StructureUpkeepSectorsPerSweep?.Value ?? 512);
            bool wholeMapDone = false;
            while (sectors > 0 && !wholeMapDone)
            {
                _buffer.Clear();
                wholeMapDone = _sweep!.Advance(Mathf.Min(sectors, SectorsPerStep), _buffer);
                sectors -= SectorsPerStep;
                for (int i = 0; i < _buffer.Count; i++)
                {
                    if (Repair(_buffer[i], multiplier, playerBuiltOnly))
                    {
                        background++;
                    }
                    if (FrameSpent)
                    {
                        frames++;
                        yield return null;
                    }
                }
                if (FrameSpent)
                {
                    frames++;
                    yield return null;
                }
            }
            _buffer.Clear();

            if (nearPlayers + background > 0 || _held > 0)
            {
                string held = _held > 0
                    ? $"; {_held} left alone, damaged within the last {WonderlandConfig.StructureUpkeepQuietSeconds?.Value ?? 0f:0} s (repair hold)"
                    : "";
                WonderlandDebug.LogInfo(
                    $"[StructureUpkeep] repaired {nearPlayers + background} piece(s): " +
                    $"{nearPlayers} near players, {background} from the background sweep{held}; spread over {frames} frames.");
            }
        }

        private static List<Vector3> PlayerPositions()
        {
            var positions = new List<Vector3>();
            foreach (ConnectedCharacter character in ConnectedCharacters.All())
            {
                positions.Add(character.Position);
            }
            return positions;
        }

        private static void UpdateBoats(float dt)
        {
            if (_boatSweep == null || WonderlandConfig.BoatUpkeepEnabled?.Value != true)
            {
                _boatPass = null;
                return;
            }
            _boatTimer += dt;
            if (_boatPass == null && _boatTimer >= (WonderlandConfig.BoatUpkeepInterval?.Value ?? 60f))
            {
                _boatTimer = 0f;
                _boatPass = BoatPass();
                _boatSweep.Grant(BoatSweepChunksPerPass);
            }
            RunSlice(ref _boatPass);
            _boatSweep.Run(WonderlandConfig.SweepBudgetMs?.Value ?? 2f, RepairBoatDelegate);
        }

        /// <summary>The boats near players, on the same terms as RepairPass.</summary>
        private static IEnumerator BoatPass()
        {
            float radius = WonderlandConfig.StructureUpkeepPlayerRadius?.Value ?? 128f;
            foreach (Vector3 position in PlayerPositions())
            {
                ZdoSpatialQuery.FindNear(position, radius, _boatScratch);
                for (int i = 0; i < _boatScratch.Count; i++)
                {
                    if (_boatScratch[i].IsValid() && _shipPrefabHashes.Contains(_boatScratch[i].GetPrefab()))
                    {
                        RepairBoat(_boatScratch[i], "near player");
                    }
                    if (FrameSpent)
                    {
                        yield return null;
                    }
                }
                yield return null;
            }
            _boatScratch.Clear();
        }

        private static void RepairBoatFromSweep(ZDO zdo)
        {
            RepairBoat(zdo, "world sweep");
        }

        private static bool RepairBoat(ZDO zdo, string via)
        {
            if (zdo == null || !zdo.IsValid() || !_baseHealth.TryGetValue(zdo.GetPrefab(), out float baseHealth))
            {
                return false;
            }
            float max = baseHealth * WorldLevelMultiplier();
            float current = zdo.GetFloat(ZDOVars.s_health, max);
            if (current >= max - 0.01f)
            {
                return false;
            }
            if (RepairHold.IsHeld(zdo))
            {
                return false; // hit (or worn) within the quiet window: a boat under attack is not refitted mid-fight
            }
            string name = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab())?.name ?? "ship" : "ship";

            if (ShipAttachment.IsSimulatedByClient(zdo))
            {
                // Its owner's WearNTear holds the truth and rewrites the ZDO every frame: a server write is
                // lost, and would bump the copy HullBorrow relies on. Vanilla's RPC_Repair, run BY the owner,
                // sets full health on its authoritative copy and broadcasts RPC_HealthChanged - no effects.
                ZRoutedRpc.instance?.InvokeRoutedRPC(zdo.GetOwner(), zdo.m_uid, "RPC_Repair");
                WonderlandDebug.LogInfo($"[BoatUpkeep] '{name}' at {zdo.GetPosition():F0}: {current:0} -> {max:0} through its owner ({via}).");
                return true;
            }

            zdo.Set(ZDOVars.s_health, max);
            long owner = zdo.GetOwner();
            if (owner != 0L && owner != ZNet.GetUID())
            {
                ZRoutedRpc.instance?.InvokeRoutedRPC(owner, zdo.m_uid, "RPC_Repair"); // a far owner without an instance simply drops it
            }
            ZRoutedRpc.instance?.InvokeRoutedRPC(ZRoutedRpc.Everybody, zdo.m_uid, "RPC_HealthChanged", max);
            WonderlandDebug.LogInfo($"[BoatUpkeep] '{name}' at {zdo.GetPosition():F0}: {current:0} -> {max:0} written by the server ({via}).");
            return true;
        }

        /// <summary>
        /// WearNTear.Awake folds the world-level bonus into its own m_health; a prefab never runs
        /// Awake, so a prefab's m_health is always the base value. Repairing to that base on a
        /// world-level server would leave every piece permanently below the client's real max -
        /// visibly damaged, and re-written on every single sweep for ever. Read live rather than
        /// cached at Initialize: world level is not necessarily settled when ZNetScene.Awake fires.
        /// </summary>
        private static float WorldLevelMultiplier()
        {
            if (Game.m_worldLevel <= 0 || Game.instance == null)
            {
                return 1f;
            }
            return 1f + Game.m_worldLevel * Game.instance.m_worldLevelPieceHPMultiplier;
        }

        private static bool Repair(ZDO zdo, float multiplier, bool playerBuiltOnly)
        {
            if (zdo == null || !zdo.IsValid())
            {
                return false;
            }
            if (!_baseHealth.TryGetValue(zdo.GetPrefab(), out float baseHealth))
            {
                return false;
            }

            // Piece.IsPlacedByPlayer() is exactly this test. World-gen ruins are spawned deliberately
            // pre-damaged (WearNTear.Awake randomises them to 10-60% health while the location being
            // placed has m_randomInitialDamage set), so repairing them would quietly turn every
            // abandoned village and dungeon on the map pristine. They are also the overwhelming
            // majority of WearNTear ZDOs in a world, so skipping them is most of the sweep's cost.
            if (_shipPrefabHashes.Contains(zdo.GetPrefab()))
            {
                return false; // boats have their own loop and rate (UpdateBoats)
            }

            if (playerBuiltOnly && zdo.GetLong(ZDOVars.s_creator, 0L) == 0L)
            {
                return false;
            }

            float max = baseHealth * multiplier;
            float current = zdo.GetFloat(ZDOVars.s_health, max);
            if (current >= max - 0.01f)
            {
                return false;
            }
            if (RepairHold.IsHeld(zdo))
            {
                _held++;
                return false; // lost health within the quiet window: a raid's damage must be allowed to add up
            }

            // No SetOwner here, deliberately. ZDO.Set needs no ownership - it writes through
            // ZDOExtraData, bumps the data revision and marks the sector dirty, and ZDOMan replicates
            // it like any other change. Taking ownership instead actively breaks the game: a server
            // owning a piece it has no instance of means ZNetView.InvokeRPC (which routes to
            // ZDO.GetOwner()) sends the player's own hammer RPC_Repair to a machine with nothing
            // registered to receive it, so manual repair silently stops working until the client
            // claims the ZDO back through ReleaseNearbyZDOS.
            // Write through server ZDOExtraData to update server state and world save.
            zdo.Set(ZDOVars.s_health, max);

            // Crucial fix: The owning client simulates piece/boat damage and caches health in its local
            // in-memory ZDO. If we only invoke RPC_HealthChanged, the client updates its visual mesh
            // (m_healthPercentage) but its local ZDO remains at the old damaged health. The instant
            // the piece or boat takes any damage (or is hit), ApplyDamage reads the client's local ZDO,
            // sees the old damaged value, and reverts the health bar back to the previous damage.
            // By invoking vanilla's RPC_Repair on the owning client, the client executes:
            //   m_nview.GetZDO().Set(ZDOVars.s_health, m_health);
            //   m_nview.InvokeRPC(ZNetView.Everybody, "RPC_HealthChanged", m_health);
            // which authoritatively sets full health on the client's ZDO, making the auto heal permanent and holding.
            // Every repaired piece gets its messages. Up to 1.13.1 a pass stopped sending after 256 pieces, because they
            // all left in one frame; the frame budget paces them now.
            long owner = zdo.GetOwner();
            if (owner != 0L && owner != ZNet.GetUID())
            {
                ZRoutedRpc.instance?.InvokeRoutedRPC(owner, zdo.m_uid, "RPC_Repair");
            }
            else
            {
                ZRoutedRpc.instance?.InvokeRoutedRPC(ZRoutedRpc.Everybody, zdo.m_uid, "RPC_Repair");
            }
            ZRoutedRpc.instance?.InvokeRoutedRPC(ZRoutedRpc.Everybody, zdo.m_uid, "RPC_HealthChanged", max);
            return true;
        }
    }
}
