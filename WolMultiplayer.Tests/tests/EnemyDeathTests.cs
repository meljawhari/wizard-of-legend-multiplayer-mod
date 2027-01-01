using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class EnemyDeathTests
    {
        // attack-meets-1 2026-12-29_21-45-21, 164.1 s: the cyclops was hit in the frame in which its beam came out. The copy's beam stood there for 72 ms and hummed.
        [Test]
        private static void ABeamThatNeverHummedEndsAsItComesOut()
        {
            // A relic's familiar: it winds up on every screen if the host's did, and its flight goes by the time.
            T.Check(LateAttack.ChargeSteps(began: false, woundUp: true, showedLine: false) == 0, "a clock that never ran counts as over: the host's was not close enough");
            T.Check(LateAttack.ChargeSteps(true, false, false) == LateAttack.WindsUp && LateAttack.ChargeSteps(true, true, true) == 0, "only the wind-up counts as a step");
            T.Check(LateAttack.ComesFirst(0, LateAttack.ChargeSteps(true, false, false), 0.1f) && !LateAttack.ComesFirst(1, LateAttack.ChargeSteps(true, false, false), 0f), "it waits for the wind-up, and no longer");
            T.Check(LateAttack.ComesFirst(1, LateAttack.ChargeSteps(true, false, true), 0.1f) && !LateAttack.ComesFirst(2, LateAttack.ChargeSteps(true, false, true), 0f), "the line of the host's had been seen: the copy goes once its own has been");
            T.Check(LateAttack.HadOnlyItsBeginning(true, 0, 1), "the host's never hummed, and the copy's is out");
            T.Check(!LateAttack.HadOnlyItsBeginning(false, 0, 1), "the copy's has to come out first");
            T.Check(!LateAttack.HadOnlyItsBeginning(true, 1, 1), "the host's hummed: the copy's has to");
            T.Check(!LateAttack.HadOnlyItsBeginning(true, null, 1), "nothing has been heard of its end");
        }

        [Test]
        private static void EveryWizardAndNobodyCanBeTheKiller()
        {
            for (byte slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                var back = EnemyDeath.Read(new EnemyDeath { Id = 0xFFFF, Killed = true, Element = 9, Killer = slot, Arcana = "Bolt" }.Write());
                T.Check(back.Id == 0xFFFF && back.Killed && !back.Vanished && !back.Struck && !back.LetOff && back.Element == 9
                        && back.Killer == slot && back.Arcana == "Bolt", $"slot {slot} came back as {back.Killer}, {back.Arcana}");
            }
            var alone = EnemyDeath.Read(new EnemyDeath { Id = 7, Vanished = true, Struck = true, LetOff = true }.Write());
            T.Check(alone.Id == 7 && !alone.Killed && alone.Vanished && alone.Struck && alone.LetOff && alone.Killer == null && alone.Arcana == null,
                "by nobody");
        }

        // spells-fire 2026-12-27_17-07-09: a flame seeker's burst stood 0.97 units beside the host's. The game puts it half a unit behind the
        // way that the seeker flies, and the guest's copy had passed its target and flew back.
        [Test]
        private static void ASeekerGoesOffWhereTheHostsDidAndFliesTheSameWay()
        {
            foreach (var way in new[] { new[] { 1f, 0f }, new[] { -1f, 0f }, new[] { 0.6f, -0.8f }, new[] { 0f, 0f } })
            {
                var back = EnemyDeath.Read(new EnemyDeath { Id = 7, Struck = true, Placed = true, X = 1.2f, Y = 40.13f, Heading = Heading.Of(way[0], way[1]) }.Write());
                Heading.Read(back.Heading, out float x, out float y);
                double apart = System.Math.Sqrt((x - way[0]) * (x - way[0]) + (y - way[1]) * (y - way[1]));
                T.Check(back.Struck && back.X == 1.2f && back.Y == 40.13f && apart < 0.02, $"{way[0]}, {way[1]} came back as {x}, {y}");
            }
            // The first burst of an upgraded one is told with the state that it begins as it leaps back.
            var told = new System.Collections.Generic.List<EnemyStateEntry>();
            EnemyWire.ReadState(EnemyWire.WriteState(1, new System.Collections.Generic.List<EnemyStateEntry> { new EnemyStateEntry { Id = 7, State = "Idle", Choice = true, AgeMs = EnemyWire.OldState,
                Target = EnemyWire.NoTarget, HasGoal = true, GoalX = 1.25f, GoalY = 40.5f, GoalNumber = EnemyStateEntry.TouchGoal, GoalHeading = Heading.Of(-1f, 0f) } })[0], told);
            T.Check(told[0].Choice && told[0].HasGoal && told[0].GoalNumber == EnemyStateEntry.TouchGoal && told[0].GoalX == 1.25f && told[0].GoalY == 40.5f
                && told[0].GoalHeading == Heading.Of(-1f, 0f) && told[0].HostSteps == 0, "the leap");
        }

        // cut-charge 2026-12-30_13-04-26, 42.87 s: a relic's familiar sets out, winds up 12 ms later and goes with its relic 18 ms after that. No message fell between.
        [Test]
        private static void AFamiliarThatWoundUpBetweenTwoMessagesDoesSoOnAGuest()
        {
            EnemyStateEntry At(string state, byte number, byte ageMs) => new EnemyStateEntry { Id = 9, State = state, StateSeq = number, AgeMs = ageMs, Target = EnemyWire.NoTarget };
            byte steps = LateAttack.ChargeSteps(began: true, woundUp: false, showedLine: false);
            foreach (bool kept in new[] { false, true })
            {
                var ended = new EndedStates();
                var track = new EnemyTrack(4, At("Follow", 1, EnemyWire.OldState), 5.00f);
                T.Check(track.NextState(-1, 5.05f, out _), "the guest's follows its wizard");
                if (kept) ended.Add(At("Attack", 2, 30), 5.035f, told: false); // EnemyStateSync.ShowsAtOnce
                var death = EnemyDeath.Read(new EnemyDeath { Id = 9, LastState = 2, Attack = 2, AttackMs = 30, AttackSteps = steps, Before = ended.LastBeforeDeath(5.036f) }.Write());
                if (death.Before is EnemyStateEntry last && track.IsNews(last)) track.ReceiveLast(last, 5.06f, false);
                T.Check(track.Awaits(death.Attack!.Value) == kept, $"kept {kept}: whether its attack is still to come here");
                T.Check(LateAttack.ComesFirst(0, death.AttackSteps, 0.1f) && !LateAttack.ComesFirst(1, death.AttackSteps, 0f), "its death waits for the wind-up, and no longer");
            }
        }

        // helpers-3+fps120 2026-12-31_11-03-42, 211.905 to 211.915 s: a minion came, attacked and was over between two messages. The first news of it was that of its death.
        [Test]
        private static void OneThatNoMessageToldOfAttacksBeforeItDies()
        {
            var ended = new EndedStates();
            ended.Add(new EnemyStateEntry { Id = 9, State = "Attack", StateSeq = 3, AgeMs = 8, X = 2f, Target = EnemyWire.NoTarget }, 5.02f, told: false);
            var death = EnemyDeath.Read(new EnemyDeath { Id = 9, LastState = 3, Attack = 3, AttackMs = 8, Before = ended.LastBeforeDeath(5.03f) }.Write());
            var tracks = new Dictionary<int, EnemyTrack>();
            T.Check(EnemyTrack.BeginWithTheLast(tracks, death.Before!.Value, 5.04f), "nothing was known of it");
            var track = tracks[9];
            T.Check(track.Awaits(death.Attack!.Value) && LateAttack.ComesFirst(0f, death.AttackMs / 1000f, 0.008f, 0f), "its death waits for the attack");
            T.Check(track.NextState(-1, 5.05f, out var next) && next.Entry.State == "Attack" && next.Entry.X == 2f, "which is the first that its copy shows, where the host's stood");
            T.Check(!track.NextState(3, 5.06f, out _), "once only");
            T.Check(track.Knows(new List<EnemyStateEntry> { new EnemyStateEntry { Id = 9, State = "Idle", StateSeq = 1 } }, 0), "a message that comes after its death says nothing new");
            T.Check(!EnemyTrack.BeginWithTheLast(tracks, death.Before.Value, 5.06f) && ReferenceEquals(tracks[9], track), "asked again in each frame until it is through");

            var known = new Dictionary<int, EnemyTrack> { [9] = new EnemyTrack(4, new EnemyStateEntry { Id = 9, State = "Idle", StateSeq = 2, Target = EnemyWire.NoTarget }, 5f) };
            T.Check(!EnemyTrack.BeginWithTheLast(known, death.Before.Value, 5.04f) && known[9].IsNews(death.Before.Value), "one that a message has told of hears of it as before");
        }

        // playthrough-fire 2026-12-27_17-30-53, 930.7 s: a mage teleports 10 ms after a message, and dies 25 ms later. The next
        // message is due 15 ms after that, and a dead enemy is not in it.
        [Test]
        private static void ADashEndedByDeathBetweenTwoMessagesIsTold()
        {
            EnemyStateEntry At(string state, byte number, float x, byte ageMs) => new EnemyStateEntry
                { Id = 9, X = x, State = state, StateSeq = number, AgeMs = ageMs, Target = EnemyWire.NoTarget, HasGoal = state == "Dash", GoalX = 20f };
            foreach (string move in new[] { "RandomTeleport", "Dash" })
                foreach (bool heard in new[] { false, true }) // the stream had told of it after all
                {
                    var ended = new EndedStates();
                    var track = new EnemyTrack(4, At("Idle", 1, 10f, EnemyWire.OldState), 5.00f);
                    T.Check(track.NextState(-1, 5.05f, out _), "the guest stands idle");
                    ended.Add(At(move, 2, 16f, 25), 5.035f);
                    if (heard) track.Receive(5, At(move, 2, 16f, 10), 5.02f, true);

                    var death = EnemyDeath.Read(new EnemyDeath { Id = 9, Killed = true, LastState = 2, Before = ended.LastBeforeDeath(5.05f) }.Write());
                    T.Check(death.Before is EnemyStateEntry e && e.State == move && e.X == 16f && e.AgeMs == 25 && e.HasGoal == (move == "Dash"), $"{move}: what the host tells");
                    T.Check(track.IsNews(death.Before!.Value) != heard, $"{move}: news to a guest that heard {heard}");
                    if (!heard) track.ReceiveLast(death.Before.Value, 5.08f, true);
                    track.HurryUp(5.08f);
                    T.Check(track.NextState(1, 5.08f, out var next) && next.Entry.State == move && next.Hurried && next.Jumps && next.FromX == 10f,
                        $"{move}, heard {heard}: it comes right before the death, from where the enemy stood");
                    T.Check(!track.NextState(2, 5.08f, out _) && !track.IsNews(death.Before.Value), $"{move}, heard {heard}: once only");
                }
        }

        // playthrough-earth 2026-12-29_05-41-22, 260.072 to 260.089 s: an orb began to wind up, with its sound, was struck 16 ms later and died 1 ms after that. No message of the
        // stream fell between them, and no guest heard it.
        [Test]
        private static void AnOrbStruckAsItWindsUpWindsUpOnAGuest()
        {
            foreach (bool kept in new[] { true, false })
            {
                var ended = new EndedStates();
                if (kept) ended.Add(new EnemyStateEntry { Id = 9, State = "Attack", StateSeq = 2, AgeMs = 16, Target = EnemyWire.NoTarget }, 260.088f);
                ended.Add(new EnemyStateEntry { Id = 9, State = "Hurt", StateSeq = 3, AgeMs = 1, Target = EnemyWire.NoTarget }, 260.089f);
                var death = EnemyDeath.Read(new EnemyDeath { Id = 9, Killed = true, Before = ended.LastBeforeDeath(260.089f) }.Write());
                var track = new EnemyTrack(4, new EnemyStateEntry { Id = 9, State = "Idle", StateSeq = 1, AgeMs = EnemyWire.OldState, Target = EnemyWire.NoTarget }, 260.05f);
                T.Check(track.NextState(-1, 260.06f, out _), "it rests");
                T.Check(death.Before.HasValue == kept, $"kept {kept}: the death names it");
                if (!kept) continue;
                T.Check(track.IsNews(death.Before!.Value), "the guest has not heard of it");
                track.ReceiveLast(death.Before.Value, 260.12f, true);
                track.HurryUp(260.12f);
                T.Check(track.NextState(1, 260.12f, out var next) && next.Entry.State == "Attack", "it winds up right before it dies");
                T.Check(!track.NextState(2, 260.12f, out _) && !track.IsNews(death.Before.Value), "once only");
            }
        }

        [Test]
        private static void OnlyAFreshStateThatIsNoBlowGoesWithTheDeath()
        {
            var ended = new EndedStates();
            T.Check(ended.LastBeforeDeath(1f) == null, "none ended");
            ended.Add(new EnemyStateEntry { State = "Dash", StateSeq = 2, AgeMs = 20 }, 1f);
            ended.Add(new EnemyStateEntry { State = "Hurt", StateSeq = 3, AgeMs = 20 }, 1.02f);
            T.Check(ended.LastBeforeDeath(1.05f)?.State == "Dash", "a dash, a blow and the death between two messages");
            T.Check(ended.LastBeforeDeath(1f + EndedStates.RepeatSec + 0.01f) == null, "too long ago to be shown");
        }

        [Test]
        private static void TheLastStateMustBeTheDeadEnemysOwn()
        {
            byte[] Of(ushort id) => new EnemyDeath { Id = 9, Killed = true, Before = new EnemyStateEntry { Id = id, State = "Dash", Target = EnemyWire.NoTarget } }.Write();
            T.Check(EnemyDeath.Read(Of(9)).Before?.State == "Dash", "its own");
            T.Throws<InvalidDataException>(() => EnemyDeath.Read(Of(8)), "another's");
            byte[] cut = Of(9);
            System.Array.Resize(ref cut, cut.Length - 3);
            T.Throws<IOException>(() => EnemyDeath.Read(cut), "cut short");
        }

        // Two meanings in one number: a rock that was thrown had two notes, the guest looked for a 1, and held its own.
        [Test]
        private static void WhetherTheAttackWasDoneIsNoCount()
        {
            foreach (bool done in new[] { false, true })
                foreach (byte notes in new byte[] { 0, 1, 2, 127 })
                {
                    var back = EnemyDeath.Read(new EnemyDeath { Id = 5, Killed = true, Attack = 3, AttackSteps = 2, AttackNotes = notes, AttackDone = done }.Write());
                    T.Check(back.AttackNotes == notes && back.AttackDone == done, $"{notes} notes, done {done}: {back.AttackNotes}, {back.AttackDone}");
                }
            T.Equal((byte)127, EnemyDeath.Read(new EnemyDeath { Id = 5, Attack = 3, AttackNotes = 255 }.Write()).AttackNotes, "more than there is room for");
        }

        [Test]
        private static void TheLastAttackIsNamed()
        {
            foreach (byte? killer in new byte?[] { null, 2 })
            {
                var back = EnemyDeath.Read(new EnemyDeath { Id = 5, Killed = true, Attack = 0, AttackMs = 65535, AttackSteps = 7, AttackNotes = 9, Element = 3, Killer = killer }.Write());
                T.Check(back.Attack == 0 && back.AttackMs == 65535 && back.AttackSteps == 7 && back.AttackNotes == 9 && back.Element == 3 && back.Killer == killer, $"{back.Attack}, {back.AttackMs} ms, by {back.Killer}");
            }
            T.Check(EnemyDeath.Read(new EnemyDeath().Write()).Attack == null, "none");
        }

        // The comparison does not ask for the death of a copy whose floor the host left before it was to die. It must allow what the mod waits, and no more:
        // it allowed 50 ms, and a loading screen 52 ms after the last blow was a fault (rooms-air-2 2026-12-29_16-33-04).
        [Test]
        private static void TheComparisonKnowsHowLongACopysDeathWaits()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string comparer = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "tools/SyncCompare/Comparer.cs"));
            T.Check(comparer.Contains("LateDeathMs = " + (int)System.Math.Round(LateAttack.LongestSec * 1000) + ";"), "LateDeathMs of the comparison is not LateAttack.LongestSec");
        }

        // rooms-ice-1 2026-12-27_13-38-27, 115.25 s: the mage fired three times and died 0.23 s after its attack began. The copy
        // had begun 0.09 s later and heard of the death 30 ms before its third fireball: that one was invisible.
        [Test]
        private static void AnAttackGoesOnUntilItHasLastedAsLong()
        {
            const float Frame = 0.03f;
            T.Check(LateAttack.ComesFirst(0.188f, 0.225f, Frame, 0f), "the third fireball is due in 30 ms");
            T.Check(LateAttack.ComesFirst(0.24f, 0.225f, Frame, 0.052f), "due in this frame");
            T.Check(!LateAttack.ComesFirst(0.256f, 0.225f, Frame, 0.068f), "it has come");
            T.Check(!LateAttack.ComesFirst(0f, 5f, Frame, LateAttack.LongestSec), "never longer");
            T.Check(LateAttack.ComesFirst(1.02f, 1.126f, Frame, 0.16f, partIsMissing: true), "the rogue's crater is still to come: longer");
            T.Check(!LateAttack.ComesFirst(1.18f, 1.126f, Frame, 0.25f, partIsMissing: true), "it has been in it for as long as the host's");
            T.Check(!LateAttack.ComesFirst(0f, 5f, Frame, LateAttack.LongestShortSec, partIsMissing: true), "never longer than for any part");
        }

        // playthrough-loop 2026-12-27_15-05-05, 264.0 s: the host's mage had made one fireball in its 85 ms. The copy was at 88 ms
        // when it heard, went on by the time alone, and made a second one.
        [Test]
        private static void AVolleyGoesOnToTheStepTheHostsReached()
        {
            T.Check(LateAttack.ComesFirst(0.088f, 0.085f, 0.053f, 0f), "by the time alone it goes on");
            T.Check(!LateAttack.ComesFirst(1, 1, 0f), "all are there");
            T.Check(LateAttack.ComesFirst(1, 2, 0f), "one is missing");
            T.Check(!LateAttack.ComesFirst(3, 2, 0f), "it was ahead");
            T.Check(LateAttack.ComesFirst(0, 5, LateAttack.LongestSec), "what is missing is waited for longer than what differs by time");
            T.Check(!LateAttack.ComesFirst(0, 5, LateAttack.LongestShortSec), "never longer");
        }

        // ground-aims 2026-12-27_19-21-58, 79.4 s: a lancer died 26 ms after its throw. The copy was further behind than a death waits.
        [Test]
        private static void ADeadLancersThrowIsWaitedFor()
        {
            T.Check(LateAttack.ComesFirst(0, 1, 0.1f), "it has not thrown yet");
            T.Check(!LateAttack.ComesFirst(1, 1, 0f), "it has: it dies at once");
            T.Check(!LateAttack.ComesFirst(0, 1, 0.31f), "not for ever: then the throw is made (LancerJump.LetThrow)");
        }

        // rooms-lightning-1 2026-12-27_22-52-11, 259.1 s: the host's lancer died 0.601 s into its leap. The copy threw at 0.626 s.
        [Test]
        private static void ADeadLancerDoesNotThrowWhatTheHostsDidNot()
        {
            T.Check(LateAttack.ComesFirst(0.626f, 0.601f, 0.033f, 0.099f), "by the time alone it goes on");
            T.Check(LateAttack.LeapIsOver(true, 0), "it is in the air: nothing comes any more");
            T.Check(!LateAttack.LeapIsOver(false, 0), "it still has to jump");
            T.Check(!LateAttack.LeapIsOver(true, 1), "the host's had thrown");
        }

        // playthrough-hard 2026-12-28_06-41-42, 290.1 s: killed after the second of three spikes, of which the guest had seen one.
        [Test]
        private static void ADeadLancerHasLetAsManySpikesComeUp()
        {
            T.Equal((byte)0, LateAttack.LeapSteps(false, 0, 0), "in the air");
            T.Equal((byte)1, LateAttack.LeapSteps(true, 0, 0), "it has struck or thrown");
            T.Equal((byte)1, LateAttack.LeapSteps(true, 3, 3), "it has landed, no spike yet");
            T.Equal((byte)3, LateAttack.LeapSteps(true, 3, 1), "two spikes");
            T.Equal((byte)4, LateAttack.LeapSteps(true, 3, 0), "all");
            T.Check(LateAttack.ComesFirst(LateAttack.LeapSteps(true, 3, 2), LateAttack.LeapSteps(true, 3, 1), 0.15f), "the copy lets its second come up first");
            T.Check(!LateAttack.ComesFirst(LateAttack.LeapSteps(true, 3, 1), LateAttack.LeapSteps(true, 3, 1), 0f), "it has as many");
        }

        // ground-aims 2026-12-27_19-21-58, 58.4 s: a blob spitter spat a fifth time while the copy waited to begin the next volley.
        [Test]
        private static void ACopyThatWaitsToBeginDoesNoMoreThanTheHosts()
        {
            T.Check(!LateAttack.IsOver(0.9f, 0.995f), "the host's still went on at that time");
            T.Check(LateAttack.IsOver(0.995f, 0.995f) && LateAttack.IsOver(1.109f, 0.995f), "the host's was over");
        }

        // playthrough-fire 2026-12-27_17-30-53, 959.9 s: a mage dashed for 84 ms on the host. Here the blow was due a frame of 41 ms
        // after the dash began, and there was no puff of air.
        [Test]
        private static void ADashHasItsFirstFrame()
        {
            T.Check(!LateAttack.HasItsFirstFrame(0.041f, 0.084f, 0.041f), "the puff comes in this frame");
            T.Check(!LateAttack.HasItsFirstFrame(0f, 0.084f, 0.041f), "it has only just begun");
            T.Check(LateAttack.HasItsFirstFrame(0.058f, 0.084f, 0.017f), "the blow waits no longer");
            T.Check(LateAttack.HasItsFirstFrame(0f, 0.016f, 0.041f), "the host's had none either");
        }

        // playthrough-earth 2026-12-27, version 282, 375.3 s: a flame knight marks the floor in the first Update of its attack. The blow
        // came one frame after the attack had begun here, and that guest saw no mark.
        [Test]
        private static void AnAttackHasItsFirstUpdate()
        {
            T.Check(!LateAttack.HadItsFirstUpdate(100, 100, 0.05f) && !LateAttack.HadItsFirstUpdate(100, 101, 0.05f), "its first Update is still to come");
            T.Check(LateAttack.HadItsFirstUpdate(100, 102, 0.05f), "the blow waits no longer");
            T.Check(LateAttack.HadItsFirstUpdate(100, 100, 0.01f), "the host's had none either");
            // hit-count 2026-12-29_01-21-54, 191.6 s: 17 ms, and the fire boss had burst off in the step before that.
            T.Check(LateAttack.HadAStep(0.017f, 0.01f) && LateAttack.HadAStep(0.01f, 0.01f), "a step of the physics it had");
            T.Check(!LateAttack.HadAStep(0.009f, 0.01f) && !LateAttack.HadAStep(0f, 0.01f), "too short for one");
            // playthrough-lightning 2026-12-28_14-49-34, 437.7 s: a frost lancer lights its beam in the second Update, and was hit 30 ms later.
            T.Check(!LateAttack.HadItsFirstUpdate(100, 102, 0.063f, 1) && LateAttack.HadItsFirstUpdate(100, 103, 0.063f, 1), "one more for a beam");
            T.Check(LateAttack.HadItsFirstUpdate(100, 102, 0.03f, 1), "the host's may have had none either");
        }

        // playthrough-air 2026-12-28_09-57-31, 600.9 s: a rogue took a second to hide. One guest began that 0.21 s late, went on after 0.95 s, and it was not hidden.
        [Test]
        private static void ARogueThatIsLateHidesAllTheSame()
        {
            T.Check(LateAttack.HidesFirst("Chase", 0.999f, 1f) && LateAttack.HidesFirst("Regen", 1.016f, 1f), "the host's is hidden");
            T.Check(!LateAttack.HidesFirst("Hurt", 0.999f, 1f) && !LateAttack.HidesFirst("Dead", 1f, 1f) && !LateAttack.HidesFirst("Fall", 1f, 1f), "a blow or a pit breaks it off");
            T.Check(!LateAttack.HidesFirst("Chase", 0.6f, 1f), "it did not come to the end of it");
        }

        // playthrough-fire 2026-12-27_16-32-01, 382.9 s: a turret's attack began 0.35 s late on a guest and was ended by the next
        // state before its fireball, which hurt the guest.
        [Test]
        private static void ACopyGoesOnUntilItHasFiredAsOften()
        {
            T.Check(ShotCount.Awaits(0, 1, 0.12f), "the fireball is still to come");
            T.Check(!ShotCount.Awaits(1, 1, 0f), "it is there");
            T.Check(!ShotCount.Awaits(2, 1, 0f), "it was ahead");
            T.Check(!ShotCount.Awaits(0, 0, 0f), "nothing is fired in that state");
            T.Check(!ShotCount.Awaits(0, 1, ShotCount.LongestSec), "never longer");
            // attack-meets 2026-12-28_08-50-26, 138.0 s: the host's was hit 0.497 s after it began, right after its blob. The copy had run for 0.447 s when it had waited for 0.15 s.
            const float missing = 0.497f - 0.447f + 0.017f;
            T.Check(ShotCount.Awaits(0, 1, LateAttack.LongestSec + missing), "also before a blow, if the copy began in a long frame");
        }

        // playthrough-hard 2026-12-27_16-30-59, 313.9 s: the earth boss was dead on the host, and its copy threw a rock.
        [Test]
        private static void WhatTheDeadHostsEnemyNeverFiredIsTakenBack()
        {
            var back = EnemyDeath.Read(new EnemyDeath { Id = 3, Killed = true, LastState = 255, Shots = 2, Pieces = 9 }.Write());
            T.Check(back.LastState == 255 && back.Shots == 2 && back.Pieces == 9, $"state {back.LastState}, {back.Shots} shots, {back.Pieces} pieces");
            T.Equal(2, ShotCount.FirstTooMany(255, back.LastState, back.Shots), "the third and later");
            T.Equal(int.MaxValue, ShotCount.FirstTooMany(254, back.LastState, back.Shots), "a copy in an earlier state: that one's shots were real");
        }

        // last-shots 2026-12-28_01-50-35, 34.3 s: no blow, the host's went over to its next state just before it shot.
        [Test]
        private static void WithoutABlowOnlyWhatTheAttackItselfMadeGoesOut()
        {
            T.Check(ShotCount.IsTooMany(2, 0, 0) && ShotCount.IsTooMany(1, 0, 0), "both arrows: the host's had shot none");
            T.Check(!ShotCount.IsTooMany(2, 0, 2) && !ShotCount.IsTooMany(1, 0, 2), "as many as the host's, or fewer");
            T.Check(!ShotCount.IsTooMany(2, 1, 1), "one was not the attack's: the host's can have made it in its next state, so its arrow stays");
            T.Check(ShotCount.IsTooMany(3, 1, 1), "of two arrows and another one the last arrow");
        }

        [Test]
        private static void AVolleyThatNoBlowEndedGoesNoFurtherThanTheHosts()
        {
            var sent = new EnemyStateEntry { Id = 1, StateSeq = 9, State = "Fall", HasGoal = true, GoalNumber = EnemyStateEntry.VolleyGoal, GoalHeading = 6 };
            T.Equal(6, sent.HostSteps, "five fireballs, and all are there");
            T.Check(VolleyLimit.MayLetGo(5, sent.HostSteps) && !VolleyLimit.MayLetGo(6, sent.HostSteps), "they do not fly");
            T.Check(VolleyLimit.MayLetGo(6, new EnemyStateEntry { State = "Idle" }.HostSteps), "one that ended by itself says nothing");
        }

        // rooms-earth-1 2026-12-28_02-15-49, 241.7 s: killed 15 ms before it would have struck, and the copy had struck when it heard of that.
        [Test]
        private static void AZoneEnemyThatHadNotStruckSaysSo()
        {
            EnemyStateEntry After(string state, byte goal, byte steps) =>
                new EnemyStateEntry { Id = 1, StateSeq = 4, State = state, HasGoal = goal > 0, GoalNumber = goal, GoalHeading = steps };
            T.Check(LateAttack.HadNotStruck(true, After("Hurt", EnemyStateEntry.StunGoal, 0).HostSteps), "a blow in its wind-up");
            T.Check(!LateAttack.HadNotStruck(true, After("Hurt", EnemyStateEntry.StunGoal, 2).HostSteps), "a blow after its strike");
            T.Check(LateAttack.HadNotStruck(false, After("Fall", EnemyStateEntry.VolleyGoal, LateAttack.NothingYet).HostSteps), "a fall in its wind-up");
            T.Check(!LateAttack.HadNotStruck(false, After("Fall", 0, 0).HostSteps) && !LateAttack.HadNotStruck(false, After("Idle", 0, 0).HostSteps), "it had struck, and says nothing");
            var count = new BeatCount(1, 1);
            count.Old(0, 3);
            count.Begin();
            count.Note(0, false);
            count.NotesSeen();
            count.See(0, 4, true, 0, true);
            T.Equal((int)LateAttack.NothingYet, 1 + count.Beats, "the wind-up is no beat");
            count.See(0, 4, false, 0, true);
            T.Check(1 + count.Beats > LateAttack.NothingYet, "what comes with its end is of a later one, and goes out");
        }

        [Test]
        private static void AStrikeBeyondTheHostsGoesOut()
        {
            T.Check(LateAttack.IsTooMuch(6, 0, 6, 0) && !LateAttack.IsTooMuch(5, 0, 6, 0), "the seventh lance, of an attack that ended after the sixth");
            T.Check(LateAttack.IsTooMuch(1, 3, 2, 2), "an earth minion that was hit in the air, by its notes");
            T.Check(!LateAttack.IsTooMuch(1, 3, 2, 3) && !LateAttack.IsTooMuch(1, 3, 2, 4), "one that had landed");
            T.Check(!LateAttack.IsTooMuch(1, 0, 2, 0), "a strike with a clock does not go by notes");
            T.Check(!LateAttack.IsTooMuch(1, 300, 2, byte.MaxValue), "too many notes to tell");
            T.Check(LateAttack.CanBeNews(0.05f) && !LateAttack.CanBeNews(1f), "an end that came a second before was no news");
            // Dust of a strike that stood for two seconds: before, all dust since then went out with it.
            T.Check(LateAttack.CameWithIt(2.02f, 2f), "its own dust, a frame older");
            T.Check(!LateAttack.CameWithIt(0.3f, 2f) && !LateAttack.CameWithIt(2.4f, 2f), "a wizard's steps after it, and before");
        }

        // The game announces a shot only in its first frame: made, blow, announced, told.
        [Test]
        private static void AShotIsCountedInTheStateInWhichItWasMade()
        {
            var births = new ShotBirths<string>();
            var tally = new ShotTally();
            bool Count(string shot) { tally.Add(false); return true; }

            births.Made("arrow");
            births.Settle(Count); // before the blow changes the state
            tally.Enter();
            T.Equal(ShotBirths<string>.Told.Counted, births.Announced("arrow"), "not counted a second time");
            T.Check(tally.Before == 1 && tally.Now == 0, $"the blow tells {tally.Before}, the hit state has {tally.Now}");

            // Made and announced in one state, nothing in between.
            births.Made("bolt");
            T.Equal(ShotBirths<string>.Told.Noted, births.Announced("bolt"), "its count is due now");
            T.Equal(ShotBirths<string>.Told.Unseen, births.Announced("pooled"), "one that was never seen as it was made");

            // Nobody knows yet who made it: it waits.
            births.Made("stone");
            births.Settle(_ => false);
            T.Equal(ShotBirths<string>.Told.Noted, births.Announced("stone"), "still noted");
        }

        // As the game uses a boss's pool (RecycleProjectile, then the boss writes his name into it): it announces every use, and a first one once more in the
        // next frame. A guest who came in the middle of the fight has a fresh pool, the host a used one.
        [Test]
        private static void AShotOfAPoolCountsOnceWhetherNewOrNot()
        {
            foreach (bool madeBefore in new[] { true, false }) // whether the pool woke it as it was made, or its first use does
            {
                var births = new ShotBirths<string>();
                bool named = false;
                int counted = 0;
                bool Count(string shot)
                {
                    if (named) counted++;
                    return named;
                }
                void Announce()
                {
                    if (births.Announced("arrow") != ShotBirths<string>.Told.Counted) Count("arrow");
                }

                if (madeBefore) births.Made("arrow");
                births.Settle(Count);
                Announce();
                if (!madeBefore) births.Made("arrow");
                named = true;
                births.Settle(Count);
                Announce();
                T.Equal(1, counted, "its first use");
                Announce();
                births.Settle(Count);
                T.Equal(2, counted, "its second");
            }
        }

        // enemies-people-2 2026-12-28_02-28-33, 108.3 s: the fireball of a called orb does not say whose it is. The host's orb died 30 ms
        // before it was due, the copy went on for that long, and nobody took it away.
        [Test]
        private static void AShotThatNamesNobodyIsItsMakers()
        {
            var gone = new HashSet<string>();
            var makers = new ShotMakers<string, string>(gone.Contains);
            var births = new ShotBirths<string>();
            var ofTheOrb = new List<string>();
            bool Count(string shot)
            {
                if (makers.Of(shot) != "orb") return false;
                ofTheOrb.Add(shot);
                return true;
            }
            void Make(string shot) { makers.Made(shot); births.Made(shot); }

            Make("before");
            makers.Begin("orb");
            Make("fireball");
            makers.Begin(null);
            Make("after");
            births.Settle(Count);
            T.Equal("fireball", string.Join(" ", ofTheOrb.ToArray()), "counted at once, and only what it made");
            T.Check(makers.Of("before") == null && makers.Of("after") == null, "the others stay without an owner");
            T.Equal(ShotBirths<string>.Told.Counted, births.Announced("fireball"), "not again as the game announces it");
            T.Equal(ShotBirths<string>.Told.Noted, births.Announced("after"), "that one waits as before");
            T.Equal(0, ShotCount.FirstTooMany(7, 7, 0), "the host's orb made none: from the first on they go out");

            // A long floor: those that have gone are forgotten, the others never.
            makers.Begin("mage");
            for (int i = 0; i < 1000; i++)
            {
                makers.Made("rock " + i);
                gone.Add("rock " + (i - 3));
            }
            T.Check(makers.Count < 200, $"{makers.Count} kept");
            T.Check(makers.Of("fireball") == "orb" && makers.Of("rock 999") == "mage", "what is still there keeps its maker");
            makers.Clear();
            makers.Made("next");
            T.Check(makers.Count == 0, "another floor, and nobody makes anything");
        }

        // playthrough-earth 2026-12-27_20-30-31: three wind archers drew an arrow and used another skill in the same call. The host told
        // of an arrow, the copies were told to make none, and each stood there for 0.3 s.
        [Test]
        private static void AnArrowThatNobodySawHoldsNoCopy()
        {
            var tally = new ShotTally();
            tally.Add(false);
            tally.Enter();
            T.Check(tally.Before == 1 && ShotCount.Awaits(0, tally.Before, 0f), "one that was there is awaited");
            tally.Add(false);
            tally.Enter(cameToNothing: true);
            T.Check(tally.Before == 0 && tally.Now == 0 && !ShotCount.Awaits(0, tally.Before, 0f), "one that nobody saw is not");
            tally.Add(false);
            tally.Enter();
            T.Equal((byte)1, tally.Before, "the next attack counts again");
        }

        // A shot is taken back in its announcement, in the middle of its Start: helpers 2026-12-27_19-17-52, "enemy shots".
        [Test]
        private static void AShotThatIsAnnouncedHasNotBegunYet()
        {
            var births = new ShotBirths<string>();
            births.Made("fire");
            births.Made("water");
            T.Equal(ShotStage.Unbegun, births.StageOf("fire"), "made only");
            births.Settle(shot => shot == "fire");
            T.Equal(ShotStage.Unbegun, births.StageOf("fire"), "counted, not announced");
            T.Equal(ShotStage.Unbegun, births.StageOf("water"), "its owner is not known yet");
            births.Announced("fire");
            T.Equal(ShotStage.Beginning, births.StageOf("fire"), "in its Start");
            births.Announced("water");
            T.Equal(ShotStage.Begun, births.StageOf("fire"), "the next one's Start runs: this one's is over");
            T.Equal(ShotStage.Beginning, births.StageOf("water"), "the next one");
            births.NoneBegins();
            T.Equal(ShotStage.Begun, births.StageOf("water"), "after all of them");
            T.Equal(ShotStage.Begun, births.StageOf("never seen"), "made before the session");
            births.Announced("pooled");
            births.Clear();
            T.Equal(ShotStage.Begun, births.StageOf("pooled"), "another floor");
        }

        [Test]
        private static void AShotThatIsOnlyAnnouncedAfterABlowIsOfTheStateBefore()
        {
            var tally = new ShotTally();
            tally.Enter();
            tally.Add(ofTheStateBefore: true);
            T.Check(tally.Before == 1 && tally.Now == 0, $"{tally.Before} before, {tally.Now} now");
            foreach (string state in new[] { "Hurt", "Dead", "Frozen", "Fall" })
                T.Check(ShotTally.Ends(state), state);
            T.Check(!ShotTally.Ends("Attack") && !ShotTally.Ends("Idle"), "an attack and an idle do not");
            for (int i = 0; i < 300; i++) tally.Add(false);
            T.Equal((byte)255, tally.Now, "it does not turn round");
        }

        [Test]
        private static void WhatWasHeldForAShotIsReportedNowAndThen()
        {
            var holds = new ShotHolds();
            T.Check(holds.Report(100f) == null, "nothing held, nothing said");
            holds.Add("EnemyTurret.Attack", 0.1f, true);
            holds.Add("EnemyTurret.Attack", 0.3f, false);
            string? first = holds.Report(100f);
            T.Check(first != null && first.StartsWith("2 states held") && first.Contains("at most 300 ms, 1 given up: EnemyTurret.Attack x2"), first ?? "nothing");
            holds.Add("Mage.Attack", 0.1f, true);
            T.Check(holds.Report(101f) == null, "not again so soon");
            T.Check(holds.Report(100f + ShotHolds.EverySec) != null, "then");
        }

        [Test]
        private static void AnEnemyWhoseShotsNeverComeIsNotHeldForEver()
        {
            var holds = new ShotHolds();
            holds.Add("Mage.Attack", 0.3f, false);
            holds.Add("Mage.Attack", 0.3f, false);
            holds.Add("Mage.Attack", 0.1f, true);
            holds.Add("Mage.Attack", 0.3f, false);
            holds.Add("Mage.Attack", 0.3f, false);
            T.Check(!holds.Stops(false, "Mage", "Attack"), "not three in a row");
            holds.Add("Mage.Attack", 0.3f, false);
            T.Check(holds.Stops(false, "Mage", "Attack"), "three in a row");
            T.Check(!holds.Stops(true, "Mage", "Attack"), "a hold that has begun is waited out");
            T.Check(!holds.Stops(false, "Mage", "Idle"), "another state");
            T.Check(!holds.Stops(false, "Mage", "aims"), "nor its waits for a place");
            for (int i = 0; i < ShotHolds.GivenUpInARow; i++) holds.Add("FrostMage.aims", 0.3f, false);
            T.Check(holds.Stops(false, "FrostMage", "aims") && !holds.Stops(false, "FrostMage", "Attack"), "those end in the same way");
            holds.NewFloor();
            T.Check(!holds.Stops(false, "Mage", "Attack"), "a new floor");
            T.Equal(2, holds.Stopped.Count, "but a run still hears of it");
        }

        [Test]
        private static void ASecondArrowThatFliesFailsTheRowOfATurn()
        {
            T.Check(WolMultiplayer.AutoTest.ShotRow.Alike(5, 1, 5, 1, -1f), "alike");
            T.Check(!WolMultiplayer.AutoTest.ShotRow.Alike(5, 1, 5, 2, -1f), "a second arrow flew");
            T.Check(!WolMultiplayer.AutoTest.ShotRow.Alike(5, 0, 6, 1, 0.01f), "the extra one flew");
            T.Check(WolMultiplayer.AutoTest.ShotRow.Alike(5, 0, 6, 0, 0.03f), "a shard for a moment");
            T.Check(!WolMultiplayer.AutoTest.ShotRow.Alike(5, 0, 6, 0, 0.08f), "for longer");
            T.Check(!WolMultiplayer.AutoTest.ShotRow.Alike(5, 0, 6, 0, -1f), "never gone");
            T.Check(!WolMultiplayer.AutoTest.ShotRow.Alike(5, 0, 7, 0, 0.01f), "two more");
            T.Check(!WolMultiplayer.AutoTest.ShotRow.Alike(5, 0, 4, 0, -1f), "one fewer");
        }

        // ground-aims 2027-01-01_07-56-55, 379.5 s: the orb touched the wizard at the beginning of a frame of 112 ms and burst at its end, and a shard hit 29 ms after the burst.
        [Test]
        private static void AShardIsTooSoonOnlyWhileTheGameSparesTheWizard()
        {
            T.Check(!WolMultiplayer.AutoTest.ShardRow.TooSoon(10.131f, 10.102f, 10.01f, 0.1f), "0.12 s after the touch the game lets it hit");
            T.Check(WolMultiplayer.AutoTest.ShardRow.TooSoon(10.04f, 10f, 10f, 0.1f), "the guest's wrong ones: touched and burst at once");
            T.Check(WolMultiplayer.AutoTest.ShardRow.TooSoon(10.05f, 10.02f, 10f, 0.1f), "burst a frame after the touch");
            T.Check(!WolMultiplayer.AutoTest.ShardRow.TooSoon(10.08f, 10f, 10f, 0.1f), "another ring's");
        }

        // last-shots 2026-12-27_17-56-25, FrostArcher-turns: the host's archer turned 0.14 s after its first arrow, the copy still
        // let the second fly in the frame in which it took the next state.
        [Test]
        private static void ACopyLetsNoMoreArrowsFlyThanTheHostsArcher()
        {
            var sent = new EnemyStateEntry { Id = 1, StateSeq = 8, State = "FrostArcherIceTrap", HasGoal = true, GoalNumber = EnemyStateEntry.VolleyGoal, GoalHeading = 6, AgeMs = EnemyWire.OldState };
            var back = new System.Collections.Generic.List<EnemyStateEntry>();
            EnemyWire.ReadState(EnemyWire.WriteState(1, new System.Collections.Generic.List<EnemyStateEntry> { sent })[0], back);
            T.Equal(6, back[0].HostSteps, "five made and one flown");
            T.Check(!VolleyLimit.MayLetGo(6, back[0].HostSteps), "no second arrow");
            T.Check(VolleyLimit.MayLetGo(5, back[0].HostSteps), "the first, which flew on the host, is never held back");
            T.Check(VolleyLimit.MayLetGo(6, 0), "nothing is known");
            T.Check(VolleyLimit.EndedBeforeItsFirst(true, 0) && !VolleyLimit.EndedBeforeItsFirst(true, 1), "a blow before a mage's first shot says that there was none");
            T.Check(!VolleyLimit.EndedBeforeItsFirst(false, 0), "of an attack that is not counted it says nothing");
            sent.GoalNumber = 1;
            T.Equal(0, sent.HostSteps, "an aim is no count");
        }

        // memory-floors 2026-12-30_13-53-29, 55.7 s: the host's archer went back as nobody was left, 126 ms after its bow was heard. Its copy had left before that sound, and nothing said that it was owed.
        [Test]
        private static void TheEndOfAnArchersAttackSaysWhetherItsBowWasHeard()
        {
            foreach (int steps in new[] { 0, 1, 2, 10 })
                foreach (bool heard in new[] { false, true })
                {
                    var sent = new EnemyStateEntry { Id = 1, StateSeq = 8, State = "GoBack", HasGoal = true, GoalNumber = EnemyStateEntry.VolleyGoal, GoalHeading = (byte)(steps | (heard ? EnemyStateEntry.BowHeard : 0)), AgeMs = EnemyWire.OldState };
                    var back = new System.Collections.Generic.List<EnemyStateEntry>();
                    EnemyWire.ReadState(EnemyWire.WriteState(1, new System.Collections.Generic.List<EnemyStateEntry> { sent })[0], back);
                    T.Check(back[0].HeardTheBow == heard && back[0].HostSteps == steps, $"{steps} steps, heard {heard}: came back as {back[0].HostSteps}, {back[0].HeardTheBow}");
                }
            EnemyStateEntry Blow(float notes) => new EnemyStateEntry { State = "Hurt", HasGoal = true, GoalNumber = EnemyStateEntry.StunGoal, GoalHeading = 1, GoalY = notes };
            T.Check(Blow(1f).HeardTheBow && !Blow(0f).HeardTheBow && Blow(1f).HostSteps == 1, "a blow says it as a note");
            foreach (byte aim in new byte[] { 0, 1, EnemyStateEntry.TouchGoal, EnemyStateEntry.PutGoal, EnemyStateEntry.HomeGoal })
                T.Check(!new EnemyStateEntry { State = "Idle", HasGoal = true, GoalNumber = aim, GoalHeading = 200, GoalY = 1f }.HeardTheBow, "an aim is no sound: " + aim);
        }

        [Test]
        private static void AStateThatIsStillToBeShownIsKnown()
        {
            var track = new EnemyTrack(1, new EnemyStateEntry { Id = 1, StateSeq = 4, State = "Chase" }, 0f);
            T.Check(track.NextState(-1, 0f, out _), "the first");
            track.Receive(2, new EnemyStateEntry { Id = 1, StateSeq = 5, State = "NeutralMageAttack" }, 0.05f);
            T.Check(track.Awaits(5) && !track.Awaits(6), "it waits");
            track.NextState(5, 0.1f, out _);
            T.Check(!track.Awaits(5), "it is shown");
        }

        // playthrough-loop 2026-12-27_14-10-38, 1236.2 s: the frost archer went over to its arrow shower before its first arrow.
        [Test]
        private static void WhatFollowsTheRunningStateIsKnown()
        {
            var track = new EnemyTrack(1, new EnemyStateEntry { Id = 1, StateSeq = 255, State = "Attack" }, 0f);
            track.NextState(-1, 0f, out _);
            T.Check(!track.Following(255, out _), "nothing yet");
            track.Receive(2, new EnemyStateEntry { Id = 1, StateSeq = 0, State = "FrostArcherArrowShower" }, 0.05f);
            T.Check(track.Following(255, out var next) && next.State == "FrostArcherArrowShower" && !next.Choice, "the number starts over");
            T.Check(!track.Following(0, out _) && !track.Following(3, out _), "nothing after it, nor after one that is not there");
        }

        // Knights of 178.42 s: two blows in one frame, the last another one on each screen.
        [Test]
        private static void HowItsBodySlidesComesWithTheDeath()
        {
            foreach (float speed in new[] { 0f, 12.5f, -26.25f })
            {
                var back = EnemyDeath.Read(new EnemyDeath { Id = 3, Killed = true, Placed = true, SpeedX = speed, SpeedY = -speed, Killer = 1, Arcana = "Bolt" }.Write());
                T.Check(back.SpeedX == speed && back.SpeedY == -speed && back.Killer == 1, $"{back.SpeedX}, {back.SpeedY}");
            }
            var mad = EnemyDeath.Read(new EnemyDeath { Placed = true, SpeedX = 1e9f, SpeedY = -1e9f }.Write());
            T.Check(mad.SpeedX == 300f && mad.SpeedY == -300f, "no more than the word can say");
        }

        [Test]
        private static void WhereItsBodyWasComesWithTheDeath()
        {
            var back = EnemyDeath.Read(new EnemyDeath { Id = 3, Killed = true, Placed = true, X = -4.87f, Y = 146.11f, Attack = 2, AttackMs = 81, Killer = 1, Arcana = "Bolt" }.Write());
            T.Check(back.Placed && back.X == -4.87f && back.Y == 146.11f && back.Attack == 2 && back.AttackMs == 81 && back.Killer == 1, $"{back.X}, {back.Y}");
            T.Check(!EnemyDeath.Read(new EnemyDeath { Id = 3, Vanished = true }.Write()).Placed, "one that is gone has no place");
            byte[] bad = new EnemyDeath { Placed = true, X = float.NaN }.Write();
            T.Throws<InvalidDataException>(() => EnemyDeath.Read(bad), "no number as a place");
        }

        [Test]
        private static void ASummonersMinionIsToldApart()
        {
            for (byte element = 0; element <= 9; element++)
                foreach (bool summoned in new[] { false, true })
                foreach (bool armor in new[] { false, true })
                foreach (bool sounded in new[] { false, true })
                {
                    var back = EnemyDeath.Read(new EnemyDeath { Id = 3, Killed = true, Element = element, Summoned = summoned, ArmorFell = armor, Sounded = sounded, Killer = 1, Arcana = "Bolt" }.Write());
                    T.Check(back.Summoned == summoned && back.ArmorFell == armor && back.Sounded == sounded && back.Element == element && back.Killer == 1 && back.Killed,
                        $"element {element}, summoned {summoned}: {back.Element}, {back.Summoned}");
                }
        }

        [Test]
        private static void AWizardsBlowMayHaveNoArcana()
        {
            var back = EnemyDeath.Read(new EnemyDeath { Killer = 0 }.Write());
            T.Check(back.Killer == 0 && back.Arcana == "", "without an arcana");
        }

        // rooms-earth-2 2026-12-29_20-23-38, 236.8 s: both were heard of in a frame of 184 ms.
        [Test]
        private static void ALongFrameBeforeADeathCountsNeitherForItsBodyNorForItsBlow()
        {
            const float longFrame = 0.184f, speed = 27f;
            float place = 0f;
            var way = new LastWay(-1.04f, 0f, place, 0f);
            for (int frame = 7; frame < 9; frame++)
            {
                float sec = LastWay.Passed(3f, 3f + (frame - 7) / 60f, frame == 7 ? longFrame : 1f / 60f), from = way.X;
                place += speed * sec;
                way.Step(sec, place, 0f);
                T.Check(way.X - from < 1f, $"frame {frame}: {way.X - from} units in one picture");
                T.Check(frame == 7 == (way.X == from), "it stays where it is in the frame of the news and goes on in the next");
            }
            // The game stood still before the news, in the same frame: the engine has that in the next one's length.
            T.Check(System.Math.Abs(LastWay.Passed(3f, 3.02f, 0.257f) - 0.02f) < 0.0001f, "of the next frame only what came after the news");
            T.Check(LastWay.Passed(3f, 3.5f, 0.0002f) == 0.0002f, "in slow motion the game's own time");
            float allowed = 0.02f + 2 * longFrame;
            T.Check(!LateAttack.ComesFirst(0.80f, 0.647f, LateAttack.FrameFor(true, allowed), 0f), "the host's lancer had not struck: the copy has run for longer and dies");
            T.Check(LateAttack.ComesFirst(0.60f, 0.647f, LateAttack.FrameFor(true, allowed), 0f), "it is behind: it goes on as long as the host's");
            T.Check(LateAttack.ComesFirst(0.66f, 0.647f, LateAttack.FrameFor(false, 0.05f), 0f), "the host's had struck: a frame for that");
        }

        // A boss dies, and what dies with him waited out its time in a game that stood nearly still.
        [Test]
        private static void NothingWaitsInAGameThatStandsNearlyStill()
        {
            T.Check(!LateAttack.CanStillCome(0f, false) && !LateAttack.CanStillCome(0.01f, false) && !LateAttack.CanStillCome(0.099f, false), "a pause, and the first 0.35 s after a boss's death");
            T.Check(LateAttack.CanStillCome(0.1f, false) && LateAttack.CanStillCome(1f, false), "a tenth and more: it waits as ever");
            T.Check(LateAttack.TriesFor(15, 16) == 4 && LateAttack.TriesFor(0, 2) == 6 && LateAttack.TriesFor(16, 16) == 0 && LateAttack.TriesFor(16, 15) == 0, "what a volley lacks is made at once, and nothing if it lacks nothing");
            T.Check(LateAttack.CanStillCome(0.01f, true) && LateAttack.CanStillCome(1f, true), "a part that has begun is waited for, however slow the game is");
        }

        // Whoever takes the length of a frame for a dead body's way asks LastWay.Passed.
        [Test]
        private static void TheLastWayNeverTakesAFrameAsItIs()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string code = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "WolMultiplayer/Network/EnemyStateSync.cs"));
            int at = code.IndexOf("private static void GlideTheDead()", System.StringComparison.Ordinal), end = code.IndexOf("private static void PutBody", System.StringComparison.Ordinal);
            string glide = at > 0 && end > at ? code.Substring(at, end - at) : "";
            int frames = System.Text.RegularExpressions.Regex.Matches(glide, "[dD]eltaTime").Count, asked = System.Text.RegularExpressions.Regex.Matches(glide, "LastWay\\.Passed\\(").Count;
            T.Check(frames > 0 && frames == asked, $"{frames} lengths of a frame, {asked} times LastWay.Passed");
        }

        // leap-strike 2026-12-27_21-38-27: a lancer that was killed in its leap was put over four units further within one picture.
        [Test]
        private static void ADeadEnemyGlidesToWhereItBelongs()
        {
            const float speed = 22f, behind = 0.2f;
            foreach (float frame in new[] { 1f / 144f, 1f / 60f, 0.05f, 0.5f })
            {
                foreach (bool flies in new[] { true, false })
                {
                    float goal = behind * speed;
                    var way = new LastWay(0f, 3f, goal, 3f);
                    float at = 0f, fastest = 0f, passed = 0f;
                    bool goesOn = true;
                    for (int i = 0; goesOn && i < 100; i++)
                    {
                        if (flies) goal += speed * frame;
                        goesOn = way.Step(frame, goal, 3f);
                        T.Check(way.X >= at - 0.001f && way.X <= goal + 0.001f && way.Y == 3f, $"always on, never past it: {at} {way.X} {goal}");
                        fastest = System.Math.Max(fastest, (way.X - at) / frame);
                        at = way.X;
                        passed += frame;
                    }
                    T.Check(System.Math.Abs(at - goal) < 0.001f && passed <= LastWay.Sec + frame + 0.001f, $"there after {passed} s, {goal - at} left");
                    T.Check(fastest <= 2.25f * speed, $"{fastest} units a second in frames of {frame} s");
                }
            }
        }

        // Something takes the host's body along after its death, or the guest's, or the host's stops although the guests heard that it slides: the last was the case in
        // soak-coop-3p 2026-12-29_22-02-08, 1293.9 s, eight units on both guests.
        [Test]
        private static void ADeadBodyIsToldUntilItLies()
        {
            const float frame = 1f / 60f;
            foreach (string what in new[] { "lies still", "is pushed later", "was told to slide and stops", "slides out" })
            {
                float x = 0f, speed = what == "was told to slide and stops" || what == "slides out" ? 12f : 0f;
                var news = new BodyNews(0f, x, 0f, speed, 0f);
                float guest = 0f, guestSpeed = speed;
                int words = 0;
                for (int i = 1; i < 60; i++)
                {
                    float now = i * frame;
                    if (what == "was told to slide and stops") speed = 0f;
                    if (what == "slides out") speed = System.Math.Max(0f, speed - 60f * frame);
                    if (what == "is pushed later") speed = now > 0.2f && now < 0.4f ? 10f : 0f;
                    x += speed * frame;
                    guest += guestSpeed * frame;
                    if (!news.IsDue(now, x, 0f, speed, 0f)) continue;
                    words++;
                    var told = DeadBody.Read(new DeadBody { Id = 1, X = x, SpeedX = speed }.Write());
                    guest = told.X;
                    guestSpeed = told.SpeedX;
                }
                T.Check(news.IsOver, what + ": it ends");
                T.Check(System.Math.Abs(guest - x) < 0.01f, $"{what}: {guest} on the guest, {x} on the host");
                T.Check(what == "lies still" ? words == 1 : words >= 2 && words <= 6, $"{what}: {words} words");
            }
        }

        // A minion flies on until it bursts, longer than the body of an enemy slides.
        [Test]
        private static void ABodyThatIsWatchedLongerIsToldLonger()
        {
            foreach (float forSec in new[] { BodyNews.SlidesSec, 1f })
            {
                var news = new BodyNews(0f, 0f, 0f, 0f, 0f, forSec);
                float last = 0f;
                for (float now = 0f; now < 2f; now += 1f / 60f)
                    if (news.IsDue(now, 9f * now, 0f, 0f, 0f)) last = now;
                T.Check(news.IsOver && last >= forSec && last <= forSec + BodyNews.EverySec, $"watched for {forSec}: last told at {last}");
            }
        }

        [Test]
        private static void BadDeadBodiesAreRefused()
        {
            byte[] good = new DeadBody { Id = 1, X = 1f, Y = 2f, SpeedX = 9999f, SpeedY = -9999f }.Write();
            T.Check(DeadBody.Read(good).SpeedX == 300f && DeadBody.Read(good).SpeedY == -300f, "no more than a body can have");
            T.Throws<InvalidDataException>(() => DeadBody.Read(new DeadBody { X = float.NaN }.Write()), "no place");
            T.Throws<InvalidDataException>(() => DeadBody.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            T.Throws<EndOfStreamException>(() => DeadBody.Read(good.Take(5).ToArray()), "cut short");
        }

        [Test]
        private static void BadDeathsAreRefused()
        {
            byte[] good = new EnemyDeath { Id = 1, Killer = 3, Arcana = "Bolt" }.Write();
            void Refused(string what, int at, byte value)
            {
                byte[] bad = (byte[])good.Clone();
                bad[at] = value;
                T.Throws<InvalidDataException>(() => EnemyDeath.Read(bad), what);
            }
            T.Throws<EndOfStreamException>(() => EnemyDeath.Read(new byte[] { 1, 0, 0x80, 0, 0, 0, 0 }), "a last state that is not there"); // every flag has a meaning
            Refused("unknown element", 3, 10);
            Refused("unknown element of a minion", 3, 128 + 10);
            Refused("unknown element, without armor", 3, 64 + 10);
            Refused("no such wizard", 7, 4);
            Refused("too long an arcana", 8, EnemyDeath.MaxArcana + 1);
            T.Throws<EndOfStreamException>(() => EnemyDeath.Read(new byte[] { 1, 0 }), "cut short");
        }
    }
}
