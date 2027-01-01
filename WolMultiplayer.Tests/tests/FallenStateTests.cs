// FallenState (h->c): ghosts, souls and the end of the run.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class FallenStateTests
    {
        private static FallenState Full()
        {
            var s = new FallenState { Number = 65000, RunOver = true, RunTime = 65.72f, Taken = 513 };
            for (int i = 0; i < FallenState.MaxWizards; i++)
                s.Wizards.Add(new FallenWizard
                {
                    Slot = (byte)i, How = (Fallen)i, X = i + 0.5f, Y = -i, Souls = (ushort)(300 * i),
                    Watched = i == 0 ? FallenState.Nobody : (byte)(i - 1),
                });
            for (int i = 0; i < FallenState.MaxSouls; i++)
                s.Souls.Add(new SoulSpot { Number = (byte)(i * 3), X = i, Y = -i });
            return s;
        }

        // playthrough-earth 2026-12-30_14-49-56, 125.5 s: the ghosts of two wizards took one soul in the same frame.
        [Test]
        private static void TwoGhostsAtOneSoulDoNotMakeAnother()
        {
            T.Equal(0, FallenState.NeverLay(7, 8, 2, 1), "one soul, two ghosts");
            T.Equal(0, FallenState.NeverLay(7, 9, 2, 2), "two souls, two ghosts");
            T.Equal(1, FallenState.NeverLay(7, 9, 2, 1), "one of them never lay here");
            T.Equal(1, FallenState.NeverLay(7, 8, 2, 0), "one that never lay here, two ghosts");
            T.Equal(1, FallenState.NeverLay(65535, 0, 1, 0), "over the end of the counter");
            T.Equal(0, FallenState.NeverLay(7, 8, 0, 1), "nobody took it: its time was over");
            T.Equal(0, FallenState.NeverLay(0, 300, 0, 0), "a guest that has just come");
        }

        // moments-random 2026-12-29_14-07-22, 62 s: the ghosts on the guests flew three units behind.
        [Test]
        private static void AGhostIsToldOfAtOnce()
        {
            var beat = new FallenBeat();
            int lies = FallenBeat.Of(2, Fallen.Lying), ghost = FallenBeat.Of(2, Fallen.Ghost);
            T.Check(beat.IsDue(1f, 0), "the first");
            T.Check(!beat.IsDue(1.01f, 0), "nobody has fallen, and the last was just now");
            T.Check(beat.IsDue(1.02f, lies), "one falls");
            T.Check(!beat.IsDue(1.03f, lies), "it lies there");
            T.Check(beat.IsDue(1.04f, ghost), "it is a ghost");
            T.Check(beat.IsDue(1.05f, ghost | FallenBeat.Of(3, Fallen.Ghost)), "and another one");
            T.Check(!beat.IsDue(1.06f, ghost | FallenBeat.Of(3, Fallen.Ghost)), "both fly");
            T.Check(beat.IsDue(1.11f, ghost | FallenBeat.Of(3, Fallen.Ghost)), "20 times a second");
            T.Check(beat.IsDue(1.12f, FallenBeat.Of(3, Fallen.Ghost)), "one is up again");
        }

        // spectate-3p 2026-12-29_15-26-37: the first message about a ghost named nobody, for the game chooses a frame later.
        [Test]
        private static void TheFirstMessageAboutAGhostNamesWhomItFollows()
        {
            byte Follows(int slot, int[] living, params int[] away) =>
                FallenState.WillFollow(slot, s => System.Array.IndexOf(living, s) >= 0, s => System.Array.IndexOf(away, s) >= 0);
            T.Equal((byte)1, Follows(2, new[] { 0, 1 }), "the last living one, as Ghost.Start chooses");
            T.Equal((byte)0, Follows(1, new[] { 0 }), "the only one");
            T.Equal((byte)3, Follows(0, new[] { 1, 2, 3 }), "the host's own ghost");
            T.Equal((byte)0, Follows(2, new[] { 0, 1, 3 }, 3), "the last one's player is away: the next one");
            T.Equal((byte)3, Follows(0, new[] { 1, 3 }, 1, 3), "all are away: still one of them");
            T.Equal((byte)2, Follows(2, new int[0]), "nobody lives: it stays where it is, as WatchedDeadPrefix has it");
            string source = System.IO.File.ReadAllText(System.IO.Path.Combine(SuiteTests.Root()!, "WolMultiplayer/SpectatePatch.cs"));
            T.Check(source.Contains(": FallenState.WillFollow(slot, Lives, Departures.IsAway)"), "the message goes by it while the ghost has not chosen");
        }

        [Test]
        private static void AGhostWithEnoughSoulsLeavesThemToAnother()
        {
            T.Check(FallenState.LeavesSouls(5, 5, new[] { 1 }), "as in spectate-3p 2026-12-29_18-23-33");
            T.Check(FallenState.LeavesSouls(7, 5, new[] { 0, 3 }), "one of two others needs some");
            T.Check(!FallenState.LeavesSouls(4, 5, new[] { 5 }), "it needs one itself");
            T.Check(!FallenState.LeavesSouls(5, 5, new int[0]), "the only ghost takes every soul, as in the original");
            T.Check(!FallenState.LeavesSouls(5, 5, new[] { 0, -2 }), "nobody needs any");
            string source = System.IO.File.ReadAllText(System.IO.Path.Combine(SuiteTests.Root()!, "WolMultiplayer/SpectatePatch.cs"));
            T.Check(source.Contains("return !FallenState.LeavesSouls("), "the touch of a soul goes by it");
        }

        [Test]
        private static void SurvivesARoundTrip()
        {
            var a = Full();
            var b = FallenState.Deserialize(a.Serialize());
            T.Check(b.RunOver, "run over");
            T.Equal(a.Number, b.Number, "number");
            T.Check(b.RunTime == a.RunTime, "run time");
            T.Check(a.Wizards.SequenceEqual(b.Wizards), "wizards");
            T.Check(a.Souls.SequenceEqual(b.Souls), "souls");
            T.Check(FallenState.Deserialize(new FallenState().Serialize()).IsEmpty, "empty state");
            T.Check(!b.IsEmpty, "full state");
        }

        [Test]
        private static void FitsOneDatagram() => T.Check(Full().Serialize().Length <= 1000, "size of the largest state");

        private static void Refused(FallenState s, string what) =>
            T.Throws<InvalidDataException>(() => FallenState.Deserialize(s.Serialize()), what);

        private static FallenState With(FallenWizard f)
        {
            var s = new FallenState();
            s.Wizards.Add(f);
            return s;
        }

        [Test]
        private static void RefusesWhatTheHostWouldNotSend()
        {
            Refused(With(new FallenWizard { Slot = 4 }), "slot 4");
            Refused(With(new FallenWizard { How = (Fallen)4 }), "unknown state");
            Refused(With(new FallenWizard { Watched = 4 }), "watched slot 4");
            Refused(With(new FallenWizard { X = float.NaN }), "NaN");
            Refused(new FallenState { RunTime = float.NaN }, "run time NaN");
            Refused(With(new FallenWizard { Y = float.PositiveInfinity }), "infinity");
            var many = Full();
            many.Wizards.Add(new FallenWizard());
            Refused(many, "five wizards");
            var souls = Full();
            souls.Souls.Add(new SoulSpot());
            Refused(souls, "too many souls");
            var bytes = Full().Serialize();
            T.Throws<InvalidDataException>(() => FallenState.Deserialize(bytes.Concat(new byte[1]).ToArray()), "one byte more");
            for (int length = 0; length < bytes.Length; length++)
            {
                int cut = length;
                T.Throws<EndOfStreamException>(() => FallenState.Deserialize(bytes.Take(cut).ToArray()), $"cut to {cut}");
            }
        }

        // A message that gets through must still only name wizards and places that exist.
        [Test]
        private static void HostileInput()
        {
            var hostile = new Hostile();
            foreach (var (data, what) in Hostile.Random(701, 5000, 100).Concat(Hostile.Mutated(702, 20000, Full().Serialize())))
                hostile.Run(() =>
                {
                    var s = FallenState.Deserialize(data);
                    bool sane = s.Wizards.Count <= FallenState.MaxWizards && s.Souls.Count <= FallenState.MaxSouls
                        && s.Wizards.All(f => f.Slot < FallenState.MaxWizards && !float.IsNaN(f.X + f.Y)
                                              && (f.Watched < FallenState.MaxWizards || f.Watched == FallenState.Nobody));
                    if (!sane) T.Check(false, what + ": accepted nonsense");
                }, what);
            T.Check(!hostile.Any, hostile.ToString());
        }

        [Test]
        private static void ThatNobodyLiesIsSaidForLongerThanTheLineCanBreak() =>
            T.Check(FallenBeat.EmptySec * 1000f > NetManager.LivenessTimeoutMs, "a guest that hears nothing for longer is thrown out, and is told all when it is back");
    }
}
