using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Wonderland.Core.Data
{
    /// <summary>
    /// What a file may key a placed piece (a chest, a smelter, a kiln, a fire) by.
    ///
    /// A ZDOID is a session handle, not an identity. <c>ZDO.Load</c> opens with <c>m_uid.SetID(++ZDOID.m_loadID)</c>, so in a chunked-save world
    /// (every 1.0 world) each ZDO is renumbered, and its user part becomes "unknown former user" (1), every time the world is read off disk. An id is
    /// perfectly stable while the world stays loaded and meaningless after the next restart: anything stored in a file against one is orphaned, or
    /// worse, applied to whatever ZDO now carries that number (libs-Tools IMPLEMENTATIONS/MASTER_IMPLEMENTATIONS.md, "A ZDOID is a session handle";
    /// TortalPortal lost its favourites to exactly this). Wonderland carried the mistake in SupplySwitch (the station emote switches) and, in the
    /// first cut of 1.12.0, in ContainerPrefs and the craft-escrow journal; the live files hold ids like "1:87887" that already name other objects.
    ///
    /// A placed piece never moves, and the world preserves its prefab and its exact position, so that is the key: "prefabHash;x;y;z" (invariant
    /// culture, round-trip floats - no spaces, so it fits the line formats that used to carry "user:id"). <see cref="Find"/> turns it back into the
    /// live ZDO: the nearest ZDO of that prefab within <see cref="Tolerance"/>. Keep the in-memory tables keyed by ZDOID (valid for the session)
    /// and convert only at the file boundary; wait for <see cref="WorldReady"/> before resolving, and never write the file while keys are unresolved.
    /// </summary>
    public static class ZdoPersistKey
    {
        /// <summary>How far a stored position may be from a piece's current one and still be that piece. Pieces cannot overlap, so a quarter metre never names two.</summary>
        public const float Tolerance = 0.25f;

        private static bool _hooked;
        private static int _znetStartFrame = -1;
        private static float _prerequisitesSince = -1f;

        /// <summary>Called once from the plugin's Awake, long before ZNet exists: remembers the frame in which ZNet.Start began.</summary>
        public static void Hook()
        {
            if (_hooked)
            {
                return;
            }
            _hooked = true;
            try
            {
                ZNet.s_onZNetStart += OnZNetStart;
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[ZdoPersistKey] could not subscribe to ZNet.s_onZNetStart ({ex.GetType().Name}); falling back to a timer before the world's ZDOs are looked up.");
            }
        }

        private static void OnZNetStart()
        {
            _znetStartFrame = Time.frameCount;
        }

        /// <summary>
        /// The world's ZDOs have been read off disk. ZNetScene.Awake (where Wonderland's world-ready hook fires) and ZoneSystem.Awake come BEFORE
        /// ZNet.Start, and ZNet.Start is what calls LoadWorld -> ZDOMan.LoadChunks, synchronously: until it has returned, every ZDO lookup finds
        /// nothing (a real crash-and-restart test of the escrow journal read it too early and sent a refund to the item cache). Two signals, either
        /// is enough: a loaded ZDO has been numbered (ZDOID.m_loadID above zero), or a frame has passed since ZNet.Start began (a brand-new world
        /// loads nothing). If the hook never fired (a game version without the event, or this plugin loaded late) the lookup waits twenty seconds
        /// from the first moment the world objects exist instead of waiting for ever.
        /// </summary>
        public static bool WorldLoaded
        {
            get
            {
                if (ZDOID.m_loadID > 0u)
                {
                    return true;
                }
                if (_znetStartFrame >= 0)
                {
                    return Time.frameCount > _znetStartFrame;
                }
                if (_prerequisitesSince < 0f)
                {
                    _prerequisitesSince = Time.realtimeSinceStartup;
                }
                return Time.realtimeSinceStartup - _prerequisitesSince >= 20f;
            }
        }

        /// <summary>The world's ZDOs are loaded and the sector index can be queried (ZdoSpatialQuery.FindNear answers nothing without a ZoneSystem).</summary>
        public static bool WorldReady => ZDOMan.instance != null && ZoneSystem.instance != null && ZNetScene.instance != null && WorldLoaded;

        public static string Make(ZDO zdo)
        {
            return Make(zdo.GetPrefab(), zdo.GetPosition());
        }

        public static string Make(int prefabHash, Vector3 position)
        {
            return prefabHash.ToString(CultureInfo.InvariantCulture) + ";"
                + position.x.ToString("R", CultureInfo.InvariantCulture) + ";"
                + position.y.ToString("R", CultureInfo.InvariantCulture) + ";"
                + position.z.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>Reads what <see cref="Make(ZDO)"/> wrote. False for anything else (an old "user:id" key, a damaged line).</summary>
        public static bool TryParse(string key, out int prefabHash, out Vector3 position)
        {
            prefabHash = 0;
            position = default;
            string[] f = key.Split(';');
            if (f.Length != 4
                || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out prefabHash)
                || !float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                return false;
            }
            position = new Vector3(x, y, z);
            return true;
        }

        /// <summary>The live ZDO of that prefab nearest to <paramref name="position"/> within <see cref="Tolerance"/>, or null (the piece is gone).</summary>
        public static ZDO? Find(int prefabHash, Vector3 position)
        {
            return Nearest(position, z => z.GetPrefab() == prefabHash);
        }

        /// <summary>The live container (any container prefab) nearest to <paramref name="position"/> within <see cref="Tolerance"/>, or null. For a journal that
        /// never recorded the chest's prefab.</summary>
        public static ZDO? FindContainer(Vector3 position)
        {
            return Nearest(position, z => ContainerRegistry.IsContainerPrefab(z.GetPrefab()));
        }

        private static ZDO? Nearest(Vector3 position, System.Func<ZDO, bool> accept)
        {
            if (!WorldReady)
            {
                return null;
            }
            List<ZDO> near = ZdoSpatialQuery.FindNear(position, Tolerance);
            ZDO? best = null;
            float bestSqr = Tolerance * Tolerance;
            for (int i = 0; i < near.Count; i++)
            {
                ZDO z = near[i];
                if (!accept(z))
                {
                    continue;
                }
                float d = (z.GetPosition() - position).sqrMagnitude;
                if (d <= bestSqr)
                {
                    bestSqr = d;
                    best = z;
                }
            }
            return best;
        }
    }
}
