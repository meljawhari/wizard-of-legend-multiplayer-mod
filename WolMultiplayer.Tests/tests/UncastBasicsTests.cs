// Network/UncastBasics.cs: basic casts that the host's wizard never began (LEFTPOINTS).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class UncastBasicsTests
    {
        private static void Begin(UncastBasics who, int casts)
        {
            for (int i = 0; i < casts; i++) who.Begins();
        }

        [Test]
        private static void OneThatTheHostNeverBeganIsFoundOnce()
        {
            var host = new UncastBasics();
            var own = new UncastBasics();
            Begin(host, 3);
            Begin(own, 3);
            T.Equal(0, own.Blow(host.Begun, 100, 99), "the first blow only sets the difference");
            Begin(host, 2);
            Begin(own, 3);
            T.Equal(1, own.Blow(host.Begun, 200, 198), "one too many (1244.4 s)");
            T.Equal(0, own.Blow(host.Begun, 200, 199), "the next blow of the row: told already");
            // From here on the player's screen counts one more for good.
            Begin(host, 1);
            Begin(own, 1);
            T.Equal(0, own.Blow(host.Begun, 300, 299), "a cast that both had, although its number is another one");
        }

        [Test]
        private static void InDoubtNothingGoes()
        {
            foreach (var (what, more, beganAt, met, lost, expected) in new[]
            {
                ("on its way", 1, 206, 200, false, 1), ("the host had met that input long ago: it began it, and a cast before is missing", 1, 190, 200, false, 0),
                ("after a fall or on another floor", 1, 206, 200, true, 0), ("the host began one more", -1, 206, 200, false, 0), ("the count is lost", 9, 206, 200, false, 0),
                ("the inputs went round", 1, 3, 65533, false, 1),
            })
            {
                var host = new UncastBasics();
                var own = new UncastBasics();
                own.Blow(host.Begun, 0, 0);
                Begin(host, 250); // the count goes round
                Begin(own, 250 + more);
                if (lost) own.Lose();
                T.Equal(expected, own.Blow(host.Begun, (ushort)beganAt, (ushort)met), what);
            }
        }
    }
}
