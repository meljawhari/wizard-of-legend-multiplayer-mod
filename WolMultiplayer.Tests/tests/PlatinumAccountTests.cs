// Network/PlatinumAccount.cs: what a guest gets in the host's game for its own platinum is paid once, whatever is lost on the way.
using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PlatinumAccountTests
    {
        // One guest and its host, with two lines in order. Goods: what the guest has got in the host's game, by price.
        private sealed class Pair
        {
            public GuestAccount Host = new GuestAccount();
            public readonly OwnAccount Guest = new OwnAccount();
            public int Wallet = 500, Goods;
            private readonly Queue<Action> _toHost = new Queue<Action>(), _toGuest = new Queue<Action>();

            public Pair() => Join();

            public void Join() => Tell(settled: true);

            private void Tell(bool settled)
            {
                int number = Host.Number, charged = Host.Charged;
                _toGuest.Enqueue(() => Guest.Bill(number, charged, settled));
            }

            // The host does it and charges for it.
            public void HostSells(int price)
            {
                Goods += price;
                Host.Charge(price);
                Tell(settled: false);
            }

            // The guest pays first, then the host hears of it.
            public void GuestBuys(int price, bool refused = false)
            {
                Wallet -= price;
                Guest.PaidAhead(price);
                _toHost.Enqueue(() =>
                {
                    if (refused) Tell(settled: true);
                    else HostSells(price);
                });
            }

            public void HostHears() { if (_toHost.Count > 0) _toHost.Dequeue()(); }
            public void GuestHears() { if (_toGuest.Count > 0) _toGuest.Dequeue()(); }
            public void Frame() => Wallet -= Guest.Due(Wallet);

            public void GuestTells()
            {
                int wallet = Wallet, paid = Guest.Paid, number = Guest.Number;
                _toHost.Enqueue(() => Host.Told(wallet, paid, number));
            }

            // Some of what the guest has sent still arrives; what the host has sent is gone.
            public void Break(int arrives)
            {
                for (int i = 0; i < arrives; i++) HostHears();
                _toHost.Clear();
                _toGuest.Clear();
                Guest.Leave();
            }

            public void Quiet()
            {
                while (_toHost.Count + _toGuest.Count > 0)
                {
                    HostHears();
                    GuestHears();
                    Frame();
                }
                Frame();
            }
        }

        private static void PaidExactly(Pair pair, string what)
        {
            pair.Quiet();
            T.Equal(500 - pair.Goods, pair.Wallet, what);
        }

        [Test]
        private static void TheConnectionEndsBeforeTheBill()
        {
            var pair = new Pair();
            pair.Quiet();
            pair.HostSells(20);
            pair.Break(arrives: 0);
            pair.Frame();
            T.Equal(500, pair.Wallet, "it cannot know yet");
            pair.HostSells(5); // while it is away
            pair.Join();
            PaidExactly(pair, "both are paid after the return");
            T.Equal(475, pair.Wallet, "20 and 5");
            pair.Break(0);
            pair.Join();
            PaidExactly(pair, "another return pays nothing twice");
        }

        [Test]
        private static void TheConnectionEndsBeforeTheHostHears()
        {
            var pair = new Pair();
            pair.Quiet();
            pair.GuestBuys(40);
            T.Equal(460, pair.Wallet, "paid on its own screen");
            pair.Frame();
            T.Equal(460, pair.Wallet, "it does not come back while the news is on its way");
            pair.Break(0);
            pair.Join();
            PaidExactly(pair, "it comes back");
            T.Equal(500, pair.Wallet, "all of it");
        }

        // plat-store: the cursed relic, paid ahead, then something for gold with platinum added. However old the guest's last word is, the host counts the
        // same once it has heard of both: no price is taken off twice, which would refuse a purchase although the platinum is there, and none is forgotten.
        [Test]
        private static void TheHostCountsRightWithAnyOldWord()
        {
            for (int words = 0; words < 16; words++)
            {
                var pair = new Pair();
                pair.GuestTells(); // before it knows its account
                pair.Quiet();
                void Word(int when) { if ((words >> when & 1) != 0) pair.GuestTells(); }
                Word(0);
                pair.GuestBuys(20);
                Word(1);
                for (int i = 0; i < 4; i++) pair.HostHears();
                T.Equal(480, pair.Host.Owned, $"after the relic, words {words}");
                pair.HostSells(20);
                T.Equal(460, pair.Host.Owned, $"after the second purchase, words {words}");
                Word(2); // it has not heard of that one
                pair.HostHears();
                T.Equal(460, pair.Host.Owned, $"an old word after it, words {words}");
                pair.Quiet();
                Word(3);
                pair.HostHears();
                T.Equal(460, pair.Host.Owned, $"when all is paid, words {words}");
                T.Equal(460, pair.Wallet, "the wallet");
            }
        }

        [Test]
        private static void WhatIsRefusedComesBack()
        {
            var pair = new Pair();
            pair.Quiet();
            pair.GuestBuys(5, refused: true);
            pair.GuestBuys(40); // on its way when the refusal is answered
            PaidExactly(pair, "only what was refused");
            T.Equal(460, pair.Wallet, "40 stay paid");
        }

        [Test]
        private static void ATooSmallWalletPaysTheRestLater()
        {
            var pair = new Pair { Wallet = 12 };
            pair.Quiet();
            pair.HostSells(20);
            pair.Quiet();
            T.Equal(0, pair.Wallet, "what there is");
            pair.Wallet += 30;
            pair.Frame();
            T.Equal(22, pair.Wallet, "and the other 8");
        }

        [Test]
        private static void AnotherHostIsAnotherAccount()
        {
            var pair = new Pair();
            pair.HostSells(20);
            pair.Quiet();
            GuestAccount first = pair.Host;
            pair.Break(0);
            pair.Host = new GuestAccount(); // another host, or the same one after the place was given up
            T.Check(pair.Host.Number != first.Number, "numbers differ");
            pair.Join();
            pair.HostSells(10);
            pair.Quiet();
            T.Equal(470, pair.Wallet, "what the first one was paid does not count here");
            pair.Break(0);
            pair.Host = first;
            pair.Join();
            pair.Quiet();
            T.Equal(470, pair.Wallet, "and the first one is still paid");
        }

        [Test]
        private static void TheSamePlatinumDoesNotPayTwice()
        {
            var host = new GuestAccount();
            host.Told(100, 0, 0);
            host.Charge(30);
            T.Equal(70, host.Owned, "charged, not heard of yet");
            host.Told(100, 0, host.Number);
            T.Equal(70, host.Owned, "sent before it heard");
            host.Told(70, 30, host.Number);
            T.Equal(70, host.Owned, "paid");
            host.Told(70, 30, host.Number + 1);
            T.Equal(40, host.Owned, "paid to somebody else: less, never more, until it has heard of this account");
        }

        // Purchases, refusals, news and breaks in any order.
        [Test]
        private static void InAnyOrder()
        {
            for (int seed = 0; seed < 3000; seed++)
            {
                var dice = new Random(seed);
                var pair = new Pair { Wallet = 5000 };
                pair.Quiet();
                for (int step = 0; step < 60; step++)
                {
                    switch (dice.Next(9))
                    {
                        case 0: pair.HostSells(dice.Next(1, 30)); break;
                        case 1: pair.GuestBuys(dice.Next(1, 30), refused: dice.Next(3) == 0); break;
                        case 2: case 3: pair.HostHears(); break;
                        case 4: case 5: pair.GuestHears(); break;
                        case 6: pair.GuestTells(); break;
                        case 7: pair.Frame(); break;
                        default:
                            if (dice.Next(4) > 0) break;
                            pair.Break(dice.Next(3));
                            pair.Join();
                            pair.GuestHears(); // nobody buys before the bill is there
                            break;
                    }
                }
                pair.Quiet();
                T.Equal(5000 - pair.Goods, pair.Wallet, $"seed {seed}");
                pair.GuestTells();
                pair.Quiet();
                T.Equal(pair.Wallet, pair.Host.Owned, $"seed {seed}: what the host counts");
            }
        }
    }
}
