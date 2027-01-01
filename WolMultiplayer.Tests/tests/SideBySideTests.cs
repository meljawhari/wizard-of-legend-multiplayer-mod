// Two alike side by side: a word of the host must reach the one that it is about. Where the mod pairs by place, name or order, see
// "Two alike side by side" in docs/PROGRESS.md.
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SideBySideTests
    {
        // A signature needs no cooldown: three knights of the normal cast still run when the signature makes five more.
        [Test]
        private static void PhantomsOfTwoCastsAreToldApart()
        {
            ushort normal = HunterNumbers.Cast(700, 1), signature = HunterNumbers.Cast(731, 1), again = HunterNumbers.Cast(731, 2);
            foreach (ushort cast in new[] { normal, signature, again })
            {
                var word = ShotTargetWire.Read(ShotTargetWire.Write(new ShotTarget { Caster = 1, Kind = ShotTarget.Knight, Index = 2, Cast = cast, Target = 0 }));
                T.Equal(1, new[] { normal, signature, again }.Count(c => word.IsAbout(1, c, 2)), "knights that word " + cast + " is about");
                T.Check(word.IsAbout(1, cast, 2) && !word.IsAbout(1, cast, 1) && !word.IsAbout(0, cast, 2), "the third one of that wizard's cast");
            }
        }

        [Test]
        private static void SwordsOfTwoCastsAreToldApart()
        {
            ushort normal = HunterNumbers.Cast(700, 1), signature = HunterNumbers.Cast(731, 1);
            var word = SwordTouchWire.Read(SwordTouchWire.Write(new SwordTouch { Caster = 1, Index = 2, Cast = normal, Target = SwordTouch.Wall }));
            T.Check(word.IsAbout(1, normal, 2) && !word.IsAbout(1, signature, 2), "the older sword, though a newer one has its number too");
            var fall = new ShotPlace { What = ShotEvent.SwordGoesOff, By = 1, Enemy = normal, Number = 2, X = 1f, Y = 2f };
            var back = ShotPlaceWire.Read(ShotPlaceWire.Write(fall));
            T.Check(back.IsSwordOf(1, normal, 2) && !back.IsSwordOf(1, signature, 2) && !back.IsSwordOf(2, normal, 2) && !back.IsSwordOf(1, normal, 3), "its fall too");
            // Both gave one number of a byte before: cast times eight and the sword.
            T.Check(!back.IsSwordOf(1, HunterNumbers.Cast(700, 33), 2), "32 casts on");
            // In one byte a cast that many inputs later had the same number, and a sword sticks for longer than that.
            T.Check(!word.IsAbout(1, HunterNumbers.Cast(700 + 256, 1), 2) && !back.IsSwordOf(1, HunterNumbers.Cast(700 + 256, 1), 2), "4.3 s on");
        }

        [Test]
        private static void TwoChestsSideBySideKeepWhatIsInThem()
        {
            var chests = new List<double> { 0, 0.3, 0.3 };
            Func<double, Func<double, double>> from = at => chest => Math.Abs(chest - at);
            T.Equal(0, Closest.LastOf(chests, c => true, from(0), 0.5), "its own, not the newest within reach");
            T.Equal(2, Closest.LastOf(chests, c => true, from(0.3), 0.5), "at the same place the newest");
            T.Equal(-1, Closest.LastOf(chests, c => true, from(2), 0.5), "none there");
        }

        [Test]
        private static void NewsOfOneShufflerDoesNotWaitForAnother()
        {
            CardShuffleNews At(float x, CardShuffleKind kind) => new CardShuffleNews { X = x, Kind = kind };
            var news = new List<CardShuffleNews> { At(0, CardShuffleKind.Shuffle), At(0, CardShuffleKind.Pick), At(20, CardShuffleKind.Shuffle), At(20, CardShuffleKind.Pick) };
            T.Equal("0 2", string.Join(" ", Enumerable.Range(0, 4).Where(i => CardShuffleNews.IsNext(news, i, 0.5f)).Select(i => i.ToString()).ToArray()), "the oldest of each");
        }

        [Test]
        private static void ARefusedRelicIsNotWaitedFor()
        {
            T.Check(RunChoices.RelicComes(89f, false), "a slow guest is still building its floor");
            T.Check(!RunChoices.RelicComes(RunChoices.RelicLimitSec, false), "it never came");
            T.Check(!RunChoices.RelicComes(1f, true), "it was refused");
        }
    }
}
