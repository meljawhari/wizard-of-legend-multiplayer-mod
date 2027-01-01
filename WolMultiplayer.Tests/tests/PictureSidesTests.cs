using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PictureSidesTests
    {
        // Package DISTANCEASKS: a thunder rogue stabs again if the wizard is within 5 units, 25 squared.
        [Test]
        private static void AStabThatTheHostToldOfIsMadeWhereverTheWizardIsHere()
        {
            const byte Stab = 9, LeftOut = 246;
            var pictures = new PictureSides();
            pictures.Hear(new PictureSide { State = 5, Number = 2, Side = PictureSides.Up, Name = Stab }, 1f);
            pictures.Hear(new PictureSide { State = 5, Number = 3, Name = LeftOut }, 1.15f);
            T.Check(pictures.Knows(5, 2, Stab, 1.2f), "the host's has struck");
            T.Check(!pictures.Knows(5, 3, Stab, 1.2f) && pictures.Knows(5, 3, LeftOut, 1.2f), "the next was left out");
            T.Check(!pictures.Knows(5, 1, Stab, 1.2f) && !pictures.Knows(6, 2, Stab, 1.2f), "no word of another stab, nor of another state");
            T.Check(!pictures.Knows(5, 2, Stab, 9f), "the number of a state comes round again");
            T.Check(pictures.SideOf(5, 3, Stab, 1.2f) == null, "that one was left out turns no picture");
            T.Check(AskedDistance.OfStab(true, 60f, 40f) <= 25f, "it struck there, so here too");
            T.Check(AskedDistance.OfStab(false, 1f, 1f) > 25f, "it was left out there, so here too");
            T.Check(AskedDistance.OfStab(null, 60f, 4f) <= 25f, "no word yet: where the host has the wizard counts");
            T.Check(AskedDistance.OfStab(null, 4f, null) <= 25f, "nor a place: as this screen shows it");
        }

        // enemies-super-2 2026-12-28_13-56-51, 142.8 s: the copy saw no wizard, and its picture was mirrored without beginning anew.
        [Test]
        private static void AWalkingCopyTurnsWithTheHostsWhateverItSees()
        {
            T.Check(WalkTurn.IsDue(PictureSides.Left, PictureSides.Right, false, 30), "the host's turned");
            T.Check(!WalkTurn.IsDue(PictureSides.Left, PictureSides.Left, false, 30), "it shows that already");
            T.Check(!WalkTurn.IsDue(PictureSides.Left, PictureSides.Right, true, 30), "it rests or is dead");
            T.Check(!WalkTurn.IsDue(PictureSides.Left, PictureSides.Right, false, 1), "its state has just put its own picture up");
        }

        // playthrough-loop 2026-12-29_21-47-35, 76.2 s: a lancer struck to the right for 49 ms on the host. The blow that ended it turned the copy with the picture of the attack.
        [Test]
        private static void TheMirrorWaitsForThePictureOfTheNewState()
        {
            const int Attack = 77, Hurt = 78;
            var mirror = new LateMirror();
            T.Check(!mirror.Waits(10, Attack, 0.2f), "it entered nothing");
            mirror.Enters(10, Attack, 0.2f);
            T.Check(mirror.Waits(10, Attack, 0.2f), "the attack is drawn once more");
            mirror.Enters(10, Hurt, 0f); // and at once the next state
            T.Check(mirror.Waits(10, Attack, 0.2f), "the first of the frame counts");
            T.Check(!mirror.Waits(10, Hurt, 0f), "the new picture is there already");
            T.Check(!mirror.Waits(10, Attack, 0f), "the same one, begun anew");
            T.Check(!mirror.Waits(11, Attack, 0.2f), "a frame later it is only a turn");
            mirror.Enters(11, Hurt, 0.5f);
            T.Check(mirror.Waits(11, Hurt, 0.5f), "of that frame");
        }

        // spells-versus-air-guest 2026-12-30_13-05-47, 122.0 s: struck from above (mirror as for the right) and, a frame later, from the left.
        [Test]
        private static void WhoIsStruckFromTheLeftIsMirroredAndNobodyElse()
        {
            T.Check(!LateMirror.IsWrong(1f, false), "struck from above");
            T.Check(LateMirror.IsWrong(1f, true), "then from the left, not mirrored yet: so the host drew it");
            T.Check(!LateMirror.IsWrong(-1f, true), "mirrored");
            T.Check(LateMirror.IsWrong(-1f, false), "and then from the right");
        }

        private const byte Dash = 5, Point = 6;

        private static PictureSide Said(int state, int number, int side, byte name) =>
            new PictureSide { State = (byte)state, Number = (byte)number, Side = (byte)side, Name = name };

        [Test]
        private static void OnlyPicturesThatKeepTheirSideCount()
        {
            T.Check(PictureSides.Split("AttackLeft", out int side, out byte attack) && side == PictureSides.Left, "to the left");
            T.Check(PictureSides.Split("AttackDown", out side, out byte same) && side == PictureSides.Down && same == attack, "the same picture");
            T.Check(PictureSides.Split("DashUp", out side, out byte other) && side == PictureSides.Up && other != attack, "another one");
            T.Check(PictureSides.Split("IdleFightRight", out _, out _), "only the plain ones go with every turn");
            foreach (string none in new[] { "RunRight", "IdleDown", "WalkUp", "Slide", "Right", "" }) T.Check(!PictureSides.Split(none, out _, out _), none);
            T.Check(PictureSides.With("AttackDown", PictureSides.Down, PictureSides.Right) == "AttackRight", "put up to another side");
        }

        [Test]
        private static void EveryScreenCountsThePicturesOfAStateAlike()
        {
            var counts = new PictureSides();
            T.Check(counts.Count(3, Dash, 0f, false, 1f, 10) == 0 && counts.Count(3, Point, 0f, false, 1.15f, 20) == 1 && counts.Count(3, Point, 0.4f, true, 1.6f, 30) == 1, "goes on");
            T.Check(counts.Count(3, Dash, 0f, false, 1.7f, 40) == 2, "the same as the first, after another one");
            T.Check(counts.Count(3, Dash, 0f, false, 1.72f, 50) == 2 && counts.Count(3, Dash, 0f, false, 1.74f, 60) == 2, "in every frame");
            T.Check(counts.Count(3, Dash, 0f, false, 2.8f, 70) == 3, "again a second later");
            T.Check(counts.Count(4, Dash, 0f, false, 2.81f, 80) == 0, "the next state");
            counts.StartOver();
            T.Check(counts.Count(4, Point, 0f, false, 2.81f, 90) == 0, "a state that the host's never had");
        }

        // attack-meets 2026-12-28_07-00-00: the fire boss's dash looked down on the guest 0.05 s before he set off, and the second-last stab of a rogue looked up.
        [Test]
        private static void ANextStabAndTheDashAfterItsWindUpAreOtherPictures()
        {
            var counts = new PictureSides();
            T.Check(counts.Count(3, Dash, 0f, false, 1f, 100) == 0 && counts.Count(3, Dash, 0f, false, 1.02f, 110) == 0, "winds up");
            T.Check(counts.Count(3, Dash, 0.5f, false, 1.04f, 120) == 1 && counts.Count(3, Dash, 0.5f, false, 1.06f, 130) == 1, "sets off, put up in every frame");
            T.Check(counts.Count(4, Point, 1f, false, 2f, 140) == 0 && counts.Count(4, Point, 1f, false, 2.13f, 150) == 1 && counts.Count(4, Point, 1f, false, 2.26f, 160) == 2, "stabs");
            T.Check(counts.Count(4, Point, 1.2f, true, 2.5f, 170) == 2 && counts.Count(4, Point, 1.3f, true, 2.52f, 180) == 2, "only turns");
            T.Check(counts.Count(4, Point, 0.5f, false, 2.54f, 190) == 3, "and strikes");
        }

        // ground-aims 2026-12-29_02-37-41, 156.6 s: the first stab was late, and the second came 31 ms after it. Both were number 0, and each later one was one behind.
        [Test]
        private static void AStabRightAfterALateOneIsStillTheNext()
        {
            var counts = new PictureSides();
            T.Equal(0, counts.Count(3, Point, 1f, false, 2f, 20), "the first stab");
            T.Equal(0, counts.Count(3, Point, 1f, false, 2.031f, 22), "counted by the clock, the second is the same");
            foreach (var (nth, at, frame) in new[] { (1, 2.031f, 22), (2, 2.236f, 34), (3, 2.326f, 39) })
            {
                counts.NextIs(nth);
                T.Equal(nth, counts.Count(3, Point, 1f, false, at, frame), "stab " + (nth + 1));
                counts.NextIs(-1);
            }
            T.Equal(4, counts.Count(3, Dash, 0f, false, 2.5f, 50), "what comes after them is counted on");
            T.Equal(0, counts.Count(4, Point, 1f, false, 2.6f, 56), "the next state");
        }

        // playthrough-hard 2026-12-28_07-15-55, 314.5 s: a frame of 114 ms on the host only, while the earth boss winds up.
        [Test]
        private static void ALongFrameDoesNotMakeASecondPicture()
        {
            var counts = new PictureSides();
            T.Check(counts.Count(3, Dash, 0f, false, 1f, 1) == 0 && counts.Count(3, Dash, 0f, false, 1.02f, 2) == 0 && counts.Count(3, Dash, 0f, false, 1.14f, 3) == 0, "put up in every frame");
            T.Check(counts.Count(3, Dash, 0f, false, 1.16f, 4) == 0 && counts.Count(3, Dash, 0f, false, 1.4f, 9) == 1, "again after others");
            T.Check(counts.Count(3, Point, 1f, false, 2f, 20) == 2 && counts.Count(3, Point, 1f, false, 2.13f, 21) == 3, "two stabs that a long frame parts");
            T.Check(counts.Count(4, Dash, 0f, false, 2.2f, 22) == 0, "the next state");
        }

        [Test]
        private static void ACopyIsToldOnlyOfItsOwnPicture()
        {
            var told = new PictureSides();
            told.Hear(Said(3, 1, PictureSides.Left, Dash), 1f);
            T.Check(told.SideOf(3, 1, Dash, 1.1f) == PictureSides.Left, "this one");
            T.Check(told.SideOf(3, 0, Dash, 1.1f) == null && told.SideOf(4, 1, Dash, 1.1f) == null && told.SideOf(3, 1, Point, 1.1f) == null, "others");
            told.Hear(Said(3, 1, PictureSides.Up, Dash), 1.2f);
            T.Check(told.SideOf(3, 1, Dash, 1.3f) == PictureSides.Up, "the host's has turned");
            for (int i = 0; i < 40; i++) told.Hear(Said(5, i, PictureSides.Down, Dash), 2f);
            T.Check(told.SideOf(3, 1, Dash, 2f) == null && told.SideOf(5, 39, Dash, 2f) == PictureSides.Down, "old ones are forgotten");
            T.Check(told.SideOf(5, 39, Dash, 10f) == null, "also by age, when no newer ones came: a state's number comes round again");
        }

        // attack-meets 2026-12-28_03-37-30, 418.3 s: the host's dashed to the right and then pointed to the left. The guest's was 0.15 s behind and had
        // heard of both when it began to dash.
        [Test]
        private static void ThePictureIsNotMirroredBeforeItsTime()
        {
            var copy = new PictureSides();
            T.Check(copy.MayTurn(3, PictureSides.Left, 9f) && copy.MayTurn(3, PictureSides.Right, 9.5f), "nothing said: as the stream says");
            copy.Hear(Said(3, 0, PictureSides.Right, Dash), 10f);
            T.Check(copy.MayTurn(3, PictureSides.Left, 10.13f), "not put up yet");
            copy.SideOf(3, 0, Dash, 10.15f);
            T.Check(!copy.MayTurn(3, PictureSides.Left, 10.16f) && !copy.MayTurn(3, PictureSides.Left, 10.27f), "it dashes");
            T.Check(copy.MayTurn(3, PictureSides.Left, 10.29f), "as long after its picture as the host's");
            T.Check(copy.MayTurn(4, PictureSides.Up, 10.3f), "the next state");
        }

        // attack-meets 2026-12-28_08-50-26, 29.5 s: a rogue's copy stabbed to the right by itself, as the host's had. The stream already said left, for the next stab,
        // and the copy was still to look left from the one before.
        [Test]
        private static void APictureThatIsRightByItselfIsNotTurnedBack()
        {
            var copy = new PictureSides();
            T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Up, PictureSides.Up, 9f) == PictureSides.Left && copy.Facing(3, null, PictureSides.Left, PictureSides.Left, 9.1f) == PictureSides.Left, "nothing said: as before");
            copy.Hear(Said(3, 1, PictureSides.Right, Dash), 10f);
            T.Check(copy.SideOf(3, 1, Dash, 10.23f) == PictureSides.Right, "put up like that already");
            T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Left, PictureSides.Left, 10.25f) == PictureSides.Right, "it is not mirrored");
            T.Check(copy.Facing(3, null, PictureSides.Left, PictureSides.Left, 10.4f) == PictureSides.Right, "nor when the host's has gone on to another state");
            T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Right, PictureSides.Right, 10.5f) == PictureSides.Left, "it turns as long after its picture as the host's");
            T.Check(copy.Facing(3, null, PictureSides.Left, PictureSides.Left, 10.6f) == PictureSides.Left, "and stays like that");
            T.Check(copy.Facing(4, null, PictureSides.Up, PictureSides.Up, 10.7f) == PictureSides.Up && copy.Facing(3, null, PictureSides.Up, PictureSides.Up, 99f) == PictureSides.Up, "another state, also one with the same number later");
        }

        // attack-meets-2 2026-12-29_04-31-29, 523.8 s: the last boss turned down at his third aim and was struck 150 ms later, just before his copy turned.
        [Test]
        private static void ATurnOfItsOwnCountsWhenTheHostsHasLeftTheState()
        {
            foreach (var (said, own, right) in new[] { (PictureSides.Down, PictureSides.Down, PictureSides.Down), (PictureSides.Down, PictureSides.Up, PictureSides.Left), (PictureSides.Left, PictureSides.Down, PictureSides.Left) })
            {
                var copy = new PictureSides();
                copy.Hear(Said(3, 2, PictureSides.Left, Dash), 10f);
                copy.SideOf(3, 2, Dash, 10.16f);
                T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Left, PictureSides.Left, 10.2f) == PictureSides.Left, "his picture");
                T.Check(copy.Facing(3, said, PictureSides.Left, PictureSides.Left, 10.3f) == PictureSides.Left, "the copy has not aimed yet");
                T.Check(copy.Facing(3, null, PictureSides.Left, own, 10.42f) == right, "it aims, and the host's is stunned already");
                T.Check(copy.Facing(3, null, right, right, 10.44f) == right, "and stays like that");
                T.Check(copy.Facing(4, null, PictureSides.Right, PictureSides.Down, 10.5f) == PictureSides.Right, "nothing was said of the next state");
            }
        }

        // playthrough 2026-12-28_09-33-50, 1019.0 s: the last boss dashed down and slid to the left, and no word is sent of that picture. The dash had been
        // told of 0.45 s before, so the copy waited 0.3 s with a turn that it had made itself at the right moment.
        [Test]
        private static void ATurnThatTheCopyMakesItselfDoesNotWait()
        {
            var copy = new PictureSides();
            copy.Hear(Said(3, 1, PictureSides.Down, Dash), 10f);
            copy.SideOf(3, 1, Dash, 10.45f);
            T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Down, PictureSides.Down, 10.46f) == PictureSides.Down, "it still dashes, the host's has turned");
            T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Down, PictureSides.Left, 10.5f) == PictureSides.Left, "now the copy has turned too");
            T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Left, PictureSides.Left, 10.52f) == PictureSides.Left, "and stays like that");

            copy.SideOf(3, 1, Dash, 10.6f);
            T.Check(copy.Facing(3, PictureSides.Left, PictureSides.Down, PictureSides.Right, 10.61f) == PictureSides.Down, "to another side than the host's: as before");
            T.Check(copy.Facing(3, PictureSides.Right, PictureSides.Down, PictureSides.Down, 10.65f) == PictureSides.Right, "the message about it came later than the turn");
            T.Check(copy.Facing(3, PictureSides.Up, PictureSides.Right, PictureSides.Right, 10.7f) == PictureSides.Right, "the next turn of the host's waits again");
        }

        // own-kicks 2026-12-30_12-49-46, 71.9 s: the fire boss puts his hand up to the right, dashes to the left for 0.15 s and throws to the right. The copy's dash came 0.12 s later than its
        // picture, and the stream had gone back to the right by then.
        [Test]
        private static void ALateCopyMakesATurnThatTheHostHasTakenBack()
        {
            foreach (var (what, behind, late, own, turns) in new[]
                     {
                         ("as it was", 0.17f, 0.12f, PictureSides.Left, true), ("later still", 0.17f, 0.3f, PictureSides.Left, true), ("the stream's turn was seen for a frame", 0.145f, 0.12f, PictureSides.Left, true),
                         ("to a side to which the host's never turned", 0.17f, 0.12f, PictureSides.Up, false), ("another turn, much later", 0.17f, 0.9f, PictureSides.Left, false),
                     })
            {
                var copy = new PictureSides();
                const float Turn = 10.5f, Back = 10.65f, Frame = 0.016f;
                copy.Facing(3, PictureSides.Right, PictureSides.Right, PictureSides.Right, 9.99f);
                copy.Hear(Said(3, 0, PictureSides.Right, Dash), 10f);
                copy.SideOf(3, 0, Dash, 10f + behind);
                float dash = Turn + behind + late, throws = dash + Back - Turn, left = 0f;
                int shown = PictureSides.Right;
                bool dashed = false, thrown = false;
                for (float now = 10.2f; now < 12f; now += Frame)
                {
                    int looks = shown;
                    if (!dashed && now >= dash) { dashed = true; looks = own; }
                    if (!thrown && now >= throws) { thrown = true; looks = PictureSides.Right; }
                    int? says = now >= Turn && now < Back ? PictureSides.Left : PictureSides.Right;
                    shown = copy.Facing(3, says, shown, looks, now);
                    if (dashed && !thrown && shown == PictureSides.Left) left += Frame;
                }
                T.Check(turns ? left > 0.12f : left == 0f, $"{what}: to the left for {left:0.000} s of its dash");
                T.Check(shown == PictureSides.Right, what + ", in the end");
            }
        }

        // own-kicks 2026-12-30_15-44-32, 71.8 s: the word that the host's had turned back came in the frame in which the copy set off, a long one, and the turn was lost. So every moment in which the
        // two words can come, against every lateness of the copy: for its dash it always turns, and in the end it looks as the host's.
        [Test]
        private static void ATurnForADashIsNeverLostWheneverTheWordsCome()
        {
            int cases = 0, inOneFrame = 0;
            foreach (float frame in new[] { 0.007f, 0.0167f, 0.033f })
                foreach (float behind in new[] { 0.02f, 0.08f, 0.17f })
                    for (float late = 0f; late < 0.3f; late += 0.01f)
                        for (float heard = 10.51f; heard < 10.58f; heard += 0.006f)
                            foreach (float lasts in new[] { 0.1f, 0.15f })
                            {
                                var copy = new PictureSides();
                                copy.Facing(3, PictureSides.Right, PictureSides.Right, PictureSides.Right, 9.99f);
                                copy.Hear(Said(3, 0, PictureSides.Right, Dash), 10f);
                                copy.SideOf(3, 0, Dash, 10f + behind);
                                float dash = 10.5f + behind + late, throws = dash + 0.15f, left = 0f, last = 0f;
                                int shown = PictureSides.Right;
                                bool dashed = false, thrown = false;
                                for (float now = 10.2f; now < 11.8f; now += frame)
                                {
                                    int looks = shown;
                                    bool setsOff = !dashed && now >= dash;
                                    if (setsOff) { dashed = true; looks = PictureSides.Left; }
                                    if (!thrown && now >= throws) { thrown = true; looks = PictureSides.Right; }
                                    int says = now >= heard && now < heard + lasts ? PictureSides.Left : PictureSides.Right;
                                    if (setsOff && says == PictureSides.Right && last >= heard && last < heard + lasts) inOneFrame++;
                                    shown = copy.Facing(3, says, shown, looks, now);
                                    if (shown == PictureSides.Left) left += frame;
                                    last = now;
                                }
                                cases++;
                                string what = FormattableString.Invariant($"frames of {frame}, behind {behind:0.00}, {late:0.00} later still, heard at {heard:0.000} for {lasts:0.00}");
                                T.Check(left >= 0.066f, FormattableString.Invariant($"{what}: turned for {left:0.000} s"));
                                T.Check(shown == PictureSides.Right, what + ": in the end");
                            }
            T.Check(cases > 1000 && inOneFrame > 50, $"{cases} cases, {inOneFrame} of them in one frame");
        }

        // last-boss 2026-12-29_23-29-41, 48.8 s: the copy slid before the stream had told of the turn, which still spoke of the dash in that frame.
        [Test]
        private static void ATurnThatTheCopyMakesFirstDoesNotWaitEither()
        {
            foreach (var (what, heardAt, says, atOnce) in new[]
                     {
                         ("the host's turned the same way", 10.55f, PictureSides.Left, true), ("another way", 10.55f, PictureSides.Right, false), ("much later, which is another turn", 10.85f, PictureSides.Left, false),
                     })
            {
                var copy = new PictureSides();
                copy.Facing(3, PictureSides.Up, PictureSides.Up, PictureSides.Up, 9.9f);
                copy.Hear(Said(3, 1, PictureSides.Up, Dash), 10f);
                copy.SideOf(3, 1, Dash, 10.25f);
                T.Check(copy.Facing(3, PictureSides.Up, PictureSides.Up, PictureSides.Up, 10.48f) == PictureSides.Up, "it dashes");
                T.Check(copy.Facing(3, PictureSides.Up, PictureSides.Up, PictureSides.Left, 10.5f) == PictureSides.Up, "it slides, and the stream says nothing of it yet");
                for (float at = 10.52f; at < heardAt; at += 0.02f) T.Check(copy.Facing(3, PictureSides.Up, PictureSides.Up, PictureSides.Up, at) == PictureSides.Up, "still nothing");
                T.Check(copy.Facing(3, says, PictureSides.Up, PictureSides.Up, heardAt) == (atOnce ? says : PictureSides.Up), what);
                T.Check(copy.Facing(3, says, PictureSides.Up, PictureSides.Up, heardAt + 0.27f) == says, what + ", in the end");
            }
        }

        // The word is sent at once, the stream 20 times a second.
        [Test]
        private static void AFacingFromBeforeThePictureDoesNotTurnIt()
        {
            var copy = new PictureSides();
            copy.MayTurn(3, PictureSides.Left, 9f);
            copy.Hear(Said(3, 1, PictureSides.Right, Dash), 10f);
            copy.SideOf(3, 1, Dash, 10.02f);
            T.Check(!copy.MayTurn(3, PictureSides.Left, 10.03f) && !copy.MayTurn(3, PictureSides.Left, 10.07f), "the stream has not told of the turn yet");
            T.Check(!copy.MayTurn(3, PictureSides.Right, 10.05f) && copy.MayTurn(3, PictureSides.Right, 10.08f), "now it has");
            copy.MayTurn(3, PictureSides.Left, 11f);
            T.Check(copy.MayTurn(3, PictureSides.Left, 11.03f), "and a later turn");
        }
    }
}
