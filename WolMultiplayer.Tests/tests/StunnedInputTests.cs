// A press right after a hit stun must work on every screen, one during the stun on none.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StunnedInputTests
    {
        // The host's wizard is stunned up to and including input `last`; the guest hears of `applied`.
        private static StunnedInput Heard(ushort last, ushort applied)
        {
            var host = new StunnedInput();
            for (ushort seq = (ushort)(last - 5); seq != (ushort)(applied + 1); seq++)
                host.Record(seq, (short)(last - seq) >= 0);
            var guest = new StunnedInput();
            guest.Hear((ushort)(last - 6), 0); // before the hit
            guest.Hit((ushort)(last - 6));
            guest.Hear(host.Newest, host.Stunned);
            return guest;
        }

        // Jitter: the host's wizard was free at the press and hit just after it, but here the hit comes first.
        // soak-versus-4p 2026-12-30_08-25-10, 976.0 s: the way out of broken ice was still to come as the host's word ended the ice, and swallowed the press of the next frame.
        [Test]
        private static void AStunThatIsOverLeavesNoWayOutBehind()
        {
            T.Check(StunnedInput.IsWayOut("Idle", "Idle"), "it stands already");
            foreach (string next in new[] { "", "Frozen", "Hurt", "Fall" }) T.Check(!StunnedInput.IsWayOut(next, "Idle"), $"'{next}' still comes");
            T.Check(!StunnedInput.MeetsStun("Idle", "Idle"), "a press in that frame meets no stun, so nobody would keep it");
        }

        [Test]
        private static void AHitAfterThePressIsNotEndedByIt()
        {
            foreach (ushort last in new ushort[] { 100, 65533, 65535 })
            {
                ushort press = (ushort)(last + 1);
                var guest = Heard(last, press);
                guest.Hit(press);
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(press, true), "the hit cut that cast short");
                T.Equal(StunnedInput.Fate.Works, guest.Of(press, false), "not stunned here");

                var host = new StunnedInput();
                for (int i = -5; i <= 20; i++) host.Record((ushort)(last + i), i <= 0 || (i >= 2 && i <= 17));
                guest.Hear(host.Newest, host.Stunned);
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(press, true), "also with later news");
                T.Equal(StunnedInput.Fate.EndsStun, guest.Of((ushort)(last + 18), true), "a press after that stun ends it");
                T.Equal(StunnedInput.Fate.EndsStun, guest.OfOwn((ushort)(last + 18), 1, true), "the own one too");
            }
        }

        // fault-lossy-5-versus, client3, 72.1 s: free for one press between two stuns. The second hit arrives
        // before the news of the first stun's end does, and those inputs must not count for the second.
        [Test]
        private static void AStunBeforeTheHitDoesNotCount()
        {
            foreach (ushort press in new ushort[] { 100, 0, 1, 65535 })
            {
                var guest = new StunnedInput();
                guest.Hear((ushort)(press - 4), 15);
                guest.Hit((ushort)(press - 8));
                guest.Hit(press);
                T.Equal(StunnedInput.Fate.Wait, guest.Of(press, true), "the host has not said yet");
                guest.Hear(press, 14); // stunned up to the input before
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(press, true), "made before the hit");
                guest.Hit((ushort)(press - 8));
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(press, true), "an older hit that comes last");
                guest.Hear((ushort)(press + 9), 0x1FEu | 14u << 9); // free again at press + 9
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(press, true), "also when that stun is over");
                T.Equal(StunnedInput.Fate.EndsStun, guest.Of((ushort)(press + 9), true), "made after the hit");
            }
        }

        // Pressed in a first stun, free on the host for that press, hit again there. Hits are applied before the news
        // of the inputs, so without any delay both can come in the same frame.
        [Test]
        private static void AnOwnPressFromBeforeTheBlowDoesNotEndItsStun()
        {
            foreach (ushort press in new ushort[] { 100, 0, 1, 65535 })
            {
                var guest = new StunnedInput();
                guest.Hear((ushort)(press - 4), 15);
                guest.Hit((ushort)(press - 8));
                guest.Hit(press);
                T.Equal(StunnedInput.Fate.Wait, guest.OfOwn(press, 1, true), "the host has not said yet");
                guest.Hear(press, 14);
                T.Equal(StunnedInput.Fate.CutShort, guest.OfOwn(press, 1, true), "cast there, hit out of it");
                T.Equal(StunnedInput.Fate.Ignored, guest.OfOwn((ushort)(press - 1), 1, true), "stunned there as before");
                guest.Hear((ushort)(press + 9), 0x1FEu | 14u << 9); // free again at press + 9
                T.Equal(StunnedInput.Fate.CutShort, guest.OfOwn(press, 1, true), "also with later news");
                T.Equal(StunnedInput.Fate.EndsStun, guest.OfOwn((ushort)(press + 9), 1, true), "a late press works at once, as before");
                T.Equal(StunnedInput.Fate.EndsStun, guest.OfOwn((ushort)(press + 12), 1, true), "also before the host has met it");
            }
        }

        // A stun that no hit began, long after the last hit: its number would lie ahead once the numbers wrap.
        [Test]
        private static void AnOldHitIsForgotten()
        {
            var guest = new StunnedInput();
            guest.Hear(100, 0);
            guest.Hit(100);
            for (int seq = 101; seq < 100 + 40000; seq++) guest.Hear((ushort)seq, 0);
            T.Equal(StunnedInput.Fate.EndsStun, guest.Of((ushort)(100 + 39990), true), "after the wrap");
            guest.Hear(5, 0);
            T.Equal(StunnedInput.Fate.EndsStun, guest.Of(3, true), "the player joined again");
        }

        [Test]
        private static void APressRightAfterTheStunWorks()
        {
            foreach (ushort last in new ushort[] { 100, 65534, 65535, 3 }) // the number wraps
            {
                ushort press = (ushort)(last + 1);
                T.Equal(StunnedInput.Fate.Wait, Heard(last, last).Of(press, true), "the host has not applied it");
                T.Equal(StunnedInput.Fate.Wait, Heard(last, last).Of(press, false), "free here only, not yet applied");
                T.Equal(StunnedInput.Fate.EndsStun, Heard(last, press).Of(press, true), "still stunned here");
                T.Equal(StunnedInput.Fate.EndsStun, Heard(last, (ushort)(press + 4)).Of(press, true), "news of a later input");
                T.Equal(StunnedInput.Fate.Works, Heard(last, press).Of(press, false), "free on both");
            }
        }

        // versus-match 2026-12-27_22-10-06, 274.9 and 300.5 s: a friend's axe flew that nobody had thrown. The press met the stun on the
        // host, the copy was free a little sooner, and the last word was still from before the blow.
        [Test]
        private static void AWordFromBeforeTheBlowSaysNothing()
        {
            foreach (ushort met in new ushort[] { 100, 65535 })
            {
                ushort press = (ushort)(met + 1);
                StunnedInput host = new StunnedInput(), guest = new StunnedInput();
                host.Record(met, false);
                guest.Hear(host.Newest, host.Stunned);
                T.Equal(StunnedInput.Fate.Works, guest.Of(press, false), "no blow: it does not wait");
                guest.Hit(met);
                host.Record(met, true); // it has met that one already
                guest.Hear(host.Newest, host.Stunned);
                T.Equal(StunnedInput.Fate.Wait, guest.Of(press, false), "the stun is over here, and the host has not said yet");
                host.Record(press, true);
                guest.Hear(host.Newest, host.Stunned);
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(press, false), "it met the stun there");

                guest = new StunnedInput();
                guest.Hear(met, 0);
                guest.Hit(met);
                guest.Hear(press, 0);
                T.Equal(StunnedInput.Fate.Works, guest.Of(press, false), "it did not");
                T.Equal(StunnedInput.Fate.Works, guest.Of((ushort)(press + 1), false), "the next one has a word from after the blow");
            }
        }

        // The wait for the host's word is over with its first message after the blow, whichever input that is about.
        [Test]
        private static void OneWordAfterTheBlowEndsTheWaiting()
        {
            var guest = new StunnedInput();
            guest.Hear(100, 0);
            guest.Hit(100);
            T.Equal(StunnedInput.Fate.Wait, guest.Of(130, false), "none yet");
            guest.Hear(101, 0);
            T.Equal(StunnedInput.Fate.Works, guest.Of(130, false), "one, and the host has not met the press itself");
        }

        [Test]
        private static void APressDuringTheStunIsIgnored()
        {
            T.Equal(StunnedInput.Fate.Ignored, Heard(100, 100).Of(100, true), "stunned on both");
            T.Equal(StunnedInput.Fate.Ignored, Heard(100, 103).Of(99, false), "free here only");
        }

        [Test]
        private static void WithoutNewsNothingChanges()
        {
            var never = new StunnedInput();
            T.Equal(StunnedInput.Fate.Works, never.Of(1, false), "nothing heard yet");
            for (int seq = 1; seq < 70000; seq++) never.Record((ushort)seq, false);
            T.Equal(0u, never.Stunned, "never stunned");
            T.Equal(StunnedInput.Fate.Works, Heard(100, 200).Of(5, true), "a player who joined again");
        }

        // The wizard meets an input once. The same input in the frames after a cast, when a hit has come,
        // says nothing about it; neither does a later stun.
        [Test]
        private static void OnlyTheFirstMeetingCounts()
        {
            var host = new StunnedInput();
            host.Record(100, false);
            host.Record(100, true);
            T.Equal(0u, host.Stunned, "100 worked");
            host.Record(101, true);
            var guest = new StunnedInput();
            guest.Hear(host.Newest, host.Stunned);
            T.Equal(StunnedInput.Fate.Works, guest.Of(100, false), "before the later stun");
            T.Equal(StunnedInput.Fate.Ignored, guest.Of(101, false), "in the later stun");
        }

        // A copy that is free sooner than the host's wizard must not walk yet.
        [Test]
        private static void TheHostsStunIsKnownUntilItsWizardIsFree()
        {
            var guest = new StunnedInput();
            T.Check(!guest.HostIsStunned(false), "nothing heard yet");
            var host = new StunnedInput();
            for (ushort seq = 65530; seq != 4; seq++)
            {
                bool stunned = seq >= 65533 || seq < 2;
                host.Record(seq, stunned);
                guest.Hear(host.Newest, host.Stunned);
                T.Equal(stunned, guest.HostIsStunned(!stunned), "input " + seq);
                T.Check(!guest.HostIsStunned(true), "free again, and no input since");
                if (!stunned) T.Check(!guest.HostIsStunned(false), "it attacks");
            }
        }

        [Test]
        private static void AStunEndsWithTheHostsOncePerHit()
        {
            var guest = new StunnedInput();
            guest.Hear(65534, 0);
            T.Check(!guest.EndsWithHost(true), "no hit yet: a scene may have stunned it");
            guest.Hit(65535);
            T.Check(!guest.EndsWithHost(true), "news from before the hit");
            guest.Hear(65535, 0);
            T.Check(!guest.EndsWithHost(true), "from the moment of the hit");
            guest.Hear(1, 1);
            T.Check(!guest.EndsWithHost(false), "stunned there");
            guest.Hear(2, 2);
            T.Check(guest.EndsWithHost(true), "free there");
            T.Check(!guest.EndsWithHost(true), "only once");
            guest.Hit(3);
            T.Check(!guest.EndsWithHost(true), "hit again");
            guest.Hear(4, 0);
            T.Check(guest.EndsWithHost(true), "free again");
        }

        // Several inputs can arrive in one frame.
        [Test]
        private static void InputsMetTogetherShareTheAnswer()
        {
            var host = new StunnedInput();
            host.Record(65533, false);
            host.Record(1, true); // 65534, 65535, 0, 1
            host.Record(3, false);
            var guest = new StunnedInput();
            guest.Hear(host.Newest, host.Stunned);
            T.Equal(StunnedInput.Fate.Works, guest.Of(65533, false), "before");
            foreach (ushort seq in new ushort[] { 65534, 65535, 0, 1 }) T.Equal(StunnedInput.Fate.Ignored, guest.Of(seq, false), "met stunned");
            T.Equal(StunnedInput.Fate.Works, guest.Of(2, false), "after");
        }

        // fault-jitter-50-versus 2026-12-28_02-03-53, 71.4 and 81.2 s: the press was here before the news of the blow in which the host's
        // wizard met it, and the copy cast alone.
        [Test]
        private static void APressWaitsForABlowThatItsHostKnew()
        {
            foreach (ushort press in new ushort[] { 100, 0, 65535 })
            {
                var guest = new StunnedInput();
                guest.Hear((ushort)(press - 4), 0);
                T.Equal(StunnedInput.Fate.Works, guest.Of(press, false), "nothing is known of a blow");
                T.Equal(StunnedInput.Fate.Wait, guest.Of(press, false, true), "there was one before the press");
                guest.Hear(press, 1);
                T.Equal(StunnedInput.Fate.Ignored, guest.Of(press, false, true), "the host's word is enough, also if the blow never comes");
                guest.Hear(press, 0);
                T.Equal(StunnedInput.Fate.Works, guest.Of(press, false, true), "that stun was over there");
            }
        }

        // The same run, 75.9 s: two blows without a pause between them on the host. The second came 66 ms later here.
        [Test]
        private static void ACopyStaysStunnedAsLongAsTheHosts()
        {
            var guest = new StunnedInput();
            T.Check(!guest.StaysLonger(false, 1f), "no word yet");
            guest.Hear(50, 1);
            T.Check(!guest.StaysLonger(true, 1f), "the host's is free");
            for (float at = 2f; at < 2f + StunnedInput.LongerSec - 0.02f; at += 0.016f) T.Check(guest.StaysLonger(false, at), "still stunned there");
            T.Check(!guest.StaysLonger(false, 2f + StunnedInput.LongerSec + 0.01f), "not for ever: nothing came any more");
            T.Check(guest.StaysLonger(false, 5f), "the next stun counts anew");
            guest.Hear(51, 2);
            T.Check(!guest.StaysLonger(false, 5.02f), "it casts already");
        }

        // moments 2026-12-28_12-33-32, shot.press.freeze, .death and .fall: the guests kept the cooldown and the shots of a press that had done nothing.
        [Test]
        private static void APressThatMeetsAHelplessWizardDoesNothing()
        {
            foreach (string state in new[] { "Hurt", "Frozen", "Dead", "Fall", "TeleToLoc" })
            {
                T.Check(StunnedInput.TakesNoPress(state, null), state);
                T.Check(StunnedInput.TakesNoPress("Idle", state), state + " begins in this frame");
            }
            foreach (string state in new[] { "Idle", "Run", "ShootFireball" })
            {
                T.Check(!StunnedInput.TakesNoPress(state, null), state);
                T.Check(!StunnedInput.TakesNoPress(state, ""), state + ", nothing queued");
                T.Check(!StunnedInput.TakesNoPress(state, "Run"), state + ", then it runs");
            }
        }

        // refused-sweep-earth 2026-12-28_03-29-11, 123.7 s: hit, then the signature out of the stun in the next frame. The guests were told that
        // the press did nothing.
        [Test]
        private static void OnlyTheSignatureEndsAStun()
        {
            T.Check(StunnedInput.SignatureEndsIt("Hurt", null, true, true, false, 1, false), "as the game does it");
            T.Check(!StunnedInput.SignatureEndsIt("Frozen", null, true, true, false, 1, false), "not out of ice");
            T.Check(!StunnedInput.SignatureEndsIt("Hurt", null, false, true, false, 1, false), "the meter is not full");
            T.Check(!StunnedInput.SignatureEndsIt("Hurt", null, true, false, false, 1, false), "another button");
            T.Check(!StunnedInput.SignatureEndsIt("Hurt", null, true, true, true, 1, false), "in the air");
            T.Check(!StunnedInput.SignatureEndsIt("Hurt", null, true, true, false, 0, false), "dying");
            T.Check(!StunnedInput.SignatureEndsIt("Hurt", null, true, true, false, 1, true), "a relic heals instead, the stun goes on");

            T.Check(!StunnedInput.SignatureEndsIt("Hurt", "Frozen", true, true, false, 1, false), "ice is about to begin");
            T.Check(StunnedInput.SignatureEndsIt("Hurt", "Idle", true, true, false, 1, false), "the stun is about to end");

            foreach (ushort press in new ushort[] { 100, 0, 65535 })
            {
                // Host: stunned at the inputs before the press; the press ends it.
                var host = new StunnedInput();
                for (int i = 4; i >= 0; i--) host.Record((ushort)(press - i), !StunnedInput.SignatureEndsIt("Hurt", null, true, i == 0, false, 1, false));
                var friend = new StunnedInput();
                friend.Hear((ushort)(press - 5), 0);
                friend.Hit((ushort)(press - 5));
                T.Equal(StunnedInput.Fate.Wait, friend.Of(press, true), "the friend's copy waits for the word");
                friend.Hear(host.Newest, host.Stunned);
                T.Equal(StunnedInput.Fate.EndsStun, friend.Of(press, true), "and casts out of its stun too");
                T.Equal(StunnedInput.Fate.Ignored, friend.Of((ushort)(press - 1), true), "a press before it did nothing");
                T.Check(!friend.HostIsStunned(false), "it casts");
            }
        }

        [Test]
        private static void ABlowFromBeforeThePressDoesNotStopTheSignature()
        {
            foreach (ushort press in new ushort[] { 100, 1, 65535 })
            {
                T.Check(StunnedInput.SignatureOutlasts(true, press, (ushort)(press - 1), false, cut: false, follows: false), "the host's was hit before it met the press");
                T.Check(!StunnedInput.SignatureOutlasts(true, press, press, false, cut: true, follows: false), "hit out of the signature itself");
                T.Check(StunnedInput.SignatureOutlasts(true, press, press, false, cut: false, follows: false), "the press had arrived, and the blow came before the wizard's turn");
                T.Check(!StunnedInput.SignatureOutlasts(true, press, (ushort)(press + 3), false, cut: false, follows: false), "the same, later");
                T.Check(StunnedInput.SignatureOutlasts(true, press, (ushort)(press + 3), false, cut: false, follows: true), "the same, and the host says that the signature follows");
                T.Check(!StunnedInput.SignatureOutlasts(true, press, (ushort)(press + 3), false, cut: true, follows: true), "out of the signature itself, whatever follows");
                T.Check(!StunnedInput.SignatureOutlasts(false, press, (ushort)(press + 3), false, cut: false, follows: true), "another arcana, though a signature follows");
                T.Check(!StunnedInput.SignatureOutlasts(true, press, (ushort)(press + 3), true, cut: false, follows: true), "ice, though a signature follows");
                T.Check(!StunnedInput.SignatureOutlasts(false, press, (ushort)(press - 1), false, cut: false, follows: false), "any other arcana");
                T.Check(!StunnedInput.SignatureOutlasts(true, press, (ushort)(press - 1), true, cut: false, follows: false), "ice holds the signature too");
            }
            T.Check(!StunnedInput.SignatureOutlasts(true, 0, 65535, false, cut: false, follows: false), "the press is not known");
        }

        // Its first copies were lost, and the wizard here has begun a cast meanwhile, as the host's has.
        [Test]
        private static void ABlowWhoseStunIsOverStunsNobody()
        {
            foreach (ushort met in new ushort[] { 100, 65530, 0 })
            {
                var guest = new StunnedInput();
                T.Check(!guest.IsOver(met), "no news yet");
                guest.Hear((ushort)(met + 4), 0xF);
                T.Check(!guest.IsOver(met), "still in it");
                guest.Hear((ushort)(met + 20), 0xFFF0);
                T.Check(guest.IsOver(met), "out of it");
                T.Check(!guest.IsOver((ushort)(met + 20)), "a blow after that news");
            }
        }

        [Test]
        private static void APressThatTheHostMetAndDidNotCastWith()
        {
            foreach (ushort press in new ushort[] { 100, 65535, 0 })
            {
                var guest = new StunnedInput();
                T.Check(!guest.LeftItOut(press, false) && !guest.MayComeAfterAll(press, false), "no news yet");
                guest.Hear((ushort)(press - 1), 0);
                T.Check(!guest.LeftItOut(press, false) && guest.MayComeAfterAll(press, false), "not met yet: it may still be cast");
                guest.Hear(press, 0);
                T.Check(guest.LeftItOut(press, false) && !guest.MayComeAfterAll(press, false), "met");
                T.Check(!guest.LeftItOut(press, true) && guest.MayComeAfterAll(press, true), "it casts, or can still when that cast is over");
                guest.Hear((ushort)(press + 1000), 0);
                T.Check(!guest.LeftItOut(press, false), "long ago: nobody knows");
            }
        }

        // Which way a wizard looks after a blow and a cast of the same moment goes by this too, for any arcana.
        [Test]
        private static void ACastOfAPressAfterABlowIsKnown()
        {
            T.Check(StunnedInput.PressedAfter(100, 99) && StunnedInput.PressedAfter(2, 65535), "pressed after the blow");
            T.Check(!StunnedInput.PressedAfter(100, 100) && !StunnedInput.PressedAfter(65535, 2), "the blow struck the cast itself");
            T.Check(!StunnedInput.PressedAfter(0, 65535), "no press");
        }

        // moments-random-fight 2026-12-29_07-06-55, 394.7 s: Dash and an arcana went down with input 100, the dash was cast, and the blow came.
        [Test]
        private static void OfTwoButtonsOnlyTheOneThatBeganNothingIsRefused()
        {
            const int Basic = 0, Dash = 1, Other = 2;
            foreach (int cast in new[] { Dash, Basic })
            {
                var host = new StunnedInput();
                var guest = new StunnedInput();
                host.Record(100, false);
                host.Record(103, false);
                var presses = new ushort[InputState.Skills];
                presses[cast] = presses[Other] = 100;
                presses[4] = 98;
                host.StunBegins(presses, 1 << cast, 1 << Other | 1 << 4);
                host.Record(104, true);
                for (ushort newest = 104; newest < 98 + StunnedInput.Known; newest++)
                {
                    host.Record(newest, newest < 120);
                    guest.Hear(host.Newest, host.Stunned, host.ByButton);
                    T.Check(!guest.Refuses(100, cast), $"it was cast, news {newest}");
                    T.Check(guest.Refuses(100, Other), $"it began nothing, news {newest}");
                    T.Check(guest.Refuses(98, 4) && guest.Refuses(98, cast), "an input of its own is told as before");
                    T.Equal(StunnedInput.Fate.Ignored, guest.OfOwn(100, Other, true), "it is not repeated on its player's screen, nor paid for");
                }
                host.Record(100 + StunnedInput.Known, false);
                T.Equal(0UL, host.ByButton, "told for as long as of any other press");
                guest.Hear(host.Newest, host.Stunned, host.ByButton);
                T.Check(!guest.Refuses(100, Other), "and then no more");
            }
        }

        [Test]
        private static void TwoButtonsThatBothBeganNothingAreRefusedTogether()
        {
            var host = new StunnedInput();
            host.Record(100, false);
            host.StunBegins(new ushort[] { 0, 100, 100, 0, 0, 0 }, 0, 6);
            T.Equal(1u, host.Stunned, "the input itself");
            T.Equal(0UL, host.ByButton, "nothing of single buttons");
        }

        // moments-random-versus 2026-12-29_21-53-22, 81.0 s: the second ball was pressed and let go while the host's wizard was still in the first, and then came the blow.
        [Test]
        private static void ASignatureComesOutOfTheStunOnlyWhileItsButtonIsDown()
        {
            T.Check(!StunnedInput.SomethingComesOf(false, true, false, 0), "let go already: nothing comes of it, and its player has to hear that");
            T.Check(StunnedInput.SomethingComesOf(false, true, true, 0), "held: it begins out of the stun");
            T.Check(StunnedInput.SomethingComesOf(false, true, false, 1), "it has cast");
            T.Check(!StunnedInput.SomethingComesOf(false, false, true, 0), "any other arcana, held or not");
            T.Check(StunnedInput.SomethingComesOf(true, false, false, 0), "the basic arcana asks for the next blow");
        }

        // stun-edge-versus 2026-12-30_09-19-12, signature-let-go: a tap waited for the end of the cast before it; as it went up came the blow, and the count jumped by all that had waited.
        [Test]
        private static void AWordAboutAButtonThatIsUpOutlivesTheWaitOfATap()
        {
            const int Tapped = 2;
            int waited = WolMultiplayer.Network.PressQueue.LoneTapMs * 60 / 1000 + 5;
            T.Check(waited > StunnedInput.Known && waited + 60 < StunnedInput.LetGoKnown, "longer than any other word holds, and a second is left to hear it");
            foreach (bool blow in new[] { true, false })
                foreach (bool up in new[] { true, false })
                {
                    var host = new StunnedInput();
                    var guest = new StunnedInput();
                    host.Record(102, false);
                    var presses = new ushort[InputState.Skills];
                    presses[Tapped] = 100;
                    if (blow) host.StunBegins(presses, 0, 1 << Tapped, up ? 1 << Tapped : 0);
                    host.Record((ushort)(100 + waited), blow);
                    if (!blow) host.BeganNothingHere(100, Tapped, up); // RefusedPresses, some time after the tap went up
                    for (int newest = 100 + waited; newest < 100 + StunnedInput.LetGoKnown; newest++)
                    {
                        host.Record((ushort)newest, false);
                        guest.Hear(host.Newest, host.Stunned, host.ByButton); // any single one of these may be the first that arrives
                        T.Equal(up, guest.Refuses(100, Tapped), $"news {newest}, blow {blow}");
                        T.Check(!guest.IsPast(100), "its player still listens");
                        T.Check(!guest.Refuses(100, 3), "another button");
                    }
                    host.Record(100 + StunnedInput.LetGoKnown, false);
                    guest.Hear(host.Newest, host.Stunned, host.ByButton);
                    T.Check(!guest.Refuses(100, Tapped) && guest.IsPast(100), "and then no more");
                }
        }

        // The numbers wrap, and a 0 means that there is no press.
        [Test]
        private static void AWordAboutAButtonCrossesTheWrap()
        {
            var host = new StunnedInput();
            var guest = new StunnedInput();
            host.Record(65533, false);
            host.StunBegins(new ushort[] { 0, 65533, 65533, 0, 0, 0 }, 2, 4);
            host.Record(4, true);
            guest.Hear(host.Newest, host.Stunned, host.ByButton);
            T.Check(guest.Refuses(65533, 2) && !guest.Refuses(65533, 1), "over the wrap");
        }
    }
}
