using System.IO;

namespace WolMultiplayer.Network
{
    // Who moves for whoever uses them: what stands in the own room, and the bosses at the ending.
    internal enum Keeper : byte
    {
        None, Loadout, Wardrobe, Book, Chest, Mirror, Jukebox,
        FireBoss, EarthBoss, IceBoss, FinalBoss, AirBoss, LightningBossA, LightningBossB,
    }

    internal enum KeeperStage : byte { Free, Talk, Open, Page } // Open: the jukebox dances. Page: the spell book lies open at an element

    // KeeperUse 0x5E, both ways, reliable, when it changes: which of them the player of this wizard uses, and how far.
    //   [u8 slot][u8 keeper][u8 stage][u8 1: it has just been spoken to and greets]
    // Uses no Unity type.
    internal struct KeeperUse
    {
        private const int Length = 4;

        public Keeper Keeper;
        public KeeperStage Stage;
        public bool Greets;

        internal bool IsOpen(Keeper keeper) => Keeper == keeper && Stage >= KeeperStage.Open;

        internal bool SameAs(KeeperUse other) => Keeper == other.Keeper && Stage == other.Stage;

        internal byte[] Write(int slot) => new[] { (byte)slot, (byte)Keeper, (byte)Stage, (byte)(Greets ? 1 : 0) };

        // Throws on what cannot be.
        internal static KeeperUse Read(byte[] data, int slots, out int slot)
        {
            if (data.Length != Length) throw new InvalidDataException($"keeper use of {data.Length} bytes");
            slot = data[0];
            var use = new KeeperUse { Keeper = (Keeper)data[1], Stage = (KeeperStage)data[2], Greets = data[3] == 1 };
            if (slot >= slots || data[3] > 1 || use.Keeper > Keeper.LightningBossB || use.Stage > Furthest(use.Keeper)
                || (use.Keeper == Keeper.None) != (use.Stage == KeeperStage.Free) || (use.Greets && !HasGreeting(use.Keeper)))
                throw new InvalidDataException($"keeper use: slot {slot}, {use.Keeper}, stage {use.Stage}, greets {data[3]}");
            return use;
        }

        // A movement at the first word. The mirror and the bosses hold a pose as long as the talk lasts instead.
        private static bool HasGreeting(Keeper keeper) => keeper != Keeper.None && !Poses(keeper);

        internal static bool Poses(Keeper keeper) => keeper == Keeper.Mirror || keeper >= Keeper.FireBoss;

        // The loadout stand and the chest look the same with their menu open.
        private static KeeperStage Furthest(Keeper keeper) =>
            keeper == Keeper.Book ? KeeperStage.Page : keeper == Keeper.Wardrobe || keeper == Keeper.Jukebox ? KeeperStage.Open : KeeperStage.Talk;
    }
}
