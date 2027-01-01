// Moments in which something was lost or doubled before, each in every order in which its messages can arrive (Orders.cs, PressMoment.cs).
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Network;
using What = WolMultiplayer.Tests.PressMoment.What;

namespace WolMultiplayer.Tests
{
    internal static class OrdersTests
    {
        private const int Begin = 10; // frames, all lines are up by then

        // Of each event how many frames after the one before it may come.
        private struct Step
        {
            public What Kind;
            public int Skill, Frames;
            public int[] After;
        }

        private static Step Do(What kind, int skill, params int[] after) => new Step { Kind = kind, Skill = skill, After = after };
        private static Step Stops(What who, int frames, params int[] after) => new Step { Kind = who, Frames = frames, After = after };

        private static Orders.Moment Moment(params Step[] steps) => Moment(false, steps);

        /// <param name="walks">The copies may walk out of a cast whose tail its player sees: PressMoment.Play.</param>
        private static Orders.Moment Moment(bool walks, params Step[] steps) => Moment(walks, false, steps);

        private static Orders.Moment Moment(bool walks, bool dashes, params Step[] steps) => way =>
        {
            int frame = Begin, tail = steps.Any(s => s.Kind == What.Parry) ? 0 : Tail(way); // there nothing comes after the only cast that ends by itself
            var events = new List<PressMoment.Event>();
            foreach (var step in steps)
            {
                int gap = step.After.Length < 2 ? 0 : way.Any(step.Kind + " after", step.After.Select(n => n + " frames").ToArray());
                frame += step.After[gap];
                events.Add(new PressMoment.Event { Kind = step.Kind, Skill = step.Skill, Frame = frame, Frames = step.Frames });
            }
            return PressMoment.Play(way, events.ToArray(), tail: tail, walks: walks && tail > 0 ? way.Any("the stick", "is up everywhere", "is down on the host", "is down for the friend", "is down for both") : 0, dashes: dashes);
        };

        // TAPEDGE: a tap just before a cast can be cut short did nothing for its player. The host's wizard stood already and cast with it. The player's own, in the
        // tail of its cast for 0.3 s more, was asked only when it stood too: that cast was on every other screen.
        [Test(Parts = 1)]
        private static void ALateTap() => Orders.AllAreWell("a late tap", Moment(true, Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Signature, 4, 6, 7, 8, 9), Do(What.Release, Signature, 1, 2, 3)), 1);

        // Its cooldown ends while another cast can be cut short already.
        [Test(Parts = 4)]
        private static void ACooldownThatEndsInTheTail() => Orders.AllAreWell("a cooldown that ends in the tail", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Charged, 74, 76), Do(What.Release, Charged, 2), Do(What.Press, Plain, 9, 11, 13), Do(What.Release, Plain, 1, 3)), 1);

        [Test(Parts = 1)]
        private static void APressAndABlowInTheTail() => Orders.AllAreWell("a press and a blow in the tail", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Signature, 17, 19, 22, 26), Do(What.Blow, 0, 0, 1, 2, 3, 4), Do(What.Release, Signature, 2)), 1);

        private static int Tail(Orders way) => way.Any("the casts end", "at once", "after a tail") * SmallWizard.LongTail;

        private const int Plain = SmallWizard.Plain, Charged = SmallWizard.Charged, Signature = SmallWizard.Signature;

        [Test(Parts = 1)]
        private static void ATap() => Orders.AllAreWell("a tap", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 1, 3)), 2);

        // moments-random-fight 2026-12-29_14-46-28, 420.9 s: between the press and the turn of the host's wizard another input arrived, and then the blow.
        [Test]
        private static void ASignatureAndABlowJustBeforeItsTurn() => Orders.AllAreWell("a signature and a blow just before its turn", Moment(Do(What.Full, 0, 0), Do(What.Press, Signature, 1, 4),
            Do(What.LateBlow, 0, 0, 1, 2, 3, 4, 5), Do(What.Release, Signature, 2, 8, 20)), 1);

        // SWORDMISS
        [Test(Parts = 1)]
        private static void ASignatureOutOfAStun() => Orders.AllAreWell("a signature in a stun", Moment(Do(What.Full, 0, 0), Do(What.Blow, 0, 10),
            Do(What.Press, Signature, 1, 2, 3, 4, 8, 14, 16), Do(What.Release, Signature, 2)), 1);

        // CIRCLEOWNER
        [Test(Parts = 1)]
        private static void ASeriesOfCastsWithCharges() => Orders.AllAreWell("a held arcana", Moment(Do(What.Press, Charged, 0),
            Do(What.Release, Charged, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13)), 1);

        [Test(Parts = 1)]
        private static void ASeriesWhileThePlayersGameStands() => Orders.AllAreWell("a held arcana, and the player's game stands", Moment(Do(What.Press, Charged, 0),
            Stops(What.PlayerStops, 7, 1, 2, 3, 4, 5), Do(What.Release, Charged, 1, 3)), 1);

        // OLDBLOW
        [Test(Parts = 1)]
        private static void ARefusedPressAfterASignature() => Orders.AllAreWell("a refused press after a signature", Moment(Do(What.Full, 0, 0), Do(What.Blow, 0, 10),
            Do(What.Press, Signature, 1, 2, 3), Do(What.Release, Signature, 2), Do(What.Blow, 0, 30), Do(What.Press, Plain, 0, 1, 2), Do(What.Release, Plain, 2)), 1);

        [Test(Parts = 1)]
        private static void APressInAStun() => Orders.AllAreWell("a press in a stun", Moment(Do(What.Blow, 0, 0),
            Do(What.Press, Plain, 0, 1, 2, 3, 6, 10, 12, 13, 14, 15, 16, 17), Do(What.Release, Plain, 2)), 1);

        // moments-random-fight 2026-12-30_09-21-49 and 2026-12-29_19-04-59, 56.6 and 56.9 s: a dash in the last frame of the stun on its player's screen, and another arcana two inputs later. The host's wizard
        // was free at the dash and made it; the player's own made the second one, as nobody had said yet what became of the first.
        // Not both in the middle of the stun, with the news of the blow lost four times: the host refuses both, and the player's own wizard still casts the second one from the
        // button that is held. That is older and another fault (PROGRESS, STUNBUTTONS, "Open").
        [Test(Parts = 4)]
        private static void TwoPressesAsAStunEnds() => Orders.AllAreWell("two presses as a stun ends", Moment(Do(What.Blow, 0, 0), Do(What.Press, Plain, 13, 14, 15, 16),
            Do(What.Press, Signature, 1, 2, 3, 5), Do(What.Release, Plain, 1), Do(What.Release, Signature, 2, 16)), 1);

        // moments-random-fight 2026-12-30_20-48-26, 224.5 s: the first is a dash and the second the signature, which begins on no screen in the air. Its player saw it alone and at once.
        [Test(Parts = 1)]
        private static void ADashAndTheSignatureAsAStunEnds() => Orders.AllAreWell("a dash and the signature as a stun ends", Moment(false, true, Do(What.Full, 0, 0), Do(What.Blow, 0, 6),
            Do(What.Press, Plain, 13, 14, 15, 16), Do(What.Press, Signature, 1, 2, 3, 5), Do(What.Release, Plain, 1), Do(What.Release, Signature, 2, 30)), 1);

        // moments-random-fight 2026-12-31_01-03-25, 227.3 s: the signature tapped for 81 ms within a dash. It was over before the dash was, so its player saw no signature; all others did.
        // A dash of the model takes 12 frames.
        [Test(Parts = 1)]
        private static void ASignatureTappedInADash() => Orders.AllAreWell("a signature tapped in a dash", Moment(false, true, Do(What.Full, 0, 0),
            Do(What.Press, Plain, 3), Do(What.Press, Signature, 1, 5), Do(What.Release, Plain, 1), Do(What.Release, Signature, 1, 4, 5, 6, 9, 10, 11, 30)), 1);

        // Its neighbours. On the ground the signature cuts another cast short at once, tapped or held.
        [Test(Parts = 1)]
        private static void ASignatureInAnotherCast() => Orders.AllAreWell("a signature in another cast", Moment(Do(What.Full, 0, 0),
            Do(What.Press, Plain, 3), Do(What.Press, Signature, 1, 5, 11, 12), Do(What.Release, Plain, 1), Do(What.Release, Signature, 1, 4, 30)), 1);

        // Tapped: ASignatureOutOfAStun.
        [Test(Parts = 1)]
        private static void ASignatureHeldInAStun() => Orders.AllAreWell("a signature held in a stun", Moment(Do(What.Full, 0, 0), Do(What.Blow, 0, 10),
            Do(What.Press, Signature, 1, 4, 14, 16), Do(What.Release, Signature, 8, 30)), 1);

        // And a blow in the dash and in the slide after it, with the signature told and not begun. A blow in the last frames of the dash
        // may end it on a copy that began it late: PressMoment.StruckAtItsEnd.
        [Test(Parts = 1)]
        private static void ABlowBehindASignatureInADash() => Orders.AllAreWell("a blow behind a signature in a dash", Moment(false, true, Do(What.Full, 0, 0),
            Do(What.Press, Plain, 3), Do(What.Press, Signature, 1, 5), Do(What.Release, Plain, 1), Do(What.Blow, 0, 1, 4, 8, 11, 12, 13, 16), Do(What.Release, Signature, 1, 30)), 1);

        [Test(Parts = 1)]
        private static void ABlowAfterAPress() => Orders.AllAreWell("a blow after a press", Moment(Do(What.Press, Plain, 0),
            Do(What.Blow, 0, 0, 1, 2, 3, 4, 5, 8, 12), Do(What.Release, Plain, 2)), 1);

        // SHORTBLOW: the stun of a light blow is over on the host before the press is there, which its player made before that blow was shown. The blow cuts the cast short on
        // its player's screen, so the host must not cast it alone.
        [Test(Parts = 1)]
        private static void ABriefBlowAndAPress() => Orders.AllAreWell("a brief blow and a press", Moment(Do(What.Press, Plain, 0),
            Do(What.BriefBlow, 0, 0, 1, 2, 3, 4, 5, 8, 12), Do(What.Release, Plain, 2, 20)), 1);

        [Test(Parts = 1)]
        private static void APressAroundABriefBlow() => Orders.AllAreWell("a press around a brief blow", Moment(Do(What.BriefBlow, 0, 0),
            Do(What.Press, Plain, 0, 1, 2, 3, 4, 5, 6, 8), Do(What.Release, Plain, 2, 20)), 1);

        [Test(Parts = 1)]
        private static void ABriefBlowAndASignature() => Orders.AllAreWell("a brief blow and a signature", Moment(Do(What.Full, 0, 0), Do(What.BriefBlow, 0, 6),
            Do(What.Press, Signature, 0, 1, 2, 3, 4, 5, 6, 8), Do(What.Release, Signature, 2, 20)), 1);

        [Test(Parts = 1)]
        private static void TheSignatureAndAnotherAtOnceAndABriefBlow() => Orders.AllAreWell("the signature and another at once and a brief blow", Moment(Do(What.Full, 0, 0), Do(What.BriefBlow, 0, 1),
            Do(What.Press, Plain, 0, 1, 2, 3, 6), Do(What.Press, Signature, 0), Do(What.Release, Plain, 2, 20), Do(What.Release, Signature, 0)), 1);

        // Before its next swing begins: one that its player sees begin in the picture before the blow is shown is cut after that picture, whatever the length of the stun.
        [Test(Parts = 1)]
        private static void ABriefBlowInAHeldArcana() => Orders.AllAreWell("a brief blow in a held arcana", Moment(Do(What.Press, Charged, 0),
            Do(What.BriefBlow, 0, 0, 1), Do(What.Release, Charged, 2, 20, 40)), 1);

        [Test(Parts = 1)]
        private static void TwoBlows() => Orders.AllAreWell("two blows and a press", Moment(Do(What.Blow, 0, 0), Do(What.Blow, 0, 3, 14, 16, 18),
            Do(What.Press, Plain, 1, 2, 3, 13, 15, 16), Do(What.Release, Plain, 2)), 1);

        [Test(Parts = 1)]
        private static void ASignatureAndABlow() => Orders.AllAreWell("a signature and a blow", Moment(Do(What.Full, 0, 0), Do(What.Press, Signature, 1, 2, 3, 4, 10),
            Do(What.Blow, 0, 0, 1, 2, 3, 4, 8), Do(What.Release, Signature, 2)), 1);

        [Test(Parts = 1)]
        private static void TwoTaps() => Orders.AllAreWell("two taps", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 1, 3),
            Do(What.Press, Signature, 1, 5, 8, 9, 10, 12), Do(What.Release, Signature, 1, 3)), 1);

        // BOTFIX3: a button held to the end of another cast and let go about then, and one tapped right after a cast has begun.
        [Test]
        private static void AButtonHeldToTheEndOfACast() => Orders.AllAreWell("a button held to the end of a cast", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Signature, 4), Do(What.Release, Signature, 4, 5, 6, 7, 8, 9)), 1);

        // SWAPHELDWAITS: a button that has cast already stays down through another cast, its cooldown is over, and it is let go about when that one can be cut short.
        // Not later: let go after 11 frames, with one input lost or three frames late, that cast begins a frame further apart than MostOff explains, with and without this repair alike (both played).
        [Test(Parts = 4)]
        private static void AButtonHeldThroughAnotherCast() => Orders.AllAreWell("a button held through another cast", Moment(Do(What.Press, Signature, 0), Do(What.Press, Plain, 82), Do(What.Release, Plain, 2),
            Do(What.Release, Signature, 7, 9, 10)), 1);

        [Test(Parts = 1)]
        private static void ATapAndTheNextPress() => Orders.AllAreWell("a tap and the next press", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Signature, 11, 12), Do(What.Release, Signature, 2), Do(What.Press, Charged, 1, 2, 4), Do(What.Release, Charged, 2)), 1);

        [Test(Parts = 1)]
        private static void APressAtTheEndOfACooldown() => Orders.AllAreWell("a press at the end of a cooldown", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Plain, 88, 89, 90), Do(What.Release, Plain, 1)), 1);

        // REFUSEDREST: the host's game stood still for longer than a press waits as the first cast came, so its cooldown is over that much later. The second press is a cast
        // on the player's own screen and nothing on the host: Fireball flew there, hit nobody and rested its whole time (cooldown-edge 2026-12-29_16-04-58, 20.3 s).
        [Test]
        private static void APressThatTheHostRefusesForACooldown() => Orders.AllAreWell("a press that the host refuses for a cooldown", Moment(Do(What.Press, Plain, 0),
            Stops(What.HostStops, 14, 1), Do(What.Release, Plain, 2), Do(What.Press, Plain, 88, 90, 93), Do(What.Release, Plain, 1, 8)), 1);

        [Test(Parts = 1)]
        private static void ALongFrameOfTheHost() => Orders.AllAreWell("a long frame of the host", Moment(Do(What.Blow, 0, 0), Stops(What.HostStops, 6, 1, 8, 13),
            Do(What.Press, Plain, 1, 3, 6, 9), Do(What.Release, Plain, 2)), 1);

        [Test(Parts = 1)]
        private static void ALongFrameOfThePlayer() => Orders.AllAreWell("a long frame of the player's game", Moment(Do(What.Blow, 0, 0), Stops(What.PlayerStops, 6, 1, 8, 13),
            Do(What.Press, Plain, 1, 3, 6, 9), Do(What.Release, Plain, 2)), 1);

        // From one button to the next: the press of the signature and the release of another arcana are in one input.
        [Test]
        private static void ASignatureAsAnotherIsLetGo() => Orders.AllAreWell("a signature as another is let go", Moment(Do(What.Full, 0, 0), Do(What.Press, Plain, 8),
            Do(What.Release, Plain, 2, 6, 14), Do(What.Press, Signature, 0), Do(What.Release, Signature, 2)), 1);

        // WHOLETAIL: a button let go a frame or two after its arcana has cut another cast short on the player's own screen.
        [Test(Parts = 4)]
        private static void AButtonLetGoAsItCutsACast() => Orders.AllAreWell("a button let go as it cuts a cast short", Moment(Do(What.Press, Signature, 0), Do(What.Press, Plain, 82), Do(What.Release, Plain, 2),
            Do(What.Release, Signature, 11, 12)), 1);

        [Test]
        private static void APressAsAnotherIsLetGo() => Orders.AllAreWell("a press as another is let go", Moment(Do(What.Press, Signature, 0),
            Do(What.Release, Signature, 2, 11, 12, 14), Do(What.Press, Plain, 0), Do(What.Release, Plain, 2)), 1);

        [Test]
        private static void TwoButtonsAtOnceAndOneIsTheSignature() => Orders.AllAreWell("the signature and another at once", Moment(Do(What.Full, 0, 0), Do(What.Press, Plain, 8),
            Do(What.Press, Signature, 0), Do(What.Release, Plain, 2), Do(What.Release, Signature, 0, 12)), 1);

        // The game takes one of them. Moments-random, 282.1 s: the other came on every screen but its player's as the first was over.
        [Test]
        private static void TwoButtonsAtOnce() => Orders.AllAreWell("two buttons at once", Moment(Do(What.Press, Plain, 0), Do(What.Press, Signature, 0),
            Do(What.Release, Plain, 2, 12), Do(What.Release, Signature, 0, 2)), 1);

        // One of them casts, and then the blow comes: that the other began nothing is no word about the one that did (moments-random-fight 2026-12-29_07-06-55, 394.7 s).
        [Test(Parts = 1)]
        private static void TwoButtonsAtOnceAndABlow()
        {
            foreach (int other in new[] { Charged, Signature })
                Orders.AllAreWell("two buttons at once and a blow, " + other, Moment(Do(What.Press, Plain, 0), Do(What.Press, other, 0), Do(What.Release, Plain, 2),
                    Do(What.Release, other, 0, 2), Do(What.Blow, 0, 0, 1, 2, 3, 5)), 1);
        }

        // The same in a stun, with the signature, which alone begins out of it.
        [Test(Parts = 1)]
        private static void TheSignatureAndAnotherAtOnceInAStun() => Orders.AllAreWell("the signature and another at once in a stun", Moment(Do(What.Full, 0, 0), Do(What.Blow, 0, 1),
            Do(What.Press, Plain, 0, 1, 3, 6), Do(What.Press, Signature, 0), Do(What.Release, Plain, 2, 20), Do(What.Release, Signature, 0), Do(What.Blow, 0, 1, 3)), 1);

        // The meter fills around a press that is made during another cast.
        [Test(Parts = 1)]
        private static void TheMeterFillsAtAPress() => Orders.AllAreWell("the meter fills at a press", Moment(Do(What.Press, Plain, 0), Do(What.Full, 0, 0, 2, 5),
            Do(What.Release, Plain, 0, 2), Do(What.Press, Signature, 0, 1, 2, 3, 4), Do(What.Release, Signature, 2, 8)), 1);

        // Moments-random 2026-12-29_13-27-49, 87.3 s: the press came just before the player knew that the meter was full, and its arcana rested on the host alone.
        [Test]
        private static void ThePressJustBeforeTheMeterIsFull() => Orders.AllAreWell("a press just before the meter is full", Moment(Do(What.Full, 0, 0),
            Do(What.Press, Signature, 0, 1, 2, 3, 4), Do(What.Release, Signature, 0, 1, 2)), 1);

        // As the original: a button that is held begins the signature as soon as the meter is full, also out of a stun. The other screens by that word only.
        [Test(Parts = 2)]
        private static void ASignatureThatIsHeld() => Orders.AllAreWell("a held signature", Moment(Do(What.Press, Signature, 0), Do(What.Blow, 0, 2, 8, 13),
            Do(What.Full, 0, 0, 2, 8, 14), Do(What.Release, Signature, 1, 4, 12, 20)), 1);

        // playthrough-earth 2026-12-30_14-49-56, 348.7 s: the parry came on the host just before the third swing, on the player's screen just after it began. The host made up for it.
        [Test(Parts = 1)]
        private static void AParryInAHeldArcana() => Orders.AllAreWell("a parry in a held arcana", Moment(Do(What.Press, Charged, 0),
            Do(What.Parry, 0, 6, 7, 12), Do(What.Release, Charged, 12, 17, 23)), 1); // around its second throw and in its third; let go in the parry, in the first throw after it and in the second

        // moments-random 2026-12-28_22-25-18, 151.6 s: the own wizard was through with its swing and cast from the held button, the host's was hit in the last frame.
        [Test(Parts = 1)]
        private static void ABlowAsAHeldArcanaWasToBegin() => Orders.AllAreWell("a blow as a held arcana was to begin", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Charged, 3), Do(What.Blow, 0, 2, 4, 5, 6, 7, 8), Do(What.Release, Charged, 1, 5, 20)), 1); // later the host's swing is over, and a late copy's is cut

        // BOTFIX: at the end of a cast the held arcana begins, and one tapped a moment later does nothing.
        [Test(Parts = 1)]
        private static void ATapBesideAHeldArcana() => Orders.AllAreWell("a tap beside a held arcana", Moment(Do(What.Press, Plain, 0), Do(What.Release, Plain, 2),
            Do(What.Press, Signature, 4, 7), Do(What.Press, Charged, 3, 4, 5, 6, 7, 8), Do(What.Release, Charged, 1, 3), Do(What.Release, Signature, 3)), 1);

        // SWAP2: the loadout comes by another line than the press that was made with it.
        [Test(Parts = 10)]
        private static void ASwapAndAPress() => Orders.AllAreWell("a swap and a press", Moment(Do(What.Swap, 0, 0), Do(What.Press, Plain, 0, 1, 2, 3, 5), Do(What.Release, Plain, 1, 2, 3)), 2);

        // moments-1 2026-12-31_01-05-26, 190.8 s: the arcana strikes as it begins, and is swapped in that very frame or soon after it. The press was made with the old one.
        [Test(Parts = 4)]
        private static void APressAndASwapInItsFrame() => Orders.AllAreWell("a press and a swap in its frame", Moment(Do(What.Press, Plain, 0), Do(What.SwapAfter, 0, 0, 1, 2),
            Do(What.Release, Plain, 1, 3)), 2);

        [Test(Parts = 1)]
        private static void ASwapAPressAndABlow() => Orders.AllAreWell("a swap, a press and a blow", Moment(Do(What.Blow, 0, 0), Do(What.Swap, 0, 1, 12), Do(What.Press, Plain, 0, 1, 2, 3, 4),
            Do(What.Release, Plain, 2)), 1);

        // MOMENTFIX: the ice comes before a signature of the same frame.
        [Test(Parts = 2)]
        private static void IceAndASignature() => Orders.AllAreWell("ice and a signature", Moment(Do(What.Full, 0, 0), Do(What.Press, Signature, 6, 8, 9, 10, 11, 12),
            Do(What.Ice, 0, 0, 1, 2, 3, 4), Do(What.Release, Signature, 2, 20)), 1);

        // MOMENTFIX: ice begins a frame after its blow, and a press in that frame does nothing.
        [Test(Parts = 1)]
        private static void IceAndAPress() => Orders.AllAreWell("ice and a press", Moment(Do(What.Ice, 0, 0),
            Do(What.Press, Plain, 0, 1, 2, 3, 6, 13, 14, 15, 16, 17), Do(What.Release, Plain, 2)), 1);

        // RANDFIGHT3: the host's wizard is out of a moment of ice before the press is there that was made as the ice began here.
        // It must be cast on every screen: the host's cast of it says that something was tested.
        [Test(Parts = 1)]
        private static void ABriefIceAndAPress() => Orders.AllAreWell("a brief ice and a press", Moment(Do(What.BriefIce, Plain, 0), Do(What.Release, Plain, 20, 30)), 1);

        // A player leaves with a button down, and is back at once in the same slot, counting from the beginning. The friend sees what the host saw: every press
        // once, none of the wizard before, and no button stays down.
        [Test]
        private static void SomebodyLeavesAndComesBack() => Orders.AllAreWell("somebody leaves and comes back", way =>
        {
            const int Slot = 1, Friend = 2;
            int leaves = 14 + way.Any("leaves", "1 frame after the press", "3 frames after it"), backAt = leaves + new[] { 1, 2, 6 }[way.Any("is back after", "1 frame", "2 frames", "6 frames")];
            var toFriend = new Wire("input to the friend");
            var goodbye = new Wire("goodbye", reliable: true);
            var back = new Wire("friend's input");
            InputStreams own = new InputStreams(), host = new InputStreams(), friend = new InputStreams();
            PressQueue atHost = new PressQueue(), atFriend = new PressQueue();
            InputState hosts = new InputState { Slot = Slot }, friends = new InputState { Slot = Slot };
            List<string> hostSaw = new List<string>(), friendSaw = new List<string>();
            ushort seq = 500, friendSeq = 0;

            void Hear(byte[] message)
            {
                var news = friend.Take(message, 0, out var state);
                if (news == null) return;
                atFriend.Move(friends, state, news);
                atFriend.Add(news, 0);
                atFriend.Hold(friends, state.HeldButtons);
            }

            void Turn(PressQueue queue, InputState wizard, List<string> saw)
            {
                wizard.PressedButtons.Clear();
                wizard.ReleasedButtons.Clear();
                if (queue.Count == 0) return;
                queue.Next(wizard, false);
                saw.AddRange(wizard.PressedButtons);
            }

            for (int frame = 5; frame < 60; frame++)
            {
                bool asks = frame >= 12 && frame <= backAt + 5;
                foreach (int half in new[] { 0, 1 })
                    foreach (var wire in new[] { goodbye, toFriend, back }) wire.Arrive(2 * frame + half);
                if (frame == leaves) // NetManager.LetGoOfInput
                {
                    var last = new InputState { Slot = Slot };
                    last.ReleasedButtons.UnionWith(hosts.HeldButtons);
                    atHost.LetGo(last.ReleasedButtons);
                    hosts = new InputState { Slot = Slot };
                    host.Restart(Slot);
                    byte[] message = host.Pack(Friend, last, true);
                    goodbye.Send(way, frame, true, () => Hear(message));
                }
                if (frame == backAt)
                {
                    own = new InputStreams();
                    host.Joined(Slot);
                    seq = 0;
                }
                if (frame < leaves || frame >= backAt)
                {
                    int since = frame < leaves ? frame - 13 : frame - backAt - 1; // presses in that frame, and lets go of it only the second time
                    var input = new InputState { Slot = Slot, Seq = ++seq };
                    string button = frame < leaves ? "Skill1" : "Skill2";
                    if (since == 0) input.PressedButtons.Add(button);
                    if (since >= 0 && (frame < leaves || since < 3)) input.HeldButtons.Add(button);
                    if (frame >= backAt && since == 3) input.ReleasedButtons.Add(button);
                    var news = host.Take(own.Pack(0, input, false), Slot, out var state)!;
                    byte[] forward = host.Forward(Friend, state, news);
                    toFriend.Send(way, frame, asks, () => Hear(forward));
                    atHost.Move(hosts, state, news);
                    atHost.Add(news, 0);
                    atHost.Hold(hosts, state.HeldButtons);
                }
                Turn(atHost, hosts, hostSaw);
                Turn(atFriend, friends, friendSaw);
                byte[] answer = friend.Pack(0, new InputState { Slot = Friend, Seq = ++friendSeq }, false);
                back.Send(way, frame, false, () => host.Take(answer, Friend, out _));
            }
            if (string.Join(" ", hostSaw) != "Skill1 Skill2") return "the host saw " + string.Join(" ", hostSaw);
            // The first press can be gone with the one who left; the second never is.
            if (string.Join(" ", friendSaw) != "Skill1 Skill2" && string.Join(" ", friendSaw) != "Skill2") return "the friend saw " + string.Join(" ", friendSaw);
            return atFriend.Count > 0 || friends.HeldButtons.Count > 0 || hosts.HeldButtons.Count > 0 ? "a button stays down or a press waits" : null;
        }, 2);

        // Two rounds of a versus match at a guest whose game is ahead, behind or stands still. As VersusRound.FollowHost; a frame is a tenth of a second.
        [Test]
        private static void TwoRoundsOfAMatch() => Orders.AllAreWell("two rounds", way =>
        {
            const int Shown = 30, Count = 20; // the result; the countdown
            int second = new[] { 1, 5, 40 }[way.Any("the second round lasts", "0.1 s", "0.5 s", "4 s")];
            int slower = way.Any("the guest's game is", "as fast", "0.3 s faster", "0.8 s slower") switch { 1 => -3, 2 => 8, _ => 0 };
            int standsAt = new[] { 1000, 9, 25, 45, 58 }[way.Any("the guest's game stands", "never", "at the first result", "while it is shown", "at the reset", "in the countdown")];
            int standsFor = standsAt == 1000 ? 0 : new[] { 20, 80 }[way.Any("for", "2 s", "8 s")];
            var toGuest = new Wire("news of the match", reliable: true);
            var follower = new RoundFollower();
            var heard = new List<System.Action>();
            var counted = new List<int>();
            int resets = 0, overUntil = 0, liveAt = 0;
            bool live = true, over = false;
            int firstEnd = 10, firstReset = firstEnd + Shown, secondEnd = firstReset + Count + second, secondReset = secondEnd + Shown;
            void Say(int frame, bool result, int number)
            {
                var news = new VersusNews { Kind = result ? VersusNewsKind.Result : VersusNewsKind.NextRound, Winner = number };
                toGuest.Send(way, frame, true, () => heard.Add(() => { if (result) follower.HearResult(news, _tenths / 10f); else follower.HearReset(); }));
            }
            for (int frame = 0; frame < secondReset + 130; frame++)
            {
                _tenths = frame;
                if (frame == firstEnd) Say(frame, true, 0);
                if (frame == firstReset) Say(frame, false, 0);
                if (frame == secondEnd) Say(frame, true, 1);
                if (frame == secondReset) Say(frame, false, 0);
                toGuest.Arrive(2 * frame);
                toGuest.Arrive(2 * frame + 1);
                if (frame >= standsAt && frame < standsAt + standsFor) continue;
                foreach (var news in heard) news();
                heard.Clear();
                float now = frame / 10f;
                void Reset()
                {
                    resets++;
                    live = over = false;
                    liveAt = frame + Count + slower;
                }
                // the game
                if (!live && !over && frame >= liveAt) live = true;
                if (live && !over && follower.EndDue(false, now))
                {
                    over = true;
                    live = false;
                    overUntil = frame + Shown + slower;
                    if (follower.TakeResult() is VersusNews shown) counted.Add(shown.Winner);
                }
                if (over && frame == overUntil && follower.MayReset()) Reset();
                // FollowHost
                if (follower.BellDue(live || over, now)) live = true;
                bool due = follower.ResetDue(live, over, now);
                if (follower.TakeMissed() is VersusNews missed) counted.Add(missed.Winner);
                if (due) Reset();
            }
            if (string.Join(" ", counted) != "0 1") return $"the wins that count here: {string.Join(" ", counted)}";
            if (!live || over || resets > 2) return $"in the third round the game here is {(live ? "live" : over ? "over" : "waiting")} after {resets} resets";
            return follower.Result != null || follower.Waiting ? "something is left over" : null;
        }, 2);

        [System.ThreadStatic] private static int _tenths;

        // An enemy attacks, is hit and stands still for good. The messages go out 20 times a second, and not in each of them is an enemy that rests.
        [Test]
        private static void AnEnemyThatComesToRest() => Orders.AllAreWell("an enemy that comes to rest", way =>
        {
            int attacks = 8, ends = attacks + 1 + way.Any("the attack lasts", "1 message", "2 messages", "3 messages"), hit = ends + way.Any("a blow after", "none", "1 message", "2 messages");
            var line = new Wire("enemy state");
            var stream = new EnemyStream();
            var read = new List<EnemyStateEntry>();
            EnemyTrack? track = null;
            int now = 0;
            EnemyStateEntry At(int tick) => new EnemyStateEntry
            {
                Id = 7, X = 10f + System.Math.Max(0, System.Math.Min(tick, ends) - attacks), Y = 5f, Facing = 1, MaxHp = 100, Hp = tick >= hit ? 60 : 100, Target = EnemyWire.NoTarget,
                StateSeq = (byte)(tick < attacks ? 0 : tick < ends ? 1 : 2), State = tick >= attacks && tick < ends ? "LanceAttack" : "Idle"
            };
            for (int tick = 0; tick < 56; tick++) // one at rest is in every eighth message, and three of those can be lost
            {
                now = tick;
                line.Arrive(2 * tick);
                line.Arrive(2 * tick + 1);
                var due = new List<EnemyStateEntry> { At(tick) };
                stream.KeepDue((ushort)(65530 + tick), due);
                foreach (byte[] message in EnemyWire.WriteState((ushort)(65530 + tick), due))
                    line.Send(way, tick, tick >= attacks && tick <= hit + 6, () =>
                    {
                        ushort sent = EnemyWire.ReadState(message, read);
                        foreach (var entry in read)
                            if (track == null) track = new EnemyTrack(sent, entry, now * EnemyTrack.SendInterval);
                            else track.Receive(sent, entry, now * EnemyTrack.SendInterval);
                    });
            }
            return track != null && EnemyWire.LooksSame(track.Entry, At(40)) ? null : $"it is in {track?.Entry.State} at {track?.Entry.X} with {track?.Entry.Hp} on the guest";
        }, 2, threads: 1); // EnemyWire has one buffer

        // A menu opens and closes while a button goes down and up twice. The wizard hears a press as a whole or not at all, and the second one, long after the menu, always.
        [Test]
        private static void AMenuAndAButton() => Orders.AllAreWell("a menu and a button", way =>
        {
            string[] frames = { "0 frames", "1 frame", "2 frames", "3 frames", "4 frames", "5 frames", "6 frames" };
            int opens = 3 + way.Any("the menu opens after", frames), closes = opens + 1 + way.Any("it closes after 1 and", frames);
            int down = 3 + way.Any("the button goes down after", frames), up = down + 1 + way.Any("it goes up after 1 and", frames);
            var spent = new SpentPresses(1);
            string heard = "";
            bool hears = false;
            for (int frame = 0; frame < 40; frame++)
            {
                bool menu = frame >= opens && frame < closes, held = frame >= down && frame < up || frame >= 30 && frame < 33;
                bool goesDown = frame == down || frame == 30, goesUp = frame == up || frame == 33, isSpent = spent.IsSpent(0, menu, goesDown); // InputCapture
                if (goesDown && !isSpent) hears = true;
                if (!menu)
                {
                    if (goesDown && !isSpent) heard += frame == 30 ? "second " : "first ";
                    if (held && !isSpent && !hears) return $"the button is down in frame {frame} without a press";
                    if (goesDown && !isSpent && frame == closes) return "the press that closed the menu";
                }
                else if (goesDown) hears = false;
                if (held && !menu && isSpent && hears) return $"a button that is down is lost in frame {frame}";
                if (goesUp) hears = false;
                spent.Follow(0, menu, goesDown, held);
                spent.EndFrame(menu);
            }
            bool free = down < opens || down > closes;
            return heard == (free ? "first second " : "second ") ? null : $"the wizard heard \"{heard}\"";
        }, 0);

        // The own wizard falls, gets up and falls again, and its player leaves and comes back meanwhile. PlayerStateSync.ClientApply: news of a wizard that lives
        // does not count while the one here lies there and nobody has told it to get up.
        [Test]
        private static void TwoDeathsAreTwoInTheSave() => Orders.AllAreWell("two deaths", way =>
        {
            int first = 5, rises = first + new[] { 4, 9 }[way.Any("it gets up after", "4 frames", "9 frames")], second = rises + 8;
            int isBack = new[] { 1000, first + 2, second + 3, second + 9 }[way.Any("a new wizard for its player", "never", "in the first death", "soon in the second", "late in the second")];
            var state = new Wire("state to the player");
            var news = new Wire("falls and gets up", reliable: true);
            var order = new StreamOrder();
            var death = new OwnDeath();
            int counted = 0;
            bool lies = false;
            void Falls()
            {
                if (lies) return;
                lies = true;
                if (death.IsNew()) counted++;
            }
            for (int frame = 0; frame < 45; frame++)
            {
                bool dead = frame >= first && frame < rises || frame >= second;
                byte[] number = System.BitConverter.GetBytes((ushort)(65530 + frame));
                state.Send(way, frame, frame >= first - 1 && frame <= second + 3, () =>
                {
                    if (!order.IsNewer(number)) return;
                    if (dead) Falls();
                    else if (!lies) death.Alive();
                });
                if (frame == first || frame == second) news.Send(way, frame, true, Falls);
                if (frame == rises) news.Send(way, frame, true, () => lies = false);
                state.Arrive(2 * frame);
                news.Arrive(2 * frame);
                if (frame == isBack) lies = false; // a new one; the host's still lies there
                state.Arrive(2 * frame + 1);
                news.Arrive(2 * frame + 1);
            }
            return counted == 2 ? null : $"{counted} deaths in the save";
        }, 1);

        // The own wizard flies to and fro. No place that the host tells of an input of that flight is compared, and soon after the landing they are again.
        [Test]
        private static void AFlightThatIsNotCompared() => Orders.AllAreWell("a flight that is not compared", way =>
        {
            int from = 6, to = from + new[] { 1, 3, 12 }[way.Any("it flies for", "1 frame", "3 frames", "12 frames")], stands = way.Any("the host's game stands for", "0 frames", "8 frames") * 8;
            var input = new Wire("input to the host");
            var state = new Wire("state to the player");
            var order = new StreamOrder();
            var flight = new FlightInputs();
            const int Start = 65520; // the numbers begin anew in it
            int applied = -1, news = -1, compared = -1;
            for (int frame = 0; frame < 60; frame++)
            {
                input.Arrive(2 * frame);
                if (frame >= from && frame < to) flight.Flies((ushort)(Start + frame)); // OwnActionPrediction.RecordPosition
                state.Arrive(2 * frame);
                if (news >= 0) // PlayerStateSync.ClientApply, after the wizards had their turn
                {
                    if (!flight.Covers(frame >= from && frame < to, (ushort)(Start + frame), (ushort)(Start + news)))
                    {
                        if (news >= from && news < to) return $"in frame {frame} the place of input {news} is compared";
                        compared = frame;
                    }
                    news = -1;
                }
                int sent = frame, told = applied;
                bool asks = frame >= from - 2 && frame <= to + 4;
                input.Send(way, frame, asks, () => applied = System.Math.Max(applied, sent));
                if (told >= 0 && (frame < from || frame >= from + stands))
                    state.Send(way, frame, asks, () => { if (order.IsNewer(System.BitConverter.GetBytes((ushort)sent))) news = told; });
                input.Arrive(2 * frame + 1);
                state.Arrive(2 * frame + 1);
            }
            return compared >= 58 ? null : $"compared last in frame {compared}";
        }, 1);

        // A ghost collects souls and gets up. Each message is complete, and nothing that was true before comes back.
        [Test]
        private static void AFallenFriendGetsUp() => Orders.AllAreWell("a fallen friend gets up", way =>
        {
            var line = new Wire("fallen wizards");
            var order = new StreamOrder();
            FallenState? shown = null;
            string? wrong = null;
            for (int tick = 0; tick < 30; tick++)
            {
                line.Arrive(2 * tick);
                line.Arrive(2 * tick + 1);
                var state = new FallenState { Number = (ushort)(65530 + tick) };
                if (tick < 9) state.Wizards.Add(new FallenWizard { Slot = 1, How = tick < 8 ? Fallen.Ghost : Fallen.GettingUp, Souls = (ushort)(tick / 2), Watched = 0 });
                byte[] message = state.Serialize();
                line.Send(way, tick, tick < 12, () =>
                {
                    if (!order.IsNewer(message)) return;
                    var next = FallenState.Deserialize(message);
                    if (shown != null && (next.Wizards.Count > shown.Wizards.Count
                        || next.Wizards.Count > 0 && (next.Wizards[0].How < shown.Wizards[0].How || next.Wizards[0].Souls < shown.Wizards[0].Souls))) wrong = "it goes back to an earlier state";
                    shown = next;
                });
            }
            return wrong ?? (shown != null && shown.IsEmpty ? null : "it still lies there");
        }, 2);
    }
}
