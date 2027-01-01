using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A homing missile that has touched somebody homes no more and flies on until its time is up or a wall comes. Its way is the one it had in that moment, and so close to its
    // target that way swings round from frame to frame: the missiles burst up to 6.7 units apart (moments-versus 2026-12-29_01-33-56, 117.0 s). In versus it can
    // touch another wizard on that way. So the host says where the first touch was and where to the missile flies on (Rebound), and a guest's goes on along that way.
    // It also says where and when each missile ended, and a guest's ends there. A wall or the clock ended it on each screen by that screen's own frames, 0.48 s apart in slow motion
    // (moments-random-versus 2026-12-30_11-42-09, 328.9 s), and up to 15 units (playthrough-earth 2026-12-30_14-49-56, 1058 s).
    // And a guest's sets off only at the host's word (ShotTargetSync). In that round, 329.5 s, a wizard was 7.0 units from a missile that reaches 7: it set off on both guests and burst at
    // a wall, 20 units from the host's, which circled on for five seconds.
    [ModFeature]
    internal static class MissilesPast
    {
        private const float KeptSec = 10f;

        private sealed class Flight
        {
            public HomingMissile It = null!;
            public int Id;
            public float Born, TouchedAt = -1f, LeftAtTouch; // how long it still had to fly then; below 0: it had not set off
            public bool IsAsTold;
            public Vector2 TouchedFrom;
            public Rebound? Told; // guest: before its own touch
            public bool KnowsItsWay; // guest: the host has said where it struck
            public readonly MissileEnd End = new MissileEnd(); // guest
            public HostsWord.Flight Before; // it stands and waits for its end
            public bool Stands, MetWall; // a wall stopped it here, with its spark
        }

        private static readonly List<Flight> _flights = new List<Flight>();

        private static readonly MethodInfo Touches = AccessTools.DeclaredMethod(typeof(HomingMissile), "OnTargetHit");
        private static readonly AccessTools.FieldRef<HomingMissile, TargetInfo?> Target = AccessTools.FieldRefAccess<HomingMissile, TargetInfo?>("closestTargetInfo");
        private static readonly AccessTools.FieldRef<HomingMissile, bool> Homes = AccessTools.FieldRefAccess<HomingMissile, bool>("isHoming");
        private static readonly AccessTools.FieldRef<HomingMissile, bool> Circles = AccessTools.FieldRefAccess<HomingMissile, bool>("orbitMode");
        private static readonly AccessTools.FieldRef<HomingMissile, float> Reach = AccessTools.FieldRefAccess<HomingMissile, float>("homingRadius");
#if DEBUG
        internal static Action<int, Vector2>? Ended; // missile-cloud: which, and where
#endif
        private static HomingMissile? _looks; // guest: in its Update, where it may find somebody by itself

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_flights, flight => flight.It == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(MissilesPast), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(HomingMissile), "Start"), postfix: Own(nameof(Started)));
            h.Patch(Touches, postfix: Own(nameof(Touched)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HomingMissile), "Update"), prefix: Own(nameof(Looks)), postfix: Own(nameof(Flies)), finalizer: Own(nameof(HasLooked)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HomingMissile), "StartHoming"), prefix: Own(nameof(MaySetOff)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HomingMissile), "ResetProjectile"), prefix: Own(nameof(MayEnd)));
        }

        private static bool IsOwn(HomingMissile it) => it.parentEntity is Player wizard && wizard.playerID == NetManager.OwnSlot;

        private static Flight? Of(HomingMissile it) => _flights.Find(f => ReferenceEquals(f.It, it));

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _flights.Clear();
            _looks = null;
        }

        private static void Looks(HomingMissile __instance)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) _looks = __instance;
        }

        private static void HasLooked() => _looks = null;

        // The game has found somebody in reach and let it out of its circle just before. At the host's word ShotTargetSync calls this too, outside of Update.
        private static bool MaySetOff(HomingMissile __instance)
        {
            var flight = Of(__instance);
            if (flight != null && ReferenceEquals(_looks, __instance))
            {
                var target = Target(__instance);
                float far = target?.entity == null ? float.MaxValue : Vector2.Distance(__instance.transform.position, target.entity.transform.position);
                if (!MissileEnd.MaySetOff(IsOwn(__instance), ShotTargetSync.HasWord(__instance), far, Reach(__instance)))
                {
                    Circles(__instance) = true;
                    Target(__instance) = null;
                    ThrottledLog.Info("missiles-circle", $"[Missile] somebody is in reach here, {far:F1} of {Reach(__instance):F0} units away: it circles on until the host's sets off", burst: 5);
                    return false;
                }
            }
            if (flight != null) FliesAgain(flight);
            return true;
        }

        private static bool MayEnd(HomingMissile __instance)
        {
            if (!NetManager.SessionActive || ShotTakeBack.IsEnding(__instance)) return true;
            var flight = Of(__instance);
            if (flight == null) return true;
            bool atWall = ReferenceEquals(WallContacts.AtWall, __instance);
            Vector2 at = __instance.transform.position;
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = flight.Id, Target = Rebound.Nobody, EnemyId = atWall ? Rebound.AtWall : Rebound.Gone, X = at.x, Y = at.y }));
#if DEBUG
                Ended?.Invoke(flight.Id, at);
#endif
                return true;
            }
            if (!flight.End.MayEnd(flight.KnowsItsWay && IsOwn(__instance), Time.time, HostsWord.FlightLeft(__instance) + HostsWord.PatienceSec, HostsWord.ReadAt, HostsWord.WhileSilent))
            {
                flight.MetWall |= atWall;
                if (!Circles(__instance) && !flight.Stands)
                {
                    flight.Before = HostsWord.FlightOf(__instance);
                    flight.Stands = true;
                    HostsWord.StopBlow(__instance);
                    HostsWord.StandStill(__instance);
                }
                return false;
            }
            if (flight.End.IsTold) PutAtEnd(flight, atWall || flight.MetWall);
            else FliesAgain(flight);
#if DEBUG
            Ended?.Invoke(flight.Id, __instance.transform.position);
#endif
            return true;
        }

        private static void FliesAgain(Flight flight)
        {
            flight.End.FliesAgain();
            if (flight.Stands)
            {
                HostsWord.GoOn(flight.It, flight.Before);
                HostsWord.BlowAgain(flight.It);
            }
            flight.Stands = false;
        }

        // The game's own end then makes the burst and the sound there.
        private static void PutAtEnd(Flight flight, bool metWall)
        {
            var it = flight.It;
            FliesAgain(flight);
            it.transform.position = new Vector3(flight.End.X, flight.End.Y, it.transform.position.z);
            if (!flight.End.AtWall || metWall) return;
            LastWalls.Meets(it); // so that it does not show that wall as well
            ReboundSync.StruckWallAt(it, LastWalls.PlaceOf(it));
            if (!string.IsNullOrEmpty(it.impactAudioID)) SoundManager.PlayAudioWithDistance(it.impactAudioID, it.transform.position, null, 24f, -1f, 1f, false);
        }

        private static void Started(HomingMissile __instance)
        {
            int id = NetManager.SessionActive ? AttackDice.SeedOf(__instance) : 0;
            _flights.RemoveAll(f => f.It == null && Time.time - f.Born > KeptSec);
            if (id != 0 && !_flights.Exists(f => ReferenceEquals(f.It, __instance))) _flights.Add(new Flight { It = __instance, Id = id, Born = Time.time });
        }

        private static void Touched(HomingMissile __instance)
        {
            var flight = _flights.Find(f => ReferenceEquals(f.It, __instance));
            if (flight == null || flight.TouchedAt >= 0f) return; // it keeps its way at a second one
            flight.TouchedAt = Time.time;
            flight.TouchedFrom = __instance.transform.position;
            flight.LeftAtTouch = Circles(__instance) ? -1f : HostsWord.FlightLeft(__instance); // one that has not set off yet has the clock of its circles
            if (NetManager.IsHost)
            {
                Vector2 at = __instance.transform.position;
                byte way = Heading.Of(__instance.moveVector.x, __instance.moveVector.y);
                if (way != 0) NetManager.SendMsg(MsgType.Rebound, ReboundWire.Write(new Rebound { Flight = flight.Id, Nth = 1, Target = Rebound.Nobody, EnemyId = MissileEnd.Say(flight.LeftAtTouch), X = at.x, Y = at.y, Way = way }));
            }
            else if (flight.Told is Rebound word) GoesOn(flight, word);
        }

        // Guest, for each missile in each frame: no memory here. Its target fell before it was there, mostly by the host's own missiles, which were a little sooner. Then it touches
        // nobody, and the host's word waited for a touch that never came.
        private static void Flies(HomingMissile __instance)
        {
            for (int i = 0; i < _flights.Count; i++)
            {
                var flight = _flights[i];
                if (!ReferenceEquals(flight.It, __instance)) continue;
                EndsAsTheHosts(flight);
                if (flight.Told == null || flight.TouchedAt >= 0f) return;
                if (!Homes(__instance) || __instance.flagForReset || !IsLost(Target(__instance))) return;
                TouchesAsTold(flight, flight.Told.Value);
                return;
            }
        }

        private static void TouchesAsTold(Flight flight, Rebound word)
        {
            var it = flight.It;
            flight.IsAsTold = true; // this touch is the host's, whatever this one still had to fly
            it.transform.position = new Vector3(word.X, word.Y, it.transform.position.z);
            Touches.Invoke(it, new object?[] { null }); // its flash there, and Touched
        }

        // One that waits asks again and again by itself only if its time was up, not if a wall stopped it.
        private static void EndsAsTheHosts(Flight flight)
        {
            var it = flight.It;
            if (!it.gameObject.activeInHierarchy) return;
            Vector2 at = it.transform.position;
            if (flight.End.Waits || flight.End.IsDue(!Homes(it) && !Circles(it), at.x, at.y, it.moveVector.x, it.moveVector.y, Time.time)) it.ResetProjectile();
        }

        // As HomingMissile.Update asks before it turns to its target.
        private static bool IsLost(TargetInfo? target) => target == null || target.hurtBoxTransform == null || target.entity == null || target.entity.currentStateName == null
            || target.entity.currentStateName.Contains("Dead") || target.entity.currentStateName.Contains("Fall");

        /// <summary>Guest, from ReboundSync: the host's word. False: it is not about a missile.</summary>
        internal static bool Show(Rebound word)
        {
            var flight = _flights.Find(f => f.Id == word.Flight);
            if (flight == null) return false;
            if (word.IsGone || word.IsAtWall) flight.End.Told(word.X, word.Y, word.IsAtWall, Time.time);
            else if (flight.TouchedAt >= 0f) GoesOn(flight, word);
            else
            {
                flight.Told = word; // it goes for the same one and is about to touch it, or Flies sees that it cannot
                if (flight.Stands) TouchesAsTold(flight, word); // it touches nobody by itself any more
            }
            return true;
        }

        private static void GoesOn(Flight flight, Rebound word)
        {
            flight.Told = null;
            // Whom it hunted was put elsewhere between the two touches: the own one was 0.1 s before the host's, and it ended 2.5 units further on (spells-fire 2026-12-31_00-56-38, 249.5 s).
            float apart = Vector2.Distance(flight.TouchedFrom, new Vector2(word.X, word.Y));
            float since = Time.time - flight.TouchedAt, leftThere = MissileEnd.Said(word.EnemyId);
            bool same = MissileEnd.IsSameTouch(apart, flight.IsAsTold ? leftThere : flight.LeftAtTouch, leftThere);
            flight.KnowsItsWay = same;
            var it = flight.It;
            if (it == null || !it.gameObject.activeInHierarchy || it.flagForReset) return; // over here already
            Heading.Read(word.Way, out float x, out float y);
            float flown = MissileEnd.FlownOn(same, since, IsOwn(it), NetManager.LastRttMs / 1000f);
            if (leftThere >= 0f && flight.LeftAtTouch >= 0f) flown = Mathf.Min(flown, leftThere);
            Vector2 from = new Vector2(word.X, word.Y), to = from + new Vector2(x, y) * it.moveSpeed * flown;
            FliesAgain(flight);
            // As long as the host's from there on, or it flew past the place where that one ends and was put back to it. One whose time is up waits there.
            float left = HostsWord.FlightLeft(it);
            if (leftThere >= 0f && flight.LeftAtTouch >= 0f && left > 0f) HostsWord.Lengthen(it, leftThere - flown - left);
            to = Globals.GetLinecastVector(from, to, ChaosCollisions.layerAllWallAndObst);
            it.transform.position = new Vector3(to.x, to.y, it.transform.position.z);
            ReboundSync.FlyOn(it, word.Way);
            ThrottledLog.Info("missiles-past", $"[Missile] flies on from ({word.X:F1}, {word.Y:F1}) as the host's does", burst: 5);
        }
    }
}
