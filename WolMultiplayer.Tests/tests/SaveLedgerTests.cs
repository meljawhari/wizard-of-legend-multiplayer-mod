using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class SaveLedgerTests
    {
        private static Dictionary<string, string> Save(string entries) =>
            entries.Split(' ').Where(e => e != "").ToDictionary(e => e.Split('=')[0], e => e.Split('=')[1]);

        private static string Judge(string before, string after)
        {
            var deeds = new SaveLedgerRules.Deeds { Deaths = 1, Falls = 2, Gifts = 1 };
            deeds.Arcana.Add("Mine");
            deeds.Relics.Add("Crown");
            return string.Join("; ", SaveLedgerRules.Wrong(Save(before), Save(after), deeds).ToArray());
        }

        [Test]
        private static void WhatARunMayChange()
        {
            T.Equal("", Judge("platinum=10 playTime=5 own.wizard=a friend.1=x stat.Gold=3",
                "platinum=12 playTime=9 own.wizard=b friend.1=x stat.Gold=3 own.runs=one arcana.Mine=1 signature.Mine=1 relic.Crown=1 "
                + "stat.Death=1 stat.Fall=2 stat.Painting=2 enemy.Ghoul=7 outfit.Pride=1 lastBoss=1 tutorialCleared=1"), "own deeds and the group's");
            var buyer = new SaveLedgerRules.Deeds { Paid = 20 };
            T.Equal(0, SaveLedgerRules.Wrong(Save("platinum=50"), Save("platinum=30"), buyer).Count, "paid 20");
            T.Equal(1, SaveLedgerRules.Wrong(Save("platinum=50"), Save("platinum=29"), buyer).Count, "21 are gone, 20 were paid");
            T.Equal("", Judge("", "arcana.Given=1 signature.Given=1"), "a gift counts once");
        }

        [Test]
        private static void WhatNoSessionMayChange()
        {
            foreach (var (before, after) in new[]
            {
                ("friend.1=x", "friend.1=y"), ("", "friend.loadouts=z"), ("", "npc.Banker=1"), ("", "arcanaUses.Mine=4"), ("", "elementUses.Fire=4"),
                ("", "stat.Death=2"), ("", "stat.Fall=3"), ("", "stat.Gold=1"), ("", "relic.Mask=1"), ("", "choice.BgmTrack=2"), ("", "neverHeardOf=1"),
                ("platinum=10", "platinum=9"), ("arcana.Mine=1", ""), ("signature.Mine=1", ""), ("tutorialCleared=1", ""), ("enemy.Ghoul=5", "enemy.Ghoul=4"),
                ("outfit.Hope=1", ""), ("lastBoss=1", ""), ("", "arcana.One=1 arcana.Two=1"),
            })
                T.Check(Judge(before, after) != "", $"{before} to {after} must be found");
            T.Equal("npc.Banker went from nothing to 1", Judge("", "npc.Banker=1"), "the text");
        }
    }
}
