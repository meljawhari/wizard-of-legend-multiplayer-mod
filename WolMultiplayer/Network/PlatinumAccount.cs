using System;
using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    // What a guest pays with its own platinum for something that happens in the host's game. Goods and payment are two steps on two
    // computers, and the connection can end between them. So both sides count totals, which hold over a return, and never single payments:
    //   charged   host: the prices of everything the guest has got here
    //   paid      guest: what has left its wallet for this host
    // The host tells "charged" whenever it grows, and once more to a guest that joins or comes back. The guest pays what is missing. Of some goods it pays
    // on its own screen first (the cursed relic, the altered outfit); the host charges it when it hears of them. What it has
    // paid too much by the time the host has heard everything (Settled), it gets back.
    // A guest that comes too late to get its place back is a stranger: it has lost its wizard, and begins a new account. No Unity types here.
    //
    // Host: the account of one guest.
    internal sealed class GuestAccount
    {
        private static readonly Random Numbers = new Random();

        private int _platinum, _paid; // as the guest last said

        internal readonly int Number; // tells this account from one with another host, or from before the place was lost
        internal int Charged { get; private set; }

        internal GuestAccount()
        {
            lock (Numbers) Number = Numbers.Next(1, int.MaxValue);
        }

        internal void Told(int platinum, int paid, int number)
        {
            _platinum = platinum;
            _paid = number == Number ? paid : 0; // it has not heard of this account yet
        }

        /// <summary>A balance that was sent before the guest heard of a purchase does not know of its price, and the same platinum would pay twice.</summary>
        internal int Owned => PurchaseWire.StillOwned(_platinum, _paid, Charged);

        internal void Charge(int price) => Charged += price;
    }

    // Guest: what it has paid, by the number of the account.
    internal sealed class OwnAccount
    {
        private readonly Dictionary<int, int> _paid = new Dictionary<int, int>();
        private int _charged;
        private bool _settled;

        internal int Number { get; private set; } // 0: the host has not told it yet
        internal int Paid => _paid.TryGetValue(Number, out int paid) ? paid : 0;

        internal void Bill(int number, int charged, bool settled)
        {
            Number = number;
            _charged = charged;
            _settled |= settled;
        }

        /// <summary>The own wallet has paid for something that the host has yet to hear of.</summary>
        internal void PaidAhead(int price)
        {
            if (Number != 0) _paid[Number] = Paid + price;
        }

        /// <summary>What has to leave the wallet now; less than nothing: what comes back. It counts as done. A wallet with too little pays the rest later.</summary>
        internal int Due(int balance)
        {
            int due = Number == 0 ? 0 : _charged - Paid;
            bool settled = _settled;
            _settled = false;
            if (due < 0 && !settled) return 0; // the host will hear of it
            due = Math.Min(due, balance);
            if (due != 0) _paid[Number] = Paid + due;
            return due;
        }

        /// <summary>The connection is gone. What was paid is remembered.</summary>
        internal void Leave()
        {
            Number = _charged = 0;
            _settled = false;
        }
    }
}
