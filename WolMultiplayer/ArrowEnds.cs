using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // His arrows at his balls of wind and of his rail go the same way (ArrowNumbers); they strike once.
    // An arrow of the air boss's fan (GaleBlast) that has touched a wizard spins there and strikes twice more, the last time harder. A wizard's
    // shot or blade that meets it can end it before. Boss and wizard are up to 0.2 s apart on two screens, so the arrow ended before its last
    // strike on one and after it on the other (playthrough-hard 2026-12-27, version 282, 996.4 and 1060.2 s).
    // Now only the host ends such an arrow early. On a guest the wizard's blow meets it at once as before, with its spark and sound, but the arrow
    // goes on until the host's word, which is mostly here already: the boss is shown later than he is. If the host's arrow was not ended, it goes
    // on to its end here too. The word says how many strikes were left and how long the arrow had spun (AttackTouchWire.EndsNow).
    // In flight only a wizard's blow is told, never a wall: each screen has that itself.
    // One that a shield has thrown back belongs to nobody, and meets the arrows beside it: both are gone, often in the step in which that happens. Nobody told of that. Four of
    // seven ended so on the host, and on a guest they flew into the boss and struck there three times (playthrough-rush 2026-12-29_01-04-47, 313.3 s). So such an end in
    // flight is told as well.
    // One that is thrown back (OnReflect) is no longer the boss's, and goes as the game lets it. That it is thrown back the host says (ShotsMeet). These arrows have no
    // dice and so no number of their own there; so each arrow that an enemy lets go gets one from the enemy, the number of its state and which one of that state it is.
    [ModFeature]
    internal static class ArrowEnds
    {
        private static readonly AccessTools.FieldRef<WindArcherChargedArrow, bool> Touched =
            AccessTools.FieldRefAccess<WindArcherChargedArrow, bool>("targetHit");
        private static readonly AccessTools.FieldRef<WindArcherChargedArrow, int> Strikes =
            AccessTools.FieldRefAccess<WindArcherChargedArrow, int>("hitCDStopwatchID");
        private static readonly AccessTools.FieldRef<Projectile, bool> Ends = AccessTools.FieldRefAccess<Projectile, bool>("flagForReset");
        private static readonly AccessTools.FieldRef<Projectile, bool> Forced = AccessTools.FieldRefAccess<Projectile, bool>("forcedReturn");
        private static readonly AccessTools.FieldRef<Projectile, int> Flight = AccessTools.FieldRefAccess<Projectile, int>("flyStopwatchID");

        private const float Reach = 2f; // how far the guest's arrow may be from the host's
        private static readonly Dictionary<Projectile, int> _numbers = new Dictionary<Projectile, int>(); // which one of its fan, from 1 on
        private static readonly Dictionary<Projectile, float> _let = new Dictionary<Projectile, float>();           // when it was let go
#if DEBUG
        internal static readonly List<int> EndedInFlight = new List<int>(); // guest, for attack-meets: the numbers of those that the host's word ended before they had touched anybody there
#endif
        private static WindArcherChargedArrow? _ending; // guest: by the host's word
        private static readonly Dictionary<Projectile, float> _since = new Dictionary<Projectile, float>();         // when it touched somebody here
        private static readonly Dictionary<Projectile, AttackTouch> _ends = new Dictionary<Projectile, AttackTouch>(); // guest: how the host's ended
        private static readonly HashSet<Projectile> _met = new HashSet<Projectile>(); // guest: would have ended here, and meets no more shots
        private static readonly HashSet<Projectile> _told = new HashSet<Projectile>(); // host

        private static readonly Dictionary<Projectile, int> _keys = new Dictionary<Projectile, int>(); // of every enemy's
        private static readonly ArrowCount _count = new ArrowCount();
        private static readonly Dictionary<GaleBlast, int> _blasts = new Dictionary<GaleBlast, int>(); // the attack each came from. It shoots later, when a blow can have ended that
        private static int _fanOf; // the attack of the fan that is being shot, 0: none is

        /// <summary>The number of this arrow on every screen, 0: it has none. It keeps it when it is thrown back.</summary>
        internal static int KeyOf(Projectile shot) => _keys.Count > 0 && _keys.TryGetValue(shot, out int key) ? key : 0;

        /// <summary>The arrow with this number. True and null: it was here and is over.</summary>
        internal static bool TryFind(int key, out Projectile? arrow)
        {
            arrow = null;
            foreach (var one in _keys)
            {
                if (one.Value != key) continue;
                arrow = one.Key == null ? null : one.Key;
                return true;
            }
            return false;
        }

        private static int NextKey(Projectile arrow)
        {
            int of = _fanOf != 0 ? _fanOf : AttackOf(arrow.parentEntity);
            return of == 0 ? 0 : _count.Next(of);
        }

        private static int AttackOf(Entity? archer) =>
            archer is Enemy enemy && enemy.fsm != null && EnemyStateSync.StateNumber(enemy.fsm, out int id, out byte state) ? AttackTouchWire.ArrowKey(id, state, 0) : 0;

        private static void BlastMade(GaleBlast ___currentGB)
        {
            if (!NetManager.IsConnected || ___currentGB == null) return;
            foreach (var gone in new List<GaleBlast>(_blasts.Keys))
                if (gone == null) _blasts.Remove(gone!);
            _blasts[___currentGB] = AttackOf(___currentGB.parentEntity);
        }

        /// <summary>The arrows let go from now on are this one's. Null: it is done.</summary>
        internal static void FanOf(GaleBlast? blast) => _fanOf = blast is object && _blasts.TryGetValue(blast, out int of) ? of : 0;

        /// <summary>Guest: the host's was thrown back, so this one did not end, whatever it met here.</summary>
        internal static void FliesOn(Projectile arrow)
        {
            // It is not in _met yet if the word comes in the very frame in which it met something.
            bool stopped = Ends(arrow) || Forced(arrow);
            if (!_met.Remove(arrow) && !(stopped && IsOfFan(arrow) && arrow.gameObject.activeInHierarchy)) return;
            Ends(arrow) = false;
            if (!Forced(arrow)) return;
            // A blade takes a shot away by Projectile.ForceProjectileToReturn, which also stops the clock of its flight and has it fly to its wizard. With that clock
            // stopped it ended in its next frame: 14 ms after it had been thrown back, while the host's flew on for 19 units (attack-meets-2 2026-12-29_04-46-19, 189.6 s),
            // or, if the word had to wait for it to come to the shield, before it was thrown back at all (2026-12-29_04-31-29, 191.9 s).
            Forced(arrow) = false;
            arrow.boomerangReturning = false; // none of the fan is a boomerang
            float ran = _since.TryGetValue(arrow, out float at) || _let.TryGetValue(arrow, out at) ? Time.time - at : 0f; // a touch begins its time anew
            ChaosStopwatch.Refresh(Flight(arrow), Mathf.Max(0f, arrow.flyTime - ran));
        }

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_blasts, (blast, _) => blast == null);
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(ArrowEnds), name);
            GoneThings.Sweep(_numbers, (arrow, _) => arrow == null);
            GoneThings.Sweep(_let, (arrow, _) => arrow == null);
            GoneThings.Sweep(_since, (arrow, _) => arrow == null);
            GoneThings.Sweep(_ends, (arrow, _) => arrow == null);
            GoneThings.Sweep(_keys, (arrow, _) => arrow == null);
            GoneThings.Sweep(_met, arrow => arrow == null);
            GoneThings.Sweep(_told, arrow => arrow == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossGaleBlastState), "CreateGaleBlast"), postfix: Own(nameof(BlastMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), "OnTargetHit"), postfix: Own(nameof(Touches)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), "FixedUpdate"), prefix: Own(nameof(MayGoOn)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WindArcherChargedArrow), "ResetProjectile"), prefix: Own(nameof(MayEnd)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "HandleProjectileCollision"), prefix: Own(nameof(MayMeet)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _numbers.Clear();
            _let.Clear();
            _since.Clear();
            _ends.Clear();
            _met.Clear();
            _told.Clear();
            _keys.Clear();
            _count.Clear();
            _blasts.Clear();
            _fanOf = 0;
#if DEBUG
            EndedInFlight.Clear();
#endif
        }

        /// <summary>An arrow is let go, as this one of a fan or 0: as none. The game uses its arrows again.</summary>
        internal static void Released(Projectile arrow, int number)
        {
            if (number > 0) _numbers[arrow] = number;
            else _numbers.Remove(arrow);
            int key = NetManager.IsConnected ? NextKey(arrow) : 0;
            if (key != 0) _keys[arrow] = key;
            else _keys.Remove(arrow);
            _let[arrow] = Time.time;
            _since.Remove(arrow);
            _ends.Remove(arrow);
            _met.Remove(arrow);
            _told.Remove(arrow);
        }

        /// <summary>Which arrow of a fan this is, from 1 on, 0: of none.</summary>
        internal static int NumberOf(Projectile shot) => _numbers.TryGetValue(shot, out int number) && shot.parentEntity != null && shot.attackBox?.atkInfo?.skillID != null ? number : 0;

        private static bool IsOfFan(Projectile shot) => NumberOf(shot) > 0;

        /// <summary>Which arrow of a fan this was before it was thrown back, 0: it was not thrown back, or is of none.</summary>
        private static int BackNumberOf(Projectile shot) =>
            shot.parentEntity == null && shot.attackBox?.atkInfo?.skillID != null && _numbers.TryGetValue(shot, out int number) ? number : 0;

        private static void Touches(WindArcherChargedArrow __instance)
        {
            if (Touched(__instance) && !_since.ContainsKey(__instance) && IsOfFan(__instance)) _since[__instance] = Time.time;
        }

        private static float RanFor(Projectile arrow) => _since.TryGetValue(arrow, out float at) ? Time.time - at : 0f;

        // An arrow is over. Host: an end before its time is news. Guest: it is not over before the host's, however it came to it here. The game
        // asks again in every frame, so it ends by itself after its last strike. In flight only a wizard's blow is not enough: a wall is.
        private static bool MayEnd(WindArcherChargedArrow __instance)
        {
            if (NetManager.IsConnected && NetManager.IsHost && __instance.gameObject.activeInHierarchy && BackNumberOf(__instance) > 0 && !_told.Contains(__instance)
                && AttackTouchWire.IsNewsOfOneThrownBack(Touched(__instance), Ends(__instance) || Forced(__instance), ReferenceEquals(__instance, WallContacts.AtWall)))
            {
                Tell(__instance, false, 0);
                return true;
            }
            if (!NetManager.IsConnected || !IsOfFan(__instance) || !__instance.gameObject.activeInHierarchy || ReferenceEquals(__instance, _ending)) return true;
            bool touched = Touched(__instance), stopped = Ends(__instance) || Forced(__instance), atWall = ReferenceEquals(__instance, WallContacts.AtWall);
            int left = touched ? ChaosStopwatch.GetRemainingIntervals(Strikes(__instance)) : 0;
            if (!NetManager.IsHost)
            {
                bool timeOver = !_let.TryGetValue(__instance, out float at) || Time.time - at >= __instance.flyTime;
                if (AttackTouchWire.EndsByItself(touched, left, stopped, timeOver, atWall))
                {
                    _met.Remove(__instance);
                    return true;
                }
                _met.Add(__instance);
                return false;
            }
            if (!_told.Contains(__instance) && AttackTouchWire.IsNews(touched, left, stopped,
                ArrowNumbers.EndsAtItsBall(NumberOf(__instance)) || ChaosStopwatch.Check(Flight(__instance)), atWall)) Tell(__instance, touched, left);
            return true;
        }

        private static void End(WindArcherChargedArrow arrow)
        {
            _met.Remove(arrow);
            _ending = arrow;
            try { arrow.ResetProjectile(); }
            finally { _ending = null; }
        }

        private static void Tell(WindArcherChargedArrow __instance, bool touched, int left)
        {
            _told.Add(__instance);
            Vector2 at = __instance.attackBox.transform.position;
            AttackTouchSync.TellArrow(new AttackTouch
            {
                X = at.x, Y = at.y, Skill = __instance.attackBox.atkInfo.skillID, Arrow = (byte)Math.Max(NumberOf(__instance), BackNumberOf(__instance)),
                State = AttackTouchWire.EndOf(touched, left), Owner = AttackTouchWire.Ms(RanFor(__instance))
            });
        }

        /// <summary>Guest: the host's arrow has ended early. False: the one here has not come so far.</summary>
        internal static bool Show(AttackTouch end)
        {
            bool touched = AttackTouchWire.HadTouched(end);
            WindArcherChargedArrow? mine = null;
            float least = Reach;
            bool there = false;
            // The nearest: two fans can fly at once. Between two strikes the game switches the attack of the arrow off, so it is not asked for that.
            foreach (var one in _numbers)
            {
                if (one.Value != end.Arrow || !(one.Key is WindArcherChargedArrow arrow) || arrow == null || !arrow.gameObject.activeInHierarchy
                    || NumberOf(arrow) == 0 && (touched || BackNumberOf(arrow) == 0) || arrow.attackBox.atkInfo.skillID != end.Skill || BackNumberOf(arrow) == 0 && Touched(arrow) != touched) continue;
                Vector2 left = new Vector2(end.X, end.Y) - (Vector2)arrow.attackBox.transform.position, way = arrow.moveVector.normalized;
                bool isThere = AttackTouchWire.IsThere(left.x, left.y, way.x, way.y, arrow.moveSpeed * Time.deltaTime, out float beside);
                if (touched || Touched(arrow)) // it spins there and hardly moves
                {
                    isThere = true;
                    beside = left.magnitude;
                }
                if (beside >= least) continue;
                least = beside;
                mine = arrow;
                there = isThere;
            }
            if (mine == null || !there) return false;
            // First things first: it ended here before it had come to the shield, so nobody saw it thrown back, and it burst the wrong way round
            // (attack-meets-2 2026-12-29_02-13-06, 174.7 s).
            if (!touched && BackNumberOf(mine) == 0 && ShotsMeet.IsToBeThrownBack(KeyOf(mine))) return false;
            if (touched) _ends[mine] = end; // before its next strike: MayGoOn
            else
            {
#if DEBUG
                EndedInFlight.Add(KeyOf(mine) & 0xFF); // it loses its number with that
#endif
                End(mine);
#if DEBUG
                AutoTest.GoneLook.At(mine, "arrow");
#endif
            }
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.ArrowEnds");
#endif
            return true;
        }

        private static bool MayGoOn(WindArcherChargedArrow __instance)
        {
            if (_ends.Count == 0 || !_ends.TryGetValue(__instance, out var end)) return true;
            int id = Strikes(__instance);
            if (!AttackTouchWire.EndsNow(end, ChaosStopwatch.GetRemainingIntervals(id), ChaosStopwatch.GetRemainingCharges(id) > 0, RanFor(__instance))) return true;
            _ends.Remove(__instance);
            End(__instance);
            return false;
        }

        /// <summary>Guest: it would be gone by now, and waits for the host's word.</summary>
        internal static bool HasMet(Projectile shot) => _met.Count > 0 && _met.Contains(shot);

        // It would be gone by now, so no second shot is spent on it.
        private static bool MayMeet(Projectile __instance, Collider2D __0) =>
            _met.Count == 0 || !_met.Contains(__instance) && !(__0.GetComponentInParent<Projectile>() is Projectile other && _met.Contains(other));
    }
}
