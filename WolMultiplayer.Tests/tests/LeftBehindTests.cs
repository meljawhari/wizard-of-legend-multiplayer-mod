// Guest: an enemy that the host does not have any more (EnemyStateSync.TakeAwayLeftBehind).
using System.Collections.Generic;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LeftBehindTests
    {
        [Test]
        private static void OneThatTheHostNoLongerTellsOfIsGone()
        {
            var watch = new LeftBehind();
            ushort tick = 65500; // the number starts over on the way
            bool looked = false;
            watch.Message(tick);
            watch.Heard(1);
            T.Check(!watch.IsGone(2), "one that was never told of has its time too");
            for (int i = 0; i < LeftBehind.Ticks - 1; i++)
            {
                looked |= watch.Message(++tick);
                if (i % EnemyStream.RestTicks == 0) watch.Heard(3);
            }
            T.Check(looked && !watch.IsGone(1) && !watch.IsGone(2), "not yet");
            watch.Message(++tick);
            T.Check(watch.IsGone(1) && watch.IsGone(2) && !watch.IsGone(3), "now, and not the one that rests");
            watch.Forget(1);
            T.Check(!watch.IsGone(1), "its number is used again");
        }

        [Test]
        private static void APauseOfTheNetworkTakesNobodyAway()
        {
            var watch = new LeftBehind();
            watch.Message(1);
            watch.Heard(1);
            watch.Message(5000);
            T.Check(!watch.IsGone(1), "one message after a long silence");
            for (int i = 0; i < 2 * LeftBehind.Ticks; i++) watch.Message(5000);
            for (int i = 0; i < LeftBehind.Ticks; i++) watch.Message((ushort)(4000 + i));
            T.Check(!watch.IsGone(1), "parts of one tick, and late ones, are no more ticks");
        }

        // With the host's real stream: every enemy at rest is told of in time.
        [Test]
        private static void TheStreamTellsOfEveryEnemyInTime()
        {
            var stream = new EnemyStream();
            var watch = new LeftBehind();
            for (ushort tick = 1; tick < 1000; tick++)
            {
                var entries = new List<EnemyStateEntry>();
                for (ushort id = 0; id < 60; id++) entries.Add(new EnemyStateEntry { Id = id, State = "Idle" });
                stream.KeepDue(tick, entries);
                if (tick % 3 == 0) continue; // lost
                watch.Message(tick);
                foreach (var entry in entries) watch.Heard(entry.Id);
                for (int id = 0; id < 60; id++) if (watch.IsGone(id)) T.Check(false, $"enemy {id} at tick {tick}");
            }
        }

        // The host's stream as HostTick sends it: with none left, or one at rest, most ticks had no message that could be counted.
        [Test]
        private static void TheLastEnemyIsMissedToo()
        {
            foreach (int stay in new[] { 0, 1 })
                foreach (int lostOfThree in new[] { 0, 1 })
                {
                    var stream = new EnemyStream();
                    var roll = new RollCall();
                    var watch = new LeftBehind();
                    const int LostAt = 1000;
                    int noticed = -1;
                    for (int tick = 1; tick < LostAt + RollCall.Ticks && noticed < 0; tick++)
                    {
                        var entries = new List<EnemyStateEntry>();
                        for (ushort id = 0; id < stay + (tick < LostAt ? 1 : 0); id++) entries.Add(new EnemyStateEntry { Id = id, State = "Idle" });
                        int all = entries.Count;
                        stream.KeepDue((ushort)tick, entries);
                        byte[]? message = entries.Count > 0 ? EnemyWire.WriteState((ushort)tick, entries)[0] : null;
                        if (roll.Speaks(all) && message == null) message = EnemyWire.WriteNobody((ushort)tick);
                        if (message == null || tick % 3 < lostOfThree) continue;
                        var heard = new List<EnemyStateEntry>();
                        bool look = watch.Message(EnemyWire.ReadState(message, heard));
                        foreach (var entry in heard) watch.Heard(entry.Id);
                        if (!look) continue;
                        if (watch.IsGone(stay)) noticed = tick;
                        for (int id = 0; id < stay; id++) T.Check(!watch.IsGone(id), "the one that stays");
                    }
                    int most = (LeftBehind.Ticks + LeftBehind.LookEvery) * 3 / (3 - lostOfThree) + EnemyStream.RestTicks;
                    T.Check(noticed >= LostAt && noticed <= LostAt + most, $"{stay} stay, {lostOfThree} of 3 lost: noticed at {noticed}");
                }
        }

        [Test]
        private static void TheHostFallsSilentWhenNothingChanges()
        {
            var roll = new RollCall();
            T.Check(!roll.Speaks(0), "a place without enemies");
            for (int i = 0; i < RollCall.Ticks; i++) T.Check(roll.Speaks(3), "for a while after they came");
            T.Check(!roll.Speaks(3), "and then no more");
            T.Check(roll.Speaks(2), "until one goes");
        }

        // enemies-wind 2026-12-27_18-34-34: client2 heard that dove 16416 had been there one frame before it heard that it was gone.
        [Test]
        private static void TheEnemiesScenarioKnowsWhomTheHostHadLost()
        {
            var host = new HashSet<int> { 1 };
            var gone = new HashSet<int> { 2, 3 };
            T.Check(EnemyLivesRules.OnlyHere("Dove", 1, true, host, gone) == null, "the host had it too");
            T.Check(EnemyLivesRules.OnlyHere("Dove", 2, true, host, gone) == null, "for a frame, and then it went as the host said");
            T.Equal("Dove 3 is still here, gone on the host", EnemyLivesRules.OnlyHere("Dove", 3, false, host, gone), "kept");
            T.Equal("Dove 4 is only here", EnemyLivesRules.OnlyHere("Dove", 4, true, host, gone), "nobody told of that one");
        }

        // enemies-creatures-1 2026-12-27_23-18-17: the host wrote 323, poison took 5 on every screen, and client2 read the report after that.
        [Test]
        private static void TheEnemiesScenarioComparesTheLastHealthOnlyAtRest()
        {
            T.Check(EnemyLivesRules.Restless(0, 1, 1.4f, 0.5f) != null, "poison takes the next 5 in a moment, however long ago the last was");
            T.Check(EnemyLivesRules.Restless(0, 0, 0.2f, 0.5f) != null, "over, but the guests may not have its last blow yet");
            T.Check(EnemyLivesRules.Restless(0, 0, 0.5f, 0.5f) == null, "nothing takes health any more");
            // enemies-frost 2026-12-29_23-21-55: four knights and ghouls of the floor struck each wizard every 0.4 to 1.3 s, and the report was written between two blows.
            T.Check(EnemyLivesRules.Restless(4, 0, 1.3f, 0.5f) != null, "the next blow is on its way, however long ago the last was");
        }

        // enemies-super-2 2026-12-28_13-56-51: "health stays at 900 of 900", and nobody had struck it.
        [Test]
        private static void TheEnemiesScenarioDoesNotWaitForEveryHelperForAWound()
        {
            var busy = new[] { 2f, 0.1f, 0.5f };
            bool May(float its, bool kills, float waited) => EnemyLivesRules.MayStrike(its, busy, 0.3f, kills, waited, 10f);
            T.Check(May(2f, false, 0f), "a wound, while a helper has just begun something");
            T.Check(!May(0.1f, false, 60f), "it has just begun something itself");
            T.Check(!May(2f, true, 9f), "the death takes that helper along");
            T.Check(May(2f, true, 10f), "but it does not live for ever");
            T.Check(EnemyLivesRules.MayStrike(2f, new[] { 2f, 0.5f }, 0.3f, true, 0f, 10f), "all have shown what they do");
        }

        // enemies-thunder 2026-12-28_16-21-25: a rogue lay in a pit after 1 s with five of its six attacks unseen, and 2026-12-27_13-56-52 after 7 s.
        [Test]
        private static void AnEnemyThatFellShowsTheRestInItsNextLife()
        {
            bool Again(int missing = 5, bool dead = true, bool fell = false, bool byAnother = false, int lives = 1) =>
                EnemyLivesRules.ComesAgain(missing, dead, fell, byAnother, lives, 5);
            T.Check(Again(fell: true), "into a pit");
            T.Check(Again(fell: true, byAnother: true), "a blow before that did not kill it");
            T.Check(Again(), "by itself");
            T.Check(!Again(byAnother: true), "somebody killed it: the check fails and says who");
            T.Check(!Again(dead: false), "it lives and does not do it, or it vanished: the check fails");
            T.Check(!Again(missing: 0, fell: true), "all was seen");
            T.Check(!Again(fell: true, lives: 5), "not for ever: then the check fails");
        }

        // The wizards of that run stood 1 unit from the pit.
        [Test]
        private static void TheWizardsGatherFarFromPits()
        {
            // A room of 13 by 7 with a pit at its right end and a wall with a gap; '#' cannot be crossed.
            string[] map =
            {
                "......#......",
                "......#......",
                "...........##",
                "......#....##",
                "......#......",
            };
            bool Open(int x, int y) => x >= -9 && x <= 3 && y >= -2 && y <= 2 && map[y + 2][x + 9] != '#';
            float Room(int x, int y)
            {
                float least = 99f;
                for (int px = 2; px <= 3; px++)
                    for (int py = 0; py <= 1; py++) least = System.Math.Min(least, System.Math.Max(System.Math.Abs(px - x), System.Math.Abs(py - y)));
                return least;
            }
            OpenGround.Find(14, 8f, (ax, ay, bx, by) => Open(bx, by), Room, out int gx, out int gy, out float most);
            T.Check(most >= 8f && gx == -6 && Open(gx, gy), $"through the gap, no farther than needed: ({gx}, {gy}), {most}");
            OpenGround.Find(14, 50f, (ax, ay, bx, by) => Open(bx, by), Room, out gx, out _, out most);
            T.Check(gx == -9 && most == 11f, $"too small a room: its best place: {gx}, {most}");
            OpenGround.Find(14, 8f, (ax, ay, bx, by) => false, Room, out gx, out gy, out most);
            T.Check(gx == 0 && gy == 0 && most == 2f, "nowhere to go");
            OpenGround.Find(14, 8f, (ax, ay, bx, by) => Open(bx, by), (x, y) => x == -6 ? -1f : Room(x, y), out gx, out _, out most);
            T.Check(gx == -7, $"past a place that is not to be used: {gx}");
        }

        [Test]
        private static void TheEnemiesScenarioEndsAFightBetweenTwoBlows()
        {
            T.Check(EnemyLivesRules.MayEnd(false, 0.2f, false, 5f), "it does not attack");
            T.Check(!EnemyLivesRules.MayEnd(true, 1f, true, 5f), "in the middle of a blow");
            T.Check(EnemyLivesRules.MayEnd(true, 0f, true, 5f), "the next blow begins, so the last one is over");
            T.Check(!EnemyLivesRules.MayEnd(true, 0f, false, 5f), "its first blow of this kind is to be seen to the end");
            T.Check(EnemyLivesRules.MayEnd(true, 5f, false, 5f), "stuck in it");
        }
    }
}
