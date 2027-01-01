// Network/ReachBook.cs: the host's word of how far a way to a wall reached finds its question, whichever of the two comes first.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ReachBookTests
    {
        private sealed class Question { }

        [Test]
        private static void TheWordBeforeTheQuestionWaitsForIt()
        {
            var book = new ReachBook<Question>();
            T.Check(book.Hear(5, 0, 1.5f, 10f) == null, "nothing asked yet");
            byte nth = book.Next(5, 10.1f);
            T.Check(book.TryTold(5, nth, 10.1f, out float length) && length == 1.5f, "told " + length);
            T.Check(!book.TryTold(5, nth, 10.1f, out _), "told twice");
        }

        [Test]
        private static void TheWordAfterTheQuestionFindsIt()
        {
            var book = new ReachBook<Question>();
            var first = new Question();
            var second = new Question();
            byte a = book.Next(5, 10f), b = book.Next(5, 10f);
            T.Check(a == 0 && b == 1, "counted " + a + ", " + b);
            book.Keep(5, a, first, 10f);
            book.Keep(5, b, second, 10f);
            T.Check(ReferenceEquals(book.Hear(5, b, 2f, 10.1f), second), "the second");
            T.Check(ReferenceEquals(book.Hear(5, a, 2f, 10.1f), first), "the first");
        }

        [Test]
        private static void AnotherCastHasItsOwnCount()
        {
            var book = new ReachBook<Question>();
            book.Next(5, 10f);
            T.Equal(0, book.Next(6, 10f), "another seed");
            T.Equal(0, book.Next(-5, 10f), "a negative seed");
        }

        [Test]
        private static void WhatIsOldIsNotTaken()
        {
            var book = new ReachBook<Question>();
            book.Keep(5, book.Next(5, 10f), new Question(), 10f);
            book.Hear(7, 0, 1f, 10f);
            float later = 11f + ReachBook<Question>.RemembersSec;
            T.Check(book.Hear(5, 0, 1f, later) == null, "an old question");
            T.Check(!book.TryTold(7, 0, later, out _), "an old word");
            T.Equal(0, book.Next(5, later), "the count begins anew");
            book.Prune(later + later);
            T.Equal(0, book.Count, "nothing is left");
        }
    }
}
