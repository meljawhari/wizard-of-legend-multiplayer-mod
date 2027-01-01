using System.IO;

namespace WolMultiplayer.Network
{
    // What somebody can say yes to for the whole party.
    internal enum RunChoice : byte
    {
        None = 0, BossRush = 1, HardMode = 2, RandomBuild = 3,
        IceFirst = 4, EarthFirst = 5, FireFirst = 6, AirFirst = 7, LightningFirst = 8, // in the order of the old wizard's questions
        Gold = 9, Loop = 10, Tutorial = 11
    }

    internal enum RunAnswer : byte
    {
        State = 0,  // nobody has just asked; Slot and Choice mean nothing
        Done = 1,   // it has happened, and who asked pays now
        Taken = 2, Closed = 3, Busy = 4, // refused, and everybody sees it: already done, not in the host's game, not now
        Agreed = 5, // the run starts over once the host's dialogue is closed; until then nobody may walk
        Short = 6,  // refused as above: the one who asked cannot pay
        Roll = 7    // to this slot alone: it lost the connection before its random build was rolled, and rolls it now
    }

    internal sealed class RunChoiceNews
    {
        public RunAnswer Answer;
        public RunChoice Choice;
        public byte Slot;
        public byte Taken; // RunChoices.Flag of everything that is in force now
    }

    // HubChoice 0x40. Uses no Unity type.
    //   guest to host: [u8 choice] my wizard said yes, or [u8 0][string relic] what the random build gave it
    //   host to guest: [u8 answer][u8 choice][u8 slot][u8 taken]
    internal static class RunChoiceWire
    {
        private const int MaxName = 64; // bytes
        private const int MaxSlot = 3;

        internal static byte[] WriteYes(RunChoice choice) => new[] { (byte)choice };

        internal static byte[] WriteRelic(string relic)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)RunChoice.None);
                w.Write(relic);
                return ms.ToArray();
            }
        }

        // None: it is about the random build, and relic has a value.
        internal static RunChoice ReadGuest(byte[] data, out string relic)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var choice = (RunChoice)r.ReadByte();
                relic = choice == RunChoice.None ? WireRead.Name(r, MaxName) : "";
                if (choice > RunChoice.Tutorial || ms.Position != ms.Length || (choice == RunChoice.None && relic.Length == 0))
                    throw new InvalidDataException($"choice {choice} in {data.Length} bytes");
                return choice;
            }
        }

        internal static byte[] Write(RunChoiceNews news) => new[] { (byte)news.Answer, (byte)news.Choice, news.Slot, news.Taken };

        internal static RunChoiceNews Read(byte[] data)
        {
            if (data.Length != 4 || data[0] > (byte)RunAnswer.Roll || data[1] > (byte)RunChoice.Tutorial || data[2] > MaxSlot || data[3] > RunChoices.All
                || (data[0] == (byte)RunAnswer.State) != (data[1] == (byte)RunChoice.None)
                || (data[0] == (byte)RunAnswer.Roll && data[1] != (byte)RunChoice.RandomBuild))
                throw new InvalidDataException($"news of a choice in {data.Length} bytes");
            return new RunChoiceNews { Answer = (RunAnswer)data[0], Choice = (RunChoice)data[1], Slot = data[2], Taken = data[3] };
        }
    }

    // The rules, without the game.
    internal static class RunChoices
    {
        internal const byte All = 63;

        // The slowest guest gives up building its floor after 90 s (GuestFloor).
        internal const float RelicLimitSec = 100f;

        /// <summary>Host: does the relic of a guest's random build still come? Until then nothing is said of that wizard's relics,
        /// so one that is refused or never comes must not be waited for.</summary>
        internal static bool RelicComes(float sinceRoll, bool refused) => !refused && sinceRoll < RelicLimitSec;

        // The old wizard names one area, so his five answers are one choice. The way to the tutorial is never used up.
        internal static byte Flag(RunChoice choice)
        {
            switch (choice)
            {
                case RunChoice.BossRush: return 1;
                case RunChoice.HardMode: return 2;
                case RunChoice.RandomBuild: return 4;
                case RunChoice.Gold: return 16;
                case RunChoice.Loop: return 32;
                case RunChoice.None:
                case RunChoice.Tutorial: return 0;
                default: return 8;
            }
        }

        internal static bool Has(byte taken, RunChoice choice) => (taken & Flag(choice)) != 0;

        /// <summary>The first area, as the game names its scene; null if the choice is another one.</summary>
        internal static string? Area(RunChoice choice)
        {
            switch (choice)
            {
                case RunChoice.IceFirst: return "Ice";
                case RunChoice.EarthFirst: return "Earth";
                case RunChoice.FireFirst: return "Fire";
                case RunChoice.AirFirst: return "Air";
                case RunChoice.LightningFirst: return "Lightning";
                default: return null;
            }
        }

        /// <summary>The host's answer. open: there is somebody in the host's game who offers it; near: the wizard stands there;
        /// pays: its player owns the price.</summary>
        internal static RunAnswer Decide(byte taken, RunChoice choice, bool open, bool near, bool busy, bool pays) =>
            busy ? RunAnswer.Busy : Has(taken, choice) ? RunAnswer.Taken : !open ? RunAnswer.Closed : !near ? RunAnswer.Busy : pays ? RunAnswer.Done : RunAnswer.Short;

        /// <summary>GameController.LoadLevel makes a new start when it goes to this scene: nothing that was bought holds any longer.</summary>
        internal static bool NewStart(string to, string from) =>
            to == "TitleScreen" || to == "InitialLoad" || to == "Tutorial" || to == "PlayerRoomTutorial" || to == "Epilogue"
            || (to == "PlayerRoom" && from != "Hub");

        /// <summary>
        /// A guest stands in this scene and has missed a new start of the host, because a newer scene came before it could load.
        /// Going there directly it would keep its old wizards, with all of their last run. At the title screen it has none.
        /// </summary>
        internal static bool OverTitle(string to, string at) => at != "TitleScreen" && at != "InitialLoad" && !NewStart(to, at);

        /// <summary>The line on the screens of the others, or for the one who was refused.</summary>
        internal static string Text(RunChoiceNews news, string name)
        {
            if (news.Answer == RunAnswer.Roll) return "Here is your random build.";
            string keep = news.Choice == RunChoice.Tutorial ? "" : " You keep your gems.";
            switch (news.Answer)
            {
                case RunAnswer.Taken: return "Somebody was faster." + keep;
                case RunAnswer.Closed: return "The host has not unlocked this." + keep;
                case RunAnswer.Busy: return "That does not work right now." + keep;
                case RunAnswer.Short: return "You do not have enough gems.";
            }
            switch (news.Choice)
            {
                case RunChoice.BossRush: return name + " has opened the boss rush";
                case RunChoice.HardMode: return name + " has made the run harder";
                case RunChoice.RandomBuild: return name + " has ordered random builds for everybody";
                case RunChoice.Gold: return name + " has traded gems for the party's gold";
                case RunChoice.Loop: return name + " starts the run over";
                case RunChoice.Tutorial: return name + " takes everybody to the tutorial";
                default: return $"{name} has chosen where the run begins: {Area(news.Choice)}";
            }
        }
    }
}
