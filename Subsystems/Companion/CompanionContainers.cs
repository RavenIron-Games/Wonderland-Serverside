using System;
using AliceLink;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;
using Wonderland.Subsystems.ItemFlow;
using Wonderland.Subsystems.Security;
using Wonderland.Subsystems.Storage;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// The container half of the link.
    ///
    /// OpenContainer is vanilla's own open handshake with the answering side moved to the server for the one
    /// case vanilla cannot answer. Container.RPC_RequestOpen (decompile line 122040) only runs on the machine
    /// that OWNS the chest and has a live Container for it: it checks in-use and access, then ForceSendZDO(requester)
    /// + SetOwner(requester) + RPC_OpenResponse(true). If the owner is a game that is far away, or the chest has no
    /// owner, or the server itself owns it (a dedicated server instantiates nothing), the request is dropped
    /// without a word and the player just cannot open the chest. In exactly that case, and only that case, the
    /// server does what the owner would have done, in the same order (ForceSendZDO, then SetOwner), after doing the
    /// checks the owner would have done:
    ///   - the player's character is within AliceLinkOpenRange of the chest (their server-side position);
    ///   - privacy: the prefab's m_privacy - Public opens, Private opens for the piece's creator only (ZDO "creator"
    ///     against the character's s_playerID), Group opens for nobody (Container.CheckAccess, line 121996);
    ///   - the guard stone, when the prefab checks one (m_checkGuardStone): see WardAccess - vanilla only does this
    ///     in the client, the server adds it here;
    ///   - the chest is not borrowed by the server right now (HullBorrow).
    /// When the current owner CAN serve the open (a connected game that instantiates the zone) the reply is
    /// Stale: Alice repeats the plain vanilla RPC_RequestOpen, which the owner judges exactly as before - in-use
    /// included. Opening or owning a chest never writes its item blob, so a handed-over chest that is then not
    /// opened is handed back by vanilla's own ReleaseNearbyZDOS like any other. Zero item loss: from the hand-over
    /// until the new owner has opened and closed the chest (at most 8 s) every Wonderland engine treats it as busy
    /// (ZdoInventoryIO.IsBusy), because an engine write landing before the owner's game has loaded the chest would
    /// be overwritten by that game's next save of an older in-memory copy.
    ///
    /// RecoverCache is the "comehere" emote's claim (CacheClaimControl) on a key press: the overflow guard's
    /// cached stacks within 30 m drop at the player's feet, or every cached stack in the world when none is near.
    /// </summary>
    internal static class CompanionContainers
    {
        private const float RecoverNearRadius = 30f;

        public static Status Open(ConnectedCharacter who, LinkReader r)
        {
            OpenContainerReq req = OpenContainerReq.Read(r);
            if (req.Id.IsNone || ZDOMan.instance == null || ZNetScene.instance == null)
            {
                return Status.BadRequest;
            }
            ZDO? zdo = ZDOMan.instance.GetZDO(new ZDOID(req.Id.User, req.Id.Id));
            if (zdo == null || !zdo.IsValid() || !ContainerRegistry.IsContainerPrefab(zdo.GetPrefab()))
            {
                return Status.NotFound;
            }

            Vector3 at = zdo.GetPosition();
            float range = CompanionLink.OpenRange;
            if ((at - who.Position).sqrMagnitude > range * range)
            {
                return Status.OutOfRange;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            Container template = prefab != null ? ContainerRegistry.ResolveTemplate(prefab) : null;
            if (template == null)
            {
                return Status.NotFound;
            }

            if (!ContainerAccess.Allows(zdo, template, who.PlayerId))
            {
                return Status.Denied; // privacy (Group opens for nobody) or a guard stone that does not permit them
            }
            if (HullBorrow.IsPending(zdo.m_uid))
            {
                return Status.Busy;
            }

            long owner = zdo.GetOwner();
            if (owner == who.Peer.m_uid)
            {
                return Status.Stale; // already theirs: the vanilla open is answered by their own game
            }
            if (owner != 0L && owner != ZNet.GetUID())
            {
                ZNetPeer? ownerPeer = ZNet.instance.GetPeer(owner);
                if (ownerPeer != null && ProductionSupplyEngine.PeerSimulates(ownerPeer, at))
                {
                    return Status.Stale; // a live game owns it: its RPC_RequestOpen answers (and judges in-use)
                }
            }

            // Nobody can answer: the owner's game is out of range or gone, the chest is unowned, or the server owns it.
            // Engines must not write the item blob while the hand-over settles (ZdoInventoryIO.BeginHandover).
            ZdoInventoryIO.BeginHandover(zdo.m_uid, who.Peer.m_uid);
            ZDOMan.instance.ForceSendZDO(who.Peer.m_uid, zdo.m_uid);
            zdo.SetOwner(who.Peer.m_uid);
            WonderlandDebug.LogInfo($"[Alice] {who.Name}: handed {prefab!.name} {zdo.m_uid} at {at:F0} to them (owner was {(owner == 0L ? "nobody" : owner == ZNet.GetUID() ? "the server" : owner.ToString())}).");
            return Status.Ok;
        }

        public static Status Recover(ConnectedCharacter who, out Action<LinkWriter>? body)
        {
            body = null;
            Vector3 pos = who.Position;
            (int worldStacks, int worldItems) = ItemCache.GetSummary(pos, -1f);
            if (worldStacks == 0)
            {
                return Status.NotFound;
            }

            int claimed = ItemCache.ClaimAt(pos, RecoverNearRadius);
            if (claimed == 0)
            {
                claimed = ItemCache.ClaimAt(pos, -1f);
            }
            WonderlandDebug.LogAlways($"[CacheClaimControl] {who.Name} recovered {claimed} of {worldStacks} cached stack(s) ({worldItems} items) at {pos:F0} via Alice.");
            if (claimed == 0)
            {
                return Status.Insufficient;
            }
            ushort count = (ushort)Mathf.Clamp(claimed, 0, ushort.MaxValue);
            body = w => w.U16(count);
            return Status.Ok;
        }
    }
}
