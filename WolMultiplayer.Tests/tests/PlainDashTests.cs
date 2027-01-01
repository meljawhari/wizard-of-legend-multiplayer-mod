// A dash during its cooldown is a plain one, and is so on every screen.
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PlainDashTests
    {
        private static InputStreams.Edge Dash(byte casts, ushort seq = 10) => new InputStreams.Edge { Seq = seq, Pressed = 1 << 1, Casts = casts };

        [Test]
        private static void ThePressSaysSo()
        {
            for (int casts = 1; casts <= 16; casts++)
            {
                byte word = InputState.Plain(0, (byte)casts);
                T.Check(InputState.IsPlain(0, word) && word != InputState.ByFallen, "a plain dash");
                T.Equal((byte)System.Math.Min(casts, 15), InputState.Unsigned(0, word, out int signs), "still a cast, with the shots that it cut");
                T.Equal(-1, signs, "no signature");
                T.Equal(word, InputState.WithoutSignature(0, word), "the host passes it on");
                T.Check(!InputState.IsPlain(1 << 1, word) && !InputState.IsPlain(0, (byte)casts), "a release counts casts, and a full dash is none");
            }
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                byte signature = InputState.Signed(0, 15, skill);
                T.Check(!InputState.IsPlain(0, signature) && InputState.Plain(0, signature) == signature, "a signature");
                T.Equal((byte)15, InputState.WithoutSignature(0, signature), "that word goes");
            }
            T.Check(!InputState.IsPlain(0, InputState.ByFallen) && InputState.Plain(0, InputState.ByFallen) == InputState.ByFallen && InputState.Plain(0, 0) == 0, "a ghost's, and no cast");
        }

        private sealed class Cold : IPressTaker
        {
            public StunnedInput.Fate FateOf(ushort seq, ushort blow, int signature) => StunnedInput.Fate.Works;
            public bool IsFallen => false;
            public byte Loadout => 0;
            public bool FliesBack => false;
            public bool IsStunned => false;
            public bool EndsItsStun(int signature) => false;
            public ushort LastBlow => 0;
            public ushort RecentBlow => 0;
            public void Casts(int skill) { }
            public int ColdRestMs(int skill) => 60;
            public bool OwesShots(int shots) => false;
            public bool FireNow() => false;
            public bool IsStillToCast(int skill, int casts) => false;
            public bool HeldIsToCome(int but, bool inTheAir) => false;
            public bool DoesNothing(int idle, ushort seq) => false;
        }

        // The player dashed 60 ms before the end of the cooldown and saw a plain dash. The host's wizard waited and then did the one with everything.
        [Test]
        private static void APlainDashWaitsForNoCooldown()
        {
            foreach (bool host in new[] { true, false })
                foreach (bool plain in new[] { true, false })
                {
                    var queue = new PressQueue();
                    var wizard = new InputState();
                    queue.Add(new List<InputStreams.Edge> { Dash(plain ? InputState.Plain(0, 1) : (byte)1) }, 0);
                    T.Equal(plain, PressTurn.Comes(queue, new Cold(), wizard, host, 0, 0, out _), "its turn at once");
                    queue.Next(wizard, false);
                    T.Check(queue.WasCastThere(1) && queue.WasPlainThere(1) == plain && queue.WasFullThere(1) == !plain, "known as it dashes");
                    queue.Add(new List<InputStreams.Edge> { Dash(1, 12) }, 0);
                    queue.Next(wizard, false);
                    T.Check(!queue.WasPlainThere(1), "of the last press only");
                    queue.Add(new List<InputStreams.Edge> { Dash(0, 14) }, 0);
                    queue.Next(wizard, false);
                    queue.Add(new List<InputStreams.Edge> { new InputStreams.Edge { Seq = 20, Released = 1 << 1, Casts = 1 } }, 0);
                    queue.Next(wizard, false);
                    T.Check(queue.WasCastThere(1) && !queue.WasPlainThere(1) && !queue.WasFullThere(1), "it dashed later, from the held button: nobody has said which");
                }
        }

        [Test]
        private static void WhoseClockADashGoesBy()
        {
            var dash = new PlainDash();
            T.Equal(PlainDash.Goes.Plain, dash.Of(5, 1, false, true, true, 0f), "plain at home: on the host too");
            T.Equal(PlainDash.Goes.ByClock, dash.Of(5, 1, true, false, true, 0f), "no guest shortens the host's cooldown");
            T.Equal(PlainDash.Goes.Plain, dash.Of(5, 1, false, true, false, 0f), "a copy");
            T.Equal(PlainDash.Goes.Full, dash.Of(5, 1, true, false, false, 0f), "a copy whose clock is behind");
            T.Equal(PlainDash.Goes.ByClock, dash.Of(5, 1, false, false, false, 0f), "nobody has said what it was");
            T.Equal(PlainDash.Goes.Plain, dash.Of(5, 2, false, true, false, 0f), "the button stays down: the next dash, of which the word itself speaks");
            T.Equal(PlainDash.Goes.Full, dash.Of(5, 2, true, false, false, 0f), "one with everything: the host's word can take that back too, it names the dash");
            T.Equal(PlainDash.Goes.ByClock, dash.Of(0, 1, false, true, false, 0f), "no press");
        }

        // A dash that begins 0.3 s after its press, or whose press went with that of the plain arcana: the press has said nothing, the word about the cast does.
        [Test]
        private static void TheWordAboutTheCastSaysSoToo()
        {
            foreach (bool hand in new[] { true, false })
                foreach (bool plain in new[] { true, false })
                {
                    var told = new ToldHands();
                    ulong name = HandWord.NameOf(1, 500, 7, 1);
                    T.Check(!told.Of(name, 500, 0, out _, out _), "no word yet");
                    told.Hear(HandWord.OfDash(name, hand, plain), 0, 500);
                    T.Check(told.Of(name, 500, 20, out bool before, out bool after) && before == hand, "the hand stays known");
                    T.Equal(plain, HandWord.IsPlainDash(before, after), "and whether it was a plain one");
                    T.Check(!told.Of(HandWord.NameOf(1, 500, 7, 2), 500, 20, out _, out _), "of this dash only");
                }
        }

        [Test]
        private static void TheHostsWordMakesItPlain()
        {
            var dash = new PlainDash();
            dash.Begun(5, 1, false);
            T.Check(!dash.WasPlain(5) && !dash.HostWasPlain(4, 1, 0f), "another press");
            T.Check(dash.HostWasPlain(5, 1, 0f), "what it has beyond a plain one goes");
            T.Check(dash.WasPlain(5) && !dash.HostWasPlain(5, 1, 0f), "once");
            dash.Begun(6, 1, true);
            T.Check(!dash.HostWasPlain(6, 1, 0f), "it was one here as well");
            T.Check(!dash.HostWasPlain(7, 1, 10f), "the word is here before the copy dashes");
            T.Equal(PlainDash.Goes.Plain, dash.Of(7, 1, true, false, false, 11f), "then the copy does a plain one");
            T.Equal(PlainDash.Goes.Full, dash.Of(7, 1, true, false, false, 11f + PlainDash.WordSec), "the same number once more, 18 minutes later");
        }

        // Dash, fireball, dash, and the button stays down. The word named the press alone, so nobody was told of the second dash.
        [Test]
        private static void TheWordNamesTheDash()
        {
            var dash = new PlainDash();
            dash.Begun(5, 1, false);
            dash.Begun(5, 2, false);
            T.Check(dash.HostWasPlain(5, 2, 0f) && !dash.WasPlain(5), "the second, and the first keeps what it had");
            T.Check(dash.HostWasPlain(5, 1, 0f) && dash.WasPlain(5), "the word about the first comes while the second runs");
            T.Check(!dash.HostWasPlain(5, 1, 0f) && !dash.HostWasPlain(5, 2, 0f), "each once");
            T.Check(!dash.HostWasPlain(5, 3, 0f), "not begun here yet");
            T.Equal(PlainDash.Goes.Plain, dash.Of(5, 3, true, false, false, 1f), "it begins as a plain one");
            T.Equal(PlainDash.Goes.Full, dash.Of(5, 4, true, false, false, 1f), "the one after it does not");
        }

        // What a dash had beyond a plain one goes by its number too, and what the other dash with the press made stays.
        [Test]
        private static void OnlyThatDashIsTakenBack()
        {
            var ledger = new CastLedger<string>(_ => false, _ => true, _ => false);
            ledger.Note("first wall", 1, "1/a", 50, 1, 10f, true);
            ledger.Note("second wall", 1, "1/a", 50, 2, 11f, true);
            ledger.Note("third wall", 1, "1/a", 50, 3, 12f, true);
            T.Equal("second wall", string.Join(",", ledger.Refuse(1, "1/a", 50, 12f, false, 2).ToArray()), "that one");
            T.Check(ledger.Note("its flame", 1, "1/a", 50, 2, 12.1f, true) && !ledger.Note("flame", 1, "1/a", 50, 3, 12.1f, true), "also what it makes later");
        }
    }
}
