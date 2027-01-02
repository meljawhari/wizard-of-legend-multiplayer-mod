// Which enemies are sent and how a guest shows them (Network/EnemyStream.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EnemyStreamTests
    {
        private const float Tick = EnemyTrack.SendInterval;

        // playthrough-rush 2026-12-29_03-47-30: five dashes of 13 frames in a row. Each began a frame later than the one before.
        [Test]
        private static void AStateThatReadsNoPictureAddsNoFrame()
        {
            int Late(bool readsItsPicture)
            {
                const int HostFrames = 13;
                int began = 0;
                for (int dash = 0; dash < 5; dash++)
                {
                    int frame = began, left = HostFrames;
                    while (left > 0) if (LateAttack.MayRun(began, ++frame, readsItsPicture)) left--;
                    began = frame; // the next one is taken up in the frame in which this one is over
                }
                return began - 5 * HostFrames;
            }
            T.Equal(0, Late(false), "frames late after five dashes");
            T.Equal(5, Late(true), "one for each if it waits for its picture");
            T.Check(!LateAttack.MayRun(7, 7, false) && !LateAttack.MayRun(7, 8, true) && LateAttack.MayRun(7, 9, true), "never in the frame in which it began");
        }

        // For scenarios that act right after a message. They run before the stream in each frame.
        [Test]
        private static void TheFrameAfterAMessageIsKnownAtAnyRate()
        {
            foreach (float frame in new[] { 1f / 144f, 1f / 60f, 1f / 30f, 0.2f })
                T.Check(EnemyTrack.WasLastFrame(frame, frame) && !EnemyTrack.WasLastFrame(2f * frame, frame), frame + " s");
            foreach (float frame in new[] { 1f / 144f, 1f / 60f, 1f / 36f, 1f / 30f }) T.Check(EnemyTrack.LeavesAFrame(frame, frame), $"{frame} s: what begins now is not told of before the next frame");
            foreach (float frame in new[] { 0.057f, 0.085f, 0.2f }) T.Check(!EnemyTrack.LeavesAFrame(frame, frame), $"{frame} s: the next message goes out in this very frame");
            T.Check(!EnemyTrack.LeavesAFrame(0.034f, 0.017f), "the last message is two frames old");
        }

        // Every third enemy walks and attacks for two seconds out of six, each at its own time.
        private static EnemyStateEntry Enemy(int id, int tick)
        {
            int moved = 0, attacks = 0;
            if (id % 3 == 0)
                for (int t = 1; t <= tick; t++)
                {
                    int phase = (t + id * 7) % 120;
                    if (phase < 40) moved++;
                    if (phase < 40 && phase % 10 == 0) attacks++;
                }
            return new EnemyStateEntry
            {
                Id = (ushort)id, X = 300f + id + moved * 0.25f, Y = -200f, Facing = 1, Hp = 175 - attacks, MaxHp = 175, StateSeq = (byte)attacks,
                Target = EnemyWire.NoTarget, State = attacks % 2 == 0 ? "Idle" : "LanceAttack",
            };
        }

        private static List<EnemyStateEntry> Floor(int count, int tick) =>
            Enumerable.Range(0, count).Select(id => Enemy(id, tick)).ToList();

        [Test]
        private static void WhoeverChangesIsInEveryMessage()
        {
            var stream = new EnemyStream();
            var lastSent = new Dictionary<int, int>();
            var changed = new Dictionary<int, int>();
            for (int tick = 0; tick < 600; tick++)
            {
                var due = Floor(30, tick);
                stream.KeepDue((ushort)(65400 + tick), due); // passes the end of the tick counter
                foreach (var e in due) lastSent[e.Id] = tick;
                for (int id = 0; id < 30; id++)
                {
                    if (tick == 0 || !EnemyWire.LooksSame(Enemy(id, tick), Enemy(id, tick - 1))) changed[id] = tick;
                    if (tick - changed[id] <= EnemyStream.RepeatTicks) T.Equal(tick, lastSent[id], $"enemy {id}, {tick - changed[id]} ticks after a change");
                    T.Check(tick - lastSent[id] < EnemyStream.RestTicks, $"enemy {id} was not sent for {tick - lastSent[id]} ticks");
                }
            }
        }

        [Test]
        private static void ANewFloorStartsAfresh()
        {
            var stream = new EnemyStream();
            for (int tick = 0; tick < 50; tick++) stream.KeepDue((ushort)tick, Floor(30, 0));
            stream.Clear();
            var due = Floor(30, 0);
            stream.KeepDue(50, due);
            T.Equal(30, due.Count, "enemies in the first message");
        }

        private static int Bytes(Func<int, List<EnemyStateEntry>> entriesAt)
        {
            int bytes = 0;
            for (int tick = 0; tick < 1200; tick++)
                bytes += EnemyWire.WriteState((ushort)tick, entriesAt(tick)).Sum(m => m.Length);
            return bytes;
        }

        [Test]
        private static void AFullFloorIsCheap()
        {
            var stream = new EnemyStream();
            int all = Bytes(tick => Floor(60, tick));
            int due = Bytes(tick => { var e = Floor(60, tick); stream.KeepDue((ushort)tick, e); return e; });
            double kbit = due * 8 / 60.0 / 1000;
            T.Check(kbit < 50, $"{kbit:F0} kbit/s for 60 enemies, {all * 8 / 60.0 / 1000:F0} if all were sent");
        }

        // Loses single messages, and all of them for 0.6 s now and then; some come late.
        [Test]
        private static void HealsAfterLoss()
        {
            foreach (int lossPercent in new[] { 0, 5, 20 })
            {
                var random = new Random(7);
                var stream = new EnemyStream();
                var tracks = new Dictionary<int, EnemyTrack>();
                var wrongSince = new Dictionary<int, int>();
                var read = new List<EnemyStateEntry>();
                byte[]? late = null;
                int longest = 0;
                for (int tick = 0; tick < 2400; tick++)
                {
                    var due = Floor(30, tick);
                    stream.KeepDue((ushort)tick, due);
                    var arrived = new List<byte[]>();
                    bool outage = lossPercent > 0 && tick % 300 >= 288;
                    foreach (byte[] message in EnemyWire.WriteState((ushort)tick, due))
                    {
                        if (outage || random.Next(100) < lossPercent) continue;
                        if (late == null && random.Next(100) < lossPercent) late = message;
                        else arrived.Add(message);
                    }
                    if (late != null && arrived.Count > 0 && random.Next(2) == 0) { arrived.Add(late); late = null; }
                    foreach (byte[] message in arrived)
                    {
                        ushort sentAt = EnemyWire.ReadState(message, read);
                        foreach (var e in read)
                            if (tracks.TryGetValue(e.Id, out var track)) track.Receive(sentAt, e, tick * Tick);
                            else tracks[e.Id] = new EnemyTrack(sentAt, e, tick * Tick);
                    }
                    for (int id = 0; id < 30; id++)
                    {
                        bool right = tracks.TryGetValue(id, out var shown) && EnemyWire.LooksSame(shown.Entry, Enemy(id, tick));
                        if (right || outage) wrongSince.Remove(id);
                        else if (!wrongSince.ContainsKey(id)) wrongSince[id] = tick;
                        else longest = Math.Max(longest, tick - wrongSince[id]);
                    }
                }
                int limit = lossPercent == 0 ? 0 : lossPercent == 5 ? 10 : 20;
                T.Check(longest <= limit, $"{lossPercent} % loss: an enemy was wrong for {longest} ticks, at most {limit}");
            }
        }

        [Test]
        private static void TheAimOfAStateOutlivesTheState()
        {
            var e = Enemy(1, 0);
            EnemyStateEntry In(byte state, bool aims, float x)
            {
                var entry = e;
                entry.StateSeq = state;
                entry.HasGoal = aims;
                entry.GoalNumber = aims ? AimWait.Point : (byte)0;
                entry.GoalX = x;
                return entry;
            }
            var track = new EnemyTrack(0, In(4, false, 0f), 0f);
            track.Receive(1, In(5, true, 1f), 0.05f);
            track.Receive(2, In(5, true, 2f), 0.1f);
            track.Receive(3, In(6, false, 0f), 0.15f);
            T.Check(!track.Entry.HasGoal, "the newest state has no aim");
            T.Check(track.SaidIn(5).HasGoal && track.SaidIn(5).GoalX == 2f, "the last aim of the attack is still known once a blow has ended it");
            T.Check(!track.SaidIn(4).HasGoal && track.SaidIn(4).StateSeq == 4, "nor has the state before it this aim");
            T.Equal(6, (int)track.SaidIn(13).StateSeq, "a state that was never heard of (13 takes the place of 5): the newest");
            T.Equal(6, (int)track.SaidIn(-1).StateSeq, "none: the newest");
        }

        // The last message is half a second old when the enemy sets off.
        [Test]
        private static void SetsOffWithoutAJump()
        {
            var e = Enemy(1, 0);
            e.X = 0f;
            var track = new EnemyTrack(0, e, 0f);
            track.Receive(1, e, 0.4f);
            track.Receive(9, e, 0.8f);
            float shown = 0f, biggest = 0f;
            for (int ms = 1200; ms <= 1700; ms += 10)
            {
                if (ms % 50 == 0)
                {
                    e.X += 0.5f;
                    track.Receive((ushort)(ms / 50), e, ms / 1000f);
                }
                track.PositionAt(ms / 1000f, out float x, out _);
                biggest = Math.Max(biggest, Math.Abs(x - shown));
                shown = x;
            }
            T.Check(biggest < 0.12f, $"step of {biggest} units in 10 ms, 0.1 is its speed");
            track.PositionAt(2.7f, out float end, out _);
            T.Check(Math.Abs(end - e.X - 1f) < 0.01f, $"without news it goes on for 100 ms only: {end - e.X}");
        }

        // A dash of 50 units a second, seen a tenth of a second later than usual: the same way, that much later.
        [Test]
        private static void ABodyThatIsShownLaterTakesTheSameWay()
        {
            var e = Enemy(1, 0);
            e.X = 0f;
            e.StateSeq = 1;
            e.AgeMs = EnemyWire.OldState;
            var track = new EnemyTrack(0, e, 0f);
            T.Check(track.NextState(-1, 0f, out var old) && old.Due == null, "an old state has no start");
            for (int tick = 1; tick <= 20; tick++)
            {
                e.X = 2.5f * tick;
                e.StateSeq = (byte)(tick < 10 ? 1 : 2);
                e.AgeMs = tick < 10 ? EnemyWire.OldState : (byte)Math.Min(30 + (tick - 10) * 50, 255);
                track.Receive((ushort)tick, e, tick * Tick);
            }
            // Began 30 ms before tick 10.
            T.Check(track.NextState(1, 0.55f, out var begun) && begun.Due.HasValue && Math.Abs(begun.Due.Value - 0.52f) < 0.001f, $"due at {begun.Due}");
            track.PositionAt(begun.Due!.Value + 0.23f, out float x, out _);
            T.Check(Math.Abs(x - 35f) < 0.01f, $"at {x}, not where the host had it 0.23 s into the state");
            track.PositionAt(1f, out float usual, out _);
            track.PositionAt(0.9f, out float later, out _);
            T.Check(Math.Abs(usual - later - 5f) < 0.01f, $"{usual} and {later}");
        }

        // It stands in one place and then in the other, never between them or beyond, also when the next message is late.
        // The first state of a new copy begins as soon as the copy is ready, up to 50 ms before the body is due there: a mage came out of its portal
        // where it had gone in, 11 units from the host's (playthrough-loop 2026-12-28_13-56-09, 463.9 s).
        [Test]
        private static void WhoeverBeginsALeapEarlyIsThere()
        {
            foreach (bool more in new[] { false, true })
            {
                var e = Enemy(1, 0);
                e.X = 0f; e.StateSeq = 1; e.AgeMs = EnemyWire.OldState;
                var track = new EnemyTrack(0, e, 0f);
                track.Receive(1, e, 0.05f);
                e.X = 8f; e.StateSeq = 2; e.State = "RandomTeleport"; e.AgeMs = 5;
                track.Receive(2, e, 0.1f, jumps: true);
                e.AgeMs = 55;
                if (more) track.Receive(3, e, 0.15f);
                track.PositionAt(0.1f, out float x, out _);
                T.Check(x < 0.01f, $"{more}: it has not leapt yet, {x}");
                track.Leaps();
                for (int ms = 100; ms <= 400; ms += 5)
                {
                    track.PositionAt(ms / 1000f, out x, out _);
                    T.Check(Math.Abs(x - 8f) < 0.01f, $"{more}: {x} at {ms} ms");
                }
            }
        }

        // playthrough-rush 2026-12-29_02-22-53, 449.9 s: a state of one frame came between, and the leap had to wait for the next picture. The body was 15.6 units further for one, and back again.
        [Test]
        private static void ABodyDoesNotLeapBeforeItsState()
        {
            var e = Enemy(1, 0);
            e.X = 0f; e.StateSeq = 1; e.AgeMs = EnemyWire.OldState;
            var track = new EnemyTrack(0, e, 0f) { Shown = 1 };
            track.Receive(1, e, 0.05f);
            e.X = 15f; e.StateSeq = 3; e.State = "Leap"; e.AgeMs = 5;
            track.Receive(2, e, 0.1f, jumps: true);
            T.Check(track.NextState(1, 0.1f, out var next) && next.Jumps, "it leaps");
            float due = next.Due!.Value;
            track.PositionAt(due + 0.01f, out float x, out _);
            T.Check(x == 0f, $"due, but it has not begun here: {x}");
            track.Shown = 2;
            track.PositionAt(due + 0.03f, out x, out _);
            T.Check(x == 0f, $"nor with the short one before it: {x}");
            track.Shown = 3;
            track.PositionAt(due + 0.03f, out x, out _);
            T.Check(x == 15f, $"now: {x}");
            track.Shown = 2;
            track.PositionAt(due + 0.6f, out x, out _);
            T.Check(x == 15f, $"one that never begins does not hold it for good: {x}");
        }

        [Test]
        private static void ATeleportIsNoWalk()
        {
            var e = Enemy(1, 0);
            e.X = 0f; e.StateSeq = 1; e.AgeMs = EnemyWire.OldState;
            var track = new EnemyTrack(0, e, 0f);
            track.Receive(1, e, 0.05f);
            e.X = 8f; e.StateSeq = 2; e.State = "Teleport"; e.AgeMs = 20;
            track.Receive(2, e, 0.1f, jumps: true);
            T.Check(track.NextState(1, 0.1f, out var next) && next.Jumps && next.FromX == 0f && next.Entry.X == 8f, "from and to");
            float due = next.Due!.Value;
            for (int ms = 100; ms <= 400; ms += 5)
            {
                float now = ms / 1000f;
                if (Math.Abs(now - due) < 0.004f) continue;
                track.PositionAt(now, out float x, out _);
                T.Check(x == (now < due ? 0f : 8f), $"at {x} after {ms} ms, due at {due}");
            }
            e.X = 8.2f; e.AgeMs = EnemyWire.OldState;
            track.Receive(8, e, 0.4f);
            track.PositionAt(0.425f, out float walks, out _);
            T.Check(Math.Abs(walks - 8.1f) < 0.01f, $"walks on from there: {walks}");
        }

        // A super summoner calls an orb into a line: it stands there for a frame, which no message tells of but as a state that has ended, and winds up.
        [Test]
        private static void AnOrbCalledIntoALineIsThereAsItWindsUp()
        {
            var e = Enemy(1, 0);
            e.X = 0f; e.StateSeq = 1; e.State = "Attack"; e.AgeMs = EnemyWire.OldState;
            var track = new EnemyTrack(0, e, 0f);
            track.Receive(1, e, 0.05f);
            var stood = e;
            stood.X = 8f; stood.StateSeq = 2; stood.State = "Idle"; stood.AgeMs = 16;
            stood.HasGoal = true; stood.GoalNumber = EnemyStateEntry.PutGoal; stood.GoalHeading = 1;
            var winds = stood;
            winds.StateSeq = 3; winds.State = "Attack"; winds.AgeMs = 20; winds.HasGoal = false;
            var told = new List<EnemyStateEntry>();
            ushort tick = EnemyWire.ReadState(EnemyWire.WriteState(2, new List<EnemyStateEntry> { stood, winds })[0], told);
            T.Check(told[0].IsPut && told[0].GoalHeading == 1 && told[0].HostSteps == 0 && !told[1].IsPut, "the word arrives, and is no count of steps");
            track.Receive(tick, told[0], EnemyTrack.EndOf(told, 0, 0.1f), told[0].IsPut);
            track.Receive(tick, told[1], EnemyTrack.EndOf(told, 1, 0.1f), told[1].IsPut);
            T.Check(track.Following(1, out var next) && next.IsPut, "the rush before it was cut off by the call");
            for (int ms = 100; ms <= 400; ms += 5)
            {
                track.PositionAt(ms / 1000f, out float x, out _);
                T.Check(x == 0f || x == 8f, $"never in between: {x} at {ms} ms");
            }
            T.Check(track.NextState(1, 0.12f, out var stands) && stands.Jumps && stands.Entry.StateSeq == 2, "the leap comes first");
            T.Check(track.NextState(2, 0.14f, out var attack) && attack.Entry.StateSeq == 3 && attack.Due > stands.Due, "then the wind-up");
            track.PositionAt(attack.Due!.Value, out float at, out _);
            T.Check(at == 8f, $"it winds up in its new place: {at}");
        }

        [Test]
        private static void AWayHomeIsToldOnce()
        {
            var before = Enemy(1, 0);
            var now = before;
            now.HasGoal = true; now.GoalNumber = EnemyStateEntry.HomeGoal; now.GoalX = 3f; now.GoalY = 4f;
            T.Check(now.TellsOfAWayHome(before) && !now.TellsOfAWayHome(now) && !before.TellsOfAWayHome(now), "new, the same again, none");
            var again = now;
            again.GoalX = 3.5f;
            T.Check(again.TellsOfAWayHome(now) && now.HostSteps == 0, "its summoner stood elsewhere the next time");
            again.GoalNumber = EnemyStateEntry.PutGoal;
            T.Check(!again.TellsOfAWayHome(before) && again.IsPut, "a call is no way home");
        }

        // spells-air 2026-12-31_11-09-31, 114.9 s: a message told of the state, the minion went home in it, and the next message found it in its attack, which has a goal of its own.
        [Test]
        private static void AWayHomeInAStateThatIsKnownIsHeardOnce()
        {
            var follows = Enemy(1, 0);
            follows.StateSeq = 5; follows.State = "FollowParent"; follows.AgeMs = 0;
            var track = new EnemyTrack(1, follows, 0.05f);
            var went = follows;
            went.AgeMs = 17; went.X = 9f; went.HasGoal = true; went.GoalNumber = EnemyStateEntry.HomeGoal; went.GoalX = 9f;
            var attack = went;
            attack.StateSeq = 8; attack.State = "Attack"; attack.AgeMs = 10; attack.GoalNumber = 0; attack.GoalX = 2f;
            var sent = new List<EnemyStateEntry> { went, attack };
            int homes = 0;
            for (ushort tick = 2; tick <= 4; tick++) // every message repeats it for a moment
                for (int i = 0; i < sent.Count; i++)
                {
                    if (track.Knows(sent, i)) continue;
                    bool home = sent[i].TellsOfAWayHome(track.Entry);
                    if (home) homes++;
                    track.Receive(tick, sent[i], EnemyTrack.EndOf(sent, i, 0.05f * tick), home);
                }
            T.Equal(1, homes, "once");
            T.Check(track.NextState(5, 0.3f, out var next) && next.Entry.State == "Attack", "then the attack");
            track = new EnemyTrack(1, follows, 0.05f);
            T.Check(track.IsNews(went), "so says the news of its death");
            track.ReceiveLast(went, 0.1f, true);
            T.Check(!track.IsNews(went), "once");
        }

        [Test]
        private static void AMinionThatDashedInItsAttackDidNotGoHome()
        {
            foreach (var (was, isNow, may) in new[] { ("MoveToEnemy", "Attack", false), ("Attack", "Attack", false), ("Attack", "MoveToEnemy", false), ("FollowParent", "Idle", true) })
            {
                EnemyStateEntry before = Enemy(1, 0), now = before;
                before.State = was;
                now.State = isNow;
                now.X = before.X + 5.3f;
                T.Check(now.MayHaveGoneHome(before, "Attack") == may, $"{was}, then {isNow}");
            }
        }

        // An attack, then these states in one message each.
        private static EnemyTrack AfterAttack(params string[] states)
        {
            var e = Enemy(1, 0);
            e.StateSeq = 5; e.State = "Attack"; e.AgeMs = 20;
            var track = new EnemyTrack(0, e, 0f);
            for (int i = 0; i < states.Length; i++)
            {
                e.StateSeq++; e.State = states[i];
                track.Receive((ushort)(i + 1), e, (i + 1) * Tick);
            }
            return track;
        }

        // fault-lossy-5 09-16-34: the guest's attack was not over when the chase and the next attack had both come.
        [Test]
        private static void AShortStateIsNotLeftOut()
        {
            var track = AfterAttack("Chase", "Attack");
            T.Check(track.NextState(5, 0.15f, out var next), "a state follows");
            T.Equal("Chase", next.Entry.State, "after the attack");
            T.Check(Math.Abs(next.Ready - 0.08f) < 0.001f, $"ready at {next.Ready}");
            T.Check(track.NextState(6, 0.15f, out next), "another one follows");
            T.Equal(7, (int)next.Entry.StateSeq, "after the chase");
            T.Check(!track.NextState(7, 0.15f, out _), "nothing is left");
            T.Check(AfterAttack("Chase", "Attack").NextState(-1, 0.15f, out next) && next.Entry.StateSeq == 7, "a new copy of the enemy starts with the newest");
        }

        // playthrough-earth 2026-12-30_17-08-13, 53.97 s: a called orb attacks as it wakes, and was struck 14 ms later. The guest's copy woke when both were known.
        [Test]
        private static void ACopyThatWakesWithTheBlowShowsTheAttackFirst()
        {
            EnemyTrack Orb(string second, float at, params string[] blows)
            {
                var e = Enemy(1, 0);
                e.StateSeq = 0; e.State = "Idle"; e.AgeMs = EnemyWire.OldState;
                var track = new EnemyTrack(0, e, 0f);
                e.StateSeq = 1; e.State = second; e.AgeMs = 30;
                track.Receive(1, e, at);
                foreach (string blow in blows)
                {
                    e.StateSeq++; e.State = blow; e.AgeMs = 10;
                    track.Receive(1, e, at);
                }
                return track;
            }
            foreach (var blows in new[] { new[] { "Hurt" }, new[] { "Hurt", "Hurt" }, new[] { "Frozen" }, new[] { "Dead" } })
            {
                string name = string.Join(" ", blows);
                var track = Orb("Attack", 1f, blows);
                T.Check(track.NextState(-1, 1.04f, out var next) && next.Entry.State == "Attack" && next.Hurried, name + ": the attack first");
                T.Check(track.NextState(1, 1.05f, out next) && next.Entry.State == blows[0] && next.Entry.StateSeq == blows.Length + 1, name + ": then the blow");
                T.Check(!track.NextState(blows.Length + 1, 1.06f, out _), name + ": and nothing more");
                T.Check(Orb("Attack", 1f, blows).NextState(-1, 1.3f, out next) && next.Entry.State == blows[0], name + ": a copy that comes late starts with the present");
            }
            T.Check(Orb("Roam", 1f, "Hurt").NextState(-1, 1.04f, out var only) && only.Entry.State == "Hurt", "standing shows nothing");
            T.Check(Orb("Attack", 1f, "Hurt", "Idle").NextState(-1, 1.04f, out only) && only.Entry.State == "Idle", "the blow is over too: the present");
            T.Check(Orb("Attack", 1f, "Chase").NextState(-1, 1.04f, out only) && only.Entry.State == "Chase", "no blow: the present");
        }

        [Test]
        private static void OldStatesAreNotMadeUpFor()
        {
            T.Check(AfterAttack("Chase", "Attack").NextState(5, 1f, out var next) && next.Entry.StateSeq == 7, "after a stall only the newest");
            T.Check(AfterAttack("Hurt").NextState(5, 0.05f, out next) && next.Entry.State == "Hurt", "a hit shows");
        }

        // playthrough 12-26-45, 559.3 s: a blow ended a dash that still waited here, and its burst of air never showed.
        [Test]
        private static void WhatWaitsShowsRightBeforeABlow()
        {
            var track = AfterAttack("Chase", "Dash", "Hurt");
            T.Check(track.NextState(5, 0.15f, out var next) && next.Entry.State == "Dash" && next.Hurried && next.Due == null, "the last one that waited, without a wait");
            T.Check(track.NextState(next.Entry.StateSeq, 0.15f, out next) && next.Entry.State == "Hurt" && !next.Hurried, "then the blow");
            // The copy takes the blow a frame later, when what the state made has begun (a ball of water, playthrough-lightning 2026-12-27_20-59-21).
            T.Check(!LateAttack.MayEnd(70, 70) && LateAttack.MayEnd(70, 71) && LateAttack.MayEnd(-1, 0), "not in the frame in which the state began");
            T.Check(track.NextState(6, 0.17f, out next) && next.Entry.State == "Hurt" && !next.Hurried, "a frame later the blow is still there");
            // The copy may first do what is missing of the state before, for LateAttack.LongestShortSec from the blow on (last-shots 2026-12-30_16-26-00, 309.1 s).
            track = AfterAttack("Attack", "Hurt");
            T.Check(track.NextState(5, 0.1f + LateAttack.LongestShortSec + 0.05f, out next) && next.Entry.State == "Attack" && next.Hurried, "it is still there when that wait is over");
            T.Check(track.NextState(5, 1f, out next) && next.Entry.State == "Hurt", "after a long standstill only the blow");
            track = AfterAttack("Dash", "Hurt", "Hurt");
            T.Check(track.NextState(5, 0.15f, out next) && next.Entry.State == "Dash", "the dash");
            T.Check(track.NextState(6, 0.15f, out next) && next.Entry.StateSeq == 8, "of two blows only the last");
            track = AfterAttack("Dash", "Hurt");
            T.Check(track.NextState(6, 0.1f, out next) && next.Entry.State == "Hurt", "a dash that runs already is not shown again");
        }

        [Test]
        private static void AStunSaysItsLengthAndWhetherItHasStars()
        {
            foreach (bool stars in new[] { true, false })
                foreach (float length in new[] { 0.5f, 1f, 2.25f })
                {
                    var e = Enemy(1, 0);
                    (e.State, e.HasGoal, e.GoalNumber, e.GoalX) = ("Hurt", true, EnemyStateEntry.StunGoal, StunShows.Said(length, stars));
                    var read = new List<EnemyStateEntry>();
                    foreach (byte[] message in EnemyWire.WriteState(1, new List<EnemyStateEntry> { e }, 1000)) EnemyWire.ReadState(message, read);
                    T.Check(read.Count == 1 && StunShows.LengthOf(read[0].GoalX) == length && StunShows.HasStars(read[0].GoalX) == stars, $"{length}, stars {stars}: {read[0].GoalX}");
                }
        }

        // last-boss-3 2027-01-01_13-19-48, 48.0 s: two blows at a boss came as one, and what the second had added to the time of his stars was missing.
        [Test]
        private static void ABlowAtABossSaysHowLongTheClockOfItsStunRuns()
        {
            foreach (byte number in new[] { EnemyStateEntry.ClockGoal, EnemyStateEntry.StunGoal, EnemyStateEntry.ArmorGoal })
                foreach (bool stars in new[] { true, false })
                {
                    var e = Enemy(1, 0);
                    (e.State, e.HasGoal, e.GoalNumber, e.GoalX) = ("Hurt", true, number, new StunClock().Said(4, 77, 1.5f, stars));
                    var read = new List<EnemyStateEntry>();
                    foreach (byte[] message in EnemyWire.WriteState(1, new List<EnemyStateEntry> { e }, 1000)) EnemyWire.ReadState(message, read);
                    T.Check(read.Count == 1 && read[0].SaysAClock && StunShows.LengthOf(read[0].GoalX) == 1.5f && StunShows.HasStars(read[0].GoalX) == stars, $"{number}, stars {stars}: {read[0].GoalX}");
                    T.Check(read[0].BreaksArmorAgain == (number == EnemyStateEntry.ArmorGoal), "the other news of that blow stays: " + number);
                }
            T.Check(!new EnemyStateEntry { State = "Hurt" }.SaysAClock && !new EnemyStateEntry { State = "Hurt", HasGoal = true, GoalNumber = EnemyStateEntry.ArmorGoal }.SaysAClock, "nothing was said");
            T.Check(!new EnemyStateEntry { State = "Attack", HasGoal = true, GoalNumber = 1, GoalX = 2f }.SaysAClock, "an aim is no clock");
        }

        [Test]
        private static void TheClockOfAStunIsNewsOncePerBlow()
        {
            var told = new StunClock();
            T.Check(told.Said(4, 77, 1f, true) == 1f, "the first blow");
            T.Check(told.Said(4, 77, 0.6f, true) == 1f && told.Said(4, 77, 0.99f, false) == 1f, "the same while it runs, and as its stars go out with it");
            T.Check(told.Said(5, 78, 1.4f, true) == 1.4f, "the next blow");
            T.Check(told.Said(6, 78, 0.7f, true) == 0.7f, "a blow that leaves the clock as it is: what is left of it");
            T.Check(told.Said(6, 79, 2f, true) == 2f, "the clock was set anew without a blow");
            T.Check(told.Said(7, 80, 1f, false) == -1f, "the host's stars had gone out before the blow");
            T.Check(StunShows.HasStars(told.Said(8, 81, 0f, true)), "a clock that is up at once still says that there are stars");
        }

        [Test]
        private static void ABosssStarsStandAsLongAsItIsStunnedHere()
        {
            T.Check(StunShows.GoWithTheClock(true, true), "their time is up, and the host's stun goes on: they stay");
            T.Check(!StunShows.GoWithTheClock(false, true), "they are not those of this stun");
            T.Check(!StunShows.GoWithTheClock(true, false), "one that the host knows nothing of: as the game has it");
        }

        // playthrough 2026-12-28_14-43-34, 201.0 s: a long stun and a short one in one frame. The stars stayed on the host, and what was said of the length gives none.
        // The next blow came 166 ms after the last on the host and was heard of after 215 ms, and the stun was 200 ms long (spells-chaos 2026-12-29_03-29-24, 113427).
        [Test]
        private static void TheTimeOfTheStarsMayBeUpAMomentSooner()
        {
            T.Check(StunShows.StayFor(0f) && StunShows.StayFor(0.015f) && StunShows.StayFor(0.1f), "the word of the next blow may be on its way: they stay");
            T.Check(!StunShows.StayFor(0.2f), "no blow came: they go");
        }

        // boss-sync-last3 2026-12-30_00-26-30, 20.1 s: the time of the stars was up a frame before the stun, a blow came in that frame, and they never came back.
        [Test]
        private static void AWizardsStarsStandAsLongAsItIsStunned()
        {
            T.Check(StunShows.GoWithTheStun(true, true, true), "their time is up and the stun goes on: they stay");
            T.Check(!StunShows.GoWithTheStun(true, false, false), "the stun is over");
            T.Check(!StunShows.GoWithTheStun(true, true, false), "they are not those of this stun");
            T.Check(!StunShows.GoWithTheStun(false, true, true), "an enemy's go by the host's word");
        }

        [Test]
        private static void StarsThatALengthAloneDoesNotGive()
        {
            T.Check(StunShows.LacksStars(StunShows.Said(0.3f, true), false), "the host's enemy has them");
            T.Check(!StunShows.LacksStars(StunShows.Said(0.3f, true), true), "here already");
            T.Check(!StunShows.LacksStars(StunShows.Said(0.3f, false), false) && !StunShows.LacksStars(0f, false), "it has none");
        }

        // playthrough-loop 2026-12-28_09-57-30, 963.3 s: a rogue teleported, lunged after 18 ms and was hit 47 ms after that.
        [Test]
        private static void ATeleportThatWaitsShowsBeforeABlowToo()
        {
            var e = Enemy(1, 0);
            e.StateSeq = 5; e.State = "Stealth"; e.AgeMs = 20;
            var track = new EnemyTrack(0, e, 0f);
            void Then(string state, float now, bool jumps = false)
            {
                e.StateSeq++; e.State = state;
                track.Receive(1, e, now, jumps);
            }
            Then("Chase", 0.05f);
            Then("RandomTeleport", 0.06f, jumps: true);
            Then("Lunge", 0.08f);
            Then("Hurt", 0.09f);
            Then("Hurt", 0.1f); // a second one, before the teleport shows
            T.Check(track.NextState(5, 0.1f, out var next) && next.Entry.State == "RandomTeleport" && next.Jumps && next.Hurried, "the teleport");
            T.Check(track.NextState(7, 0.12f, out next) && next.Entry.State == "Lunge" && next.Hurried && next.Due <= 0.12f, "at once what came after it");
            T.Check(track.NextState(8, 0.14f, out next) && next.Entry.StateSeq == 10, "then the blow");
            T.Check(!track.NextState(10, 0.14f, out _), "and nothing twice");
        }

        // attack-meets 2026-12-28_08-50-26, 84.5 s: at 5 to 10 pictures a second the copy left each jump of a super blob before it had counted it.
        [Test]
        private static void TheThirdPartIsTheThirdAlsoIfTheCopyCountedNone()
        {
            var parts = new AttackParts();
            T.Check(parts.Begins(false, 0) == 0 && parts.Begins(true, 0) == 1 && parts.Begins(true, 1) == 2, "the copy counted none of them");
            T.Check(parts.Begins(false, 2) == 0 && parts.Begins(true, 1) == 1 && parts.Begins(true, 2) == 2, "it counted each");
            T.Check(parts.Begins(false, 5) == 0, "the next attack begins from the start");
            T.Check(new AttackParts().Begins(true, 0) == 1, "somebody who came in the middle of it");
        }

        // playthrough-fire 2026-12-27_17-30-53. 171.8 s: a turret shot, stood still for 25 ms and was hit; the guest left the attack
        // at once, and its shot never came. 558.7 s: two blows in one frame, and only the first said how many arrows had flown.
        [Test]
        private static void TheEndOfAnAttackIsKnownWhateverComesAtOnceAfterIt()
        {
            foreach (string[] after in new[] { new[] { "Idle", "Hurt" }, new[] { "Hurt", "Hurt" }, new[] { "Idle", "Hurt", "Hurt", "Hurt" } })
            {
                string what = string.Join(", ", after);
                var e = Enemy(1, 0);
                e.StateSeq = 255; e.State = "Attack"; e.AgeMs = 20;
                var track = new EnemyTrack(0, e, 0f);
                T.Check(track.NextState(-1, 0f, out _), "the attack shows");
                float now = 1f;
                for (int i = 0; i < after.Length; i++)
                {
                    e.StateSeq++; e.State = after[i]; e.AgeMs = 5;
                    e.Shots = (byte)(i == 0 ? 2 : 0);
                    track.Receive((ushort)(20 + i), e, now + 0.04f * i);
                }
                T.Check(track.NextState(255, now + 0.12f, out var next), "something follows: " + what);
                T.Check(track.EndOfState(255, next, out var end) && end.Entry.Shots == 2, $"{what}: {end.Entry.Shots} shots");
                T.Check(end.Ready <= now + 0.051f, $"{what}: the wait counts from {end.Ready}");
                T.Check(ShotCount.Awaits(1, end.Entry.Shots, now + 0.1f - end.Ready), what + ": the second shot is awaited");
                T.Check(!ShotCount.Awaits(1, end.Entry.Shots, now + 0.36f - end.Ready), what + ": but blow after blow does not hold it for ever");
            }
            var lost = AfterAttack("Idle", "Hurt");
            T.Check(lost.NextState(5, 0.1f, out var first) && !lost.EndOfState(8, first, out _) && !lost.EndOfState(-1, first, out _), "nothing is said about a state that was not heard of");
        }

        // attack-meets 2026-12-27_22-59-44_L1, 143.9 s: a metal orb burst, was idle for 1 ms and was hit. Nothing told of the 1 ms, so the
        // guest took the blow for the end of the burst, and its own never came.
        [Test]
        private static void AStateThatEndedByItselfIsKnownAlsoWhenTheNextOneIsNot()
        {
            foreach (var (what, next, seq, itsEnd) in new[]
            {
                ("the blow ended it", "Hurt", 6, false), ("idle came next", "Idle", 6, true), ("one between is not heard of", "Hurt", 7, true)
            })
            {
                var e = Enemy(1, 0);
                e.StateSeq = 5; e.State = "Burst"; e.AgeMs = 20;
                var track = new EnemyTrack(0, e, 0f);
                T.Check(track.NextState(-1, 0f, out _), "the burst shows");
                e.StateSeq = (byte)seq; e.State = next; e.AgeMs = 5;
                track.Receive(20, e, 1f);
                T.Check(track.NextState(5, 1.12f, out var news) && track.CameToItsEnd(5, news) == itsEnd, what);
            }
        }

        // enemies-flame+fps120 2027-01-01_10-45-50_L4, 76.4 s: a rush that bursts as it ends. The state after it lasted 3 ms; the enemy can die in such a one, of which no message tells.
        [Test]
        private static void AnEnemyThatDiedInALaterStateHadComeToTheEndOfTheOneBefore()
        {
            foreach (var (what, told, diedIn, itsEnd) in new[]
            {
                ("it died in that very state", "", 5, false), ("in the next one, of which nothing is known", "", 6, true), ("in the next one, and it stood", "Idle", 6, true),
                ("a blow ended it, and it died of the next", "Hurt", 6, false), ("the death speaks of an older one", "", 4, false)
            })
            {
                var e = Enemy(1, 0);
                e.StateSeq = 5; e.State = "FlameRogueFlameRush"; e.AgeMs = 20;
                var track = new EnemyTrack(0, e, 0f);
                T.Check(track.NextState(-1, 0f, out _), "the rush shows");
                if (told != "")
                {
                    e.StateSeq = 6; e.State = told; e.AgeMs = 5;
                    track.Receive(20, e, 1f);
                }
                T.Check(track.EndedBefore(5, (byte)diedIn) == itsEnd, what);
            }
            T.Check(!new EnemyTrack(0, Enemy(1, 0), 0f).EndedBefore(-1, 3), "a copy that shows nothing yet has nothing to end");
        }

        // The same: the burst comes where the rush ended on the host, not where the late copy is by then.
        [Test]
        private static void WhatEndsAStateComesWhereTheBodyWasThen()
        {
            var e = Enemy(1, 0);
            e.X = 0f;
            var track = new EnemyTrack(0, e, 0f);
            for (int i = 1; i <= 6; i++)
            {
                e.X = i;
                track.Receive((ushort)i, e, 0.05f * i);
            }
            track.PositionAt(0.25f, out float shown, out _);
            track.PlaceAt(0.25f, out float then, out _);
            T.Check(Math.Abs(then - shown) < 0.01f, $"at the same time it is the same place: {then} and {shown}");
            track.PlaceAt(0.2f, out float before, out _);
            T.Check(before < shown - 0.5f, $"and before that where it was before: {before}, now {shown}");
        }

        // ground-aims 2026-12-28_00-05-26_L1, 67.2 s: a lancer threw its javelin, struck for 8 ms and was dead. The copy was still in the leap.
        [Test]
        private static void TheStateAfterALeapSaysThatItHadThrown()
        {
            foreach (var (what, next, seq, choice, threw) in new[]
            {
                ("it threw and went on to its strike", "Attack", 0, true, true), ("it went on without a throw", "Attack", 0, false, false),
                ("a blow has words of its own for that", "Hurt", 0, true, false), ("the state after it is not known", "Attack", 1, true, false)
            })
            {
                var e = Enemy(1, 0);
                e.StateSeq = 255; e.State = "ThunderLancerThunderJavelin"; e.AgeMs = 20;
                var track = new EnemyTrack(0, e, 0f);
                T.Check(!track.HadLetOff(255) && !track.HadLetOff(-1), "nothing is known yet");
                e.StateSeq = (byte)seq; e.State = next; e.Choice = choice; e.AgeMs = 5;
                track.Receive(20, e, 1f);
                T.Equal(threw, track.HadLetOff(255), what);
                e.StateSeq++; e.State = "Hurt"; e.Choice = false;
                track.Receive(21, e, 1.05f);
                T.Equal(threw, track.HadLetOff(255), what + ", then a blow");
            }
        }

        // last-shots-3 2026-12-30_10-36-59, 302.1 s: a lancer leapt, struck and was dead; its copy, still winding up, waited for a death that spoke of the strike.
        [Test]
        private static void AStateThatTheHostWentOnFromIsKnownToItsEnd()
        {
            foreach (var (what, next, seq, wentOn) in new[]
            {
                ("its strike after the leap", "Attack", 0, true), ("a blow ended the leap", "Hurt", 0, false), ("ice did", "Frozen", 0, false), ("its death did", "Dead", 0, false),
                ("what came right after it is not known", "Attack", 1, false)
            })
            {
                var e = Enemy(1, 0);
                e.StateSeq = 255; e.State = "ThunderLancerThunderJavelin"; e.AgeMs = 20;
                var track = new EnemyTrack(0, e, 0f);
                T.Check(!track.WentOn(255) && !track.WentOn(-1), "nothing is known yet");
                e.StateSeq = (byte)seq; e.State = next; e.AgeMs = 5;
                track.Receive(20, e, 1f);
                T.Equal(wentOn, track.WentOn(255), what);
            }
        }

        // playthrough-rush 2026-12-29_04-24-07, 430.3 to 432.1 s: three dashes that the last boss left as they began, and each cost a guest a frame.
        [Test]
        private static void AStateThatMadeNothingMayEndInItsFrame()
        {
            T.Check(LateAttack.MayEnd(7, 7, madeNothing: true), "a skipped dash is followed at once");
            T.Check(!LateAttack.MayEnd(7, 7) && LateAttack.MayEnd(7, 8), "any other one waits for the next frame");
        }

        [Test]
        private static void AStateThatTheHostLeftAtOnceIsKnown()
        {
            var e = Enemy(1, 0);
            e.StateSeq = 254; e.State = "Ready"; e.LastedMs = 700;
            var track = new EnemyTrack(0, e, 0f);
            T.Check(!track.LeftAtOnce(254) && !track.LeftAtOnce(3), "nothing is known of its end");
            // The drum, the dash to it, and the drum again: the first two come in one message.
            e.StateSeq = 255; e.State = "LightningBossThunderDrum"; e.LastedMs = 700;
            track.Receive(20, e, 1f);
            e.StateSeq = 0; e.State = "Dash"; e.LastedMs = 0;
            track.Receive(20, e, 1f);
            T.Check(!track.LeftAtOnce(254) && track.LeftAtOnce(255) && !track.LeftAtOnce(0), "only the first drum");
            T.Check(track.NextState(254, 1.2f, out var next) && next.Entry.StateSeq == 255 && track.LeftAtOnce(255), "also as it is shown");
            e.StateSeq = 1; e.State = "LightningBossThunderDrum"; e.LastedMs = 690;
            track.Receive(30, e, 1.7f);
            T.Check(!track.LeftAtOnce(0) && !track.LeftAtOnce(1), "the dash and the second drum ran");
            // A blow leaves only itself to be shown, and what is known of the state before it stays known.
            e.StateSeq = 2; e.State = "Hurt"; e.LastedMs = 0;
            track.Receive(31, e, 1.75f);
            T.Check(track.LeftAtOnce(1), "hit in the moment it began");
        }

        // playthrough-air 2026-12-28_09-57-31, 670.2 s: two orbs of the lightning boss burst, stood for a frame and were hit. Both guests still waited to show the
        // burst when the news of the blow came, and showed the standing.
        [Test]
        private static void StandingIsNotWhatShowsBeforeABlow()
        {
            foreach (string stands in new[] { "Idle", "Roam" })
            {
                var track = AfterAttack("Burst", stands, "Hurt");
                T.Check(track.NextState(5, 0.15f, out var next) && next.Entry.State == "Burst" && next.Hurried, stands + ": the burst");
                T.Check(track.EndOfState(next.Entry.StateSeq, next, out var end) && end.Entry.State == stands, "and what ended it is known");
                T.Check(track.NextState(next.Entry.StateSeq, 0.15f, out next) && next.Entry.State == "Hurt", "then the blow");
            }
            T.Check(AfterAttack("Burst", "Dash", "Idle", "Hurt").NextState(5, 0.15f, out var last) && last.Entry.State == "Dash", "the last that shows something");
            // The attack still runs here: it is no news.
            var attack = Enemy(1, 0);
            attack.StateSeq = 5; attack.State = "Attack"; attack.AgeMs = 20;
            var running = new EnemyTrack(0, attack, 0f) { Shown = 5 };
            attack.StateSeq = 6; attack.State = "Idle";
            running.Receive(1, attack, Tick);
            attack.StateSeq = 7; attack.State = "Hurt";
            running.Receive(2, attack, 2 * Tick);
            T.Check(running.NextState(5, 0.15f, out last) && last.Entry.State == "Idle", "standing, if there is nothing else");
        }

        [Test]
        private static void WhatWaitsShowsRightBeforeADeath()
        {
            var track = AfterAttack("Chase", "Dash");
            track.HurryUp(0.05f);
            T.Check(track.NextState(5, 0.05f, out var next) && next.Entry.State == "Dash" && next.Hurried, "the last one, before its time");
            T.Check(!track.NextState(next.Entry.StateSeq, 0.05f, out _), "and nothing after it");
            track.HurryUp(0.05f);
            T.Check(!track.NextState(next.Entry.StateSeq, 0.05f, out _), "a state that runs already is not shown again");
        }

        // enemies-people-2 12-53-40, 99.2 s: the rogue vanished, was somewhere else and struck, all between two messages.
        [Test]
        private static void AStateThatIsOverBeforeAMessageIsToldWithTheNext()
        {
            var before = Enemy(1, 0);
            before.X = 0f; before.StateSeq = 5; before.State = "Surround"; before.AgeMs = EnemyWire.OldState;
            var gone = before;
            gone.X = 8f; gone.StateSeq = 6; gone.State = "RandomTeleport"; gone.AgeMs = 38;
            var strikes = gone;
            strikes.X = 8.2f; strikes.StateSeq = 7; strikes.State = "Lunge"; strikes.AgeMs = 10; strikes.LastedMs = 38;

            var sent = new List<EnemyStateEntry> { Enemy(4, 0), strikes, Enemy(9, 0) };
            EnemyStream.AddMissed(sent, new List<EnemyStateEntry> { gone });
            var read = new List<EnemyStateEntry>();
            EnemyWire.ReadState(EnemyWire.WriteState(2, sent)[0], read);
            T.Equal("4 1 1 9", string.Join(" ", read.Select(e => e.Id.ToString()).ToArray()), "who is in the message");
            T.Equal("RandomTeleport", read[1].State, "the missed state comes first");

            const float now = 0.1f;
            T.Check(Math.Abs(EnemyTrack.EndOf(read, 1, now) - 0.09f) < 0.001f, "it ended when the next one began");
            T.Equal(now, EnemyTrack.EndOf(read, 2, now), "the present state goes on");

            var track = new EnemyTrack(0, before, 0f);
            track.Receive(1, before, 0.05f);
            for (int i = 1; i <= 2; i++) track.Receive(2, read[i], EnemyTrack.EndOf(read, i, now), jumps: i == 1);
            T.Check(track.NextState(5, now, out var next) && next.Entry.StateSeq == 6 && next.FromX == 0f, "the teleport, from its old place");
            float leaves = next.Due!.Value;
            T.Check(Math.Abs(leaves - 0.102f) < 0.001f, $"due at {leaves}: 48 ms before the message, shown 50 ms later");
            track.PositionAt(leaves - 0.004f, out float x, out _);
            T.Check(x == 0f, $"still there: {x}");
            track.PositionAt(leaves + 0.004f, out x, out _);
            T.Check(x >= 8f && x <= 8.2f, $"no walk between the two places: {x}");
            T.Check(track.NextState(6, now, out next) && next.Entry.State == "Lunge" && Math.Abs(next.Due!.Value - 0.14f) < 0.001f, $"then the attack, due at {next.Due}");
        }

        // fault-lossy-5, 2026-12-27, 50.0 s: a dove roams three times for 0.14 s each. Whatever messages are lost, one or two in a row,
        // the guest hears of each state, once, in order, and not more often than that when all arrive.
        [Test]
        private static void AShortStateIsHeardOfAlthoughTwoMessagesAreLost()
        {
            const int StepMs = 10, MessageMs = 50, StateMs = 140;
            for (int shift = 0; shift < MessageMs; shift += StepMs)
                for (int lostFrom = 0; lostFrom < 14; lostFrom++)
                    for (int lost = 0; lost <= 2; lost++)
                    {
                        var ended = new EndedStates();
                        EnemyTrack? track = null;
                        int shown = -1;
                        var heard = new List<int>();
                        byte seq = 254; // it starts again from 0 on the way
                        int since = -1000, message = 0;
                        for (int ms = 0; ms < 1000; ms += StepMs)
                        {
                            var e = Enemy(1, 0);
                            e.X = ms / 100f; e.StateSeq = seq; e.State = seq is 254 or 2 ? "Idle" : "Roam";
                            e.AgeMs = (byte)Math.Min(ms - since, EnemyWire.OldState);
                            if (seq != 2 && ms >= 200 + shift && ms - since >= StateMs)
                            {
                                ended.Add(e, ms / 1000f);
                                e.StateSeq = ++seq; e.State = seq == 2 ? "Idle" : "Roam"; e.AgeMs = 0;
                                since = ms;
                            }
                            if (ms % MessageMs == 0)
                            {
                                var sent = new List<EnemyStateEntry> { e };
                                var due = ended.Due(ms / 1000f);
                                if (due.Count > 0) EnemyStream.AddMissed(sent, due);
                                if (message < lostFrom + 2 || message >= lostFrom + 2 + lost)
                                    for (int i = 0; i < sent.Count; i++)
                                    {
                                        float now = EnemyTrack.EndOf(sent, i, ms / 1000f);
                                        if (track == null) track = new EnemyTrack((ushort)message, sent[i], now);
                                        else if (!track.Knows(sent, i)) track.Receive((ushort)message, sent[i], now);
                                    }
                                message++;
                            }
                            while (track != null && track.NextState(shown, ms / 1000f, out var next) && (next.Due == null || next.Due <= ms / 1000f))
                                heard.Add(shown = next.Entry.StateSeq);
                        }
                        T.Equal("254 255 0 1 2", string.Join(" ", heard.Select(h => h.ToString()).ToArray()), $"shift {shift}, {lost} lost from {lostFrom}");
                    }
        }

        [Test]
        private static void OnlyShortStatesAreRepeatedAndNotForLong()
        {
            var ended = new EndedStates();
            var e = Enemy(1, 0);
            e.AgeMs = EnemyWire.OldState;
            ended.Add(e, 1f);
            T.Equal(0, ended.Due(1f).Count, "a long one was told of often enough");
            e.AgeMs = 140;
            ended.Add(e, 1f);
            T.Equal(1, ended.Due(1.14f).Count, "a short one");
            T.Equal(0, ended.Due(1.16f).Count, "over");
        }

        // last-boss 13-49-31 of 2026-12-27: his copies stood in "Intro" for 58 and 60 ms, until the stream told of the host's first state.
        [Test]
        private static void ANewCopyBeginsWithTheStateOfItsAnnouncement()
        {
            var tracks = new Dictionary<int, EnemyTrack>();
            var boss = Enemy(1, 0);
            boss.State = "FinalBossChaosShield"; boss.AgeMs = EnemyWire.OldState;
            T.Check(EnemyTrack.Begin(tracks, 10, boss, 5f), "nothing was known of him");
            T.Check(tracks[1].NextState(-1, 5f, out var first) && first.Entry.State == boss.State && first.Ready <= 5f, "at once");
            tracks[1].Receive(11, boss, 5.05f);
            T.Check(!tracks[1].NextState(boss.StateSeq, 5.06f, out _), "the stream says the same: no news");

            var later = boss;
            later.StateSeq++; later.State = "FinalBossChaosWave";
            tracks[1].Receive(12, later, 5.1f);
            T.Check(!EnemyTrack.Begin(tracks, 10, boss, 5.11f), "news that is older than the stream");
            T.Check(tracks[1].NextState(-1, 5.2f, out first) && first.Entry.State == later.State, "a copy that comes later shows the present state");
        }

        // ground-aims 2026-12-27_21-59-49, 67.3 s: a lancer threw, struck for 8 ms and died.
        [Test]
        private static void ABlowSpeaksOfTheAttackThatGuestsHeardOf()
        {
            var before = new LetOffBefore();
            before.Ends(true, true, 1, 5, 67.3f);
            T.Check(before.CameOff && before.Steps == 1 && before.Notes == 5, "the throw");
            before.Ends(false, false, 0, 0, 67.32f);
            before.Ends(false, true, 3, 0, 67.33f);
            T.Check(before.CameOff && before.Steps == 1 && before.Notes == 5, "strikes that nobody heard of change nothing");
            before.Ends(true, false, 0, 0, 67.4f);
            T.Check(!before.CameOff && before.Steps == 0 && before.Notes == 0, "one that guests saw counts itself");
        }

        // An attack too short for a message is told of all the same, but not while a guest can still lack the last step of the one before.
        [Test]
        private static void AnAttackCountsForSoLongAsACopyCanLackItsLastStep()
        {
            var before = new LetOffBefore();
            T.Check(!before.StillCounts(0f), "there was none");
            before.Ends(true, true, 2, 0, 10f);
            T.Check(before.StillCounts(10.05f) && before.StillCounts(10.29f), "its arrow may still have to fly there");
            T.Check(!before.StillCounts(10.31f), "it flew long ago, however long the attack went on");
            before.Ends(false, true, 1, 0, 10.4f);
            T.Check(!before.StillCounts(10.41f), "nobody heard of that one");
            before.Ends(true, true, 0, 0, 10.5f);
            T.Check(!before.StillCounts(10.5f), "one without steps");
        }

        // How long he had been there before he was announced must not hold back what follows on the guests.
        [Test]
        private static void TheStateOfTheAnnouncementCountsFromThere()
        {
            var span = new StateSpan();
            span.Announced(100f);
            T.Check(span.IsTold && span.Before == 0f, "told");
            span.Enter(101.25f);
            T.Equal(1.25f, span.Before, "its length");
        }

        // attack-meets-4 2026-12-29_22-26-45, 130.0 s: a test moved the lightning boss 18 ms after his rest began. The message was out, but no guest showed him at rest yet.
        [Test]
        private static void ARestIsShownOnlyAWhileAfterTheMessage()
        {
            var span = new StateSpan();
            span.Enter(10f);
            T.Check(!span.IsShown(11f), "nobody was told");
            span.Told();
            T.Check(span.IsTold && !span.IsShown(10.018f) && !span.IsShown(10.25f), "told, and a copy may be a quarter of a second behind");
            T.Check(span.IsShown(10.31f), "before the shortest rest of a boss (0.5 s) is over");
            span.Enter(10.5f);
            T.Check(!span.IsShown(10.9f), "the next state counts for itself");
        }

        // playthrough-air 2026-12-28_09-57-31, 868.9 s: a shot hit a lancer 33 ms after its dash began, two frames later. The engine's clock stood
        // at 19 ms in that step, and both guests left out the puff of air.
        [Test]
        private static void AStateWithAnUpdateIsNeverToldShorterThanOne()
        {
            foreach (var (frames, sec, updated) in new[] { (2, 0.019f, true), (3, 0.0139f, true), (1, 0.0167f, false), (0, 0f, false), (2, 0.033f, true) })
            {
                var span = new StateSpan();
                span.Enter(10f, 100);
                span.Told();
                span.Enter(10f + sec, 100 + frames);
                float told = (ushort)(span.Before * 1000f) / 1000f; // as it goes out
                T.Check(!LateAttack.HadItsFirstUpdate(7, 8, told) == updated, $"{frames} frames, {sec} s: told {told}");
                T.Check(sec < 0.02f || Math.Abs(span.Before - sec) < 0.001f, "a longer one as it was");
            }
        }

        // playthrough-loop 2026-12-28_09-57-30, 2177.7 s: the last boss was hit in the first step after his dash began, less than a millisecond later by
        // the clock of the steps. Guests took it for a dash that he left out, and showed neither its puff of air nor its sound.
        [Test]
        private static void OnlyAStateLeftInItsOwnFrameCountsAsLeftAtOnce()
        {
            foreach (var (frames, sec, left) in new[] { (1, 0.0004f, false), (0, 0f, true), (1, 0.0167f, false) })
            {
                var span = new StateSpan();
                span.Enter(10f, 100);
                span.Told();
                span.Enter(10f + sec, 100 + frames);
                var dash = Enemy(1, 0);
                dash.StateSeq = 5; dash.State = "Dash";
                var track = new EnemyTrack(0, dash, 0f);
                var blow = Enemy(1, 0);
                blow.StateSeq = 6; blow.State = "Hurt"; blow.LastedMs = (ushort)(span.Before * 1000f);
                track.Receive(1, blow, 0.05f);
                T.Check(track.LeftAtOnce(5) == left, $"{frames} frames, {sec} s: told {blow.LastedMs} ms");
            }
        }

        // enemies-earth 17-50-19 of 2026-12-27, 101.5 s: a lancer's dash of 309 ms lay in one frame of the host.
        [Test]
        private static void ALongStateThatNoMessageToldOfIsStillShown()
        {
            var span = new StateSpan();
            span.Enter(1f);
            span.Told();
            span.Enter(1.5f); // the dash
            var ended = new EndedStates();
            var dash = Enemy(1, 0);
            dash.StateSeq = 6; dash.State = "Dash"; dash.AgeMs = EnemyWire.OldState - 1;
            ended.Add(dash, 1.809f, span.IsTold);
            T.Equal(1, ended.Due(1.81f).Count, "told of");

            var before = Enemy(1, 0);
            before.StateSeq = 5; before.State = "Idle"; before.AgeMs = EnemyWire.OldState;
            var track = new EnemyTrack(0, before, 1.45f);
            var attack = Enemy(1, 0);
            attack.StateSeq = 7; attack.State = "Attack"; attack.AgeMs = 5; attack.LastedMs = 309;
            var sent = new List<EnemyStateEntry> { attack };
            EnemyStream.AddMissed(sent, ended.Due(1.814f));
            for (int i = 0; i < sent.Count; i++)
                if (!track.Knows(sent, i)) track.Receive(1, sent[i], EnemyTrack.EndOf(sent, i, 1.85f));
            T.Check(track.NextState(5, 1.86f, out var next) && next.Entry.State == "Dash" && next.Due <= 1.86f, "the dash comes first, and at once");
            T.Check(track.NextState(6, 1.9f, out next) && next.Entry.State == "Attack" && next.Due <= 1.9f, "then the attack");
        }

        // attack-meets, FinalBoss-slash-fell: the last boss struck, fell and was up again before the next message.
        [Test]
        private static void AFallBetweenTwoMessagesSaysHowFarTheAttackCame()
        {
            var before = Enemy(1, 0);
            before.StateSeq = 5; before.State = "FinalBossAirAttack"; before.AgeMs = 100;
            var track = new EnemyTrack(0, before, 1f);
            var fall = Enemy(1, 0);
            fall.StateSeq = 6; fall.State = "Dead"; fall.AgeMs = 16; fall.LastedMs = 140;
            fall.HasGoal = true; fall.GoalNumber = EnemyStateEntry.StunGoal; fall.GoalHeading = 2; fall.GoalY = 1f;
            var ended = new EndedStates();
            ended.Add(fall, 1.046f);
            var up = Enemy(1, 0);
            up.StateSeq = 7; up.State = "Intro"; up.AgeMs = 4; up.LastedMs = 16;
            var sent = new List<EnemyStateEntry> { up };
            EnemyStream.AddMissed(sent, ended.Due(1.05f));
            for (int i = 0; i < sent.Count; i++)
                if (!track.Knows(sent, i)) track.Receive(1, sent[i], EnemyTrack.EndOf(sent, i, 1.05f));
            T.Check(track.NextState(5, 1.06f, out var next) && next.Entry.State == "Dead" && next.Entry.HostSteps == 2, $"the fall with its steps: {next.Entry.State} {next.Entry.HostSteps}");
            T.Check(track.NextState(6, 1.3f, out next) && next.Entry.State == "Intro", "then he gets up");
        }

        // The message before came late, so that by the clock the missed state ended before it.
        [Test]
        private static void AMissedStateNeverTurnsTimeBack()
        {
            var e = Enemy(1, 0);
            e.X = 0f; e.StateSeq = 5; e.AgeMs = EnemyWire.OldState;
            var track = new EnemyTrack(0, e, 0f);
            track.Receive(1, e, 0.095f);
            e.X = 1f; e.StateSeq = 6; e.AgeMs = 20;
            track.Receive(2, e, 0.07f);
            e.X = 1.2f; e.StateSeq = 7; e.AgeMs = 30;
            track.Receive(2, e, 0.1f);
            float shown = 0f;
            for (int ms = 100; ms <= 160; ms += 2)
            {
                track.PositionAt(ms / 1000f, out float x, out _);
                T.Check(x >= shown - 0.001f && x < 1.6f, $"at {x} after {ms} ms, before that at {shown}");
                shown = x;
            }
        }

        [Test]
        private static void AMissedStateOfAnEnemyThatIsNotSentIsLeftOut()
        {
            var sent = new List<EnemyStateEntry> { Enemy(4, 0) };
            EnemyStream.AddMissed(sent, new List<EnemyStateEntry> { Enemy(5, 0) });
            T.Equal(1, sent.Count, "entries");
        }

        // fault-lossy-5 09-16-34: the air boss dashed at 20 units a second, a message was lost, and he had stopped by then.
        [Test]
        private static void ALateMessageDoesNotCarryADashOn()
        {
            var e = Enemy(1, 0);
            e.X = 0f;
            var track = new EnemyTrack(0, e, 0f);
            for (int tick = 1; tick <= 3; tick++)
            {
                e.X = tick;
                track.Receive((ushort)tick, e, tick * Tick);
            }
            track.PositionAt(0.175f, out float x, out _);
            T.Check(Math.Abs(x - 2.5f) < 0.01f, $"on its way: {x}");
            track.PositionAt(0.3f, out x, out _);
            T.Equal(3f, x, "stays at the last known place");
        }

        // A resting enemy is sent rarely; a new orb must not wait for that.
        [Test]
        private static void ANewOrbIsNews()
        {
            var stream = new EnemyStream();
            var e = Enemy(1, 0);
            for (int tick = 0; tick < 40; tick++) stream.KeepDue((ushort)tick, new List<EnemyStateEntry> { e });
            e.HasGoal = true; e.GoalNumber = 1;
            for (int tick = 40; tick < 40 + EnemyStream.RepeatTicks; tick++)
            {
                var due = new List<EnemyStateEntry> { e };
                stream.KeepDue((ushort)tick, due);
                T.Equal(1, due.Count, $"tick {tick}");
            }
        }

        // On a line with jitter two messages can arrive together, and the next one late.
        [Test]
        private static void MessagesThatArriveTogetherDoNotSpeedItUp()
        {
            var e = Enemy(1, 0);
            e.X = 0f;
            var track = new EnemyTrack(0, e, 0f);
            e.X = 0.2f;
            track.Receive(1, e, 0.09f);
            e.X = 0.4f;
            track.Receive(2, e, 0.1f);
            track.PositionAt(0.3f, out float x, out _);
            T.Check(Math.Abs(x - 0.8f) < 0.01f, $"at 4 units a second it is at 0.8 after another 100 ms, not at {x}");
        }

        // leap-strike 2026-12-27_21-55-51, 94.2 s: a frame of 66 ms, then one of 8 ms, and a message in each. The super lancer made 0.96
        // units in one picture, at 17 units a second.
        [Test]
        private static void ALongFrameMakesNoLeaperJump()
        {
            const float speed = 17f, frame = 0.008f;
            foreach (float hitch in new[] { 0.03f, 0.066f, 0.1f })
                for (int begins = 0; begins < 50; begins += 3) // ms after a message
                    foreach (float late in new[] { 0f, 0.15f })
                    {
                        float from = 0.4f + begins / 1000f, before = 0f, worst = 0f, behind = 0f;
                        var e = Enemy(1, 0);
                        e.X = 0f;
                        var track = new EnemyTrack(0, e, 0f);
                        int told = 0;
                        for (float now = frame, sec = frame; now < 1.2f; now += sec)
                        {
                            while ((told + 1) * Tick <= now)
                            {
                                e.X = ++told * Tick * speed;
                                track.Receive((ushort)told, e, now);
                            }
                            track.PositionAt(now - late, out float x, out _);
                            if (now > 0.35f) worst = Math.Max(worst, x - before - 1.5f * speed * sec);
                            T.Check(x >= before - 0.001f, $"never back: {before} {x}");
                            before = x;
                            behind = (now - late - Tick) * speed - x;
                            sec = now < from && now + frame >= from ? hitch + frame : frame;
                        }
                        T.Check(worst < 0.2f, $"{worst} units too far in a picture, frame of {hitch} s {begins} ms after a message, shown {late} s late");
                        T.Check(Math.Abs(behind) < 0.01f * speed, $"caught up again: {behind} units behind");
                    }
        }

        // Half a second of nothing: there is no way to show it all, but afterwards the body must not trail behind.
        [Test]
        private static void AfterAHangABodyIsWhereItBelongs()
        {
            const float speed = 17f;
            var e = Enemy(1, 0);
            e.StateSeq = 5;
            var track = new EnemyTrack(0, e, 0f);
            for (int tick = 1; tick <= 20; tick++)
            {
                e.X = tick * Tick * speed;
                if (tick == 19) { e.StateSeq = 6; e.State = "Lunge"; e.AgeMs = 0; }
                else if (tick == 20) e.AgeMs = 50;
                track.Receive((ushort)tick, e, tick <= 10 ? tick * Tick : 1f);
            }
            track.PositionAt(1f, out float x, out _);
            T.Check(x > 0.85f * speed - 0.01f && x <= 0.95f * speed + 0.01f, $"at once at most a message further behind than usual: {x}");
            T.Check(track.NextState(5, 1f, out var next) && next.Due != null && next.Ready >= 1f && next.Ready <= 1f + 2f * Tick, $"its attack is due at {next.Due}, ready at {next.Ready}");
            track.PositionAt(next.Due!.Value, out x, out _);
            T.Check(Math.Abs(x - 0.95f * speed) < 0.02f, $"it begins where the host's did: {x}");
        }

        // The state of a message that came close after another begins with the body, a blow at once.
        [Test]
        private static void OnlyABlowDoesNotWaitForTheBody()
        {
            foreach (string state in new[] { "Lunge", "Hurt" })
            {
                var e = Enemy(1, 0);
                e.StateSeq = 5;
                var track = new EnemyTrack(0, e, 0f);
                e.X = 1f;
                track.Receive(1, e, 0.098f);
                e.X = 2f; e.StateSeq = 6; e.State = state; e.AgeMs = 0;
                track.Receive(2, e, 0.1f);
                T.Check(track.NextState(5, 0.1f, out var next), "there is news");
                float later = next.Due!.Value - 0.15f;
                T.Check(state == "Hurt" ? Math.Abs(later) < 0.001f : later > 0.02f && later < 0.05f, $"{state} comes {later} s later");
            }
        }

        // The super rogue stood for a second, walked for no time at all and hid: guests were told "it walked, 0 s".
        [Test]
        private static void AStateThatNobodyHeardOfCountsForTheOneBefore()
        {
            var span = new StateSpan();
            void Lasted(float expected, string text) => T.Check(Math.Abs(span.Before - expected) < 0.001f, $"{text}: {span.Before}, not {expected}");
            span.Enter(10f);
            span.Told();
            span.Enter(11f);
            Lasted(1f, "a state that was sent");
            span.Enter(11.02f);
            Lasted(1.02f, "with one that was not sent");
            span.Enter(11.03f);
            Lasted(1.03f, "with two that were not sent");
            span.Told();
            span.Told();
            span.Enter(11.5f);
            Lasted(0.47f, "the next one that was sent stands alone");
        }

        [Test]
        private static void AnOvertakenMessageChangesNothing()
        {
            var e = Enemy(1, 0);
            var track = new EnemyTrack(65535, e, 0f);
            var newer = e; newer.Hp = 10;
            track.Receive(1, newer, 0.1f);
            track.Receive(0, e, 0.15f);
            T.Equal(10, track.Entry.Hp, "hp");
        }

        // An earth lancer struck upwards, went on to walk to the right, and its copy struck to the right.
        [Test]
        private static void HowItLooksBelongsToTheStateItIsIn()
        {
            var strikes = Enemy(1, 0);
            strikes.StateSeq = 255;
            var track = new EnemyTrack(0, strikes, 0f);
            T.Check(track.LooksSoIn(-1) && track.LooksSoIn(255), "a new copy, and one in the same state");
            var turned = strikes; turned.Facing = 0;
            track.Receive(1, turned, 0.05f);
            T.Check(track.LooksSoIn(255), "it turns in its state");
            var walks = strikes; walks.StateSeq = 0; walks.Facing = 3;
            track.Receive(2, walks, 0.1f);
            T.Check(!track.LooksSoIn(255), "the copy still strikes");
            T.Check(track.NextState(255, 0.2f, out var next) && next.Entry.Facing == 3 && track.LooksSoIn(0), "with the walk it turns");
        }

        // A familiar circles its wizard.
        private static EnemyStateEntry Familiar(int id, int tick, byte seq = 7) => new EnemyStateEntry
        {
            Id = (ushort)id, X = 10f + tick * 0.2f, Y = -3f, Facing = 1, Hp = 1, MaxHp = 1, StateSeq = seq, LastedMs = 900,
            AgeMs = EnemyWire.OldState, Target = EnemyWire.NoTarget, State = seq == 7 ? "Follow" : "Attack",
        };

        [Test]
        private static void ACalmOneIsInEveryOtherMessageUntilItsStateChanges()
        {
            var stream = new EnemyStream();
            var calm = new HashSet<int> { 5 };
            int sent = 0;
            for (int tick = 0; tick < 100; tick++)
            {
                var due = new List<EnemyStateEntry> { Familiar(5, tick), Familiar(6, tick) };
                stream.KeepDue((ushort)tick, due, calm);
                T.Check(due.Any(e => e.Id == 6), "one that is not calm is always sent");
                if (due.Any(e => e.Id == 5)) sent++;
            }
            T.Equal(51, sent, "the first message and then every other");
            for (int tick = 100; tick < 102; tick++)
            {
                var due = new List<EnemyStateEntry> { Familiar(5, tick, (byte)(8 + tick % 2)) };
                stream.KeepDue((ushort)tick, due, calm);
                T.Equal(1, due.Count, "its state changed");
            }
        }

        // The most there can be all the time: four wizards with all five familiars each. To each guest.
        [Test]
        private static void TwentyFamiliarsCostLessThanFourKilobytesASecond()
        {
            var stream = new EnemyStream();
            var calm = new HashSet<int>(Enumerable.Range(0x4000, 20));
            int bytes = 0;
            for (int tick = 0; tick < 20; tick++)
            {
                var due = calm.Select(id => Familiar(id, tick)).ToList();
                stream.KeepDue((ushort)tick, due, calm);
                bytes += EnemyWire.WriteState((ushort)tick, due).Sum(m => m.Length);
            }
            T.Check(bytes > 0 && bytes < 4000, $"{bytes} bytes a second");
            Console.WriteLine($"  20 familiars that follow: {bytes} bytes a second to each guest");
        }

        // The last boss threw his cluster and went on 18 ms later, between two messages (EnemyStateSync.ShowedMore).
        [Test]
        private static void ABosssAttackOfOneFrameShowsBeforeTheNextOne()
        {
            var track = new EnemyTrack(1, new EnemyStateEntry { Id = 1, StateSeq = 5, State = "Scythe", AgeMs = 0 }, 0f);
            track.NextState(-1, 0f, out _);
            track.Receive(2, new EnemyStateEntry { Id = 1, StateSeq = 6, State = "Cluster", AgeMs = 18, LastedMs = 700 }, 0.68f);
            track.Receive(2, new EnemyStateEntry { Id = 1, StateSeq = 7, State = "Summon", AgeMs = 20, LastedMs = 18 }, 0.7f);
            T.Check(track.NextState(5, 0.75f, out var next) && next.Entry.State == "Cluster" && !next.Hurried, "the short one comes first, and need not hurry");
            T.Check(track.NextState(6, 0.77f, out next) && next.Entry.State == "Summon" && next.Entry.LastedMs == 18, "then the other");
            T.Check(!track.LeftAtOnce(6), "it ran on the host, so it runs here");
        }

        // A pinata that is hit again right after it got up: the getting up lasted less than a message (EnemyStateSync.ShowsAtOnce).
        [Test]
        private static void APinataHitAgainRightAfterGettingUpShowsBoth()
        {
            var track = new EnemyTrack(1, new EnemyStateEntry { Id = 1, StateSeq = 5, State = "Hurt", X = 3f, AgeMs = 0 }, 0f);
            track.NextState(-1, 0f, out _);
            track.Receive(2, new EnemyStateEntry { Id = 1, StateSeq = 6, State = "Taunt", X = 9f, AgeMs = 20 }, 0.03f, jumps: true);
            track.Receive(2, new EnemyStateEntry { Id = 1, StateSeq = 7, State = "Hurt", X = 9f, AgeMs = 10 }, 0.05f);
            T.Check(track.NextState(5, 0.05f, out var next) && next.Entry.State == "Taunt" && next.Hurried && next.Jumps && next.FromX == 3f && next.Entry.X == 9f,
                "it gets up, from the old place to the new one");
            T.Check(track.NextState(6, 0.05f, out next) && next.Entry.State == "Hurt" && next.Entry.StateSeq == 7, "in the same frame the blow");
        }

        // helpers 2026-12-28_04-43-16: a knight's picture takes 0.749 s and sounds at 0.4 of it. The host's sounded 0.331 s after the attack began.
        [Test]
        private static void ASwingThatABlowEndsHasSoundedIfTheHostsHad()
        {
            const float Length = 0.749f, At = 0.4f, Frame = 1f / 60;
            float Shown(float ran) => Math.Max(0f, ran - Frame) / Length; // the picture begins a frame after the attack
            foreach (float ran in new[] { 0.1f, 0.25f, 0.28f, 0.3f })
            {
                foreach (float ranOnHost in new[] { 0.348f, 0.365f, 0.381f })
                    T.Check(LateAttack.HadSounded(Shown(ran), At, Length, ran, ranOnHost, Frame), $"{ran} here, {ranOnHost} there: the host's had");
                foreach (float ranOnHost in new[] { 0.05f, 0.2f, 0.3f, 0.316f })
                    T.Check(!LateAttack.HadSounded(Shown(ran), At, Length, ran, ranOnHost, Frame), $"{ran} here, {ranOnHost} there: it had not");
            }
            T.Check(!LateAttack.HadSounded(0.45f, At, Length, 0.35f, 0.4f, Frame), "the copy is past it");
            T.Check(!LateAttack.HadSounded(0.1f, At, Length, 0.1f, 0f, Frame), "the host did not say how long");
            T.Check(!LateAttack.HadSounded(0.1f, At, float.PositiveInfinity, 0.1f, 5f, Frame), "a picture that stands still never comes there");
        }

        // spells-chaos 2026-12-28_06-16-24, 20.3 s, and last-shots 07-54-50, 266.9 s: three blows in one frame, the guest heard of the third. The time that
        // it names is that of the attack, not that of the blow before it, so it cannot tell that only a blow came between.
        [Test]
        private static void TheFirstOfSeveralBlowsAtOnceIsHeardOf()
        {
            var span = new StateSpan();
            span.Announced(0f);
            for (int blow = 0; blow < 3; blow++) span.Enter(0.4f);
            T.Check(Math.Abs(span.Before - 0.4f) < 0.001f, $"the third blow says {span.Before} s");

            foreach (bool told in new[] { false, true })
            {
                var e = Enemy(1, 0);
                e.StateSeq = 5; e.State = "Attack"; e.AgeMs = 20;
                var track = new EnemyTrack(0, e, 0f);
                T.Check(track.NextState(-1, 0f, out _), "the attack shows");
                e.LastedMs = 400; e.Choice = true; e.State = "Hurt"; e.AgeMs = 0;
                if (told) { e.StateSeq = 6; track.Receive(8, e, 0.4f); }
                e.StateSeq = 8;
                track.Receive(8, e, 0.4f);
                T.Check(track.NextState(5, 0.4f, out var next) && next.Entry.StateSeq == 8, "the last blow shows, and no other before it");
                T.Check(track.EndOfState(5, next, out var end) == told && end.Entry.Choice, $"first blow told of {told}: what ended the attack is known {told}, and the blow says that it had sounded");
            }
        }

        [Test]
        private static void OnlyABlowThatEndsAnAttackIsToldOfByItself()
        {
            foreach (string state in new[] { "Attack", "NeutralMageDelayAttack" }) T.Check(LateAttack.CanLeaveSomething(false, state), state);
            T.Check(LateAttack.CanLeaveSomething(true, "DiagonalDash"), "a dash");
            foreach (string? state in new[] { "Idle", "Chase", "Hurt", "Frozen", "Dead", null }) T.Check(!LateAttack.CanLeaveSomething(false, state), state ?? "none");
            T.Check(!LateAttack.CanLeaveSomething(true, "Hurt"), "a blow is none itself");
        }

        // memory-floors 2026-12-30_09-12-38, 115.7 s: the run was over 20 ms before the copy began its volley, and 37 ms before it made the ball.
        [Test]
        private static void ACopyStillAimsAtWhoStoodWhenTheHostsDid()
        {
            T.Check(EnemyTrack.StoodThen(0.02f, 0f) && EnemyTrack.StoodThen(0.037f, 0f), "the host's had begun before");
            T.Check(!EnemyTrack.StoodThen(0.11f, 0f), "what the copy shows now came after it");
            T.Check(EnemyTrack.StoodThen(0.11f, 0.05f) && !EnemyTrack.StoodThen(0.16f, 0.05f), "a copy that is later still");
            T.Check(!EnemyTrack.StoodThen(1000f, 0f), "long over");
        }

        // spells-chaos 2026-12-28_07-10-15, 200.9 s: the host's chaos minion stood for one frame between two attacks.
        [Test]
        private static void AMinionStandsBetweenTwoAttacksAlsoIfNobodyToldOfIt()
        {
            T.Check(EnemyTrack.StoodBetween("Attack", 7, "Attack", 9), "attack, stand, attack");
            T.Check(EnemyTrack.StoodBetween("Attack", 255, "FollowParent", 1), "past the last number");
            T.Check(!EnemyTrack.StoodBetween("Attack", 7, "FollowParent", 8) && !EnemyTrack.StoodBetween("Attack", 255, "Attack", 0), "nothing between");
            T.Check(!EnemyTrack.StoodBetween("Attack", 7, "Idle", 9), "it stands now");
            foreach (string end in new[] { "Hurt", "Dead" }) T.Check(!EnemyTrack.StoodBetween("Attack", 7, end, 9), end);
            T.Check(!EnemyTrack.StoodBetween("MoveToEnemy", 7, "Attack", 9), "no attack before");
        }

        // playthrough-loop 2026-12-28_13-56-09 on 588, 1329.6 s: the flame minion flared up on the host only.
        [Test]
        private static void AMinionWalksToAnAttackAlsoIfNobodyToldOfIt()
        {
            T.Check(EnemyTrack.WalkedBetween("Hurt", 7, "Attack", 9) && EnemyTrack.WalkedBetween("Idle", 255, "Attack", 1), "a walk was not told of");
            T.Check(!EnemyTrack.WalkedBetween("MoveToEnemy", 7, "Attack", 8) && !EnemyTrack.WalkedBetween("MoveToEnemy", 7, "Attack", 10), "the copy walked itself");
            T.Check(!EnemyTrack.WalkedBetween("Hurt", 7, "Attack", 8), "nothing between");
            T.Check(EnemyTrack.WalkedToItsFirst("Attack", 2) && EnemyTrack.WalkedToItsFirst("Attack", 3), "a copy that begins with the first attack");
            foreach (byte number in new byte[] { 0, 1, 4, 20 }) T.Check(!EnemyTrack.WalkedToItsFirst("Attack", number), $"attack {number}");
            foreach (string next in new[] { "Hurt", "Dead", "Idle", "MoveToEnemy" }) T.Check(!EnemyTrack.WalkedToItsFirst(next, 2), next + " first");
            foreach (string next in new[] { "Hurt", "Dead", "Idle" }) T.Check(!EnemyTrack.WalkedBetween("Idle", 7, next, 9), next);
        }

        // last-shots-3 2026-12-31_00-50-16, 20.1 s: the test held an enemy's standing back, and its walk and the next attack waited behind it. Only the standing was said to be held.
        [Test]
        private static void ATestThatHoldsACopyNamesAllThatWaits()
        {
            var e = Enemy(1, 0);
            e.StateSeq = 1;
            e.State = "Attack";
            var track = new EnemyTrack(0, e, 0f);
            T.Check(track.NextState(-1, 0f, out _), "the attack shows");
            int said = -1;
            string Names() => string.Join(" ", track.WaitingAfter(said, out said));
            void Hear(int tick, int state, string name)
            {
                e.StateSeq = (byte)state;
                e.State = name;
                track.Receive((ushort)tick, e, tick * Tick);
                track.NextState(1, tick * Tick, out _);
            }
            Hear(1, 2, "Idle");
            T.Equal("Idle", Names(), "the first that waits");
            T.Equal("", Names(), "each is said once");
            Hear(2, 3, "Reposition");
            T.Equal("Reposition", Names(), "what came behind it");
            Hear(3, 4, "Attack");
            T.Equal("Attack", Names(), "and behind that");
            track.NextState(4, 3 * Tick, out _);
            T.Equal("", Names(), "all are over");
            Hear(4, 5, "Idle");
            T.Equal("Idle", Names(), "the next hold");
        }
    }
}
