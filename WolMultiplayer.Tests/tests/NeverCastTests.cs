using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class NeverCastTests
    {
        private const int Nova = 2;

        // soak-coop-3p 2026-12-30_08-35-52, 1847.8 s: pressed at 1876.940 s, dead on the host at 1876.977 s, the orb thrown here at 1877.023 s and struck at 1877.863 s.
        [Test]
        private static void ACastBegunJustBeforeTheDeathIsNamedOrWasNever()
        {
            var orb = new CastId { Skill = 0, Press = 100, Number = 1 };
            var before = new CastId { Skill = 5, Press = 60, Number = 1 };
            T.Check(NeverCast.WasNot(orb, default(CastId), 100, 102), "the host had met the press, and no cast ended");
            T.Check(NeverCast.WasNot(orb, before, 100, 102), "another one ended");
            T.Check(NeverCast.WasNot(orb, default(CastId), 103, 100), "begun here after the last input that the host met");
            T.Check(!NeverCast.WasNot(orb, orb, 100, 102), "it was in that very cast");
            T.Check(NeverCast.WasNot(new CastId { Skill = 0, Press = 100, Number = 2 }, orb, 101, 102), "the next one with the button held");
            T.Check(!NeverCast.WasNot(orb, default(CastId), 100, 120), "long enough ago to be over there");
            T.Check(NeverCast.WasNot(orb, default(CastId), 65534, 1), "the numbers of the inputs wrap");
            T.Check(!NeverCast.WasNot(orb, new CastId { Skill = 1, Press = 103, Number = 1 }, 100, 105), "a dash with a later press ended: it may have cut this one short");
            T.Check(!NeverCast.WasNot(default(CastId), default(CastId), 100, 102) && !NeverCast.WasNot(orb, default(CastId), 0, 3), "nothing known of it");
        }

        [Test]
        private static void TheHostNamesTheNewestPressThatItCastWith()
        {
            var none = default(CastId);
            // steps-cut-2 2026-12-30_13-45-21: the dash was over 5 inputs after its press, and then the wizard fell. Its wind stays.
            var dash = new CastId { Skill = 1, Press = 1846, Number = 1 };
            ushort begun = NeverCast.NewestPress(new[] { none, dash, new CastId { Skill = 2, Press = 1805, Number = 1 } }, 1851);
            T.Equal(1846, (int)begun, "the dash is the newest");
            T.Check(!NeverCast.NeverBegan(dash, none, begun, 1846, 1851), "the host's wizard did dash");
            // fallen-press-versus 2026-12-30_13-49-42: nine inputs met at once, and dead before the cast.
            var orb = new CastId { Skill = 0, Press = 2000, Number = 1 };
            begun = NeverCast.NewestPress(new[] { new CastId { Skill = 0, Press = 1300, Number = 4 }, none, new CastId { Skill = 2, Press = 1700, Number = 1 } }, 2008);
            T.Equal(1700, (int)begun, "whatever button it was");
            T.Check(NeverCast.NeverBegan(orb, none, begun, 1999, 2008), "however many inputs lie between");
            T.Check(!NeverCast.NeverBegan(orb, orb, begun, 1999, 2008), "the word names it");
            T.Check(!NeverCast.NeverBegan(orb, none, 0, 1999, 2008) && !NeverCast.NeverBegan(none, none, begun, 1999, 2008), "nothing known");
            var second = new CastId { Skill = 0, Press = 2000, Number = 2 };
            T.Check(NeverCast.NeverBegan(second, orb, 2000, 2020, 2022), "a held button's next strike has the same press: by the inputs");
            T.Check(!NeverCast.NeverBegan(second, none, 2000, 2020, 2040), "that one may be over there");
            // Never a cast yet, one from before the numbers went round, and the numbers going round just now.
            T.Check(NeverCast.NeverBegan(orb, none, NeverCast.NewestPress(new[] { none }, 2008), 1999, 2008), "the first cast of all");
            T.Check(NeverCast.NeverBegan(orb, none, NeverCast.NewestPress(new[] { new CastId { Skill = 3, Press = 9000, Number = 1 } }, 2008), 1999, 2008), "a press far ahead is an old one");
            T.Check(NeverCast.NeverBegan(new CastId { Skill = 0, Press = 3, Number = 1 }, none, NeverCast.NewestPress(new[] { new CastId { Skill = 1, Press = 65500, Number = 1 } }, 5), 2, 5), "across the end of the numbers");
            T.Equal(0, (int)NeverCast.NewestPress(new[] { orb }, 0), "the host has met no input yet");
        }

        // versus-match-lightning 2026-12-31_12-49-54, 109.6 s: two blows 1 ms apart. The first named the third strike of a held Shock Touch, the second none.
        [Test]
        private static void ASecondBlowDoesNotUndoACastThatTheFirstOneNamed()
        {
            CastId Strike(int number, ushort press = 5832, byte skill = 0) => new CastId { Skill = skill, Press = press, Number = (byte)number };
            T.Check(NeverCast.WasNot(Strike(3), default(CastId), 5846, 5848), "by the inputs alone it never began");
            T.Check(NeverCast.WasNamed(Strike(3), Strike(3)), "the first blow named it");
            T.Check(NeverCast.WasNamed(Strike(2), Strike(3)), "this copy is one behind");
            T.Check(!NeverCast.WasNamed(Strike(4), Strike(3)), "a fourth that the host's never began");
            T.Check(!NeverCast.WasNamed(Strike(3, 5900), Strike(3)), "another press");
            T.Check(!NeverCast.WasNamed(Strike(3, 5832, 1), Strike(3)), "another button");
            T.Check(!NeverCast.WasNamed(Strike(3), default(CastId)) && !NeverCast.WasNamed(default(CastId), default(CastId)), "nothing named");
        }

        // press, casts, refused, hostCasts, hostFree, met, here, inputHere
        [Test]
        private static void TheLaterCastsOfARefusedPressGoOnceTheHostHadItsChance()
        {
            var never = new NeverCast();
            T.Equal(0, (int)never.Look(Nova, 100, 1, true, false, false, 101, true, 103), "refused, still casting here");
            T.Equal(0, (int)never.Look(Nova, 100, 2, false, false, true, 110, true, 130), "cast again: the word about the press is gone by now");
            T.Equal(0, (int)never.Look(Nova, 100, 2, false, false, true, 130, false, 140), "out here at input 140");
            T.Equal(0, (int)never.Look(Nova, 100, 2, false, false, true, 139, false, 142), "the host has not met that input");
            T.Equal(0, (int)never.Look(Nova, 100, 2, false, false, false, 141, false, 143), "nor is it free");
            T.Equal(100, (int)never.Look(Nova, 100, 2, false, false, true, 141, false, 144), "it had its chance and never cast");
            T.Equal(0, (int)never.Look(Nova, 100, 2, false, false, true, 150, false, 151), "once");
        }

        [Test]
        private static void WhatTheHostCastsWithTheHeldButtonStays()
        {
            var never = new NeverCast();
            never.Look(Nova, 100, 1, true, false, false, 101, true, 103);
            never.Look(Nova, 100, 2, false, true, false, 110, true, 120); // the host's casts it
            never.Look(Nova, 100, 2, false, false, true, 130, false, 140);
            T.Equal(0, (int)never.Look(Nova, 100, 2, false, false, true, 150, false, 160), "kept");
        }

        [Test]
        private static void OneCastOrAnEarlierRefusalLeavesNothingMore()
        {
            var never = new NeverCast();
            never.Look(Nova, 100, 1, true, false, false, 101, false, 103);
            T.Equal(0, (int)never.Look(Nova, 100, 1, false, false, true, 110, false, 111), "the first cast went at once");
            never.Look(Nova, 200, 2, true, false, false, 201, true, 203);
            never.Look(Nova, 210, 1, false, false, true, 220, false, 221); // pressed anew
            T.Equal(200, (int)never.Look(Nova, 210, 1, false, false, true, 222, false, 223), "the casts of the refused press, not of the new one");
            T.Equal(0, (int)never.Look(Nova, 300, 2, false, false, true, 310, false, 311), "a press that was not refused");
            never.Look(Nova, 400, 2, true, false, false, 401, false, 403);
            never.Look(Nova, 410, 2, true, false, false, 411, false, 413); // the next one is refused before the word on the first
            T.Equal(400, (int)never.Look(Nova, 410, 2, false, false, true, 420, false, 421), "both are kept");
            T.Equal(410, (int)never.Look(Nova, 410, 2, false, false, true, 422, false, 423), "one after the other");
        }
    }
}
