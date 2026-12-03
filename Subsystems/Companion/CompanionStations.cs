using System;
using System.Collections.Generic;
using AliceLink;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.ItemFlow;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// The production half of the link: what the auto-supply knows about a kiln, smelter or fire
    /// (ProductionSupplyEngine's last note), and the per-station switches (SupplySwitch) Alice players may flip
    /// from a key press instead of an emote. One state, two ways in: nothing here keeps a copy of anything.
    ///
    /// Every distance is measured from the requesting player's CHARACTER ZDO on the server; a request names
    /// stations and radii, never a position. Radii and row counts are clamped to the section-20 settings, so a
    /// forged 1e9 m radius is an AreaRadius query, not a world scan.
    ///
    /// Who may switch what is exactly what the emote allows - any player within range of any station, no
    /// ownership test (SupplySwitch has never had one). Alice adds the two finer bits and a bulk switch around
    /// the player, which is audited as one line per request.
    /// </summary>
    internal static class CompanionStations
    {
        public static StationStatus Describe(ZDO zdo)
        {
            ProductionSupplyEngine.TryDescribeStation(zdo, out StationKind kind, out string prefab);
            StationFlags flags = SupplySwitch.GetFlags(zdo.m_uid);
            StationReason reason;
            ushort age = ushort.MaxValue;
            if ((flags & StationFlags.Enabled) == 0 || (kind == StationKind.Fireplace && (flags & StationFlags.FuelOn) == 0))
            {
                reason = StationReason.Off;
                age = 0;
            }
            else if (!ProductionSupplyEngine.IsRunning)
            {
                reason = StationReason.Blocked;
                age = 0;
            }
            else
            {
                reason = ProductionSupplyEngine.LastReason(zdo.m_uid, out age);
            }
            Vector3 p = zdo.GetPosition();
            return new StationStatus
            {
                Id = new ZdoRef(zdo.m_uid.UserID, zdo.m_uid.ID),
                Prefab = prefab.Length > 90 ? prefab.Substring(0, 90) : prefab,
                Kind = kind,
                Flags = flags,
                Reason = reason,
                NoteAgeSeconds = age,
                X = p.x,
                Y = p.y,
                Z = p.z,
            };
        }

        private static float ClampRadius(float requested)
        {
            float max = CompanionLink.AreaRadius;
            return float.IsNaN(requested) || requested <= 0f ? max : Mathf.Min(requested, max);
        }

        private static bool TryGetStation(ZdoRef id, out ZDO zdo)
        {
            zdo = null!;
            if (id.IsNone || ZDOMan.instance == null)
            {
                return false;
            }
            ZDO? found = ZDOMan.instance.GetZDO(new ZDOID(id.User, id.Id));
            if (found == null || !found.IsValid() || !ProductionSupplyEngine.TryDescribeStation(found, out _, out _))
            {
                return false;
            }
            zdo = found;
            return true;
        }

        private static Action<LinkWriter> ListBody(List<StationStatus> list)
        {
            return w => StationStatus.WriteList(w, list);
        }

        public static Status Query(ConnectedCharacter who, LinkReader r, out Action<LinkWriter>? body)
        {
            QueryStationsReq req = QueryStationsReq.Read(r);
            int max = CompanionLink.AreaMaxRows;
            Vector3 here = who.Position;
            List<StationStatus> result = new List<StationStatus>();

            if (req.Mode == QueryStationsReq.ModeAround)
            {
                foreach (ZDO zdo in ProductionSupplyEngine.FindStations(here, ClampRadius(req.Radius), max))
                {
                    result.Add(Describe(zdo));
                }
            }
            else if (req.Mode == QueryStationsReq.ModeIds)
            {
                float reach = CompanionLink.AreaRadius;
                foreach (ZdoRef id in req.Ids)
                {
                    if (result.Count >= max)
                    {
                        break;
                    }
                    if (TryGetStation(id, out ZDO zdo) && (zdo.GetPosition() - here).sqrMagnitude <= reach * reach)
                    {
                        result.Add(Describe(zdo)); // a station out of reach is simply absent: the reply must not map the world
                    }
                }
            }
            else
            {
                body = null;
                return Status.BadRequest;
            }

            body = ListBody(result);
            return Status.Ok;
        }

        public static Status SetPrefs(ConnectedCharacter who, LinkReader r, out Action<LinkWriter>? body)
        {
            body = null;
            SetStationPrefsReq req = SetStationPrefsReq.Read(r);
            StationFlags mask = req.Mask & StationFlags.All;
            if (mask == StationFlags.None)
            {
                return Status.BadRequest;
            }
            if (!TryGetStation(req.Id, out ZDO zdo))
            {
                return Status.NotFound;
            }
            float range = CompanionLink.StationRange;
            if ((zdo.GetPosition() - who.Position).sqrMagnitude > range * range)
            {
                return Status.OutOfRange;
            }

            if (SupplySwitch.TrySet(zdo.m_uid, mask, req.Values, req.Toggle, out StationFlags after))
            {
                ProductionSupplyEngine.TryDescribeStation(zdo, out _, out string prefab);
                WonderlandDebug.LogAlways($"[SupplySwitch] {who.Name} switched {prefab} {zdo.m_uid} {SupplySwitch.Describe(after)} via Alice at {zdo.GetPosition():F0} ({SupplySwitch.Count} station(s) off, {SupplySwitch.PartialCount} partly).");
            }
            body = ListBody(new List<StationStatus> { Describe(zdo) });
            return Status.Ok;
        }

        public static Status SetArea(ConnectedCharacter who, LinkReader r, out Action<LinkWriter>? body)
        {
            body = null;
            SetStationsInAreaReq req = SetStationsInAreaReq.Read(r);
            bool kilnsOnly = req.Action == AreaAction.KilnsOff || req.Action == AreaAction.KilnsOn;
            bool turnOff = req.Action == AreaAction.AllOff || req.Action == AreaAction.KilnsOff;
            if (!Enum.IsDefined(typeof(AreaAction), req.Action))
            {
                return Status.BadRequest;
            }

            float radius = ClampRadius(req.Radius);
            List<StationStatus> changed = new List<StationStatus>();
            int considered = 0;
            foreach (ZDO zdo in ProductionSupplyEngine.FindStations(who.Position, radius, CompanionLink.AreaMaxRows))
            {
                ProductionSupplyEngine.TryDescribeStation(zdo, out StationKind kind, out _);
                if (kilnsOnly && kind != StationKind.Kiln)
                {
                    continue;
                }
                considered++;
                // Off = the emote's OFF (Enabled cleared, finer fuel/ore choices kept); On = the emote's ON (back to default, all fed).
                bool didChange = turnOff
                    ? SupplySwitch.TrySet(zdo.m_uid, StationFlags.Enabled, StationFlags.None, false, out _)
                    : SupplySwitch.TrySet(zdo.m_uid, StationFlags.All, StationFlags.All, false, out _);
                if (didChange)
                {
                    changed.Add(Describe(zdo));
                }
            }

            if (changed.Count > 0)
            {
                WonderlandDebug.LogAlways($"[SupplySwitch] {who.Name} switched {changed.Count} of {considered} station(s) {req.Action} within {radius:0} m of {who.Position:F0} via Alice ({SupplySwitch.Count} station(s) off, {SupplySwitch.PartialCount} partly).");
            }
            body = ListBody(changed);
            return Status.Ok;
        }
    }
}
