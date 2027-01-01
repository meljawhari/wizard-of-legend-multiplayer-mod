// Another player's wizard casts on this screen as long as on the host's, also when it missed what ended the cast.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CopiedCastTests
    {
        private const float News = 1f / 60f;

        // When the copy is told to stop, seconds after the first news; -1: never. The copy casts from begin to
        // end, the host's wizard until hostEnd.
        private static float Stopped(float begin, float end, float hostBegin, float hostEnd)
        {
            var copy = new CopiedCast();
            var cast = new object();
            for (int i = 0; i < 300; i++)
            {
                float now = i * News;
                bool casting = now >= begin && now < end;
                if (copy.IsOver(now < hostBegin || now >= hostEnd, casting ? cast : null, now)) return now;
            }
            return -1f;
        }

        // Somebody joins in the middle of a cast that a friend holds: the copy begins it once, and only while it is held.
        // No-aim 2026-12-30_13-39-51, 52.9 s: Tele Strike from a button held in a Fireball. The guest's game stood still from 52.27 to 52.62 s; the host's wizard cast from 52.32 to 52.61 s,
        // so no news of that cast was ever taken. The copy began it at 52.65 s.
        [Test]
        private static void ACastThatBeganAndEndedInAStandstillWasNotRefused()
        {
            foreach (bool stoodStill in new[] { true, false })
            {
                var copy = new CopiedCast();
                const ushort Press = 2470;
                ushort met = 2460;
                float at = 52f, ended = 0f;
                for (; at < 52.27f; at += 0.016f) copy.Refused(false, met++, 0, true, at);
                // The same without a standstill: the host's wizard is seen to come out of its Fireball and to cast nothing. That press was refused.
                for (; !stoodStill && at < 52.62f; at += 0.016f) copy.Refused(at > 52.33f, met++, 0, true, at);
                met = 2482;
                at = 52.62f;
                for (; at < 53f; at += 0.016f)
                    if (copy.Refused(!stoodStill || at > 52.85f, met++, at >= 52.65f ? Press : (ushort)0, true, at, 2, true) && ended == 0f) ended = at;
                T.Check(ended > 0f != stoodStill, stoodStill ? $"goes on to its end: {ended:F2}" : $"still ends: {ended:F2}");
            }
        }

        // Of a copy that is ended because the host's wizard is free the strike is made only if the host's came to the end of that very cast.
        [Test]
        private static void OnlyACastThatCameToItsEndHasStruck()
        {
            bool RanOut(params int[] busyWith)
            {
                var copy = new CopiedCast();
                foreach (int casting in busyWith) copy.HostIs(false, casting);
                copy.HostIs(true, -1);
                return copy.RanOut(2);
            }
            T.Check(RanOut(-1, 2, 2), "it stood free right after its cast");
            T.Check(!RanOut(2, -1), "a blow, a fall or a slide came between");
            T.Check(!RanOut(2, 1), "it dashed out of it");
            T.Check(!RanOut(), "it was never seen in it");
            T.Check(!new CopiedCast().RanOut(-1), "the copy casts nothing");
        }

        [Test]
        private static void ACastThatWasHeldBeforeOneJoinedBeginsLate()
        {
            float Begun(bool holds, bool free, int castsHere, int casting = 2)
            {
                var copy = new CopiedCast();
                for (int i = 0; i < 120; i++)
                    if (copy.MissedHeld(casting, holds, free, castsHere, i * News)) return i * News;
                return -1f;
            }
            float begun = Begun(true, true, 0);
            T.Check(begun > CopiedCast.LateSec && begun < CopiedCast.LateSec + 2 * News, $"begun after {begun:F2} s");
            T.Equal(-1f, Begun(false, true, 0), "the button is up, or the arcana is over by itself");
            T.Equal(-1f, Begun(true, false, 0), "the copy is busy");
            T.Equal(-1f, Begun(true, true, 1), "it has had this cast");
            T.Equal(-1f, Begun(true, true, 0, -1), "the host's wizard casts nothing");

            // A press on the usual way is not overtaken: between two short casts the clock begins anew.
            var other = new CopiedCast();
            for (int i = 0; i < 120; i++) T.Check(!other.MissedHeld(i / 10 % 2 == 0 ? 2 : 3, true, true, 0, i * News), "another arcana every 0.17 s");
        }

        // moments-random 2026-12-29_15-24-56, 92.3 s: Shock Nova, its button tapped once more, Shock Dragon held. The copy was 6 ms ahead.
        [Test]
        private static void OneThatIsAheadOfTheHostKeepsItsNextCast()
        {
            const int Nova = 3, Dragon = 4;
            const ushort Press = 4122, Met = 4180;
            bool Leaves(bool wasInIt, float after)
            {
                var copy = new CopiedCast();
                for (float t = 10f; t < 10.3f; t += 0.0167f)
                {
                    copy.HostCasts(Nova, Met);
                    copy.CopyCasts(wasInIt ? Nova : -1, t);
                }
                copy.HostCasts(Nova, Met);
                copy.CopyCasts(Dragon, 10.3f + after);
                return copy.TookAnother(Dragon, Press, true, Met, Nova, false, 10.3f + after);
            }

            T.Check(!Leaves(true, 0.005f), "the news is of the cast that both had");
            T.Check(Leaves(false, 0.005f), "the host's wizard casts one that the copy did not have");
            T.Check(Leaves(true, 0.4f), "it still casts that one, long after");
        }

        [Test]
        private static void ACastThatABlowEndedOnTheHostEndsWithoutItsNews()
        {
            foreach (ushort press in new ushort[] { 100, 65535 })
            {
                var cast = new CastId { Skill = 3, Press = press, Number = 1 };
                var none = new CastId { Skill = -1 };
                ushort after = Numbers.After(press), before = (ushort)(press - 1);
                bool Ends(ushort met, CastId later, CastId last)
                {
                    var copy = new CopiedCast();
                    T.Check(!copy.MissedTheBlow(false, met, cast), "no stun");
                    T.Check(!copy.MissedTheBlow(true, met, cast), "the blow can still come");
                    T.Check(!copy.MissedTheBlow(true, met, later), "and still");
                    bool ends = copy.MissedTheBlow(false, met, last);
                    T.Check(!copy.MissedTheBlow(false, met, last), "once");
                    return ends;
                }
                T.Check(Ends(after, cast, cast), "it goes on here alone");
                T.Check(Ends(press, cast, new CastId { Skill = 3, Press = after }), "a newer press that has begun nothing");
                T.Check(!Ends(before, cast, cast), "a press that the host's has not met: a signature that ends the stun");
                T.Check(!Ends(after, none, none), "the blow came");
                T.Check(!Ends(after, none, new CastId { Skill = 3, Press = press, Number = 2 }), "the blow came, and it casts again");
                T.Check(!Ends(after, cast, new CastId { Skill = 3, Press = after, Number = 1 }), "a newer cast");
                T.Check(!Ends(after, cast, new CastId { Skill = 2, Press = after, Number = 1 }), "another arcana");
            }
        }

        [Test]
        private static void OnlyTheStoppedCastIsLeft()
        {
            var stopped = new CastId { Skill = 2, Press = 755, Number = 1 };
            T.Check(CopiedCast.HoldsItsWizard(true, stopped, stopped), "its wizard is still in it");
            T.Check(!CopiedCast.HoldsItsWizard(false, stopped, stopped), "the wizard does something else");
            T.Check(!CopiedCast.HoldsItsWizard(true, stopped, new CastId { Skill = 2, Press = 790, Number = 1 }), "a newer press");
            T.Check(!CopiedCast.HoldsItsWizard(true, stopped, new CastId { Skill = 2, Press = 755, Number = 2 }), "a later cast with the same press");
            T.Check(CopiedCast.HoldsItsWizard(true, new CastId { Skill = 2, Press = 755, Number = 2 }, new CastId { Skill = 2, Press = 755, Number = 3 }), "one of the later casts");
            T.Check(!CopiedCast.HoldsItsWizard(true, default(CastId), default(CastId)), "a cast that nobody knows");
        }

        // versus-match-lightning 2026-12-27_22-37-17, 36.7 s: the host's wizard met the press in a stun. The copies cast and kept the cooldown.
        [Test]
        private static void ARefusedCastGivesItsCooldownBackOnce()
        {
            var copy = new CopiedCast();
            T.Check(!copy.WasRefused(2, 755, false, false), "the host has not said so");
            T.Check(!copy.WasRefused(2, 755, true, true), "the copy still casts");
            T.Check(copy.WasRefused(2, 755, true, false), "given back");
            T.Check(!copy.WasRefused(2, 755, true, false), "once");
            T.Check(copy.WasRefused(1, 755, true, false), "each button has its own");
            T.Check(copy.WasRefused(2, 903, true, false), "and each press");
            T.Check(!copy.WasRefused(2, 0, true, false), "no press known");
            // refused-sweep-chaos 2026-12-28_06-59-52: the copy stayed in the signature longer than the host's word about the press lasts.
            T.Check(!copy.WasRefused(3, 1775, true, true), "heard while the copy casts");
            T.Check(!copy.WasRefused(3, 1775, false, true), "the word is gone, the copy still casts");
            T.Check(copy.WasRefused(3, 1775, false, false), "kept until it is out");
            T.Check(!copy.WasRefused(3, 1879, false, false), "not of another press");
        }

        [Test]
        private static void OnlyACopyThatCastsWhatTheHostsWizardWasStunnedOutOfIsCutShort()
        {
            T.Check(CopiedCast.CutsShort(true, false, false, true), "a copy in a cast that the host never made");
            T.Check(!CopiedCast.CutsShort(false, false, false, true), "no word of a stun");
            T.Check(!CopiedCast.CutsShort(true, true, false, true), "the own wizard is led by its own rules");
            T.Check(!CopiedCast.CutsShort(true, false, true, true), "the host's wizard casts it after all");
            T.Check(!CopiedCast.CutsShort(true, false, false, false), "nothing to cut");
        }

        // moments-versus 2026-12-29_02-31-43, 174.6 s: the host left the press out, no blow came, and the Earth Jump struck on its player's screen alone.
        [Test]
        private static void AnOwnRefusedCastEndsWithoutABlow()
        {
            float EndsAt(System.Func<int, ushort> press, System.Func<int, bool> free, float step = News, bool gapless = false)
            {
                var own = new CopiedCast();
                for (int i = 0; i < 60; i++)
                    if (own.EndsWithoutABlow(press(i), free(i), gapless, i * step)) return i * step;
                return -1f;
            }
            float at = EndsAt(i => 755, i => true);
            T.Check(at >= CopiedCast.RefusedSec && at < CopiedCast.RefusedSec + 2 * News, "the host's wizard stands: the cast ends before most strikes");
            T.Equal(-1f, EndsAt(i => 0, i => true), "nothing was refused");
            T.Equal(-1f, EndsAt(i => 755, i => false), "the host's wizard is stunned, or casts with the button still down");
            T.Equal(-1f, EndsAt(i => 755, i => i % 3 != 0), "free only between two blows");
            T.Equal(-1f, EndsAt(i => (ushort)(755 + i / 3), i => true), "each press has its own time");
            T.Equal(-1f, EndsAt(i => 755, i => true, 0.1f), "after a gap nobody knows what the host's did meanwhile");
            // A computer with 15 pictures a second, on either side: none was lost.
            T.Check(EndsAt(i => 755, i => true, 1f / 15f, true) is float slow && slow > 0f && slow < 0.1f, "slow pictures are no gap");
            T.Equal(-1f, EndsAt(i => 755, i => false, 1f / 15f, true), "nor is the host's free for it");
            T.Equal(-1f, EndsAt(i => 755, i => true, 0.3f, true), "in so long a standstill a whole cast has room");
        }

        [Test]
        private static void ACastThatEndsByItselfIsLeftAlone()
        {
            T.Equal(-1f, Stopped(1f, 2f, 1f, 2f), "no delay");
            T.Equal(-1f, Stopped(0.95f, 2f, 1f, 2f), "the press came before the news");
            T.Equal(-1f, Stopped(1.2f, 2.2f, 1f, 2f), "0.2 s late");
            T.Equal(-1f, Stopped(2.1f, 3f, 1f, 2f), "all of it came when the host's was over");
            T.Equal(-1f, Stopped(1f, 1.5f, 1f, 4f), "the host's lasts longer");
        }

        // When the copy is told to stand up, seconds after the first news; -1: never. Both fall from begin to end.
        private static float StoodUp(float begin, float end, float hostBegin, float hostEnd, float ahead = 0f)
        {
            var copy = new CopiedCast();
            var fall = new object();
            for (int i = 0; i < 300; i++)
            {
                float now = i * News;
                if (copy.IsWrong(now < hostBegin || now >= hostEnd, now >= begin && now < end ? fall : null, now, ahead)) return now;
            }
            return -1f;
        }

        [Test]
        private static void OnlyAFallThatTheHostHasNotEnds()
        {
            T.Equal(-1f, StoodUp(1f, 3f, 1f, 3f), "both fall");
            T.Equal(-1f, StoodUp(1.2f, 3.2f, 1f, 3f), "the copy 0.2 s later");
            T.Equal(-1f, StoodUp(1f, 3f, 1.2f, 3.2f), "the copy 0.2 s earlier");
            T.Equal(-1f, StoodUp(1f, 3f, 1.4f, 3.4f, 0.2f), "the own wizard, 0.4 s ahead of the news");
            // relics-5 2026-12-27_14-03-04, 102.9 s: a frame of 96 ms carried the copy over the pit, for 2.06 s
            float at = StoodUp(1f, 3f, 9f, 9f);
            T.Check(at >= 1f + CopiedCast.LateSec && at < 1f + CopiedCast.LateSec + 3 * News, $"stands at {at}");
        }

        [Test]
        private static void AForgottenCastEnds()
        {
            float at = Stopped(1f, 2.8f, 1f, 2f); // fault-bandwidth-256k-versus, client3, 88.9 s: 0.8 s too long
            T.Check(at >= 2f + CopiedCast.LateSec && at < 2f + CopiedCast.LateSec + 3 * News, $"stopped at {at}");
        }

        // When the copy is told to cast too, seconds after the host's cast began; -1: never.
        private static float Repeated(ushort press, ushort met, ushort metHere, int castsHere = 0, bool free = true, float lasts = 1f, bool leftOut = false)
        {
            var copy = new CopiedCast();
            T.Check(!copy.Missed(-1, (ushort)(press - 1), (ushort)(press - 1), 0, 0, free, 0f), "the host stands");
            for (int i = 1; i < 60; i++)
                if (copy.Missed(i * News < lasts ? 2 : -1, (ushort)(met + i - 1), metHere, press, castsHere, free, i * News, leftOut)) return (i - 1) * News;
            return -1f;
        }

        // spells-versus-fire-host 2026-12-27_11-53-07, 61.5 s: the host's wizard cast 8 ms after its charge was back. The
        // charge of the copy came back 2 ms after the press, and it did nothing.
        [Test]
        private static void ACastThatTheCopyRefusedIsRepeated()
        {
            foreach (ushort press in new ushort[] { 3095, 65535, 1 }) // the number wraps
            {
                float at = Repeated(press, press, press);
                T.Check(at >= CopiedCast.MissedSec && at < CopiedCast.MissedSec + 2 * News, $"press {press}: repeated after {at}");
            }
            T.Equal(0f, Repeated(100, 100, 100, leftOut: true), "the copy never got that press: at once");
            T.Equal(-1f, Repeated(100, 100, 100, castsHere: 1, leftOut: true), "it cast with another");
            T.Equal(-1f, Repeated(100, 100, 100, castsHere: 1), "it cast already");
            T.Equal(-1f, Repeated(100, 100, 100, free: false), "it is hit, or casts something else");
            T.Equal(-1f, Repeated(100, 100, 100, lasts: 0.04f), "over at once");
        }

        // moments-random-fight 2026-12-31_19-21-11, 34.6 s: until it was told to cast with the host, the news of the host's lunge led the copy on.
        [Test]
        private static void ACopyThatMayCastYetStandsBy()
        {
            var copy = new CopiedCast();
            T.Check(!copy.Missed(-1, 99, 99, 0, 0, true, 0f) && !copy.StandsBy(-1, 99, 99, 0, 0, true, 0.01f), "the host stands");
            bool told = false;
            for (int i = 0; i < 10 && !told; i++)
            {
                float now = 1f + i * News;
                T.Check(copy.StandsBy(2, (ushort)(100 + i), (ushort)(100 + i), 100, 0, true, now), $"news {i} of the cast: it stands by");
                told = copy.Missed(2, (ushort)(100 + i), (ushort)(100 + i), 100, 0, true, now);
            }
            T.Check(told, "then it is told to cast");
            T.Check(!copy.StandsBy(2, 104, 104, 100, 1, true, 1.1f), "it has cast");
            T.Check(!copy.StandsBy(2, 104, 104, 100, 0, false, 1.1f), "it is hit, or casts something else");
            T.Check(!copy.StandsBy(2, 104, 99, 100, 0, true, 1.1f), "it has not met that press yet: PressQueue.CastComes");
            T.Check(!copy.StandsBy(2, 104, 104, 0, 0, true, 1.1f), "there was no press");
            T.Check(!copy.StandsBy(2, 120, 120, 100, 0, true, 1.01f + CopiedCast.LateSec), "it will not cast any more, and follows the host's");
        }

        // The copy casts with press 100 at 1 s. hostMeets: when the host's wizard has met it. busyFrom, busyTo: when that one is
        // not free. silent: all messages of 0.4 s are lost from then on. longFrame: the host needs 0.11 s for one frame. When the copy is told to stop, -1: never.
        private static float Stops(float hostMeets, float busyFrom = 9f, float busyTo = 9f, float silent = 9f, ushort press = 100, float longFrame = 9f)
        {
            var copy = new CopiedCast();
            for (int i = 0; i < 120; i++)
            {
                float now = i * News;
                if (now >= silent && now < silent + 0.4f) continue;
                if (now >= longFrame && now < longFrame + 0.11f) continue; // nothing was sent
                ushort met = (ushort)(press + (int)System.Math.Floor((now - hostMeets) * 60f + 0.01f));
                if (copy.Refused(now < busyFrom || now >= busyTo, met, now >= 1f ? press : (ushort)0, silent == 9f, now)) return now;
            }
            return -1f;
        }

        // relic-chance 2026-12-27_12-08-48, 18.3 s: the host pressed in the very frame in which its charge came back, and nothing
        // happened. The charge of the copy was back 25 ms earlier: it cast, and then lacked the charge for a real cast.
        [Test]
        private static void ACastThatTheHostRefusedEnds()
        {
            foreach (ushort press in new ushort[] { 100, 65530, 3 }) // the number wraps
            {
                float at = Stops(1f, press: press);
                T.Check(at >= 1f + CopiedCast.RefusedSec && at < 1.1f, $"press {press}: stopped at {at}, before the first shot");
            }
            T.Check(Stops(1.2f) >= 1.2f + CopiedCast.RefusedSec, "not before the host has met the press");
            // versus-match-air 2026-12-27_13-30-19, 193.1 s: the host met the press in a frame of 110 ms.
            float after = Stops(0.98f, longFrame: 0.95f);
            T.Check(after >= 1f + CopiedCast.RefusedSec && after < 1.2f, $"a long frame of the host, no message lost: stopped at {after}");
        }

        [Test]
        private static void ACastOfTheHostIsNeverTakenForRefused()
        {
            T.Equal(-1f, Stops(0.98f, busyFrom: 0.98f, busyTo: 1.4f), "it casts too");
            T.Equal(-1f, Stops(0.5f, busyFrom: 0.5f, busyTo: 0.9f), "it is through already, the copy is late");
            T.Equal(-1f, Stops(0.98f, busyFrom: 0.6f, busyTo: 1.1f), "it was busy, and the press waited for the end of that");
            T.Equal(-1f, Stops(0.98f, silent: 0.95f), "no news in that time");
        }

        [Test]
        private static void OnlyThePressOfThatCastIsRepeated()
        {
            T.Equal(-1f, Repeated(120, 100, 130), "pressed again while the host's cast was under way");
            T.Equal(-1f, Repeated(80, 100, 90), "the press of that cast has not come yet, this is an older one");
        }

        // The host's wizard casts again at once: the time from before does not count.
        [Test]
        private static void TheNextCastStartsAnew()
        {
            var copy = new CopiedCast();
            var cast = new object();
            T.Check(!copy.IsOver(true, cast, 1f), "just begun");
            T.Check(!copy.IsOver(false, cast, 1.2f), "the host casts");
            T.Check(!copy.IsOver(true, cast, 1.3f), "over on the host");
            T.Check(!copy.IsOver(true, new object(), 1.6f), "another cast");
            T.Check(!copy.IsOver(true, null, 2f), "none");
            T.Check(!copy.IsOver(true, cast, 3f), "begun again");
            T.Check(!copy.IsOver(true, cast, 3.3f), "not yet begun on the host, as far as is known");
            T.Check(!copy.IsOver(false, cast, 3.4f), "the host casts");
            T.Check(copy.IsOver(true, cast, 3.7f), "too long");
        }

        // The press did nothing at once on its player's screen, and the host's wizard met it in its cast before. Its release came late here, so the copy cast with it.
        [Test]
        private static void ACastByALateReleaseEnds()
        {
            float Ends(bool idle, bool hostCasts)
            {
                foreach (ushort press in new ushort[] { 100, 65530 })
                {
                    var copy = new CopiedCast();
                    float ended = -1f;
                    for (int i = 0; i < 60 && ended < 0f; i++)
                    {
                        float now = i * News;
                        ushort met = (ushort)(press - 10 + (int)(now * 60f));
                        bool free = now >= 0.5f;
                        copy.HostCasts(free ? -1 : hostCasts && now >= 0.4f ? 3 : 1, met);
                        if (copy.Refused(free, met, now >= 0.5f ? press : (ushort)0, true, now, 3, idle)) ended = now;
                    }
                    if (press == 65530) return ended;
                }
                return -1f;
            }
            T.Check(Ends(true, false) >= 0.5f + CopiedCast.RefusedSec, "nobody else casts it");
            T.Equal(-1f, Ends(true, true), "the host's wizard did, after the other one");
            T.Equal(-1f, Ends(false, false), "a press that was a cast is only late");
        }

        [Test]
        private static void ACastThatTheHostMakesAfterTheStunWithTheSamePressIsNotTakenBack()
        {
            var copy = new CopiedCast();
            T.Check(!copy.CastAfterAll(2, 755, true, false), "stunned, and casts nothing");
            T.Check(!copy.CastAfterAll(2, 755, false, true), "casts by a press that was never refused: nothing to remember");
            T.Check(copy.CastAfterAll(2, 755, true, true), "free again, with the button still down");
            T.Check(copy.CastAfterAll(2, 755, true, false), "over there, and the copy is still in it");
            T.Check(!copy.CastAfterAll(2, 903, true, false), "the next press is refused like any other");
        }
    }
}
