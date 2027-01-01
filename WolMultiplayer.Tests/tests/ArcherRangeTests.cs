// Phantoms whose enemy stands elsewhere on the guest's screen, as in spells-chaos 2026-12-28_06-33-36.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ArcherRangeTests
    {
        // 168.5 s: 9.04 units on the host, 8.74 on the guest.
        [Test]
        private static void AnArcherAsksTheHostWhereTheScreensCouldDiffer()
        {
            T.Check(ArcherRange.IsFar(0f, 9.04f) && !ArcherRange.IsFar(0f, 8.74f), "the host's dashed nearer, the guest's did not");
            T.Check(ArcherRange.IsInDoubt(9.04f) && ArcherRange.IsInDoubt(8.74f), "so both are in doubt");
            T.Check(ArcherRange.IsInDoubt(12.5f) && ArcherRange.IsInDoubt(11.5f), "and one that is only just seen, or not");
            foreach (float clear in new[] { 0f, 3f, 7.5f, 10.5f, 14f }) T.Check(!ArcherRange.IsInDoubt(clear), clear + " units: it shoots or dashes at once");
        }

        // shots-apart 2026-12-28_08-32-35: asked at 9.4 units, and the knight walked on to more than 10.14 before the word came.
        [Test]
        private static void AnArcherThatAsksWaitsAlsoWhenItsTargetWalksAway()
        {
            float since = -1f;
            T.Check(ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(10.2f), 5f) && since < 0f, "clear from the start: at once");
            T.Check(!ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(9.4f), 5f), "in doubt: it asks");
            T.Check(!ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(10.2f), 5.1f), "out of the zone while it waits");
            T.Check(ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(9.4f), 6.01f), "not forever: the host's may be gone");
        }

        // shots-apart-versus 2026-12-31_00-59-22: the guest's archers stood ready at about 274.83 s, the host's picked at 275.113 after a picture of 155 ms. At about 275.10 the guest's had dashed.
        [Test]
        private static void AnArcherInDoubtWaitsForAWordThatASlowPictureMadeLate()
        {
            float since = -1f;
            T.Check(!ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(8.5f), 274.83f), "it asks");
            T.Check(!ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(8.5f), 275.1f), "where it gave up in that run");
            T.Check(!ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(8.5f), 275.14f), "the word of that run");
            T.Check(!ArcherRange.GoesOn(ref since, ArcherRange.IsInDoubt(8.5f), 275.3f), "and of a longer picture");
        }

        [Test]
        private static void TheGamesComparisonComesOutAsTheHosts()
        {
            foreach (float length in new[] { 1f, 8.5f, 8.94f, 8.95f, 9.4f, 12f })
                foreach (bool hosts in new[] { true, false })
                {
                    float x = 0.6f * length, y = -0.8f * length, by = ArcherRange.Stretch(x, y, hosts);
                    T.Check(by > 0f, "the way stays the same");
                    T.Equal(hosts, ArcherRange.IsFar(by * x, by * y), $"{length} units, the host's is far: {hosts}");
                    if (ArcherRange.IsFar(x, y) == hosts) T.Equal(1f, by, "nothing to change");
                }
            T.Equal(1f, ArcherRange.Stretch(0f, 0f, true), "no way at all");
        }

        [Test]
        private static void AnArchersWordSaysBoth()
        {
            foreach (byte pick in new byte[] { 1, 5, 127 })
                foreach (bool nearer in new[] { true, false })
                {
                    var word = ShotTargetWire.Read(ShotTargetWire.Write(new ShotTarget { Kind = ShotTarget.Archer, Index = 2, Round = ShotTargetWire.ArcherRound(pick, nearer) }));
                    T.Equal((int)pick, ShotTargetWire.Pick(word), "which pick");
                    T.Equal(nearer, ShotTargetWire.DashesNearer(word), "and whether it dashes");
                }
            var orb = new ShotTarget { Kind = ShotTarget.Orb, Round = 200 };
            T.Check(ShotTargetWire.Pick(orb) == 200 && !ShotTargetWire.DashesNearer(orb), "only an archer's");
        }

        // 81.7 s: the guest's knight looked 2 ms before its enemy appeared there.
        [Test]
        private static void AKnightThatFindsNobodyLooksOnForAMoment()
        {
            T.Check(SharedRun.StillLooks(0f) && SharedRun.StillLooks(0.1f), "at first");
            T.Check(SharedRun.StillLooks(0.25f), "and while the host's word is late for a slow picture of the host's");
            T.Check(!SharedRun.StillLooks(0.41f), "but never for long");
            T.Equal(AwaitWord.WaitSec, SharedRun.Patience(-1), "a round trip that is not known");
        }

        // shots-apart 2026-12-29_14-28-49: the guest's orbs looked at 225.36 s, the host's at 225.56, 77 ms of that for one slow picture of the host's. At 225.55 they had burst.
        [Test]
        private static void AnOrbThatFindsNobodyStaysUntilALateWordIsHere()
        {
            T.Check(SharedRun.OrbStays(0.2f + 0.02f), "the word of that run");
            T.Check(SharedRun.OrbStays(0.12f + 0.25f), "and of a longer picture");
            T.Check(!SharedRun.OrbStays(1.01f), "not forever: the host's may be gone");
        }
    }
}
