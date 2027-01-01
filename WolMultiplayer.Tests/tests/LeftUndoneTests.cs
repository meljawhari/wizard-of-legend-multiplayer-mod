// AutoTest/LeftUndone.cs
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class LeftUndoneTests
    {
        [Test]
        private static void EachIsCountedByItself()
        {
            var undone = new LeftUndone();
            T.Check(!undone.Any && undone.All() == "", "nothing was left undone: no note");
            T.Check(undone.Add("fight", "no enemy") == "fight: no enemy, time 1", "the first time");
            undone.Add("buy", "nobody lives");
            T.Check(undone.Add("fight", "no enemy") == "fight: no enemy, time 2", "the second time, whatever came in between");
            undone.Add("fight", "it died");
            T.Check(undone.Any && undone.All() == "buy: nobody lives, 1 times; fight: it died, 1 times; fight: no enemy, 2 times", "all of them at the end: " + undone.All());
        }
    }
}
