using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A shot that ends at the first one it touches (a fireball, an arrow) ended on each screen at its own touch. An enemy in a dash is half a unit further on or
    // back on two screens: a friend's shot that only this one saw touch it was gone, with smoke and blast, and the host's flew on across the room.
    // Now the host's word decides (PropSync.TellEnd, which every screen got already). It comes about as early as the copy is so far. If it is not here at the
    // touch, the shot stands still for a moment (FriendTouch.WaitSec), then flies on. A word that comes later still ends it, where the host's ended.
    // Not for the shots of the own wizard: at somebody whom they touch they end at once. After a round trip they would have flown through everybody first, and one that the
    // host's missed stays gone here: its blast was seen, and a second shot out of it would look worse than a missing one. Only the host's blows count in any case.
    // Where an own shot meets another shot, a blade or a shield, the host decides: ShotsMeet. Until its word can be here, that shot strikes nobody, and at the next one whom it
    // touches it stands still like a friend's. It flew through the other wizard and burst 3 units behind (relics-duel-16 2026-12-30_12-44-14, 144.0 s).
    // At the own wizard as well: its blows are the host's too (WizardHitSync), and the copy is as late as the host's news. Until 31 December only while it might evade by dice
    // (moments-random-versus 2026-12-29_21-22-53, 74.5 s) or had just come out of a pit (relics-duel-10 2026-12-29_22-48-37). But a blow that threw it on is shown up to a picture
    // sooner or later than the shot: a Chaos Weapon grazed it on its own screen only and was gone, and the host's burst 12 units on (at-rest-8-versus 2026-12-31_00-34-13, 57.8 s).
    // While nothing comes from the host at all (its game stands still, the line is gone), that no word is here says nothing: then the shot ends at its touch, as an own one does (FriendTouch.WhenOver).
    // Not for those whose touch does more: ArcanaMeets, ReboundSync and others.
    [ModFeature]
    internal static class FriendShots
    {
        private sealed class Held
        {
            public Projectile Shot = null!;
            public Attack Attack = null!;
            public Collider2D Touched = null!;
            public Entity Target = null!;
            public Vector2 At;
            public float Until;
            public HostsWord.Flight Flight;
            public readonly StandingClocks Clocks = new StandingClocks(); // those by which it bends, gets faster or smokes
            public float Speed;
            public bool LetGo;
            public bool Own;
        }

        private static readonly List<Held> _held = new List<Held>();
        private static readonly Dictionary<Type, bool> _plain = new Dictionary<Type, bool>();
        private static readonly MethodInfo Execute = AccessTools.Method(typeof(Attack), "ExecuteAttack");
        private static readonly MethodInfo Announce = AccessTools.Method(typeof(Attack), "AnnounceCollisionEvent");
        private static bool _applying;

#if DEBUG
        internal static int Waited, WentOn, Spared, EndedUnsaid; // for crate-shot
#endif

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(658, "shots of friends that wait", Tick); // after the words were shown (657)

        private static void Patch(Harmony h)
        {
            h.Patch(Execute, prefix: new HarmonyMethod(typeof(FriendShots), nameof(MayStrike)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Shuriken), "HandleHomingMovement"), prefix: new HarmonyMethod(typeof(FriendShots), nameof(MayTurnOn)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Arrow), "FixedUpdate"), prefix: new HarmonyMethod(typeof(FriendShots), nameof(MayGoOut)));
        }

        private static bool Stands(Projectile shot)
        {
            for (int i = 0; i < _held.Count; i++) if (!_held[i].LetGo && ReferenceEquals(_held[i].Shot, shot)) return true;
            return false;
        }

        // An arrow counts the steps of its flight: with each its light goes out a little and it gets slower. In those in which it stands for the host's word it does neither.
        private static bool MayGoOut(Arrow __instance) => _held.Count == 0 || !Stands(__instance);

        private static readonly AccessTools.FieldRef<Shuriken, ChaosQuickStopwatch?> Homes = AccessTools.FieldRefAccess<Shuriken, ChaosQuickStopwatch?>("durationStopwatch");

        // A shuriken turns towards its wizard in every step of the physics, also while it stands still for the host's word (HostsWord.StandStill): it flew on another way than the
        // host's. So it keeps its way, and the time in which it homes stands still with it, as that of its flight. One that the own blade took is put where the host's
        // is by now (OwnTakes): its time runs on.
        private static bool MayTurnOn(Shuriken __instance)
        {
            if (!IsGuest || __instance.updateVelocity || __instance.rigidbody2D.velocity != Vector2.zero) return true;
            if (__instance.rigidbody2D.simulated && !Stands(__instance) && Homes(__instance) is ChaosQuickStopwatch clock) ChaosStopwatch.AddToRemaingTime(clock.ID, Time.fixedDeltaTime, true);
            return false;
        }

        private static void OnSceneLoaded(string scene) => _held.Clear();

        private static void OnSessionEnd()
        {
            foreach (var held in _held) if (!held.LetGo) FlyOn(held);
            _held.Clear();
#if DEBUG
            EndedUnsaid = 0;
#endif
        }

        private static bool IsOwn(Projectile shot) => IsOwn(shot.parentEntity) || shot.parentObject != null && IsOwn(shot.parentObject.GetComponent<Entity>());
        private static bool IsOwn(Entity? entity) => entity is Player wizard && wizard.playerID == NetManager.OwnSlot;

        // The game marks it as used up by nothing but this touch, so the host tells of it.
        private static bool EndsPlainly(Projectile shot)
        {
            var type = shot.GetType();
            if (!_plain.TryGetValue(type, out bool plain))
            {
                var by = AccessTools.Method(type, "HandleCollision")?.DeclaringType;
                _plain[type] = plain = by == typeof(Projectile) || by == typeof(Arrow) || by == typeof(ChargedArrow);
            }
            return plain && shot.disableOnHit && !shot.flagForReset && PropSync.TellsEndOf(shot);
        }

        private static bool MayStrike(Attack __instance, Collider2D __0, bool __runOriginal)
        {
            if (!__runOriginal || _applying || !IsGuest || __0 == null) return true;
            var shot = __instance.GetComponentInParent<Projectile>();
            if (shot == null || !EndsPlainly(shot) || IsOwn(shot) || ShotTakeBack.IsEnding(shot)) return true;
            var health = __0.GetComponent<Health>();
            if (health == null && __0.transform.parent != null) health = __0.transform.parent.GetComponent<Health>();
            var target = health != null ? health.entityScript : null;
            if (target == null || health!.passThroughAttack || !IsShared(target) && !IsOwn(target)) return true;

            Vector2 at = shot.transform.position;
            bool told = PropSync.IsToEnd(shot, out var end);
            // In a dash it evades every blow, and the shot goes through it by itself. To wait at each would be seen all the time.
            if (!told && health.evadeStat.CurrentValue >= 1f) return true;
            var turn = FriendTouch.At(told, told ? Vector2.Distance(at, end) : 0f, told && Vector2.Dot(end - at, shot.moveVector) > 0f,
                _held.Exists(h => ReferenceEquals(h.Shot, shot) && h.LetGo && ReferenceEquals(h.Target, target)));
            if (turn == FriendTouch.Turn.GoesOn) return false;
            if (turn == FriendTouch.Turn.Strikes)
            {
                PutAt(shot, end);
                SistersFlyOn(shot, target);
                return true;
            }
            if (_held.Exists(h => ReferenceEquals(h.Shot, shot) && !h.LetGo)) return false; // two at once
            _held.RemoveAll(h => ReferenceEquals(h.Shot, shot));
            _held.Add(new Held { Shot = shot, Attack = __instance, Touched = __0, Target = target, At = at, Until = Time.time + FriendTouch.WaitSec, Flight = HostsWord.FlightOf(shot), Speed = shot.moveSpeed });
            HostsWord.StandStill(shot, FriendTouch.WaitSec);
            OwnClocks.Stand(shot, _held[_held.Count - 1].Clocks);
#if DEBUG
            Waited++;
            ArcanaMeets.NoteStands(shot, target);
#endif
            return false;
        }

        /// <summary>An own shot that has met something here touches somebody, and for so many seconds the host's word about that meeting can still come (ShotsMeet).</summary>
        internal static void WaitInDoubt(Attack attack, Collider2D touched, Projectile shot, float doubtSec)
        {
            if (touched == null || !EndsPlainly(shot) || ShotTakeBack.IsEnding(shot) || _held.Exists(h => ReferenceEquals(h.Shot, shot))) return;
            var health = touched.GetComponent<Health>();
            if (health == null && touched.transform.parent != null) health = touched.transform.parent.GetComponent<Health>();
            var target = health != null ? health.entityScript : null;
            if (target == null || health!.passThroughAttack || health.evadeStat.CurrentValue >= 1f || !IsShared(target)) return;
            if (PropSync.IsToEnd(shot, out _)) return; // it ends there, or flies on to there
            float wait = FriendTouch.OwnWaitSec(doubtSec, NetManager.LastRttMs);
            _held.Add(new Held { Shot = shot, Attack = attack, Touched = touched, Target = target, At = shot.transform.position, Until = Time.time + wait, Flight = HostsWord.FlightOf(shot), Speed = shot.moveSpeed, Own = true });
            HostsWord.StandStill(shot, wait);
            OwnClocks.Stand(shot, _held[_held.Count - 1].Clocks);
        }

        /// <summary>The host's word that an own shot ended there. True: it touched that one here, and ends now. Its blow is the host's, so nobody is struck here.</summary>
        internal static bool OwnEndsNow(Projectile shot, Vector2 at)
        {
            int nth = _held.FindIndex(h => h.Own && ReferenceEquals(h.Shot, shot));
            if (nth < 0) return false;
            var held = _held[nth];
            _held.RemoveAt(nth);
            if (!held.LetGo) FlyOn(held);
            return FriendTouch.IsAboutIt(Vector2.Distance(held.At, at));
        }

        // The host tells only of ends at these. A helper counts also while it has no name yet: one of a cast that the host refused stands on its player's screen
        // alone for a moment, and a friend's rock ended at it there and nowhere else (soak-versus-4p 2026-12-29_22-02-09, 1351.7 s).
        private static bool IsShared(Entity target) => target is Player ? !IsOwn(target) : target is Enemy ? target.GetComponent<EnemyNetId>() != null : WizardHelpers.IsOne(target);

        private static void PutAt(Projectile shot, Vector2 at) => shot.transform.position = new Vector3(at.x, at.y, shot.transform.position.z);

        private static void FlyOn(Held held)
        {
            if (held.Shot == null) return;
            HostsWord.GoOn(held.Shot, held.Flight, held.Until);
            OwnClocks.GoOn(held.Shot, held.Clocks);
            if (held.Shot is WindSlashProjectile) held.Shot.moveSpeed = held.Speed; // it gets faster with each picture, also in those in which it stood
        }

        /// <summary>The host's word that this shot ended there. False: it touched nobody here so far.</summary>
        internal static bool StrikeNow(Projectile shot, Vector2 at)
        {
            int nth = _held.FindIndex(h => ReferenceEquals(h.Shot, shot));
            if (nth < 0) return false;
            var held = _held[nth];
            _held.RemoveAt(nth);
            if (!held.LetGo) FlyOn(held);
            if (!FriendTouch.IsAboutIt(Vector2.Distance(held.At, at))) return false;
            PutAt(shot, at);
            if (held.Attack == null || held.Touched == null || held.Target == null) return false;
            _applying = true;
            try
            {
                // One that this blow has killed is hit by nothing any more, but the shot has its blast.
                var id = held.Target.GetComponent<EnemyNetId>();
                if (id != null && id.HostDead) Announce.Invoke(held.Attack, new object[] { held.Touched, held.Target });
                else Execute.Invoke(held.Attack, new object[] { held.Touched });
            }
            finally { _applying = false; }
            SistersFlyOn(shot, held.Target);
            return shot.flagForReset; // else it was evaded here, by this screen's own dice
        }

        /// <summary>
        /// This shot has ended at that one by the host's word. Others of the same attack that stand there too are let through by the game for a while, on the host as here, and nobody tells of that:
        /// each further shard of a friend's Frost Wing Dash stood in the air for 0.12 s at an enemy that the host's flew through (spells-water 2026-12-29_00-44-04, 83.2 s).
        /// </summary>
        internal static void SistersFlyOn(Projectile struck, Entity target)
        {
            var by = struck.attackBox != null ? struck.attackBox.atkInfo : null;
            if (by == null) return;
            foreach (var held in _held)
            {
                if (held.LetGo || held.Shot == null || ReferenceEquals(held.Shot, struck) || held.Attack == null || held.Attack.atkInfo == null) continue;
                if (!FriendTouch.IsSpared(held.Attack.atkInfo.attackInfoKey == by.attackInfoKey, ReferenceEquals(held.Target, target), by.sameTargetImmunityTime, PropSync.IsToEnd(held.Shot, out _))) continue;
                FlyOn(held);
                held.LetGo = true;
#if DEBUG
                Spared++;
#endif
            }
        }

        private static void Tick()
        {
            if (!NetManager.IsConnected) return;
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                var held = _held[i];
                if (held.Shot == null || !held.Shot.gameObject.activeInHierarchy || held.Shot.flagForReset || held.Target == null && held.LetGo)
                {
                    _held.RemoveAt(i);
                    continue;
                }
                if (held.LetGo) continue;
                OwnClocks.Stand(held.Shot, held.Clocks);
                if (Time.time < held.Until) continue;
                int quietMs = NetManager.HostQuietMs(out int gapMs, out int sinceGapMs);
                var turn = FriendTouch.WhenOver(quietMs, gapMs, sinceGapMs, Mathf.RoundToInt(1000f * HostsWord.Flown(held.Shot)));
                if (turn == FriendTouch.Unanswered.StandsStill)
                {
                    float more = FriendTouch.QuietMs / 1000f;
                    HostsWord.Lengthen(held.Shot, Time.time + more - held.Until);
                    held.Until = Time.time + more;
                    continue;
                }
                if (turn == FriendTouch.Unanswered.EndsHere)
                {
                    ThrottledLog.Info("friend-shot-unsaid", $"[Shots] {held.Shot.name} ends at whom it touched here: nothing came from the host for {Mathf.Max(quietMs, gapMs)} ms.");
#if DEBUG
                    EndedUnsaid++;
#endif
                    if (StrikeNow(held.Shot, held.At)) continue;
                    held.LetGo = true; // it was evaded, or whom it touched is gone: past that one, as after any wait
                    _held.Add(held);
                    continue;
                }
                FlyOn(held);
                held.LetGo = true;
#if DEBUG
                WentOn++;
                AutoTest.CoverageProbe.Hit("feature.FriendShots");
#endif
                ThrottledLog.Info("friend-shot", $"[Shots] {held.Shot.name} touched {(held.Target != null ? held.Target.name : "somebody")} on this screen only and flies on, as the host's does.");
            }
        }
    }
}
