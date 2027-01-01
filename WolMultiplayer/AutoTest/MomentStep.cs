#if DEBUG
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // How a step begins at rest and meets a short moment. PatchCheck (InTime.cs) names a step that waits for one by hand.
    internal abstract partial class SweepSession
    {
        private const string QuietOrder = "all-quiet", IsQuiet = "quiet";
        private const float QuietSec = 0.25f; // more than a message takes: what the host ends now ends on the copy too
        private const float QuietLimitSec = 10f;
        private float _noisyAt;

        /// <summary>
        /// Plays a step until it has met its moment, at most <paramref name="most"/> times. The step sets itself up anew in each try, says attempt.Miss(why) and ends if the moment went by, and
        /// gives its verdict only if it was there.
        /// </summary>
        protected IEnumerator UntilMet(string step, Func<Attempt, IEnumerator> play, int most = Attempt.Most) =>
            Attempt.Until(most, play, Test.Moments.Forget, why => Test.Note(step + "-again", why), why => NeverMet(step, why));

        /// <summary>The verdict of a step whose moment never came.</summary>
        protected virtual void NeverMet(string step, string why) => Test.Fail(step, why);

        /// <summary>
        /// Host: waits until on every screen each wizard stands or lies, no enemy is in an attack of any kind (EnemyKept.Attacks) and no shot flies, all for a quarter of a second.
        /// If that does not come, the try is missed, and says what went on where. The step first takes away what is left of the one before, then calls this and ends if attempt.Missed is not null.
        /// </summary>
        protected IEnumerator AllQuiet(Attempt attempt)
        {
            Order(QuietOrder);
            bool came = false;
            yield return Within(QuietLimitSec, () => came = HostSays(IsQuiet) && Enumerable.Range(1, Guests).All(guest => GuestSays(guest) == IsQuiet), orNot: "the try is missed then");
            if (!came) attempt.Miss($"it was not quiet before it: on the host {Noise()}; {string.Join("; ", Enumerable.Range(1, Guests).Select(guest => $"on {NameOf(guest)} {GuestSays(guest)}").ToArray())}");
        }

        private bool ObeysQuiet(string[] order, bool isNew, float now)
        {
            if (order[1] != QuietOrder) return false;
            string noise = Noise();
            if (isNew || noise != "") _noisyAt = now;
            Answer(order, noise == "" && now - _noisyAt >= QuietSec ? IsQuiet : "not yet: " + noise.Replace('|', '/'));
            return true;
        }

        // What goes on on this screen, "" = nothing.
        private static string Noise()
        {
            for (int slot = 0; slot < GameController.playerScripts.Length; slot++)
                if (Wizard(slot) is Player wizard && wizard != null && wizard.fsm != null && wizard.gameObject.activeInHierarchy && !IsFree(wizard) && wizard.fsm.currentStateName != "Dead")
                    return $"{NameOf(slot)} is in {wizard.fsm.currentStateName}";
            foreach (var enemy in LivingEnemies())
                if (enemy.enabled && enemy.fsm != null && EnemyKept.Attacks(enemy.fsm.currentState)) return $"{enemy.name} is in {enemy.fsm.currentStateName}";
            var flies = SceneThings.All<Projectile>().FirstOrDefault(shot => !ShotTakeBack.IsEnding(shot));
            return flies == null ? "" : $"{flies.name} flies";
        }
    }
}
#endif
