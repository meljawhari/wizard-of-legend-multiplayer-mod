// Network/LashBook.cs
using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LashBookTests
    {
        private static CastId Cast(ushort press) => new CastId { Skill = 2, Press = press, Number = 1 };
        private static LashBook<string> Begun()
        {
            var book = new LashBook<string>();
            book.Of(Cast(7));
            return book;
        }

        private static readonly Func<string, bool> Copy = _ => true, Own = _ => false;
        private static readonly string[] Both = { "first", "second" };

        private static void Same(string expected, IEnumerable<string> got, string what) => T.Equal(expected, string.Join(" ", got), what);
        private static void Same(string expected, IEnumerable<int> got, string what) => T.Equal(expected, string.Join(" ", got), what);

        // soak-versus-4p 2026-12-30_15-26-47, 928.1 s
        [Test]
        private static void OneThatTheHostsMetAfterItsFirstLashGetsTheOtherTwo()
        {
            foreach (var who in new[] { Copy, Own })
            {
                var book = Begun();
                book.Hear("first", 0);
                book.Hear("second", 1);
                Same("first", book.Lash(Both, who), "the first lash");
                Same("", book.Missing("second"), "it is not late for him");
                Same("first second", book.Lash(Both, who), "the second");
                Same("first second", book.Lash(Both, who), "the third");
            }
        }

        // A whip that never was on the host lashed twice here; the next cast has its name (RefusedCounts).
        [Test]
        private static void ACastUnderTheNameOfOneThatNeverWasBeginsWithItsFirstLash()
        {
            var book = Begun();
            book.Lash(Both, Own);
            book.Lash(Both, Own);
            book.Hear("second", 1);
            book.NamedAgain(Cast(8));
            T.Equal(2, book.Made, "another name: nothing changes");
            book.NamedAgain(Cast(7));
            T.Equal(0, book.Made, "none is made yet");
            Same("", book.Missing("second"), "nothing to make up for");
            Same("first", book.Lash(Both, Own), "the first lash, and the host's word still counts");
            Same("second first", book.Lash(Both, Own), "the second: whom the host named comes first");
        }

        [Test]
        private static void AFriendsCopyWaitsForTheWord()
        {
            var book = Begun();
            book.Hear("first", 0);
            Same("first", book.Lash(Both, Copy), "nobody has named the second one yet");
            book.Hear("second", 0);
            T.Equal(1, book.Before("second", 0), "his dice come after those of the first");
            Same("0", book.Missing("second"), "he has that lash as the word comes");
            Same("", book.Missing("second"), "once");
            Same("first second", book.Lash(Both, Copy), "from then on with the first");
        }

        [Test]
        private static void OneThatNobodyNamesIsLashedByTheOwnWhipOnly()
        {
            Same("", Begun().Lash(Both, Copy), "a friend's copy");
            Same("first second", Begun().Lash(Both, Own), "the own");
            Same("second", Begun().Lash(Both, whom => whom == "first"), "a thing of which the host never says anything");
        }

        [Test]
        private static void TheyAreLashedInTheHostsOrder()
        {
            var book = Begun();
            book.Hear("second", 0);
            book.Hear("first", 0);
            Same("second first", book.Lash(Both, Copy), "each takes the next dice");
        }

        [Test]
        private static void OneThatTheWhipNeverMetHereIsNotLashedBeforeItDoes()
        {
            var book = Begun();
            book.Hear("second", 0);
            Same("", book.Lash(new[] { "first" }, Copy), "only the first is met here, and not named");
            Same("0", book.Missing("second"), "then he is, by the word");
        }

        [Test]
        private static void EachCastBeginsAnew()
        {
            var book = Begun();
            book.Hear("first", 2);
            book.Lash(Both, Own);
            book.Of(Cast(7));
            T.Equal(1, book.Made, "the same cast");
            book.Of(Cast(8));
            T.Equal(0, book.Made, "the next one");
            Same("first second", book.Lash(Both, Own), "what was said of the last one is over");
        }

        [Test]
        private static void TheWordSaysHowManyThereHadBeen()
        {
            var word = new TargetCaught { Caster = 1, By = Catcher.ShockWhip, Target = 2, Cast = Cast(7), Lashes = 2 };
            T.Equal(word, TargetCaughtWire.Read(TargetCaughtWire.Write(word)), "over the wire");
            int plain = TargetCaughtWire.Write(new TargetCaught { Caster = 1, By = Catcher.FlameWolf, Target = 2, Cast = Cast(7) }).Length;
            T.Equal(plain + 1, TargetCaughtWire.Write(word).Length, "one byte, and only of a whip");
        }
    }
}
