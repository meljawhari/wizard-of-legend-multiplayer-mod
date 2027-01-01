using System;
using System.IO;

namespace WolMultiplayer.Network
{
    // Two small messages about purchases. Uses no Unity type.
    //   PlatinumBalance 0x35, guest to host: [i32 platinum the guest's player owns][i32 what it has paid on this account][i32 number of the account, 0: not told yet]
    //                         host to guest: [u8 slot][i32 platinum that player owns], or
    //                                        [i32 number of the guest's account][i32 what it was charged][u8 1: the host has heard all it said] (PlatinumAccount)
    //   CursedRelic 0x36, guest to host: [i32 price] may I buy one for that? 0: I did not buy it after all
    //                     host to guest: [u8 1] buy it now, [u8 0] no
    internal static class PurchaseWire
    {
        private const int BillLength = 9;

        internal static byte[] WriteOwn(int platinum, int paid, int account)
        {
            var data = new byte[12];
            WriteBalance(platinum).CopyTo(data, 0);
            WriteBalance(paid).CopyTo(data, 4);
            WriteBalance(account).CopyTo(data, 8);
            return data;
        }

        internal static int ReadOwn(byte[] data, out int paid, out int account)
        {
            if (data.Length != 12) throw new InvalidDataException($"own platinum in {data.Length} bytes");
            paid = ReadBalance(data, 4);
            account = ReadBalance(data, 8);
            return ReadBalance(data, 0);
        }

        internal static byte[] WriteBill(int account, int charged, bool settled)
        {
            var data = new byte[BillLength];
            WriteBalance(account).CopyTo(data, 0);
            WriteBalance(charged).CopyTo(data, 4);
            data[8] = (byte)(settled ? 1 : 0);
            return data;
        }

        internal static bool IsBill(byte[] data) => data.Length == BillLength;

        internal static int ReadBill(byte[] data, out int charged, out bool settled)
        {
            if (!IsBill(data) || data[8] > 1) throw new InvalidDataException($"a bill in {data.Length} bytes");
            charged = ReadBalance(data, 4);
            settled = data[8] == 1;
            int account = ReadBalance(data, 0);
            if (account == 0) throw new InvalidDataException("a bill without an account");
            return account;
        }

        internal static byte[] WriteWish(int price) => WriteBalance(price);

        internal static int ReadWish(byte[] data)
        {
            if (data.Length != 4) throw new InvalidDataException($"a wish in {data.Length} bytes");
            return ReadBalance(data, 0);
        }

        /// <summary>Host: what a guest still owns. A balance that was sent before the guest heard of a purchase does not know of
        /// its price, and the same platinum would pay twice.</summary>
        internal static int StillOwned(int platinum, int paid, int charged) => (int)Math.Max(0L, platinum - Math.Max(0L, (long)charged - paid));

        private static byte[] WriteBalance(int platinum) => BitConverter.GetBytes(platinum);

        private static int ReadBalance(byte[] data, int at)
        {
            int platinum = BitConverter.ToInt32(data, at);
            if (platinum < 0) throw new InvalidDataException($"platinum balance {platinum}, {data.Length} bytes");
            return platinum;
        }

        internal static byte[] WriteBalanceOf(int slot, int platinum)
        {
            var data = new byte[5];
            data[0] = (byte)slot;
            WriteBalance(platinum).CopyTo(data, 1);
            return data;
        }

        internal static int ReadBalanceOf(byte[] data, int slots, out int slot)
        {
            if (data.Length != 5 || data[0] >= slots) throw new InvalidDataException($"platinum balance in {data.Length} bytes");
            slot = data[0];
            return ReadBalance(data, 1);
        }

        internal static byte[] WriteFlag(bool yes) => new[] { (byte)(yes ? 1 : 0) };

        internal static bool ReadFlag(byte[] data)
        {
            if (data.Length != 1 || data[0] > 1) throw new InvalidDataException($"yes or no in {data.Length} bytes");
            return data[0] == 1;
        }
    }
}
