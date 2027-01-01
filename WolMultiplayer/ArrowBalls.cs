using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The air boss throws three balls of wind and shoots an arrow at each. A ball that is still there as its arrow comes bursts into twelve arrows, one whose
    // time is up just before ends quietly. Close to him both happen within a frame or two, and every screen had its own answer: on one of two guests a ball
    // burst that had ended on the host, with 12 arrows that hurt nobody (playthrough-hard 2026-12-28_07-15-55, 1043.1 s).
    // So the host says which ball bursts (ShotMet, kind Bursts), by the seed of its dice. A guest's bursts then: as its arrow comes, or as its time is up. Without that
    // word the arrow flies by. The end of its flight is not the end of its time: a guest's boss is a little late, so the word can be there while the ball still flies.
    // It burst as it stopped, the boss then had no ball to shoot at, and his arrow was missing (playthrough-rush 2026-12-28_12-14-04, 314.4 s).
    [ModFeature]
    internal static class ArrowBalls
    {
        private struct Touch
        {
            public WindArrowBall Ball;
            public Projectile Arrow;
        }

        private static readonly RecentWords<bool> _words = new RecentWords<bool>(); // balls that burst on the host
        private static readonly List<Touch> _touches = new List<Touch>();     // guest: met their arrow here, and no word has come yet
        private static readonly AccessTools.FieldRef<WindArrowBall, bool> Stopped = AccessTools.FieldRefAccess<WindArrowBall, bool>("isStopped");
        private static readonly AccessTools.FieldRef<WindArrowBall, bool> Bursts = AccessTools.FieldRefAccess<WindArrowBall, bool>("queueDetonate");
        private static readonly AccessTools.FieldRef<Projectile, int> Life = AccessTools.FieldRefAccess<Projectile, int>("lifeStopwatchID");
        private static readonly AccessTools.FieldRef<Projectile, List<Projectile>> Collided = AccessTools.FieldRefAccess<Projectile, List<Projectile>>("collidedProjectiles");

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_touches, touch => touch.Ball == null);
            h.Patch(AccessTools.DeclaredMethod(typeof(WindArrowBall), "HandleProjectileCollision"), prefix: new HarmonyMethod(typeof(ArrowBalls), nameof(MayMeet)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WindArrowBall), "ResetProjectile"), prefix: new HarmonyMethod(typeof(ArrowBalls), nameof(Ends)));
        }

        private static void OnSceneLoaded(string scene) => Clear();
        private static void OnSessionEnd() => Clear();

        private static void Clear()
        {
            _words.Clear();
            _touches.Clear();
        }

        private static bool MayMeet(WindArrowBall __instance, Collider2D __0)
        {
            if (!IsGuest || __0 == null || !Stopped(__instance)) return true;
            int seed = AttackDice.SeedOf(__instance);
            if (seed == 0 || _words.Has(seed, Time.time)) return true;
            var arrow = __0.GetComponentInParent<Projectile>();
            if (arrow == null || !IsItsArrow(__instance, arrow)) return true;
            _touches.RemoveAll(t => t.Ball == null || ReferenceEquals(t.Ball, __instance));
            _touches.Add(new Touch { Ball = __instance, Arrow = arrow });
            return false;
        }

        // As the game asks.
        private static bool IsItsArrow(WindArrowBall ball, Projectile arrow)
        {
            if (ball.ignoreProjectileCollisions || arrow.ignoreProjectileCollisions || Collided(ball).Contains(arrow)) return false;
            AttackInfo? its = ball.attackBox?.atkInfo, other = arrow.attackBox?.atkInfo;
            return its != null && other != null && its.skillID == other.skillID && its.skillCategory == other.skillCategory;
        }

        // Asked in every frame from the end of its flight on, and at once when it bursts.
        private static void Ends(WindArrowBall __instance)
        {
            if (!NetManager.IsConnected) return;
            int seed = AttackDice.SeedOf(__instance);
            if (seed == 0) return;
            if (!NetManager.IsHost) Bursts(__instance) |= ChaosStopwatch.Check(Life(__instance)) && _words.Has(seed, Time.time);
            else if (Bursts(__instance)) ShotsMeet.Tell(ShotMetKind.Bursts, __instance);
        }

        internal static void Hear(ShotMet met)
        {
            _words.Say(met.Flight, true, Time.time);
#if DEBUG
            AutoTest.CoverageProbe.Hit("feature.ArrowBalls");
#endif
            int nth = _touches.FindIndex(t => t.Ball != null && AttackDice.SeedOf(t.Ball) == met.Flight);
            if (nth < 0) return;
            var touch = _touches[nth];
            _touches.RemoveAt(nth);
            touch.Ball.transform.position = new Vector3(met.X, met.Y, touch.Ball.transform.position.z);
            Bursts(touch.Ball) = true;
            touch.Ball.ResetProjectile();
            if (touch.Arrow != null && touch.Arrow.gameObject.activeInHierarchy && IsItsArrow(touch.Ball, touch.Arrow)) touch.Arrow.ResetProjectile();
        }
    }
}
