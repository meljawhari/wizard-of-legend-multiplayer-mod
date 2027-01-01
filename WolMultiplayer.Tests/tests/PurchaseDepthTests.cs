using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PurchaseDepthTests
    {
        private const int Hosts = 500, Guests = 7;

        /// <summary>A purchase as NpcOwnershipPatch wraps it. The prefix lends, the finalizer gives back.</summary>
        private static void Buy(PurchaseDepth purchase, ref int wallet, Func<bool> guestThere, Action<int> asked, Action? inside = null)
        {
            bool shared = guestThere(), first = shared && purchase.IsNew, counted = false;
            int owns = wallet;
            asked(0); // the guest may go here, between the question and the loan
            try
            {
                counted = purchase.Begins(shared);
                if (first) wallet = Guests;
                asked(1);
                inside?.Invoke();
            }
            finally
            {
                if (purchase.IsDone(counted) && first) wallet = owns;
            }
        }

        [Test]
        private static void TheGuestDropsOutBetweenTheQuestionAndTheLoan()
        {
            foreach (int at in new[] { 0, 1 }) // before the loan, during the purchase
            {
                var purchase = new PurchaseDepth();
                bool there = true;
                int wallet = Hosts;
                Buy(purchase, ref wallet, () => there, now => { if (now == at) there = false; });
                T.Equal(Hosts, wallet, "the host has its own platinum again");
                T.Check(purchase.IsNew, "the next one is a purchase of its own");
                there = true;
                int lent = 0;
                Buy(purchase, ref wallet, () => there, _ => { }, () => lent = 1);
                T.Equal(1, lent, "the guest is back and buys");
                T.Equal(Hosts, wallet, "and the wallet goes back again");
            }
        }

        [Test]
        private static void AGuestWhoComesDuringAPurchaseChangesNothing()
        {
            var purchase = new PurchaseDepth();
            bool there = false;
            int wallet = Hosts;
            Buy(purchase, ref wallet, () => there, _ => there = true);
            T.Equal(Hosts, wallet, "nothing was lent");
            T.Check(purchase.IsNew, "was not counted, so is not counted down");
        }

        [Test]
        private static void OnePurchaseInAnotherLendsOnce()
        {
            var purchase = new PurchaseDepth();
            bool there = true;
            bool outer = purchase.Begins(there), inner = purchase.Begins(there);
            T.Check(!purchase.IsNew, "a part of the outer one");
            T.Check(!purchase.IsDone(inner), "the wallet stays lent");
            there = false;
            T.Check(purchase.IsDone(outer), "goes back with the outermost, whoever is there");
            T.Check(!purchase.IsDone(purchase.Begins(there)), "alone nothing is counted");
            T.Check(purchase.IsNew, "and nothing is left");
        }

        [Test]
        private static void ThePurchaseThrows()
        {
            var purchase = new PurchaseDepth();
            int wallet = Hosts;
            try { Buy(purchase, ref wallet, () => true, _ => { }, () => throw new InvalidOperationException()); }
            catch (InvalidOperationException) { }
            T.Equal(Hosts, wallet, "goes back after an error too");
            T.Check(purchase.IsNew, "counted down");
        }
    }
}
