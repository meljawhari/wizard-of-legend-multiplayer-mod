using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ShownOnceTests
    {
        [Test]
        private static void TheHostsWordShowsOnlyWhatIsNotSeenYet()
        {
            var shown = new ShownOnce(4);
            T.Check(shown.Told(1, 0f), "never seen here: a friend's copy swallowed the press");
            T.Check(!shown.Told(1, 0.1f), "the same word twice");
            T.Check(shown.Told(2, 0.1f), "another wizard");
            shown.Here(3, 10f);
            T.Check(!shown.Told(3, 10.4f), "its player's own screen had shown it, 0.4 s before the word");
            T.Check(shown.Told(3, 10f + ShownOnce.SameSec + 0.1f), "the next one");
            shown.Forget();
            T.Check(shown.Told(3, 12f), "another session");
            T.Check(!shown.Told(4, 12f) && !shown.Told(-1, 12f), "no such wizard");
        }
    }
}
