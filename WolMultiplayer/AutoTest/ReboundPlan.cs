#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    // The steps of rebound-*, in the order in which they are played, and which part plays them. Uses no Unity type: unit tests.
    internal static class ReboundPlan
    {
        internal const int Parts = 3;
        internal const string PlainMisses = "host-misses-plain";
        internal const string GuestMisses = "guest-misses", HostMisses = "host-misses", LastMisses = "host-misses-last", WordFirst = "word-first", WordPassed = "word-passed", OverFirst = "guest-over-first", EndsEarly = "guest-ends-early", OwnOver = "guest-own-over", TouchAtEnd = "guest-touch-at-its-end", LongFrame = "guest-long-frame", TimeFirst = "guest-time-first", FriendOver = "guest-friend-over";
        internal static bool IsShortened(string who) => who == EndsEarly || who == TouchAtEnd || who == LongFrame;
        internal const string GuestBlocked = "axe-guest-blocked", HostBlocked = "axe-host-blocked", GuestThrow = "axe-guest-throw", HostThrow = "axe-host-throw", Blast = "blast", EndsAside = "ends-aside", LastWall = "over-before-its-wall", GuestWall = "room-guest-wall", HostWall = "room-host-wall";

        internal sealed class Arcana
        {
            internal bool Chain, Immune, Circles, OnlyOver, Short; // Circles: around its wizard. OnlyOver: over at once, so it has only the steps about that. Short: a dart, over in less than half a second
            internal string Id = "";
        }

        internal sealed class Row
        {
            internal string Name = "", Who = "";
            internal int Index; // of the arcana. Behind them the axe, the blast, the boulder and the chaos shot
            internal int Caster;
            internal bool Versus;
            internal int Group; // what stays together in a part
        }

        /// <param name="nameOf">Of a slot.</param>
        internal static List<Row> Rows(IList<Arcana> all, Func<int, string> nameOf)
        {
            var rows = new List<Row>();
            var casters = new[] { 0, 1 };
            foreach (bool versus in new[] { false, true })
            {
                for (int i = 0; i < all.Count; i++)
                    foreach (int caster in casters)
                        foreach (string who in StepsOf(all[i], versus))
                            rows.Add(new Row { Name = $"{who}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(caster)}", Who = who, Index = i, Caster = caster, Versus = versus });
                string mode = versus ? "versus" : "co-op";
                foreach (string who in new[] { GuestBlocked, HostBlocked, GuestThrow, HostThrow })
                    foreach (int caster in casters)
                        rows.Add(new Row { Name = $"{who}-{mode}-{nameOf(caster)}", Who = who, Index = all.Count, Caster = caster, Versus = versus });
                foreach (string who in new[] { Blast, EndsAside })
                    rows.Add(new Row { Name = $"{who}-{mode}-{nameOf(0)}", Who = who, Index = all.Count + 1, Versus = versus });
                foreach (int caster in casters)
                    rows.Add(new Row { Name = $"{LastWall}-{mode}-{nameOf(caster)}", Who = LastWall, Index = all.Count + 2, Caster = caster, Versus = versus });
                foreach (string who in new[] { GuestWall, HostWall })
                    foreach (int caster in casters)
                        rows.Add(new Row { Name = $"{who}-{mode}-{nameOf(caster)}", Who = who, Index = all.Count + 3, Caster = caster, Versus = versus });
            }
            // Dealt last: these came later, and no other step changes its part for them.
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].OnlyOver)
                        foreach (int caster in casters)
                            foreach (string who in new[] { HostMisses, PlainMisses })
                                rows.Add(new Row { Name = $"{who}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(caster)}", Who = who, Index = i, Group = all.Count + 4, Caster = caster, Versus = versus });
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].Short) // the host casts: the own dart keeps its longer wait
                        rows.Add(new Row { Name = $"{EndsEarly}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(0)}", Who = EndsEarly, Index = i, Group = all.Count + 5, Versus = versus });
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].Short) // the guest casts
                        rows.Add(new Row { Name = $"{OwnOver}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(1)}", Who = OwnOver, Index = i, Group = all.Count + 6, Caster = 1, Versus = versus });
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].Short) // the host casts
                        foreach (string who in new[] { TouchAtEnd, LongFrame })
                            rows.Add(new Row { Name = $"{who}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(0)}", Who = who, Index = i, Group = all.Count + 5, Versus = versus });
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].OnlyOver)
                        foreach (int caster in casters)
                            rows.Add(new Row { Name = $"{TimeFirst}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(caster)}", Who = TimeFirst, Index = i, Group = all.Count + 7, Caster = caster, Versus = versus });
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].Short) // the host casts
                        rows.Add(new Row { Name = $"{FriendOver}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(0)}", Who = FriendOver, Index = i, Group = all.Count + 8, Versus = versus });
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].Short)
                        foreach (int caster in casters)
                            rows.Add(new Row { Name = $"{TwoAtOnce}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(caster)}", Who = TwoAtOnce, Index = i, Group = all.Count + 9, Caster = caster, Versus = versus });
            foreach (bool versus in new[] { false, true })
                foreach (int caster in casters)
                    rows.Add(new Row { Name = $"{AxeWordAtOnce}-{(versus ? "versus" : "co-op")}-{nameOf(caster)}", Who = AxeWordAtOnce, Index = all.Count, Group = all.Count + 10, Caster = caster, Versus = versus });
            foreach (bool versus in new[] { false, true })
                for (int i = 0; i < all.Count; i++)
                    if (all[i].Short) // the guest casts: about a friend's dart the host's word is mostly there before that dart touches anybody here
                        rows.Add(new Row { Name = $"{SpringsAside}-{all[i].Id}-{(versus ? "wizard" : "knight")}-{nameOf(1)}", Who = SpringsAside, Index = i, Group = all.Count + 11, Caster = 1, Versus = versus });
            foreach (bool versus in new[] { false, true })
                foreach (string who in new[] { BouncesBeside, OverEarly }) // the host casts
                    rows.Add(new Row { Name = $"{who}-{(versus ? "versus" : "co-op")}-{nameOf(0)}", Who = who, Index = all.Count + 1, Group = all.Count + 12, Versus = versus });
            foreach (var row in rows) if (row.Group == 0) row.Group = row.Index;
            return rows;
        }

        internal const string BouncesBeside = "bounces-beside", OverEarly = "over-early";
        internal static bool IsAtWalls(string who) => who == Blast || who == EndsAside || who == BouncesBeside || who == OverEarly;
        internal const string GoesHome = "goes-home", TwoAtOnce = "two-at-once", AxeWordAtOnce = "axe-word-at-once", SpringsAside = "springs-aside";

        /// <summary>
        /// A dart may make four contacts, with somebody or with a thing. The host's met an icicle and the knight in one physics step, and so made five; the guest's met the icicle, was over with
        /// that as its fourth, and the word of the knight found none (rebound-1 2026-12-31_19-49-16, 111.6 s). Both ended at the same place, and the blow is the host's word anyhow. So the guest's may lack that one
        /// touch: only if the host's made more contacts than it may, the guest's all of its own, and the word of just that touch came.
        /// </summary>
        /// <param name="after">Whom the word named that came once the guest's had had all of its contacts.</param>
        internal static bool MetTwoAtOnce(string host, string guest, string after, int hostMet, int guestMet, int most) =>
            most > 0 && hostMet > most && guestMet == most && after != "" && !after.Contains(",") && host == (guest == "" ? after : guest + "," + after);

        /// <summary>Whether the guest's touched whom the host's touched. A guest's own splinter flies for as long as the host's, but began a little before it. So it can be over
        /// when the host's touches its last one (rebound-2 2026-12-30_08-25-10: 17 ms before its end). That word must have come then.</summary>
        /// <param name="after">Whom the host's word named when the guest's was over.</param>
        internal static bool SameTouches(string host, string guest, string after) =>
            host == guest || after != "" && !after.Contains(",") && host == (guest == "" ? after : guest + "," + after);

        private static IEnumerable<string> StepsOf(Arcana arcana, bool versus)
        {
            if (arcana.OnlyOver) return versus ? new string[0] : new[] { OverFirst }; // and those that Rows adds at the end
            var steps = new List<string> { GuestMisses, HostMisses };
            if (arcana.Circles) steps.Insert(0, LastMisses);
            if (arcana.Chain) steps.Add(WordFirst);
            if (arcana.Chain && arcana.Immune && !versus) steps.Add(WordPassed);
            if (arcana.Circles) steps.Add(GoesHome);
            return steps;
        }

        /// <summary>Those of a part. All steps of one group, with both casters and in both modes, are in the same one: an arcana, but for the later steps of the orb.</summary>
        internal static List<Row> Of(List<Row> all, int part)
        {
            int groups = all.Max(row => row.Group) + 1;
            var dealt = StepParts.Deal(Enumerable.Range(0, groups).Select(g => all.Count(row => row.Group == g)).ToArray(), Parts);
            return all.Where(row => dealt[row.Group] == part).ToList();
        }
    }
}
#endif
