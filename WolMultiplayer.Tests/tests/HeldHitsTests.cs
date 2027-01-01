// Network/HeldHits.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeldHitsTests
    {
        private static WizardHit On(int slot, int damage) => new WizardHit { Slot = (byte)slot, Damage = damage };

        [Test]
        private static void AHitWaitsForTheRevival()
        {
            var held = new HeldHits();
            bool dead = true;
            held.Add(On(1, 62), 10f);
            held.Add(On(0, 5), 10f);
            held.Add(On(1, 7), 10.01f);
            T.Check(held.Take(s => s == 1 && dead, 10.02f, out var hit) && hit.Damage == 5, "a living wizard's hit does not wait");
            T.Check(!held.Take(s => s == 1 && dead, 10.02f, out _), "still dead here");
            dead = false;
            T.Check(held.Take(s => s == 1 && dead, 10.03f, out hit) && hit.Damage == 62, "the first");
            T.Check(held.Take(s => s == 1 && dead, 10.03f, out hit) && hit.Damage == 7, "the second");
            T.Check(!held.Take(s => false, 10.03f, out _), "each once");
        }

        [Test]
        private static void ABlowFromBeforeTheDeathIsNotShownAfterALaterRevival()
        {
            var held = new HeldHits();
            held.Add(On(1, 62), 10f);
            for (float now = 10f; now < 13f; now += 0.017f) T.Check(!held.Take(s => true, now, out _), "dead"); // it is asked in every frame
            T.Check(!held.Take(s => false, 13f, out _), "revived much later");
        }

        // moments-4 2026-12-28_17-23-41, 56.9 s: after a standstill of the line the press and the blow that ended its cast came in one frame.
        [Test]
        private static void ABlowWaitsForTheCastThatItEnded()
        {
            var held = new HeldHits();
            bool toCome = true;
            held.Add(On(0, 1), 10f);
            held.Add(On(0, 2), 10f);
            held.Add(On(2, 3), 10f);
            System.Func<WizardHit, bool> waits = hit => hit.Damage == 1 && toCome;
            T.Check(held.Take(_ => false, 10f, out var one, waits) && one.Damage == 3, "a blow on another wizard does not wait");
            T.Check(!held.Take(_ => false, 10f, out _, waits), "a later blow on the same one does not overtake it");
            toCome = false;
            T.Check(held.Take(_ => false, 10.017f, out one, waits) && one.Damage == 1, "the cast has begun");
            T.Check(held.Take(_ => false, 10.017f, out one, waits) && one.Damage == 2, "then the next");
            toCome = true;
            held.Add(On(0, 1), 20f);
            T.Check(!held.Take(_ => false, 20f, out _, waits) && !held.Take(_ => false, 20.03f, out _, waits), "in the frame in which it came, and in the next one");
            T.Check(held.Take(_ => false, 20.01f + HeldHits.CastSec, out one, waits), "not for longer, if the cast does not begin");
        }

        // roles 2026-12-31_11-34-17: the clock went on at the title screen after each session.
        [Test]
        private static void NoTimePassesWhileNothingWaits()
        {
            var clock = typeof(HeldHits).GetField("_waited", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var last = typeof(HeldHits).GetField("_last", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var held = new HeldHits();
            held.Add(On(1, 4), 10f);
            T.Check(!held.Take(_ => true, 10.05f, out _), "it waits");
            held.Clear();
            for (float now = 10.1f; now < 12f; now += 0.017f) T.Check(!held.Take(_ => false, now, out _), "nothing is there");
            T.Check((float)clock.GetValue(held)! == 0f && (float)last.GetValue(held)! == 0f, "as after Clear");
            held.Add(On(1, 5), 60f);
            for (float now = 60f; now < 60.4f; now += 0.017f) T.Check(!held.Take(_ => true, now, out _), "a later one waits");
            T.Check(held.Take(_ => false, 60.42f, out var hit) && hit.Damage == 5, "as long as the first");
        }

        // cast-after-stun 2026-12-30_12-23-16: the standstill lay in the very frame in which the blow was put aside, and the next one threw it away.
        [Test]
        private static void ALongFrameLosesNoBlow()
        {
            foreach (float frame in new[] { 0.017f, 0.3f, 0.517f, 3f })
            {
                var held = new HeldHits();
                held.Add(On(0, 1), 10f);
                held.Add(On(0, 2), 10f);
                T.Check(!held.Take(_ => false, 10f, out _, hit => hit.Damage == 1), "it waits for its cast");
                T.Check(held.Take(_ => false, 10f + frame, out var one, _ => false) && one.Damage == 1, $"the cast has begun, {frame} s later");
                T.Check(held.Take(_ => false, 10f + frame, out one, _ => false) && one.Damage == 2, $"and the one behind it, {frame} s later");
                held.Add(On(1, 3), 20f);
                T.Check(!held.Take(_ => true, 20f, out _), "dead here");
                T.Check(held.Take(_ => false, 20f + frame, out one) && one.Damage == 3, $"revived with the next frame, {frame} s later");
            }
        }

        // cast-after-stun 2026-12-30_13-12-56: the press came with the blow in the frame after a standstill, had its turn in the next one, and the cast began in the third.
        [Test]
        private static void ABlowWaitsForTheTurnOfItsPressAndForTheCast()
        {
            foreach (float first in new[] { 0.017f, 0.06f, 0.517f, 3f })
                foreach (float second in new[] { 0.017f, 0.06f, 0.3f })
                {
                    string what = $"frames of {first} and {second} s: ";
                    var held = new HeldHits();
                    held.Add(On(0, 1), 10f);
                    float turn = 10f + first, casts = turn + second;
                    T.Check(!held.Take(_ => false, 10f, out _, _ => true) && !held.Take(_ => false, 10f, out _, _ => true), what + "the press waits for its turn");
                    T.Check(!held.Take(_ => false, turn, out _, _ => true), what + "it has its turn");
                    T.Check(held.Take(_ => false, casts, out var one, _ => false) && one.Damage == 1, what + "the wizard has cast");

                    var never = new HeldHits();
                    never.Add(On(0, 1), 10f);
                    T.Check(!never.Take(_ => false, 10f, out _, _ => true) && !never.Take(_ => false, turn, out _, _ => true), what + "it waits");
                    T.Check(never.Take(_ => false, turn + 0.06f, out _, _ => true), what + "but not for ever");

                    var end = new CastFirst();
                    var cut = new CastId { Skill = 2, Press = 41, Number = 1 };
                    T.Check(end.Holds(cut, true, 10f) && end.Holds(cut, true, 10f) && end.Holds(cut, true, turn), what + "a fall or a death waits as long");
                    T.Check(!end.Holds(cut, true, turn + 0.06f), what + "and no longer");
                }
        }

        // A dash out of a volley, and a blow 3 ms later: the copy is in the volley still, and the blow must not come first (moments-random-versus 2026-12-29_08-20-18).
        [Test]
        private static void ABlowWaitsForACastThatCutAnother()
        {
            const int dash = 1, volley = 2;
            T.Check(CastFirst.StillComes(false, false, volley, dash), "in another cast: the press cuts that short, as on the host");
            T.Check(CastFirst.StillComes(true, false, -1, dash), "free, or in the slide after a dash");
            T.Check(!CastFirst.StillComes(false, false, dash, dash), "it is in that very cast: nothing to wait for");
            T.Check(!CastFirst.StillComes(false, false, -1, dash), "fallen, or on its way back: it would read the press for nothing");
            // versus-match-chaos 2026-12-30_00-37-58, 145.2 s: the guest stood still from the middle of one stun until after the next blow.
            T.Check(CastFirst.StillComes(false, true, -1, dash), "stunned by the blow before: the host's was free again, for it cast");
        }

        // moments-random-fight 2026-12-30_09-12-03, 61.5 s: the copy had left the press out, and the blow came before the news of the cast.
        [Test]
        private static void ABlowSaysThatThePressWasACast()
        {
            var cut = new CastId { Skill = 1, Press = 2492, Number = 1 };
            T.Check(CastFirst.IsOwed(cut, 2492, 0), "met, and nothing was cast with it");
            T.Check(!CastFirst.IsOwed(cut, 2492, 1), "it was cast here");
            T.Check(!CastFirst.IsOwed(cut, 2400, 0) && !CastFirst.IsOwed(cut, 2500, 0), "not met yet, or a later one was");
            T.Check(!CastFirst.IsOwed(new CastId { Skill = 1, Press = 2492, Number = 2 }, 2492, 0), "a later cast of a held button");
            T.Check(!CastFirst.IsOwed(default(CastId), 0, 0), "nothing was cut");
        }

        // The same with a fall, a death and a pull: every news of the wizard says those again, so here no news is kept.
        [Test]
        private static void AFallWaitsForTheCastThatItEnded()
        {
            var first = new CastFirst();
            var cut = new CastId { Skill = 2, Press = 40, Number = 1 };
            T.Check(!first.Holds(cut, false, 5f), "the press is not here, or read already");
            T.Check(first.Holds(cut, true, 10f) && first.Holds(cut, true, 10.03f), "it waits");
            T.Check(!first.Holds(cut, false, 10.03f), "the cast has begun");
            T.Check(!first.Holds(cut, true, 10.01f + CastFirst.LongestSec), "not for longer");
            T.Check(!first.Holds(new CastId { Skill = 2, Press = 41, Number = 2 }, true, 20f), "a cast of a held button waits for no press");
            T.Check(!first.Holds(default(CastId), true, 20f), "nothing was cut");
            T.Check(first.Holds(new CastId { Skill = 2, Press = 42, Number = 1 }, true, 20f), "the next one has its own time");
            first.Clear();
            T.Check(first.Holds(new CastId { Skill = 2, Press = 42, Number = 1 }, true, 99f), "a new session begins anew");
        }

        // moments-versus at 120 pictures a second 2026-12-31_16-46-40, 82.0 s: the blow came by its own way, before the press.
        [Test]
        private static void ABlowWaitsForAPressThatIsNotEvenHere()
        {
            T.Check(CastFirst.IsUnheard(4234, 4233), "the press is still on its way");
            T.Check(!CastFirst.IsUnheard(4234, 4234) && !CastFirst.IsUnheard(4234, 4300), "it is here, or something later: CastWaits knows whether it has been read");
            T.Check(CastFirst.IsUnheard(2, 65534) && !CastFirst.IsUnheard(65534, 2), "the numbers begin anew");
            T.Check(!CastFirst.IsUnheard(0, 65000), "no press");
        }

        // blow-before-press-versus 2026-12-31_18-36-12, 17.7 s: the host stood still for 0.89 s, and the press was heard as the wait for it was nearly over.
        [Test]
        private static void EachStepOfAPressHasItsFrames()
        {
            foreach (bool told in new[] { true, false })
            {
                var held = new HeldHits();
                var step = CastStep.Unheard;
                held.Add(On(0, 1), 10f);
                bool Waits(float now) => !held.Take(_ => false, now, out _, _ => true, told ? _ => step : (System.Func<WizardHit, CastStep>?)null);
                T.Check(Waits(10f) && Waits(10.017f) && Waits(10.034f), "0.05 s");
                step = CastStep.Owed;
                T.Check(Waits(10.06f) == told && (!told || Waits(10.077f)), $"the copy begins the cast in the next frame, told {told}");
                if (told) T.Check(!Waits(10.094f), "and no longer");
            }
            var fall = new CastFirst();
            var cut = new CastId { Skill = 2, Press = 413, Number = 1 };
            T.Check(fall.Holds(cut, true, 10f) && fall.Holds(cut, true, 10.03f) && fall.Holds(cut, true, 10.06f, CastStep.Waits) && fall.Holds(cut, true, 10.077f, CastStep.Waits)
                && !fall.Holds(cut, true, 10.094f, CastStep.Waits), "a fall the same");
        }
    }
}
