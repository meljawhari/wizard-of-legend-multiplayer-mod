// RunState (LootEvent kinds 10 and 12) and PlayerNotice 0x31.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RunStateTests
    {
        private static RunState Two()
        {
            var state = new RunState { Floor = 40000, Scene = "Fire2", Gold = 125, Debt = 30, LevelGold = 60, TotalGold = 900 };
            state.Wizards.Add(new RunWizard { Slot = 0, MaxHealth = 525 });
            var friend = new RunWizard { Slot = 2, MaxHealth = 400, OutfitUpgraded = true, OutfitAltered = true, OutfitLevel = -0.375f, Served = RunWizard.ByDoctor };
            friend.Arcana[5] = new RunArcana { Id = "ArcanaA", Signature = true, Upgraded = true };
            friend.Stock = new RunArcana { Id = "ArcanaB", Upgraded = true };
            friend.Relics.Add(new RunRelic { Id = "Group", Group = "", Memory = "" });
            friend.Relics.Add(new RunRelic { Id = "Part", Group = "Group", Memory = "0.1" });
            state.Wizards.Add(friend);
            state.Memories.Add(new RunMemory { Slot = 3, Which = 0, Value = 0.2f }); // of the one who joins: not among the wizards
            return state;
        }

        [Test]
        private static void RoundTrip()
        {
            RunState back = RunState.Deserialize(Two().Serialize(), 4);
            T.Equal(40000, (int)back.Floor, "floor");
            T.Equal("Fire2", back.Scene, "scene");
            T.Equal("125 30 60 900", $"{back.Gold} {back.Debt} {back.LevelGold} {back.TotalGold}", "gold");
            T.Equal(2, back.Wizards.Count, "wizards");
            T.Equal(525, (int)back.Wizards[0].MaxHealth, "maximum health");
            T.Equal("", back.Wizards[0].Arcana[0].Id, "no arcana");
            T.Check(back.Memories.Count == 1 && back.Memories[0].Slot == 3 && back.Memories[0].Which == 0 && back.Memories[0].Value == 0.2f, "what an arcana remembers");
            RunWizard friend = back.Wizards[1];
            T.Equal(2, (int)friend.Slot, "slot");
            T.Check(friend.OutfitUpgraded && !back.Wizards[0].OutfitUpgraded, "upgraded outfit");
            T.Check(friend.OutfitAltered && !back.Wizards[0].OutfitAltered, "altered outfit");
            T.Check(friend.OutfitLevel == -0.375f && back.Wizards[0].OutfitLevel == null, "level of the outfit");
            T.Check(friend.Served == RunWizard.ByDoctor && back.Wizards[0].Served == 0, "served by the doctor");
            T.Check(friend.Arcana[5].Id == "ArcanaA" && friend.Arcana[5].Signature && friend.Arcana[5].Upgraded, "arcana");
            T.Check(friend.Stock.Id == "ArcanaB" && !friend.Stock.Signature && friend.Stock.Upgraded, "spare arcana");
            T.Equal(2, friend.Relics.Count, "relics");
            T.Equal("Part Group 0.1", $"{friend.Relics[1].Id} {friend.Relics[1].Group} {friend.Relics[1].Memory}", "part");
        }

        [Test]
        private static void BadStatesAreRefused()
        {
            byte[] good = Two().Serialize();
            for (int cut = 0; cut < good.Length; cut++)
                T.Throws<EndOfStreamException>(() => RunState.Deserialize(good.Take(cut).ToArray(), 4), $"cut to {cut}");
            Refused(good.Concat(new byte[1]).ToArray(), "one byte more");
            T.Throws<InvalidDataException>(() => RunState.Deserialize(good, 2), "slot 2 of 2");
            var kind = (byte[])good.Clone();
            kind[0] = 1;
            Refused(kind, "another kind");

            var state = Two();
            state.Gold = -1;
            Refused(state.Serialize(), "negative gold");
            state = Two();
            state.Wizards.Reverse();
            Refused(state.Serialize(), "slots out of order");
            state = Two();
            state.Wizards[1].Served = (RunWizard.ByDoctor | RunWizard.ByBanker) + 1;
            Refused(state.Serialize(), "served by somebody unknown");
            state = Two();
            state.Scene = new string('x', 65);
            Refused(state.Serialize(), "a long scene name");
            foreach (var memory in new[] { new RunMemory { Slot = 4 }, new RunMemory { Value = -1f }, new RunMemory { Value = float.NaN } })
            {
                state = Two();
                state.Memories.Add(memory);
                Refused(state.Serialize(), $"memory {memory.Value} of slot {memory.Slot}");
            }
            foreach (float level in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                state = Two();
                state.Wizards[1].OutfitLevel = level;
                Refused(state.Serialize(), $"level {level}");
            }
        }

        // Too many must not keep a returning guest from the rest of the run.
        [Test]
        private static void ManyRelics()
        {
            foreach (int count in new[] { 65, 255, 300 })
            {
                var state = Two();
                RunWizard friend = state.Wizards[1];
                while (friend.Relics.Count < count) friend.Relics.Add(new RunRelic { Id = "R" + friend.Relics.Count, Group = "", Memory = "" });
                int kept = Math.Min(count, 255);
                T.Equal(kept, RunState.Deserialize(state.Serialize(), 4).Wizards[1].Relics.Count, $"{count} relics");
                T.Equal(kept, RunState.DeserializeRelics(RunState.SerializeRelics(friend), 4).Relics.Count, $"list of {count} relics");
            }
        }

        private static void Refused(byte[] data, string what) =>
            T.Throws<InvalidDataException>(() => RunState.Deserialize(data, 4), what);

        [Test]
        private static void RelicList()
        {
            byte[] good = RunState.SerializeRelics(Two().Wizards[1]);
            RunWizard back = RunState.DeserializeRelics(good, 4);
            T.Equal(2, (int)back.Slot, "slot");
            T.Equal("Part Group 0.1", $"{back.Relics[1].Id} {back.Relics[1].Group} {back.Relics[1].Memory}", "part");
            for (int cut = 0; cut < good.Length; cut++)
                T.Throws<EndOfStreamException>(() => RunState.DeserializeRelics(good.Take(cut).ToArray(), 4), $"cut to {cut}");
            T.Throws<InvalidDataException>(() => RunState.DeserializeRelics(good.Concat(new byte[1]).ToArray(), 4), "one byte more");
            T.Throws<InvalidDataException>(() => RunState.DeserializeRelics(good, 2), "slot 2 of 2");
            T.Throws<InvalidDataException>(() => RunState.DeserializeRelics(Two().Serialize(), 4), "a RunState");
        }

        [Test]
        private static void GuestsCannotSendThem()
        {
            foreach (bool debug in new[] { true, false })
            {
                T.Check(!MsgPolicy.AllowPayload(MsgType.LootEvent, true, Two().Serialize(), debug), "RunState to the host");
                T.Check(!MsgPolicy.AllowPayload(MsgType.LootEvent, true, RunState.SerializeRelics(Two().Wizards[1]), debug), "relics to the host");
            }
        }

        [Test]
        private static void NoticeRoundTrip()
        {
            foreach (PlayerNews news in Enum.GetValues(typeof(PlayerNews)))
            {
                var back = PlayerNotice.Deserialize(new PlayerNotice { News = news, Slot = 3, Seconds = 300 }.Serialize(), 4);
                T.Check(back.News == news && back.Slot == 3 && back.Seconds == 300, news.ToString());
            }
            T.Throws<InvalidDataException>(() => PlayerNotice.Deserialize(new byte[3], 4), "short");
            T.Throws<InvalidDataException>(() => PlayerNotice.Deserialize(new byte[5], 4), "long");
            T.Throws<InvalidDataException>(() => PlayerNotice.Deserialize(new byte[] { 6, 1, 0, 0 }, 4), "unknown news");
            T.Throws<InvalidDataException>(() => PlayerNotice.Deserialize(new byte[] { 0, 4, 0, 0 }, 4), "slot 4");
        }

        [Test]
        private static void NoticeTexts()
        {
            Text("Robin lost the connection. Their place is kept for 60 seconds.", PlayerNews.LostConnection, 60, "Robin");
            Text("Robin left the game. Their place is kept for 1 second.", PlayerNews.Left, 1, "Robin");
            Text("Robin left the game.", PlayerNews.Left, 0, "Robin");
            Text("Robin is back.", PlayerNews.Returned, 0, "Robin");
            Text("Robin did not come back.", PlayerNews.GivenUp, 0, "Robin");
            Text("Waiting for Robin. Their game is standing still.", PlayerNews.StandsStill, 0, "Robin");
            T.Equal("Robin has paused the game.", PlayerNotice.HasPaused("Robin"), "the host's own pause");
            Text("ABCDEFGHIJKLMNOPQ... is back.", PlayerNews.Returned, 0, "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        }

        private static void Text(string want, PlayerNews news, ushort seconds, string name) =>
            T.Equal(want, new PlayerNotice { News = news, Seconds = seconds }.Text(name), news.ToString());
    }
}
