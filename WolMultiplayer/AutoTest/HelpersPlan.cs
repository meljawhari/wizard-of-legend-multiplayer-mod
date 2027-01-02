#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // The steps of helpers-*, in the order in which they are played, and which part plays them. Uses no Unity type: unit tests.
    internal static class HelpersPlan
    {
        internal const string AtNameless = "sentry-at-nameless";
        internal const string AtGone = "at-gone"; // a target without a name that is on the host's screen only
        internal const int Parts = 5;
        internal const string BigMinion = "UseChaosMinion", Fire = "UseFireMinion", Bolt = "UseLightningMinion", Water = "UseWaterMinion", Wind = "UseWindMinion", Last = "last", LateShot = "late-shot", Ward = "UseChaosWard", Falcon = "UseWindFalcon";
        internal const string Flame = "UseFlameSeekers", Ice = "SummonIceSeekers", Strong = "strong", Thunder = "UseThunderSeekers", EarthMinion = "UseEarthMinion";
        internal const string Slain = "killed", LastEnemy = "last-enemy", Volleys = "shots", ByArcana = "arcana", ByRelic = "relic", SetsDown = "set-down", Pushed = "pushed", LateWord = "late-word", SetsOff = "sets-off", CutShort = "cut-short", Unheard = "unheard", NotYetNamed = "not-yet-named", Pace = "pace", Floor = "familiars-next-floor";
        internal const string Ends = "ends"; // HelperEndsStep.cs
        internal const string Bursts = "bursts"; // BurstStep.cs
        internal const string OnlyHostHunts = "hunts-only-host", OnlyGuestHunts = "hunts-only-guest";
        internal const string Cactus = "UsePlantBarrage", Orbitals = "UseVortexOrbital", Breath = "UseDragonBreath"; // set down like the others, but these steps came later

        internal sealed class Row
        {
            internal string Name = "", Kind = "", Id = "";
            internal int Slot, Sec; // about so long, to share the rows out
            internal bool Falls, Versus, Nameless, Unnamed; // Unnamed: of unheard, over before any message has told of the minion at all
        }

        /// <summary>The name of a step, for the table and for the step itself. The step had a rule of its own that did not know the steps pace-*: none was ever played (helpers-1 2026-12-29_20-35-49).</summary>
        internal static string Named(string kind, string id, string owner, bool falls = false) => $"{(falls ? LastEnemy : kind == ByArcana || kind == ByRelic ? "helper" : kind)}-{id}-{owner}";

        /// <summary>All of them.</summary>
        /// <param name="arcana">With more than two wizards one of each kind.</param>
        /// <param name="nameOf">Of a slot.</param>
        internal static List<Row> Rows(IList<string> arcana, IList<string> relics, IList<string> setDowns, int guests, Func<int, string> nameOf)
        {
            var rows = new List<Row>();
            void Add(string kind, string id, int slot, int sec, bool falls = false) => rows.Add(new Row
            {
                Name = Named(kind, id, nameOf(slot), falls), Kind = kind, Id = id, Slot = slot, Sec = sec, Falls = falls,
            });
            void Rest(int slot)
            {
                Add(Volleys, BigMinion, slot, 18);
                Add(Volleys, Ward, slot, 15);
                Add(Volleys, Falcon, slot, 5);
                Add(Strong, Flame, slot, 11);
                Add(Strong, Ice, slot, 11);
                Add(Last, Fire, slot, 10);
                Add(Last, Bolt, slot, 25);
                Add(Last, Water, slot, 13);
            }
            if (guests == 1)
            {
                foreach (int slot in new[] { 0, 1 })
                {
                    foreach (string id in arcana) Add(ByArcana, id, slot, 12);
                    foreach (string id in relics) Add(ByRelic, id, slot, 12);
                    Add(ByRelic, relics[0], slot, 10, falls: true);
                    if (arcana.Contains(Thunder)) Add(Strong, Thunder, slot, 11);
                    if (arcana.Contains(Thunder)) Add(Slain, Thunder, slot, 5);
                    Rest(slot);
                    foreach (string id in new[] { Bolt, Water, Fire, Wind }) Add(Pushed, id, slot, 15);
                    Add(CutShort, Wind, slot, 12);
                }
                foreach (bool versus in new[] { false, true })
                    foreach (string id in setDowns.Where(id => id != Cactus && id != Orbitals && id != Breath))
                        rows.Add(new Row { Name = $"{SetsDown}-{id}-{(versus ? "versus" : "co-op")}", Kind = SetsDown, Id = id, Slot = 1, Sec = 2, Versus = versus });
                foreach (bool versus in new[] { false, true })
                    rows.Add(new Row { Name = $"{AtNameless}-{(versus ? "versus" : "co-op")}", Kind = AtNameless, Slot = 1, Sec = 8, Versus = versus });
                Add(LateShot, Bolt, 1, 25);
                Add(LateShot, Water, 1, 13);
                Add(LateShot, Wind, 1, 13);
                rows.Add(new Row { Name = Named(LateShot, Wind, nameOf(1)) + "-versus", Kind = LateShot, Id = Wind, Slot = 1, Sec = 13, Versus = true });
                foreach (int slot in new[] { 0, 1 }) Add(Pace, Flame, slot, 11);
                foreach (bool versus in new[] { false, true })
                    foreach (string kind in new[] { OnlyHostHunts, OnlyGuestHunts })
                        rows.Add(new Row { Name = $"{kind}-{(versus ? "versus" : "co-op")}", Kind = kind, Id = Flame, Slot = 1, Sec = 10, Versus = versus });
                foreach (bool versus in new[] { false, true })
                    foreach (string id in new[] { Water, Fire })
                        rows.Add(new Row { Name = $"{LateWord}-{id}-{(versus ? "versus" : "co-op")}", Kind = LateWord, Id = id, Slot = 1, Sec = 12, Versus = versus });
                // At the end, so that no other step changes its part. Orbitals circle for 3 s first.
                foreach (string id in setDowns.Where(id => id == Cactus || id == Orbitals))
                    foreach (bool versus in new[] { false, true })
                        rows.Add(new Row { Name = $"{SetsDown}-{id}-{(versus ? "versus" : "co-op")}", Kind = SetsDown, Id = id, Slot = 1, Sec = id == Orbitals ? 6 : 2, Versus = versus });
                foreach (bool versus in new[] { false, true })
                    foreach (string id in new[] { Wind, BigMinion })
                        foreach (int slot in new[] { 0, 1 })
                            rows.Add(new Row { Name = Named(Unheard, id, nameOf(slot)) + (versus ? "-versus" : ""), Kind = Unheard, Id = id, Slot = slot, Sec = 7, Versus = versus });
                foreach (int slot in new[] { 0, 1 })
                {
                    AddNameless(ByRelic, relics[0], slot, false);
                    AddNameless(ByArcana, Fire, slot, false);
                }
                AddNameless(ByRelic, relics[0], 1, true);
                foreach (bool versus in new[] { false, true })
                {
                    AddUnnamed(BigMinion, 1, versus);
                    AddUnnamed(Wind, 0, versus);
                }

                void AddUnnamed(string id, int slot, bool versus) => rows.Add(new Row
                {
                    Name = Named(NotYetNamed, id, nameOf(slot)) + (versus ? "-versus" : ""), Kind = Unheard, Id = id, Slot = slot, Sec = 7, Versus = versus, Unnamed = true,
                });
                foreach (bool versus in new[] { false, true })
                    foreach (string id in new[] { EarthMinion, Wind })
                        foreach (int slot in new[] { 0, 1 })
                            rows.Add(new Row { Name = Named(Ends, id, nameOf(slot)) + (versus ? "-versus" : ""), Kind = Ends, Id = id, Slot = slot, Sec = 9, Versus = versus });
                // The host's wizard calls it: a guest's own minion walks by itself before it has its number, and never begins with an attack.
                foreach (bool versus in new[] { false, true })
                    rows.Add(new Row { Name = $"{SetsOff}-{Fire}-{(versus ? "versus" : "co-op")}", Kind = SetsOff, Id = Fire, Slot = 0, Sec = 10, Versus = versus });
                // As the cactus: at the end, so that no other step changes its part.
                foreach (string id in setDowns.Where(id => id == Breath))
                    foreach (bool versus in new[] { false, true })
                        rows.Add(new Row { Name = $"{SetsDown}-{id}-{(versus ? "versus" : "co-op")}", Kind = SetsDown, Id = id, Slot = 1, Sec = 2, Versus = versus });
                foreach (bool versus in new[] { false, true })
                    foreach (string id in new[] { Water, Fire })
                        foreach (int slot in new[] { 0, 1 })
                            if (id == Water || slot == (versus ? 1 : 0)) rows.Add(new Row { Name = Named(Bursts, id, nameOf(slot)) + (versus ? "-versus" : ""), Kind = Bursts, Id = id, Slot = slot, Sec = 9, Versus = versus });

                void AddNameless(string kind, string id, int slot, bool versus) => rows.Add(new Row
                {
                    Name = $"{AtGone}-{id}-{nameOf(slot)}{(versus ? "-versus" : "")}", Kind = kind, Id = id, Slot = slot, Sec = 12, Versus = versus, Nameless = true,
                });
            }
            else
            {
                foreach (string id in arcana) Add(ByArcana, id, guests, 12);
                Add(ByRelic, relics[0], guests, 12);
                Add(ByRelic, relics[0], guests, 10, falls: true);
                Rest(1);
            }
            rows.Add(new Row { Name = Floor, Kind = Floor, Sec = 10 }); // the last one: it leaves the room
            return rows;
        }

        /// <summary>Those of a part. With more than two wizards the table is short, and each part has all of it: the suite has the first only.</summary>
        internal static List<Row> Of(List<Row> all, int part, int guests)
        {
            if (guests > 1) return all;
            var dealt = StepParts.Deal(all.Select(row => row.Sec).ToArray(), Parts);
            return all.Where((row, i) => dealt[i] == part).ToList();
        }
    }
}
#endif
