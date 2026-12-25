using System.Collections.Generic;
using UnityEngine;
using Wonderland.Core.Compat;

namespace Wonderland.Core.Data
{
    /// <summary>
    /// Nearby-object lookups against ZDOMan's own sector data - never Physics.OverlapSphere, since no
    /// collider exists server-side for anything outside the single point Game.FixedUpdate pins the
    /// world-loading reference position to (see ZoneAnchor.md). Two distinct query shapes, because
    /// they have very different cost profiles:
    ///  - FindNear: anchored to one known position (a container, a smelter, a player). Cheap - a
    ///    handful of sectors - safe to call every tick for every tracked object.
    ///  - PrefabSetSweeper: unanchored ("every container on the map", "every decay-capable structure").
    ///    One resumable walk for a whole set of prefabs, a few sectors at a time.
    /// </summary>
    public static class ZdoSpatialQuery
    {
        // Kept between calls (1.13.3): every object of the sectors around, thousands beside a large base. Until 1.13.2 each call grew a new list of
        // them and threw it away. Main thread only, like ZDOMan itself; it never leaves FindNear, so nobody else can hold it.
        private static readonly List<ZDO> Raw = new List<ZDO>();

        /// <summary>
        /// Every ZDO within roughly radiusMeters of worldPos. FindSectorObjects only narrows to whole
        /// 64m sectors (area is rounded up and area 0 still scans the containing sector), so this
        /// always post-filters to the real distance - relying on sector granularity alone both misses
        /// cross-boundary objects at small radii and over-includes at the sector's far corners.
        /// </summary>
        public static List<ZDO> FindNear(Vector3 worldPos, float radiusMeters, List<ZDO> reuseBuffer = null)
        {
            List<ZDO> result = reuseBuffer ?? new List<ZDO>();
            result.Clear();
            if (ZDOMan.instance == null || ZoneSystem.instance == null)
            {
                return result;
            }

            int area = Mathf.Max(1, Mathf.CeilToInt(radiusMeters / ZoneSystem.c_ZoneSize));
            List<ZDO> raw = Raw;
            raw.Clear();

            // Split into separate methods, not an if/else inline, deliberately: FindNear_Native's body is
            // statically typed against Vector2s and SimulationDistance (this mod's compile-time reference
            // build, Valheim 1.0). A method containing a call the loaded assembly doesn't have throws at
            // JIT of THAT METHOD, taking it down even with a try/catch around the call site - so on an
            // older server this whole method must never be JIT-compiled, which means never called, which
            // is what the dispatch below guarantees. See Core/Compat/GameShape.cs.
            switch (GameShape.Detected)
            {
                case GameShape.Build.Release10_SimulationDistance:
                    FindNear_Native(worldPos, area, raw);
                    break;
                case GameShape.Build.Legacy_FiveArgSectors:
                    GameShape.FindSectorObjectsLegacy(worldPos, area, raw);
                    break;
                default:
                    // Unrecognised sector API - GameShape.Detect already logged it once, loudly. An empty
                    // result here is the honest answer; guessing at a call shape is how a hot method dies.
                    return result;
            }

            float radiusSqr = radiusMeters * radiusMeters;
            foreach (ZDO zdo in raw)
            {
                if (!zdo.IsValid())
                {
                    continue;
                }
                if ((zdo.GetPosition() - worldPos).sqrMagnitude <= radiusSqr)
                {
                    result.Add(zdo);
                }
            }
            raw.Clear();
            return result;
        }

        private static void FindNear_Native(Vector3 worldPos, int area, List<ZDO> raw)
        {
            Vector2s sector = ZoneSystem.GetZone(worldPos);
            // classic: true reproduces the pre-1.0 square-ring sweep (every sector within `area` rings).
            // Without it, Valheim 1.0 filters each ring through ZoneSystem.ZonesWithinRadius into a disc that
            // drops the corner sectors, and the metre-radius post-filter below would then be applied to a
            // set that already missed objects sitting diagonally across a sector boundary. far = 0 is the
            // old distantArea 0 - Wonderland never wants distant-only ZDOs in a radius query.
            ZDOMan.instance.FindSectorObjects(sector, new SimulationDistance(area, 0, classic: true), raw);
        }

        /// <summary>
        /// One resumable walk of ZDOMan's whole sector array that matches every ZDO against a SET of
        /// prefab hashes in a single pass. Vanilla's GetAllZDOsWithPrefabIterative takes ONE prefab name
        /// and re-walks all m_width*m_width (512*512 = 262144) sector slots for each. Until 1.13.3 the
        /// item-flow engines used it that way: thirty kinds of fireplace were thirty walks over every
        /// object of the world, about half of all the work New Dawn's server did (profile of 25 Dec 2026).
        /// This does read the publicised ZDOMan.m_objectsBySector directly; the loop is a straight copy of
        /// vanilla's own traversal with the per-sector budget counted the same way (non-empty sectors only),
        /// minus vanilla's quirk of re-scanning the sector it broke on. Portals are kept in a list of their
        /// own (ZDOMan.m_portalObjects), which this does not read: no set here holds a portal.
        /// </summary>
        public sealed class PrefabSetSweeper
        {
            private readonly HashSet<int> _prefabHashes;
            // Asked before the set: nearly every object of the world is none of ours, and this says so with one read.
            private readonly bool[] _maybe = new bool[4096];
            private int _sectorCursor;

            public PrefabSetSweeper(IEnumerable<int> prefabHashes)
            {
                _prefabHashes = new HashSet<int>(prefabHashes);
                foreach (int hash in _prefabHashes)
                {
                    _maybe[hash & 4095] = true;
                }
            }

            public int TrackedPrefabCount => _prefabHashes.Count;

            /// <summary>
            /// Walks up to <paramref name="sectorBudget"/> NON-EMPTY sectors from where the last call
            /// stopped, appending matches to <paramref name="results"/> (not cleared first). Returns
            /// true when the cursor ran off the end of the array - a full map pass completed - and
            /// has been reset to 0 for the next call.
            /// </summary>
            public bool Advance(int sectorBudget, List<ZDO> results)
            {
                if (_prefabHashes.Count == 0 || ZDOMan.instance == null)
                {
                    return false;
                }
                List<ZDO>[] sectors = ZDOMan.instance.m_objectsBySector;
                if (sectors == null)
                {
                    return false;
                }

                int visited = 0;
                while (_sectorCursor < sectors.Length)
                {
                    List<ZDO> sector = sectors[_sectorCursor];
                    _sectorCursor++;
                    if (sector == null)
                    {
                        continue;
                    }
                    for (int i = 0; i < sector.Count; i++)
                    {
                        ZDO zdo = sector[i];
                        if (zdo == null)
                        {
                            continue;
                        }
                        int hash = zdo.GetPrefab();
                        if (_maybe[hash & 4095] && _prefabHashes.Contains(hash) && zdo.IsValid())
                        {
                            results.Add(zdo);
                        }
                    }
                    if (++visited >= sectorBudget)
                    {
                        return false;
                    }
                }
                _sectorCursor = 0;
                return true;
            }
        }
    }
}
