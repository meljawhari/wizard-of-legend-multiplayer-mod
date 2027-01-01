// Each cast of a copy begins with the hand that it had on its player's own screen.
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ToldHandsTests
    {
        [Test]
        private static void ACastHasTheHandThatItsPlayerSaw()
        {
            foreach (int start in new[] { 1000, int.MaxValue - 50 }) // the clock wraps
            {
                int At(int ms) => unchecked(start + ms);
                ulong Name(int count) => HandWord.NameOf(1, 500, 7, count);
                var told = new ToldHands();
                T.Check(!told.Of(Name(1), 500, At(0), out _, out _) && !told.Of(0, 500, At(0), out _, out _), "nothing yet");
                told.Hear(HandWord.Of(Name(1), true, false), At(0), 501);
                told.Hear(HandWord.Of(Name(2), false, true), At(90), 506);
                told.Hear(HandWord.Of(Name(2), false, true), At(400), 525);
                T.Check(told.Of(Name(1), 500, At(100), out bool before, out bool after) && before && !after, "the first, for a wizard that is late");
                T.Check(told.Of(Name(2), 500, At(100), out before, out after) && !before && after, "the second");
                T.Check(!told.Of(Name(3), 500, At(100), out _, out _), "the third is not told yet");
                T.Check(told.Of(Name(2), 500, At(90 + ToldHands.FreshMs - 1), out _, out _), "just fresh");
                T.Check(!told.Of(Name(2), 500, At(90 + ToldHands.FreshMs), out _, out _), "too old, and said again does not make it new");
            }
        }

        // moments-random 2026-12-30_20-39-04, 134.1 s: a copy 0.12 s behind was still in its Whirlwind, and went by the look of its player's next cast.
        [Test]
        private static void ItsPlayerIsPastACastOnceItHasBegunAnother()
        {
            ulong Whirl = HandWord.NameOf(3, 6879, 7, 1), Next = HandWord.NameOf(2, 6911, 7, 1);
            var told = new ToldHands();
            T.Check(!told.IsPast(Whirl, 6879), "nothing is told");
            told.Hear(HandWord.Of(Whirl, true, true), 0, 6880);
            T.Check(!told.IsPast(Whirl, 6879), "it is in it itself");
            told.Hear(HandWord.Of(Next, true, false), ToldHands.FreshMs + 500, 6956);
            T.Check(told.IsPast(Whirl, 6879), "it has gone on, and a long cast is no reason to forget it");
            T.Check(!told.IsPast(Next, 6911), "but not from the next");
            T.Check(!told.IsPast(HandWord.NameOf(3, 6879, 8, 1), 6879), "one that was never told");
            T.Check(!told.IsPast(0, 6879), "one that has no name");
            T.Check(!told.IsPast(Whirl, 6900), "a word from before its press is another cast's");
        }

        // playthrough-earth 2026-12-30_14-49-56, 348.7 s: press 18323, two swings on the host and three on its player's screen before a parry, two on both after it.
        [Test]
        private static void ASwingBeforeAParryIsNotOwedAfterIt()
        {
            const ushort Press = 18323, Before = 40, Parry = 41;
            var told = new ToldHands();
            T.Equal(-1, told.LastInARow(0, Press, Before, 0), "nothing is told");
            for (int swing = 1; swing <= 3; swing++) told.Hear(HandWord.NameOf(0, Press, Before, swing), swing, (ushort)(Press + 6 * swing));
            T.Check(PressQueue.IsOwed(2, told.LastInARow(0, Press, Before, 2)), "without a parry the third is owed");
            T.Equal(-1, told.LastInARow(0, Press, Parry, 0), "none since the parry");
            for (int swing = 1; swing <= 2; swing++) told.Hear(HandWord.NameOf(0, Press, Parry, swing), 10 + swing, (ushort)(Press + 30 + 6 * swing));
            T.Check(PressQueue.IsOwed(1, told.LastInARow(0, Press, Parry, 1)), "the second after it is owed");
            T.Check(!PressQueue.IsOwed(2, told.LastInARow(0, Press, Parry, 2)), "and no other");
            T.Check(PressQueue.IsOneTooMany(3, told.LastInARow(0, Press, Parry, 3)), "one more is one too many");
            T.Check(!PressQueue.IsOneTooMany(1, -1) && !PressQueue.IsOwed(1, -1), "nothing is told: neither");
            T.Equal(-1, told.LastInARow(0, Press + 200, Parry, 1), "another press");
        }

        // versus-match 2026-12-31_00-43-53, 256.7 s: the first swing with press 13913 after blow 1048 has the name of the seventh with press 14167 after blow 1092. The host's wizard and both
        // friends' copies made a fourth swing, for a player who had made three.
        [Test]
        private static void ACastOfAnOlderPressIsNoneOfThisOne()
        {
            const ushort Press = 14167, Blow = 1092;
            var said = new (ushort Press, ushort Blow, int Count)[]
            {
                (13913, 1048, 1), (13998, 1076, 1), (13998, 1076, 2), (13998, 1076, 3), (13998, 1076, 4), (14082, 1084, 1), (Press, Blow, 1), (Press, Blow, 2), (Press, Blow, 3),
            };
            T.Check(HandWord.NameOf(0, 13913, 1048, 1) != HandWord.NameOf(0, Press, Blow, 7), "in 13 bits the two had one name");
            var told = new ToldHands();
            int at = 0;
            foreach (var (press, blow, count) in said)
            {
                int here = press == Press ? count : 0;
                told.Hear(HandWord.Of(HandWord.NameOf(0, press, blow, count), true, false), at += 100, (ushort)(press + 6 * count));
                T.Equal(here > 0 ? here : -1, told.LastInARow(0, Press, Blow, here), $"after cast {count} of press {press}");
            }
            T.Check(!PressQueue.IsOwed(3, told.LastInARow(0, Press, Blow, 3)), "no fourth is owed");
            T.Check(PressQueue.IsOwed(2, told.LastInARow(0, Press, Blow, 2)), "the third is");
            // The same with a name that is asked for by itself, within the time in which it is fresh.
            var young = new ToldHands();
            young.Hear(HandWord.Of(HandWord.NameOf(0, 13913, 1048, 1), true, false), 0, 13919, CutWord.Of(3, 2));
            T.Check(!young.Of(HandWord.NameOf(0, Press, Blow, 7), Press, 10, out _, out _) && young.CutBy(HandWord.NameOf(0, Press, Blow, 7), Press, 10) == 0, "nor its hand and what it cut short");
            T.Check(young.Of(HandWord.NameOf(0, 13913, 1048, 1), 13913, 10, out _, out _), "its own");
        }

        [Test]
        private static void TheNumbersOfTheInputsStartOver()
        {
            const ushort Press = ushort.MaxValue - 3, Blow = 9;
            var told = new ToldHands();
            told.Hear(HandWord.NameOf(0, Press, Blow, 1), 0, ushort.MaxValue - 1);
            told.Hear(HandWord.NameOf(0, Press, Blow, 2), 100, 5);
            T.Equal(2, told.LastInARow(0, Press, Blow, 1), "a word from after the start");
            told.Hear(HandWord.NameOf(0, 3, Blow, 1), 200, 9);
            T.Equal(1, told.LastInARow(0, 3, Blow, 1), "a press from after the start");
        }

        // landing-cut-versus 2026-12-31_21-52-19, 94.2 s: the word of a Freezing Lunge on button 3 was taken for that of a second Water Dash on button 1, whose press was 31 s old. Both
        // names were 495. The dash button counted as down (HeldCasts.StaysDown), and the copy left its signature for a dash that nobody made.
        [Test]
        private static void ALungeIsNotTheDashOfAnOldPress()
        {
            const ushort DashPress = 3049, LungePress = 4931;
            foreach (ushort blow in new ushort[] { 0, 200, 65535 })
            {
                var told = new ToldHands();
                told.Hear(HandWord.OfDash(HandWord.NameOf(1, DashPress, (ushort)(blow - 90), 1), true, false), 0, DashPress);
                told.Hear(HandWord.Of(HandWord.NameOf(3, LungePress, blow, 1), true, false), 31000, LungePress, CutWord.Of(2, 1));
                var dash = new CastCount();
                ulong next = dash.Next(1, DashPress, blow);
                T.Check(!told.Of(next, DashPress, 31020, out _, out _), "no dash has begun");
                T.Equal((byte)0, told.CutBy(next, DashPress, 31020), "nor cut anything short");
                T.Equal(-1, told.LastInARow(1, DashPress, blow, 0), "nor is one owed");
                T.Check(told.Of(HandWord.NameOf(3, LungePress, blow, 1), LungePress, 31020, out _, out _), "the lunge has");
            }
        }

        // A long fight: six buttons, held or tapped, with blows in between, over more than one round of the numbers of the inputs. At every cast a copy asks for the next one of each button, with
        // the last press of that button, however old. Only the very cast that was said may answer.
        [Test]
        private static void InALongFightNoCastIsTakenForAnother()
        {
            for (int seed = 1; seed <= 4; seed++)
            {
                var dice = new System.Random(seed);
                var told = new ToldHands();
                var last = new ushort[InputState.Skills];
                var saidName = new Dictionary<ulong, long>(); // name, and the cast that it was
                int input = 60000, blow = 65500, nowMs = 0;
                for (long cast = 1; cast <= 20000; cast++)
                {
                    int skill = dice.Next(InputState.Skills);
                    input += dice.Next(5, 60);
                    nowMs += 300;
                    if (dice.Next(3) == 0) blow += dice.Next(1, 4);
                    ushort press = last[skill] = (ushort)System.Math.Max(1, input & 0xFFFF), at = (ushort)blow;
                    int count = dice.Next(4) == 0 ? dice.Next(1, 200) : 1;
                    ulong name = HandWord.NameOf(skill, press, at, count);
                    told.Hear(HandWord.Of(name, dice.Next(2) == 0, dice.Next(2) == 0), nowMs, press);
                    for (int other = 0; other < InputState.Skills; other++)
                        for (int next = 1; next <= 3; next++)
                        {
                            if (last[other] == 0) continue;
                            ulong asked = HandWord.NameOf(other, last[other], at, next);
                            if (told.Of(asked, last[other], nowMs, out _, out _))
                                T.Check(saidName.ContainsKey(asked) || asked == name, $"seed {seed}, cast {cast}: button {skill} said, and cast {next} of button {other} heard, which was never made");
                        }
                    if (saidName.TryGetValue(name, out long before)) T.Check(cast - before > 1000, $"seed {seed}: cast {cast} has the name of cast {before}");
                    saidName[name] = cast;
                }
            }
        }

        // While a button is held, no two casts share a name, however many blows come in between.
        [Test]
        private static void NoTwoCastsOfOnePressShareAName()
        {
            for (int blows = 1; blows <= 200; blows++)
                for (int first = 1; first <= 1 + 2 * ToldHands.Near; first++)
                    for (int second = 1; second <= 1 + 2 * ToldHands.Near; second++)
                        T.Check(HandWord.NameOf(0, 500, 9, first) != HandWord.NameOf(0, 500, (ushort)(9 + blows), second), $"cast {first}, and cast {second} {blows} blows later");
        }

        // A held arcana goes on after a dash that cut it short: the copy that had made one throw fewer before it counts on from its player's number.
        [Test]
        private static void ACopyCountsOnFromItsPlayersNumberAfterADash()
        {
            const ushort Press = 700, Blow = 3;
            ulong Throw(int number) => HandWord.NameOf(2, Press, Blow, number);
            ulong dash = HandWord.NameOf(1, 730, Blow, 1);
            var told = new ToldHands();
            foreach (ulong word in new[] { Throw(1), Throw(2), Throw(3), dash }) told.Hear(HandWord.Of(word, true, false), 0, 730);
            T.Equal(0, told.NumberAfter(dash, 2, Press, Blow, 3), "not told yet");
            told.Hear(Throw(4), 0, 750);
            T.Equal(4, told.NumberAfter(dash, 2, Press, Blow, 3), "the first after the dash");
            T.Equal(3, told.LastInARow(2, Press, Blow, 2), "a copy that is still before the dash: up to the dash");
            var count = new CastCount();
            count.Next(2, Press, Blow);
            count.Next(2, Press, Blow);
            count.GoOnAt(Press, Blow, 4);
            T.Equal(Throw(4), count.Next(2, Press, Blow), "the same name");
            T.Equal(4, count.Since(Press, Blow), "and number");
            T.Check(!PressQueue.IsOwed(4, told.LastInARow(2, Press, Blow, 4)), "nothing is owed");
            T.Equal(0, count.Since(Press, Blow + 1), "a blow: from the start");
        }

        [Test]
        private static void AWordKeepsNameAndHandsApart()
        {
            for (int press = 1; press < 65536; press += 7)
            {
                ulong name = HandWord.NameOf(press % 6, (ushort)press, (ushort)(press * 3), press % 9);
                for (int hands = 0; hands < 4; hands++)
                    T.Equal(name, HandWord.NameIn(HandWord.Of(name, (hands & 1) != 0, (hands & 2) != 0)), $"press {press}, hands {hands}");
            }
            T.Equal(0UL, HandWord.Of(HandWord.NameOf(1, 0, 7, 1), true, true), "a press that is not known says nothing");
            var told = new ToldHands();
            told.Hear(0, 100, 1);
            T.Check(!told.Of(HandWord.NameOf(1, 1, 0, 1), 1, 110, out _, out _), "no word at all");
        }

        // After a blow the player's own wizard has cast more often than its copy, and both go on with the button held.
        [Test]
        private static void CastsAreCountedFromTheLastPressOrBlow()
        {
            CastCount own = default(CastCount), copy = default(CastCount);
            for (int i = 0; i < 5; i++) own.Next(1, 500, 7);
            for (int i = 0; i < 3; i++) copy.Next(1, 500, 7);
            T.Check(own.Next(1, 500, 7) != copy.Next(1, 500, 7), "one is ahead");
            T.Equal(own.Next(1, 500, 8), copy.Next(1, 500, 8), "the first after the blow");
            T.Equal(own.Next(1, 500, 8), copy.Next(1, 500, 8), "the second");
            T.Equal(own.Next(1, 512, 8), copy.Next(1, 512, 8), "another press");
        }

        // 60 inputs a second; the fastest arcana begins again every 90 ms.
        [Test]
        private static void NoTwoFreshCastsShareAName()
        {
            const int Fresh = ToldHands.FreshMs * 60 / 1000;
            foreach (ushort press in new ushort[] { 100, 65500 })
                for (int later = 0; later <= Fresh; later++)
                    for (int blows = 0; blows <= 3; blows++)
                        for (int first = 1; first <= 17; first++)
                            for (int second = 1; second <= 17; second++)
                                if (later != 0 || blows != 0 || first != second)
                                    T.Check(HandWord.NameOf(1, press, 9, first) != HandWord.NameOf(1, (ushort)(press + later), (ushort)(9 + blows), second),
                                        $"cast {first} of {press}, and cast {second} of the press {later} inputs and {blows} blows later");
        }

        // Two buttons that go down with one input, or shortly one after the other.
        [Test]
        private static void TheWordOfOneButtonIsNotAnothers()
        {
            const int Fresh = ToldHands.FreshMs * 60 / 1000;
            for (int one = 0; one < InputState.Skills; one++)
                for (int other = 0; other < InputState.Skills; other++)
                {
                    if (one == other) continue;
                    for (int first = 1; first <= 17; first++)
                        for (int second = 1; second <= 17; second++)
                            T.Check(HandWord.NameOf(one, 500, 9, first) != HandWord.NameOf(other, 500, 9, second), $"cast {first} of button {one}, and cast {second} of button {other}");
                    for (int later = 0; later <= Fresh; later++)
                        for (int blows = 0; blows <= 1; blows++)
                            T.Check(HandWord.NameOf(one, 500, 9, 1) != HandWord.NameOf(other, (ushort)(500 + later), (ushort)(9 + blows), 1), $"buttons {one} and {other}, {later} inputs and {blows} blows later");
                }
        }

        [Test]
        private static void TheWordTravelsWithEveryInput()
        {
            var sent = new InputState { Slot = 2, Seq = 9, Hand = HandWord.Of(HandWord.NameOf(5, 0xFFFE, 0xABCD, 1023), true, false), Cut = CutWord.Of(5, 7) };
            var stream = new System.IO.MemoryStream();
            sent.Write(new System.IO.BinaryWriter(stream), 0xFFFF);
            T.Equal(InputState.WireSize, (int)stream.Length, "size");
            stream.Position = 0;
            var back = InputState.Read(new System.IO.BinaryReader(stream));
            T.Equal(sent.Hand, back.Hand, "hand");
            T.Equal(sent.Cut, back.Cut, "what it cut short");
        }

        // A dash held through the signature of Frost Swing begins between two swings: its press said that no swing had been made, and a copy that was behind lacked one.
        [Test]
        private static void TheCastSaysHowManyStepsItCutShort()
        {
            const int Swings = 2, Dash = 1;
            var told = new ToldHands();
            ulong first = HandWord.NameOf(Dash, 500, 7, 1), second = HandWord.NameOf(Dash, 560, 7, 1);
            T.Equal((byte)0, told.CutBy(first, 500, 100), "not told yet");
            told.Hear(HandWord.Of(first, true, false), 100, 501, CutWord.Of(Swings, 4));
            told.Hear(HandWord.Of(second, true, false), 900, 561);
            byte word = told.CutBy(first, 500, 1000);
            T.Equal(1, CutWord.Missing(word, Swings, 3, unread: false), "a copy that is one behind makes one");
            T.Equal(3, CutWord.Missing(word, Swings, 1, unread: false), "and three if it stood still");
            T.Equal(0, CutWord.Missing(word, Swings, 3, unread: true), "the one that it is just making counts");
            T.Equal(0, CutWord.Missing(word, Swings, 4, false) + CutWord.Missing(word, Swings, 6, false), "none that is level or ahead");
            T.Equal(0, CutWord.Missing(word, Swings + 1, 0, false), "nor one that casts something else");
            T.Equal((byte)0, told.CutBy(second, 560, 1000), "the next dash cut nothing short");
            T.Equal((byte)0, told.CutBy(first, 500, 100 + ToldHands.FreshMs), "too old");
        }

        // moments-random-versus 2026-12-29_21-53-22, 208.7 s: the dash came after two axes on its player's own screen and on the host, and after three on a friend's.
        [Test]
        private static void ACopyThatIsAheadHasMoreStepsThanTheWord()
        {
            const int Axe = 3;
            byte two = CutWord.Of(Axe, 2), none = CutWord.Of(Axe, 0);
            T.Check(CutWord.AllMade(two, Axe, 2), "the third would be one too many");
            T.Check(!CutWord.AllMade(two, Axe, 1), "the second is still to come");
            T.Check(CutWord.HasMore(two, Axe, 3, false) && CutWord.HasMore(two, Axe, 2, unread: true), "it has made the third, or just makes it");
            T.Check(!CutWord.HasMore(two, Axe, 2, false) && !CutWord.HasMore(two, Axe, 1, unread: true), "level");
            T.Check(none != 0 && CutWord.AllMade(none, Axe, 0) && CutWord.HasMore(none, Axe, 1, false) && CutWord.Missing(none, Axe, 0, false) == 0, "cut before its first step");
            T.Check(!CutWord.HasMore(two, Axe + 1, 9, false) && !CutWord.HasMore(0, 0, 9, false) && !CutWord.AllMade(0, 0, 9), "another cast, or no word");
            T.Check(!CutWord.HasMore(CutWord.Of(Axe, 60), Axe, 61, false), "that many or more: nobody knows how many");
        }

        [Test]
        private static void ACastThatEndedBeforeItsFirstStepIsKnownToHaveEnded()
        {
            var count = new VolleyCount();
            count.Begins();
            count.Ends(24);
            T.Check(count.HasEndedIn(24) && !count.HasEndedIn(25) && !count.HasEndedIn(-1), "in that frame only");
            T.Equal(0, count.EndedIn(24), "with no step");
            count.Fires(24);
            T.Equal(1, count.Newest, "one that the game counts after the end of the cast");
            count.Begins();
            count.Fires(30);
            count.Fires(31);
            T.Equal(2, count.Newest, "of the one that runs");
        }

        [Test]
        private static void ACutWordHoldsEveryButtonAndEveryStep()
        {
            for (int skill = 0; skill < InputState.Skills; skill++)
                for (int steps = 1; steps <= 60; steps++)
                    for (int other = 0; other < InputState.Skills; other++)
                    {
                        byte word = CutWord.Of(skill, steps);
                        T.Equal(other == skill, CutWord.IsOf(word, other), $"button {skill}, asked for {other}");
                        T.Equal(other == skill ? System.Math.Min(steps, CutWord.MostSteps) : 0, CutWord.Missing(word, other, 0, false), $"{steps} steps of button {skill}, asked for {other}");
                    }
            T.Check(CutWord.Of(-1, 3) == 0 && CutWord.Of(InputState.Skills, 3) == 0 && !CutWord.IsOf(0, 0), "no cast");
        }

        // The game makes a step and looks for the dash in one call, so the step is counted after the end; and the dash itself can work in steps.
        [Test]
        private static void TheLastStepBeforeTheDashIsInTheWord()
        {
            var count = new VolleyCount();
            count.Begins();
            count.Fires(10);
            count.Fires(17);
            count.Ends(24);
            count.Fires(24);
            T.Equal(3, count.EndedIn(24), "with the one of that call");
            count.Begins();
            count.Fires(25);
            T.Equal(3, count.EndedIn(24), "also when the next has begun");
            T.Equal(0, count.EndedIn(25) + count.EndedIn(-1) + new VolleyCount().EndedIn(-1), "nothing ended then");
        }
    }
}
