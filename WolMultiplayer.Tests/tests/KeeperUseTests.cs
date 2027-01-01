// Network/KeeperUse.cs: who uses the wardrobe, the spell book, the mirror, the jukebox and the others that move for it.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class KeeperUseTests
    {
        [Test]
        private static void TheGreetingIsSeenBeforeItOpens()
        {
            var both = new GreetingFirst();
            T.Check(!both.IsDue(100, false), "nobody greeted");
            both.Begins(100);
            T.Check(both.IsDue(100, false) && both.IsDue(100, true), "in the frame of the greeting, also if the one before is still drawn");
            T.Check(both.IsDue(101, false), "not drawn yet");
            T.Check(!both.IsDue(102, true) && !both.IsDue(102, false), "drawn, and that stays so");
            both.Begins(200);
            T.Check(both.IsDue(200 + GreetingFirst.MostFrames - 1, false) && !both.IsDue(200 + GreetingFirst.MostFrames, false), "out of sight it opens all the same");
        }

        [Test]
        private static void OnlyWhatCanBeIsTaken()
        {
            const int Slots = 4;
            void Taken(params byte[] data)
            {
                var use = KeeperUse.Read(data, Slots, out int slot);
                T.Equal(System.BitConverter.ToString(data), System.BitConverter.ToString(use.Write(slot)), "changed on the way");
            }
            void Refused(string what, params byte[] data) => T.Throws<InvalidDataException>(() => KeeperUse.Read(data, Slots, out _), what);
            Taken(3, 0, 0, 0);
            Taken(0, 1, 1, 1);
            Taken(1, 2, 2, 0);
            Taken(1, 3, 3, 0);
            Taken(1, 4, 1, 1);
            Taken(1, 5, 1, 0);
            Taken(1, 6, 1, 1);
            Taken(1, 6, 2, 0);
            Taken(1, 13, 1, 0);
            Refused("cut short", 1, 2, 2);
            Refused("too long", 1, 2, 2, 0, 0);
            Refused("a fifth wizard", 4, 0, 0, 0);
            Refused("an unknown keeper", 1, 14, 1, 0);
            Refused("the mirror opens nothing", 1, 5, 2, 0);
            Refused("the jukebox has no page", 1, 6, 3, 0);
            Refused("a boss only talks", 1, 7, 2, 0);
            Refused("the mirror holds a pose and does not greet", 1, 5, 1, 1);
            Refused("nor does a boss", 1, 13, 1, 1);
            Refused("a wardrobe has no page", 1, 2, 3, 0);
            Refused("an unknown stage", 1, 3, 4, 0);
            Refused("the stand looks the same with its menu", 1, 1, 2, 0);
            Refused("nobody greets", 1, 0, 0, 1);
            Refused("nobody talks", 1, 0, 1, 0);
            Refused("a keeper that nobody uses", 1, 2, 0, 0);
            Refused("an unknown flag", 1, 2, 1, 2);
        }

        [Test]
        private static void TheMirrorAndTheBossesHoldAPose()
        {
            var posing = System.Linq.Enumerable.Where((Keeper[])System.Enum.GetValues(typeof(Keeper)), KeeperUse.Poses);
            T.Equal("Mirror FireBoss EarthBoss IceBoss FinalBoss AirBoss LightningBossA LightningBossB",
                string.Join(" ", System.Linq.Enumerable.Select(posing, k => k.ToString())), "who poses");
        }

        [Test]
        private static void OpenIsTheWardrobeTheBookAndTheJukebox()
        {
            T.Check(new KeeperUse { Keeper = Keeper.Jukebox, Stage = KeeperStage.Open }.IsOpen(Keeper.Jukebox), "the jukebox dances");
            var page = new KeeperUse { Keeper = Keeper.Book, Stage = KeeperStage.Page };
            T.Check(page.IsOpen(Keeper.Book) && !page.IsOpen(Keeper.Wardrobe), "the book at a page is open");
            T.Check(!new KeeperUse { Keeper = Keeper.Wardrobe, Stage = KeeperStage.Talk }.IsOpen(Keeper.Wardrobe), "a talk opens nothing");
            T.Check(!page.SameAs(new KeeperUse { Keeper = Keeper.Book, Stage = KeeperStage.Open }) && page.SameAs(page), "a page is news");
        }
    }
}
