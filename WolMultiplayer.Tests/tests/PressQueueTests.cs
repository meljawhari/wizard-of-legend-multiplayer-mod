// A remote wizard sees presses one a frame, and never stops before a press that belongs to the same moment.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PressQueueTests
    {
        private static readonly Vector2 Right = new Vector2(1f, 0f), Left = new Vector2(-1f, 0f), Up = new Vector2(0f, 1f), Stop = new Vector2(0f, 0f);

        // As NetManager does it: inputs arrive at any time, one frame begins with Frame.
        private sealed class Remote
        {
            public readonly PressQueue Queue = new PressQueue();
            public readonly InputState Wizard = new InputState();

            public int NowMs;
            private readonly HashSet<string> _down = new HashSet<string>();

            public int Arrive(ushort seq, Vector2 move, params InputStreams.Edge[] news)
            {
                var edges = news.ToList();
                Queue.Move(Wizard, new InputState { Seq = seq, MoveVector = move }, edges);
                int joined = Queue.Add(edges, NowMs);
                foreach (var edge in edges)
                {
                    _down.UnionWith(InputState.ToSet(edge.Pressed));
                    _down.ExceptWith(InputState.ToSet(edge.Released));
                }
                Queue.Hold(Wizard, new HashSet<string>(_down));
                return joined;
            }

            public void Frame(bool ignorePresses = false, bool fallen = false)
            {
                Queue.StartFrame(Wizard);
                if (Queue.Count > 0) Queue.Next(Wizard, ignorePresses, fallen);
            }

            public string Sees => string.Join("+", Wizard.PressedButtons.OrderBy(b => b).ToArray());
        }

        private static InputStreams.Edge Press(ushort seq, string button, Vector2 move) =>
            new InputStreams.Edge { Seq = seq, Move = move, Aim = Up, Pressed = InputState.MaskOf(new HashSet<string> { button }) };

        private static InputStreams.Edge Release(ushort seq, string button, Vector2 move) =>
            new InputStreams.Edge { Seq = seq, Move = move, Aim = Up, Released = InputState.MaskOf(new HashSet<string> { button }) };

        [Test]
        private static void ACastComesUntilItsWizardHasReadIt()
        {
            var r = new Remote();
            var dash = Press(10, "Skill1", Up);
            dash.Casts = 1;
            r.Arrive(12, Up, Press(8, "Skill0", Up), dash);
            T.Check(!r.Queue.CastComes(9), "the host's had not begun it by input 9, and the press before it cast nothing");
            T.Check(r.Queue.CastComes(10) && r.Queue.CastComes(12), "it waits");
            r.Frame();
            T.Check(r.Queue.CastComes(12), "the other press had its turn");
            r.Frame();
            T.Check(r.Sees == "Skill1" && r.Queue.CastComes(12) && !r.Queue.CastComes(9), "its turn: the wizard reads it in the next picture");
            r.Frame();
            T.Check(!r.Queue.CastComes(12), "read");
        }

        // Moments-random 2026-12-29_13-17-58, 234.3 s: Ion Spike, pressed before a dash, was repeated after it and went 17 degrees off.
        [Test]
        private static void APressThatIsSeenAgainGoesWhereItsPlayerAimedThen()
        {
            var r = new Remote();
            InputStreams.Edge Aimed(ushort seq, string button, Vector2 way, byte faces)
            {
                var press = Press(seq, button, way);
                press.Aim = way;
                press.Faces = faces;
                return press;
            }
            void Goes(Vector2 way, byte faces, string sees, string what) =>
                T.Check(r.Sees == sees && r.Queue.PressAim.Equals(way) && r.Queue.PressMove.Equals(way) && r.Queue.PressFaces == faces, $"{what}: {r.Sees} {r.Queue.PressAim} {r.Queue.PressMove} {r.Queue.PressFaces}");
            r.Arrive(5, Right, Aimed(5, "Skill2", Right, 1));
            r.Frame();
            r.Arrive(9, Left, Aimed(9, "Skill1", Left, 2));
            r.Frame();
            Goes(Left, 2, "Skill1", "the dash");
            r.Frame();
            r.Queue.Repeat(r.Wizard, 2);
            Goes(Right, 1, "Skill2", "the one before it, once more");
            r.Arrive(12, Up, Aimed(12, "Skill3", Up, 3));
            r.Frame();
            r.Queue.Repeat(r.Wizard, 2);
            Goes(Right, 1, "Skill2", "in the frame of another press");
            r.Frame();
            Goes(Up, 3, "Skill3", "that one comes in the next frame, its own way");
        }

        // dash-cut 2026-12-29_14-30-29, 12.7 s: the copy came out of its volley a frame after the press, and a blow had turned it by then.
        [Test]
        private static void ACastThatBeginsAfterItsPressGoesAsItsPlayerPressedIt()
        {
            var r = new Remote();
            bool Goes(int skill, out byte faces, out Vector2 aim, out Vector2 move) => r.Queue.WayAtOnce(skill, out aim, out move, out faces);
            var dash = Press(10, "Skill1", Right);
            dash.Faces = 1;
            dash.Casts = 1;
            r.Arrive(10, Right, dash);
            r.Frame();
            r.Arrive(11, Left);
            r.Frame();
            T.Equal("", r.Sees, "the frame of the press is over");
            T.Check(Goes(1, out byte looked, out var aimed, out var walked) && looked == 1 && aimed.Equals(Up) && walked.Equals(Right), "the button is still down: as at the press");
            var other = Press(12, "Skill2", Left);
            other.Faces = 4;
            r.Arrive(12, Left, other);
            r.Frame();
            T.Check(Goes(1, out looked, out _, out walked) && looked == 1 && walked.Equals(Right), "another button's press changes nothing");
            T.Check(!Goes(2, out _, out _, out _), "that one did nothing at once on its player's screen: its cast is told by itself");
        }

        private static InputStreams.Edge LetGo(ushort seq, string button, byte casts)
        {
            var edge = Release(seq, button, Stop);
            edge.Casts = casts;
            return edge;
        }

        private static InputStreams.Edge PressWith(byte loadout, ushort seq, string button)
        {
            var press = Press(seq, button, Stop);
            press.Loadout = loadout;
            press.Casts = 1;
            return press;
        }

        [Test]
        private static void WhereItsWizardLookedGoesWithThePressAlone()
        {
            var r = new Remote();
            var press = Press(10, "Skill3", Stop);
            press.Faces = 1;
            r.Arrive(10, Stop, press);
            T.Equal((byte)0, r.Queue.PressFaces, "it has not had its turn");
            r.Frame();
            T.Equal("Skill3", r.Sees, "its turn");
            T.Equal((byte)1, r.Queue.PressFaces, "up, though this screen may have turned the wizard meanwhile");
            r.Arrive(11, Stop, Release(11, "Skill3", Stop));
            r.Frame();
            T.Equal((byte)0, r.Queue.PressFaces, "a release says nothing of it");
        }

        // swap-press, late-*: the news of the swap was lost, the press was not.
        // spells-air 2026-12-29_04-18-39, 223.4 s: "it charges" came together with the second press, and met the button that was up before it.
        [Test]
        private static void WhatAHeldArcanaDoesComesWithItsButtons()
        {
            var queue = new PressQueue();
            var wizard = new InputState();
            var down = new HashSet<string> { "Skill2" };
            bool LetsGo() => HoldRule.LetsGo(wizard.HeldButtons.Contains("Skill2"), true, wizard.Options, 0f);
            void Arrive(AimOptions options, HashSet<string> held, params InputStreams.Edge[] news)
            {
                PressQueue.TakeOptions(wizard, options);
                queue.Add(news.ToList(), 0);
                queue.Hold(wizard, held, options);
            }
            Arrive(AimOptions.WindsUp | AimOptions.MouseAim, new HashSet<string>());
            T.Check(!LetsGo() && (wizard.Options & AimOptions.MouseAim) != 0, "up, and it winds up there");
            Arrive(AimOptions.Holds | AimOptions.Gamepad, down, Press(7, "Skill2", Stop));
            T.Check(!LetsGo(), "the press waits for its frame, and what came with it too");
            T.Equal((int)(AimOptions.WindsUp | AimOptions.Gamepad), (int)wizard.Options, "the rest of the options counts at once");
            queue.StartFrame(wizard);
            queue.Next(wizard, false);
            T.Check(!LetsGo() && wizard.Options == (AimOptions.Holds | AimOptions.Gamepad), "pressed, and it charges");
            Arrive(AimOptions.None, new HashSet<string>(), Release(9, "Skill2", Stop));
            T.Check(!LetsGo(), "the release waits as well");
            queue.StartFrame(wizard);
            queue.Next(wizard, false);
            T.Check(LetsGo(), "let go");
            Arrive(AimOptions.WindsUp, new HashSet<string>());
            queue.HoldStill(wizard);
            queue.StartFrame(wizard);
            queue.Next(wizard, false);
            T.Check(LetsGo(), "a wizard that stands still holds nothing back");
        }

        [Test]
        private static void APressWaitsForTheLoadoutItWasMadeWith()
        {
            foreach (int start in new[] { 1000, int.MaxValue - 100 }) // the clock wraps
                foreach (byte has in new byte[] { 4, 127, 255 }) // and so does the number; it is never 0
                {
                    byte next = has == 255 ? (byte)1 : (byte)(has + 1);
                    var r = new Remote();
                    r.Arrive(10, Stop, PressWith(has, 10, "Skill1"));
                    T.Check(!r.Queue.WaitsForLoadout(has, start), "it is here");
                    T.Check(!r.Queue.WaitsForLoadout(0, start), "nothing is known of this player");
                    r.Frame();
                    r.Arrive(11, Stop, PressWith(next, 11, "Skill2"));
                    T.Check(r.Queue.WaitsForLoadout(has, start), "not here yet");
                    r.Arrive(13, Right, Release(12, "Skill2", Stop), PressWith(next, 13, "Skill0"));
                    T.Check(r.Queue.WaitsForLoadout(has, unchecked(start + PressQueue.LoadoutMs - 1)), "still not");
                    T.Equal(3, r.Queue.Count, "nothing overtakes it");
                    T.Equal((ushort)10, r.Queue.Met(13), "and no one is told that it had its turn");
                    T.Check(!r.Queue.WaitsForLoadout(next, unchecked(start + PressQueue.LoadoutMs - 1)), "here now");
                    r.Frame();
                    T.Equal("Skill2", r.Sees, "the first press");
                    T.Check(r.Wizard.HeldButtons.Contains("Skill2"), "is down");
                    T.Check(!r.Queue.WaitsForLoadout(has, start), "a release waits for nothing");
                    r.Frame();
                    T.Check(r.Wizard.ReleasedButtons.Contains("Skill2") && !r.Wizard.HeldButtons.Contains("Skill2"), "then its release");
                    r.Frame();
                    T.Equal("Skill0", r.Sees, "then the second press");
                }
        }

        [Test]
        private static void ALoadoutThatDoesNotComeIsWaitedForOnce()
        {
            var r = new Remote();
            r.Arrive(10, Stop, PressWith(5, 10, "Skill1"), PressWith(5, 11, "Skill1"), PressWith(6, 12, "Skill1"), PressWith(6, 13, "Skill1"));
            T.Check(r.Queue.WaitsForLoadout(4, 1000) && r.Queue.WaitsForLoadout(4, 1000 + PressQueue.LoadoutMs - 1), "it waits");
            T.Check(!r.Queue.WaitsForLoadout(4, 1000 + PressQueue.LoadoutMs), "but not for ever");
            r.Frame();
            T.Check(!r.Queue.WaitsForLoadout(4, 1400), "the next press does not wait again");
            r.Frame();
            T.Check(r.Queue.WaitsForLoadout(4, 1500), "the loadout after it is another one");
            T.Check(!r.Queue.WaitsForLoadout(6, 1510), "and came");
            r.Frame();
            T.Check(!r.Queue.WaitsForLoadout(6, 9000), "for good");
        }

        // fault-dropout-8s-on-death-rejoin 2026-12-29_16-41-25, 34.5 s: the host had put loadout 2 aside, and the wizard wore the same after it had taken over the run.
        [Test]
        private static void WhoReturnsTellsTheLoadoutAgain()
        {
            PlayerConfig Worn(string arcana, string name = "Ann")
            {
                var worn = new PlayerConfig { Slot = 1, Outfit = "Hope", DisplayName = name };
                worn.Arcana[0].Id = arcana;
                return worn;
            }
            var kept = Worn("Arc");
            kept.Number = 2;
            T.Check(!PlayerConfig.IsNews(kept, Worn("Arc"), false), "the same is told once");
            T.Check(PlayerConfig.IsNews(null, Worn("Arc"), false) && PlayerConfig.IsNews(kept, Worn("Beam"), false) && PlayerConfig.IsNews(kept, Worn("Arc", "Bo"), false), "the first, another arcana, another name");

            byte here = 1, named = 2;
            if (PlayerConfig.IsNews(kept, Worn("Arc"), true)) here = named = 3; // as PlayerConfigSync.SendOwn, and the host listens again
            var r = new Remote();
            r.Arrive(10, Stop, PressWith(named, 10, "Skill1"));
            T.Check(!r.Queue.WaitsForLoadout(here, 1000), "its first press waits for nothing");
        }

        [Test]
        private static void OnlyAnArcanaWaitsForALoadout()
        {
            var r = new Remote();
            var talk = PressWith(5, 10, "Interact");
            var ghost = PressWith(5, 11, "Skill1");
            ghost.Casts = InputState.ByFallen;
            r.Arrive(11, Stop, talk, ghost, Press(12, "Skill1", Stop));
            for (int i = 0; i < 3; i++)
            {
                T.Check(!r.Queue.WaitsForLoadout(4, 1000), new[] { "a word", "a ghost", "one that says no number" }[i]);
                r.Frame();
            }
        }

        // slam-lands, early-signature: the press comes before the news of the full meter.
        [Test]
        private static void APressForTheSignatureIsKnownWhenItsTurnComes()
        {
            var r = new Remote();
            var press = Press(10, "Skill2", Stop);
            press.Casts = InputState.Signed(0, (byte)InputState.CastByPress(true, 3), 2);
            r.Arrive(10, Stop, press);
            T.Check(r.Queue.NextSigns, "the signature");
            T.Equal(2, r.Queue.NextCast, "which is a cast");
            T.Equal(3, r.Queue.NextShots, "that cut a volley short after three shots");
            r.Frame();
            press = Press(11, "Skill2", Stop);
            press.Casts = InputState.Signed(0, 0, 2);
            r.Arrive(11, Stop, press);
            T.Check(r.Queue.NextSigns && r.Queue.NextCast == 2 && r.Queue.NextIdle < 0 && r.Queue.NextShots == 0, "not counted as a cast yet, and still not one that did nothing");
            r.Frame();
            press = Press(12, "Skill2", Stop);
            press.Casts = 1;
            r.Arrive(12, Stop, press);
            T.Check(!r.Queue.NextSigns, "an ordinary cast");
            r.Frame();

            // relics-3 2026-12-28_18-04-12, 40.9 s: the relic that gives health for a full meter, in the middle of another cast.
            press = Press(13, "Skill2", Stop);
            press.Casts = InputState.Signed(0, 0, 2, begins: false);
            r.Arrive(13, Stop, press);
            T.Check(r.Queue.NextSigns && r.Queue.NextCast < 0 && r.Queue.NextIdle < 0, "it used the meter, and that was no cast");
            r.Frame();
            T.Check(!r.Queue.WasSignature(2) && r.Queue.NothingYet(2), "no signature begins with it; still held, the button can cast later");
            r.Arrive(14, Stop, Release(14, "Skill2", Stop));
            T.Check(r.Queue.NextEndsTap < 0, "its release does not wait for a cast");
            r.Frame();
            press = Press(15, "Skill2", Stop);
            press.Casts = InputState.Signed(0, 1, 2, begins: false);
            r.Arrive(15, Stop, press);
            T.Check(r.Queue.NextSigns && r.Queue.NextCast == 2, "by a wizard that stands: a cast as well");
        }

        // moments-random-fight 2026-12-31_01-03-25, 227.3 s: the signature in a dash, let go before that was over. No screen casts it.
        [Test]
        private static void ASignatureInADashIsNoCastYet()
        {
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                byte word = InputState.ToSign(skill);
                T.Equal((byte)0, InputState.Unsigned(0, word, out int signs), "no cast yet");
                T.Check(signs == skill && word != InputState.ByFallen && !InputState.IsPlain(0, word), "the signature of button " + skill);
            }
            foreach (byte casts in new byte[] { 0, 1 })
            {
                var r = new Remote();
                var press = Press(10, "Skill2", Stop);
                press.Casts = InputState.ToSign(2);
                r.Arrive(10, Stop, press);
                T.Check(r.Queue.NextSigns && r.Queue.NextSignature == 2 && r.Queue.NextCast < 0 && r.Queue.NextIdle < 0, "the signature, and no cast");
                r.Frame();
                T.Check(r.Queue.WasSignature(2) && r.Queue.IsToSign(2), "held on, the button begins the signature");
                var release = Release(11, "Skill2", Stop);
                release.Casts = casts;
                r.Arrive(11, Stop, release);
                T.Equal(casts > 0 ? 2 : -1, r.Queue.NextEndsTap, "its release waits for the cast only if there was one");
                r.Frame();
                T.Equal(casts == 0, r.Queue.IsToSign(2), "a friend's copy begins it by itself if its player has");
            }
        }

        // fault-dropout-2s-on-mid-load 2026-12-27_11-25-53, 69.6 s: two swings of a player, one on the host.
        [Test]
        private static void ACastThatThePlayerBeganIsOwed()
        {
            foreach (int start in new[] { 1000, int.MaxValue - 100 }) // the clock wraps
            {
                var r = new Remote { NowMs = start };
                r.Arrive(10, Stop, Press(10, "Skill0", Stop));
                r.Frame();
                T.Equal(0, r.Queue.CastsOwed(0, start), "still held");
                r.Arrive(20, Stop, LetGo(20, "Skill0", 2));
                T.Equal(2, r.Queue.CastsOwed(0, start), "from the moment it arrives, or the button would be up for a frame");
                r.Frame();
                T.Equal(2, r.Queue.CastsOwed(0, unchecked(start + PressQueue.OwedMs - 1)), "for a while");
                T.Equal(0, r.Queue.CastsOwed(1, start), "no other button");
                T.Equal(0, r.Queue.CastsOwed(0, unchecked(start + PressQueue.OwedMs)), "not for ever");
            }
        }

        // moments-2 2026-12-28_13-30-48, 272.7 s: the release of four quick casts came while this game stood still for 257 ms.
        [Test]
        private static void WhatIsOwedOutlastsAStallAndEachCastRenewsIt()
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill0", Stop));
            r.Frame();
            r.Arrive(20, Stop, LetGo(20, "Skill0", 4));
            int now = PressQueue.OwedMs + 7;
            r.Queue.TimeGoesOn(now);
            T.Equal(4, r.Queue.CastsOwed(0, now, 1), "the time counts from the first frame after it");
            r.Queue.TimeGoesOn(now + 100);
            T.Equal(4, r.Queue.CastsOwed(0, now + 100, 2), "once only, but the second cast begins it anew");
            T.Equal(4, r.Queue.CastsOwed(0, now + 100 + PressQueue.OwedMs - 1, 2), "so long for the third");
            T.Equal(0, r.Queue.CastsOwed(0, now + 100 + PressQueue.OwedMs, 2), "that never begins");

            r = new Remote();
            r.Arrive(30, Stop, Press(30, "Skill0", Stop));
            r.Frame();
            r.Arrive(40, Stop, LetGo(40, "Skill0", 9));
            r.Queue.TimeGoesOn(0);
            int last = 0;
            for (int cast = 1, at = 0; cast < 9; cast++, at += 200)
                if (r.Queue.CastsOwed(0, at, cast) > 0) last = at;
            T.Check(last >= PressQueue.AllOwedMs - 200 && last < PressQueue.AllOwedMs + PressQueue.OwedMs, "not for ever: " + last);
        }

        // moments-2 2026-12-28_18-57-05: the release was noted in the last frame before the long one. The wizard sees the next picture of its cast only after that one.
        [Test]
        private static void ALongFrameUsesUpNoMoreThanItsTurn()
        {
            var r = new Remote();
            double game = 0;
            void Frame(double ms)
            {
                game += PressQueue.Counts(ms);
                r.Queue.TimeGoesOn((int)game);
                r.Frame();
            }
            r.Arrive(10, Stop, Press(10, "Skill0", Stop));
            Frame(17);
            r.Arrive(20, Stop, LetGo(20, "Skill0", 4));
            Frame(17);
            Frame(257);
            T.Equal(4, r.Queue.CastsOwed(0, (int)game, 1), "after a frame of 257 ms");
            for (int i = 0; i < 15; i++) Frame(17);
            T.Equal(0, r.Queue.CastsOwed(0, (int)game, 1), "in the end it is over");
            r.Arrive(30, Stop, Press(30, "Skill0", Stop));
            Frame(17);
            r.Arrive(40, Stop, LetGo(40, "Skill0", 4));
            Frame(17);
            for (int i = 0; i < 20 && r.Queue.CastsOwed(0, (int)game) > 0; i++) Frame(17);
            T.Equal(0, r.Queue.CastsOwed(0, (int)game), "at an even pace as before");
        }

        // blow-owner 2026-12-27_17-32-13, 35.8 s: two wizards swung once and let go, and on the third guest's screen twice.
        [Test]
        private static void ASwingTooManyIsKnownByTheRelease()
        {
            var r = new Remote();
            bool Extra(int here, int skill, int now) => r.Queue.CastsOwed(skill, now) is int there && there > 0 && PressQueue.IsOneTooMany(here, there); // NetManager.EndExtraCasts
            r.Arrive(10, Stop, Press(10, "Skill0", Stop));
            r.Frame();
            T.Check(!Extra(2, 0, 0), "still held: it may well be right");
            r.Arrive(20, Stop, LetGo(20, "Skill0", 1));
            T.Check(!Extra(1, 0, 0), "as many");
            T.Check(Extra(2, 0, 0), "one more, before the turn of the release");
            r.Frame();
            T.Check(Extra(2, 0, 0), "and after it");
            T.Check(!Extra(2, 0, PressQueue.OwedMs), "long ago");
            r.Arrive(25, Stop, Press(25, "Skill0", Stop));
            T.Check(!Extra(2, 0, 0), "pressed again");
            T.Check(!PressQueue.IsOneTooMany(1, -1), "its player's wizard had not cast yet when the button went up");
        }

        // A button that is down by news of some moments ago may be up: a player whose game stood still for 111 ms after a tap got a second
        // Water Bounce from the host's wizard (rebound 2026-12-28_10-17-00).
        [Test]
        private static void APlayerWhoIsNotHeardFromIsSilent()
        {
            var queue = new PressQueue();
            queue.Heard(1000, 1);
            T.Check(!queue.IsSilent(1017), "the next input is due");
            T.Check(!queue.IsSilent(1000 + PressQueue.SilentMs), "a slow frame");
            T.Check(queue.IsSilent(1000 + PressQueue.SilentMs + 1), "nothing for longer");
            queue.Heard(1100, 2);
            T.Check(!queue.IsSilent(1110), "heard again");
        }

        // A held Water Bounce of a player whose game sends once in a longer frame, on a line with jitter and losses. How much later than without the rule do the
        // repeats come on another screen? With 40 ms for everybody more than one in twenty came a frame late or more at 15 and 20 frames a second.
        [Test]
        private static void AHeldArcanaOfASlowGameRepeatsInTime()
        {
            foreach (var (fps, jitterMs, loss, late) in new[] { (60, 2, 0.0, 0), (60, 10, 0.05, 0), (30, 10, 0.05, 0), (25, 5, 0.0, 0), (20, 5, 0.0, 0), (20, 15, 0.05, 0), (15, 5, 0.0, 0) })
            {
                var waits = Repeats(fps, jitterMs, loss);
                T.Check(waits[waits.Count * 95 / 100] <= late, $"{fps} frames a second, {jitterMs} ms jitter, {loss:P0} lost: 95 % within {waits[waits.Count * 95 / 100]:0} ms");
            }
        }

        // Of each repeat of a button that is never let go: how long the rule held it back (ms), in order.
        private static List<double> Repeats(int fps, int jitterMs, double loss)
        {
            const double HostFrame = 1000 / 60.0, CastMs = 300;
            var dice = new System.Random(7);
            var waits = new List<double>();
            for (int series = 0; series < 400; series++)
            {
                var queue = new PressQueue();
                var arrivals = new List<(double At, ushort Seq)>();
                for (ushort seq = 1; seq < 80; seq++)
                    if (dice.NextDouble() >= loss) arrivals.Add((seq * 1000.0 / fps + dice.NextDouble() * jitterMs, seq));
                arrivals.Sort();
                ushort newest = 0;
                double due = 20 * 1000.0 / fps + dice.NextDouble() * CastMs, end = arrivals[arrivals.Count - 1].At;
                int next = 0;
                for (double now = dice.NextDouble() * HostFrame; now < end; now += HostFrame)
                {
                    for (; next < arrivals.Count && arrivals[next].At <= now; next++)
                        if (arrivals[next].Seq > newest) queue.Heard((int)arrivals[next].At, newest = arrivals[next].Seq); // one that was overtaken does not count
                    if (now < due || queue.IsSilent((int)now)) continue;
                    waits.Add(System.Math.Max(0, now - due - HostFrame));
                    due = now + CastMs;
                }
            }
            waits.Sort();
            return waits;
        }

        // And a stop of the player's game right after a tap is still noticed in time, also by one that runs slowly.
        [Test]
        private static void AStopIsNoticedAtEveryRate()
        {
            foreach (var (everyMs, limitMs) in new[] { (17, 40), (33, 56), (50, 82), (100, 100) })
            {
                var queue = new PressQueue();
                int now = int.MaxValue - 300; // the clock wraps
                ushort seq = ushort.MaxValue - 5;
                for (int i = 0; i < 20; i++) queue.Heard(now = unchecked(now + everyMs), ++seq);
                T.Check(!queue.IsSilent(unchecked(now + limitMs)) && queue.IsSilent(unchecked(now + limitMs + 1)), $"every {everyMs} ms: silent after {limitMs}");
                queue.Heard(now = unchecked(now + 150), ++seq);
                queue.Heard(now = unchecked(now + everyMs * 3), seq += 3);
                T.Check(!queue.IsSilent(unchecked(now + limitMs)) && queue.IsSilent(unchecked(now + limitMs + 1)), $"every {everyMs} ms: the same after one stop, and two lost");
                queue.Clear();
                queue.Heard(now, 1);
                T.Check(queue.IsSilent(unchecked(now + PressQueue.SilentMs + 1)), "the next player of this slot begins anew");
            }
        }

        // What ended the silence was the release itself, and the wizard had its turn before that release had its own: a second cast for a frame
        // (late-release-arcana-stall-versus 2026-12-28_10-56-55).
        [Test]
        private static void AReleaseCountsFromTheMomentItArrives()
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill0", Stop));
            r.Frame();
            T.Check(!r.Queue.ReleaseWaits("Skill0"), "still held");
            r.Arrive(20, Stop, LetGo(20, "Skill0", 1));
            T.Check(r.Queue.ReleaseWaits("Skill0"), "arrived, before its turn");
            T.Check(!r.Queue.ReleaseWaits("Skill1"), "no other button");
            r.Frame();
            T.Check(!r.Queue.ReleaseWaits("Skill0"), "its turn has come");
        }

        // Water Bounce casts again while held. The host began a second cast 10 ms before the release was there (rebound
        // 2026-12-27_22-01-13: two shots on the host, one on the guest whose wizard it was).
        [Test]
        private static void AnExtraCastIsUndoneUntilItHasStruckOrFired()
        {
            T.Equal(PressQueue.Extra.Swing, PressQueue.Undoable(swing: true, charge: false, done: false), "a swing");
            T.Equal(PressQueue.Extra.Charge, PressQueue.Undoable(swing: false, charge: true, done: false), "a cast for a charge");
            T.Equal(PressQueue.Extra.Keep, PressQueue.Undoable(swing: true, charge: false, done: true), "it has struck");
            T.Equal(PressQueue.Extra.Keep, PressQueue.Undoable(swing: false, charge: true, done: true), "it has fired");
            T.Equal(PressQueue.Extra.Keep, PressQueue.Undoable(swing: false, charge: false, done: false), "nothing to give back");

            T.Check(!PressQueue.HasActed(outAsItBegins: false, running: false, executed: false), "not yet fired");
            T.Check(PressQueue.HasActed(outAsItBegins: false, running: false, executed: true), "fired");
            T.Check(!PressQueue.HasActed(outAsItBegins: true, running: true, executed: true), "Circle Strike whose vortex runs, hit or not");
            T.Check(PressQueue.HasActed(outAsItBegins: true, running: false, executed: true), "its vortex has run out: it stays");
        }

        // A signature starts from a held button. Seen before its press, the cast got the number of the press before (spells-fire).
        [Test]
        private static void AButtonIsHeldFromTheTurnOfItsPress()
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill2", Stop));
            T.Equal(0, r.Wizard.HeldButtons.Count, "not before its turn");
            r.Frame();
            T.Check(r.Wizard.HeldButtons.Contains("Skill2"), "held with the press");
            T.Equal((ushort)10, r.Queue.LastPress(2), "and that press counts");
            r.Frame();
            T.Check(r.Wizard.HeldButtons.Contains("Skill2"), "goes on");
            r.Arrive(20, Stop, Release(20, "Skill2", Stop));
            T.Check(r.Wizard.HeldButtons.Contains("Skill2"), "until the turn of its release");
            r.Frame();
            T.Equal(0, r.Wizard.HeldButtons.Count, "up");
        }

        [Test]
        private static void APressAndItsReleaseTogetherAreStillHeldOnce()
        {
            var r = new Remote();
            r.Arrive(12, Stop, Press(10, "Skill2", Stop), Release(12, "Skill2", Stop));
            r.Frame();
            T.Check(r.Wizard.HeldButtons.Contains("Skill2"), "held for the frame of the press");
            r.Frame();
            T.Equal(0, r.Wizard.HeldButtons.Count, "then up");
        }

        [Test]
        private static void SomebodyWhoIsGoneHoldsNothing()
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill2", Stop));
            r.Frame();
            r.Queue.LetGo(new HashSet<string> { "Skill2" });
            r.Frame();
            T.Equal(0, r.Wizard.HeldButtons.Count, "up");
        }

        [Test]
        private static void ANewPressOwesNothing()
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill0", Stop));
            r.Frame();
            r.Arrive(20, Stop, LetGo(20, "Skill0", 2));
            r.Frame();
            r.Arrive(25, Stop, Press(25, "Skill0", Stop));
            T.Equal(0, r.Queue.CastsOwed(0, 0), "pressed again");
            r.Arrive(26, Stop, LetGo(26, "Skill0", 3));
            T.Equal(0, r.Queue.CastsOwed(0, 0), "the wizard has not seen that press yet");
            r.Frame();
            T.Equal(3, r.Queue.CastsOwed(0, 0), "now it has");
        }

        // A press that was a cast on the player's own screen, with a cooldown here that ends restMs after it arrives.
        // Frames until the wizard sees it, 20 ms each; msPerMs: slow motion.
        private static int FramesUntilSeen(int restMs, byte casts = 1, int start = 1000, float msPerMs = 1f)
        {
            var r = new Remote();
            var press = Press(10, "Skill3", Stop);
            press.Casts = casts;
            r.Arrive(10, Stop, press);
            for (int frame = 0; frame < 100; frame++)
            {
                int rest = System.Math.Max(0, restMs - (int)(frame * 20 * msPerMs));
                if (r.Queue.NextCast >= 0 && r.Queue.WaitsForCooldown(rest, unchecked(start + frame * 20)))
                {
                    T.Equal((ushort)9, r.Queue.Met(10), "has not met it while it waits");
                    continue;
                }
                r.Frame();
                T.Equal("Skill3", r.Sees, "it is never lost");
                return frame;
            }
            return -1;
        }

        [Test]
        private static void ACastOfThePlayerWaitsForTheEndOfACooldown()
        {
            T.Equal(0, FramesUntilSeen(0), "ready");
            T.Equal(3, FramesUntilSeen(60), "until it is over");
            T.Equal(5, FramesUntilSeen(PressQueue.ColdMs), "the longest");
            T.Equal(0, FramesUntilSeen(PressQueue.ColdMs + 1), "too early: refused at once, nobody saves up a cast");
            T.Equal(0, FramesUntilSeen(60, casts: 0), "it was no cast there either: as always");
            T.Equal(3, FramesUntilSeen(60, start: int.MaxValue - 30), "the clock wraps");
            T.Equal(8, FramesUntilSeen(90, msPerMs: 0.1f), "in slow motion not for ever");
        }

        // caught 2026-12-27_20-22-51: 106 ms of the 125 that Aqua Prison waits after an upgrade were left, and the cast was refused.
        [Test]
        private static void TheWaitOfAnUpgradeDoesNotCountForACast()
        {
            const int none = -1, cast = 7, upgrade = 8, second = 9, later = 10;
            var ends = new Dictionary<int, int> { { none, 0 }, { cast, 40 }, { upgrade, 106 }, { second, 125 }, { later, 125 } };
            var wait = new UpgradeWait();
            int Rest(int running) => ends[wait.ThatCounts(running)];
            T.Check(Rest(none) == 0 && Rest(cast) == 40, "no upgrade yet");
            wait.Began(none, upgrade);
            T.Equal(0, FramesUntilSeen(ends[upgrade]), "with the wait it is not held back, but refused");
            T.Equal(0, Rest(upgrade), "nothing else runs");
            wait.Began(cast, upgrade);
            T.Equal(40, Rest(upgrade), "the wait of the cast before goes on");
            wait.Began(upgrade, second);
            T.Equal(40, Rest(second), "nor by a second upgrade");
            wait.Began(second, second);
            T.Equal(40, Rest(second), "one that started no wait");
            T.Equal(125, Rest(later), "the next cast has its own, whole");
        }

        [Test]
        private static void WhatComesAfterAWaitingPressWaitsToo()
        {
            var r = new Remote();
            var press = Press(10, "Skill3", Stop);
            press.Casts = 1;
            r.Arrive(10, Stop, press);
            T.Check(r.Queue.WaitsForCooldown(50, 0), "waits");
            r.Arrive(12, Right, Release(12, "Skill3", Right));
            T.Equal(3, r.Queue.NextCast, "the release does not change that");
            T.Check(r.Wizard.MoveVector.Equals(Stop), "it does not walk off before it casts");
            T.Check(!r.Queue.WaitsForCooldown(0, 50), "over");
            r.Frame();
            T.Equal("Skill3", r.Sees, "the press");
            T.Equal(-1, r.Queue.NextCast, "a release is no cast");
            r.Frame();
            T.Check(r.Wizard.MoveVector.Equals(Right), "then it walks");
        }

        // The press of a cast that cut a volley short after firedThere shots on the player's own screen; 20 ms a frame. Here it has
        // fired firedHere, each frame that waits fires one more, up to most. Returns the shots here when the press is seen.
        private static int ShotsBeforeTheCast(int firedThere, int firedHere, int most = 8, int start = 1000, bool dead = false, bool tap = false)
        {
            var r = new Remote();
            var press = Press(10, "Skill1", Stop);
            press.Casts = (byte)InputState.CastByPress(true, firedThere);
            if (tap)
            {
                press.Released = press.Pressed;
                press.Beside = press.Casts;
                press.Casts = 1;
            }
            r.Arrive(10, Stop, press);
            T.Equal(1, r.Queue.NextCast, "still a cast");
            int waited = 0;
            while (r.Queue.WaitsForShot(firedHere < r.Queue.NextShots && firedHere < most, unchecked(start + waited * 20)))
            {
                T.Equal((ushort)9, r.Queue.Met(10), "has not met it while it waits");
                if (!dead) firedHere++;
                T.Check(++waited < 10, "not for ever");
            }
            r.Frame();
            T.Equal("Skill1", r.Sees, "it is never lost");
            if (dead) T.Equal((PressQueue.ShotMs + 19) / 20, waited, "the limit");
            return firedHere;
        }

        // playthrough-loop 2026-12-27_15-05-05, 101.9 s: the player's own wizard was back from its fall 25 ms before the host's.
        [Test]
        private static void ACastRightAfterAFallWaitsForTheLanding()
        {
            int Frames(byte casts, int fliesMs, int start = 1000)
            {
                var r = new Remote();
                var press = Press(10, "Skill0", Stop);
                press.Casts = casts;
                r.Arrive(10, Stop, press);
                int waited = 0;
                while (r.Queue.WaitsForLanding(waited * 20 < fliesMs, unchecked(start + waited * 20))) waited++;
                r.Frame();
                T.Equal("Skill0", r.Sees, "it is never lost");
                return waited;
            }
            T.Equal(2, Frames(1, 25), "until it stands");
            T.Equal(0, Frames(1, 0), "it stands already");
            T.Equal(0, Frames(0, 25), "nothing at its player either");
            T.Equal((PressQueue.LandMs + 19) / 20, Frames(1, 5000), "not for ever");
            T.Equal(3, Frames(1, 60, int.MaxValue - 30), "the clock wraps");
        }

        // versus-match-lightning 2026-12-27_22-37-17: the player's own wizard was free 19 to 69 ms before the host's.
        [Test]
        private static void ACastRightAfterAStunWaitsForItsEnd()
        {
            int Frames(byte casts, int restMs, ushort seen = 7, int start = 1000)
            {
                var r = new Remote();
                var press = Press(10, "Skill0", Stop);
                press.Casts = casts;
                press.Blow = seen;
                r.Arrive(10, Stop, press);
                int waited = 0;
                while (r.Queue.WaitsForStun(waited * 20 < restMs, 7, unchecked(start + waited * 20))) waited++;
                T.Equal(9, r.Queue.Met(10), "the guests do not hear yet that the press was met");
                r.Frame();
                T.Equal("Skill0", r.Sees, "it is never lost");
                return waited;
            }
            T.Equal(4, Frames(1, 69), "until it is free");
            T.Equal(0, Frames(1, 0), "it is free already");
            T.Equal(0, Frames(0, 69), "nothing at its player either");
            T.Equal(PressQueue.StunMs / 20, Frames(1, 5000), "not for ever");
            T.Equal(4, Frames(1, 69, start: int.MaxValue - 30), "the clock wraps");
            // Its player had not seen the blow yet: it cuts the cast short there too.
            T.Equal(0, Frames(1, 69, 6), "the blow before");
            T.Equal(0, Frames(1, 69, 0), "none yet");
        }

        // The next blow while a press waits for the end of the first stun.
        [Test]
        private static void ANewBlowEndsTheWaitForAStun()
        {
            var r = new Remote();
            var press = Press(10, "Skill0", Stop);
            press.Casts = 1;
            r.Arrive(10, Stop, press);
            T.Check(r.Queue.WaitsForStun(true, 0, 0), "waits");
            T.Check(!r.Queue.WaitsForStun(true, 1, 20), "hit again");
        }

        // The numbers of the next session begin anew: what the last one left behind could be taken for a press of its own.
        [Test]
        private static void NothingIsLeftOfTheLastSession()
        {
            var r = new Remote();
            var cast = Press(10, "Skill2", Stop);
            cast.Casts = 1;
            r.Arrive(10, Stop, cast);
            r.Frame(ignorePresses: true);
            T.Check(r.Queue.LeftOut(2) && r.Queue.LastPress(2) == 10, "a press that was left out");
            r.Arrive(11, Stop, cast = new InputStreams.Edge { Seq = 11, Casts = 1, Pressed = cast.Pressed });
            T.Check(r.Queue.WaitsForStun(true, 0, 0) && !r.Queue.WaitsForStun(true, 0, PressQueue.StunMs), "it has waited for a stun");
            r.Queue.Clear();
            T.Check(!r.Queue.LeftOut(2) && r.Queue.LastPress(2) == 0 && r.Queue.CastsOwed(2, 0) == 0, "forgotten");
            r.Arrive(11, Stop, cast);
            T.Check(r.Queue.WaitsForStun(true, 0, PressQueue.StunMs), "a press of the same number waits from its own beginning");
        }

        [Test]
        private static void ALeftOutPressIsRemembered()
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill2", Stop));
            r.Frame(true);
            T.Check(r.Queue.LeftOut(2) && !r.Queue.LeftOut(1), "left out");
            r.Arrive(11, Stop, Release(11, "Skill2", Stop));
            r.Frame();
            T.Check(r.Queue.LeftOut(2), "a release is no press");
            r.Arrive(12, Stop, Press(12, "Skill2", Stop));
            r.Frame();
            T.Check(!r.Queue.LeftOut(2), "the next one counts");
        }

        // playthrough-air 2026-12-27_20-28-28_L3, 97.4 s: a room pulled the wizard in 16 ms after its cast had begun. The press came to the
        // host after the pull, waited for the landing there, and only the host's wizard cast.
        [Test]
        private static void APressFromBeforeAPullDoesNothing()
        {
            bool Ignored(byte casts, byte behind, byte pulls, string button = "Skill2")
            {
                var r = new Remote();
                var press = Press(10, button, Stop);
                press.Casts = casts;
                press.Pulls = behind;
                r.Arrive(10, Stop, press);
                return r.Queue.WasBeforePull(pulls);
            }
            T.Check(Ignored(1, 0, 1), "the caught one");
            T.Check(!Ignored(1, 1, 1), "cast after the landing there");
            T.Check(Ignored(0, 0, 1), "it met the flight there");
            T.Check(!Ignored(0, 1, 1), "the next swing of a series, after the landing");
            T.Check(!Ignored(1, 0, 0), "never pulled");
            T.Check(Ignored(1, 255, 0) && !Ignored(1, 0, 0) && !Ignored(1, 0, 255), "the number wraps");
            T.Check(!Ignored(0, 0, 1, "Interact"), "only arcana: the guest leaves the rest to the host");
            T.Check(!Ignored(InputState.ByFallen, 0, 1), "nor the emote of a ghost");

            var release = new Remote();
            release.Arrive(11, Stop, Release(11, "Skill2", Stop));
            T.Check(!release.Queue.WasBeforePull(1), "a release always counts");
        }

        // REVIEW-290, L1: with the last Pong as the measure, one that came late threw away honest casts. A guest on a line of the given
        // delay presses every 10 ms; its game stands still while the room's enemies appear, so a Pong would be late as well.
        [Test]
        private static void HoweverLateTheLineOnlyPressesFromBeforeTheLandingDoNothing()
        {
            foreach (int oneWayMs in new[] { 5, 150, 1000 })
                foreach (int standsMs in new[] { 0, 400 })
                {
                    const int FlightMs = 200;
                    int heardAt = oneWayMs + standsMs; // the host's pull is at 0
                    var met = new PullsMet();
                    for (int at = -100; at < heardAt + 2 * FlightMs; at += 10)
                    {
                        if (at > oneWayMs && at < heardAt) continue; // stands still
                        if (at >= heardAt) met.Hear(1);
                        bool flies = at >= heardAt && at < heardAt + FlightMs;
                        met.Look(flies);
                        var r = new Remote();
                        var press = Press(10, "Skill2", Stop);
                        press.Casts = (byte)(flies ? 0 : 1);
                        press.Pulls = met.Behind;
                        r.Arrive(10, Stop, press);
                        bool pulled = at + oneWayMs >= 0; // the host's wizard, when the press gets there
                        T.Equal(pulled && at < heardAt + FlightMs, r.Queue.WasBeforePull((byte)(pulled ? 1 : 0)), $"{oneWayMs} ms, stands {standsMs}, pressed at {at}");
                    }
                }
        }

        // fault-wan-200 2026-12-27_11-36-52_L1: a swing of a wizard that had just fallen on the host; its ghost there showed a heart.
        [Test]
        private static void AGhostGetsOnlyThePressesMeantForIt()
        {
            string Shown(byte casts, bool fallen, string button = "Skill0")
            {
                var r = new Remote();
                var press = Press(1, button, Stop);
                press.Casts = casts;
                r.Arrive(1, Stop, press);
                T.Equal(casts == 1 ? 0 : -1, r.Queue.NextCast, "a cast");
                r.Frame(fallen: fallen);
                return r.Sees;
            }
            T.Equal("", Shown(1, true), "a swing from before the fall");
            T.Equal("", Shown(0, true), "also one that met a cooldown");
            T.Equal("Skill0", Shown(InputState.ByFallen, true), "an emote of the ghost");
            T.Equal("Skill0", Shown(1, false), "the wizard lives: as always");
            T.Equal("Skill0", Shown(InputState.ByFallen, false), "risen here a moment earlier: as always");
            T.Equal("Confirm", Shown(0, true, "Confirm"), "getting up is no emote");
        }

        [Test]
        private static void AReleaseByAGhostOwesNoCasts()
        {
            var r = new Remote();
            r.Arrive(1, Stop, Press(1, "Skill0", Stop));
            r.Frame();
            r.Arrive(2, Stop, LetGo(2, "Skill0", InputState.ByFallen));
            T.Equal(0, r.Queue.CastsOwed(0, 0), "casts");
        }

        // relics-1 2026-12-27_14-44-38_L3, 32.1 s: the player saw six arrows, the host fired five.
        [Test]
        private static void ACastComesAfterTheShotsThatItsPlayerSaw()
        {
            T.Equal(6, ShotsBeforeTheCast(6, 5), "the sixth");
            T.Equal(6, ShotsBeforeTheCast(6, 5, start: int.MaxValue - 10), "the clock wraps");
            T.Equal(6, ShotsBeforeTheCast(6, 6), "as many: no wait");
            T.Equal(6, ShotsBeforeTheCast(5, 6), "more here: no wait");
            T.Equal(5, ShotsBeforeTheCast(6, 5, most: 5), "no charge left here");
            T.Equal(0, ShotsBeforeTheCast(0, 0), "a cast from standing");
            T.Equal(5, ShotsBeforeTheCast(6, 5, dead: true), "nothing comes: goes on");
            T.Equal(6, ShotsBeforeTheCast(6, 5, tap: true), "with a release the press says it beside that");
            T.Equal(0, InputState.CastByPress(false, 6), "no cast: nothing was cut short");
        }

        // moments-random 2026-12-29_16-41-53, 193.3 s: an Ion Spike (a picture of 0.5 s) at 0.30 of it, cut by the signature a frame before it struck.
        [Test]
        private static void ACastThatIsAboutToStrikeDoesSoBeforeTheNextOne()
        {
            T.Check(VolleyCount.IsAboutTo(0.30f, 0.33f, 0.5f, 1f), "a frame is left");
            T.Check(VolleyCount.IsAboutTo(0.34f, 0.33f, 0.5f, 1f), "due already");
            T.Check(!VolleyCount.IsAboutTo(0.20f, 0.33f, 0.5f, 1f), "65 ms are left: the next cast cuts it, as in the game");
            T.Check(VolleyCount.IsAboutTo(0.20f, 0.33f, 0.5f, 2f) && !VolleyCount.IsAboutTo(0.30f, 0.43f, 0.5f, 1f), "a wizard that casts faster");
            T.Check(!VolleyCount.IsAboutTo(0.40f, 0.33f, 0.5f, 0f), "frozen");
        }

        // steps-cut-versus 2026-12-29_18-36-52, press-UseAquaBlitz: the game was gone. The cast's work asks for the dash, which leaves the cast, which does its work ...
        [Test]
        private static void ACastThatWorksAsItEndsIsNotLeftOnceMore()
        {
            var early = new EarlyWork();
            int works = 0, left = 0;
            void Leave()
            {
                if (left++ > 50) throw new System.InvalidOperationException("it is left again and again");
                early.Do(() =>
                {
                    works++;
                    Leave();
                });
            }
            Leave();
            T.Equal(1, works, "done once");
            Leave();
            T.Equal(2, works, "and the next cast too");
            T.Throws<System.InvalidOperationException>(() => early.Do(() => throw new System.InvalidOperationException()), "the work fails");
            T.Check(!early.Runs, "it is over all the same");
        }

        [Test]
        private static void TheShotsOfAVolleyAreCounted()
        {
            var volley = new VolleyCount();
            T.Equal(0, volley.CutBy(1), "none yet");
            volley.Begins();
            volley.Fires(2);
            volley.Fires(3);
            T.Equal(2, volley.Fired, "so far");
            T.Equal(2, volley.CutBy(4), "a scripted press will cut it");
            volley.Fires(5);
            volley.Ends(5);
            T.Equal(3, volley.CutBy(5), "cut in this frame");
            T.Equal(0, volley.Fired, "over");
            volley.Begins();
            T.Equal(3, volley.CutBy(5), "by the next volley");
            T.Equal(0, volley.CutBy(6), "which has not fired");
            volley.Ends(7);
            volley.Fires(7);
            T.Equal(1, volley.CutBy(7), "a shot and a dash in one call");
            T.Equal(0, volley.CutBy(8), "long over");
        }

        // A tap that was a cast on the player's own screen, while the wizard here ends another cast for busyMs more; 20 ms a frame.
        // Frames until its release is seen after the press.
        private static int FramesDown(int busyMs, byte casts = 1, int start = 1000, bool pressAfter = false)
        {
            var r = new Remote();
            var press = Press(10, "Skill0", Stop);
            press.Casts = casts;
            r.Arrive(10, Stop, press);
            r.Frame();
            r.Arrive(12, Right, LetGo(12, "Skill0", casts));
            if (pressAfter) r.Arrive(13, Right, Press(13, "Skill1", Right));
            for (int frame = 0; frame < 100; frame++)
            {
                if (r.Queue.NextEndsTap >= 0 && r.Queue.WaitsForCast(frame * 20 < busyMs, unchecked(start + frame * 20)))
                {
                    T.Check(r.Wizard.HeldButtons.Contains("Skill0"), "down, so that the cast can begin");
                    T.Equal((ushort)11, r.Queue.Met(13), "the player is told that the release is not met yet");
                    continue;
                }
                r.Frame();
                T.Check(!r.Wizard.HeldButtons.Contains("Skill0") && r.Wizard.ReleasedButtons.Contains("Skill0"), "up");
                return frame;
            }
            return -1;
        }

        [Test]
        private static void ATapLastsUntilTheCastBeforeItIsOver()
        {
            T.Equal(0, FramesDown(0), "it has begun, or the wizard is free: no delay");
            T.Equal(3, FramesDown(60), "until then");
            T.Equal((PressQueue.LoneTapMs + 19) / 20, FramesDown(5000), "not for ever");
            T.Equal((PressQueue.TapMs + 19) / 20, FramesDown(5000, pressAfter: true), "and not long while another press waits");
            T.Equal(4, FramesDown(80, start: int.MaxValue - 30), "the clock wraps");
            T.Equal(0, FramesDown(60, casts: 0), "no cast at its player either: as always");
            T.Equal(3, FramesDown(60, pressAfter: true), "a later press does not cut it off: it came after the cast at its player too");
        }

        // swing-turn 2026-12-28_17-36-49, 77.1 s: a frame of 742 ms, and the slide before the tapped dragon was over 180 ms after its release came.
        [Test]
        private static void ATapLastsLongerAfterAStandstill()
        {
            Remote Tapped()
            {
                var r = new Remote();
                var press = Press(10, "Skill0", Stop);
                press.Casts = 1;
                r.Arrive(10, Stop, press);
                r.Frame();
                r.Arrive(12, Stop, LetGo(12, "Skill0", 1));
                r.Arrive(13, Stop, Press(13, "Skill1", Stop));
                return r;
            }
            bool Waits(Remote r, int ms) => r.Queue.WaitsForCast(true, 1000) && r.Queue.WaitsForCast(true, 1000 + ms);
            var calm = Tapped();
            calm.Queue.FrameTook(PressQueue.LongFrameMs - 1, 1000);
            T.Check(!Waits(calm, PressQueue.TapMs), "no standstill: as always");
            var stood = Tapped();
            stood.Queue.FrameTook(742, 1000);
            T.Check(Waits(stood, 180), "the slide before it is over by then");
            T.Check(!Waits(stood, PressQueue.LoneTapMs), "never longer than one that is alone");
            var little = Tapped();
            little.Queue.FrameTook(120, 1000);
            T.Check(!Waits(little, PressQueue.TapMs + 120), "only by as much as it stood still");
            var later = Tapped();
            later.Queue.FrameTook(742, 1000 - PressQueue.BehindForMs);
            later.Queue.FrameTook(16, 1000);
            T.Check(!Waits(later, PressQueue.TapMs), "long over");
            var next = Tapped();
            next.Queue.FrameTook(742, 1000);
            next.Queue.Clear();
            next.Arrive(10, Stop, Press(10, "Skill0", Stop));
            next.Frame();
            next.Arrive(12, Stop, LetGo(12, "Skill0", 1));
            next.Arrive(13, Stop, Press(13, "Skill1", Stop));
            T.Check(!Waits(next, PressQueue.TapMs), "another session knows nothing of it");
        }

        [Test]
        private static void TheCastThatABlowEndedIsKnownUntilItsTurn()
        {
            var r = new Remote();
            var press = Press(10, "Skill2", Stop);
            press.Casts = 1;
            r.Arrive(10, Stop, press);
            T.Check(r.Queue.CastWaits(2, 10), "here, and not met yet");
            T.Check(!r.Queue.CastWaits(3, 10) && !r.Queue.CastWaits(2, 11), "another button or press");
            r.Frame();
            T.Check(r.Queue.CastWaits(2, 10), "its turn has just come: the wizard reads it at the beginning of the next frame");
            T.Check(!r.Queue.CastWaits(3, 10) && !r.Queue.CastWaits(2, 11), "but not another one");
            r.Frame();
            T.Check(!r.Queue.CastWaits(2, 10), "read");
            r.Arrive(12, Stop, Press(12, "Skill2", Stop));
            T.Check(!r.Queue.CastWaits(2, 12), "it did nothing at its player");
        }

        // moments-random 2026-12-28_13-31-11, 113.3 s: held through a signature, cast at its end and let go 10 ms later. The copy was 70 ms behind.
        [Test]
        private static void AHeldButtonLastsUntilItsCastHasBegun()
        {
            foreach (byte casts in new byte[] { 0, 1, 2 })
            {
                var r = new Remote();
                r.Arrive(10, Stop, Press(10, "Skill3", Stop)); // nothing yet: a cast is on
                r.Frame();
                r.Arrive(40, Stop, LetGo(40, "Skill3", casts));
                T.Equal(casts > 0 ? 3 : -1, r.Queue.NextEndsTap, $"{casts} casts at its player");
                if (casts == 0) continue;
                T.Check(r.Queue.WaitsForCast(true, 1000) && r.Queue.WaitsForCast(true, 1000 + PressQueue.LoneTapMs - 1), "until it has begun here");
                T.Check(!r.Queue.WaitsForCast(true, 1000 + PressQueue.LoneTapMs), "not for ever");
                r.Frame();
                r.Arrive(50, Stop, Press(50, "Skill3", Stop));
                r.Frame();
                r.Arrive(60, Stop, LetGo(60, "Skill3", casts));
                T.Check(r.Queue.WaitsForCast(true, 5000) && !r.Queue.WaitsForCast(false, 5010), "the next one waits anew, and no longer than it must");
            }
        }

        // refused-cold 2026-12-29_22-56-35: a dash held through a Fireball and let go as its second had begun (26.9 s), and a Fireball tapped right after the slide (10.8 s). Both were missing on the host.
        [Test]
        private static void AButtonThatCastTwiceLastsUntilBothHaveBegun()
        {
            const int Dash = 1, Fireball = 3;
            bool Waits(int skill, byte casts, Reluctant wizard)
            {
                var r = new Remote();
                string button = "Skill" + skill;
                r.Arrive(10, Stop, Press(10, button, Stop));
                r.Frame();
                r.Arrive(40, Stop, LetGo(40, button, casts));
                bool comes = PressTurn.Comes(r.Queue, wizard, r.Wizard, true, 0, 0, out _);
                T.Check(comes || r.Wizard.HeldButtons.Contains(button), "it stays down while it waits");
                return !comes;
            }
            T.Check(Waits(Dash, 2, new Reluctant { Casting = Fireball, Begun = 1 }), "the second is still to come");
            T.Check(!Waits(Dash, 1, new Reluctant { Casting = Fireball, Begun = 1 }), "there was no second");
            T.Check(!Waits(Dash, 2, new Reluctant { Casting = Dash, Begun = 2 }), "both have begun");
            T.Check(!Waits(Fireball, 3, new Reluctant { Casting = Fireball, Begun = 1 }), "casts in a row have a rule of their own");
            T.Check(Waits(Fireball, 1, new Reluctant { Slides = true }), "it slides yet");
            T.Check(!Waits(Fireball, 1, new Reluctant { Slides = true, Begun = 1 }), "it has cast");
            T.Check(!Waits(Fireball, 1, new Reluctant()), "it stands, and takes the press itself");
        }

        // moments-random 2026-12-28_13-44-49: a dash and an arcana tapped in one frame in the middle of a cast. One guest showed the dash, the other the arcana, the host neither.
        [Test]
        private static void APressThatDidNothingIsKnown()
        {
            var r = new Remote();
            var press = Press(10, "Skill2", Stop);
            press.Casts = 1;
            r.Arrive(10, Stop, press);
            r.Frame();
            T.Check(!r.Queue.NothingYet(2), "a cast");
            r.Arrive(20, Stop, Press(20, "Skill2", Stop));
            T.Check(!r.Queue.NothingYet(2), "its turn has not come");
            r.Frame();
            T.Check(r.Queue.NothingYet(2) && !r.Queue.NothingYet(3), "nothing yet");
            var both = Press(30, "Skill1", Stop);
            both.Pressed |= Press(30, "Skill4", Stop).Pressed;
            r.Arrive(30, Stop, both);
            r.Frame();
            T.Check(r.Queue.NothingYet(1) && r.Queue.NothingYet(4), "two in one frame");
        }

        // The release of a held button is no end of a tap that came after it, and the other way round.
        [Test]
        private static void ATapStillWaitsAfterTheReleaseOfAHeldButton()
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill3", Stop));
            r.Frame();
            var tap = Press(20, "Skill0", Stop);
            tap.Casts = 1;
            r.Arrive(20, Stop, tap);
            r.Frame();
            r.Arrive(21, Stop, LetGo(21, "Skill3", 1));
            T.Equal(3, r.Queue.NextEndsTap, "the held one");
            T.Check(!r.Queue.WaitsForCast(false, 0), "it has begun");
            r.Frame();
            r.Arrive(22, Stop, LetGo(22, "Skill0", 1));
            T.Equal(0, r.Queue.NextEndsTap, "the tap");
            T.Check(r.Queue.WaitsForCast(true, 100), "it waits");

            r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill3", Stop));
            r.Frame(ignorePresses: true);
            r.Arrive(40, Stop, LetGo(40, "Skill3", 1));
            T.Equal(-1, r.Queue.NextEndsTap, "a press that a stun swallowed");
        }

        [Test]
        private static void OnlyTheReleaseOfThatButtonWaits()
        {
            var r = new Remote();
            var press = Press(10, "Skill0", Stop);
            press.Casts = 1;
            r.Arrive(10, Stop, press);
            r.Frame();
            r.Arrive(11, Stop, Release(11, "Skill2", Stop));
            T.Equal(-1, r.Queue.NextEndsTap, "another button");
            r.Frame();
            r.Arrive(12, Stop, LetGo(12, "Skill0", 1));
            T.Equal(0, r.Queue.NextEndsTap, "this one");
            T.Check(!r.Queue.WaitsForCast(false, 0), "begun");
            r.Frame();

            r.Arrive(20, Stop, press);
            r.Frame(ignorePresses: true);
            r.Arrive(21, Stop, LetGo(21, "Skill0", 1));
            T.Equal(-1, r.Queue.NextEndsTap, "a press that a stun swallowed");
            r.Frame();

            r.Arrive(30, Stop, press);
            r.Frame();
            r.Queue.LetGo(new HashSet<string> { "Skill0" });
            T.Equal(-1, r.Queue.NextEndsTap, "the player is gone");
        }

        // A guest's copy leaves such a press out in the last moment of a cooldown (PlayerStateSync.DoesNothing).
        [Test]
        private static void APressThatDidNothingAtItsPlayerIsKnown()
        {
            int Idle(byte casts, params string[] buttons)
            {
                var r = new Remote();
                var press = Press(10, buttons[0], Stop);
                press.Pressed = InputState.MaskOf(new HashSet<string>(buttons));
                press.Casts = casts;
                r.Arrive(10, Stop, press);
                return r.Queue.NextIdle;
            }
            T.Equal(2, Idle(0, "Skill2"), "no cast there");
            T.Equal(-1, Idle(1, "Skill2"), "a cast");
            T.Equal(-1, Idle(0, "Skill2", "Skill3"), "two at once: one of them may have worked");
            var full = new Remote();
            for (ushort seq = 1; seq <= PressQueue.Most; seq++) full.Arrive(seq, Stop, Press(seq, "Skill3", Stop));
            full.Arrive(20, Stop, Press(20, "Skill2", Stop));
            for (int i = 1; i < PressQueue.Most; i++) full.Frame();
            T.Equal(-1, full.Queue.NextIdle, "joined with another press");
        }

        // Frames until the wizard sees a tap of Skill4 that did nothing at its player, while Skill5 is held.
        private static int FramesUntilTheTap(int heldBeginsMs, byte casts = 0, int start = 1000)
        {
            var r = new Remote();
            r.Arrive(10, Stop, Press(10, "Skill5", Stop));
            r.Frame();
            var tap = Press(11, "Skill4", Stop);
            tap.Casts = casts;
            r.Arrive(11, Stop, tap);
            r.Arrive(12, Stop, Release(12, "Skill4", Stop));
            for (int frame = 0; frame < 100; frame++)
            {
                if (r.Queue.WaitsForHeld(frame * 20 < heldBeginsMs, unchecked(start + frame * 20)))
                {
                    T.Check(r.Wizard.HeldButtons.Contains("Skill5") && !r.Wizard.HeldButtons.Contains("Skill4"), "only the held one is down");
                    continue;
                }
                r.Frame();
                T.Equal("Skill4", r.Sees, "it is never lost");
                r.Frame();
                T.Check(r.Wizard.ReleasedButtons.Contains("Skill4"), "and let go after it");
                return frame;
            }
            return -1;
        }

        // moments-random 2026-12-28_12-35-13, 131.5 s: Whirlwind on the host, Freezing Lunge at its player.
        [Test]
        private static void ATapThatDidNothingComesAfterTheArcanaThatWasHeld()
        {
            T.Equal(0, FramesUntilTheTap(0), "it has begun, or was not cast at its player: no delay");
            T.Equal(2, FramesUntilTheTap(40), "until then");
            T.Equal((PressQueue.HeldMs + 19) / 20, FramesUntilTheTap(5000), "not for ever");
            T.Equal(2, FramesUntilTheTap(40, start: int.MaxValue - 30), "the clock wraps");
            T.Equal(0, FramesUntilTheTap(5000, casts: 1), "a cast at its player goes first there too");
        }

        // Read in the code, no recording shows it: an arcana held through a dash, a tap as it goes off again.
        [Test]
        private static void AHeldArcanaComesFirstEachTimeItIsCast()
        {
            T.Check(PressTurn.HeldIsToCome(0, true, false, false) && PressTurn.HeldIsToCome(0, false, true, true), "its first cast, as before");
            T.Check(!PressTurn.HeldIsToCome(0, false, false, false), "it was not cast there");
            T.Check(PressTurn.HeldIsToCome(1, false, false, true), "its second: the wizard here still slides");
            T.Check(PressTurn.HeldIsToCome(2, false, false, true), "its third");
            T.Check(!PressTurn.HeldIsToCome(1, false, false, false), "there is no second");
            T.Check(!PressTurn.HeldIsToCome(1, true, false, false), "what waited was the first");
            T.Check(!PressTurn.HeldIsToCome(1, false, true, true), "in a cast the tap waits for its own word");
        }

        // The number of casts goes with the button that is let go, if there is one; what the press did stands beside it.
        [Test]
        private static void APressBesideAReleaseSaysWhatItDidItself()
        {
            var r = new Remote();
            var both = Press(10, "Skill3", Stop);
            both.Released = InputState.MaskOf(new HashSet<string> { "Skill0" });
            both.Casts = 2;
            r.Arrive(10, Stop, both);
            T.Equal(-1, r.Queue.NextCast, "two casts of Skill0, and Skill3 did nothing");
            T.Equal(3, r.Queue.NextIdle, "it did nothing");
            r.Frame();
            both.Seq = 11;
            both.Beside = InputState.Signed(0, 1, 3);
            r.Arrive(11, Stop, both);
            T.Check(r.Queue.NextCast == 3 && r.Queue.NextSigns, "it was the signature");
            var tap = Press(12, "Skill3", Stop);
            tap.Released = tap.Pressed;
            tap.Casts = tap.Beside = 1;
            r.Frame();
            r.Arrive(12, Stop, tap);
            T.Equal(3, r.Queue.NextCast, "down and up at once");
        }

        [Test]
        private static void SomebodyWhoIsGoneOwesNothing()
        {
            foreach (bool left in new[] { true, false })
            {
                var r = new Remote();
                r.Arrive(10, Stop, Press(10, "Skill0", Stop));
                r.Frame();
                r.Arrive(20, Stop, LetGo(20, "Skill0", 2));
                if (left) r.Queue.LetGo(new HashSet<string>()); else r.Queue.Clear();
                T.Equal(0, r.Queue.CastsOwed(0, 0), left ? "left" : "session over");
            }
        }

        [Test]
        private static void AWizardThatStopsToCastSeesThePressWithTheStop()
        {
            foreach (ushort start in new ushort[] { 10, 65534, 65535 }) // the number wraps
            {
                var r = new Remote();
                r.Wizard.Seq = (ushort)(start - 1);
                r.Arrive(start, Right);
                ushort press = (ushort)(start + 1);
                r.Arrive(press, Stop, Press(press, "Skill1", Stop));
                T.Check(r.Wizard.MoveVector.Equals(Right), "still runs while the press waits");
                T.Equal((ushort)(press - 1), r.Queue.Met(r.Wizard.Seq), "has not met the press");
                r.Frame();
                T.Equal("Skill1", r.Sees, "the press");
                T.Check(r.Wizard.MoveVector.Equals(Stop), "and the stop, in one frame");
                T.Equal(press, r.Queue.Met(r.Wizard.Seq), "has met it");
            }
        }

        // spells-lightning 2026-12-27_16-07-33, 35.2 s: the host dashed to the right past a knight and its player aimed back at
        // once. That input came between the wizard's turn for the press and its Update, and the copy dashed to the left.
        [Test]
        private static void ADashGoesWhereThePlayerWalkedAtThePress()
        {
            var r = new Remote();
            r.Arrive(1, Right);
            r.Arrive(2, Right, Press(2, "Skill1", Right));
            r.Frame();
            r.Arrive(3, Left); // still in this frame
            T.Equal("Skill1", r.Sees, "the press is seen in this frame");
            T.Check(r.Wizard.MoveVector.Equals(Left), "the newer movement is there already");
            T.Check(r.Queue.PressMove.Equals(Right), "the dash goes where the player walked");
        }

        [Test]
        private static void ALaterStopWaitsForAnOlderPress()
        {
            var r = new Remote();
            r.Arrive(1, Right);
            r.Arrive(2, Right, Press(2, "Skill1", Right));
            r.Arrive(3, Stop); // in the same frame
            T.Check(r.Wizard.MoveVector.Equals(Right), "the press comes first");
            r.Frame();
            T.Equal("Skill1", r.Sees, "the press");
            r.Arrive(4, Stop);
            T.Check(r.Wizard.MoveVector.Equals(Stop), "then the stop");
        }

        [Test]
        private static void APressThatALostMessageDelayedComesFirstToo()
        {
            var r = new Remote();
            r.Arrive(1, Right);
            r.Arrive(3, Stop, Press(2, "Skill1", Right)); // 2 was lost, 3 repeats its press
            T.Check(r.Wizard.MoveVector.Equals(Right), "still runs");
            r.Frame();
            T.Equal("Skill1", r.Sees, "the press");
        }

        [Test]
        private static void EveryPressHasItsOwnFrame()
        {
            var r = new Remote();
            r.Arrive(3, Up, Press(1, "Skill0", Right), Release(2, "Skill0", Right), Press(3, "Skill0", Up));
            r.Frame();
            T.Equal("Skill0", r.Sees, "first");
            r.Frame();
            T.Equal("", r.Sees, "released");
            T.Check(r.Wizard.ReleasedButtons.Contains("Skill0"), "the release");
            r.Frame();
            T.Equal("Skill0", r.Sees, "second");
            T.Check(r.Wizard.MoveVector.Equals(Up) && r.Queue.PressAim.Equals(Up), "with its own movement and aim");
        }

        // A held arcana goes as its button comes up. The player let go while it aimed to the right and turned at once; both came in one message.
        [Test]
        private static void AReleaseHasTheAimOfItsOwnMoment()
        {
            var r = new Remote();
            r.Arrive(1, Right, Press(1, "Skill2", Right));
            r.Frame();
            var release = Release(4, "Skill2", Right);
            release.Aim = Right;
            r.Arrive(5, Up, release, Press(5, "Skill3", Up)); // aims up since
            r.Frame();
            T.Check(r.Wizard.ReleasedButtons.Contains("Skill2") && r.Queue.PressAim.Equals(Right), "that of the release, not of what came after it");
        }

        [Test]
        private static void AnIgnoredPressStillMovesAndReleases()
        {
            var r = new Remote();
            var both = Press(1, "Skill1", Right);
            both.Released = InputState.MaskOf(new HashSet<string> { "Skill0" });
            r.Arrive(1, Right, both);
            r.Frame(true);
            T.Equal("", r.Sees, "no press");
            T.Check(r.Wizard.ReleasedButtons.Contains("Skill0") && r.Wizard.MoveVector.Equals(Right), "but the rest");
        }

        [Test]
        private static void ABurstLosesNoRelease()
        {
            var r = new Remote();
            var burst = new List<InputStreams.Edge>();
            for (ushort seq = 1; seq <= PressQueue.Most + 1; seq++) burst.Add(Press(seq, "Skill1", Right));
            burst.Add(Release(PressQueue.Most + 2, "Skill1", Stop));
            T.Equal(2, r.Arrive(PressQueue.Most + 2, Stop, burst.ToArray()), "joined");
            for (int i = 0; i < PressQueue.Most; i++) r.Frame();
            T.Check(r.Wizard.ReleasedButtons.Contains("Skill1") && r.Queue.Count == 0, "the release came with the last");
        }

        [Test]
        private static void WhoIsGoneLetsGoOfEverything()
        {
            var r = new Remote();
            r.Arrive(5, Right, Press(5, "Skill1", Right));
            r.Queue.LetGo(new HashSet<string> { "Skill0" });
            r.Wizard.Seq = 0;
            r.Frame();
            T.Equal("", r.Sees, "no press");
            T.Check(r.Wizard.ReleasedButtons.SetEquals(new[] { "Skill0", "Skill1" }), "held and waiting ones");
        }

        // The dice of a cast go by this number, so it must be the one that the player's own screen has.
        [Test]
        private static void TheLastPressOfAButtonIsTheOneWhoseTurnHasCome()
        {
            var one = new Remote();
            T.Equal((ushort)0, one.Queue.LastPress(0), "none yet");
            one.Arrive(12, Stop, Press(10, "Skill0", Stop), Press(11, "Skill1", Stop), Press(12, "Interact", Stop));
            T.Equal((ushort)0, one.Queue.LastPress(0), "still waiting");
            one.Frame();
            T.Equal((ushort)10, one.Queue.LastPress(0), "first");
            T.Equal((ushort)0, one.Queue.LastPress(1), "other button");
            one.Frame(ignorePresses: true);
            T.Equal((ushort)11, one.Queue.LastPress(1), "also one that met a stun");
            T.Equal((ushort)10, one.Queue.LastPress(0), "another button changes nothing");
        }

        [Test]
        private static void APressThatHadToJoinAnotherKeepsItsNumber()
        {
            var one = new Remote();
            for (ushort seq = 1; seq < PressQueue.Most; seq++) one.Arrive(seq, Stop, Release(seq, "Skill0", Stop));
            one.Arrive(20, Stop, Press(20, "Skill0", Stop));
            one.Arrive(21, Stop, Release(21, "Skill0", Stop));
            for (int i = 0; i < PressQueue.Most; i++) one.Frame();
            T.Equal((ushort)20, one.Queue.LastPress(0), "number");
        }

        // A tap, a slow message, and then the player's game stands still: "still down" was 0.03 s old when it came.
        [Test]
        private static void OldNewsCountsAsOld()
        {
            foreach (int start in new[] { 1000, int.MaxValue - 200 }) // the clock wraps
            {
                var queue = new PressQueue();
                int now = start;
                ushort seq = 0;
                for (int i = 0; i < 20; i++) queue.Heard(now = unchecked(now + 17), ++seq);
                queue.Heard(now = unchecked(now + 47), ++seq); // one input for the time of nearly three
                T.Check(!queue.IsSilent(now), "30 ms are not silence yet");
                T.Check(queue.IsSilent(unchecked(now + 34)), "but 64 are");
                queue.Heard(now = unchecked(now + 17), ++seq);
                T.Check(!queue.IsSilent(unchecked(now + 34)), "the next one came in time");
                queue.Heard(now = unchecked(now + 67), seq += 4);
                T.Check(!queue.IsSilent(unchecked(now + 34)), "three were lost, and this one is not old");
            }
        }

        // The meter fills on the host a moment before the player knows of it.
        [Test]
        private static void OnlyAPressThatSaysSoIsForTheSignature()
        {
            PressQueue After(byte casts, bool leftOut = false, string also = "Skill3")
            {
                var r = new Remote();
                var press = Press(10, "Skill3", Stop);
                press.Pressed |= InputState.MaskOf(new HashSet<string> { also });
                press.Casts = casts;
                r.Arrive(10, Stop, press);
                r.Queue.Next(r.Wizard, leftOut);
                return r.Queue;
            }
            byte cast = (byte)InputState.CastByPress(true, 0), signature = InputState.Signed(0, cast, 3);
            T.Check(!After(cast).WasSignature(3), "the ordinary one");
            T.Check(After(signature).WasSignature(3), "the signature");
            T.Check(!After(signature).WasSignature(1), "of that button only");
            T.Check(After(signature, also: "Skill1").WasSignature(3) && !After(signature, also: "Skill1").WasSignature(1), "two at once");
            T.Check(!After(0).WasSignature(3) && After(0).WasIdle(3) && !After(cast).WasIdle(3), "it did nothing at once");
            T.Check(!After(InputState.ByFallen).WasSignature(3), "of one that lies there");
            var queue = After(signature, leftOut: true);
            T.Check(!queue.WasSignature(3), "met a stun here");
            queue.Repeats(3);
            T.Check(queue.WasSignature(3), "the host's wizard casts with it all the same");
            var wizard = new InputState { PressedButtons = { "Skill1", "Interact" }, ReleasedButtons = { "Skill2" } };
            queue.Repeat(wizard, 3);
            T.Check(wizard.PressedButtons.SetEquals(new[] { "Skill3", "Interact" }), "no other arcana in the frame of the repeated one");
            queue.StartFrame(wizard);
            T.Check(wizard.PressedButtons.SetEquals(new[] { "Skill1" }) && wizard.ReleasedButtons.Count == 0, "that one comes in the next");
            queue.StartFrame(wizard);
            T.Equal(0, wizard.PressedButtons.Count, "once");
            queue.Clear();
            T.Check(!queue.WasSignature(3), "forgotten with the session");
        }

        // Pressed during another cast, and down for long enough to begin the next one there: the release says so.
        [Test]
        private static void AReleaseAfterALateCastWaitsForIt()
        {
            int Ends(byte casts, bool leftOut)
            {
                var r = new Remote();
                r.Arrive(10, Stop, Press(10, "Skill2", Stop));
                r.Frame(leftOut);
                r.Arrive(20, Stop, LetGo(20, "Skill2", casts));
                return r.Queue.NextEndsTap;
            }
            T.Equal(2, Ends(1, false), "it was a cast in the end");
            T.Equal(-1, Ends(0, false), "it never was");
            T.Equal(-1, Ends(InputState.ByFallen, false), "a ghost's");
            T.Equal(-1, Ends(1, true), "the wizard here never got the press");
        }

        // A wizard here for which there is every reason to wait, for ever.
        private sealed class Reluctant : IPressTaker
        {
            public bool Loadouts, Flies, Stunned, Cold, Shots, Cast, Held;
            public StunnedInput.Fate FateOf(ushort seq, ushort blow, int signature) => Refused ? StunnedInput.Fate.Ignored : StunnedInput.Fate.Works;
            public bool Fallen, Refused;
            public bool IsFallen => Fallen;
            public byte Loadout => (byte)(Loadouts ? 1 : 2);
            public bool FliesBack => Flies;
            public bool IsStunned => Stunned;
            public bool EndsItsStun(int signature) => false;
            public ushort LastBlow => 0;
            public ushort RecentBlow => 0;
            public void Casts(int skill) { }
            public int ColdRestMs(int skill) => Cold ? 50 : 0;
            public bool OwesShots(int shots) => Shots;
            public bool FireNow() => false;
            public int Casting = -1, Begun;
            public bool Slides;
            public bool IsStillToCast(int skill, int casts) => Cast || PressTurn.IsStillToCast(Casting, Slides, skill, Begun, casts);
            public bool HeldIsToCome(int but, bool inTheAir) => Held;
            public bool DoesNothing(int idle, ushort seq) => false;
        }

        // moments-random 2026-12-28_21-48-08, 120.1 s: five emotes of a ghost on the host's and on its own player's screen, none on the third.
        [Test]
        private static void AGhostAnswersOnEveryScreen()
        {
            StunnedInput.Fate? Turn(bool host, bool byFallen, bool fallen, bool held = false)
            {
                var r = new Remote();
                var press = Press(10, "Skill0", Stop);
                if (byFallen) press.Casts = InputState.ByFallen;
                r.Arrive(10, Stop, press);
                // As a fallen wizard is told of: every press did nothing.
                bool comes = PressTurn.Comes(r.Queue, new Reluctant { Refused = true, Fallen = fallen, Stunned = held, Held = held, Loadouts = held }, r.Wizard, host, 0, 0, out var fate);
                return comes ? fate : (StunnedInput.Fate?)null;
            }
            T.Equal(StunnedInput.Fate.Works, Turn(false, true, true), "a friend's ghost on a guest's screen");
            T.Equal(StunnedInput.Fate.Works, Turn(false, true, true, true), "whatever the wizard would wait for");
            T.Equal(StunnedInput.Fate.Works, Turn(true, true, true, true), "on the host's");
            T.Equal(StunnedInput.Fate.Ignored, Turn(false, true, false), "it still stands here: no cast by a press for the ghost");
            T.Equal(StunnedInput.Fate.Ignored, Turn(false, false, true), "made while it lived");
        }

        // Milliseconds until the turn of a press comes, which stands beside the release of a tap. idle: it did nothing at its player.
        private static int Waits(Reluctant wizard, bool idle, int more = 0)
        {
            var r = new Remote();
            var tap = Press(10, "Skill1", Stop);
            tap.Casts = 1;
            r.Arrive(10, Stop, tap);
            r.Frame();
            for (int one = 0; one <= more; one++)
            {
                var both = PressWith(2, (ushort)(12 + one), "Skill2");
                both.Released = one == 0 ? InputState.MaskOf(new HashSet<string> { "Skill1" }) : (ushort)0;
                if (one == 0) (both.Casts, both.Beside) = ((byte)1, (byte)(idle ? 0 : 2));
                else both.Casts = (byte)(idle ? 0 : 2);
                r.Arrive(both.Seq, Stop, both);
            }
            for (int ms = 0, met = 0; ms < 20000; ms++)
            {
                if (!PressTurn.Comes(r.Queue, wizard, r.Wizard, true, ms, ms, out _)) continue;
                if (met++ == more) return ms;
                r.Frame();
            }
            return -1;
        }

        // Each clock ran anew when its wait had ended by it and another reason still held the same press: with two reasons it was never over.
        [Test]
        private static void EveryWaitEndsAndAllTogetherAsWell()
        {
            foreach (bool idle in new[] { false, true })
            {
                int every = Waits(new Reluctant { Loadouts = true, Flies = true, Stunned = true, Cold = true, Shots = true, Cast = true, Held = true }, idle);
                T.Check(every > 0 && every <= PressQueue.LoadoutMs + PressQueue.LandMs + PressQueue.StunMs + PressQueue.LongestColdMs + PressQueue.ShotMs + PressQueue.TapMs + PressQueue.HeldMs, $"all of them: {every} ms");
            }
            T.Equal(0, Waits(new Reluctant(), false), "no reason");
            T.Equal(PressQueue.LongestColdMs, Waits(new Reluctant { Cold = true }, false), "a cooldown");
            T.Equal(PressQueue.LongestColdMs + PressQueue.ShotMs + PressQueue.TapMs, Waits(new Reluctant { Cold = true, Shots = true, Cast = true }, false), "each once");
            T.Equal(PressQueue.TapMs + PressQueue.HeldMs, Waits(new Reluctant { Cast = true, Held = true }, true), "each once");
        }

        // Review of version 619: the first tap waited its time out, and the next one, right behind it, did not wait at all.
        [Test]
        private static void EveryPressHasAClockOfItsOwn()
        {
            // And the frame between them.
            T.Equal(2 * PressQueue.HeldMs + 1, Waits(new Reluctant { Held = true }, true, 1), "after a held arcana");
            T.Equal(2 * PressQueue.StunMs + 1, Waits(new Reluctant { Stunned = true }, false, 1), "in a stun");
            T.Equal(2 * PressQueue.LandMs + 1, Waits(new Reluctant { Flies = true }, false, 1), "in a flight");
            T.Equal(2 * PressQueue.LongestColdMs + 1, Waits(new Reluctant { Cold = true }, false, 1), "for a cooldown");
            T.Equal(2 * PressQueue.ShotMs + 1, Waits(new Reluctant { Shots = true }, false, 1), "for a shot");
        }

        // An arcana that goes on while its button is down did so for up to 0.6 s longer.
        [Test]
        private static void OtherButtonsGoUpWhileATapWaits()
        {
            var r = new Remote();
            r.Arrive(9, Stop, Press(9, "Skill3", Stop));
            r.Frame();
            var tap = Press(10, "Skill1", Stop);
            tap.Casts = 1;
            r.Arrive(10, Stop, tap);
            r.Frame();
            var wizard = new Reluctant { Cast = true };
            r.Arrive(12, Stop, LetGo(12, "Skill1", 1));
            r.Arrive(14, Right, LetGo(14, "Skill3", 0));
            r.Arrive(16, Right, Press(16, "Skill3", Right));
            r.Arrive(17, Right, LetGo(17, "Skill3", 0));
            r.Queue.StartFrame(r.Wizard);
            T.Check(!PressTurn.Comes(r.Queue, wizard, r.Wizard, true, 0, 0, out _), "the release of the tap waits");
            T.Check(r.Wizard.HeldButtons.SetEquals(new[] { "Skill1" }) && r.Wizard.ReleasedButtons.SetEquals(new[] { "Skill3" }), "the other button is up");
            T.Check(r.Wizard.MoveVector.x == Stop.x, "the movement waits");
            T.Equal((ushort)11, r.Queue.Met(17), "and so does the word that this input was met");
            r.Queue.StartFrame(r.Wizard);
            T.Check(!PressTurn.Comes(r.Queue, wizard, r.Wizard, true, 1, 1, out _) && r.Wizard.ReleasedButtons.Count == 0, "once");
            r.Frame();
            r.Frame();
            r.Frame();
            T.Check(r.Sees == "Skill3" && r.Wizard.HeldButtons.Contains("Skill3"), "its next press is not lost, nor is it let go too soon");
            r.Frame();
            T.Equal(0, r.Wizard.HeldButtons.Count, "all up");
        }
    }
}
