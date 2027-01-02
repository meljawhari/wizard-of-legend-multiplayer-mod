using System;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A shot whose time is up, that has touched somebody or a wall, or that is to stand still, does so in the game's next Update, once per picture. The physics moves it on until
    // then, a hundred times a second. In a slow picture that is far: the sword of the signature Cyclone Boomerang turned at the host's place, and in a picture of
    // 98 ms it flew back by 2.7 units before it stood still and threw its shadow (spells-air 2026-12-29_12-46-10, 102.9 s). It is the same for everybody whose computer
    // shows 20 pictures a second.
    // So here it flies on no further than at sixty pictures a second (LastSteps), on every screen. At fifty pictures and more nothing changes.
    // Some have one more stage that waits for a picture of its own: that sword, the tip of a Mortal Coil, a Shock Dragon that rises, and three balls that are let go at full speed
    // and get the speed of their charge only then. Those three do not stand still: their clock runs from the release on, and a picture of 109 ms made a Wind Ball end 2.5 units short
    // (held-casts 2026-12-31_15-07-43, 59.7 s). After the two steps they go on at the speed of their charge, as with fast pictures. tools/PatchCheck/Stopping.cs lists what the game's shots do once per picture, and fails for one that is new.
    [ModFeature]
    internal static class ShotStops
    {
        private static readonly LastSteps _steps = new LastSteps();
         // has its speed from the start

        private static void Patch(Harmony h)
        {
            // Every other kind of shot calls this one from its own (PatchCheck).
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), nameof(Projectile.FixedUpdate)), postfix: new HarmonyMethod(typeof(ShotStops), nameof(Moved)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ShockDragon), nameof(ShockDragon.FixedUpdate)), postfix: new HarmonyMethod(typeof(ShotStops), nameof(DragonMoved)));
        }

        private static void OnSceneLoaded(string scene) => _steps.Clear();
        private static void OnSessionEnd() => _steps.Clear();

        private static void Moved(Projectile __instance)
        {
            // What the game does not drive in each step has its own way to stop.
            if (NetManager.SessionActive && __instance.updateVelocity) Hold(__instance, WaitsFor(__instance), SpeedOfItsCharge(__instance));
        }

        private static void DragonMoved(ShockDragon __instance)
        {
            if (NetManager.SessionActive) Hold(__instance, __instance.arcCompleted && !__instance.riseStarted ? LastSteps.Waits.ForItsNextStage : LastSteps.Waits.ForNothing);
        }

        private static void Hold(Projectile shot, LastSteps.Waits waits, float goesOnAt = 0f)
        {
            if (!_steps.Holds(shot.GetInstanceID(), waits, Time.frameCount, Time.fixedDeltaTime)) return;
            shot.rigidbody2D.velocity = waits == LastSteps.Waits.ForItsNextStage ? shot.moveVector * goesOnAt : Vector2.zero;
        }

        // What the ball's own Update makes of its speed in the next picture; 0 for all that stands still.
        private static float SpeedOfItsCharge(Projectile shot) => shot switch
        {
            WindBall wind => shot.moveSpeed * Part(wind.currentCharge, wind.maxCharge),
            VacuumFlame flame => shot.moveSpeed * Part(flame.currentCharge, flame.maxCharge),
            BallLightning ball => shot.moveSpeed * (0.25f + Part(ball.currentCharge, ball.maxCharge)),
            _ => 0f
        };

        private static float Part(int charge, int most) => most > 0 ? (float)charge / most : 0f;

        private static LastSteps.Waits WaitsFor(Projectile shot)
        {
            if (shot.flagForReset) return LastSteps.Waits.ForItsEnd;
            if (NextStage(shot)) return LastSteps.Waits.ForItsNextStage;
            if (shot.boomerangReturning || shot.flyStopwatchID == 0) return LastSteps.Waits.ForNothing;
            return ChaosStopwatch.Check(shot.flyStopwatchID) ? LastSteps.Waits.ForItsEnd : LastSteps.Waits.ForNothing;
        }

        private static bool NextStage(Projectile shot) => shot switch
        {
            SwordThrowProjectile sword => sword.boomerangReturning && sword.isEmpowered && !sword.empoweredEffectStarted,
            MortalCoilProjectile tip => tip.boomerangReturning && !tip.delayStarted,
            WindBall wind => wind.released && !wind.releaseVarsSet,
            VacuumFlame flame => flame.released && !flame.releaseVarsSet,
            BallLightning ball => ball.released && !ball.releaseVarsSet && !ball.isSecondary,
            _ => false
        };
    }
}
