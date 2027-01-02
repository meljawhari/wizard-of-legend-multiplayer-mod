// Network/MeetingBook.cs
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class MeetingBookTests
    {
        private static CastId Cast(ushort press) => new CastId { Skill = 2, Press = press, Number = 1 };

        private static MeetingBook.Meeting Here(ushort enemy, ushort press = 7, float at = 0f, Catcher by = Catcher.PiercingShock) => new MeetingBook.Meeting
        {
            By = by, Caster = 1, Cast = Cast(press), Target = MeetingBook.KeyOf(TargetCaught.Enemy, enemy), At = at
        };

        private static TargetCaught Word(ushort enemy, ushort press = 7, Catcher by = Catcher.PiercingShock, byte caster = 1) =>
            new TargetCaught { By = by, Caster = caster, Cast = Cast(press), Target = TargetCaught.Enemy, EnemyId = enemy };

        [Test]
        private static void AShotThatIsPutOnFliesAsMuchShorter()
        {
            T.Check(System.Math.Abs(MeetingBook.SkippedSec(3f, 4f, 0.6f, 0.8f, 25f) - 0.2f) < 1e-4f, "five units on at 25 a second");
            T.Check(System.Math.Abs(MeetingBook.SkippedSec(-3f, -4f, 6f, 8f, 25f) + 0.2f) < 1e-4f, "put back: longer, however long its direction is written");
            T.Check(System.Math.Abs(MeetingBook.SkippedSec(-0.8f, 0.6f, 0.6f, 0.8f, 25f)) < 1e-4f, "to the side only");
            T.Equal(0f, MeetingBook.SkippedSec(3f, 4f, 0f, 0f, 25f), "one without a direction");
            T.Equal(0f, MeetingBook.SkippedSec(3f, 4f, 1f, 0f, 0f), "one that stands");
        }

        [Test]
        private static void TheHostsWordIsAnsweredOnce()
        {
            var book = new MeetingBook();
            book.Met(Here(5));
            T.Equal(MeetingBook.Answer.Known, book.Hear(Word(5), true, out var here), "the same one");
            T.Check(here != null, "it is given back");
            T.Equal(0, book.Count, "and settled");
            T.Equal(MeetingBook.Answer.New, book.Hear(Word(5), true, out here), "a second meeting did not happen here");
            T.Check(here == null, "nothing to give back");
        }

        // For the steps of arcana-meets in which the own touch must come before the word.
        [Test]
        private static void ItSaysWhetherACastHasMetSomebody()
        {
            var book = new MeetingBook();
            T.Check(!book.Has(Word(5)), "nobody yet");
            book.Met(Here(6));
            T.Check(book.Has(Word(5)) && !book.Has(Word(5, press: 8)) && !book.Has(Word(5, caster: 0)), "this cast, whomever it met, and no other one");
            book.Hear(Word(6), false, out _);
            T.Check(!book.Has(Word(5)), "the word has settled it");
        }

        // The word about the third falcon of a cast is here before that falcon. The one before took it, and the third was taken back.
        [Test]
        private static void AWordWaitsForTheOneThatItNames()
        {
            const float late = MeetingBook.ToComeSec;
            var said = new TargetCaught { By = Catcher.LightningSword, Caster = 0, Target = 2, Thing = 604 };
            T.Check(MeetingBook.IsForAnother(said, Catcher.LightningSword, 0, 1, isIt: true), "the word names wizard 2 and it touches wizard 1");
            T.Check(!MeetingBook.IsForAnother(said, Catcher.LightningSword, 0, 2, isIt: true), "it touches the one that the word names");
            T.Check(!MeetingBook.IsForAnother(said, Catcher.LightningSword, 0, 1, isIt: false), "the word is about another sword");
            T.Check(!MeetingBook.IsForAnother(said, Catcher.LightningSword, 3, 1, isIt: true), "of another wizard");
            T.Check(!MeetingBook.IsForAnother(new TargetCaught { By = Catcher.LightningSword, Target = TargetCaught.Nobody }, Catcher.LightningSword, 0, 1, isIt: true), "the host's met nobody: that is GoesPast");

            T.Check(!MeetingBook.MayBeMeant(603, 604, free: false, waited: 0f), "one that has met somebody already is another");
            T.Check(!MeetingBook.MayBeMeant(603, 604, free: false, waited: 2 * late), "however long the word waits");
            T.Check(!MeetingBook.MayBeMeant(603, 604, free: true, waited: 0f), "one that still flies is another too, while the right one can come");
            T.Check(MeetingBook.MayBeMeant(603, 604, free: true, waited: late), "after that the place decides");
            T.Check(MeetingBook.MayBeMeant(604, 604, free: false, waited: 0f), "the very one");
            T.Check(MeetingBook.MayBeMeant(0, 604, free: false, waited: 0f) && MeetingBook.MayBeMeant(603, 0, free: false, waited: 0f), "without a number the place decides");
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1802.3 s. The cast began late here: every word about a rock was here before that rock.
        [Test]
        private static void EachRockOfAnEarthReboundGetsItsOwnWord()
        {
            foreach (var by in new[] { Catcher.ReboundRock, Catcher.Rogue, Catcher.Falcon }) T.Check(MeetingBook.HasOwnNumber(by), by + " has one number on all screens");
            foreach (var by in new[] { Catcher.CurrentBurst, Catcher.ChargedArrow, Catcher.EarthRebound, Catcher.EarthWheel, Catcher.LightningSword }) T.Check(!MeetingBook.HasOwnNumber(by), "one " + by + " stands for another, it has no number, or it is a cast");
            int[] rocks = { 701, 702, 703 };
            var met = new System.Collections.Generic.List<int>();
            var words = new System.Collections.Generic.List<int>(rocks);
            for (int there = 1; there <= rocks.Length; there++) // the rocks come one by one, and the words wait
                foreach (int word in words.ToArray())
                    for (int i = 0; i < there; i++)
                    {
                        bool free = !met.Contains(rocks[i]);
                        if (!MeetingBook.MayBeMeant(rocks[i], word, free, waited: 0.1f)) continue;
                        if (free) met.Add(rocks[i]);
                        words.Remove(word);
                        break;
                    }
            T.Equal(3, met.Count, "each has met somebody, and none has taken the word of another");

            var book = new MeetingBook();
            var second = Here(1, by: Catcher.ReboundRock);
            second.Mark = 702;
            book.Met(second);
            var third = Word(1, by: Catcher.ReboundRock);
            third.Thing = 703;
            T.Equal(MeetingBook.Answer.New, book.Hear(third, false, out _, itself: MeetingBook.HasOwnNumber(Catcher.ReboundRock)), "what the second one touched here is not the third's");
            T.Equal(1, book.Count, "the second still waits for its own word");
        }

        [Test]
        private static void AFalconsMeetingIsNotAnothers()
        {
            var book = new MeetingBook();
            var second = Here(5, by: Catcher.Falcon);
            second.Mark = 603;
            book.Met(second);
            var third = Word(5, by: Catcher.Falcon);
            third.Thing = 604;
            T.Equal(MeetingBook.Answer.New, book.Hear(third, false, out _, itself: true), "the third did not meet anybody here yet");
            T.Equal(1, book.Count, "the second still waits for its own word");
            third.Thing = 603;
            T.Equal(MeetingBook.Answer.Known, book.Hear(third, false, out _, itself: true), "and gets it");
            book.Met(second);
            third.Thing = 604;
            T.Equal(MeetingBook.Answer.Known, book.Hear(third, false, out _), "bolts of one volley stand for each other");
        }

        [Test]
        private static void AWizardThatMetNobodySlidesForTheRestOfItsTime()
        {
            T.Check(MeetingBook.SlideLeft(false, 0.2f) == MeetingBook.SlideSec, "a friend's copy: all of it");
            T.Check(MeetingBook.SlideLeft(true, 0f) == MeetingBook.SlideSec, "the own one without a delay");
            T.Check(System.Math.Abs(MeetingBook.SlideLeft(true, 0.1f) - 0.15f) < 0.001f, "the own one has slid for the round trip already");
            T.Check(MeetingBook.SlideLeft(true, 0.4f) == 0f, "or all of it");
        }

        // The friend's copy ran 80 ms behind, and the word was here before it came so far (arcana-meets-versus-2 2026-12-30_11-47-52, 34.4 s).
        [Test]
        private static void ACopyBehindTheWordGoesPast()
        {
            var book = new MeetingBook();
            var nobody = Word(0, by: Catcher.TeleStrike);
            nobody.Target = TargetCaught.Nobody;
            T.Check(!book.GoesPast(Word(5, by: Catcher.TeleStrike), 1f), "nothing was said yet: it touches as ever");
            T.Check(!book.HeardNobody(nobody, 1f, _ => true), "the word is here first, and there is nothing to undo");
            T.Check(book.GoesPast(Word(5, by: Catcher.TeleStrike), 1.05f), "whomever it touches then, it goes past");
            T.Check(!book.GoesPast(Word(5, by: Catcher.BlazingBlitz), 1.05f), "not another arcana");
            var next = Word(5, by: Catcher.TeleStrike);
            next.Cast = Cast(8);
            T.Check(!book.GoesPast(next, 1.05f), "not the next cast");
            T.Check(!book.GoesPast(Word(5, by: Catcher.TeleStrike), 1f + MeetingBook.ForgetSec), "and it is forgotten");
            book.HeardNobody(nobody, 9f, _ => true);
            book.Clear();
            T.Check(!book.GoesPast(Word(5, by: Catcher.TeleStrike), 9f), "with the scene too");
        }

        // The own wizard leapt to somebody whom the host's vine had missed, and came back only after a quarter of a second and a round trip.
        [Test]
        private static void TheHostSaysThatItMetNobody()
        {
            var book = new MeetingBook();
            int undone = 0;
            bool Undo(MeetingBook.Meeting m) { undone++; return true; }
            var nobody = Word(0, by: Catcher.Vine);
            nobody.Target = TargetCaught.Nobody;
            T.Check(!book.HeardNobody(nobody, 0f, Undo), "it met nobody here either");
            book.Met(Here(5, by: Catcher.Vine));
            book.Met(Here(5, press: 8, by: Catcher.Vine));
            T.Check(book.HeardNobody(nobody, 0f, Undo) && undone == 1 && book.Count == 1, "this cast alone is undone, at once");
            T.Check(!book.HeardNobody(nobody, 0f, Undo), "once");
            nobody.Cast = Cast(8);
            book.Unsaid(0.5f, 0.35f, Undo);
            T.Check(undone == 2 && book.Count == 0, "a long dash: the patience was over first");
            T.Check(book.HeardNobody(nobody, 0f, Undo) && undone == 2, "it still tells that the place is wrong, and undoes nothing twice");
            book.Met(Here(5, by: Catcher.Vine));
            T.Check(!book.HeardNobody(Word(0, by: Catcher.FlamePunch), 0f, Undo) && book.Count == 1, "another arcana's");
        }

        // A Blazing Blitz that caught a body does not end before the host has said whom its own met (playthrough-earth 2026-12-30_17-08-13, 781.8 s).
        [Test]
        private static void ItIsAskedUntilTheWordIsHereOrThePatienceIsOver()
        {
            var book = new MeetingBook();
            object blitz = new object(), another = new object();
            T.Check(!book.IsAsked(blitz, 0f, 0.3f), "it met nobody");
            var met = Here(5);
            met.Who = blitz;
            met.At = 1f;
            book.Met(met);
            T.Check(book.IsAsked(blitz, 1f, 0.3f) && book.IsAsked(blitz, 1.29f, 0.3f), "no word yet");
            T.Check(!book.IsAsked(another, 1f, 0.3f), "another cast");
            T.Check(!book.IsAsked(blitz, 1.31f, 0.3f), "the patience is over, though nothing has undone it");
            T.Check(book.Hear(Word(9), false, out _) == MeetingBook.Answer.OtherHere && !book.IsAsked(blitz, 1f, 0.3f), "the word is here");
        }

        [Test]
        private static void ACastThatMetNobodyIsToldOnce()
        {
            var ends = new CastEnds(4);
            bool Frame(bool can, ushort press, int lunge, out TargetCaught nobody) => ends.Ended(1, can, Catcher.FreezingLunge, Cast(press), lunge, out nobody);
            T.Check(!Frame(true, 7, 1, out _) && !Frame(true, 7, 1, out _), "it still runs");
            T.Check(Frame(true, 7, 2, out var nobody) && nobody.Target == TargetCaught.Nobody && nobody.Caster == 1 && nobody.Thing == 1 && nobody.Cast.Equals(Cast(7)), "its first lunge is over");
            ends.Met(1, Catcher.FreezingLunge, Cast(7), 2);
            T.Check(!Frame(true, 7, 2, out _) && !Frame(true, 7, 3, out _), "the second met somebody: the guests know");
            T.Check(Frame(true, 9, 1, out nobody) && nobody.Thing == 3 && nobody.Cast.Equals(Cast(7)), "the next cast ends the one before");
            T.Check(Frame(false, 0, 0, out nobody) && nobody.Cast.Equals(Cast(9)) && !Frame(false, 0, 0, out _), "the end is told once");
            ends.Met(1, Catcher.FreezingLunge, Cast(10), 1);
            T.Check(!Frame(false, 0, 0, out _), "it met somebody in its first frame");
            ends.Met(1, Catcher.Vine, Cast(11), 12345);
            T.Check(!ends.Ended(1, true, Catcher.Vine, Cast(11), 0, out _) && !ends.Ended(1, false, Catcher.Vine, default(CastId), 0, out _), "a vine that met somebody: the number is only the vine's");
            T.Equal(nobody, TargetCaughtWire.Read(TargetCaughtWire.Write(nobody)), "over the wire");
            // soak-versus-4p 2026-12-29_22-02-09, 77.6 s: a whip caught a wizard on three guests that had dashed away on the host. Told as soon as its cast has had its turn.
            T.Check(!ends.Ended(1, true, Catcher.ShockWhip, Cast(12), 0, out _) && ends.Ended(1, false, Catcher.ShockWhip, default(CastId), 0, out nobody) && nobody.By == Catcher.ShockWhip
                && nobody.Equals(TargetCaughtWire.Read(TargetCaughtWire.Write(nobody))), "the whip has met nobody");
            var struck = new MeetingBook();
            struck.Met(new MeetingBook.Meeting { By = Catcher.ShockWhip, Caster = 1, Cast = Cast(12), Target = 0 });
            struck.Met(new MeetingBook.Meeting { By = Catcher.ShockWhip, Caster = 1, Cast = Cast(12), Target = 2 });
            int back = 0;
            T.Check(struck.HeardNobody(nobody, 0f, _ => ++back > 0) && back == 2 && struck.Count == 0, "both that it caught here are taken back");
            nobody.By = Catcher.Rock;
            T.Throws<System.IO.InvalidDataException>(() => TargetCaughtWire.Read(TargetCaughtWire.Write(nobody)), "only a cast can say so");
        }

        // spells-air 2026-12-27_21-52-33, 20.6 s: both screens' arrow met the same knight, 4 units apart.
        [Test]
        private static void OfSeveralMetHereTheMarkPicks()
        {
            var book = new MeetingBook();
            var first = Here(5, by: Catcher.WindBall); first.Mark = 41;
            var second = Here(5, by: Catcher.WindBall); second.Mark = 42;
            book.Met(first);
            book.Met(second);
            var word = Word(5, by: Catcher.WindBall); word.Thing = 42;
            T.Equal(MeetingBook.Answer.Known, book.Hear(word, true, out var here), "met here");
            T.Check(ReferenceEquals(here, second), "the one with the number, not the oldest");
            word.Thing = 99;
            T.Equal(MeetingBook.Answer.Known, book.Hear(word, true, out here), "a number that none has: as before");
            T.Check(ReferenceEquals(here, first), "the one that is left");
        }

        [Test]
        private static void AThingGoesToWhereTheHostsMet()
        {
            var here = Here(5, by: Catcher.ChargedArrow);
            here.X = 4f;
            here.Y = 39f;
            var word = Word(5, by: Catcher.ChargedArrow);
            word.X = 8f;
            word.Y = 39.5f;
            T.Check(MeetingBook.MetElsewhere(here, word, out float dx, out float dy), "too far apart");
            T.Equal(4f, dx, "along");
            T.Equal(0.5f, dy, "across");
            word.X = 4.9f;
            word.Y = 39f;
            T.Check(!MeetingBook.MetElsewhere(here, word, out _, out _), "near enough");
        }

        // spells-versus-lightning-host 2026-12-28_22-10-05: of two bolts side by side the host's one met the wizard, and the guest's other one.
        [Test]
        private static void WhichOfSeveralBoltsMetIsTheHostsWord()
        {
            var here = Here(5, by: Catcher.CurrentBurst);
            var word = Word(5, by: Catcher.CurrentBurst);
            here.Mark = 27;
            word.Thing = 28;
            T.Check(MeetingBook.IsAnother(here, word), "another bolt");
            word.Thing = 27;
            T.Check(!MeetingBook.IsAnother(here, word), "the same");
            word.Thing = 0;
            T.Check(!MeetingBook.IsAnother(here, word), "the host does not know which");
            here.Mark = 0;
            word.Thing = 28;
            T.Check(!MeetingBook.IsAnother(here, word), "not known here");
            T.Equal(26f, MeetingBook.GoneOn(23f, 1f, 12f, 0.25f), "the one that flies on");
            T.Equal(22.5f, MeetingBook.GoneOn(23f, 1f, -2f, 0.25f), "the one that springs back");
            T.Equal(23f, MeetingBook.GoneOn(23f, 1f, 12f, -0.1f), "never before it met");
        }

        [Test]
        private static void TheSecondMeetingOfOneCastIsNewToo()
        {
            // The upgraded Earth Drill bores twice in one cast, and meets one each time.
            var book = new MeetingBook();
            book.Met(Here(5, by: Catcher.EarthDrill));
            T.Equal(MeetingBook.Answer.Known, book.Hear(Word(5, by: Catcher.EarthDrill), false, out _), "the first");
            T.Equal(MeetingBook.Answer.New, book.Hear(Word(5, by: Catcher.EarthDrill), false, out _), "the second did not happen here");
        }

        // Three lunges in one cast of the signature, and each meets the same one.
        [Test]
        private static void EachLungeHasItsOwnWord()
        {
            MeetingBook.Meeting Lunge(int number) { var one = Here(5, by: Catcher.FreezingLunge); one.Thing = number; return one; }
            TargetCaught Said(int number) { var one = Word(5, by: Catcher.FreezingLunge); one.Thing = number; return one; }
            var book = new MeetingBook();
            book.Met(Lunge(1));
            T.Equal(MeetingBook.Answer.New, book.Hear(Said(2), false, out _), "the second met nobody here");
            T.Equal(1, book.Count, "the first still waits for its word");
            T.Equal(MeetingBook.Answer.Known, book.Hear(Said(1), false, out _), "the first");
        }

        // The pillars of a Chaos Cluster: seven at once, a few units apart.
        [Test]
        private static void OfManyThingsThatStandAboutTheOneAtTheHostsPlaceIsMeant()
        {
            MeetingBook Book()
            {
                var made = new MeetingBook();
                foreach (var (enemy, x) in new[] { ((ushort)5, 7.24f), ((ushort)6, 2.85f) })
                {
                    var here = Here(enemy, by: Catcher.ChaosPillar);
                    here.X = x;
                    here.Y = 38f;
                    made.Met(here);
                }
                return made;
            }
            TargetCaught At(ushort enemy, float x)
            {
                var word = Word(enemy, by: Catcher.ChaosPillar);
                word.X = x;
                word.Y = 38.1f;
                return word;
            }
            var book = Book();
            T.Equal(MeetingBook.Answer.New, book.Hear(At(6, 11.9f), false, out _, 1f), "a third pillar met one that another has met here");
            T.Equal(MeetingBook.Answer.New, book.Hear(At(9, 11.9f), false, out _, 1f), "and one that nobody has met here");
            T.Equal(2, book.Count, "the two here still wait for their word");
            T.Equal(MeetingBook.Answer.OtherHere, book.Hear(At(9, 2.8f), false, out var found, 1f), "this one met somebody else here");
            T.Equal(2.85f, found!.X, "the one at that place");
            T.Equal(MeetingBook.Answer.Known, book.Hear(At(5, 7.3f), false, out found, 1f), "the same one at the same place");
            T.Equal(0, book.Count, "all settled");
            T.Equal(MeetingBook.Answer.Known, Book().Hear(At(6, 11.9f), false, out _), "a thing that flies is not told apart by its place");
        }

        private static MeetingBook.Meeting Pillar(ushort enemy, float x, float y)
        {
            var here = Here(enemy, by: Catcher.ChaosPillar);
            here.X = x;
            here.Y = y;
            return here;
        }

        private static float Far(float x, float y) => (float)System.Math.Sqrt(x * x + y * y);

        [Test]
        private static void OfTwoPillarsCloseTogetherTheNearestIsMeant()
        {
            var word = Word(5, by: Catcher.ChaosPillar);
            word.X = -6.95f;
            word.Y = 37.35f;
            // The older one is 0.81 units away and met the same enemy, the nearest another one.
            var book = new MeetingBook();
            book.Met(Pillar(5, -6.53f, 38.04f));
            book.Met(Pillar(6, -6.94f, 37.35f));
            T.Equal(MeetingBook.Answer.OtherHere, book.Hear(word, false, out var found, 1f), "that one met somebody else here");
            T.Equal(-6.94f, found!.X, "the nearest, not the oldest");
            T.Equal(1, book.Count, "the other one still waits for its own word");
            book = new MeetingBook();
            book.Met(Pillar(5, -6.53f, 38.04f));
            book.Met(Pillar(5, -6.94f, 37.35f));
            T.Equal(MeetingBook.Answer.Known, book.Hear(word, false, out found, 1f), "both met the same one");
            T.Equal(-6.94f, found!.X, "the nearest again");
        }

        // spells-chaos 2026-12-28_06-33-36, 64.8 s: the pillar that the host meant was over here and had met nobody.
        [Test]
        private static void APillarThatIsOverIsNotMistakenForOneBesideIt()
        {
            var word = Word(5, by: Catcher.ChaosPillar);
            word.X = -6.95f;
            word.Y = 37.35f;
            var book = new MeetingBook();
            book.Met(Pillar(5, -6.53f, 38.04f));
            float reach = Closest.Reach(1f, new[] { Far(0.42f, 0.69f), Far(0.01f, 0f) });
            T.Equal(MeetingBook.Answer.New, book.Hear(word, false, out _, reach), "the one beside it does not take the word");
            T.Equal(1, book.Count, "and is taken back later");
            reach = Closest.Reach(1f, new[] { Far(0.42f, 0.69f) });
            T.Equal(MeetingBook.Answer.Known, book.Hear(word, false, out _, reach), "if no other stands here, it is the one meant");
            T.Equal(1f, Closest.Reach(1f, new[] { 3f }), "never farther than before");
        }

        // crate-shot 2026-12-29_19-51-04, 80.4 s: the icicle meant had broken here already, and its burn went to the one 0.3 units beside it (PropSync.StandingAt).
        [Test]
        private static void TheOneBesideABrokenPropIsNotMeant()
        {
            T.Check(2.3f - 2f >= Closest.Reach(0.3f, new[] { 0f }) && 0.2f >= Closest.Reach(0.3f, new[] { 0f }), "the one meant is broken: nobody else");
            T.Check(0f < Closest.Reach(0.3f, new[] { 0f }), "a new one at the very place of a broken one is meant");
            T.Check(0.05f < Closest.Reach(0.3f, new[] { 0.3f }), "it stands, and one beside it is broken");
        }

        // spells-chaos 2026-12-28_06-16-24, 81.009 s in the recording: the whole cast lay 0.29 units off, and one of another burst was nearer.
        [Test]
        private static void ANumberDecidesWhereverThePillarsStand()
        {
            var word = Word(5, by: Catcher.ChaosPillar);
            word.X = 0.23f;
            word.Y = 39.12f;
            word.Thing = 77;
            MeetingBook.Meeting Numbered(int thing, float x, ushort enemy = 5)
            {
                var one = Pillar(enemy, x, 39.12f);
                one.Thing = thing;
                return one;
            }
            var book = new MeetingBook();
            book.Met(Numbered(78, 0.46f));
            book.Met(Numbered(77, 0.52f, 6));
            T.Equal(MeetingBook.Answer.OtherHere, book.Hear(word, false, out var found, 1f), "the right one met somebody else");
            T.Equal(77, found!.Thing, "though the other one is nearer and met the same");
            T.Equal(MeetingBook.Answer.New, book.Hear(word, false, out _, 1f), "the other one is never meant");
            book.Met(Numbered(0, 0.46f));
            T.Equal(MeetingBook.Answer.Known, book.Hear(word, false, out found, 1f), "one without a number goes by its place");
            T.Equal(0, found!.Thing, "that one");
        }

        [Test]
        private static void TheNearestThatFitsIsTaken()
        {
            var away = new List<double> { 1.5, 0.4, 0.1, 0.9 };
            T.Equal(2, Closest.IndexOf(away, a => true, a => a, 2), "of all");
            T.Equal(1, Closest.IndexOf(away, a => a != 0.1, a => a, 2), "of those that fit");
            T.Equal(-1, Closest.IndexOf(away, a => a > 1, a => a, 1.5), "none within reach");
        }

        [Test]
        private static void ABoltMoreForEachOneMetUpToFive()
        {
            T.Check(MeetingBook.AddsBolt(5, false, false), "the fifth");
            T.Check(!MeetingBook.AddsBolt(6, false, false), "no sixth");
            T.Check(MeetingBook.AddsBolt(4, true, false), "upgraded has one from the start");
            T.Check(!MeetingBook.AddsBolt(5, true, false), "so its fifth adds none");
            T.Check(!MeetingBook.AddsBolt(2, false, true), "the signature's number is fixed");
        }

        [Test]
        private static void WordFirstOwnTouchAfterOnce()
        {
            var book = new MeetingBook();
            object cast = new object(), other = new object();
            bool Was(ushort enemy, object who, float now, ushort press = 7) =>
                book.WasDone(Catcher.PiercingShock, 1, Cast(press), MeetingBook.KeyOf(TargetCaught.Enemy, enemy), who, now);
            T.Equal(MeetingBook.Answer.New, book.Hear(Word(5), true, out _), "the word is first");
            book.Done(Word(5), cast, 10f);
            T.Check(!Was(6, cast, 10.1f), "another target");
            T.Check(!Was(5, cast, 10.1f, press: 8), "another cast");
            T.Check(!Was(5, other, 10.1f), "another thing of the same cast");
            T.Check(Was(5, cast, 10.1f), "the own touch adds nothing");
            T.Check(!Was(5, cast, 10.2f), "a second one is a new meeting");
            book.Done(Word(5), cast, 11f);
            T.Check(!Was(5, cast, 11f + MeetingBook.ForgetSec), "forgotten");
        }

        [Test]
        private static void AnotherCastWizardOrArcanaIsNotTheSame()
        {
            var book = new MeetingBook();
            book.Met(Here(5));
            T.Equal(MeetingBook.Answer.New, book.Hear(Word(5, press: 8), false, out _), "the next cast");
            T.Equal(MeetingBook.Answer.New, book.Hear(Word(5, caster: 2), false, out _), "another wizard");
            T.Equal(MeetingBook.Answer.New, book.Hear(Word(5, by: Catcher.TeleStrike), false, out _), "another arcana");
            T.Equal(1, book.Count, "the own one still waits");
        }

        [Test]
        private static void WhoElseWasMetCountsOnlyWhereThereIsOne()
        {
            var book = new MeetingBook();
            book.Met(Here(5));
            T.Equal(MeetingBook.Answer.New, book.Hear(Word(6), true, out _), "it does something for each one");
            T.Equal(MeetingBook.Answer.OtherHere, book.Hear(Word(6), false, out var here), "it meets only one");
            T.Equal(MeetingBook.KeyOf(TargetCaught.Enemy, 5), here!.Target, "whom it met here");
            T.Equal(0, book.Count, "settled: it is not taken back");
        }

        [Test]
        private static void AWizardIsNoEnemy()
        {
            var keys = new HashSet<int>();
            for (byte slot = 0; slot < 4; slot++) keys.Add(MeetingBook.KeyOf(slot, 0));
            foreach (ushort id in new ushort[] { 0, 1, 2, 3, 0x4001, 0xFFFF }) keys.Add(MeetingBook.KeyOf(TargetCaught.Enemy, id));
            T.Equal(10, keys.Count, "all different");
        }

        [Test]
        private static void WhatTheHostNeverSaysIsTakenBackOnce()
        {
            var book = new MeetingBook();
            book.Met(Here(5, at: 10f));
            book.Met(Here(6, at: 10.5f));
            var back = new List<int>();
            bool Back(MeetingBook.Meeting m) { back.Add(m.Target); return true; }
            book.Unsaid(10.2f, 0.3f, Back);
            T.Equal(0, back.Count, "the word may still come");
            book.Unsaid(10.4f, 0.3f, Back);
            book.Unsaid(10.45f, 0.3f, Back);
            T.Equal(1, back.Count, "only the first, and once");
            T.Equal(1, book.Count, "the second waits");
        }

        // moments-random-fight 2026-12-29_14-46-28, 147.7 s: the enemy died between the touch here and the host's word of it, and the pillar here was taken back.
        [Test]
        private static void TheWordAboutOneThatIsGoneStandsForTheMeetingHere()
        {
            var book = new MeetingBook();
            var word = Word(5);
            T.Check(!book.HeardOfGone(word), "nothing was seen here yet");
            book.Met(Here(5, at: 10f));
            T.Check(!book.HeardOfGone(Word(6)), "it speaks of another one");
            T.Equal(1, book.Count, "that one stays open");
            T.Check(book.HeardOfGone(word), "the same meeting");
            int back = 0;
            book.Unsaid(12f, 0.3f, _ => { back++; return true; });
            T.Equal(0, back, "nothing is taken back");
        }

        // The host ended the flame for its player and names its wizard: whomever that screen's had met, nothing is taken back.
        [Test]
        private static void AWordThatNamesTheWizardSettlesTheMeetingOfThatVeryBall()
        {
            foreach (int met in new[] { 1, MeetingBook.KeyOf(TargetCaught.Enemy, 16421) })
            {
                var book = new MeetingBook();
                book.Met(new MeetingBook.Meeting { By = Catcher.VacuumFlame, Caster = 1, Mark = 77, Target = met, At = 10f });
                book.Met(new MeetingBook.Meeting { By = Catcher.VacuumFlame, Caster = 1, Mark = 78, Target = met, At = 10f });
                book.Hear(new TargetCaught { By = Catcher.VacuumFlame, Caster = 1, Target = 1, Thing = 78 }, false, out var here);
                T.Check(here != null && here.Mark == 78, "the one with that number");
                int back = 0;
                book.Unsaid(11f, 0.3f, one => { back += one.Mark; return true; });
                T.Equal(77, back, "only the other one is taken back");
            }
        }

        // arcana-meets, guest-target-gone and guest-meets-pot. Which of them the game asks only for somebody was read in its code, so a new one is not taken in by itself.
        [Test]
        private static void WhoIsGoneOrIsAPotIsNamedByTheWizardWhereNobodyAsksWho()
        {
            foreach (var by in new[] { Catcher.ChaosPillar, Catcher.ChaosBeam, Catcher.ChaosCircle, Catcher.Boulder, Catcher.WindBall, Catcher.VacuumFlame, Catcher.ChargedArrow })
                T.Check(MeetsWhom.AsksNobody(by), by + " goes on whoever it was");
            foreach (var by in new[] { Catcher.CupidArrow, Catcher.Falcon, Catcher.Tendril, Catcher.LightningSword, Catcher.Rogue, Catcher.FreezingLunge })
                T.Check(!MeetsWhom.AsksNobody(by), by + " holds on to whom it met, which must not be its own wizard");
            foreach (var by in new[] { Catcher.StormSword, Catcher.WindBall, Catcher.VacuumFlame, Catcher.WaterBall }) T.Check(MeetsWhom.TellsOfPots(by), "a pot stops a " + by);
            T.Check(!MeetsWhom.TellsOfPots(Catcher.ChaosPillar) && !MeetsWhom.TellsOfPots(Catcher.Boulder), "the others go on at a pot, or see to it themselves");
            T.Check(MeetsWhom.MeansPot(1, 1) && !MeetsWhom.MeansPot(0, 1) && !MeetsWhom.MeansPot(TargetCaught.Enemy, 1), "only the own wizard stands for a pot");
        }

        [Test]
        private static void OneThatCannotBeTakenBackYetIsAskedAgainButNotForever()
        {
            var book = new MeetingBook();
            book.Met(Here(5, at: 10f));
            int asked = 0;
            bool NotYet(MeetingBook.Meeting m) { asked++; return false; }
            book.Unsaid(10.5f, 0.3f, NotYet);
            book.Unsaid(10.6f, 0.3f, NotYet);
            T.Equal(2, asked, "asked again");
            T.Equal(1, book.Count, "kept");
            book.Unsaid(10.4f + MeetingBook.ForgetSec, 0.3f, NotYet);
            T.Equal(0, book.Count, "forgotten");
        }

        [Test]
        private static void TheWordIsAboutTheCastThatWasNotAboutOneThatNeverWas()
        {
            var book = new MeetingBook();
            book.Met(Here(5)); // of a cast that the host never began
            book.NamedAgain(1, Cast(7));
            T.Check(!book.Has(Word(5)), "no word is about that one");
            book.Met(Here(5));
            T.Check(book.Has(Word(5)), "it is about the next, which has the name now");
            T.Equal(2, book.Count, "the first is still taken back in its time");
        }
    }
}
