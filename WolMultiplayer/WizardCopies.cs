using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: where the copies of the other players' wizards are. They walk, dash and cast by their players' inputs, and what is off from the host's
    // is taken back unseen (CopyPath). Before, each was put on the host's newest place 60 times a second, which is older than where it was by then: 41
    // steps back a minute without any delay, up to 1.4 units in a dash (smooth-versus 2026-12-28_00-04-02).
    // One that is hit, held or shoved has no way of its own: it goes where the host's goes, evenly. In all other states (dead, falling, flying back,
    // paused) it is put there as before.
    [ModFeature]
    internal static class WizardCopies
    {
        private static readonly CopyPath[] _paths = NewPaths();
        private static readonly float[] _hitAt = new float[NetManager.MaxSlots]; // unscaled time when it last went with the host's in a stun
        private static readonly Vector2[] _last = new Vector2[NetManager.MaxSlots], _lastCorrections = new Vector2[NetManager.MaxSlots];
        private static readonly Vector2[] _host = new Vector2[NetManager.MaxSlots];
        private static readonly float[] _heardAt = new float[NetManager.MaxSlots], _seenAt = new float[NetManager.MaxSlots]; // unscaled time
        private static readonly bool[] _hostStands = new bool[NetManager.MaxSlots]; // by its last two places
        private static readonly bool[] _follows = new bool[NetManager.MaxSlots], _wasFree = new bool[NetManager.MaxSlots], _moved = new bool[NetManager.MaxSlots];
        private static readonly bool[] _put = new bool[NetManager.MaxSlots]; // one that is hit, held or shoved was put on the host's place by the last news
        private static readonly int[] _moves = new int[NetManager.MaxSlots];
        private static readonly CastPlace[] _castAt = NewCastPlaces();
        private static readonly Player?[] _wizards = new Player?[NetManager.MaxSlots];
        private static readonly StoppedFlight[] _stopped = NewStopped();

        /// <summary>The copy is there as if it had gone there by itself (LeapPlaces). Put there in any other way it is back within a frame (StaysInPlace).</summary>
        internal static void GoesTo(Player copy, Vector2 at)
        {
            copy.rigidbody2D.position = at;
            copy.transform.position = new Vector3(at.x, at.y, copy.transform.position.z);
            _last[copy.playerID] = at;
            _lastCorrections[copy.playerID] = _paths[copy.playerID].AllCorrections;
        }

#if DEBUG
        internal static readonly int[] PutBack = new int[NetManager.MaxSlots]; // for wall-rises
        internal static readonly int[] Stopped = new int[NetManager.MaxSlots]; // for landing-cut: leaps that ended so
        /// <summary>For smooth: how often one that walked by itself had to be put on the host's place at once.</summary>
        internal static int Placed { get; private set; }
#endif

        private static StoppedFlight[] NewStopped()
        {
            var all = new StoppedFlight[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new StoppedFlight();
            return all;
        }

        // Its leap was cut by a blow, and the host's wizard is held where it is: see StoppedFlight.
        private static void StopsInTheAir(Player wizard, Vector2 host, bool hostStands)
        {
            int id = wizard.playerID;
            bool casts = wizard.fsm == null || wizard.fsm.currentState is Player.SkillState;
            bool flies = !casts && BeginPlaces.Flies(wizard);
            if (!_stopped[id].Hear(flies, flies ? Vector2.Distance(host, wizard.throwScript.targetPosition) : 0f, hostStands, Time.time)) return;
            _stopped[id].Clear();
            WizardFlights.EndAt(wizard.throwScript, host);
#if DEBUG
            Stopped[id]++;
#endif
            ThrottledLog.Info("leap-stopped", $"[Sync] P{id} was hit in a leap, and the host's wizard is held at {host}: its leap is over here too");
        }

        private static CastPlace[] NewCastPlaces()
        {
            var all = new CastPlace[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new CastPlace();
            return all;
        }

        /// <summary>How far the host's wizard has come since it began the cast that this copy is in.</summary>
        internal static Vector2 HostWentInCast(int id)
        {
            if (!IsCopy(id)) return Vector2.zero;
            _castAt[id].Since(Time.unscaledTime, out float x, out float y);
            return new Vector2(x, y);
        }

        private static CopyPath[] NewPaths()
        {
            var all = new CopyPath[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new CopyPath();
            return all;
        }

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(602, "copies of wizards", Look); // "player state" is 605

        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.FixedUpdate)),
            postfix: new HarmonyMethod(typeof(WizardCopies), nameof(Steps)));

        private static void OnSessionEnd()
        {
            for (int id = 0; id < _paths.Length; id++) Forget(id);
#if DEBUG
            System.Array.Clear(Stopped, 0, Stopped.Length);
#endif
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            for (int id = 0; id < _wizards.Length; id++)
                if (_wizards[id] == null) _wizards[id] = null; // Unity's null: a wizard that is gone
        }

        private static void Forget(int id)
        {
            _paths[id].Clear();
            _castAt[id].Clear();
            _stopped[id].Clear();
            _wizards[id] = null;
            _follows[id] = _wasFree[id] = _moved[id] = _hostStands[id] = _put[id] = false;
            _heardAt[id] = _hitAt[id] = float.MinValue;
        }

        private static bool IsCopy(int id) => NetManager.IsConnected && !NetManager.IsHost && id >= 0 && id < _paths.Length && id != NetManager.OwnSlot;

        /// <summary>Guest: a friend's wizard that is being brought back to where the host's is.</summary>
        internal static bool IsLed(int id) => IsCopy(id) && _paths[id].IsLed;

        /// <summary>That, or it goes where the host's is stunned, held or shoved.</summary>
        internal static bool GoesWithHosts(int id) => IsLed(id) || IsCopy(id) && _follows[id] && Time.unscaledTime - _heardAt[id] < GrabFollow.LateSec;

#if DEBUG
        /// <summary>By the last news of the host's wizard.</summary>
        internal static Vector2 HostsPlace(int id) => _host[id];
#endif

        /// <summary>What is still to be taken back of it.</summary>
        internal static Vector2 StillOff(int id) => IsCopy(id) ? _paths[id].Left : Vector2.zero;

        /// <summary>Somebody has put this wizard somewhere (PlayerStateSync.Place): its way before that says nothing any more.</summary>
        internal static void WasPlaced(Player wizard, Vector2 at)
        {
            int id = wizard.playerID;
            if (!IsCopy(id)) return;
            _paths[id].Clear();
            _last[id] = at;
            _lastCorrections[id] = _paths[id].AllCorrections;
        }

        private static bool ActsByItself(Player wizard) => wizard.fsm != null && (wizard.fsm.currentState is Player.SkillState || CopyPath.GoesByItself(wizard.fsm.currentStateName));

        /// <summary>News of the host's wizard.</summary>
        internal static void Hear(Player wizard, PlayerRow row)
        {
            int id = row.Slot;
            float now = Time.unscaledTime;
            var host = new Vector2(row.X, row.Y);
            bool known = ReferenceEquals(_wizards[id], wizard) && now - _heardAt[id] < CopyPlace.FreshSec;
            bool elsewhere = _moves[id] != row.Moves; // the host has put it somewhere else at once
            bool same = ReferenceEquals(_wizards[id], wizard);
            _hostStands[id] = known && Vector2.Distance(_host[id], host) < CopyPlace.Same;
            _wizards[id] = wizard;
            _moves[id] = row.Moves;
            if (elsewhere) WizardMoves.PutHere(id);
            _host[id] = host;
            _heardAt[id] = now;
            _castAt[id].Hear(row.X, row.Y, row.Casting >= 0 && !elsewhere, now);
            _follows[id] = false;
            bool wasPut = _put[id];
            _put[id] = false;
            // Before PlayerStateSync turns a flight to the host's place: until now that was where it was going to.
            bool flies = wizard.fsm != null && wizard.fsm.currentStateName == "TeleToLoc";
            if (FlightHome.EndsAtOnce(flies, same && elsewhere, row.Falling, row.Pulled, row.Dead)) PitReturn.EndFlight(wizard);
            if (same && elsewhere) BossRoomGathering.HostMoved(id, host);
            // One that falls or flies back is carried by another rule.
            StopsInTheAir(wizard, host, _hostStands[id] && !elsewhere && !row.Dead && !row.Falling && !row.Pulled && !flies);

            if (same && !elsewhere && !row.Dead && !row.Falling && row.Applied != 0 && Time.timeScale > 0f && wizard.rigidbody2D != null)
            {
                Vector2 here = wizard.transform.position;
                if (row.Held || row.Shoved || WizardHitSync.Reacting(wizard))
                {
                    if (WizardHitSync.Reacting(wizard)) _hitAt[id] = now;
                    if (Vector2.Distance(here, host) < CopyPath.FarOff)
                    {
                        _put[id] = CopyPath.FollowsAtOnce(Time.unscaledDeltaTime, wasPut);
                        if (_put[id]) PlayerStateSync.Place(wizard, host);
                        _follows[id] = _moved[id] = true;
                        _paths[id].Clear();
                        return;
                    }
                }
                else if (row.Casting >= 0 && WizardFlights.Covers(wizard) || LeapPlaces.HasYetToFly(wizard))
                {
                    _paths[id].Clear();
                    return;
                }
                else if (ActsByItself(wizard))
                {
                    Vector2 dash = wizard.fsm!.currentState is Player.BaseDashState ? wizard.movement.dashVector
                        : wizard.fsm.currentState is Player.SkillState ? CopyPath.WayOf(wizard.rigidbody2D.velocity) : Vector2.zero;
                    if (_paths[id].Hear(row.Applied, host, _hostStands[id], here, now, dash, NetManager.CastComes(id, row.Applied) || HeldCasts.IsToCome(id)
                        || PlayerStateSync.StandsByToCast(wizard, row.Casting, row.Met)) == CopyPath.Answer.Fine) return;
#if DEBUG
                    Placed++;
#endif
                    ThrottledLog.Info("copy-placed", $"[Sync] P{id} is put on the host's place: {Vector2.Distance(here, host):F1} units off, {wizard.fsm!.currentStateName}, at {here}, "
                        + $"stopped by a wall: {_paths[id].IsHeld}, near: {PlayerStateSync.Near(here, 1f)}");
                }
            }
            _moved[id] = false;
            PlayerStateSync.Place(wizard, host);
        }

        // Every frame, before the news.
        private static void Look()
        {
            var players = GameController.playerScripts;
            if (!NetManager.IsConnected || NetManager.IsHost || players == null || LoadingScreen.loading) return;
            for (int id = 0; id < _paths.Length && id < players.Length; id++)
            {
                var wizard = players[id];
                if (id == NetManager.OwnSlot || wizard == null || wizard.rigidbody2D == null || !ReferenceEquals(wizard, _wizards[id])) continue;
                bool free = PlayerStateSync.IsFree(wizard), stands = free && wizard.fsm.currentStateName == "Idle";
                float now = Time.unscaledTime;
                if (free && _wasFree[id] && PlayerStateSync.HostFree[id]) StaysInPlace(id, wizard, stands && _hostStands[id], now);
                if (ActsByItself(wizard))
                {
                    if (!_follows[id])
                    {
                        _paths[id].Record(NetManager.RemoteInputs[id].Seq, wizard.transform.position, now, stands, _moved[id]);
                        if (!stands) _moved[id] = false;
                    }
                }
                else _paths[id].Clear();
                NamesAShove(id, wizard, now);
                _wasFree[id] = free && !_follows[id];
                _last[id] = wizard.rigidbody2D.position;
                _lastCorrections[id] = _paths[id].AllCorrections;
                _seenAt[id] = now;
            }
        }

        // Only for the log. The copy of a wizard in the middle of a stroke went 1.9 units to the side in 0.1 s, and the host's did not (smooth 2026-12-29_15-29-02, 79.6 s, with a
        // knight and a ghoul beside it). The recording does not say what did that. Strokes only: a dash that is over has gone far and has no speed left.
        private static void NamesAShove(int id, Player wizard, float now)
        {
            const float Own = 2f, Least = 0.8f; // times as far as its speed takes it, and units
            if (_follows[id] || _moved[id] || !(wizard.fsm?.currentState is Player.MeleeAttackState)) return;
            Vector2 at = wizard.rigidbody2D.position, was = _last[id] + (_paths[id].AllCorrections - _lastCorrections[id]);
            float far = Vector2.Distance(at, was);
            if (far < Least + Own * wizard.rigidbody2D.velocity.magnitude * (now - _seenAt[id])) return;
            ThrottledLog.Info("copy-shoved", $"[Sync] P{id} was moved {far:F1} units in a stroke within {(now - _seenAt[id]) * 1000f:F0} ms: {wizard.fsm.currentStateName}, "
                + $"velocity {wizard.rigidbody2D.velocity}, from {was} to {at}, near: {PlayerStateSync.Near(was, 2f)}");
        }

        // The game's physics throws a wizard out of whatever becomes solid where it stands: the pillars of the earth boss, a boss that lands.
        // The host's is thrown its own way. So a copy that only stands or walks and was somewhere else a frame ago goes back there, and
        // follows the host's from there.
        private static void StaysInPlace(int id, Player wizard, bool stands, float now)
        {
            Vector2 at = wizard.rigidbody2D.position, was = _last[id] + (_paths[id].AllCorrections - _lastCorrections[id]);
            if (now - _heardAt[id] >= CopyPlace.FreshSec || !CopyPlace.Strays(Vector2.Distance(at, was), stands, now - _seenAt[id])) return;
            PlayerStateSync.ReportThrown(wizard, at, was);
            wizard.rigidbody2D.position = was;
            wizard.rigidbody2D.velocity = Vector2.zero;
            wizard.transform.position = new Vector3(was.x, was.y, wizard.transform.position.z);
#if DEBUG
            PutBack[id]++;
#endif
        }

        // In the physics step, where moving the body does not disturb its smoothing.
        private static void Steps(Player __instance)
        {
            int id = __instance.playerID;
            if (!IsCopy(id) || !ReferenceEquals(__instance, _wizards[id])) return;
            var body = __instance.rigidbody2D;
            if (body == null) return;
            float sec = PositionHistory.RealSec(Time.fixedDeltaTime, Time.timeScale);
            if (_follows[id] && Time.unscaledTime - _heardAt[id] < GrabFollow.LateSec)
            {
                body.velocity = Vector2.zero; // of the blow, or its state has begun to walk
                body.position += CopyPath.Follow(body.position, _host[id], sec);
            }
            else if (_paths[id].Left != Vector2.zero && ActsByItself(__instance) && !WizardFlights.Goes(__instance))
            {
                Vector2 step = _paths[id].TakeBack(sec, __instance.fsm.currentStateName == "Run" ? body.velocity.magnitude * Mathf.Min(1f, Time.timeScale) : 0f,
                    Time.unscaledTime - _hitAt[id] < CopyPath.AfterBlowSec);
                Vector2 stopped = StoppedByWall(__instance, step);
                if (stopped != Vector2.zero) _paths[id].WasStopped(stopped);
                body.position += step - stopped;
            }
        }

        private static readonly RaycastHit2D[] _walls = new RaycastHit2D[4];

        private static Vector2 StoppedByWall(Player wizard, Vector2 step)
        {
            var feet = wizard.floorContact != null ? wizard.floorContact.GetComponent<Collider2D>() : null;
            if (feet == null || !feet.enabled || feet.isTrigger || step == Vector2.zero) return Vector2.zero;
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(ChaosCollisions.layerAllWallAndObst);
            int count = feet.Cast(step, filter, _walls, step.magnitude, true);
            Vector2 stopped = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                if (Physics2D.GetIgnoreCollision(feet, _walls[i].collider)) continue;
                Vector2 part = CopyPath.StoppedPart(step, _walls[i].distance, _walls[i].normal);
                if (part.sqrMagnitude > stopped.sqrMagnitude) stopped = part;
            }
            return stopped;
        }
    }
}
