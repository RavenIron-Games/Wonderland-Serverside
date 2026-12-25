using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Wonderland.Core.Data
{
    /// <summary>
    /// A world-wide round over every object of a set of prefabs that never takes more than a slice of one server frame.
    ///
    /// Up to 0.10.8 every background engine (vacuum, container rows, sort, production supply) looked at N chunks per
    /// interval and then visited every ZDO those chunks found in the same frame: 250-440 ms frames every 2 s (vacuum)
    /// and 120-140 ms every 5 s (rows) on the live 745k-ZDO world, players or not. Since then the visiting is spread:
    /// each frame <see cref="Run"/> works until <c>budgetMs</c> is spent and stops, whatever is left waits.
    ///
    /// Up to 1.13.3 the looking itself was one walk over the whole world PER PREFAB, and on a big world the budget was
    /// spent on nothing else, every frame, all day (New Dawn, 25 Dec 2026: 4.7 of 9.4 ms). Now one walk finds the whole
    /// set. The operator's pace is kept: a chunk still means <see cref="SectorsPerChunk"/> sectors for one prefab, so the
    /// same settings give every object its visit as often as they promised, for a fraction of the walking.
    ///
    /// It must not rest while nobody is on, although the world's clock stands still then: Away from Home's Keeper Stone
    /// keeps the smelters around it working on an empty server, on real time (its ProductionCatchUp), and they are fed
    /// from here. Resting was tried on 25 Dec 2026: it saved 0.1 ms of an empty server's frame.
    ///
    /// The queue holds ZDOIDs, not ZDOs: ZDOPool recycles a destroyed ZDO object for the next created one, so a
    /// reference kept across frames may silently become a different object. Each id is resolved again through ZDOMan
    /// when its turn comes and one that no longer exists is skipped.
    /// </summary>
    public sealed class BudgetedSweep
    {
        /// <summary>What the settings call a chunk: vanilla's own search looks at this many sectors per call, for one prefab.</summary>
        public const int SectorsPerChunk = 400;

        /// <summary>Between two looks at the clock. Small: the sectors of a big base hold thousands of objects each.</summary>
        private const int SectorsPerStep = 16;

        private readonly ZdoSpatialQuery.PrefabSetSweeper _sweeper;
        private readonly List<ZDO> _found = new List<ZDO>();
        private readonly Queue<ZDOID> _queue = new Queue<ZDOID>();
        private readonly Stopwatch _clock = new Stopwatch();
        private int _sectorAllowance;

        public BudgetedSweep(IEnumerable<string> prefabNames)
        {
            var hashes = new HashSet<int>();
            foreach (string name in prefabNames)
            {
                hashes.Add(name.GetStableHashCode());
            }
            _sweeper = new ZdoSpatialQuery.PrefabSetSweeper(hashes);
        }

        public int TrackedPrefabCount => _sweeper.TrackedPrefabCount;

        /// <summary>ZDOs found and still waiting for their visit.</summary>
        public int Pending => _queue.Count;

        /// <summary>
        /// The interval's coverage: this many chunks of one prefab each, which is as many sectors of all of them as
        /// their share. Not cumulative - a grant the frame budget could not spend by the next interval is replaced, not
        /// added to, so a world too big for the budget is swept at the budget's pace rather than piling up a debt.
        /// </summary>
        public void Grant(int chunks)
        {
            int prefabs = Math.Max(1, TrackedPrefabCount);
            _sectorAllowance = (int)Math.Min(int.MaxValue, ((long)Math.Max(0, chunks) * SectorsPerChunk + prefabs - 1) / prefabs);
        }

        /// <summary>
        /// Visits queued ZDOs, refilling the queue from the walk while sectors are granted, until
        /// <paramref name="budgetMs"/> of this frame is spent. The budget is checked after every visit and every step
        /// of the walk, so one visit (a container load) can overrun it by its own length and no more.
        /// Returns the number of ZDOs visited.
        /// </summary>
        public int Run(float budgetMs, Action<ZDO> visit)
        {
            if (ZDOMan.instance == null || TrackedPrefabCount == 0)
            {
                return 0;
            }

            long budgetTicks = (long)(Math.Max(0.05f, budgetMs) * Stopwatch.Frequency / 1000f);
            _clock.Restart();
            int visited = 0;
            while (true)
            {
                if (_queue.Count == 0)
                {
                    if (_sectorAllowance <= 0)
                    {
                        break;
                    }
                    int step = Math.Min(SectorsPerStep, _sectorAllowance);
                    _found.Clear();
                    _sweeper.Advance(step, _found);
                    _sectorAllowance -= step;
                    for (int i = 0; i < _found.Count; i++)
                    {
                        _queue.Enqueue(_found[i].m_uid);
                    }
                    _found.Clear();
                }
                else
                {
                    ZDO? zdo = ZDOMan.instance.GetZDO(_queue.Dequeue());
                    if (zdo != null)
                    {
                        visit(zdo);
                        visited++;
                    }
                }
                if (_clock.ElapsedTicks >= budgetTicks)
                {
                    break;
                }
            }
            return visited;
        }
    }
}
