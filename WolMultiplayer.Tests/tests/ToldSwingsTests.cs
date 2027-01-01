// Each swing of a held basic arcana goes the way it went on its player's own screen.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ToldSwingsTests
    {
        private static readonly Vector2 Left = new Vector2(-1f, 0f), Right = new Vector2(1f, 0f);

        // moments-random 2026-12-29_15-24-56, 152.3 s: Blazing Blitz (button 3) from the held button, in the frame of a tap of button 5.
        [Test]
        private static void OnlyThePressOfItsOwnButtonSpeaksForACast()
        {
            T.Check(!SwingCount.WentWithItsPress(3, 1 << 5), "another button went down: its way has to be told");
            T.Check(!SwingCount.WentWithItsPress(3, 0), "none did");
            T.Check(SwingCount.WentWithItsPress(3, 1 << 3 | 1 << 5), "its own did");
        }

        // versus-match 2026-12-27_22-10-06, 175.5 s: the player turned between the own swing and the host's.
        [Test]
        private static void ASwingGoesTheWayItsPlayerSaw()
        {
            foreach (int start in new[] { 1000, int.MaxValue - 50 }) // the clock wraps
            {
                int At(int ms) => unchecked(start + ms);
                ulong Name(int count) => SwingCount.NameOf(500, 7, count);
                var told = new ToldSwings();
                T.Check(!told.Of(Name(1), At(0), out _) && !told.Of(0, At(0), out _), "nothing yet");
                told.Hear(Name(1), Right, At(0));
                told.Hear(Name(2), Left, At(90));
                told.Hear(Name(2), Right, At(106));
                T.Check(told.Of(Name(2), At(110), out var way) && way.x == -1f, "the second, as first told");
                T.Check(told.Of(Name(1), At(110), out way) && way.x == 1f, "the first, for a wizard that is late");
                T.Check(!told.Of(Name(3), At(110), out _), "the third is not told yet");
                T.Check(!told.Of(0, At(110), out _), "a swing without a name");
                T.Check(!told.Of(Name(2), At(90 + ToldSwings.FreshMs), out _), "too old");
            }
        }

        [Test]
        private static void ASwingSaysHowCloseThePointerWas()
        {
            var told = new ToldSwings();
            ulong first = SwingCount.NameOf(500, 7, 1), second = SwingCount.NameOf(500, 7, 2);
            told.Hear(first, Right, 1000, PointerNear.Leap | PointerNear.Step);
            told.Hear(first, Right, 1016);
            told.Hear(second, Right, 1090);
            T.Check(told.Of(first, 1100, out _, out byte near) && near == (PointerNear.Leap | PointerNear.Step), "as it began, not as it was later");
            T.Check(told.Of(second, 1100, out _, out near) && near == 0, "the next has its own");
            T.Check(!told.Of(SwingCount.NameOf(500, 7, 3), 1100, out _, out near) && near == 0, "not told");
        }

        // swing-turn-versus 2026-12-30_11-20-42, 146.8 s: aimed, and let go of as the cast had begun. The newest input had no aim, and the host's wizard stayed on the spot.
        [Test]
        private static void ASwingSaysWhetherItHadAnAimAndLaterInputsDoNotChangeThat()
        {
            var told = new ToldSwings();
            ulong aimed = SwingCount.NameOf(500, 7, 1), without = SwingCount.NameOf(500, 7, 2);
            told.Hear(aimed, Right, 1000, PressLook.OfTheCast(3 | PointerNear.Step));
            told.Hear(aimed, Right, 1016, PressLook.OfTheCast(3 | PressLook.AtRest));
            T.Check(told.Of(aimed, 1040, out _, out byte said), "told");
            T.Check(PressLook.BareAimOf(said, true) == PressLook.BareAim.Told && PressLook.BareAimOf(said, false) == PressLook.BareAim.Here, "it leaps, whether its player still aims or not");
            T.Equal(PointerNear.Step, PointerNear.In(said), "the pointer is said beside it");
            told.Hear(without, Right, 1090, PressLook.OfTheCast(3 | PressLook.AtRest));
            told.Hear(without, Right, 1106, PressLook.OfTheCast(3));
            T.Check(told.Of(without, 1110, out _, out said), "told");
            foreach (bool none in new[] { true, false }) T.Check(PressLook.BareAimOf(said, none) == PressLook.BareAim.None, "it stays, also if its player aims by now");
            for (byte look = 0; look <= 4; look++) T.Equal((byte)0, PressLook.OfTheCast(look), "the look of now is not the cast's");
        }

        // The same byte numbers the shots of a volley and the beats of the Chaos Ball.
        [Test]
        private static void OtherWordsNameNoSwing()
        {
            for (int word = 0; word < 256; word++)
            {
                bool shotOrBeat = word < 0x80 || (word & OwnBeats.Mark) != 0;
                T.Equal(!shotOrBeat, SwingCount.IsName((byte)word), $"word {word}");
            }
            for (int press = 0; press < 65536; press += 7) T.Check(SwingCount.IsName(SwingCount.NameOf((ushort)press, (ushort)(press * 3), press % 9)), $"press {press}");
            var told = new ToldSwings();
            told.Hear(3, Left, 100);
            told.Hear(OwnBeats.Mark | 5, Left, 110);
            T.Check(!told.Of(3, 120, out _) && !told.Of(OwnBeats.Mark | 5, 120, out _), "not kept");
        }

        // After a blow the player's own screen has swung more often than the host's, and both go on with the button held.
        [Test]
        private static void SwingsAreCountedFromTheLastPressOrBlow()
        {
            SwingCount own = default(SwingCount), host = default(SwingCount);
            var early = new HashSet<ulong>();
            for (int i = 0; i < 5; i++) early.Add(own.Next(500, 7));
            for (int i = 0; i < 3; i++) T.Check(early.Contains(host.Next(500, 7)), "the same names before the blow");
            ulong ownFirst = own.Next(500, 8), hostFirst = host.Next(500, 8);
            T.Equal(ownFirst, hostFirst, "the first after it");
            T.Check(!early.Contains(hostFirst), "none of those that the host never made");
            T.Equal(own.Next(500, 8), host.Next(500, 8), "the second");
            T.Equal(own.Next(512, 8), host.Next(512, 8), "another press");
            T.Equal(0UL, own.Next(0, 8), "a press that is not known");
        }

        // The press of a dash says that the swing before it had struck (CutCasts): only the last that was named can be meant.
        [Test]
        private static void OnlyTheLastNamedSwingIsTheNewest()
        {
            ulong first = SwingCount.NameOf(500, 7, 1), second = SwingCount.NameOf(500, 7, 2);
            var told = new ToldSwings();
            T.Check(!told.IsNewest(0) && !told.IsNewest(first), "nothing was named");
            told.Hear(first, new Vector2(1f, 0f), 1000);
            T.Check(told.IsNewest(first) && !told.IsNewest(second), "the first");
            told.Hear(second, new Vector2(1f, 0f), 1090);
            T.Check(told.IsNewest(second) && !told.IsNewest(first), "the wizard here is one behind");
        }

        // swing-turn 2026-12-29_22-38-59, 101.0 s: the second of two Flame Swirls, pressed 64 inputs after the first. With 64 names it had the same one, which was no news.
        [Test]
        private static void TheNextWordIsHeardHoweverManyInputsLater()
        {
            for (int later = 5; later <= 1400; later++)
                for (int casts = 1; casts <= Math.Min(6, later / 5); casts++)
                {
                    var told = new ToldSwings();
                    ulong before = SwingCount.NameOf(5213, 9, casts), next = SwingCount.NameOf((ushort)(5213 + later), 9, 1);
                    told.Hear(before, new Vector2(0f, -1f), 0);
                    told.Hear(next, new Vector2(0f, 1f), later * 17);
                    T.Check(told.Of(next, later * 17, out var way) && way.y > 0f, $"the press {later} inputs after one with {casts} swings");
                }
        }

        // With the sum press * 11 + blow * 29 + count the 30th swing of a held button and the first after a blow had one name, and the word that was said already is no news.
        [Test]
        private static void TheFirstSwingAfterABlowIsNews()
        {
            for (int casts = 1; casts <= 200; casts++)
                for (int blows = 1; blows <= 3; blows++)
                {
                    var told = new ToldSwings();
                    ulong before = SwingCount.NameOf(5213, 9, casts), next = SwingCount.NameOf(5213, (ushort)(9 + blows), 1);
                    told.Hear(before, new Vector2(0f, -1f), 0);
                    told.Hear(next, new Vector2(0f, 1f), 300);
                    T.Check(told.Of(next, 300, out var way) && way.y > 0f, $"swing {casts}, {blows} blows, and the first after them");
                }
        }

        // A swing takes about 90 ms, five to six inputs, so a later press cannot follow sooner than that.
        [Test]
        private static void NoTwoSwingsOfHalfASecondShareAName()
        {
            foreach (ushort press in new ushort[] { 100, 65520 })
                for (int casts = 1; casts <= 6; casts++)
                    for (int later = casts * 5; later <= 30; later++)
                        for (int first = 1; first <= casts; first++)
                            for (int second = 1; second <= 1 + (30 - later) / 5; second++)
                                T.Check(SwingCount.NameOf(press, 9, first) != SwingCount.NameOf((ushort)(press + later), 9, second),
                                    $"swing {first} of {press} and swing {second} of the press {later} inputs later");
        }

        // versus-match-air 2026-12-29_20-36-03, 74.5 s: the player's screen stood still for 96 ms, so the host's third and fourth swing struck where the player had aimed a swing before.
        [Test]
        private static void ACopyThatIsAheadWaitsForTheWayOfItsSwing()
        {
            ulong Name(int count) => SwingCount.NameOf(500, 7, count);
            int[] own = { 0, 100, 300, 400, 500 }; // when each swing began on the player's screen, which stood still before the third; the word needs 20 ms
            var told = new ToldSwings();
            var patience = new SwingPatience();
            int swing = 0, begun = 20, longest = 0;
            for (int ms = 0; swing < own.Length && ms < 2000; ms += 10)
            {
                int last = System.Array.FindLastIndex(own, at => at + 20 <= ms);
                if (last >= 0) told.Hear(Name(last + 1), last % 2 == 0 ? Left : Right, ms);
                if (ms < begun + 50) continue;
                bool knows = told.Of(Name(swing + 1), ms, out var way);
                if (knows) patience.Told();
                else if (patience.Waits(ms / 1000f, false)) continue;
                T.Check(knows && way.x == (swing % 2 == 0 ? Left : Right).x, $"swing {swing + 1} struck at {ms} ms the way its player saw");
                longest = System.Math.Max(longest, ms - begun);
                begun = System.Math.Max(ms, begun + 100);
                patience.Begins();
                swing++;
            }
            T.Check(swing == own.Length, "all of them struck");
            T.Check(longest <= 200, $"none was held for long: {longest} ms");
        }

        // The player let go, or the word was lost: one swing waits its time, the next ones do not, until one is named again.
        [Test]
        private static void ASwingThatNobodyNamesWaitsOnlyOnce()
        {
            var patience = new SwingPatience();
            T.Check(patience.Waits(5f, false) && patience.Waits(5f + SwingPatience.WaitSec - 0.01f, false), "it waits");
            T.Check(!patience.Waits(5f + SwingPatience.WaitSec, false), "but not for ever");
            patience.Begins();
            T.Check(!patience.Waits(5.4f, false), "the next one does not wait");
            patience.Told();
            patience.Begins();
            T.Check(patience.Waits(5.6f, false), "after one that was named they wait again");
        }

        // O278: the player lets go while his game stands still for 0.4 s. After 0.2 s the copy struck, and then swing after swing without waiting, until the release came.
        [Test]
        private static void ASwingWaitsAsLongAsItsPlayerIsSilent()
        {
            var patience = new SwingPatience();
            for (float now = 5f; now < 5.4f; now += 0.02f) T.Check(patience.Waits(now, true), $"nothing is heard, {now - 5f:F2} s");
            T.Check(patience.Waits(5.41f, false) && patience.Waits(5.5f, false), "the news can come without the word: it waits on as any other");
            T.Check(!patience.Waits(5.7f, false), "but not for ever");
            patience.Begins();
            T.Check(!patience.Waits(5.8f, false) && patience.Waits(5.85f, true), "after one in vain only silence is waited for");
            patience.Told();
            patience.Begins();
            T.Check(patience.Waits(10f, true) && patience.Waits(10f + SwingPatience.SilentSec - 0.01f, true), "until the player is given up");
            T.Check(!patience.Waits(10.3f + SwingPatience.SilentSec, true), "then it goes on");
        }

        // playthrough-fire 2026-12-29_21-30-33, 209.4 s: two swings on the player's screen, whose frames took up to 0.15 s, and three on the others. The third was due 0.3 s before the button went up.
        [Test]
        private static void ASwingWaitsLongerWhileThePlayersScreenIsInTheOneBefore()
        {
            var told = new ToldSwings();
            ulong second = SwingCount.NameOf(500, 7, 2), third = SwingCount.NameOf(500, 7, 3);
            told.Hear(second, Left, 0);
            var patience = new SwingPatience();
            for (int ms = 200; ms <= 500; ms += 10) T.Check(patience.Waits(ms / 1000f, false, told.IsNewest(second)), $"it does not strike {ms - 200} ms after it was due");
            T.Check(!patience.Waits(0.21f + SwingPatience.BehindSec, false, true), "but it does not stand there for ever");

            patience = new SwingPatience();
            T.Check(patience.Waits(0.2f, false, true), "it waits");
            told.Hear(third, Left, 450);
            T.Check(!patience.Waits(0.45f, false, told.IsNewest(second)), "a word that names another one: no longer than before");
        }
    }
}
