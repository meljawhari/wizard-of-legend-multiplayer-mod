// Network/CardShuffleWire.cs, StoreStockWire.cs, PurchaseWire.cs, EvadePushWire.cs, AttackTouchWire.cs and TargetCaughtWire.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ShopWireTests
    {
        private static CardShuffleNews Shuffle() => new CardShuffleNews
        {
            Kind = CardShuffleKind.Shuffle, X = 12.5f, Y = -3f, Slot = 2, Token = true, Over = true, Picks = 1,
            Order = new byte[] { 3, 0, 4, 1, 2 }, Paid = "ShootFireArc"
        };

        private static readonly StoreGoods Relic = new StoreGoods { Sale = true, Empowered = true, Price = 120, Id = "RelicDiscount" };

        private static EvadePush Evade() => new EvadePush { Target = EvadePush.Enemy, EnemyId = 0x4123, ByWizard = true, X = 1.5f, Y = -2.5f };
        private static EvadePush Push() => new EvadePush { Push = true, Target = 3, X = 80f, Y = -5.5f };

        [Test]
        private static void ShuffleRoundTrip()
        {
            var news = Shuffle();
            var back = CardShuffleWire.Read(CardShuffleWire.Write(news));
            T.Check(back.Kind == news.Kind && back.X == news.X && back.Y == news.Y && back.Slot == 2 && back.Token && back.Over &&
                    back.Picks == 1 && back.Order.SequenceEqual(news.Order) && back.Paid == news.Paid, "shuffle changed on the way");
            var pick = CardShuffleWire.Read(CardShuffleWire.Write(new CardShuffleNews { Kind = CardShuffleKind.Pick, X = 1f, Y = 2f }));
            T.Check(pick.Kind == CardShuffleKind.Pick && pick.X == 1f && pick.Y == 2f, "pick changed on the way");
            T.Check(CardShuffleWire.Read(new byte[] { 0 }).Kind == CardShuffleKind.NewFloor, "new floor");
        }

        [Test]
        private static void InvalidShuffleIsRefused()
        {
            void Refused(Action<CardShuffleNews> spoil, string what)
            {
                var news = Shuffle();
                spoil(news);
                byte[] data = CardShuffleWire.Write(news);
                T.Throws<InvalidDataException>(() => CardShuffleWire.Read(data), what);
            }
            Refused(n => n.X = float.NaN, "NaN");
            Refused(n => n.Y = float.NegativeInfinity, "infinity");
            Refused(n => n.Slot = 4, "slot 4");
            Refused(n => n.Picks = 6, "six picks");
            Refused(n => n.Order[0] = 0, "one place twice");
            Refused(n => n.Order[0] = 5, "sixth place");
            Refused(n => n.Paid = new string('x', 65), "long name");
            Refused(n => n.Kind = (CardShuffleKind)3, "unknown kind");
            T.Throws<InvalidDataException>(() => CardShuffleWire.Read(new byte[] { 0, 0 }), "extra byte");
        }

        [Test]
        private static void StockRoundTrip()
        {
            var back = StoreStockWire.Read(StoreStockWire.Write(4f, -7.5f, Relic));
            T.Check(!back.NewFloor && back.X == 4f && back.Y == -7.5f && back.Goods.Equals(Relic), "goods changed on the way");
            var sold = new StoreGoods { Sold = true, Id = "" };
            T.Check(StoreStockWire.Read(StoreStockWire.Write(0f, 0f, sold)).Goods.Equals(sold), "sold shelf");
            T.Check(StoreStockWire.Read(StoreStockWire.WriteNewFloor()).NewFloor, "new floor");
        }

        [Test]
        private static void InvalidStockIsRefused()
        {
            void Refused(byte[] data, string what) => T.Throws<InvalidDataException>(() => StoreStockWire.Read(data), what);
            StoreGoods With(int price, string id) => new StoreGoods { Price = price, Id = id };
            Refused(StoreStockWire.Write(float.NaN, 0f, Relic), "NaN x");
            Refused(StoreStockWire.Write(0f, float.NaN, Relic), "NaN y");
            Refused(StoreStockWire.Write(float.PositiveInfinity, 0f, Relic), "infinity");
            Refused(StoreStockWire.Write(0f, 0f, With(-1, "x")), "negative price");
            Refused(StoreStockWire.Write(0f, 0f, With(StoreStockWire.MaxPrice + 1, "x")), "high price");
            Refused(StoreStockWire.Write(0f, 0f, With(1, new string('x', StoreStockWire.MaxIdLength + 1))), "long id");
            Refused(StoreStockWire.Write(0f, 0f, Relic).Concat(new byte[1]).ToArray(), "extra byte");
            Refused(new byte[] { 2 }, "unknown kind");
        }

        // The guest picks up platinum and says so; meanwhile the host charges it 30.
        [Test]
        private static void PlatinumPaysOnce()
        {
            T.Equal(71, PurchaseWire.StillOwned(101, 0, 30), "sent before the guest heard of the purchase");
            T.Equal(71, PurchaseWire.StillOwned(71, 30, 30), "sent after it");
            T.Equal(61, PurchaseWire.StillOwned(71, 30, 40), "it knows of the first of two");
            T.Equal(0, PurchaseWire.StillOwned(10, 0, 30), "never below nothing");
            T.Equal(10, PurchaseWire.StillOwned(10, 50, 30), "it says it paid more than it was charged: no platinum for that");
            // Two purchases, for 125 and 20, by a guest that owned 460: whichever balance comes last, 315 are left.
            foreach (int paid in new[] { 0, 125, 145 })
                T.Equal(315, PurchaseWire.StillOwned(460 - paid, paid, 145), $"after two purchases, {paid} paid");
        }

        [Test]
        private static void Purchases()
        {
            T.Equal(999, PurchaseWire.ReadOwn(PurchaseWire.WriteOwn(999, 77, 5), out int paid, out int account), "balance");
            T.Equal(5, account, "on which account");
            T.Equal(77, paid, "what it has paid");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadOwn(PurchaseWire.WriteOwn(-1, 0, 5), out _, out _), "negative balance");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadOwn(PurchaseWire.WriteOwn(1, -1, 5), out _, out _), "negative payment");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadOwn(new byte[5], out _, out _), "five bytes");
            T.Equal(5, PurchaseWire.ReadBill(PurchaseWire.WriteBill(5, 30, true), out int charged, out bool settled), "account of a bill");
            T.Check(charged == 30 && settled, "a bill changed on the way");
            T.Check(!PurchaseWire.IsBill(PurchaseWire.WriteBalanceOf(1, 5)), "a balance is no bill");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadBill(PurchaseWire.WriteBill(0, 30, true), out _, out _), "no account");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadBill(PurchaseWire.WriteBill(5, -1, true), out _, out _), "negative charge");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadBill(new byte[] { 5, 0, 0, 0, 0, 0, 0, 0, 2 }, out _, out _), "neither yes nor no");
            T.Equal(40, PurchaseWire.ReadWish(PurchaseWire.WriteWish(40)), "wish");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadWish(PurchaseWire.WriteWish(-1)), "negative price");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadWish(new byte[1]), "short wish");
            T.Equal(350, PurchaseWire.ReadBalanceOf(PurchaseWire.WriteBalanceOf(3, 350), 4, out int slot), "balance of a player");
            T.Equal(3, slot, "whose");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadBalanceOf(PurchaseWire.WriteBalanceOf(4, 1), 4, out _), "no such player");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadBalanceOf(PurchaseWire.WriteBalanceOf(1, -1), 4, out _), "negative balance of a player");
            foreach (bool yes in new[] { false, true }) T.Equal(yes, PurchaseWire.ReadFlag(PurchaseWire.WriteFlag(yes)), "flag");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadFlag(new byte[] { 2 }), "flag 2");
            T.Throws<InvalidDataException>(() => PurchaseWire.ReadFlag(new byte[0]), "no flag");
        }

        [Test]
        private static void EvadesAndPushes()
        {
            var evade = EvadePushWire.Read(EvadePushWire.Write(Evade()));
            T.Check(!evade.Push && evade.Target == EvadePush.Enemy && evade.EnemyId == 0x4123 && evade.ByWizard && !evade.ShieldStands && evade.X == 1.5f && evade.Y == -2.5f, "evade changed on the way");
            var shield = Evade();
            shield.ShieldStands = true;
            shield = EvadePushWire.Read(EvadePushWire.Write(shield));
            T.Check(shield.ShieldStands && shield.ByWizard && shield.EnemyId == 0x4123, "a shield that stands changed on the way");
            shield.ByWizard = false;
            shield = EvadePushWire.Read(EvadePushWire.Write(shield));
            T.Check(shield.ShieldStands && !shield.ByWizard, "a shield that stands is no wizard's blow");
            T.Throws<InvalidDataException>(() => EvadePushWire.Read(EvadePushWire.Write(new EvadePush { Target = 2, ShieldStands = true })), "a wizard with the shield of a knight");
            var push = EvadePushWire.Read(EvadePushWire.Write(Push()));
            T.Check(push.Push && push.Target == 3 && push.X == 80f && push.Y == -5.5f, "push changed on the way");

            void Refused(EvadePush news, Action<EvadePush> spoil, string what)
            {
                spoil(news);
                byte[] data = EvadePushWire.Write(news);
                T.Throws<InvalidDataException>(() => EvadePushWire.Read(data), what);
            }
            Refused(Evade(), n => n.Target = 4, "evade by slot 4");
            Refused(Push(), n => n.Target = EvadePush.Enemy, "push of an enemy");
            Refused(Push(), n => n.X = float.NaN, "NaN");
            Refused(Evade(), n => n.Y = float.NaN, "an evade nowhere");
            T.Throws<InvalidDataException>(() => EvadePushWire.Read(new byte[] { 3, 0, 0, 0, 0 }), "unknown kind");
            var left = EvadePushWire.Read(EvadePushWire.Write(new EvadePush { Left = true, Target = 2, X = 1f, Y = 2f }));
            T.Check(left.Left && !left.Push && left.Target == 2 && left.X == 1f && left.Y == 2f, "what a pull left changed on the way");
            Refused(new EvadePush { Left = true }, n => n.Target = EvadePush.Enemy, "a pull on an enemy");
            T.Throws<InvalidDataException>(() => EvadePushWire.Read(EvadePushWire.Write(Evade()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void WhatAPullLeavesIsTheHosts()
        {
            var word = new PullWord();
            word.End(1f, out float x, out float y);
            T.Check(x == 0f && y == 0f, "nothing said: the own speed is chance and goes");
            T.Check(word.Say(3f, 4f, false, 1f), "nothing pulls here: it counts at once");
            word.End(1.1f, out x, out y);
            T.Check(x == 0f && y == 0f, "it counted already");
            T.Check(!word.Say(3f, 4f, true, 2f), "it waits while the field here pulls");
            word.End(2.1f, out x, out y);
            T.Check(x == 3f && y == 4f, "the host's speed after the end here");
            word.End(2.2f, out x, out y);
            T.Check(x == 0f && y == 0f, "only once");
            word.Say(3f, 4f, true, 3f);
            word.End(3f + PullWord.KeepSec + 0.1f, out x, out y);
            T.Check(x == 0f && y == 0f, "too old: of an earlier field");
        }

        // Units and seconds of boss-sync-last3 2026-12-28_19-10-09: a wizard at (3.5, 135), a ball that flies down at 30 units a second.
        // The way as in attack-meets-4 2026-12-30_23-02-04, where one picture of the guest took 144 ms; the leap is worked out from the times.
        [Test]
        private static void ABallMayBePutBackByWhatItFlewInOneLongPicture()
        {
            const float X = 0.318f, Y = -0.948f, Speed = 30f, Usual = 0.0167f, Long = 0.144f, Most = 2f;
            float Leap(float along, float beside, float picture) => WolMultiplayer.AutoTest.BallLeap.Counted(along * X - beside * Y, along * Y + beside * X, X, Y, Speed, picture);
            T.Check(Leap(-3.1f, 0f, Long) <= Most, "put back after a long picture");
            T.Check(Leap(3.1f, 0f, Long) <= Most, "put on after a long picture");
            T.Check(Leap(-3.1f, 0f, Usual) > Most, "the same leap in ordinary pictures");
            T.Check(Leap(3.1f, 0f, Usual) > Most, "put on too early, as without MustCome");
            T.Check(Leap(0f, 3.1f, Long) > Most, "another way, also after a long picture");
            T.Check(Leap(-3.1f, 2.5f, Long) > Most, "back and to another way");
            T.Check(Leap(-7f, 0f, Long) > Most, "further than it flew in that picture");
        }

        [Test]
        private static void AWordGoesToNoShotThatWasPastLongAgo()
        {
            T.Check(Math.Abs(AttackTouchWire.Beside(-1.4f, 13f, 0f, -1f, 30f, 0f) - 5.6764f) < 0.01f, "13 units past: too far for the word");
            T.Check(Math.Abs(AttackTouchWire.Beside(-1.4f, 3f, 0f, -1f, 30f, 0f) - 1.4f) < 0.001f, "3 units past: it can be the one");
            T.Check(Math.Abs(AttackTouchWire.Beside(-1.4f, 13f, 0f, -1f, 30f, 0.25f) - 1.4f) < 0.001f, "nor when the word has waited meanwhile");
            T.Check(Math.Abs(AttackTouchWire.Beside(0f, -5f, 0f, -1f, 30f, 0f) - 5f) < 0.001f, "still to come: as far as it is");
            T.Check(Math.Abs(AttackTouchWire.Beside(3f, 4f, 0f, 0f, 0f, 1f) - 5f) < 0.001f, "one that stands");
            // The last boss's ball, 4.9 units behind the host's as the word about it came (boss-sync-last3 2026-12-28_21-07-58, 10.1 s).
            T.Check(AttackTouchWire.MustCome(-3.4f, -3.6f, -0.69f, -0.73f, 0.4f, 0f), "a ball that is behind flies there first");
            T.Check(!AttackTouchWire.MustCome(-0.2f, -0.2f, -0.69f, -0.73f, 0.4f, 0.1f), "it is there with its next step");
            T.Check(!AttackTouchWire.MustCome(1f, 1f, -0.69f, -0.73f, 0.4f, 0f), "it has passed the place");
            T.Check(!AttackTouchWire.MustCome(-3.4f, -3.6f, -0.69f, -0.73f, 0.4f, 0.5f), "it does not wait for good");
            // The rogue's shuriken, 28 units a second: 1.7 units behind the host's as the word came (attack-meets-1 2026-12-28_22-39-49, 32.8 s).
            T.Check(AttackTouchWire.IsDue(0f, -1.68f, 2f, 0f, 0.25f) && AttackTouchWire.MustCome(0f, -1.68f, 0f, -1f, 0.47f, 0f), "near enough for a body, not for a shot");
        }

        private static AttackTouch Touch() => new AttackTouch { Slot = 3, X = 10.25f, Y = -139.5f, Skill = "FinalBossSuperEraser", Arrow = 7, Number = 65535, Owner = 65535, State = 255 };

        [Test]
        private static void Touches()
        {
            T.Equal(Touch(), AttackTouchWire.Read(AttackTouchWire.Write(Touch())), "touch");
            void Refused(AttackTouch touch, string what) =>
                T.Throws<InvalidDataException>(() => AttackTouchWire.Read(AttackTouchWire.Write(touch)), what);
            // enemies-super-2 2026-12-29_16-59-54, 41.7 s: the host's super blob landed on a candelabra, and nobody could tell the guest's.
            var thing = Touch(); thing.Slot = AttackTouchWire.Thing; thing.Owner = 5; thing.Arrow = 0;
            T.Equal(thing, AttackTouchWire.Read(AttackTouchWire.Write(thing)), "an enemy's attack has met a thing");
            T.Check(AttackTouchWire.IsThing(thing) && !AttackTouchWire.IsThing(Touch()), "a wizard is no thing");
            var wrong = thing; wrong.Owner = 0; Refused(wrong, "a thing, and of no enemy's state");
            wrong = thing; wrong.Arrow = 1; Refused(wrong, "an arrow's word names a wizard");
            wrong = thing; wrong.Slot = AttackTouchWire.Thing - 1; Refused(wrong, "slot 254");
            wrong = Touch(); wrong.Slot = 4; Refused(wrong, "slot 4");
            wrong = Touch(); wrong.Y = float.NaN; Refused(wrong, "NaN");
            wrong = Touch(); wrong.Skill = new string('x', 65); Refused(wrong, "long name");
            wrong = Touch(); wrong.Arrow = AttackTouchWire.MostArrows + 1; Refused(wrong, "arrow 255");
            T.Throws<InvalidDataException>(() => AttackTouchWire.Read(AttackTouchWire.Write(Touch()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        // playthrough-rush 2026-12-28_17-59-04, 419 s: a big chaos ball ended on both guests as a small one had touched somebody on the host.
        [Test]
        private static void ASmallBallsWordIsNoBigOnes()
        {
            const int Big = 3, OtherBig = 4, Small = AttackTouchWire.ByDice | 77, OtherSmall = AttackTouchWire.ByDice | 78;
            foreach (var (told, here, may) in new[] { (Big, Big, true), (Big, OtherBig, false), (Big, Small, false), (Small, Big, false), (Small, Small, true), (Small, OtherSmall, true),
                (0, Big, false), (Big, 0, false), (0, 0, true), (0, Small, true) }) // the small balls have no number at all
                T.Check(AttackTouchWire.MayBe(told, here) == may, $"told {told:X}, here {here:X}");
        }

        // boss-sync-last1 2027-01-01_12-32-05, 13.0 s: the word about one small ball ended the one beside it. last-boss-3 2027-01-01_12-10-06, 61.4 s: three and four of a volley.
        [Test]
        private static void ASmallBallsWordIsNoOtherSmallOnes()
        {
            const int Big = 3, Small = AttackTouchWire.ByDice | 77, OtherSmall = AttackTouchWire.ByDice | 78;
            foreach (var (told, here, may) in new[] { (Small, Small, true), (Small, OtherSmall, false), (Small, Big, false), (Big, Small, false), (Big, Big, true),
                (0, Small, true), (Small, 0, true), (0, Big, false) }) // without dice on one of the screens the nearest is all there is
                T.Check(AttackTouchWire.MayBe(told, here, endsByIt: true) == may, $"told {told:X}, here {here:X}");
        }

        // last-boss-3 2027-01-01_11-16-30, 60.9 s: seven erasers side by side and those that they send on. The word has to name one of them.
        [Test]
        private static void EveryEraserOfARowHasItsOwnNumber()
        {
            int clashes = 0;
            for (byte use = 0; use < 100; use++)
            {
                int row = AttackRolls.OfEnemy(16389, use, "FinalBossSuperEraserState").SeedFor("CreateChaosEraser");
                var numbers = new System.Collections.Generic.List<int>();
                for (int lane = 0; lane < 7; lane++)
                {
                    var eraser = AttackRolls.OfThing(row, lane);
                    numbers.Add(AttackTouchWire.NumberOfDice(eraser.Seed));
                    numbers.Add(AttackTouchWire.NumberOfDice(AttackRolls.OfThing(eraser.SeedFor("CreateContinuation"), 0).Seed));
                }
                T.Check(numbers.All(n => n >= AttackTouchWire.ByDice && n <= ushort.MaxValue), $"use {use}: it goes into the word, and is no big ball's");
                var told = new AttackTouch { Skill = "FinalBossSuperEraser", Number = (ushort)numbers[6] };
                T.Equal(numbers[6], (int)AttackTouchWire.Read(AttackTouchWire.Write(told)).Number, $"use {use}");
                if (numbers.Distinct().Count() < numbers.Count) clashes++;
            }
            T.Check(clashes <= 3, $"{clashes} of 100 rows have two erasers of one number");
            T.Equal(0, AttackTouchWire.NumberOfDice(0), "without dice it has none, and the nearest is taken");
        }

        // His erasers and his thrown swords were given to the nearest for weeks, and no line of the log said so.
        [Test]
        private static void EachTouchThatWasGivenToTheNearestOfSeveralIsCounted()
        {
            var guesses = new GuessCount();
            T.Check(!guesses.Any, "none yet");
            guesses.Add("FinalBossWaterAttack");
            guesses.Add("FinalBossAirAttack");
            T.Equal("FinalBossAirAttack 1, FinalBossWaterAttack 2", guesses.Add("FinalBossWaterAttack"), "by name");
            guesses.Clear();
            T.Check(!guesses.Any && guesses.ToString() == "", "a new session begins without them");
        }

        // boss-sync-last3 2026-12-28_20-00-32, 9.7 s: the host's boss had let go of four balls as one of the first two touched, the guest's of two.
        [Test]
        private static void ABallsWordWaitsUntilAsManyAreLetGo()
        {
            foreach (var (number, host, here, now) in new[] { (2, 4, 2, false), (2, 4, 4, true), (2, 4, 6, true), (2, 2, 2, true), (0, 0, 0, true), (AttackTouchWire.ByDice | 77, 4, 0, true) })
                T.Check(AttackTouchWire.HasLetGo(new AttackTouch { Number = (ushort)number, State = (byte)host }, here) == now, $"ball {number:X}, {host} let go on the host, {here} here");
        }

        // An arrow of the air boss's fan strikes 0.125 and 0.25 s after it has touched somebody. The host's was ended at some time, and a guest's
        // must have struck as often by then, whatever its frames and whenever the word comes.
        [Test]
        private static void AnArrowEndsAfterAsManyStrikesAsTheHosts()
        {
            const float Step = 1f / 60f;
            int Struck(float ran) => ran < 0.125f ? 0 : ran < 0.25f ? 1 : 2;
            foreach (int stepsAtOnce in new[] { 1, 2, 4 })
                for (float ended = 0.001f; ended < 0.249f; ended += 0.003f)
                {
                    var end = new AttackTouch { Arrow = 2, State = AttackTouchWire.EndOf(true, 2 - Struck(ended)), Owner = AttackTouchWire.Ms(ended) };
                    int here = 0;
                    for (int step = 1; ; step++)
                    {
                        // Time stands still for the steps of one long frame.
                        float ran = (step + stepsAtOnce - 1) / stepsAtOnce * stepsAtOnce * Step;
                        bool due = Struck(step * Step) > here;
                        if (AttackTouchWire.EndsNow(end, 2 - here, due, ran)) break;
                        if (due) here++;
                    }
                    T.Equal(Struck(ended), here, $"ended after {ended} s, {stepsAtOnce} steps a frame");
                }
            var flying = new AttackTouch { Arrow = 2, State = AttackTouchWire.EndOf(false, 2) };
            var last = new AttackTouch { Arrow = 2, State = AttackTouchWire.EndOf(true, 1), Owner = 140 };
            T.Check(AttackTouchWire.IsEnd(flying) && !AttackTouchWire.HadTouched(flying), "ended before it touched anybody");
            T.Check(AttackTouchWire.IsEnd(last) && AttackTouchWire.HadTouched(last), "ended while it spun");
            T.Check(AttackTouchWire.EndsNow(last, 0, false, 0f), "one strike ahead already: at once");
            T.Check(!AttackTouchWire.IsEnd(new AttackTouch { Arrow = 2 }) && !AttackTouchWire.IsEnd(Touch(0)), "a touch, and one of an enemy's state");
            T.Equal(AttackTouchWire.Ms(1000f), ushort.MaxValue, "never more than fits");
        }

        // The host told of every arrow that a wall had ended, and the guest's went out one step before that wall, without its spark
        // (attack-meets 2026-12-27_23-25-34, 289.1 s).
        [Test]
        private static void AnArrowEndsAtTheWallOfItsOwnScreen()
        {
            foreach (var (what, touched, left, stopped, timeOver, atWall, news, alone) in new[]
            {
                ("a wall", false, 0, false, false, true, false, true),
                ("a wall right after a blow", false, 0, true, false, true, false, true),
                ("a blow", false, 0, true, false, false, true, false),
                ("taken away by a relic", false, 0, false, false, false, true, true),
                ("its time was over", false, 0, false, true, false, false, true),
                ("a blow while it spins", true, 1, true, false, false, true, false),
                ("a wall while it spins", true, 1, false, false, true, true, false),
                ("after its last strike", true, 0, false, false, false, false, true),
            })
            {
                T.Equal(news, AttackTouchWire.IsNews(touched, left, stopped, timeOver, atWall), what + ": the host tells");
                T.Equal(alone, AttackTouchWire.EndsByItself(touched, left, stopped, timeOver, atWall), what + ": the guest's ends by itself");
            }
        }

        // playthrough-rush 2026-12-29_01-04-47, 313.3 s: four arrows that a shield had thrown back met others in the same step.
        [Test]
        private static void TheEndOfAnArrowThatWasThrownBackIsToldIfAnotherShotEndsIt()
        {
            T.Equal(true, AttackTouchWire.IsNewsOfOneThrownBack(false, true, false), "another arrow meets it");
            T.Equal(false, AttackTouchWire.IsNewsOfOneThrownBack(false, true, true), "a wall");
            T.Equal(false, AttackTouchWire.IsNewsOfOneThrownBack(false, false, false), "its time is over");
            T.Equal(false, AttackTouchWire.IsNewsOfOneThrownBack(true, true, false), "it spins on somebody");
        }

        // playthrough-rush 2026-12-29_03-16-23, 314.3 s: three arrows at three balls of wind, and which two of them burst at the wizards beside the boss was chance.
        [Test]
        private static void EachArrowAtABallAndOfTheRailHasANumberOfItsOwn()
        {
            const string balls = "AirBossWindArrowBall", rail = "AirBossAirRail";
            var numbers = new ArrowNumbers();
            for (int volley = 0; volley < 2; volley++)
            {
                numbers.Begins(balls);
                for (int nth = 0; nth < 3; nth++) T.Equal(ArrowNumbers.Single + nth, numbers.Next(balls), $"volley {volley}, arrow {nth}");
            }
            T.Equal(ArrowNumbers.Single, numbers.Next(rail), "his rail counts for itself");
            T.Equal(ArrowNumbers.Single + 3, numbers.Next(balls), "and the other goes on beside it");
            for (int more = ArrowNumbers.Single + 1; more <= AttackTouchWire.MostArrows; more++) T.Equal(more, numbers.Next(rail), "the rail");
            T.Equal(0, numbers.Next(rail), "more than the message holds: none");
            T.Equal((byte)(ArrowNumbers.Single + 2), AttackTouchWire.Read(AttackTouchWire.Write(Touch((byte)(ArrowNumbers.Single + 2)))).Arrow, "it goes through the message");

            T.Check(!ArrowNumbers.EndsAtItsBall(0) && !ArrowNumbers.EndsAtItsBall(7) && ArrowNumbers.EndsAtItsBall(ArrowNumbers.Single), "one of the fan has no ball");
            bool atBall = ArrowNumbers.EndsAtItsBall(ArrowNumbers.Single);
            T.Equal(false, AttackTouchWire.IsNews(false, 0, false, atBall, false), "it ends at its ball: the ball tells");
            T.Equal(true, AttackTouchWire.IsNews(false, 0, true, atBall, false), "a shield takes it away");
        }

        private static AttackTouch Touch(byte arrow)
        {
            var touch = Touch();
            touch.Arrow = arrow;
            return touch;
        }

        private static TargetCaught Caught() => new TargetCaught { Caster = 1, By = Catcher.Prison, Target = TargetCaught.Enemy, EnemyId = 16385, X = 5.11f, Y = 38.9f };

        [Test]
        private static void CaughtTargets()
        {
            T.Equal(Caught(), TargetCaughtWire.Read(TargetCaughtWire.Write(Caught())), "an enemy");
            var wizard = Caught(); wizard.Target = 3; wizard.EnemyId = 0;
            T.Equal(wizard, TargetCaughtWire.Read(TargetCaughtWire.Write(wizard)), "a wizard");
            foreach (Catcher by in Enum.GetValues(typeof(Catcher)))
            {
                var one = Caught(); one.By = by;
                if (by == Catcher.Twister) one.Caster = TargetCaught.Enemy;
                if (by == Catcher.Leap)
                {
                    one.Target = TargetCaught.Nobody;
                    one.FromX = -7.25f; // where the cast began
                    one.FromY = 12.5f;
                }
                if (TargetCaught.IsCast(by)) one.Cast = new CastId { Skill = 5, Press = 0x1234, Number = 3 };
                if (!TargetCaught.IsCast(by)) one.Thing = -0x12345678;
                if (by == Catcher.ShockWhip) one.Lashes = 2; // one byte more
                if (by == Catcher.Rock) one.Upgraded = true; // and here
                ushort[]? rests = null;
                if (by == Catcher.ScalesHelp) // a byte for which cooldowns they shortened, and two for each of these
                {
                    one.Rests = 5;
                    one.RestOf = rests = new ushort[InputState.Skills];
                    rests[0] = 0x0107; // both bytes
                    rests[2] = 9;
                }
                var read = TargetCaughtWire.Read(TargetCaughtWire.Write(one));
                if (rests != null)
                {
                    T.Check(read.RestOf != null && read.RestOf.SequenceEqual(rests), by + ", the casts of the cooldowns");
                    read.RestOf = rests; // an array is equal only to itself
                }
                T.Equal(one, read, by.ToString());
                T.Equal(by == Catcher.Leap ? 25 : by == Catcher.FreezingLunge ? 21 : by == Catcher.ScalesHelp ? 22 : by == Catcher.ShockWhip || by == Catcher.Rock ? 18 : 17, TargetCaughtWire.Write(one).Length, by + ", bytes");
            }
            T.Check(!TargetCaught.IsCast(Catcher.Rock) && TargetCaught.IsCast(Catcher.PiercingShock) && TargetCaught.IsCast(Catcher.CupidArrow) && TargetCaught.IsCast(Catcher.FlamePunch) && TargetCaught.IsCast(Catcher.Vine) && TargetCaught.IsCast(Catcher.FreezingLunge)
                && !TargetCaught.IsCast(Catcher.ReboundRock) && !TargetCaught.IsCast(Catcher.Vacuum) && TargetCaught.HasNumber(Catcher.Vacuum) && TargetCaught.IsCast(Catcher.Leap), "which are told apart by their cast");
            void Refused(TargetCaught touch, string what) =>
                T.Throws<InvalidDataException>(() => TargetCaughtWire.Read(TargetCaughtWire.Write(touch)), what);
            var wrong = Caught(); wrong.Caster = 4; Refused(wrong, "caster 4");
            wrong = Caught(); wrong.By = Catcher.Twister; Refused(wrong, "a wizard's twister");
            wrong = Caught(); wrong.Caster = TargetCaught.Enemy; Refused(wrong, "an enemy's arcana");
            foreach (var by in new[] { Catcher.Bolas, Catcher.WaterBall, Catcher.ChargedArrow }) // an earth knight, a frost summoner and a wind archer have them too
            {
                var thrown = Caught(); thrown.By = by; thrown.Caster = TargetCaught.Enemy; thrown.Thing = 77;
                T.Equal(thrown, TargetCaughtWire.Read(TargetCaughtWire.Write(thrown)), "an enemy's " + by);
            }
            wrong = Caught(); wrong.By = Catcher.VineTrap + 1; Refused(wrong, "an unknown arcana");
            wrong = Caught(); wrong.By = Catcher.Leap; Refused(wrong, "a leap that caught an enemy");
            wrong = Caught(); wrong.By = Catcher.TeleStrike; wrong.Cast.Skill = 6; Refused(wrong, "button 6");
            wrong.Cast.Skill = 1;
            T.Throws<EndOfStreamException>(() => TargetCaughtWire.Read(TargetCaughtWire.Write(wrong).Take(13).ToArray()), "no cast");
            wrong = Caught(); wrong.Target = 4; Refused(wrong, "target 4");
            wrong = Caught(); wrong.X = float.NaN; Refused(wrong, "NaN");
            T.Throws<InvalidDataException>(() => TargetCaughtWire.Read(TargetCaughtWire.Write(Caught()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        // A turret's copy shot once more than the host's: the word for the next ball went to that one, and so on for good.
        [Test]
        private static void AWordFitsOnlyItsOwnBallOfATurret()
        {
            ShotPlace Word(byte state) => ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.TurretShoots, By = ShotPlace.Boss, Enemy = 7, Number = state, X = 1f }));
            var balls = new System.Collections.Generic.List<byte> { 254, 0, 2 }; // of the copy; the host's shot in 0 and 2, the numbers wrap
            foreach (byte state in new byte[] { 0, 2 })
            {
                var word = Word(state);
                T.Equal(state, balls.Single(b => word.IsBallOf(7, b)), "its ball");
                T.Check(!word.IsBallOf(8, state), "another turret's");
            }
            T.Check(!new ShotPlace { What = ShotEvent.LanceBursts, Enemy = 7, Number = 2 }.IsBallOf(7, 2), "a lance is no ball");
        }

        // Seven lie about, and the next volley can be under way before the last word of this one is here.
        [Test]
        private static void AWordFitsOnlyItsOwnCaltrop()
        {
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.CaltropLands, By = ShotPlace.Boss, Enemy = 7, State = 254, Number = 6, X = 1f }));
            T.Check(word.IsCaltropOf(7, 254, 6), "its own");
            T.Check(!word.IsCaltropOf(8, 254, 6) && !word.IsCaltropOf(7, 255, 6) && !word.IsCaltropOf(7, 254, 5), "another rogue, volley or caltrop");
            T.Check(!word.IsAim && !new ShotPlace { What = ShotEvent.EnemyAims, Enemy = 7, State = 254, Number = 6 }.IsCaltropOf(7, 254, 6), "where it lands is not where it aims");
        }

        // Held, Shock Dragon is cast again with the same press, and two dragons are up at once.
        [Test]
        private static void AWordFitsOnlyItsOwnDragon()
        {
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.DragonDrops, By = 1, Enemy = 40123, Number = 2, X = 3f, Y = -4f }));
            T.Check(word.IsDragonOf(1, 40123, 2) && word.X == 3f && word.Y == -4f, "the second cast of the press");
            T.Check(!word.IsDragonOf(1, 40123, 1), "the first cast");
            T.Check(!word.IsDragonOf(2, 40123, 2), "another wizard's");
            T.Check(!word.IsDragonOf(1, 40124, 2), "another press");
            T.Check(!new ShotPlace { What = ShotEvent.LanceBursts, By = 1, Enemy = 40123, Number = 2 }.IsDragonOf(1, 40123, 2), "a lance is no dragon");
            var bytes = ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.DragonAtWall, By = 1, Enemy = 40123, Number = 2, X = 3f, Y = -4f });
            var wall = ShotPlaceWire.Read(bytes);
            T.Check(wall.What == ShotEvent.DragonAtWall && wall.IsDragonOf(1, 40123, 2) && !wall.IsDragonOf(1, 40123, 1) && wall.X == 3f && wall.Y == -4f, "that it touched a wall is said of the same one");
            T.Check(bytes.Length == ShotPlaceWire.Write(word).Length, "and in as many bytes as that it comes down");
            bytes[0] = (byte)(ShotEvent.DragonAtWall + 1);
            T.Throws<System.IO.InvalidDataException>(() => ShotPlaceWire.Read(bytes), "a kind that nobody knows");
            var numbers = new System.Collections.Generic.HashSet<byte> { 1, 2, 3 }; // casts of Shock Dragon
            for (byte cast = 1; cast <= 3; cast++)
                for (int which = 0; which < 2; which++) T.Check(numbers.Add(ShotPlace.OfDragonGrade(cast, which)), $"Dragon Grade's cast {cast}, dragon {which}: a number of its own");
            for (byte cast = 1; cast <= 3; cast++)
                for (int which = 0; which < 8; which++) T.Check(numbers.Add(ShotPlace.OfSignature(cast, which)), $"the signature's cast {cast}, dragon {which}: a number of its own");
        }

        [Test]
        private static void AWordFitsOnlyItsOwnAura()
        {
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.AuraStrikes, By = 1, Enemy = 40123, Number = 2, X = 0.5f, Y = -0.25f }));
            T.Check(word.IsAuraOf(1, 40123, 2) && word.X == 0.5f && word.Y == -0.25f, "the way to whom it strikes at");
            T.Check(!word.IsAuraOf(2, 40123, 2) && !word.IsAuraOf(1, 40124, 2) && !word.IsAuraOf(1, 40123, 1), "another wizard, press or cast");
            T.Check(!word.IsDragonOf(1, 40123, 2), "no dragon");
        }

        // spells-lightning 2026-12-29_14-41-11, 247.9 s: a guest's aura struck though the host's had nobody in reach.
        [Test]
        private static void AnAuraStrikesOnlyAtTheHostsWordAndFromItsOwnBlow()
        {
            var blows = new AuraBlows();
            ShotPlace Word(byte wizard, ushort press, byte cast) => new ShotPlace { What = ShotEvent.AuraStrikes, By = wizard, Enemy = press, Number = cast };
            blows.Came(1, 500, 1, 5f, 6f); // the host's found nobody: no word
            blows.Came(1, 501, 1, 7f, 8f);
            blows.Came(2, 501, 1, 9f, 10f);
            T.Check(!blows.Take(Word(1, 502, 1), out _, out _) && !blows.Take(Word(1, 501, 2), out _, out _), "the word came before its blow: it waits");
            T.Check(blows.Take(Word(1, 501, 1), out float x, out float y) && x == 7f && y == 8f, "the blow that it names, not the one before nor a friend's");
            T.Check(!blows.Take(Word(1, 501, 1), out _, out _), "a blow strikes once");
            T.Check(blows.Take(Word(2, 501, 1), out x, out _) && x == 9f, "the friend's is still there");
            for (ushort press = 600; press < 600 + 2 * AuraBlows.Most; press++) blows.Came(1, press, 1, press, 0f);
            T.Check(!blows.Take(Word(1, 600, 1), out _, out _) && blows.Take(Word(1, 600 + 2 * AuraBlows.Most - 1, 1), out _, out _), "old ones are forgotten, the newest are not");
            blows.Clear();
            T.Check(!blows.Take(Word(1, 600 + 2 * AuraBlows.Most - 2, 1), out _, out _), "a new scene");
        }

        [Test]
        private static void AWordAboutWallsFitsOnlyItsOwnCast()
        {
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.WallPlaces, By = 2, Enemy = 40123, Number = 1, State = 0xFE, Heading = 0x0B }));
            T.Check(word.IsWallsOf(2, 40123, 1), "its own");
            T.Equal(0xBFE, word.Walls, "twelve places");
            T.Check(!word.IsWallsOf(1, 40123, 1) && !word.IsWallsOf(2, 40122, 1) && !word.IsWallsOf(2, 40123, 2) && !word.IsAuraOf(2, 40123, 1), "another wizard, press, cast or word");
        }

        [Test]
        private static void EachThingOfACastHasItsOwnWord()
        {
            var second = new ShotPlace { What = ShotEvent.SetDown, By = 2, Enemy = 40123, Number = 3, State = 1, Heading = 1, X = 4.5f, Y = -7f };
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(second));
            T.Equal(second, word, "as sent");
            T.Check(word.IsSetDown(second) && word.IsSameCast(second), "its own");
            var first = second;
            first.Heading = 0;
            T.Check(!word.IsSetDown(first) && word.IsSameCast(first), "the one before, of the same cast");
            foreach (var other in new[] { new ShotPlace { By = 1, Enemy = 40123, Number = 3, State = 1, Heading = 1 }, new ShotPlace { By = 2, Enemy = 40124, Number = 3, State = 1, Heading = 1 },
                new ShotPlace { By = 2, Enemy = 40123, Number = 4, State = 1, Heading = 1 }, new ShotPlace { By = 2, Enemy = 40123, Number = 3, State = 2, Heading = 1 } })
                T.Check(!word.IsSetDown(other) && !word.IsSameCast(other), "of another wizard, press, cast or button");
            var walls = second;
            walls.What = ShotEvent.WallPlaces;
            T.Check(!walls.IsSetDown(second), "the word about walls of the same cast");
        }

        // Vortex Orbital makes four, the greater one five; each says where it flies off and where it comes to rest.
        [Test]
        private static void EachOrbitalHasAWordForItsFlightAndOneForItsRest()
        {
            var seen = new System.Collections.Generic.HashSet<byte>();
            for (int which = 0; which < 5; which++)
                foreach (bool atRest in new[] { false, true })
                    T.Check(seen.Add(ShotPlace.OfOrbital(which, atRest)), $"number {which}, at rest {atRest}: a word of its own");
            var flies = new ShotPlace { What = ShotEvent.SetDown, By = 1, Enemy = 40123, Number = 3, State = 2, Heading = ShotPlace.OfOrbital(3, false), X = 4.5f, Y = -7f };
            var rests = flies;
            rests.Heading = ShotPlace.OfOrbital(3, true);
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(rests));
            T.Check(word.IsSetDown(rests) && !word.IsSetDown(flies) && word.IsSameCast(flies), "a late word about the flight is not taken for the one about the rest");
        }

        [Test]
        private static void EachStrikeOfAMinionHasItsOwnWord()
        {
            var strike = new ShotPlace { What = ShotEvent.MinionStrikes, By = ShotPlace.Boss, Enemy = 40123, State = 7, X = -0.3f, Y = 30f, DirX = 1.4f, DirY = 38.9f };
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(strike));
            T.Equal(strike, word, "as sent, with both ends");
            T.Check(word.IsStrikeOf(40123, 7), "its own");
            T.Check(!word.IsStrikeOf(40124, 7) && !word.IsStrikeOf(40123, 8), "of another minion or state");
            word.What = ShotEvent.EnemyAims;
            T.Check(!word.IsStrikeOf(40123, 7), "another word about the same state");
        }

        // ground-aims 2026-12-29_19-10-39: the guests must know whom an orb touched before its shards are there.
        [Test]
        private static void AnOrbNamesWhomItTouched()
        {
            var word = new ShotPlace { What = ShotEvent.OrbBursts, By = ShotPlace.Boss, State = ShotPlace.WithTouch(ShotPlace.WithTouch(0, 1), 3) };
            var read = ShotPlaceWire.Read(ShotPlaceWire.Write(word));
            T.Check(!read.HasTouched(0) && read.HasTouched(1) && !read.HasTouched(2) && read.HasTouched(3), "slots 1 and 3, two at once");
            word.State = 0;
            T.Check(!word.HasTouched(0) && !word.HasTouched(3), "one that burst at a wall touched nobody");
            T.Check(!new ShotPlace { What = ShotEvent.EnemyAims, State = 0xFF }.HasTouched(1), "the state of another word is no wizard");
        }

        [Test]
        private static void PlacesOfShots()
        {
            foreach (ShotEvent what in Enum.GetValues(typeof(ShotEvent)))
                foreach (byte by in new byte[] { 0, 3, ShotPlace.Boss })
                {
                    var shot = new ShotPlace { What = what, By = by, Number = 255, X = 1.5f, Y = -2.25f };
                    if (what >= ShotEvent.LanceBursts) shot.Enemy = 0x4001;
                    if (what == ShotEvent.CaltropLands || what == ShotEvent.EnemyAims || what == ShotEvent.EnemyAimsAtNobody) shot.State = 254;
                    if (what == ShotEvent.BossAims || what == ShotEvent.WallPlaces || what >= ShotEvent.Reached && what <= ShotEvent.MinionStrikes) { shot.State = 254; shot.Heading = 7; }
                    if (what == ShotEvent.OrbAims || what == ShotEvent.StreamGoesOn || what == ShotEvent.SeekerLeaps || what == ShotEvent.BossAims || what == ShotEvent.DummyGoesHome) { shot.DirX = -0.6f; shot.DirY = 0.8f; }
                    if (what == ShotEvent.OrbBursts || what == ShotEvent.LanceBursts) shot.AtWall = by == 0;
                    if (what == ShotEvent.OrbBursts) shot.State = 0x0A;
                    T.Equal(shot, ShotPlaceWire.Read(ShotPlaceWire.Write(shot)), $"{what} of {by}");
                }
            void Refused(ShotPlace wrong, string what) => T.Throws<InvalidDataException>(() => ShotPlaceWire.Read(ShotPlaceWire.Write(wrong)), what);
            Refused(new ShotPlace { What = ShotEvent.DragonAtWall + 1 }, "an unknown event");
            Refused(new ShotPlace { What = ShotEvent.StreamGoesOn, DirX = float.PositiveInfinity }, "a way without end");
            Refused(new ShotPlace { What = ShotEvent.SeekerLeaps, DirY = float.NaN }, "a leap to nowhere");
            Refused(new ShotPlace { By = 4 }, "slot 4");
            Refused(new ShotPlace { What = ShotEvent.OrbBursts, By = ShotPlace.Boss, State = 0x10 }, "an orb that touched slot 4");
            Refused(new ShotPlace { Y = float.NaN }, "NaN");
            T.Throws<InvalidDataException>(() => ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void PlacesOfDrills()
        {
            byte[] One(DrillNews news) => DrillWire.Write(new List<DrillNews> { news });
            var frame = new List<DrillNews>();
            foreach (float x in new[] { 1f, 1.5f }) DrillWire.Add(frame, new DrillNews { Drill = -7, X = x, Y = -2.25f }); // two knights in one frame
            DrillWire.Add(frame, new DrillNews { Drill = 8, X = 3f });
            DrillWire.Add(frame, new DrillNews { Drill = -7, Ends = true, X = 1.5f });
            DrillWire.Add(frame, new DrillNews { Drill = 9, Ends = true });
            var wanted = new[] { new DrillNews { Drill = -7, X = 1.5f, Y = -2.25f }, new DrillNews { Drill = 8, X = 3f }, new DrillNews { Drill = -7, Ends = true, X = 1.5f }, new DrillNews { Drill = 9, Ends = true } };
            byte[] sent = DrillWire.Write(frame);
            T.Check(DrillWire.Read(sent).SequenceEqual(wanted), "what one frame has");
            T.Equal(1 + 4 * 13, sent.Length, "bytes");
            byte[] good = One(new DrillNews { Drill = 1 });
            void Refused(byte[] wrong, string what) => T.Throws<InvalidDataException>(() => DrillWire.Read(wrong), what);
            Refused(One(new DrillNews()), "no drill");
            Refused(One(new DrillNews { Drill = 1, X = float.NaN }), "NaN");
            Refused(good.Select((b, i) => i == 5 ? (byte)2 : b).ToArray(), "an unknown event");
            Refused(good.Concat(new byte[1]).ToArray(), "extra byte");
            Refused(new byte[1], "none");
            Refused(new byte[] { DrillWire.Most + 1 }.Concat(new byte[13 * (DrillWire.Most + 1)]).ToArray(), "too many");
        }

        // The orb was let go at (1, 1) to the right and has flown 5 units; the host's went up.
        // ground-aims 2026-12-27_19-21-58: an orb that something stopped beside the boss burst there after 0.27 s; the host's flew for 0.36 s.
        [Test]
        private static void AStoppedOrbWaitsAsLongAsTheHostsCanFly()
        {
            const float patience = 0.27f;
            T.Check(ShotPlaceWire.WaitSec(1f, patience) > 1.26f, "stopped as it was let go");
            T.Check(ShotPlaceWire.WaitSec(0.2f, patience) is float rest && rest > 0.46f && rest < 0.48f, "stopped on its way");
            T.Equal(patience, ShotPlaceWire.WaitSec(0f, patience), "its flight is over");
            T.Equal(patience, ShotPlaceWire.WaitSec(-3f, patience), "long ago, or a shot without such a limit");
        }

        [Test]
        private static void AnOrbIsTurnedToWhereTheHostAimed()
        {
            float x = 6f, y = 1f;
            T.Check(ShotPlaceWire.Turn(1f, 1f, 1f, 9f, ref x, ref y, out float wayX, out float wayY), "turned");
            T.Check(Math.Abs(x - 1f) < 0.001f && Math.Abs(y - 6f) < 0.001f && Math.Abs(wayX) < 0.001f && Math.Abs(wayY - 1f) < 0.001f, $"at {x}, {y}, way {wayX}, {wayY}");
            T.Check(!ShotPlaceWire.Turn(1f, 1f, 1f, 1f, ref x, ref y, out _, out _) && y > 5.9f, "no direction: it flies on");
        }

        // attack-meets-4 2027-01-01_07-51-36, 142.6 s: the wizard stood on the ring, so 0.3 units between the two orbs there were 30 degrees.
        [Test]
        private static void AnOrbLeavesTheRingWhereTheHostsDid()
        {
            var word = ShotPlaceWire.Read(ShotPlaceWire.Write(new ShotPlace { What = ShotEvent.OrbAims, By = ShotPlace.Boss, Number = 5, X = 2f, Y = 4f, DirX = 2f, DirY = 3.5f }));
            float x = 1.7f, y = 5.5f; // it left at (1.7, 3.5) and has flown 2 units
            T.Check(ShotPlaceWire.LetGo(word, 1.7f, 3.5f, ref x, ref y, out float wayX, out float wayY), "it has a way");
            T.Check(Math.Abs(wayX) < 0.001f && Math.Abs(wayY - 1f) < 0.001f, $"the host's way: {wayX}, {wayY}");
            T.Check(Math.Abs(x - 2f) < 0.001f && Math.Abs(y - 5.5f) < 0.001f, $"as far from where the host's left: {x}, {y}");
        }

        // A water minion's five shots, 14 degrees apart. The guest's copy stood 1.8 units aside and aimed 6 degrees beside; the word came as they had flown 2 units.
        [Test]
        private static void AVolleyThatTheWordCameTooLateForFliesOnAsTheHosts()
        {
            (float X, float Y) Way(double degrees) => ((float)Math.Cos(degrees * Math.PI / 180), (float)Math.Sin(degrees * Math.PI / 180));
            const float Off = 0.001f;
            var hosts = Way(-145);
            var mine = Way(-151);
            var word = new ShotPlace { What = ShotEvent.MinionStrikes, By = ShotPlace.Boss, X = 5.5f, Y = 41.74f, DirX = hosts.X, DirY = hosts.Y };
            for (int i = -2; i <= 2; i++)
            {
                var (flyX, flyY) = Way(-151 + 14 * i);
                float x = 7.3f + 2f * flyX, y = 41.74f + 2f * flyY;
                ShotPlaceWire.PutRight(word, 7.3f, 41.74f, mine.X, mine.Y, ref x, ref y, ref flyX, ref flyY);
                var right = Way(-145 + 14 * i);
                T.Check(Math.Abs(flyX - right.X) < Off && Math.Abs(flyY - right.Y) < Off, $"shot {i} flies {flyX}, {flyY}");
                T.Check(Math.Abs(x - 5.5f - 2f * right.X) < Off && Math.Abs(y - 41.74f - 2f * right.Y) < Off, $"shot {i} is at {x}, {y}");
            }
            foreach (bool untold in new[] { true, false }) // a word without a way, and lightning
            {
                if (untold) word.DirX = word.DirY = 0f;
                float x = 8.3f, y = 41.74f, flyX = 1f, flyY = 0f;
                ShotPlaceWire.PutRight(word, 7.3f, 41.74f, untold ? 1f : 0f, 0f, ref x, ref y, ref flyX, ref flyY);
                T.Check(Math.Abs(x - 6.5f) < Off && Math.Abs(y - 41.74f) < Off && flyX == 1f && flyY == 0f, "only its place is put right");
            }
        }

        // own-kicks 2026-12-29_18-36-37, 72.2 s: the word about the air boss's second tornado met the first one, which was going out, and the copy never made the second.
        [Test]
        private static void ATouchOfTheSecondDashWaitsForItsTornado()
        {
            T.Equal((ushort)1, AttackTouchWire.DashOf(0, false), "made before the first dash is counted");
            T.Equal((ushort)1, AttackTouchWire.DashOf(1, true), "the same one on its way");
            ushort told = AttackTouchWire.DashOf(1, false); // just out on the host
            T.Equal((ushort)2, told, "the second");
            T.Check(AttackTouchWire.IsStillToCome(told, 1, true, true) && AttackTouchWire.IsStillToCome(told, 1, true, false), "the copy is in its first dash");
            T.Check(AttackTouchWire.IsStillToCome(told, 1, false, false), "that is over, and the next one is not out");
            T.Check(!AttackTouchWire.IsStillToCome(told, 1, false, true), "now it is");
            // own-kicks 2026-12-29_18-43-33, 73.3 s: the word waited for the first tornado to come there, and the copy's dash ended in the meantime.
            T.Check(!AttackTouchWire.IsStillToCome(1, 1, true, false), "its dash is just over here: that one it was");
            T.Check(!AttackTouchWire.IsStillToCome(1, 1, false, false), "nor does a word about it wait for the second");
        }

        // own-kicks 2026-12-29_19-14-06, 73.6 s: the second tornado was out on both screens, the host's boss had just set off, and the copy had not.
        [Test]
        private static void ATouchOnTheWayWaitsForTheDash()
        {
            ushort told = AttackTouchWire.Touched(2, true);
            T.Check(AttackTouchWire.IsStillToCome(told, 1, false, true), "it still winds up with its tornado in hand");
            T.Check(!AttackTouchWire.IsStillToCome(told, 2, true, true), "it has set off");
            T.Check(!AttackTouchWire.IsStillToCome(told, 2, false, false), "its dash is over already");
            T.Equal((ushort)2, AttackTouchWire.NumberIn(told), "the second");
            T.Check(!AttackTouchWire.IsStillToCome(AttackTouchWire.Touched(1, false), 1, false, true), "the host's still wound up too: at once");
            T.Check(AttackTouchWire.IsStillToCome(AttackTouchWire.Touched(1, true), 0, false, true), "the first dash the same");
        }

        // own-kicks 2026-12-29_21-04-04, 37.4 s: the word found the first dash over, waited on for its tornado to come nearer, and the copy made a second one.
        [Test]
        private static void AWordThatFindsTheDashOverWaitsForNothing()
        {
            ushort told = AttackTouchWire.Touched(1, true);
            T.Check(!AttackTouchWire.IsDashOver(told, 1, true, true), "on its way: its tornado comes nearer yet");
            T.Check(AttackTouchWire.IsDashOver(told, 1, true, false), "it has let go of it");
            T.Check(AttackTouchWire.IsDashOver(told, 1, false, false), "just before the next one");
            T.Check(!AttackTouchWire.IsStillToCome(told, 1, false, true) && AttackTouchWire.IsDashOver(told, 1, false, true), "that is out already, and takes its place");
            T.Check(AttackTouchWire.HadSetOff(told) && !AttackTouchWire.HadSetOff(AttackTouchWire.Touched(1, false)), "then he slides, if the host's did");
            T.Check(!AttackTouchWire.IsDashOver(AttackTouchWire.Touched(2, true), 2, true, true), "the second the same");
        }

        // own-kicks 2026-12-29_22-50-46, 22.7 s: the second tornado touched both wizards in one frame. The word about the second one named no dash, so the copy, which paused between the dashes, ended its attack.
        [Test]
        private static void TheSecondWizardOfATornadoWaitsForItToo()
        {
            ushort first = AttackTouchWire.DashToTell(false, 0, 1, false, true), second = AttackTouchWire.DashToTell(true, first, 2, false, false);
            T.Check(first == AttackTouchWire.Touched(1, false) && second == first, "the same dash for both, though the touch has let go of the tornado and counted all dashes");
            T.Check(AttackTouchWire.IsStillToCome(second, 1, true, false) && AttackTouchWire.IsStillToCome(second, 1, false, false), "between the dashes: still to come");
            T.Check(!AttackTouchWire.IsStillToCome(second, 1, false, true), "it is out");
            T.Check(AttackTouchWire.DashToTell(true, 0, 2, true, false) == 0 && AttackTouchWire.DashToTell(false, first, 1, true, false) == 0, "one that had touched nobody and whose dash is over names none");
        }

        // A guest's copy of an enemy's attack goes on at the host's place, and where it is when that takes too long.
        [Test]
        private static void AStateGoesOnAtTheHostsPlaceOrAfterItsTime()
        {
            T.Check(AttackTouchWire.IsDue(0f, 2f, 2f, 0f, 0.25f), "exactly in reach");
            T.Check(!AttackTouchWire.IsDue(1.5f, 1.5f, 2f, 0.2f, 0.25f), "not there yet");
            T.Check(AttackTouchWire.IsDue(9f, 0f, 2f, 0.25f, 0.25f), "waited long enough");
            T.Check(AttackTouchWire.IsDue(9f, 9f, 2f, 0f, 0f), "no time to come: at once");
            var keys = new HashSet<int>();
            foreach (int enemy in new[] { 0, 1, 16418, 65535 })
                foreach (byte state in new byte[] { 0, 9, 255 })
                    for (int nth = 1; nth <= 7; nth++) T.Check(AttackTouchWire.ArrowKey(enemy, state, (byte)nth) is int key && key != 0 && keys.Add(key), "each arrow has a number of its own");
            // Two archers that shoot in turns, one of them with the highest number there is.
            var count = new ArrowCount();
            int one = AttackTouchWire.ArrowKey(65535, 3, 0), other = AttackTouchWire.ArrowKey(7, 255, 0), later = AttackTouchWire.ArrowKey(65535, 4, 0);
            foreach (int nth in new[] { 1, 2, 3 })
            {
                T.Equal(one + nth, count.Next(one), "the first archer's");
                T.Equal(other + nth, count.Next(other), "the other's");
            }
            T.Equal(later + 1, count.Next(later), "from 1 on in its next attack");
            T.Equal(other + 4, count.Next(other), "the other goes on");
            for (int i = 5; i <= 255; i++) count.Next(other);
            T.Equal(0, count.Next(other), "more than a byte holds: none");
            // A pillar of the last boss strikes for 0.75 s, every 0.1 s, his storm for 1 s, every 0.125 s: eight blows each.
            T.Check(!AttackTouchWire.HasStruck(8, 0.75f, 0.1f) && AttackTouchWire.HasStruck(7, 0.75f, 0.1f), "a pillar's first blow");
            T.Check(!AttackTouchWire.HasStruck(8, 1f, 0.125f) && AttackTouchWire.HasStruck(7, 1f, 0.125f), "a storm's");
            T.Check(AttackTouchWire.HasStruck(0, 0.75f, 0.1f), "one that is over has");
        }

        // Of a fan only the named arrow stops, when it has come to the place of the host's.
        [Test]
        private static void AnArrowIsThereWhenItReachesOrHasPassedThePlace()
        {
            void Is(bool there, float beside, float leftX, float leftY, float wayX, float wayY, string what)
            {
                T.Equal(there, AttackTouchWire.IsThere(leftX, leftY, wayX, wayY, 0.7f, out float off), what);
                T.Check(Math.Abs(off - beside) < 0.001f, $"{what}: {off} beside");
            }
            Is(false, 0.1f, 3f, 0.1f, 1f, 0f, "on its way");
            Is(true, 0.1f, 0.6f, -0.1f, 1f, 0f, "there within this frame");
            Is(true, 0f, 0f, 0f, 0f, 1f, "at the place");
            Is(true, 0.2f, -5f, 0.2f, 1f, 0f, "passed it");
            Is(false, 0f, -3f, 3f, -0.70710678f, 0.70710678f, "slanting");
            Is(true, 4.2426407f, 3f, 3f, -0.70710678f, 0.70710678f, "far beside its line");
        }

        [Test]
        private static void CutOrRandomBytesNeverDoMoreThanThrow()
        {
            var readers = new (Action<byte[]> Read, byte[] Good)[]
            {
                (d => CardShuffleWire.Read(d), CardShuffleWire.Write(Shuffle())),
                (d => StoreStockWire.Read(d), StoreStockWire.Write(1f, 2f, Relic)),
                (d => EvadePushWire.Read(d), EvadePushWire.Write(Push())),
                (d => AttackTouchWire.Read(d), AttackTouchWire.Write(Touch())),
                (d => TargetCaughtWire.Read(d), TargetCaughtWire.Write(Caught())),
                (d => WaveWayWire.Read(d), WaveWayWire.Write(new WavePlace { Number = 7, Step = 3, X = 2f })),
                (d => DragonFlightWire.Read(d), DragonFlightWire.Write(new List<DragonPlace> { new DragonPlace { Caster = 1, X = 2f } })),
                (d => PictureSideWire.Read(d), PictureSideWire.Write(new PictureSide { Enemy = 0x4001, Number = 1 })),
                (d => DeadBody.Read(d), new DeadBody { Id = 7, X = 2f }.Write()),
                (d => SwordTouchWire.Read(d), SwordTouchWire.Write(new SwordTouch { Caster = 1, X = 2f })),
                (d => ShotTargetWire.Read(d), ShotTargetWire.Write(new ShotTarget { Caster = 1, Index = 2 })),
                (d => DrillWire.Read(d), DrillWire.Write(new List<DrillNews> { new DrillNews { Drill = 5, X = 2f }, new DrillNews { Drill = 6, Ends = true } })),
                (d => ReboundWire.Read(d), ReboundWire.Write(new Rebound { Flight = 5, Nth = 1, Target = 2, X = 2f })),
                (d => ReboundWire.Read(d), ReboundWire.Write(new Rebound { Flight = 5, Target = Rebound.Nobody, EnemyId = Rebound.Leap, X = 2f })),
                (d => ReboundWire.Read(d), ReboundWire.Write(new Rebound { Flight = 5, Target = Rebound.Nobody, EnemyId = Rebound.Gone, X = 2f })),
                (d => WardHealthWire.Read(d), WardHealthWire.Write(new WardLeft { Owner = 1, X = 2f, Health = 30 })),
                (d => DecoyFellWire.Read(d), DecoyFellWire.Write(new DecoyFell { Owner = 1, X = 2f, Struck = true })),
                (d => StunRecoverWire.Read(d), StunRecoverWire.Write(new StunRecover { Enemy = 1, X = 2f })),
                (d => StruckWire.Read(d), StruckWire.Write(new StruckMessage { Things = { new Struck { State = 2, X = 2f } } })),
                (d => TrapSprungWire.Read(d), TrapSprungWire.Write(new SprungMessage { Traps = { new Sprung { X = 2f } } })),
                (d => ShotMetWire.Read(d), ShotMetWire.Write(new ShotMet { Kind = ShotMetKind.Reflected, Flight = 5, X = 2f, Way = 9 })),
                (d => ShotMetWire.Read(d), ShotMetWire.Write(new ShotMet { Kind = ShotMetKind.ShieldBreaks, BackSec = 2f })),
                (d => KnockWallWire.Read(d), KnockWallWire.Write(new KnockWall { Enemy = 1, X = 2f, Category = "Player0" })),
                (d => BroomRoamWire.Read(d), BroomRoamWire.Write(new BroomRoam { Broom = 1, X = 2f })),
                (d => EnemyStatusWire.Read(d), EnemyStatusWire.Write(new EnemyStatus { Enemy = 1, Kind = StatusKind.Root, Category = "Player0", RootSec = 1f })),
                (d => WardShotWire.Read(d), WardShotWire.Write(new WardShot { Owner = 1, X = 2f })),
                (d => PurchaseWire.ReadOwn(d, out _, out _), PurchaseWire.WriteOwn(5, 6, 7)),
                (d => PurchaseWire.ReadBill(d, out _, out _), PurchaseWire.WriteBill(5, 6, true)),
                (d => PurchaseWire.ReadWish(d), PurchaseWire.WriteWish(5)),
                (d => PurchaseWire.ReadBalanceOf(d, 4, out _), PurchaseWire.WriteBalanceOf(2, 5)),
            };
            foreach (var (read, good) in readers)
            {
                for (int length = 0; length < good.Length; length++) OnlyIo(() => read(good.Take(length).ToArray()), true);
                var random = new Random(1);
                for (int i = 0; i < 20000; i++)
                {
                    var data = new byte[random.Next(80)];
                    random.NextBytes(data);
                    OnlyIo(() => read(data), false);
                }
            }
        }

        private static void OnlyIo(Action read, bool mustThrow)
        {
            try { read(); }
            catch (Exception e) when (e is IOException || e is InvalidDataException) { T.Checks++; return; }
            catch (Exception e) { T.Check(false, "threw " + e.GetType().Name); return; }
            T.Check(!mustThrow, "a cut message was accepted");
        }

        [Test]
        private static void AWordAboutAPickWaitsForItOrIsTooOld()
        {
            T.Check(ShotTargetWire.Due(2, 2) == 0, "the pick that the phantom goes by");
            T.Check(ShotTargetWire.Due(1, 2) > 0, "this screen's phantom has not picked for the second time yet");
            T.Check(ShotTargetWire.Due(3, 2) < 0, "it has picked again since");
            var none = new ShotTarget { Caster = 1, Kind = ShotTarget.Lancer, Index = 3, Cast = 1, Round = 3, Target = ShotTarget.Nobody };
            T.Equal(none, ShotTargetWire.Read(ShotTargetWire.Write(none)), "the host's lancer found nobody");
            foreach (byte kind in new[] { ShotTarget.Missile, ShotTarget.Archer, ShotTarget.Orb, ShotTarget.CloudMissile, ShotTarget.Bomb, ShotTarget.Dragon, ShotTarget.WaveHunts })
            {
                var word = new ShotTarget { Caster = 1, Kind = kind, Target = ShotTarget.Nobody };
                T.Equal(word, ShotTargetWire.Read(ShotTargetWire.Write(word)), $"nobody for kind {kind}");
            }
            T.Check(!ShotTargetWire.EndsNow(2, none), "this one has a jump to go");
            T.Check(ShotTargetWire.EndsNow(3, none), "that pick");
            T.Check(ShotTargetWire.EndsNow(4, none), "it went on: the host's never will");
            foreach (byte kind in new[] { ShotTarget.Knight, ShotTarget.KnightSide })
                T.Throws<InvalidDataException>(() => ShotTargetWire.Read(ShotTargetWire.Write(new ShotTarget { Kind = kind, Target = ShotTarget.Nobody })), "nobody, of kind " + kind);
        }

        [Test]
        private static void EachMissileMadeUpForGoesByItsOwnWord()
        {
            var own = CloudCount.BeganBy(7);
            var words = new System.Collections.Generic.List<ShotTarget>();
            for (byte n = 8; n <= 10; n++) words.Add(new ShotTarget { Caster = 1, Kind = ShotTarget.CloudMade, Cast = own.First, EnemyId = own.Last, AtLast = own.AtLast, Index = n, Round = (byte)(n % 6), HostMs = 1000 * n });
            words.Add(new ShotTarget { Caster = 2, Kind = ShotTarget.CloudMade, Cast = own.First, EnemyId = own.Last, AtLast = own.AtLast, Index = 9, HostMs = 5 });
            T.Check(ShotTargetWire.AboutMissile(words, 1, own, 8)?.HostMs == 8000, "the first of three");
            T.Check(ShotTargetWire.AboutMissile(words, 1, own, 9) is ShotTarget ninth && ninth.HostMs == 9000 && ninth.Round == 3, "not the last one's age and place, nor another wizard's");
            T.Check(ShotTargetWire.AboutMissile(words, 1, own, 7) == null, "the first circle has no word");
            words.Add(new ShotTarget { Caster = 1, Kind = ShotTarget.CloudMade, Cast = own.First, EnemyId = own.Last, AtLast = own.AtLast, Index = 9, HostMs = 90000 });
            T.Check(ShotTargetWire.AboutMissile(words, 1, own, 9)?.HostMs == 90000, "a cast with the same number: the newest");
        }

        [Test]
        private static void AnOrbGoesOnFromWhereTheHostsIs()
        {
            // The guest's began a unit above and flew 2 to the right; the host's flies up.
            float x = 2f, y = 1f, wayX = 1f, wayY = 0f;
            var host = new ShotTarget { Kind = ShotTarget.Orb, X = 5f, Y = -3f, Way = SharedRun.Way(0f, 1f) };
            ShotTargetWire.Follow(host, 0f, 1f, ref x, ref y, ref wayX, ref wayY);
            T.Check(Math.Abs(x - 5f) < 0.01f && Math.Abs(y + 1f) < 0.01f, $"as far on its way as before: {x}, {y}");
            T.Check(Math.Abs(wayX) < 0.01f && Math.Abs(wayY - 1f) < 0.01f, "the host's way");
            // Before its dash it only stands elsewhere.
            x = 0f;
            y = 1f;
            ShotTargetWire.Follow(host, 0f, 1f, ref x, ref y, ref wayX, ref wayY);
            T.Check(Math.Abs(x - 5f) < 0.01f && Math.Abs(y + 3f) < 0.01f, $"right where the host's is: {x}, {y}");
        }

        [Test]
        private static void HowLongAgoByTheHostsClock()
        {
            T.Check(System.Math.Abs(0.56f - ShotTargetWire.BehindSec(24000, 24560)) < 0.001f, "a word that was lost and sent again");
            T.Check(System.Math.Abs(0f - ShotTargetWire.BehindSec(24000, 23990)) < 0.001f, "the measured clock is behind: not made in the future");
            T.Check(System.Math.Abs(2f - ShotTargetWire.BehindSec(1000, 9000)) < 0.001f, "nor after a standstill");
            T.Check(System.Math.Abs(0.1f - ShotTargetWire.BehindSec(int.MaxValue - 49, int.MaxValue + 51L)) < 0.001f, "the clock begins again at the other end");
        }

        [Test]
        private static void ShotTargetsAreChecked()
        {
            foreach (byte at in new byte[] { 0, 3, ShotTarget.Enemy })
            {
                var target = new ShotTarget { Caster = 3, Kind = ShotTarget.Orb, Index = 200, Round = 9, Target = at, EnemyId = 16400 };
                T.Equal(target, ShotTargetWire.Read(ShotTargetWire.Write(target)), "target " + at);
            }
            void Refused(ShotTarget wrong, string what) => T.Throws<InvalidDataException>(() => ShotTargetWire.Read(ShotTargetWire.Write(wrong)), what);
            Refused(new ShotTarget { Caster = 4 }, "slot 4");
            var over = new ShotTarget { Caster = 2, Kind = ShotTarget.CloudOver, Index = 24, Cast = 7, Target = 2, EnemyId = 0x1809 };
            T.Equal(over, ShotTargetWire.Read(ShotTargetWire.Write(over)), "a cloud has ended");
            var fan = new ShotTarget { Caster = 3, Kind = ShotTarget.FanOver, Index = 14, Cast = 200, Target = 3 };
            T.Equal(fan, ShotTargetWire.Read(ShotTargetWire.Write(fan)), "a ball of Thunder Fan has ended");
            var strikes = new ShotTarget { Caster = 1, Kind = ShotTarget.KnightRun, Index = 4, Round = 2, Target = 1, EnemyId = 0xFFFF };
            T.Equal(strikes, ShotTargetWire.Read(ShotTargetWire.Write(strikes)), "a run of a knight ends");
            strikes.Target = SharedRun.Way(-1f, -0.1f);
            T.Check(strikes.Target > 100 && strikes.Target < 200, $"it runs on to the left: {strikes.Target}");
            T.Equal(strikes, ShotTargetWire.Read(ShotTargetWire.Write(strikes)), "and which way");
            var wave = new ShotTarget { Caster = 6, Kind = ShotTarget.WaveHunts, Index = 255, Round = 60, Target = 3, EnemyId = 0x4001 };
            T.Equal(wave, ShotTargetWire.Read(ShotTargetWire.Write(wave)), "the seventh wave of an earth boss hunts another wizard");
            Refused(new ShotTarget { Caster = 8, Kind = ShotTarget.WaveHunts }, "a ninth wave");
            var gone = new ShotTarget { Caster = 3, Kind = ShotTarget.KnightOver, Index = 4, Round = 11 };
            T.Equal(gone, ShotTargetWire.Read(ShotTargetWire.Write(gone)), "a knight is gone early");
            gone.Target = ShotTarget.Nobody;
            T.Equal(gone, ShotTargetWire.Read(ShotTargetWire.Write(gone)), "because it found nobody: the guest's must not strike as it vanishes");
            Refused(new ShotTarget { Caster = 4, Kind = ShotTarget.KnightOver }, "a knight of slot 4");
            var side = new ShotTarget { Caster = 3, Kind = ShotTarget.KnightSide, Index = 4, Round = 6, Target = StrikeSides.Left, EnemyId = SharedRun.Way(-1f, -0.1f) };
            T.Equal(side, ShotTargetWire.Read(ShotTargetWire.Write(side)), "a knight strikes to the left and runs on that way");
            Refused(new ShotTarget { Kind = ShotTarget.KnightSide, Target = StrikeSides.Left + 1 }, "a fifth side");
            var dragon = new ShotTarget { Caster = 2, Kind = ShotTarget.Dragon, Index = 255, Round = 1, Target = ShotTarget.Enemy, EnemyId = 16400 };
            T.Equal(dragon, ShotTargetWire.Read(ShotTargetWire.Write(dragon)), "the second dragon of a cast");
            Refused(new ShotTarget { Kind = ShotTarget.Bomb, Target = 4 }, "a bomb for wizard 4");
            var made = ShotTargetWire.Read(ShotTargetWire.Write(new ShotTarget { Caster = 2, Kind = ShotTarget.CloudMade, Index = 9, Round = 5, Target = 2, HostMs = -70000 }));
            T.Check(made.Caster == 2 && made.Index == 9 && made.Round == 5 && made.HostMs == -70000, "a cloud that has made another missile");
            Refused(new ShotTarget { Kind = ShotTarget.CloneStop + 1 }, "a 26th kind");
            foreach (byte kind in new[] { ShotTarget.Strike, ShotTarget.Wave, ShotTarget.Vine, ShotTarget.Rock })
            {
                var nobody = new ShotTarget { Caster = 2, Kind = kind, Cast = 9, Target = ShotTarget.Nobody };
                T.Equal(nobody, ShotTargetWire.Read(ShotTargetWire.Write(nobody)), "nobody is in reach, kind " + kind);
            }
            foreach (byte kind in new[] { ShotTarget.Orb, ShotTarget.Lancer, ShotTarget.Archer, ShotTarget.Mage, ShotTarget.Clone, ShotTarget.BombBursts })
            {
                var stands = new ShotTarget { Caster = 1, Kind = kind, Index = 1, Target = 1, X = -4.25f, Y = 39.5f, Way = 200 };
                T.Equal(stands, ShotTargetWire.Read(ShotTargetWire.Write(stands)), "with its place, kind " + kind);
                Refused(new ShotTarget { Kind = kind, X = float.NaN }, "a place that is no number, kind " + kind);
            }
            Refused(new ShotTarget { Target = 4 }, "wizard 4");
            T.Throws<InvalidDataException>(() => ShotTargetWire.Read(ShotTargetWire.Write(new ShotTarget()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void NewsAboutOneWizardIsChecked()
        {
            T.Equal((byte)3, SlotNewsWire.Read(SlotNewsWire.Write(3)), "slot 3");
            T.Throws<InvalidDataException>(() => SlotNewsWire.Read(SlotNewsWire.Write(4)), "slot 4");
            T.Throws<InvalidDataException>(() => SlotNewsWire.Read(new byte[2]), "extra byte");
            T.Throws<InvalidDataException>(() => SlotNewsWire.Read(new byte[0]), "nothing");
        }

        // relics-10 2026-12-27_23-04-49: a guest did not hear that the crown had saved a wizard, and showed it as unused.
        [Test]
        private static void TheRelicThatKeptAWizardAliveIsNamed()
        {
            foreach (bool sent in new[] { false, true })
                T.Check(SlotNewsWire.ReadDeath(SlotNewsWire.WriteDeath(3, sent), out bool crown) == 3 && crown == sent, "slot and relic");
            T.Throws<InvalidDataException>(() => SlotNewsWire.ReadDeath(new byte[] { 4, 0 }, out _), "slot 4");
            T.Throws<InvalidDataException>(() => SlotNewsWire.ReadDeath(new byte[] { 1, 2 }, out _), "a third relic");
            T.Throws<InvalidDataException>(() => SlotNewsWire.ReadDeath(new byte[1], out _), "too short");
            T.Throws<InvalidDataException>(() => SlotNewsWire.ReadDeath(new byte[3], out _), "extra byte");
        }

        // attack-meets 2026-12-27_20-17-19_L0: the word was there before the guest's boss had wound up.
        [Test]
        private static void ACatchOfTheVortexNamesItsStateAndWaitsForTheVortex()
        {
            var word = new VortexCatch { Slot = 3, Enemy = 0xFFFE, State = 255 };
            T.Equal(word, VortexCatchWire.Read(VortexCatchWire.Write(word)), "slot, boss and state");
            T.Throws<InvalidDataException>(() => VortexCatchWire.Read(VortexCatchWire.Write(new VortexCatch { Slot = 4 })), "slot 4");
            T.Throws<InvalidDataException>(() => VortexCatchWire.Read(new byte[3]), "too short");
            T.Throws<InvalidDataException>(() => VortexCatchWire.Read(new byte[5]), "extra byte");

            // The boss here begins the vortex one update after his wind-up was ended. Before that nothing is caught.
            var news = new EarlyNews<VortexCatch>();
            news.Add(word, 0f);
            bool inState = false, windupOver = false, begun = false;
            string done = "";
            for (int frame = 1; frame <= 6; frame++)
            {
                if (frame == 3) inState = true;
                if (inState && windupOver && !begun) { begun = true; done += $"vortex {frame} "; }
                news.Show(frame / 60f, _ =>
                {
                    if (!inState) return false;
                    if (VortexCatchWire.EndsWindupFirst(begun)) { windupOver = true; return false; }
                    done += $"caught {frame} ";
                    return true;
                });
            }
            T.Equal("vortex 4 caught 4 ", done, "the vortex first, then one catch");
        }

        [Test]
        private static void BroomRoamsAreChecked()
        {
            var roam = new BroomRoam { Broom = -5, X = 3f, Y = -4.5f, Seed = int.MaxValue, WayX = 0.6f, WayY = -0.8f };
            T.Equal(roam, BroomRoamWire.Read(BroomRoamWire.Write(roam)), "a roam");
            T.Throws<InvalidDataException>(() => BroomRoamWire.Read(BroomRoamWire.Write(new BroomRoam { X = float.NaN })), "no place");
            T.Throws<InvalidDataException>(() => BroomRoamWire.Read(BroomRoamWire.Write(new BroomRoam { WayY = float.NaN })), "no way");
            T.Throws<InvalidDataException>(() => BroomRoamWire.Read(BroomRoamWire.Write(roam).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void StatusOfEnemiesIsChecked()
        {
            var burn = new EnemyStatus { Enemy = 700, Kind = StatusKind.Burn, Level = 2, By = 3, Category = "Player3" };
            T.Equal(burn, EnemyStatusWire.Read(EnemyStatusWire.Write(burn)), "a burn");
            foreach (var touch in new[] { new EnemyStatus { Enemy = 5, Kind = StatusKind.Weak, Level = 3, By = EnemyStatus.NoWizard, Category = "", RootSec = 2.25f },
                                          new EnemyStatus { Enemy = 5, Kind = StatusKind.Harm, By = EnemyStatus.NoWizard, Category = "", RootSec = 1.25f },
                                          new EnemyStatus { Enemy = 5, Kind = StatusKind.Tendril, Level = 3, By = 1, Category = "Player1" } })
            {
                T.Equal(touch, EnemyStatusWire.Read(EnemyStatusWire.Write(touch)), $"{touch.Kind}, as it begins");
                var onWizard = touch;
                onWizard.Enemy = 2;
                onWizard.OnWizard = true;
                T.Equal(onWizard, EnemyStatusWire.Read(EnemyStatusWire.Write(onWizard)), $"{touch.Kind}, as it begins on a wizard");
                T.Equal(true, touch.ToAll && touch.ByTouch, $"{touch.Kind}: everybody is told, of a wizard too");
            }
            T.Equal(false, burn.ByTouch, "a burn on a wizard comes with the blow");
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(new EnemyStatus { Kind = StatusKind.Weak, Level = 7, Category = "" })), "no such element");
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(new EnemyStatus { Kind = StatusKind.Lock, Category = "" })), "only for who joins");
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(new EnemyStatus { Kind = StatusKind.Tendril + 1, Category = "", Runs = true })), "unknown kind");
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(new EnemyStatus { Kind = StatusKind.Root, Category = "", RootSec = float.NaN })), "no time");
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(new EnemyStatus { Category = new string('x', 41) })), "long name");
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(burn).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void AStatusOnAPropSaysWhereItStands()
        {
            var burn = new EnemyStatus { Kind = StatusKind.Burn, Level = 1, By = 0, Category = "Player0", OnProp = true, PropX = -9f, PropY = 47f };
            T.Equal(burn, EnemyStatusWire.Read(EnemyStatusWire.Write(burn)), "a burning icicle");
            var longer = new EnemyStatus { Enemy = 700, Kind = StatusKind.Burn, Level = 2, By = 3, Category = "Player3", Again = true };
            T.Equal(longer, EnemyStatusWire.Read(EnemyStatusWire.Write(longer)), "a burn that is made longer");
            // moments-random 2026-12-29_13-37-09, 108 s: it had just ended here, and flared up as a new one.
            T.Check(longer.IsNoBeginning, "nothing is heard of a burn that is made longer");
            T.Check(new EnemyStatus { Runs = true, Ticks = 3 }.IsNoBeginning, "nor of one that somebody who joins finds");
            T.Check(!new EnemyStatus { Kind = StatusKind.Burn }.IsNoBeginning, "a new one flares up");
            // relics-4 2027-01-02_10-22-45, 103.9 s: a slow that began as its enemy died.
            foreach (var kind in new[] { StatusKind.Burn, StatusKind.Slow, StatusKind.Poison, StatusKind.Chaos })
            {
                T.Equal(kind != StatusKind.Chaos, new EnemyStatus { Kind = kind }.SoundsNow, kind + " as it begins: of chaos the game plays nothing then");
                T.Equal(kind == StatusKind.Poison || kind == StatusKind.Chaos, new EnemyStatus { Kind = kind, Again = true }.SoundsNow, kind + " that is made longer");
                T.Check(!new EnemyStatus { Kind = kind, Runs = true, Ticks = 3, Sec = 1f }.SoundsNow, kind + " that somebody who joins finds");
                T.Check(!new EnemyStatus { Kind = kind, Runs = true }.SoundsNow, kind + " that is over");
            }
            T.Check(!new EnemyStatus { Kind = StatusKind.Shock }.SoundsNow && !new EnemyStatus { Kind = StatusKind.Root }.SoundsNow, "the game has no sound for a shock or a root");
            T.Check(EnemyStatus.Counts(2, 2) && EnemyStatus.Counts(1, 2) && !EnemyStatus.Counts(3, 2), "a weaker one changes nothing, and nobody is told");
            burn.Runs = true;
            burn.Ticks = 2;
            burn.Sec = 0.5f;
            T.Equal(burn, EnemyStatusWire.Read(EnemyStatusWire.Write(burn)), "one that runs already");
            burn.OnWizard = true;
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(burn)), "a wizard is no prop");
            burn.OnWizard = false;
            burn.PropY = float.NaN;
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(burn)), "no place");
        }

        [Test]
        private static void AGuestRollsWhatABlowLeavesOnlyForWizardsAndPracticeDummies()
        {
            T.Equal(false, StatusDice.MayRoll(connected: true, host: false, onWizard: false, onDummy: false), "a guest, a prop or an enemy");
            T.Equal(true, StatusDice.MayRoll(connected: true, host: false, onWizard: false, onDummy: true), "a guest, a practice dummy");
            T.Equal(true, StatusDice.MayRoll(connected: true, host: false, onWizard: true, onDummy: false), "a guest, a wizard");
            T.Equal(true, StatusDice.MayRoll(connected: true, host: true, onWizard: false, onDummy: false), "the host");
            T.Equal(true, StatusDice.MayRoll(connected: false, host: false, onWizard: false, onDummy: false), "nobody else there");
        }

        [Test]
        private static void SomebodyWhoJoinsHearsWhatIsLeftOfAStatus()
        {
            foreach (StatusKind kind in System.Enum.GetValues(typeof(StatusKind)))
                foreach (bool onWizard in new[] { false, true })
                {
                    var status = new EnemyStatus
                    {
                        Enemy = 2, OnWizard = onWizard, Kind = kind, Level = 1, By = 0, Category = "Player0", RootSec = kind == StatusKind.Root || kind == StatusKind.Weak || kind == StatusKind.Harm ? 3f : 0f,
                        Runs = true, Ticks = 7, Sec = 0.25f
                    };
                    T.Equal(status, EnemyStatusWire.Read(EnemyStatusWire.Write(status)), $"{kind}, on a wizard: {onWizard}");
                }
            var burn = new EnemyStatus { Category = "", Runs = true, Ticks = 3, Sec = float.PositiveInfinity };
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(burn)), "no time left that could be counted");
            burn.Sec = 1f;
            T.Throws<EndOfStreamException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(burn).Take(8).ToArray()), "cut short");
            burn.Kind = StatusKind.Tendril + 1;
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(burn)), "unknown kind");
        }

        [Test]
        private static void SomebodyWhoJoinsHearsOfACharmAndOfItsEnd()
        {
            var charm = new EnemyStatus { Enemy = 700, Kind = StatusKind.Charm, Level = 1, By = EnemyStatus.NoWizard, Category = "", Runs = true, Sec = 240f };
            T.Equal(charm, EnemyStatusWire.Read(EnemyStatusWire.Write(charm)), "a charm");
            T.Equal(false, charm.IsOver, "it runs");
            charm.Sec = 0f;
            T.Equal(true, EnemyStatusWire.Read(EnemyStatusWire.Write(charm)).IsOver, "it is over");
            charm.Runs = false;
            T.Throws<InvalidDataException>(() => EnemyStatusWire.Read(EnemyStatusWire.Write(charm)), "everybody else sees what charms it");
            var burn = new EnemyStatus { Kind = StatusKind.Burn, Category = "", Runs = true, Ticks = 1 };
            T.Equal(false, burn.IsOver, "its last hit comes now");
            burn.Ticks = 0;
            burn.Runs = false;
            T.Equal(false, burn.IsOver, "one that begins");
        }

        [Test]
        private static void SwordTouchesAreChecked()
        {
            foreach (byte target in new byte[] { 0, 3, SwordTouch.Nothing, SwordTouch.Wall, SwordTouch.Enemy })
            {
                var touch = new SwordTouch { Caster = 3, Index = 6, Target = target, EnemyId = 16400, X = 1.5f, Y = -2.25f };
                T.Equal(touch, SwordTouchWire.Read(SwordTouchWire.Write(touch)), "target " + target);
            }
            void Refused(SwordTouch wrong, string what) => T.Throws<InvalidDataException>(() => SwordTouchWire.Read(SwordTouchWire.Write(wrong)), what);
            Refused(new SwordTouch { Caster = 4 }, "slot 4");
            Refused(new SwordTouch { Index = 7 }, "an eighth sword");
            Refused(new SwordTouch { Target = 4 }, "wizard 4");
            Refused(new SwordTouch { X = float.PositiveInfinity }, "no place");
            T.Throws<InvalidDataException>(() => SwordTouchWire.Read(SwordTouchWire.Write(new SwordTouch()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void WardShotsAreChecked()
        {
            var shot = new WardShot { Owner = 3, X = 1.5f, Y = -2.25f, TargetX = 6f, TargetY = 0.1f };
            T.Equal(shot, WardShotWire.Read(WardShotWire.Write(shot)), "a shot");
            void Refused(WardShot wrong, string what) => T.Throws<InvalidDataException>(() => WardShotWire.Read(WardShotWire.Write(wrong)), what);
            Refused(new WardShot { Owner = 4 }, "slot 4");
            Refused(new WardShot { TargetY = float.NaN }, "no number");
            T.Throws<InvalidDataException>(() => WardShotWire.Read(WardShotWire.Write(shot).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void LasersKeepTheirDirection()
        {
            foreach (var (x, y) in new[] { (1f, 0f), (-1f, 0f), (0f, -1f), (0.6f, 0.8f), (-0.6f, -0.8f), (-1f, -0.0001f) })
            {
                MinionLasersWire.Vector(MinionLasersWire.Direction(x, y), out float backX, out float backY);
                T.Check(Math.Abs(x - backX) < 0.001f && Math.Abs(y - backY) < 0.001f, $"({x}, {y}) became ({backX}, {backY})");
            }
            T.Throws<InvalidDataException>(() => MinionLasersWire.Read(new byte[] { 1, 0x40, 0 }, out _), "no lasers");
            T.Equal(MinionLasersWire.Most, MinionLasersWire.Read(MinionLasersWire.Write(1, new ushort[100]), out _).Length, "never more than a guest takes");
        }
    }
}
