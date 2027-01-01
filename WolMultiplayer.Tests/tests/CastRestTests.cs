// Network/CastRest.cs: the host says of each cast whether the relic went off with it.
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CastRestTests
    {
        private static CastId Of(ushort press, byte number = 1) => new CastId { Skill = 2, Press = press, Number = number };

        [Test]
        private static void ACastThatNeverCameHereSpendsIt()
        {
            var book = new RestBook();
            T.Equal(RestBook.Put.Missed, book.Hear(Of(10), true), "frozen as it began: no copy cast it");
            T.Check(!book.Begins(Of(11), false, out bool told) && !told, "the next one finds it resting");
            T.Equal(RestBook.Put.Nothing, book.Hear(Of(11), false), "as on the host");
        }

        [Test]
        private static void TheWordCountsWhicheverComesFirst()
        {
            var book = new RestBook();
            book.Hear(Of(10), true);
            T.Check(book.Begins(Of(10), false, out bool told) && told, "the word came first: this is the cast that it goes off with");
            T.Check(book.Begins(Of(11), true, out told) && !told, "it was ready here");
            T.Equal(RestBook.Put.Off, book.Hear(Of(11), false), "and rested on the host");
            T.Equal(RestBook.Put.Nothing, book.Hear(Of(11), false), "said again");
            T.Check(!book.Begins(Of(12), false, out _), "it rested here");
            T.Equal(RestBook.Put.On, book.Hear(Of(12), true), "and was ready on the host");
        }

        [Test]
        private static void ACastThatNeverWas()
        {
            var book = new RestBook();
            book.Begins(Of(10), true, out _);
            book.Begins(Of(10, 2), false, out _);
            T.Check(!book.NeverWas(cast => cast.Press == 10 && cast.Number == 2), "only the second, which it rested in");
            T.Check(book.NeverWas(cast => cast.Press == 10) && !book.NeverWas(cast => cast.Press == 10), "the first, once");
        }

        [Test]
        private static void WhatIsNoCastIsRefused()
        {
            byte[] good = new CastRest { Slot = 3, Cast = Of(65535, 255), WentOff = true }.Write();
            T.Check(CastRest.Read(good).WentOff && CastRest.Read(good).Cast.Equals(Of(65535, 255)), "as it was said");
            byte[] With(int at, byte value) { var bad = good.ToArray(); bad[at] = value; return bad; }
            T.Throws<InvalidDataException>(() => CastRest.Read(With(0, 4)), "slot 4");
            T.Throws<InvalidDataException>(() => CastRest.Read(With(1, (byte)InputState.Skills)), "one button too many");
            T.Throws<InvalidDataException>(() => CastRest.Read(With(4, 0)), "a cast without its number");
            T.Throws<InvalidDataException>(() => CastRest.Read(With(5, 2)), "neither yes nor no");
            T.Throws<InvalidDataException>(() => CastRest.Read(good.Concat(new byte[1]).ToArray()), "a byte more");
        }
    }
}
