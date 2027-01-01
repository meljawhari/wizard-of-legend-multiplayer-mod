// An arcana that begins from a held button begins here when it has begun on its player's own screen, or a moment later; and what a long frame costs.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeldCastTests
    {
        [Test]
        private static void ItWaitsForTheWordButNotForLong()
        {
            var cast = new HeldCast();
            T.Check(cast.Waits(7, false, 10f, out bool waits) && waits, "its player has not begun it");
            T.Check(!cast.Waits(7, false, 10.05f, out waits) && waits, "counted once");
            T.Check(!cast.Waits(7, true, 10.06f, out waits) && !waits, "now it has");
            T.Check(!cast.Waits(7, false, 10f + HeldCast.MostSec + 0.001f, out waits) && !waits, "the word is lost");
            T.Check(!cast.Waits(7, false, 10.2f, out waits) && !waits, "and it does not begin to wait again");
        }

        // moments-1 2026-12-31_05-45-29, 245.7 s: the press had cast the old arcana already as another was swapped in.
        [Test]
        private static void EachCastOfOnePressWaitsAnew()
        {
            var cast = new HeldCast();
            T.Check(cast.Waits(7, false, 10f, out bool waits, 1) && waits && cast.IsWaiting(7, 10.05f), "the second one of that press");
            T.Check(!cast.Waits(7, false, 10.05f, out waits, 1) && waits, "counted once");
            T.Check(!cast.Waits(7, false, 10f + HeldCast.MostSec + 0.001f, out waits, 1) && !waits, "the word is lost");
            T.Check(cast.Waits(7, false, 11f, out waits, 2) && waits, "the third");
            cast.Done();
            T.Check(!cast.Waits(7, false, 11.01f, out waits, 2) && !waits, "made up for");
        }

        [Test]
        private static void ACastThatMetTheEndOfTheSameArcanaComesOnce()
        {
            var owed = new OwedCast();
            T.Check(!owed.Comes(7, 1f) && !owed.Comes(0, 1f), "nothing is owed");
            owed.Meets(7, 1f);
            owed.Meets(7, 1.3f);
            T.Check(owed.Comes(7, 1.316f), "it stands: the time counts from the last frame in which it was busy");
            T.Check(!owed.Comes(7, 1.33f), "once");
            owed.Meets(8, 2f);
            T.Check(!owed.Comes(9, 2.016f), "a newer press begins by itself");
            owed.Meets(9, 3f);
            T.Check(!owed.Comes(9, 3f + OwedCast.AfterSec + 0.001f), "too late");
            owed.Meets(9, 4f);
            owed.Over();
            T.Check(!owed.Comes(9, 4.016f), "a blow came between");
            T.Check(OwedCast.CanBeOwed(0, true, true) && OwedCast.CanBeOwed(0, false, true), "the first cast");
            T.Check(OwedCast.CanBeOwed(1, false, false), "one more after another arcana, from the same held button");
            T.Check(!OwedCast.CanBeOwed(1, true, false) && !OwedCast.CanBeOwed(1, false, true), "a swing, or casts in a row");
        }

        // Both waits are 0.1 s, and a standstill of 0.25 s is one frame.
        [Test]
        private static void AStandstillDoesNotUseUpTheWait()
        {
            var time = new PlayedTime();
            var cast = new HeldCast();
            var owed = new OwedCast();
            time.Frame(0.016f, 5f);
            cast.Waits(9, false, time.Now, out _);
            owed.Meets(9, time.Now);
            time.Frame(0.255f, 5.255f);
            cast.Waits(9, false, time.Now, out bool waits);
            T.Check(waits && cast.IsWaiting(9, time.Now), "the word may still come");
            T.Check(owed.Comes(9, time.Now), "it stood up in that frame: the press comes again");
        }

        // A wait by the clock gets back what a stutter took, so what is waited for has its pictures; one of 2 s is over as ever, for on the host that is long past.
        [Test]
        private static void AWaitByTheClockOutlastsAStutterOnly()
        {
            foreach (float stood in new[] { 0.25f, 2f })
            {
                bool goesOn = stood < 1f;
                const float Since = 5f, Before = 5.03f; // two pictures of waiting, then the standstill
                var time = new PlayedTime();
                time.Frame(0.016f, Before);
                float now = Before + stood;
                time.Frame(stood, now);
                float waited = time.Waited(Since, now);
                T.Equal(goesOn, ShotCount.Awaits(0, 1, waited), $"{stood} s: the shot of an enemy");
                T.Equal(goesOn, LateAttack.ComesFirst(0, 1, waited), $"{stood} s: a blow after the rest of an attack");
                T.Equal(goesOn, waited < LateAttack.LongestSec, $"{stood} s: a hit's spark, 0.15 s as HitLooks.WaitSec");
                var held = new HeldParts();
                held.Hold(7, 8, new byte[] { 1 }, Since);
                T.Equal(goesOn ? 0 : 1, held.Overdue(now, time).Count, $"{stood} s: the parts of a blob");
                T.Check(!ShotCount.Awaits(0, 1, time.Waited(Since, now + 0.3f)), $"{stood} s: it ends all the same");
            }
            var played = new PlayedTime();
            played.Frame(0.25f, 5.25f);
            T.Check(System.Math.Abs(played.Waited(5.2f, 5.25f) - 0.05f) < 0.001f, "one that began at the end of the standstill lost nothing");
            T.Check(System.Math.Abs(played.Waited(5.3f, 5.4f) - 0.1f) < 0.001f, "nor one after it");
        }

        // The cooldown goes on in a standstill and is over right after it, so the press is due in the frame in which the clock says that it has waited too long.
        [Test]
        private static void APressForACooldownOutlastsAStutterOnly()
        {
            foreach (float stood in new[] { 0.016f, 0.28f, 2f })
            {
                var presses = new OwnPresses();
                presses.Add(new OwnPresses.Press { Seq = 10, Skill = 2, Cold = true, At = 5f });
                presses.HostCasts(9, -1, 5f);
                presses.HostCasts(10, 2, 5.03f);
                var time = new PlayedTime();
                float now = 5.03f + stood;
                time.Frame(stood, now);
                var step = presses.Next(new StunnedInput(), 12, false, now, out _, 1 << 2, time);
                T.Equal(stood < 1f ? OwnPresses.Step.Repeat : OwnPresses.Step.None, step, $"after {stood} s");
            }
        }

        [Test]
        private static void EachPressWaitsAnew()
        {
            var cast = new HeldCast();
            T.Check(!cast.Waits(0, false, 0f, out bool waits) && !waits, "no press");
            T.Check(cast.Waits(9, false, 1f, out waits) && waits, "a press");
            T.Check(cast.Waits(10, false, 2f, out waits) && waits, "another");
            T.Check(!new HeldCast().Waits(9, true, 1f, out waits) && !waits, "told at once: no wait");
        }

        [Test]
        private static void AWizardThatStoodMeanwhileCastsOnceAfterAll()
        {
            var cast = new HeldCast();
            T.Check(!cast.IsOpen(0f) && !cast.IsWaiting(9, 0f), "nothing waits");
            cast.Waits(9, false, 1f, out _);
            T.Check(cast.IsOpen(1f) && cast.IsOpen(1.2f) && !cast.IsOpen(1f + HeldCast.MakeUpSec + 0.001f), "for a moment");
            T.Check(cast.IsWaiting(9, 1.05f) && !cast.IsWaiting(10, 1.05f) && !cast.IsWaiting(9, 1f + HeldCast.MostSec + 0.001f), "a later press waits behind it, no longer than it does");
            cast.Done();
            T.Check(!cast.IsWaiting(9, 1.01f), "and nothing waits behind it");
            T.Check(!cast.IsOpen(1.01f) && !cast.Waits(9, false, 1.01f, out bool waits) && !waits, "once");
        }
    }
}
