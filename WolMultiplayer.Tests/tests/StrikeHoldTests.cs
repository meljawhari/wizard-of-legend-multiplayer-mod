// Network/StrikeHold.cs, with the way of the body as a guest shows it (EnemyTrack).
using System;
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StrikeHoldTests
    {
        private const float Frame = 1f / 60f;

        // One attack on two screens, 60 pictures a second, a message every third. place: where the host's body is, by seconds since it let off. late: so much later the copy lets off.
        // Returns where the copy stood as it did, and the furthest that it was from there before the host's body set off.
        private static float LetsOffAt(Func<float, float> place, float late, float slow, out float astray, out bool held, float phase = 0f, bool told = true)
        {
            const int Off = 60; // the host's frame
            var clock = new StreamClock();
            var watch = new LetOffWatch();
            var hold = new StrikeHold();
            EnemyTrack? track = null;
            float shown = place(-1f), game = 0f, windUp = 0f;
            astray = 0f;
            held = false;
            for (int i = 0; i < 240; i++)
            {
                float now = i * Frame, since = (i - Off) * Frame;
                ushort ms = (ushort)(1000 + now * 1000f);
                bool isOff = i >= Off;
                game += isOff ? Frame * slow : Frame;
                // The body is moved in the frame after the one in which it let off.
                if (watch.Look(isOff ? -1 : 0, 7, place(since - Frame), 0f, out var word) && told)
                {
                    word.At = ms;
                    hold.Hear(LetOff.Read(word.Write()));
                }
                if ((i + (int)phase) % 3 == 0)
                {
                    clock.Hear(ms, now);
                    var entry = new EnemyStateEntry { Id = 1, State = "Attack", StateSeq = 7, X = place(since - Frame), Hp = 1, MaxHp = 1 };
                    if (track == null) track = new EnemyTrack((ushort)i, entry, now);
                    else track.Receive((ushort)(i / 3), entry, now, hostSec: clock.HostSec);
                }
                if (track == null) continue;
                // The copy winds up in the game's time, and would let off with the picture of the host's if it were not late.
                float ago = track.ShownAgo(clock.At((ushort)(1000 + Off * Frame * 1000f)), now) ?? -1f;
                windUp = ago <= 0f ? 0f : windUp + Frame * slow;
                if (ago > 0f && windUp >= late) return shown;
                track.PositionAt(now, out float x, out float y);
                if (hold.Find(7, 0, out var told2) && hold.Stays(told2, track.ShownAgo(clock.At(told2.At), now) ?? -1f, shown, 0f, x, y, game)) x = told2.X;
                held |= hold.Holds;
                shown = x;
                if (ago <= 0f) astray = Math.Max(astray, Math.Abs(x - place(-1f)));
            }
            throw new Exception("it never let off");
        }

        private static Func<float, float> Dash(float speed, float length) => since => since <= 0f ? 0f : Math.Min(length, speed * since);

        // own-kicks 2026-12-29_17-11-39: the copy "stayed", 0.74 units from there. The first message of the dash was slower than a dash.
        [Test]
        private static void TheCopyLetsOffFromWhereTheHostsStood()
        {
            for (int phase = 0; phase < 3; phase++)
            {
                float at = LetsOffAt(Dash(36f, 5.9f), 0.12f, 1f, out float astray, out bool held, phase);
                T.Check(Math.Abs(at) < 0.01f && held, $"the frost knight's bash, phase {phase}: {at}");
                T.Check(astray < 0.01f, $"nor does it set off before the host's: {astray}");
                T.Check(LetsOffAt(Dash(36f, 5.9f), 0.12f, 1f, out _, out _, phase, told: false) > 2f, "without the host's word it goes along");
            }
        }

        // The fire boss dashes three times in one attack. With one number for all of them the word about the first held the copy again before the second (own-kicks 2026-12-29_18-36-37, 53.5 s).
        [Test]
        private static void TheWordOfOnePartHoldsNoOther()
        {
            var hold = new StrikeHold();
            hold.Hear(new LetOff { State = 7, Part = 0, X = 0f, Y = 38f });
            T.Check(hold.Find(7, 0, out _), "the first dash");
            T.Check(!hold.Find(7, 1, out _), "the second");
        }

        // A step with 11 units a second between two messages. By its speed no copy could tell it from a push.
        [Test]
        private static void ASlowStepCountsToo()
        {
            float at = LetsOffAt(Dash(11f, 1.6f), 0.12f, 1f, out _, out bool held);
            T.Check(Math.Abs(at) < 0.01f && held, $"the last boss's air slash: {at}");
        }

        // spells-water 2026-12-29_15-21-12, 240.7 s: a water minion's shot threw it back on the host 1.75 units, right before slow motion. The copy was 35 ms short of its own shot, and that
        // came 0.64 s later. In the game's time it is no more than those 35 ms.
        [Test]
        private static void InSlowMotionItStaysUntilItsShot() =>
            T.Check(Math.Abs(LetsOffAt(Dash(22f, 1.75f), 0.035f, 0.055f, out _, out _)) < 0.01f, "it shoots from where it stood");

        // A body that walks as it lets off, as the last boss does between two of his slashes, goes along until then and not back.
        [Test]
        private static void OneThatMovesGoesAlongUntilThen()
        {
            Func<float, float> walks = since => 10f * (since + 1f) + (since <= 0f ? 0f : 10f * since);
            float at = LetsOffAt(walks, 0.12f, 1f, out _, out _);
            T.Check(Math.Abs(at - walks(-Frame)) < 0.35f, $"let off at {at}, the host's at {walks(-Frame)}");
        }

        [Test]
        private static void OnlyThePartThatComesNext()
        {
            var hold = new StrikeHold();
            hold.Hear(new LetOff { State = 7, Part = 0, X = 1f });
            hold.Hear(new LetOff { State = 7, Part = 1, X = 2f });
            T.Check(hold.Find(7, 1, out var word) && word.X == 2f && hold.Find(7, 0, out word) && word.X == 1f, "each has its own place");
            T.Check(!hold.Find(8, 0, out _) && !hold.Find(7, -1, out _) && !hold.Find(7, 2, out _), "not another attack, nor one that has let off, nor a part that the host has not");
            for (byte part = 2; part < 9; part++) hold.Hear(new LetOff { State = 7, Part = part });
            T.Check(!hold.Find(7, 1, out _) && hold.Find(7, 8, out _), "the oldest go");
        }

        // The numbers of states begin anew after 256, and an enemy may dash only once in that time.
        [Test]
        private static void AWordOfLongAgoIsForgotten()
        {
            var hold = new StrikeHold();
            hold.Hear(new LetOff { State = 7, Part = 0, X = 1f });
            hold.Hear(new LetOff { State = 9, Part = LetOff.Begins, X = 2f });
            T.Check(hold.Find(7, 0, out _) && hold.Find(8, -1, out var word) && word.X == 2f, "both are still to come or going on");
            T.Check(!hold.Find(7, 0, out _), "the first is over");
            hold.Find(10, -1, out _);
            for (int state = 11; state < 256 + 8; state++) hold.Find((byte)state, -1, out _);
            T.Check(!hold.Find(8, -1, out _) && !hold.Began(9, out _), "nor does it come back with the same number");
        }

        // own-kicks 2026-12-29_17-11-39, 21.6 s: the wind rogue dashes as its state begins. Its copy was drawn 0.3 units on its way by then, and reckoned a shorter dash.
        [Test]
        private static void ADashBeginsWhereTheHostsDid()
        {
            var hold = new StrikeHold();
            var word = LetOff.Read(new LetOff { Enemy = 1, State = 8, Part = LetOff.Begins, X = 0f, Y = 38f }.Write());
            hold.Hear(word);
            T.Check(hold.Find(7, -1, out var told) && told.Y == 38f, "heard of in the state before");
            T.Check(hold.Stays(told, -0.03f, 0f, 38f, 0f, 37.7f, 1f), "it does not set off before it dashes");
            T.Check(hold.Stays(told, 0.02f, 0f, 38f, 0f, 37.2f, 1.05f) && !hold.Holds, "nor while its state waits for the next frame; for own-kicks that is no strike");
            T.Check(hold.Began(8, out told) && told.Y == 38f && !hold.Began(9, out _), "it begins there");
            T.Check(!hold.Find(8, -1, out _), "and goes along from then on");
        }

        // attack-meets-2 2026-12-31_02-32-32, 30.8 s: the air boss stood just out of reach, was in reach after one step, and the copy began at that new place.
        [Test]
        private static void TheFirstStepOfOneThatRunsUpIsTakenWhereTheHostsStood()
        {
            var hold = new StrikeHold();
            hold.Hear(new LetOff { State = 8, Part = LetOff.Begins, X = 7f });
            T.Check(hold.StepsFrom(8, stepped: false, asks: true, out var stood) && stood.X == 7f, "from there he is out of reach and bursts off");
            T.Check(!hold.StepsFrom(8, stepped: true, asks: true, out _), "every later step where the copy is");
            T.Check(!hold.StepsFrom(8, stepped: false, asks: false, out _), "nor one that does not ask");
            T.Check(!hold.StepsFrom(9, stepped: false, asks: true, out _), "nor by the word of another attack");
            T.Check(StrikeHold.RanUp(1.43f, -1.44f) && StrikeHold.RanUp(0.2f, 0f), "he ran before he stopped");
            T.Check(!StrikeHold.RanUp(0f, 0f) && !StrikeHold.RanUp(0.02f, -0.02f), "he was in reach at once, and so is the copy");
        }

        [Test]
        private static void ItDoesNotStayForGood()
        {
            var hold = new StrikeHold();
            var word = new LetOff { State = 7 };
            hold.Hear(word);
            T.Check(hold.Stays(word, 0f, 0f, 0f, 0f, 0f, 1f) && !hold.Holds, "it stands where the host's does");
            T.Check(hold.Stays(word, 0.2f, 0f, 0f, 3f, 0f, 1f + StrikeHold.LongestSec - 0.01f) && hold.Holds, "still");
            T.Check(!hold.Stays(word, 0.3f, 0f, 0f, 3f, 0f, 1f + StrikeHold.LongestSec + 0.01f) && !hold.Holds, "long enough");
            T.Check(!hold.Stays(word, -0.2f, 0f, 0f, 0f, 0f, 1f), "long before it the host's place counts");
            T.Check(!hold.Stays(word, -0.02f, 2f, 0f, 2f, 0f, 1f), "one that is still on its way there does not leap");
        }

        [Test]
        private static void TheHostNamesEachPart()
        {
            var watch = new LetOffWatch();
            T.Check(!watch.Look(-1, 6, 1f, 0f, out _) && !watch.Look(0, 7, 2f, 0f, out _) && !watch.Look(0, 7, 3f, 0f, out _), "it winds up");
            T.Check(watch.Look(1, 7, 4f, 0f, out var word) && word.Part == 0 && word.State == 7 && word.X == 3f, "the place of the frame before: the body may have been moved since");
            T.Check(watch.Look(-1, 7, 5f, 0f, out word) && word.Part == 1 && word.X == 4f, "the last part");
            T.Check(!watch.Look(-1, 8, 5f, 0f, out _), "nothing any more");
            watch.Look(0, 9, 6f, 0f, out _);
            T.Check(watch.Look(0, 10, 7f, 0f, out word) && word.State == 9, "the same attack again at once");
        }

        // It is for any state, by its way and not by its name. The code that asks for it is read.
        [Test]
        private static void TheGameAsksForWhateverBeginsOnAFastWay()
        {
            if (!(SuiteTests.Root() is string root)) return;
            string code = File.ReadAllText(Path.Combine(root, "WolMultiplayer", "Network", "EnemyStateSync.cs"));
            T.Check(code.Contains("else if (!isPut && BeginsOnTheWay(netId, fsm.GetState(target))) TellLetOff("), "the host tells it");
            T.Check(code.Contains("else if (!news.Jumps && netId.Strike.Began(entry.StateSeq, "), "and the copy begins there, whatever the state is called");
            T.Check(code.Contains("netId.SentAt.Told(told.X, told.Y);"), "by what the messages told");
            T.Check(code.Contains("!StrikeHold.FliesOn(netId.Entity.fsm.currentStateName, next.name, LeapStrike.IsInTheAir(netId.Entity))"), "and not of a blow in a leap or a throw");
            int dies = code.IndexOf("if (told) PutBody(netId, diedAt);", StringComparison.Ordinal);
            T.Check(dies > 0 && code.IndexOf("Apply(netId, DeadStateName);", dies, StringComparison.Ordinal) < code.IndexOf("PutBody(netId, from);", dies, StringComparison.Ordinal),
                "a death shows where the host's was, and the body glides there from where it is");
            int ends = code.IndexOf("WizardHelpers.End(entity);", dies, StringComparison.Ordinal);
            T.Check(ends > 0 && ends < code.IndexOf("Apply(netId, DeadStateName);", dies, StringComparison.Ordinal), "and a fire, earth or wind minion, which bursts as it is told to go, does so there too");
        }

        // States and deaths of enemies are shown in stage 620, and messages handed out at 650. The word of where one died came after its death, if both came in one frame
        // (spells-versus-water-host 2027-01-01_22-33-27, 211.7 s).
        [Test]
        private static void WhatTheStatesOfEnemiesAskForIsThereBeforeThem()
        {
            if (!(SuiteTests.Root() is string root)) return;
            var later = new System.Collections.Generic.Dictionary<string, string> { { "BodyLiesAt", "about a body whose death must have been shown" } };
            int ahead = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(root, "WolMultiplayer"), "*.cs", SearchOption.AllDirectories))
                foreach (string line in File.ReadAllLines(file))
                {
                    if (!line.Contains("NetManager.Handle") || !line.Contains("=> EnemyStateSync.")) continue;
                    string method = line.Substring(line.IndexOf("=> EnemyStateSync.", StringComparison.Ordinal) + 18).Split('(')[0];
                    if (line.Contains("HandleAhead(")) ahead++;
                    else T.Check(later.ContainsKey(method), $"{Path.GetFileName(file)}: {method} hears of it only after the states and deaths of that frame. HandleAhead, or say why here");
                }
            T.Check(ahead > 0, "the word of LetOff is there first");
        }

        // The last boss dashes with 40 units a second and is hit on his way: the copy hears of it at once, and its body is a message or more behind (playthrough-rush 2026-12-29_02-10-51,
        // 456.2 s: 1.7 units). It stops where the host's did and does not go back. Returns the way between them as the blow shows, and the furthest after that.
        private static float StoppedApart(bool told, int phase, out float after, int longFrame = 0)
        {
            const int Off = 60, Hit = 66;
            Func<int, float> host = i => 40f * Frame * Math.Max(0, Math.Min(i, Hit) - Off);
            var clock = new StreamClock();
            var hold = new StrikeHold();
            var sent = new SentPlaces();
            EnemyTrack? track = null;
            float at = -1f;
            after = 0f;
            for (int i = 0; i < 120; i++)
            {
                float now = i * Frame;
                ushort ms = (ushort)(1000 + now * 1000f);
                if (i == Hit)
                {
                    T.Check(sent.IsOnTheWay(host(i), 0f), "he is on a fast way");
                    if (told) hold.Hear(new LetOff { Enemy = 1, State = 8, Part = LetOff.Begins, X = host(i), At = ms });
                }
                bool inTheFrame = i > Hit && i < Hit + longFrame; // the host's, in which the blow came: it sends nothing
                if ((i + phase) % 3 == 0 && !inTheFrame || longFrame > 0 && i == Hit + longFrame)
                {
                    clock.Hear(ms, now);
                    var entry = new EnemyStateEntry { Id = 1, State = i >= Hit ? "Hurt" : "Dash", StateSeq = (byte)(i >= Hit ? 8 : 7), X = host(i), Hp = 1, MaxHp = 1 };
                    if (track == null) track = new EnemyTrack((ushort)i, entry, now);
                    else track.Receive((ushort)i, entry, now, hostSec: clock.HostSec);
                    sent.Told(entry.X, entry.Y);
                }
                if (track == null) continue;
                track.PositionAt(now, out float x, out float y);
                if (i < Hit || track.Entry.StateSeq != 8) continue;
                if (hold.Began(8, out var word))
                {
                    if (at < 0f) x = word.X; // TakeState puts it there
                    else track.FromTheStop(word, clock.At(word.At), now, ref x, ref y);
                }
                float apart = Math.Abs(x - host(i));
                if (at < 0f) at = apart;
                else after = Math.Max(after, apart);
            }
            return at;
        }

        [Test]
        private static void ABossThatIsStoppedInADashStopsWhereTheHostsDid()
        {
            for (int phase = 0; phase < 3; phase++)
            {
                T.Check(StoppedApart(false, phase, out _) > 0.6f, "without the word he stops short of it, " + phase);
                T.Check(StoppedApart(true, phase, out float after) < 0.01f, "with it there, " + phase);
                T.Check(after < 0.1f, $"and does not go back: {after}, {phase}");
            }
        }

        // attack-meets-4 2026-12-30_09-47-40, 26.7 s: the host's frame of 66 ms met the blow, so the next message came later than one interval. The boss went back by 0.67 units.
        [Test]
        private static void ALongFrameOfTheHostTakesNobodyBackIntoHisDash()
        {
            foreach (int frames in new[] { 4, 5, 7, 12 })
                for (int phase = 0; phase < 3; phase++)
                {
                    float at = StoppedApart(true, phase, out float after, frames);
                    T.Check(at < 0.01f && after < 0.1f, $"{frames} frames without a message: {at} at the blow, then {after}, {phase}");
                }
        }

        // A lancer that is hit in its leap flies on to its goal, 19 units a second (leap-strike 2026-12-30_07-18-28). With the place of the blow the copy jumped there, and stood.
        [Test]
        private static void ABlowStopsNoLeap()
        {
            T.Check(StrikeHold.FliesOn("Leap", "Hurt", true) && StrikeHold.FliesOn("Leap", "Frozen", true), "it flies on, and no place is told");
            T.Check(!StrikeHold.FliesOn("Dash", "Hurt", false) && !StrikeHold.FliesOn(null, "Hurt", false), "a dash ends with the blow");
            T.Check(!StrikeHold.FliesOn("Leap", "Dead", true) && !StrikeHold.FliesOn("Hurt", "Dead", false), "the effects of a death need its place, and the body glides");
            T.Check(!StrikeHold.FliesOn("Leap", "Idle", true) && !StrikeHold.FliesOn("Hurt", "Idle", false), "no blow");
            for (int phase = 0; phase < 3; phase++)
            {
                T.Check(FurthestStep(true, phase) > 1f, "told, it jumps, " + phase);
                float step = FurthestStep(!StrikeHold.FliesOn("Leap", "Hurt", true), phase);
                T.Check(step < 1.5f * LeapSpeed * Frame, $"it flies on evenly: {step}, {phase}");
            }
        }

        private const float LeapSpeed = 19f;

        // The furthest that the copy goes in one picture. Its leap began one message late, so its body is shown that much later (EnemyNetId.ShownLate).
        private static float FurthestStep(bool told, int phase)
        {
            const int Off = 60, Hit = 78, Lands = 88;
            const float Late = 0.05f;
            Func<int, float> host = i => LeapSpeed * Frame * Math.Max(0, Math.Min(i, Lands) - Off);
            var clock = new StreamClock();
            var hold = new StrikeHold();
            EnemyTrack? track = null;
            float before = 0f, furthest = 0f;
            for (int i = 0; i < 140; i++)
            {
                float now = i * Frame;
                ushort ms = (ushort)(1000 + now * 1000f);
                if (i == Hit && told) hold.Hear(new LetOff { Enemy = 1, State = 8, Part = LetOff.Begins, X = host(i), At = ms });
                if ((i + phase) % 3 == 0)
                {
                    clock.Hear(ms, now);
                    var entry = new EnemyStateEntry { Id = 1, State = i >= Hit ? "Hurt" : "Leap", StateSeq = (byte)(i >= Hit ? 8 : 7), X = host(i), Hp = 1, MaxHp = 1 };
                    if (track == null) track = new EnemyTrack((ushort)i, entry, now);
                    else track.Receive((ushort)i, entry, now, hostSec: clock.HostSec);
                }
                if (track == null) continue;
                track.PositionAt(now - Late, out float x, out float y);
                if (i >= Hit && track.Entry.StateSeq == 8 && hold.Began(8, out var word)) track.FromTheStop(word, clock.At(word.At), now - Late, ref x, ref y);
                furthest = Math.Max(furthest, Math.Abs(x - before));
                before = x;
            }
            return furthest;
        }

        // Two blows 0.12 s apart: the second meets a body that the first still throws.
        [Test]
        private static void ASecondBlowStopsNoThrow()
        {
            const float Speed = 20f;
            for (int phase = 0; phase < 3; phase++)
            {
                T.Check(TwoBlows(0f, Speed, true, phase, out float told, out _) && told > 0.5f, $"told, the copy jumps: {told}, {phase}");
                TwoBlows(0f, Speed, !StrikeHold.FliesOn("Hurt", "Hurt", false), phase, out float furthest, out int stood);
                T.Check(furthest <= Speed * Frame && stood == 0, $"it goes on evenly: {furthest}, stood for {stood} pictures, {phase}");
            }
        }

        // The first blow ends a dash of 40 units a second, and the second comes at once. It has no place of its own, and the copy keeps that of the first.
        [Test]
        private static void ASecondBlowTakesNobodyBackIntoHisDash()
        {
            for (int phase = 0; phase < 3; phase++)
            {
                TwoBlows(40f, 0f, false, phase, out _, out _, out float back);
                T.Check(back < 0.1f, $"it goes back by {back}, {phase}");
            }
            var stop = new StopWord();
            T.Check(!stop.Again(8, 1f, out _), "none yet");
            stop.Told(new LetOff { Enemy = 5, State = 8, Part = LetOff.Begins, X = 2f, At = 77 }, 1f);
            T.Check(stop.Again(9, 1.03f, out var second) && second.State == 9 && second.Enemy == 5 && second.X == 2f && second.At == 77 && second.Part == LetOff.Begins,
                "both before one message: the guest hears only of the second, and it says the place and the time of the first");
            T.Check(!stop.Again(9, 1.06f, out _), "the guests have had the first");
            var hold = new StrikeHold();
            hold.Hear(new LetOff { State = 255, Part = LetOff.Begins, X = 3f });
            T.Check(hold.StoppedAt(255, out _) && hold.StoppedAt(255, out _) && hold.StoppedAt(0, out var word) && word.X == 3f && hold.StoppedAt(1, out _), "for every blow of a chain");
            T.Check(!hold.StoppedAt(4, out _) && !hold.StoppedAt(5, out _), "a later one has nothing to do with it");
        }

        private static bool TwoBlows(float dash, float thrown, bool told, int phase, out float furthest, out int stood) => TwoBlows(dash, thrown, told, phase, out furthest, out stood, out _);

        // Returns whether the host is asked for the place of the second blow. The first one's is always told, if the body was on a fast way. The furthest step from the second blow on, in how
        // many pictures the copy stood within the throw, and how far it went back since the first.
        private static bool TwoBlows(float dash, float thrown, bool told, int phase, out float furthest, out int stood, out float back)
        {
            const int Off = 54, First = 60, Second = 64, SecondOfAThrow = 67, End = 78;
            float late = dash > 0f ? 0.15f : 0f; // a boss is shown that late when his attack was (EnemyNetId.ShownLate)
            int second = dash > 0f ? Second : SecondOfAThrow;
            var host = new float[120];
            float speed = 0f;
            for (int i = 1; i < host.Length; i++)
            {
                if (i == Off) speed = dash;
                if (i == First || i == second) speed = thrown;
                host[i] = host[i - 1] + speed * Frame;
                if (i >= First) speed *= 0.9f;
            }
            var clock = new StreamClock();
            var hold = new StrikeHold();
            var sent = new SentPlaces();
            EnemyTrack? track = null;
            float before = 0f, most = 0f;
            bool onTheWay = false;
            furthest = back = 0f;
            stood = 0;
            for (int i = 0; i < host.Length; i++)
            {
                float now = i * Frame;
                ushort ms = (ushort)(1000 + now * 1000f);
                byte state = (byte)(i >= second ? 9 : i >= First ? 8 : 7);
                if (i == second) onTheWay = sent.IsOnTheWay(host[i], 0f);
                if (sent.IsOnTheWay(host[i], 0f) && (i == First || i == second && told)) hold.Hear(new LetOff { Enemy = 1, State = state, Part = LetOff.Begins, X = host[i], At = ms });
                if ((i + phase) % 3 == 0)
                {
                    clock.Hear(ms, now);
                    var entry = new EnemyStateEntry { Id = 1, State = i >= First ? "Hurt" : "Dash", StateSeq = state, X = host[i], Hp = 1, MaxHp = 1 };
                    if (track == null) track = new EnemyTrack((ushort)i, entry, now);
                    else track.Receive((ushort)i, entry, now, hostSec: clock.HostSec);
                    sent.Told(entry.X, entry.Y);
                }
                if (track == null) continue;
                track.PositionAt(now - late, out float x, out float y);
                bool hit = track.Entry.StateSeq >= 8;
                if (hit && hold.StoppedAt(track.Entry.StateSeq, out var word)) track.FromTheStop(word, clock.At(word.At), now - late, ref x, ref y);
                if (hit)
                {
                    most = Math.Max(most, x);
                    back = Math.Max(back, most - x);
                }
                if (i >= second) furthest = Math.Max(furthest, Math.Abs(x - before));
                if (i > second && i < End && Math.Abs(x - before) < 0.01f) stood++;
                before = x;
            }
            return onTheWay;
        }

        [Test]
        private static void OnlyAFastWayIsTold()
        {
            var sent = new SentPlaces();
            T.Check(!sent.IsOnTheWay(50f, 0f), "nothing was told yet: a new one");
            sent.Told(0f, 0f);
            T.Check(!sent.IsOnTheWay(0.7f, 0f), "one message, a walk");
            sent.Told(0.35f, 0f);
            T.Check(!sent.IsOnTheWay(0.7f, 0f), "7 units a second");
            T.Check(sent.IsOnTheWay(2.5f, 0f), "50 units a second");
            sent.Told(2.5f, 0f);
            T.Check(sent.IsOnTheWay(2.5f, 0f), "it has just come to rest: a guest draws it on its way still");
            sent.Told(2.5f, 0f);
            T.Check(!sent.IsOnTheWay(2.5f, 0f), "and now no more");
        }

        // helpers-1 2027-01-02_00-49-44: a minion carried against a wall died 0.32 units from its last message but one, and burst that far beside.
        [Test]
        private static void TheBurstOfAMinionIsToldFromANearerPlace()
        {
            var sent = new SentPlaces();
            sent.Told(0f, 0f);
            sent.Told(0.2f, 0f);
            T.Check(!sent.IsOnTheWay(0.32f, 0f), "no fast way: a blow or another state has nothing to tell");
            T.Check(sent.IsOnTheWay(0.32f, 0f, SentPlaces.FarForABurst), "but a burst would be seen beside");
            T.Check(!sent.IsOnTheWay(0.15f, 0f, SentPlaces.FarForABurst), "one that all but stands tells nothing");
            if (!(SuiteTests.Root() is string root)) return;
            T.Check(File.ReadAllText(Path.Combine(root, "WolMultiplayer", "Network", "EnemyStateSync.cs")).Contains("next?.name == DeadStateName && netId.Entity is BasicMinion ? SentPlaces.FarForABurst : SentPlaces.Far"), "only the death of a minion");
        }

        // The same with a body that is about to be moved off: a long frame of the host lies before that, and the straight way sets off with the message before it.
        [Test]
        private static void ABodyStaysHoweverLongTheHostsFrameWas()
        {
            var track = new EnemyTrack(1, new EnemyStateEntry { Id = 1, State = "Attack", StateSeq = 7, X = 3f }, 1f);
            track.Receive(2, new EnemyStateEntry { Id = 1, State = "Attack", StateSeq = 7, X = 3.1f }, 1.05f, hostSec: 5.05);
            track.Receive(3, new EnemyStateEntry { Id = 1, State = "Attack", StateSeq = 7, X = 8f }, 1.17f, hostSec: 5.17);
            var word = new LetOff { State = 7, Part = 0, X = 3.1f };
            T.Check(Math.Abs(track.DrawnBefore(5.14) - 0.09f) < 0.001f && Math.Abs(track.DrawnBefore(5.05)) < 0.001f, $"since the message before: {track.DrawnBefore(5.14)}");
            var hold = new StrikeHold();
            T.Check(!hold.Stays(word, -0.08f, 3.1f, 0f, 3.5f, 0f, 1f), "with one interval alone it sets off");
            T.Check(hold.Stays(word, -0.08f, 3.1f, 0f, 3.5f, 0f, 1f, track.DrawnBefore(5.14)), "it stays");
            T.Check(!hold.Stays(word, -0.08f, 1f, 0f, 1.2f, 0f, 1f, track.DrawnBefore(5.14)), "it is not there yet");
        }

        // It stays until the body is due there, and is on the way of the stream again with the first message that knows of the blow.
        [Test]
        private static void TheWayOfTheStreamCountsAgainWithTheFirstMessageAfterAStop()
        {
            var stop = new LetOff { State = 8, Part = LetOff.Begins, X = 10f };
            var track = new EnemyTrack(1, new EnemyStateEntry { Id = 1, State = "Dash", StateSeq = 7, X = 0f }, 1f);
            float At(float now, double stoppedAt)
            {
                track.PositionAt(now, out float x, out float y);
                track.FromTheStop(stop, stoppedAt, now, ref x, ref y);
                return x;
            }
            track.Receive(2, new EnemyStateEntry { Id = 1, State = "Dash", StateSeq = 7, X = 4f }, 1.05f, hostSec: 5.05);
            track.Receive(4, new EnemyStateEntry { Id = 1, State = "Hurt", StateSeq = 8, X = 12f }, 1.15f, hostSec: 5.15);
            float InShown(float shown) => At(shown + EnemyTrack.SendInterval, 5.07);
            T.Check(Math.Abs(InShown(1.06f) - 10f) < 0.01f, "not due there yet: it stays");
            T.Check(Math.Abs(InShown(1.11f) - 11f) < 0.05f, $"half of the time: half of what the body slid after the blow, {InShown(1.11f)}");
            T.Check(Math.Abs(InShown(1.15f) - 12f) < 0.01f, "with the message it is where the stream has it");
            track.PositionAt(1.16f, out float way, out _);
            T.Check(At(1.16f, 5.6) == way, "a word of a time far ahead does not hold it");
        }

        // own-kicks 2026-12-30_10-19-59: a touch ended the fire boss's attack after his first dash. The host told that the second had begun where he was then, 7.26 units on, and the copy leapt
        // back there from 8.27.
        [Test]
        private static void APartThatNeverComesIsNotToldAsLetOff()
        {
            var watch = new LetOffWatch();
            T.Check(!watch.Look(0, 4, 0f, 0f, out _), "it winds up");
            T.Check(watch.Look(-1, 4, 0.6f, 0f, out var first) && first.Part == 0 && first.X == 0f, "the first dash, from where he stood");
            T.Check(!watch.Look(1, 4, 7.26f, 0f, out _), "it is over, the second is to come");
            T.Check(!watch.Look(LetOffWatch.Dropped, 4, 7.4f, 0f, out _), "a touch: it never comes");
            T.Check(!watch.Look(LetOffWatch.Dropped, 4, 8.5f, 0f, out _) && !watch.Look(-1, 5, 9f, 0f, out _), "nor later, nor as the state is over");
            watch.Look(1, 6, 0f, 0f, out _);
            T.Check(watch.Look(-1, 6, 1f, 0f, out var second) && second.Part == 1, "one that comes is told as ever");
            var hold = new StrikeHold();
            hold.Hear(first);
            T.Check(!hold.Find(4, 1, out _) && !hold.Find(4, LetOffWatch.Dropped, out _), "so the copy has no place to go back to");
        }

        // The rule above gets its times and parts from the caller. That one needs the game: so its code is read.
        [Test]
        private static void TheGameAsksForAllOwnKicks()
        {
            if (!(SuiteTests.Root() is string root)) return;
            string code = File.ReadAllText(Path.Combine(root, "WolMultiplayer", "Network", "EnemyStateSync.cs"));
            T.Check(code.Contains("netId.Strike.Find(netId.AppliedSeq, OwnKicks.NextOf(netId.Entity), ") && code.Contains("netId.LetsOff.Look(OwnKicks.NextOf(netId.Entity), "),
                "for all attacks of OwnKicks on both sides; which those are: tools/PatchCheck/Kicking.cs");
            T.Check(code.Contains("shown.x, shown.y, x, y, Time.time, b.DrawnBefore(_clock.At(word.At)))"), "the game's time, not the real one");
            T.Check(code.Contains("if (ReckonsFromHere(fsm.GetState(target))) TellLetOff(") && code.Contains("ReckonsFromHere(state) && netId.Strike.Began(entry.StateSeq, "), "a dash from where the host's stood");
            T.Check(System.Text.RegularExpressions.Regex.IsMatch(code, @"bool ReckonsFromHere\(IState state\) => [^;]*FinalBoss\.FinalBossDashState"), "the last boss's dash is no Enemy.DashState");
            T.Check(System.Text.RegularExpressions.Regex.IsMatch(code, @"bool Teleports\(IState\? state\) => [^;]*FinalBoss\.FinalBossIntroState"), "he gets up elsewhere");
        }
    }
}
