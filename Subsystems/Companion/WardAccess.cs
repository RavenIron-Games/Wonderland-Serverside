using System.Collections.Generic;
using UnityEngine;
using Wonderland.Core.Data;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// Vanilla's guard-stone test (PrivateArea.CheckAccess, decompile line 137466) answered from ZDO data, because a
    /// dedicated server instantiates no PrivateArea near a player. Normal mode: a point is accessible when no ENABLED
    /// ward covers it, or when ANY enabled ward covering it has the player as creator or in its permitted list.
    ///
    /// The ZDO layout (PrivateArea.cs): bool "enabled" (ZDOVars.s_enabled; a ward with m_enabledByDefault only writes
    /// it once an owner instantiates the ward, so the prefab flag is the default), long "creator" (ZDOVars.s_creator),
    /// int "permitted" = N then long "pu_id"+i / string "pu_name"+i for i &lt; N (id 0 is an empty slot). Covered =
    /// horizontal distance strictly below the prefab's m_radius (PrivateArea.IsInside is XZ-only). The radius is prefab
    /// data, so the set of ward prefabs and their radii is read once from ZNetScene.
    ///
    /// Vanilla checks the ward client-side only (Container.Interact); Alice's OpenContainer is the first server-side
    /// path that hands a container to a player, so it does the check the server never had to.
    /// </summary>
    internal static class WardAccess
    {
        private struct WardInfo
        {
            public float Radius;
            public bool EnabledByDefault;
        }

        private static Dictionary<int, WardInfo>? _wards;
        private static float _maxRadius;
        private static readonly List<ZDO> _buffer = new List<ZDO>();

        private static void Discover()
        {
            _wards = new Dictionary<int, WardInfo>();
            _maxRadius = 0f;
            if (ZNetScene.instance == null)
            {
                _wards = null; // not ready: try again next call
                return;
            }
            foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
            {
                PrivateArea? area = prefab != null ? prefab.GetComponent<PrivateArea>() : null;
                if (area == null)
                {
                    continue;
                }
                _wards[prefab!.name.GetStableHashCode()] = new WardInfo { Radius = area.m_radius, EnabledByDefault = area.m_enabledByDefault };
                _maxRadius = Mathf.Max(_maxRadius, area.m_radius);
            }
        }

        /// <summary>The enabled wards near a place, read once: a request that judges thirty chests asks the world
        /// for wards once, not thirty times.</summary>
        internal sealed class WardSet
        {
            private struct Ward
            {
                public float X;
                public float Z;
                public float Radius;
                public long Creator;
                public long[] Permitted;
            }

            private readonly List<Ward> _near = new List<Ward>();

            internal static WardSet Around(Vector3 centre, float radius)
            {
                WardSet set = new WardSet();
                if (WardAccess._wards == null)
                {
                    Discover();
                }
                if (WardAccess._wards == null || WardAccess._wards.Count == 0)
                {
                    return set;
                }
                foreach (ZDO zdo in ZdoSpatialQuery.FindNear(centre, radius + _maxRadius + 1f, _buffer))
                {
                    if (!WardAccess._wards.TryGetValue(zdo.GetPrefab(), out WardInfo info) || !zdo.GetBool(ZDOVars.s_enabled, info.EnabledByDefault))
                    {
                        continue;
                    }
                    Vector3 p = zdo.GetPosition();
                    int permitted = Mathf.Clamp(zdo.GetInt(ZDOVars.s_permitted, 0), 0, 256);
                    long[] ids = new long[permitted];
                    for (int i = 0; i < permitted; i++)
                    {
                        ids[i] = zdo.GetLong("pu_id" + i, 0L);
                    }
                    set._near.Add(new Ward { X = p.x, Z = p.z, Radius = info.Radius, Creator = zdo.GetLong(ZDOVars.s_creator, 0L), Permitted = ids });
                }
                return set;
            }

            /// <summary>No enabled ward covers the point, or one that does has the player as creator or permitted.</summary>
            public bool Allows(Vector3 point, long playerId)
            {
                bool covered = false;
                foreach (Ward ward in _near)
                {
                    float dx = ward.X - point.x;
                    float dz = ward.Z - point.z;
                    if (Mathf.Sqrt(dx * dx + dz * dz) >= ward.Radius)
                    {
                        continue;
                    }
                    covered = true;
                    if (playerId == 0L)
                    {
                        continue; // an unidentified player matches nobody's creator or permitted slot
                    }
                    if (ward.Creator == playerId)
                    {
                        return true;
                    }
                    foreach (long id in ward.Permitted)
                    {
                        if (id == playerId)
                        {
                            return true;
                        }
                    }
                }
                return !covered;
            }
        }

        /// <summary>True when the player may act at <paramref name="point"/>: no enabled ward covers it, or one that does permits them.</summary>
        public static bool Allows(Vector3 point, long playerId)
        {
            return WardSet.Around(point, 0f).Allows(point, playerId);
        }

        /// <summary>The enabled wards within <paramref name="radius"/> of a centre (plus the largest ward radius), for judging many points.</summary>
        public static WardSet Around(Vector3 centre, float radius)
        {
            return WardSet.Around(centre, radius);
        }
    }
}
