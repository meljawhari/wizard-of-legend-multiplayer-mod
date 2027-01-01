using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The one way in which a guest's shot goes out that the host never had. The game's own ResetProjectile is for a shot that
    // flies. Many arcana set up their smoke, sound and handlers in Start, after the part that announces the shot, and it is
    // that announcement which tells the mod that the shot is one too many. An end in the middle of Start fails (the smoke of the
    // fire minion's shot, the glow of Shock Line are not there yet) or is undone by the rest of Start: smoke that nobody stops.
    //   not begun    it is switched off, so Start never runs: nobody has seen or heard anything of it
    //   beginning    it touches nothing from now on, and ends as the game ends it once Start is over, before the picture is drawn
    //   begun        it ends as the game ends it
    [ModFeature]
    internal static class ShotTakeBack
    {
        private static readonly List<Projectile> _beginning = new List<Projectile>();
        private static readonly Dictionary<Attack, Projectile> _harmless = new Dictionary<Attack, Projectile>(); // until the shot is gone

        // Before every stage that can take a shot back: no Start runs during the stages.
        // And after them, before the recorder looks: the game itself calls Start of a shot of a pool, so one can begin and be taken
        // back within the stages. It would be drawn once.
        private static void Init(ConfigFile cfg)
        {
            Pump.Add(96, "shots taken back", EndThoseThatBegan);
            Pump.Add(97, "harmless shots that are gone", ForgetThoseGone);
            Pump.Add(992, "shots taken back in this frame", EndThoseThatBegan);
        }

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Attack), "ExecuteAttack"), prefix: new HarmonyMethod(typeof(ShotTakeBack), nameof(MayStrike)));
            h.Patch(AccessTools.Method(typeof(Projectile), "OnEnable"), prefix: new HarmonyMethod(typeof(ShotTakeBack), nameof(FliesAgain)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosEraser), "PlayEffects"), prefix: new HarmonyMethod(typeof(ShotTakeBack), nameof(MayBurst)));
            h.Patch(AccessTools.Method(typeof(FireExplosion), "SpawnExplosion"), prefix: new HarmonyMethod(typeof(ShotTakeBack), nameof(MayBlast)));
            Quiet(typeof(LightningXStrike), "resetExec", true);          // flies on, and then sends a burst out
            Quiet(typeof(BoltClaymore), "detonated", true);              // begins its row of strikes
            Quiet(typeof(EarthDrillProjectile), "forcedReturn", true);   // drills on in whom it has hit; its burst waits for the host's word (DrillSync)
            Quiet(typeof(EarthDrillProjectile), "isEmpowered", false);   // a great burst
            Quiet(typeof(ChaosEraser), "hitComplete", true);             // goes on on whom it has caught
            Quiet(typeof(CurrentBurst), "targetHit", false);             // sends a stream of lightning and flies on
            Quiet(typeof(PoisonBolasProjectile), "targetHit", true);     // throws its poison
            Quiet(typeof(SwordStorm), "isReleased", true);               // the great one is let go and flies on
            foreach (var ball in new[] { typeof(VacuumFlame), typeof(WindBall) }) // opens as if it had hit
            {
                Quiet(ball, "released", false);
                Quiet(ball, "targetHit", false);
            }
            Quiet(typeof(WaterBallProjectile), "disableBlast", true);
            Quiet(typeof(Arrow), "useHoming", false);                    // looks for somebody else
            Quiet(typeof(ExplodingBoulder), "released", false);          // its caltrops
            Quiet(typeof(ThunderFanProjectile), "isEmpowered", false);   // a stream back to the ball
            Quiet(typeof(Boulder), "isEmpowered", false);                // its burst
        }

        // What a kind of shot must hold so that ResetProjectile only ends it. Of the game's 84 ways to end a shot, read one by one, these
        // begin something new instead, or besides: the second strike of a Bolt Claymore came 0.12 s after the word that its cast was refused, the
        // burst of a Lightning X Strike up to 0.25 s, that of a Vine Dash's drill 0.28 s. None of these kinds is of a pool, so nothing has to
        // be put right again.
        private struct End
        {
            internal FieldInfo Field;
            internal bool Value;
        }

        private static readonly Dictionary<Type, List<End>> _quiet = new Dictionary<Type, List<End>>();

        private static void Quiet(Type kind, string field, bool value)
        {
            if (!_quiet.TryGetValue(kind, out var ends)) _quiet[kind] = ends = new List<End>();
            var found = AccessTools.Field(kind, field) ?? throw new MissingFieldException(kind.Name, field);
            if (found.FieldType != typeof(bool)) throw new MissingFieldException(kind.Name, field);
            ends.Add(new End { Field = found, Value = value });
        }

        private static void OnlyEnds(Projectile shot)
        {
            if (!_quiet.TryGetValue(shot.GetType(), out var ends)) return;
            foreach (var one in ends) one.Field.SetValue(shot, one.Value);
        }

        private static readonly HashSet<Projectile> _unmade = new HashSet<Projectile>(); // fire arrows; until they end, at the latest in the same frame

        private static void OnSessionEnd()
        {
            _harmless.Clear();
            _unmade.Clear();
            _brokeThere.Clear();
        }

        /// <summary>
        /// For a shot of a cast that the host's wizard never made. It goes out, and strikes nothing on its way: a fire ball ends in a blast,
        /// which broke a planter, on the guest and, by its report, on every screen (stun-edge 2026-12-28_03-26-33, 32.1 s).
        /// One that goes out for the host's word, which struck there, is not for this.
        /// </summary>
        /// <param name="brokeThere">The host's wizard did make it, and what ended the cast broke it there: it goes with the look and the sound that the game gives that.</param>
        internal static void NeverWas(Projectile shot, bool brokeThere = false)
        {
#if DEBUG
            // LateShots knows of it: its blast would play (stun-edge 2026-12-28_09-22-21, the third game, 37.2 s).
            if (LateShots.IsDropped(shot)) DroppedEnded++;
#endif
            if (shot.attackBox != null) _harmless[shot.attackBox] = shot;
            // The small balls around a Chaos Ball fly off when it ends, and it can leave a pillar.
            if (shot is ChaosBall ball)
            {
                var small = SmallBalls(ball);
                if (small != null)
                {
                    foreach (var one in small)
                        if (one != null) CastThings.End(one);
                    small.Clear();
                }
                Pillar(ball) = false;
            }
            OnlyEnds(shot);
            if (brokeThere) _brokeThere.Add(shot);
            try { GoOut(shot); }
            finally { _brokeThere.Remove(shot); }
        }

        private static readonly HashSet<Projectile> _brokeThere = new HashSet<Projectile>(); // for as long as NeverWas runs

        private static readonly AccessTools.FieldRef<ChaosBall, List<ChaosBall>> SmallBalls =
            AccessTools.FieldRefAccess<ChaosBall, List<ChaosBall>>("subProjList");
        private static readonly AccessTools.FieldRef<ChaosBall, bool> Pillar = AccessTools.FieldRefAccess<ChaosBall, bool>("spawnChaosPillar");

#if DEBUG
        internal static int DroppedEnded; // for stun-edge: must stay 0
#endif

        /// <summary>A shot that never was, whose end still plays.</summary>
        internal static bool IsEnding(Projectile shot) => shot.attackBox != null && _harmless.ContainsKey(shot.attackBox);

        private static bool MayStrike(Attack __instance) => _harmless.Count == 0 || !_harmless.ContainsKey(__instance);

        // The picture in which it closes ends with a burst and a sound, 0.28 s after the word (refused-sweep-chaos 2026-12-28_08-18-23, 103.1 and 108.0 s).
        private static bool MayBurst(ChaosEraser __instance) => _harmless.Count == 0 || !IsEnding(__instance);

        // One of a pool.
        private static void FliesAgain(Projectile __instance)
        {
            if (_harmless.Count > 0 && __instance.attackBox != null) _harmless.Remove(__instance.attackBox);
        }

        private static void ForgetThoseGone()
        {
            if (_harmless.Count == 0) return;
            List<Attack>? gone = null;
            foreach (var one in _harmless)
                if (one.Value == null || !one.Value.gameObject.activeSelf) (gone ??= new List<Attack>()).Add(one.Key);
            if (gone != null) foreach (var attack in gone) _harmless.Remove(attack);
        }

        /// <summary>This shot is there and still the one that its maker made, whoever has taken it over since.</summary>
        internal static bool IsStillThere(Projectile? shot, Entity? maker) =>
            shot != null && SameShot.IsStill(shot.gameObject.activeSelf, ReferenceEquals(shot.parentEntity, maker), !shot.destroyOnDisable);

        /// <param name="unmade">An enemy's, and the host's enemy never made it.</param>
        internal static void GoOut(Projectile shot, bool unmade = false)
        {
            if (unmade && shot is FireArrow) _unmade.Add(shot);
            switch (EnemyShots.StageOf(shot))
            {
                case ShotStage.Unbegun:
                    _unmade.Remove(shot);
                    shot.gameObject.SetActive(false); // that is all for one of a pool
                    if (shot.destroyOnDisable) UnityEngine.Object.Destroy(shot.gameObject);
                    break;
                case ShotStage.Beginning:
                    if (_beginning.Contains(shot)) break;
                    _beginning.Add(shot);
                    if (shot.rigidbody2D != null) shot.rigidbody2D.simulated = false;
                    break;
                default:
                    ReboundSync.LetGo(shot);
                    Finish(shot);
                    break;
            }
        }

        private static bool _endingOneThatNeverWas;

        private static bool MayBlast() => !_endingOneThatNeverWas;

        // Many shots of fire end in a blast that lights up the room: Flame Buster, the fire arc, boomerang, shuriken, mine and minion, the
        // homing missile. One that never was goes without it, its player saw the blast of a cast that did not happen (refused-sweep-fire
        // 2026-12-28_10-33-02, 193.3 s). A Fireball's end also sounds its hit: it goes as the game lets one go that has not left the hand yet
        // (stun-edge 2026-12-28_09-36-40, 09-38-12).
        private static void Finish(Projectile shot)
        {
            bool never = IsEnding(shot) && !_brokeThere.Contains(shot);
            _endingOneThatNeverWas = never;
            try
            {
                if (never && shot is Fireball ball) ball.BaseResetOnly();
                // So does a fire arrow. An archer that is stopped takes those on its bow away without one, and the guest showed three of them beside an
                // archer that the host's blow had killed before it drew (ground-aims 2026-12-28_10-12-43, 66.3 s).
                else if (shot is FireArrow && _unmade.Remove(shot)) UnityEngine.Object.Destroy(shot.gameObject);
                else if (never) PropSync.Quietly(shot.ResetProjectile); // most sound their end too
                else shot.ResetProjectile();
            }
            finally { _endingOneThatNeverWas = false; }
            // What its end has just made never was either. The shot of a Flak Field opens its field whenever it ends: taken back in the frame in which it left the hand,
            // it left one that burned for 0.65 s and struck on its player's screen alone (moments-random 2026-12-28_23-41-47, 129.9 s). Those of Quiet need no more than that, this one has no switch.
            if (IsEnding(shot)) RefusedAttacks.TakeMadeBy(shot);
        }

        private static void EndThoseThatBegan()
        {
            EnemyShots.NoneBegins();
            while (_beginning.Count > 0)
            {
                var shot = _beginning[_beginning.Count - 1];
                _beginning.RemoveAt(_beginning.Count - 1); // first: a fault must not come again in every frame
                if (shot == null) continue;
                if (shot.rigidbody2D != null) shot.rigidbody2D.simulated = true; // one of a pool flies again
                ReboundSync.LetGo(shot);
                if (IsEnding(shot)) OnlyEnds(shot); // its Start may have set them anew
                if (shot.gameObject.activeSelf) Finish(shot);
            }
        }
    }
}
