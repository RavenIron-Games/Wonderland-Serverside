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
    /// <summary>One stack the server asks its owner to hand over.</summary>
    public readonly struct OfferItem
    {
        public readonly uint Id;
        public readonly ZDOID Stack;

        public OfferItem(uint id, ZDOID stack)
        {
            Id = id;
            Stack = stack;
        }
    }

    /// <summary>One answer to an offer, as the owner's game gave it.</summary>
    public readonly struct OfferAnswer
    {
        public readonly uint OfferId;
        public readonly ZDOID Stack;
        public readonly bool Released;
        public readonly ushort OwnerRevision;
        public readonly uint DataRevision;
        public readonly byte Reason;

        public OfferAnswer(uint offerId, ZDOID stack, bool released, ushort ownerRevision, uint dataRevision, byte reason)
        {
            OfferId = offerId;
            Stack = stack;
            Released = released;
            OwnerRevision = ownerRevision;
            DataRevision = dataRevision;
            Reason = reason;
        }
    }

    /// <summary>One line of an aggregated "the vacuum put this in a chest" toast.</summary>
    public readonly struct MovedItem
    {
        public readonly string Item;
        public readonly ushort Amount;
        public readonly int ChestPrefab;
        public readonly byte Distance;

        public MovedItem(string item, ushort amount, int chestPrefab, byte distance)
        {
            Item = item;
            Amount = amount;
            ChestPrefab = chestPrefab;
            Distance = distance;
        }
    }

    /// <summary>What CompanionVacuum needs from the link. The real one is CompanionLink; the escrow-style test harness swaps in a fake.</summary>
    public interface IVacuumHost
    {
        /// <summary>The peer is paired with Alice and negotiated VacuumCoop, and the server will send it offers.</summary>
        bool PeerOffers(long peerUid);

        /// <summary>The server-known position of the peer's character (its ZDO), never anything the client says.</summary>
        bool TryCharacterPosition(long peerUid, out Vector3 position);

        bool SendOffers(long peerUid, List<OfferItem> offers);

        /// <summary>Paired VacuumCoop peers that want toasts, with their character positions.</summary>
        void ToastPeers(List<KeyValuePair<long, Vector3>> into);

        bool SendMoved(long peerUid, List<MovedItem> items);

        /// <summary>Tell one peer a chest's settings changed (ContainerPrefsChanged); null prefs = back to the defaults.</summary>
        bool SendPrefsChanged(long peerUid, ZDOID chest, ContainerPrefsData? prefs);
    }

    /// <summary>
    /// The vacuum half of the Alice link: owner-originated hand-over of ground stacks, the instant trigger,
    /// per-chest settings and the "moved" toasts. Semantics, and the reasoning for every line of the failure
    /// handling, are in docs/ALICE-M3-SERVER-SEMANTICS.md; the byte layouts are ALICE/Protocol (M3-VACUUM-WIRE.md).
    ///
    /// THE HAND-OVER IN ONE PARAGRAPH. Today the vacuum takes a stack a client owns by claiming it (SetOwner +
    /// revision lead + ForceSendZDO) and letting it settle for a second, because the owner's pickup is entirely
    /// client-side and the server cannot veto it. When that owner is an Alice player, the server instead asks
    /// the owner's game to hand the stack over (ReleaseOffer). The owner's game - which is the only machine that
    /// can pick the stack up - checks in one frame that the player is not on it, calls SetOwner(server) and
    /// ForceSendZDO, and answers with the owner/data revisions it now holds. The server moves the stack into the
    /// chest only in the frame its OWN copy of the ZDO shows owner == server with both revisions at least the
    /// answer's (<see cref="Proven"/>): the answer is a claim, the ZDO is the proof, and a client that lies, lags
    /// or dies can only ever make the server not move anything. Every other ending (refusal, silence, no proof,
    /// someone else got the stack) leaves the stack an ordinary stack for the unchanged claim path; the offer is a
    /// faster road to the same destination, never the only one, and never both roads at once.
    ///
    /// ZERO ITEM LOSS. No message here carries item data. The only step that removes a ground stack is the vacuum's
    /// existing one (chest committed first, ground ZDO destroyed after); this class changes who owns the ZDO
    /// when that step runs, and every failure path ends with the stack on the ground or in the chest.
    /// </summary>
    internal static class CompanionVacuum
    {
        // Timing and caps. Constants, not settings: they are the proof of the design, not tuning knobs.
        internal const float OfferAnswerSeconds = 1.5f;
        internal const float ProofWaitSeconds = 1.0f;
        internal const int MaxOpenOffersPerPeer = 24;
        internal const int MaxOffersPerPush = 16;
        internal const int StrikesBeforeMute = 3;
        internal const float MuteSeconds = 60f;
        internal const float StrikeWindowSeconds = 60f;
        internal const float NearPlayerNoOffer = 2.75f;
        private const float BackoffOther = 4f;
        private const float BackoffForgetSeconds = 300f;
        private const int MaxBackoffEntries = 4096;
        private const int MaxAcceptsPerFrame = 6;
        private const float NudgeMinGap = 2f;
        private const float NudgePendingSeconds = 1f;
        private const float NudgeMaxDistance = 64f;
        private const int MaxPendingNudges = 128;
        private const int MaxNudgeIdsPerRequest = 16;
        private const int NudgesPerFrame = 4;
        private const float NudgesPerSecond = 20f;
        private const float NudgeCoalesce = 2.5f;
        private const float ToastRange = 30f;
        private const float ToastInterval = 1f;
        private const int MaxToastEntries = 8;
        private const float StatsInterval = 600f;

        private static readonly float[] PlayerOnItBackoff = { 2f, 4f, 8f, 16f, 30f };

        // ---- PrefsField bits (ALICE/docs/M3-VACUUM-WIRE.md section 1)
        internal const byte FieldVacuum = 1;
        internal const byte FieldMode = 2;
        internal const byte FieldRadius = 4;
        internal const byte FieldFilter = 8;
        internal const byte FieldAll = 15;

        // ---- ReleaseReason values
        internal const byte ReasonPlayerOnIt = 1;
        internal const byte ReasonGone = 2;
        internal const byte ReasonNotOwner = 3;
        internal const byte ReasonBusy = 4;

        private enum Phase : byte
        {
            Offered,
            Answered,
        }

        private sealed class Offer
        {
            public uint Id;
            public ZDOID Stack;
            public long Peer;
            public ZDOID Chest;
            public float At;          // when it was queued, then when it was sent
            public float AnsweredAt;
            public Phase Phase;
            public bool Sent;
            public ushort OwnerRevision;
            public uint DataRevision;
        }

        private sealed class PeerState
        {
            public int Open;
            public int Strikes;
            public float LastStrikeAt = -1000f;
            public float MuteUntil;
            public readonly List<Offer> Outbox = new List<Offer>();
        }

        private struct Backoff
        {
            public float Until;
            public byte Level;
            public float LastAt;
        }

        private struct PendingNudge
        {
            public ZDOID Id;
            public long Peer;
            public float At;
        }

        private struct StagedMove
        {
            public ZDOID Chest;
            public Vector3 Position;
            public int Prefab;
            public string Item;
            public int Amount;
        }

        private static readonly Dictionary<ZDOID, Offer> _byStack = new Dictionary<ZDOID, Offer>();
        private static readonly Dictionary<uint, Offer> _byId = new Dictionary<uint, Offer>();
        private static readonly Dictionary<long, PeerState> _peers = new Dictionary<long, PeerState>();
        private static readonly Dictionary<ZDOID, Backoff> _backoff = new Dictionary<ZDOID, Backoff>();
        private static readonly List<Offer> _scratch = new List<Offer>();
        private static readonly List<KeyValuePair<ZDO, ZDOID>> _accepted = new List<KeyValuePair<ZDO, ZDOID>>();
        private static readonly List<ZDOID> _idScratch = new List<ZDOID>();
        private static uint _nextId;
        private static float _backoffPruneAt;

        private static readonly Dictionary<ZDOID, float> _nudgedAt = new Dictionary<ZDOID, float>();
        private static readonly List<PendingNudge> _pendingNudges = new List<PendingNudge>();
        private static readonly List<Vector3> _nudgeQueue = new List<Vector3>();
        private static float _nudgeTokens = NudgesPerSecond;

        private static readonly List<StagedMove> _staged = new List<StagedMove>();
        private static readonly Dictionary<(ZDOID, string), StagedMove> _movedPending = new Dictionary<(ZDOID, string), StagedMove>();
        private static float _toastAt;
        private static readonly List<KeyValuePair<long, Vector3>> _toastPeers = new List<KeyValuePair<long, Vector3>>();
        private static readonly List<MovedItem> _toastItems = new List<MovedItem>();

        // Session counters, logged every StatsInterval while anything happened (and read by the test harness).
        internal static int OffersSent, ReleasesAnswered, Refusals, Expired, NoProof, Superseded, Accepted, Nudges, ReleaseMoves;

        /// <summary>A hand-over ended with the stack in the chest (not merely proven): counted for the log and BarrkBOT.</summary>
        internal static void NoteReleaseMoved()
        {
            ReleaseMoves++;
            BarrkBotActivity.OnOwnerRelease();
        }
        private static int _lastStatsTotal;
        private static float _statsAt;

        /// <summary>The link behind the seam. Replaced by the test harness; the real host is set by CompanionLink.</summary>
        internal static IVacuumHost Host = new NullHost();

        private sealed class NullHost : IVacuumHost
        {
            public bool PeerOffers(long peerUid) => false;
            public bool TryCharacterPosition(long peerUid, out Vector3 position) { position = default; return false; }
            public bool SendOffers(long peerUid, List<OfferItem> offers) => false;
            public void ToastPeers(List<KeyValuePair<long, Vector3>> into) { }
            public bool SendMoved(long peerUid, List<MovedItem> items) => false;
            public bool SendPrefsChanged(long peerUid, ZDOID chest, ContainerPrefsData? prefs) => false;
        }

        // ------------------------------------------------------------------------------------------------ switches

        internal static bool VacuumOn => WonderlandConfig.VacuumEnabled?.Value == true && WonderlandConfig.AliceLinkVacuum?.Value == true;

        /// <summary>The server will make hand-over offers.</summary>
        internal static bool ReleaseOn => VacuumOn && WonderlandConfig.AliceLinkVacuumRelease?.Value == true;

        internal static bool NudgeOn => VacuumOn && WonderlandConfig.AliceLinkVacuumNudge?.Value == true;

        internal static bool PrefsOn => VacuumOn && WonderlandConfig.AliceLinkContainerPrefs?.Value == true;

        internal static bool ToastsOn => VacuumOn && WonderlandConfig.AliceLinkVacuumToasts?.Value == true;

        /// <summary>The u16 ParamKey.VacuumFlags: what this server will really do (Release 1, Nudge 2, Prefs 4, Toasts 8).</summary>
        internal static ushort Flags()
        {
            ushort f = 0;
            if (ReleaseOn) f |= 1;
            if (NudgeOn) f |= 2;
            if (PrefsOn) f |= 4;
            if (ToastsOn) f |= 8;
            return f;
        }

        // --------------------------------------------------------------------------------------- called by the vacuum

        /// <summary>An offer is open for this stack: the claim path must stay out until it has ended.</summary>
        public static bool IsPending(ZDOID stack)
        {
            return _byStack.Count > 0 && _byStack.ContainsKey(stack);
        }

        /// <summary>
        /// The vacuum is about to claim a stack a client owns for a chest that wants it. Returns true when an offer is
        /// open for the stack (made now, or already) so the claim must wait; false means "claim as always" - no Alice
        /// owner, the link or the feature is off, the stack lies where the owner's own auto-pickup would ask for it
        /// straight back, a recent refusal says to leave the offer for later, or the owner has stopped answering.
        /// </summary>
        public static bool TryOffer(ZDO ground, ZDO chest, long owner)
        {
            ZDOID stack = ground.m_uid;
            if (_byStack.ContainsKey(stack))
            {
                return true;
            }
            if (!ReleaseOn || !Host.PeerOffers(owner))
            {
                return false;
            }
            float now = Time.time;
            if (_backoff.TryGetValue(stack, out Backoff b) && now < b.Until)
            {
                return false; // refused lately: the ordinary claim path, and a new offer once the backoff is over
            }
            PeerState ps = Peer(owner);
            if (now < ps.MuteUntil)
            {
                return false;
            }
            if (!Host.TryCharacterPosition(owner, out Vector3 at))
            {
                return false; // no character to judge by: leave it to the ordinary path
            }
            Vector3 head = at + Vector3.up;
            if ((ground.GetPosition() - head).sqrMagnitude <= NearPlayerNoOffer * NearPlayerNoOffer)
            {
                return false; // the owner's own auto-pickup would ask for it straight back; its game would refuse
            }
            if (ps.Open >= MaxOpenOffersPerPeer)
            {
                return true; // that game is still working through a pile: this one waits for the next pass, no claim meanwhile
            }

            var offer = new Offer { Id = ++_nextId, Stack = stack, Peer = owner, Chest = chest.m_uid, At = now, Phase = Phase.Offered };
            _byStack[stack] = offer;
            _byId[offer.Id] = offer;
            ps.Open++;
            ps.Outbox.Add(offer);
            return true;
        }

        /// <summary>For the ZDO.SetOwner prefix: while an offer is open for a stack the SERVER already owns on its own copy
        /// (the owner's release has arrived), no passive hand-over (ReleaseNearbyZDOS, a stray release) may take it before
        /// the move. A player's pickup grace still wins, as everywhere. While the owner still owns the stack there is
        /// nothing to protect, and the shield dies with the offer (entries live at most ~2.5 s).</summary>
        public static bool ShouldHold(ZDO zdo, long targetUid)
        {
            if (_byStack.Count == 0 || !_byStack.ContainsKey(zdo.m_uid))
            {
                return false;
            }
            if (zdo.GetOwner() != ZDOMan.GetSessionID())
            {
                return false;
            }
            return !WaterBuoyancyEngine.HasPickupGrace(zdo.m_uid);
        }

        // -------------------------------------------------------------------------------------------------- per frame

        public static void OnUpdate(float dt)
        {
            bool prefsOn = PrefsOn && CompanionLink.IsActive;
            ContainerPrefs.Enabled = prefsOn;

            bool active = CompanionLink.IsActive && VacuumOn;
            if (!active)
            {
                if (_byStack.Count > 0 || _peers.Count > 0 || _pendingNudges.Count > 0 || _nudgeQueue.Count > 0 || _movedPending.Count > 0)
                {
                    Clear("link or vacuum cooperation switched off");
                }
                return;
            }
            if (!ReleaseOn && _byStack.Count > 0)
            {
                Clear("hand-over offers switched off");
            }

            float now = Time.time;
            if (_byStack.Count > 0 || _peers.Count > 0)
            {
                FlushOutboxes(now);
                if (_byStack.Count > 0)
                {
                    Progress(now);
                }
            }
            if (_pendingNudges.Count > 0 || _nudgeQueue.Count > 0)
            {
                DrainNudges(dt, now);
            }
            else
            {
                _nudgeTokens = Mathf.Min(NudgesPerSecond, _nudgeTokens + dt * NudgesPerSecond);
            }
            if (_movedPending.Count > 0)
            {
                FlushToasts(now);
            }
            if (now >= _backoffPruneAt)
            {
                _backoffPruneAt = now + 30f;
                PruneBackoff(now);
            }
            if (now - _statsAt >= StatsInterval)
            {
                _statsAt = now;
                LogStats();
            }
        }

        private static PeerState Peer(long uid)
        {
            if (!_peers.TryGetValue(uid, out PeerState? ps))
            {
                ps = new PeerState();
                _peers[uid] = ps;
            }
            return ps;
        }

        private static void FlushOutboxes(float now)
        {
            foreach (KeyValuePair<long, PeerState> entry in _peers)
            {
                PeerState ps = entry.Value;
                if (ps.Outbox.Count == 0)
                {
                    continue;
                }
                // Work on a copy: Remove() edits the outbox, and an offer that could not be sent must not shift the ones behind it.
                Offer[] batch = ps.Outbox.ToArray();
                ps.Outbox.Clear();
                int i = 0;
                while (i < batch.Length)
                {
                    int n = Math.Min(MaxOffersPerPush, batch.Length - i);
                    var items = new List<OfferItem>(n);
                    for (int k = 0; k < n; k++)
                    {
                        items.Add(new OfferItem(batch[i + k].Id, batch[i + k].Stack));
                    }
                    bool sent = Host.SendOffers(entry.Key, items);
                    if (sent)
                    {
                        WonderlandDebug.LogInfo($"[Alice] sent {n} hand-over offer(s) to peer {entry.Key} (offer ids {batch[i].Id} to {batch[i + n - 1].Id}).");
                    }
                    for (int k = 0; k < n; k++)
                    {
                        Offer o = batch[i + k];
                        if (sent)
                        {
                            o.Sent = true;
                            o.At = now; // the answer window runs from the send
                            OffersSent++;
                        }
                        else
                        {
                            Remove(o, "could not be sent"); // the peer is on its way out; no strike, nothing changed
                        }
                    }
                    i += n;
                }
            }
        }

        private static void Progress(float now)
        {
            _scratch.Clear();
            _scratch.AddRange(_byStack.Values);
            _accepted.Clear();
            long session = ZDOMan.GetSessionID();
            for (int i = 0; i < _scratch.Count; i++)
            {
                Offer o = _scratch[i];
                if (!_byStack.TryGetValue(o.Stack, out Offer? live) || live != o)
                {
                    continue; // removed by an earlier iteration
                }
                ZDO? z = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(o.Stack) : null;
                if (z == null || !z.IsValid())
                {
                    Remove(o, null); // picked up or destroyed meanwhile: nothing to hand over
                    continue;
                }
                long owner = z.GetOwner();
                bool someoneElse = owner != o.Peer && owner != session;
                if (someoneElse)
                {
                    Superseded++;
                    Remove(o, "superseded - " + (owner == 0L ? "unowned" : "owner " + owner));
                    continue;
                }
                if (o.Phase == Phase.Offered)
                {
                    if (o.Sent ? now - o.At > OfferAnswerSeconds : now - o.At > 2f * OfferAnswerSeconds)
                    {
                        if (o.Sent)
                        {
                            Expire(o, now, "no answer");
                        }
                        else
                        {
                            Remove(o, "never left the outbox"); // defensive: an unsent offer must never keep a stack off the claim path
                        }
                    }
                    continue;
                }
                // Answered: the answer is a claim, the ZDO is the proof.
                if (owner == session && Proven(o, z))
                {
                    if (_accepted.Count < MaxAcceptsPerFrame)
                    {
                        _accepted.Add(new KeyValuePair<ZDO, ZDOID>(z, o.Chest));
                        Accepted++;
                        WonderlandDebug.LogInfo($"[Alice] hand-over offer {o.Id} for {o.Stack} to peer {o.Peer}: proven by the server's own copy (owner revision {z.OwnerRevision}, data revision {z.DataRevision}); the vacuum moves it into chest {o.Chest} now.");
                        Remove(o, null);
                    }
                    continue; // over this frame's budget: the proof stands, the next frame takes it
                }
                if (now - o.AnsweredAt > ProofWaitSeconds)
                {
                    NoProof++;
                    Expire(o, now, owner == session ? "released, but its revisions did not arrive" : "released, but the server's copy never changed hands");
                }
            }
            if (_accepted.Count > 0)
            {
                VacuumEngine.AcceptReleases(_accepted);
                _accepted.Clear();
            }
        }

        /// <summary>The server's own copy of the stack shows what the owner's answer claims: owner == the server session and
        /// both revisions at least the answer's (OwnerRevision is a ushort, so wrap-aware). Anything less means the packet
        /// that carries the release has not been applied - or was ignored by the game, which only takes a client's owner
        /// change when its OwnerRevision is strictly newer (ZDOMan.RPC_ZDOData) - and nothing is moved.</summary>
        internal static bool Proven(ushort answerOwnerRevision, uint answerDataRevision, long ownerNow, long session, ushort ownerRevisionNow, uint dataRevisionNow)
        {
            if (ownerNow != session)
            {
                return false;
            }
            if ((ushort)(ownerRevisionNow - answerOwnerRevision) >= 0x8000)
            {
                return false; // behind the answer (modular compare)
            }
            return dataRevisionNow >= answerDataRevision;
        }

        private static bool Proven(Offer o, ZDO z)
        {
            return Proven(o.OwnerRevision, o.DataRevision, z.GetOwner(), ZDOMan.GetSessionID(), z.OwnerRevision, z.DataRevision);
        }

        private static void Expire(Offer o, float now, string why)
        {
            PeerState ps = Peer(o.Peer);
            if (now - ps.LastStrikeAt > StrikeWindowSeconds)
            {
                ps.Strikes = 0;
            }
            ps.Strikes++;
            ps.LastStrikeAt = now;
            Expired++;
            WonderlandDebug.LogInfo($"[Alice] hand-over offer {o.Id} for {o.Stack} to peer {o.Peer} ended: {why} (strike {ps.Strikes}); the stack takes the ordinary claim path.");
            if (ps.Strikes >= StrikesBeforeMute)
            {
                ps.Strikes = 0;
                ps.MuteUntil = now + MuteSeconds;
                WonderlandDebug.LogAlways($"[Alice] peer {o.Peer} left {StrikesBeforeMute} hand-over offers unanswered or unproven in a row - no more offers to it for {MuteSeconds:0} s (stacks it owns are claimed as for any player).");
            }
            Remove(o, null);
            SetBackoff(o.Stack, ReasonBusy, now); // no new offer for this stack for a few seconds: the next pass takes the ordinary claim path
        }

        private static void Remove(Offer o, string? why)
        {
            if (_byStack.TryGetValue(o.Stack, out Offer? cur) && cur == o)
            {
                _byStack.Remove(o.Stack);
            }
            _byId.Remove(o.Id);
            if (_peers.TryGetValue(o.Peer, out PeerState? ps))
            {
                if (ps.Open > 0)
                {
                    ps.Open--;
                }
                ps.Outbox.Remove(o);
            }
            if (why != null)
            {
                WonderlandDebug.LogInfo($"[Alice] hand-over offer {o.Id} for {o.Stack} to peer {o.Peer}: {why}.");
            }
        }

        // ------------------------------------------------------------------------------------------------- answers

        /// <summary>The owner's answers to one push, in order. Unknown ids are not an error (the offer may have ended
        /// already); an id that belongs to someone else, or never left the outbox, is audited and ignored.</summary>
        public static void OnAnswers(ZNetPeer peer, IList<OfferAnswer> answers)
        {
            long peerUid = peer.m_uid;
            float now = Time.time;
            for (int i = 0; i < answers.Count; i++)
            {
                OfferAnswer a = answers[i];
                if (!_byId.TryGetValue(a.OfferId, out Offer? o))
                {
                    continue;
                }
                if (o.Peer != peerUid || o.Stack != a.Stack || !o.Sent)
                {
                    RoutedRpcGate.FlagThrottled("AliceLink", peer, $"answered hand-over offer {a.OfferId} that is not theirs - ignored");
                    continue;
                }
                Peer(peerUid).Strikes = 0; // it answers: the link is alive, however it answered
                ReleasesAnswered++;
                if (!a.Released)
                {
                    Refusals++;
                    Remove(o, "refused (" + ReasonName(a.Reason) + ")");
                    SetBackoff(a.Stack, a.Reason, now);
                    continue;
                }
                if (o.Phase == Phase.Answered)
                {
                    continue; // a repeated answer changes nothing
                }
                o.Phase = Phase.Answered;
                o.AnsweredAt = now;
                o.OwnerRevision = a.OwnerRevision;
                o.DataRevision = a.DataRevision;
                _backoff.Remove(a.Stack); // a release starts the escalation over
            }
        }

        private static string ReasonName(byte reason)
        {
            switch (reason)
            {
                case ReasonPlayerOnIt: return "the player is on it";
                case ReasonGone: return "gone";
                case ReasonNotOwner: return "not the owner";
                case ReasonBusy: return "busy";
                default: return "no reason";
            }
        }

        private static void SetBackoff(ZDOID stack, byte reason, float now)
        {
            if (reason == ReasonGone)
            {
                _backoff.Remove(stack);
                return;
            }
            if (_backoff.Count >= MaxBackoffEntries && !_backoff.ContainsKey(stack))
            {
                PruneBackoff(now);
                if (_backoff.Count >= MaxBackoffEntries)
                {
                    return; // still full: this stack is simply offered again next pass
                }
            }
            _backoff.TryGetValue(stack, out Backoff b);
            float delay;
            if (reason == ReasonPlayerOnIt)
            {
                int level = now - b.LastAt > BackoffForgetSeconds ? 0 : b.Level;
                delay = PlayerOnItBackoff[Math.Min(level, PlayerOnItBackoff.Length - 1)];
                b.Level = (byte)Math.Min(level + 1, PlayerOnItBackoff.Length - 1);
            }
            else
            {
                delay = BackoffOther;
            }
            b.Until = now + delay;
            b.LastAt = now;
            _backoff[stack] = b;
        }

        private static void PruneBackoff(float now)
        {
            if (_backoff.Count == 0)
            {
                return;
            }
            _idScratch.Clear();
            foreach (KeyValuePair<ZDOID, Backoff> e in _backoff)
            {
                if (now > e.Value.Until && now - e.Value.LastAt > BackoffForgetSeconds)
                {
                    _idScratch.Add(e.Key);
                }
            }
            for (int i = 0; i < _idScratch.Count; i++)
            {
                _backoff.Remove(_idScratch[i]);
            }
        }

        // ------------------------------------------------------------------------------------------ peers and resets

        public static void OnPeerGone(long peerUid)
        {
            if (_peers.TryGetValue(peerUid, out PeerState? ps))
            {
                _scratch.Clear();
                foreach (Offer o in _byStack.Values)
                {
                    if (o.Peer == peerUid)
                    {
                        _scratch.Add(o);
                    }
                }
                for (int i = 0; i < _scratch.Count; i++)
                {
                    Remove(_scratch[i], null);
                }
                _peers.Remove(peerUid);
            }
            for (int i = _pendingNudges.Count - 1; i >= 0; i--)
            {
                if (_pendingNudges[i].Peer == peerUid)
                {
                    _pendingNudges.RemoveAt(i);
                }
            }
        }

        public static void Clear(string why)
        {
            LogStats(); // the tally so far, once, when the link stops (it is otherwise only logged every ten minutes while anything happens)
            if (_byStack.Count > 0)
            {
                WonderlandDebug.LogInfo($"[Alice] dropped {_byStack.Count} open hand-over offer(s): {why}.");
            }
            _byStack.Clear();
            _byId.Clear();
            _peers.Clear();
            _pendingNudges.Clear();
            _nudgeQueue.Clear();
            _staged.Clear();
            _movedPending.Clear();
        }

        // -------------------------------------------------------------------------------------------------- nudge

        /// <summary>VacuumNudge: ids of ground drops the owner's game just created. Each is accepted only if the ZDO is a loose
        /// item that peer owns, within NudgeMaxDistance of its character; the position the server looks at is the ZDO's, never
        /// the client's. Returns how many ids were accepted (including ones the ZDO packet has not delivered yet, which wait
        /// up to a second). A nudge only causes a LOOK - every rule of the ordinary pass still decides what moves.</summary>
        public static int OnNudge(ConnectedCharacter who, IList<ZDOID> ids)
        {
            if (!NudgeOn || ZDOMan.instance == null)
            {
                return 0;
            }
            float now = Time.time;
            int accepted = 0;
            int n = Math.Min(ids.Count, MaxNudgeIdsPerRequest);
            for (int i = 0; i < n; i++)
            {
                ZDOID id = ids[i];
                if (_nudgedAt.TryGetValue(id, out float last) && now - last < NudgeMinGap)
                {
                    continue;
                }
                ZDO? z = ZDOMan.instance.GetZDO(id);
                if (z == null)
                {
                    if (_pendingNudges.Count < MaxPendingNudges)
                    {
                        _pendingNudges.Add(new PendingNudge { Id = id, Peer = who.Peer.m_uid, At = now });
                        accepted++;
                    }
                    continue;
                }
                if (AcceptNudge(who.Peer.m_uid, who.Position, z, now))
                {
                    accepted++;
                }
            }
            Nudges += accepted;
            return accepted;
        }

        private static bool AcceptNudge(long peer, Vector3 characterAt, ZDO z, float now)
        {
            if (!z.IsValid() || z.GetOwner() != peer || !VacuumEngine.IsGroundItemPrefab(z.GetPrefab()) || VacuumEngine.IsPlacedItem(z))
            {
                return false;
            }
            Vector3 at = z.GetPosition();
            if ((at - characterAt).sqrMagnitude > NudgeMaxDistance * NudgeMaxDistance)
            {
                return false;
            }
            if (_nudgedAt.Count > 4096)
            {
                _nudgedAt.Clear();
            }
            _nudgedAt[z.m_uid] = now;
            for (int i = 0; i < _nudgeQueue.Count; i++)
            {
                if ((_nudgeQueue[i] - at).sqrMagnitude <= NudgeCoalesce * NudgeCoalesce)
                {
                    return true; // a look at that spot is already queued
                }
            }
            if (_nudgeQueue.Count < 64)
            {
                _nudgeQueue.Add(at);
            }
            return true;
        }

        private static void DrainNudges(float dt, float now)
        {
            for (int i = _pendingNudges.Count - 1; i >= 0; i--)
            {
                PendingNudge p = _pendingNudges[i];
                ZDO? z = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(p.Id) : null;
                if (z != null)
                {
                    _pendingNudges.RemoveAt(i);
                    ZNetPeer? peer = ZNet.instance != null ? ZNet.instance.GetPeer(p.Peer) : null;
                    if (peer != null && !peer.m_characterID.IsNone())
                    {
                        ZDO? character = ZDOMan.instance!.GetZDO(peer.m_characterID);
                        if (character != null && character.IsValid())
                        {
                            AcceptNudge(p.Peer, character.GetPosition(), z, now);
                        }
                    }
                }
                else if (now - p.At > NudgePendingSeconds)
                {
                    _pendingNudges.RemoveAt(i); // the ZDO never arrived: the regular pass will find it
                }
            }

            _nudgeTokens = Mathf.Min(NudgesPerSecond, _nudgeTokens + dt * NudgesPerSecond);
            int done = 0;
            while (_nudgeQueue.Count > 0 && done < NudgesPerFrame && _nudgeTokens >= 1f)
            {
                Vector3 at = _nudgeQueue[0];
                _nudgeQueue.RemoveAt(0);
                _nudgeTokens -= 1f;
                done++;
                VacuumEngine.NudgeAround(at);
            }
            if (_nudgeQueue.Count > 32)
            {
                _nudgeQueue.RemoveRange(0, _nudgeQueue.Count - 32); // a flood: the regular pass catches what this drops
            }
        }

        // --------------------------------------------------------------------------------------------- chest settings

        private static Status CheckChest(ConnectedCharacter who, ZDOID chest, out ZDO? zdo)
        {
            zdo = null;
            if (chest.IsNone() || ZDOMan.instance == null || ZNetScene.instance == null)
            {
                return Status.BadRequest;
            }
            zdo = ZDOMan.instance.GetZDO(chest);
            if (zdo == null || !zdo.IsValid() || !ContainerRegistry.IsContainerPrefab(zdo.GetPrefab()))
            {
                return Status.NotFound;
            }
            float range = CompanionLink.OpenRange;
            if ((zdo.GetPosition() - who.Position).sqrMagnitude > range * range)
            {
                return Status.OutOfRange;
            }
            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            Container template = prefab != null ? ContainerRegistry.ResolveTemplate(prefab) : null;
            if (template == null || !ContainerRows.IsPlayerBuilt(prefab))
            {
                return Status.NotFound; // a tombstone, a treasure or dungeon chest, a cargo crate: not a chest a player set up
            }
            return ContainerAccess.Allows(zdo, template, who.PlayerId) ? Status.Ok : Status.Denied;
        }

        /// <summary>QueryContainerPrefs: what is stored for the chest (the defaults when nothing is). The player must be able
        /// to open the chest (privacy, guard stone) and stand within AliceLinkOpenRange of it; canEdit is then always true.</summary>
        public static Status QueryPrefs(ConnectedCharacter who, ZDOID chest, out ContainerPrefsData prefs)
        {
            prefs = ContainerPrefsData.Default;
            if (!PrefsOn)
            {
                return Status.Disabled;
            }
            Status s = CheckChest(who, chest, out _);
            if (s != Status.Ok)
            {
                return s;
            }
            prefs = ContainerPrefs.Stored(chest);
            return Status.Ok;
        }

        /// <summary>SetContainerPrefs: only the fields whose mask bit is set are applied, over what is stored (mask All = the
        /// whole record). The reply is the record AS STORED - clamped, de-duplicated, sorted. A record equal to the defaults is
        /// removed. Idempotent, never a toggle.</summary>
        public static Status SetPrefs(ConnectedCharacter who, ZDOID chest, byte mask, bool vacuumOn, byte mode, float radius, IList<string> filter, out ContainerPrefsData stored)
        {
            stored = ContainerPrefsData.Default;
            if (!PrefsOn)
            {
                return Status.Disabled;
            }
            if (mask == 0 || (mask & ~FieldAll) != 0)
            {
                return Status.BadRequest;
            }
            if ((mask & FieldMode) != 0 && mode > (byte)ChestVacuumMode.CatchAll)
            {
                return Status.BadRequest;
            }
            if ((mask & FieldRadius) != 0 && (float.IsNaN(radius) || float.IsInfinity(radius) || radius < 0f))
            {
                return Status.BadRequest;
            }
            if ((mask & FieldFilter) != 0)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < filter.Count; i++)
                {
                    string t = filter[i] ?? "";
                    if (!t.StartsWith("$", StringComparison.Ordinal) || !ContainerPrefs.IsValidToken(t.Trim()))
                    {
                        return Status.BadRequest;
                    }
                    seen.Add(t.Trim());
                }
                if (seen.Count > ContainerPrefs.MaxFilter)
                {
                    return Status.BadRequest;
                }
            }
            Status s = CheckChest(who, chest, out _);
            if (s != Status.Ok)
            {
                return s;
            }

            ContainerPrefsData current = ContainerPrefs.Stored(chest);
            bool v = (mask & FieldVacuum) != 0 ? vacuumOn : current.Vacuum;
            byte m = (mask & FieldMode) != 0 ? mode : (byte)current.Mode;
            float r = (mask & FieldRadius) != 0 ? ClampRadius(radius) : current.Radius;
            IEnumerable<string> f = (mask & FieldFilter) != 0 ? filter : (IEnumerable<string>)current.Filter;
            if (!ContainerPrefsData.TryCreate(v, m, r, f, out ContainerPrefsData next))
            {
                return Status.BadRequest;
            }
            bool changed = ContainerPrefs.Set(chest, next);
            stored = ContainerPrefs.Stored(chest);
            if (changed)
            {
                WonderlandDebug.LogAlways($"[Alice] {who.Name} set vacuum settings of chest {chest}: vacuum {(stored.Vacuum ? "on" : "OFF")}, {stored.Mode}, radius {(stored.Radius > 0f ? stored.Radius.ToString("0.#") + " m" : "default")}, {stored.Filter.Length} filter entr{(stored.Filter.Length == 1 ? "y" : "ies")} ({ContainerPrefs.Count} chest(s) with settings, {ContainerPrefs.SinkCount} sink(s)).");
            }
            return Status.Ok;
        }

        // ------------------------------------------------------------------------------ ContainerPrefsChanged

        private const float PrefsPushRange = 64f;

        /// <summary>ContainerPrefs.Changed: another player edited a chest this peer may be showing. Sent to paired VacuumCoop peers within
        /// 64 m of the chest (the editor included - their window shows the stored record anyway), only while the settings are in force.</summary>
        public static void OnPrefsChanged(ZDOID chest, ContainerPrefsData? prefs)
        {
            if (!PrefsOn || !CompanionLink.IsActive || ZDOMan.instance == null)
            {
                return;
            }
            ZDO? zdo = ZDOMan.instance.GetZDO(chest);
            if (zdo == null || !zdo.IsValid())
            {
                return;
            }
            Vector3 at = zdo.GetPosition();
            _prefsPeers.Clear();
            Host.ToastPeers(_prefsPeers); // paired VacuumCoop peers with their character positions
            for (int i = 0; i < _prefsPeers.Count; i++)
            {
                if ((_prefsPeers[i].Value - at).sqrMagnitude <= PrefsPushRange * PrefsPushRange)
                {
                    Host.SendPrefsChanged(_prefsPeers[i].Key, chest, prefs);
                }
            }
        }

        private static readonly List<KeyValuePair<long, Vector3>> _prefsPeers = new List<KeyValuePair<long, Vector3>>();

        // ---------------------------------------------------------------------------------------------- wire handlers

        internal static ContainerPrefsMsg ToMsg(ContainerPrefsData d)
        {
            return new ContainerPrefsMsg
            {
                VacuumOn = d.Vacuum,
                Mode = (AliceLink.VacuumMode)(byte)d.Mode,
                Radius = DisplayRadius(d.Radius),
                Filter = new List<string>(d.Filter),
            };
        }

        /// <summary>Op VacuumNudge. Reply Ok + u8 accepted.</summary>
        public static Status HandleNudge(ConnectedCharacter who, LinkReader r, out Action<LinkWriter>? body)
        {
            body = null;
            VacuumNudgeReq req = VacuumNudgeReq.Read(r);
            if (!NudgeOn)
            {
                return Status.Disabled;
            }
            if (req.Ids.Count == 0)
            {
                return Status.BadRequest;
            }
            var ids = new List<ZDOID>(req.Ids.Count);
            foreach (ZdoRef z in req.Ids)
            {
                if (!z.IsNone)
                {
                    ids.Add(new ZDOID(z.User, z.Id));
                }
            }
            byte accepted = (byte)Math.Min(255, OnNudge(who, ids));
            body = w => new VacuumNudgeReply { Accepted = accepted }.Write(w);
            return Status.Ok;
        }

        /// <summary>Op QueryContainerPrefs. Reply Ok + canEdit + the record (the defaults for a chest with none).</summary>
        public static Status HandleQuery(ConnectedCharacter who, LinkReader r, out Action<LinkWriter>? body)
        {
            body = null;
            QueryContainerPrefsReq req = QueryContainerPrefsReq.Read(r);
            Status s = QueryPrefs(who, new ZDOID(req.Id.User, req.Id.Id), out ContainerPrefsData prefs);
            if (s != Status.Ok)
            {
                return s;
            }
            var view = new ContainerPrefsView { CanEdit = true, Prefs = ToMsg(prefs) };
            body = w => view.Write(w);
            return Status.Ok;
        }

        /// <summary>Op SetContainerPrefs. Reply Ok + the record AS STORED.</summary>
        public static Status HandleSet(ConnectedCharacter who, LinkReader r, out Action<LinkWriter>? body)
        {
            body = null;
            SetContainerPrefsReq req = SetContainerPrefsReq.Read(r);
            Status s = SetPrefs(who, new ZDOID(req.Id.User, req.Id.Id), (byte)req.Mask, req.Prefs.VacuumOn, (byte)req.Prefs.Mode, req.Prefs.Radius, req.Prefs.Filter, out ContainerPrefsData stored);
            if (s != Status.Ok)
            {
                return s;
            }
            ContainerPrefsMsg msg = ToMsg(stored);
            body = w => msg.Write(w);
            return Status.Ok;
        }

        /// <summary>What a client is shown: a stored radius is capped at the admin's CURRENT VacuumRadius, because that is what the engine
        /// will use (an admin may have lowered it after the player set theirs). 0 stays 0 = "the server's own radius".</summary>
        private static float DisplayRadius(float stored)
        {
            if (stored <= 0f)
            {
                return 0f;
            }
            return Mathf.Min(stored, Mathf.Max(2f, WonderlandConfig.VacuumRadius?.Value ?? 10f));
        }

        private static float ClampRadius(float radius)
        {
            if (radius <= 0f)
            {
                return 0f;
            }
            float admin = Mathf.Max(2f, WonderlandConfig.VacuumRadius?.Value ?? 10f);
            return Mathf.Clamp(radius, 2f, admin);
        }

        // ---------------------------------------------------------------------------------------------------- toasts

        /// <summary>The vacuum put a stack into a chest (not yet written): remembered until CommitMoved says the chest write succeeded.</summary>
        public static void StageMoved(ZDO chest, string item, int amount)
        {
            if (!ToastsOn || amount <= 0 || !CompanionLink.IsActive)
            {
                return;
            }
            _staged.Add(new StagedMove { Chest = chest.m_uid, Position = chest.GetPosition(), Prefab = chest.GetPrefab(), Item = item, Amount = amount });
        }

        public static void CommitMoved()
        {
            if (_staged.Count == 0)
            {
                return;
            }
            for (int i = 0; i < _staged.Count; i++)
            {
                StagedMove m = _staged[i];
                var key = (m.Chest, m.Item);
                if (_movedPending.TryGetValue(key, out StagedMove have))
                {
                    m.Amount += have.Amount;
                }
                _movedPending[key] = m;
            }
            _staged.Clear();
        }

        public static void DiscardMoved()
        {
            _staged.Clear();
        }

        private static void FlushToasts(float now)
        {
            if (now - _toastAt < ToastInterval)
            {
                return;
            }
            _toastAt = now;
            _toastPeers.Clear();
            Host.ToastPeers(_toastPeers);
            if (_toastPeers.Count > 0)
            {
                for (int p = 0; p < _toastPeers.Count; p++)
                {
                    _toastItems.Clear();
                    Vector3 at = _toastPeers[p].Value;
                    foreach (StagedMove m in _movedPending.Values)
                    {
                        float d = (m.Position - at).magnitude;
                        if (d > ToastRange)
                        {
                            continue;
                        }
                        _toastItems.Add(new MovedItem(m.Item, (ushort)Math.Min(m.Amount, ushort.MaxValue), m.Prefab, (byte)Math.Min(255, Mathf.RoundToInt(d))));
                    }
                    if (_toastItems.Count == 0)
                    {
                        continue;
                    }
                    if (_toastItems.Count > MaxToastEntries)
                    {
                        _toastItems.Sort((a, b) => b.Amount.CompareTo(a.Amount));
                        _toastItems.RemoveRange(MaxToastEntries, _toastItems.Count - MaxToastEntries);
                    }
                    Host.SendMoved(_toastPeers[p].Key, _toastItems);
                }
            }
            _movedPending.Clear(); // a toast is cosmetic: whatever nobody was near to see is simply dropped
        }

        // ---------------------------------------------------------------------------------------------------- stats

        private static void LogStats()
        {
            int total = OffersSent + ReleasesAnswered + Refusals + Expired + NoProof + Superseded + Accepted + Nudges;
            if (total == _lastStatsTotal)
            {
                return;
            }
            _lastStatsTotal = total;
            WonderlandDebug.LogAlways($"[Alice] vacuum cooperation so far: {OffersSent} offer(s) sent, {ReleasesAnswered} answered, {Accepted} moved on proof, {Refusals} refused, {Expired} expired ({NoProof} without proof), {Superseded} taken by another player, {Nudges} nudge(s); {ContainerPrefs.Count} chest(s) with settings.");
        }
    }
}
