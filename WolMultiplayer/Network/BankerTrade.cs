using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // LootEvent kind 6, after [kind][slot]: [int32 platinum paid][int32 gold given][int32 number]. Uses no Unity type.
    // Gold that somebody picks up while the news of a trade is on its way was never given to the banker,
    // so each screen takes out what was given, not all there is.
    // A guest's trade runs on its own screen at once. The host may have less gold by then, because somebody has just
    // spent it: then the trade counts for what is left. The host always answers the guest with the trade as it
    // counts, in the same message with the guest's own slot, and the guest gives back what was too much (OwnTrade).
    // The guest numbers its trades and the answer has the same number. To a guest that comes back the host says its last
    // answer again: so the guest knows how its trade counted, or that the host never heard of it, on whatever floor.
    internal static class BankerTrade
    {
        // As in TradeGold. The token may already be used up on the host.
        private const float Rate = 0.09f, TokenRate = 0.125f;

        // Instead of a number. Trades begin at 1.
        internal const int NoneYet = 0;   // also the host's own trades, which nobody answers
        internal const int Stranger = -1; // to a guest that is new to the host: what it did elsewhere is not known here

        internal static void Write(BinaryWriter w, int paid, int given, int number)
        {
            w.Write(paid);
            w.Write(given);
            w.Write(number);
        }

        internal static void Read(BinaryReader r, out int paid, out int given, out int number)
        {
            paid = r.ReadInt32();
            given = r.ReadInt32();
            number = r.ReadInt32();
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("a trade that is too long");
        }

        // The game rounds a float up: CeilToInt takes a float, and as one 100 * 0.09f is 9. Its runtime calculates in double,
        // where it is 9.00000036, which makes 10, and a cast to float does not change that (seen in room-npcs).
        // Only the bytes are certain to be a float.
        private static int For(int gold, float rate) =>
            (int)Math.Ceiling(BitConverter.ToSingle(BitConverter.GetBytes(gold * rate), 0));

        /// <summary>Host: makes a guest's trade one that the gold in the host's purse allows. False: the banker does not pay
        /// that much for that gold, or there is none left, so there was no trade.</summary>
        internal static bool Settle(ref int paid, ref int given, int purse, int mostPlatinum)
        {
            if (paid <= 0 || paid > mostPlatinum || given <= 0 || purse <= 0 || paid > For(given, TokenRate)) return false;
            if (given <= purse) return true;
            float rate = paid <= For(given, Rate) ? Rate : TokenRate;
            given = purse;
            paid = Math.Min(paid, For(given, rate));
            return true;
        }

        /// <summary>What leaves the purse. The banker also gets what a relic made of the platinum at that moment.</summary>
        internal static int Taken(int given, int fromRelic, int purse) =>
            (int)Math.Max(0L, Math.Min((long)given + fromRelic, purse));
    }

    // Guest: its own last trade with a banker, until the host has said how it counts.
    internal sealed class OwnTrade
    {
        private int _paid, _came, _number, _counts;
        private bool _open, _answered;

        /// <param name="paid">By the banker.</param>
        /// <param name="came">Of that into the wallet: some relics take platinum before it gets there.</param>
        /// <returns>The number of this trade.</returns>
        internal int Made(int paid, int came)
        {
            _paid = paid;
            _came = Math.Max(0, came);
            _open = true;
            _answered = false;
            return ++_number;
        }

        /// <summary>The host's last answer to this guest. One to an earlier trade means that it never heard of the last.</summary>
        internal void Answer(int number, int counts)
        {
            if (number < 0) _open = false;
            if (!_open || number > _number) return;
            _counts = number == _number ? Math.Max(0, counts) : 0;
            _answered = true;
        }

        /// <summary>Once for each trade that was answered: what was too much, and how much of it is in the wallet.</summary>
        internal int TooMuch(out int counts, out int inWallet)
        {
            counts = _counts;
            int more = _open && _answered ? Math.Max(0, _paid - _counts) : 0;
            inWallet = Math.Min(more, _came);
            if (_answered) _open = _answered = false;
            return more;
        }
    }
}
