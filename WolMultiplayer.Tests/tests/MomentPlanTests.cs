using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class MomentPlanTests
    {
        private static readonly MomentForm[] Forms = { MomentForm.Coop, MomentForm.Fight, MomentForm.Versus };

        private static string Text(MomentPlan plan) => MomentPlan.Write(plan.Seed, plan.Form, plan.All);

        [Test]
        private static void ASeedGivesTheSameListAndAnotherOneAnother()
        {
            foreach (var form in Forms)
            {
                T.Equal(Text(MomentPlan.Make(7, 3, form)), Text(MomentPlan.Make(7, 3, form)), "the same seed");
                T.Equal(200, Enumerable.Range(0, 200).Select(seed => Text(MomentPlan.Make(seed, 3, form, 1))).Distinct().Count(), "200 seeds");
            }
        }

        [Test]
        private static void EveryBlowOfTheRefusedListMeetsACast()
        {
            var plan = MomentPlan.MakeRefused(5, 3);
            T.Equal(Text(plan), Text(MomentPlan.MakeRefused(5, 3)), "the same seed");
            T.Equal(Text(plan), Text(MomentPlan.Read(Text(plan))), "read as written");
            int casts = 0;
            foreach (var stretch in plan.All)
            {
                foreach (var arms in stretch.Arms)
                    for (int b = 0; b < MomentPlan.Buttons; b++) T.Equal(b >= MomentPlan.FirstArcana, arms[b] >= MomentPlan.Numbers, "arcana that work step by step");
                foreach (var blow in stretch.Deeds.Where(d => d.Kind == DeedKind.Blow))
                    casts += stretch.Deeds.Count(d => d.Wizard == blow.Wizard && d.Wizard > 0 && d.Finger(stretch.SignatureButton(d.Wizard)) >= MomentPlan.FirstArcana && blow.At - d.At >= MomentPlan.LeastHeldMs && blow.At - d.At <= MomentPlan.MostHeldMs);
                T.Equal(stretch.Deeds.Count / 2, stretch.Deeds.Where(d => d.Kind != DeedKind.Blow).Select(d => d.Wizard * 10 + d.Finger(stretch.SignatureButton(d.Wizard))!.Value).Distinct().Count(), "no button twice");
            }
            T.Equal(6 * MomentPlan.Stretches, casts, "one each");
        }

        // A finding names its seed. If this fails, the list of every seed noted so far is another one now: only on purpose.
        // Last on 2026-12-28 (BOTFIX5R): a pause is anybody's, not the host's only, and what comes close after it is that wizard's too.
        [Test]
        private static void TheListOfASeedStaysWhatItWas()
        {
            uint hash = 2166136261;
            foreach (char c in Text(MomentPlan.Make(1, 3, MomentForm.Coop))) hash = unchecked((hash ^ c) * 16777619);
            T.Equal(3045930461u, hash, "seed 1");
        }

        [Test]
        private static void AListIsReadAsItWasWritten()
        {
            foreach (var form in Forms)
            {
                var plan = MomentPlan.Make(3, 3, form);
                string text = Text(plan);
                T.Equal(text, Text(MomentPlan.Read("# a remark\r\n\n" + text.Replace("\n", "\r\n"))), "read again");
                T.Equal(plan.All[4].Write(), MomentPlan.Read(plan.All[4].Write(';')).All[0].Write(), "one stretch in one line");
                T.Check(text.IndexOf('|') < 0, "the orders are parted by it");
            }
            foreach (string wrong in new[] { "do 1 0 Tap 0 5", "stretch 1\ndo 1 0 Tap 0 5", "stretch 1\narms 0 1 2 3", "stretch 1\nsomething", "stretch x" })
                T.Throws<Exception>(() => MomentPlan.Read(wrong), wrong);
        }

        [Test]
        private static void HalfOfTheDeedsComeCloseToAnother()
        {
            foreach (var form in Forms)
            {
                int near = 0, all = 0, otherWizard = 0;
                foreach (var stretch in Enumerable.Range(1, 20).SelectMany(seed => MomentPlan.Make(seed, 3, form).All))
                {
                    var deeds = stretch.Deeds;
                    all += deeds.Count;
                    foreach (var deed in deeds)
                    {
                        var others = deeds.Where(o => o != deed && new[] { o.At, o.End }.Any(t => deed.At - t >= 0 && deed.At - t <= MomentPlan.NearMs)).ToList();
                        if (others.Count > 0) near++;
                        if (others.Any(o => o.Wizard != deed.Wizard)) otherWizard++;
                    }
                }
                T.Check(near >= all * 4 / 10 && near <= all * 8 / 10, $"{form}: {near} of {all}");
                T.Check(otherWizard >= all / 7, $"{form}: {otherWizard} of {all} near one of another wizard");
                T.Check(all / (20 * MomentPlan.Stretches) >= 12, $"{form}: {all} deeds");
            }
        }

        [Test]
        private static void EveryListCanBePlayed()
        {
            foreach (var form in Forms)
            {
                var kinds = new HashSet<DeedKind>();
                foreach (var stretch in Enumerable.Range(1, 60).SelectMany(seed => MomentPlan.Make(seed, 3, form).All))
                {
                    T.Equal(3, stretch.Arms.Count, "arms");
                    T.Equal(form == MomentForm.Fight, stretch.Foes.Count > 0, "foes");
                    foreach (var d in stretch.Deeds)
                    {
                        kinds.Add(d.Kind);
                        T.Check(d.At >= 0 && d.For >= 0 && d.End <= MomentPlan.StretchMs, "all is let go of before the quiet point");
                        T.Check(d.Kind != DeedKind.Tap && d.Kind != DeedKind.Hold || d.What != MomentPlan.DashButton && d.What >= 0 && d.What < MomentPlan.Buttons, "a button");
                    }
                    foreach (var one in stretch.Deeds.GroupBy(d => new { d.Wizard, Finger = d.Finger(stretch.SignatureButton(d.Wizard)) }).Where(g => g.Key.Finger != null))
                    {
                        var row = one.OrderBy(d => d.At).ToList();
                        for (int i = 1; i < row.Count; i++) T.Check(row[i].At - row[i - 1].End >= MomentPlan.GapMs, "one finger, one button");
                    }
                    var fallen = stretch.Deeds.Where(d => d.Kind == DeedKind.Death).Select(d => d.Wizard).ToList();
                    T.Check(fallen.Count == fallen.Distinct().Count() && fallen.Count <= (form == MomentForm.Versus ? 1 : 2), "somebody stands, in versus two");
                }
                int missing = Enum.GetValues(typeof(DeedKind)).Length - kinds.Count;
                T.Equal(form == MomentForm.Versus ? 2 : 0, missing, $"{form}: kinds that never come"); // no pause and nothing to pick up in versus
            }
        }

        [Test]
        private static void NoPressIsLostInALongFrame()
        {
            foreach (int frame in new[] { 7, 16, 33, 120, 700 })
                foreach (var stretch in MomentPlan.Make(5, 3, MomentForm.Coop).All)
                    for (int w = 0; w < 3; w++)
                    {
                        var hands = new MomentHands(stretch, w);
                        int pressed = 0, released = 0;
                        for (int ms = 0; ms < 60000 && !(ms > MomentPlan.StretchMs && hands.AtRest); ms += frame)
                        {
                            hands.Step(ms);
                            pressed += hands.Pressed.Count;
                            released += hands.Released.Count;
                            T.Check(!hands.Pressed.Overlaps(hands.Released) && hands.Pressed.IsSubsetOf(hands.Held), "down or up");
                        }
                        int wanted = stretch.Deeds.Count(d => d.Wizard == w && d.Finger(stretch.SignatureButton(w)) >= 0);
                        T.Check(hands.AtRest, "all is let go of");
                        T.Equal(wanted, pressed, $"presses with {frame} ms a frame");
                        T.Equal(wanted, released, "releases");
                    }
        }

        private static MomentStretch Shorten(MomentStretch from, Func<MomentStretch, bool> fault, out int tried)
        {
            var search = new MomentShortener(from);
            while (search.Next() is MomentStretch one) search.Say(fault(one));
            tried = search.Tried;
            return search.Best;
        }

        // A made-up fault: a blow on a wizard within 300 ms after its dash, while another one holds a button.
        [Test]
        private static void AListIsShortenedToWhatTheFaultNeeds()
        {
            bool Fault(MomentStretch s) => s.Deeds.Any(blow => blow.Kind == DeedKind.Blow
                && s.Deeds.Any(dash => dash.Kind == DeedKind.Dash && dash.Wizard == blow.Wizard && blow.At - dash.At >= 0 && blow.At - dash.At <= 300)
                && s.Deeds.Any(hold => hold.Kind == DeedKind.Hold && hold.Wizard != blow.Wizard && hold.At <= blow.At && hold.End >= blow.At));
            var failing = Enumerable.Range(1, 40).SelectMany(seed => MomentPlan.Make(seed, 3, MomentForm.Coop).All).Where(Fault).ToList();
            T.Check(failing.Count >= 5, $"{failing.Count} stretches with the fault");
            int most = 0, sum = 0;
            foreach (var stretch in failing)
            {
                var best = Shorten(stretch, Fault, out int tried);
                T.Check(Fault(best), "it still fails");
                T.Equal(3, best.Deeds.Count, "a dash, a blow and a hold");
                T.Equal(MomentPlan.FirstMs, best.Deeds[0].At, "begins at once");
                most = Math.Max(most, tried);
                sum += tried;
            }
            T.Check(most <= 60 && sum / failing.Count <= 30, $"{most} tries at the most, {sum / failing.Count} on average");
            var alone = Shorten(failing[0], s => s.Deeds.Any(d => d.Kind == DeedKind.Blow), out int few);
            T.Equal(1, alone.Deeds.Count, "one deed is enough");
            T.Check(few <= 12, $"halving is quick: {few}");
            T.Equal(failing[0].Deeds.Count, Shorten(failing[0], s => false, out _).Deeds.Count, "nothing shorter fails");
        }

        [Test]
        private static void ThreeOfFiveIsAFault()
        {
            T.Equal((bool?)true, MomentShortener.Fails(3, 3), "3 of 3");
            T.Equal((bool?)true, MomentShortener.Fails(3, 5), "3 of 5");
            T.Equal((bool?)false, MomentShortener.Fails(0, 3), "0 of 3");
            T.Equal((bool?)false, MomentShortener.Fails(2, 5), "2 of 5");
            foreach (var open in new[] { new[] { 0, 0 }, new[] { 2, 2 }, new[] { 2, 4 }, new[] { 0, 2 } })
                T.Equal((bool?)null, MomentShortener.Fails(open[0], open[1]), $"{open[0]} of {open[1]} says nothing yet");
        }

        [Test]
        private static void WhatEndsByItselfIsNoFaultAndWhatHappenedStays()
        {
            var first = new[] { "R2 w1 Shard: 2 on guest 1, 1 on the host", "R2 w0 Ward: 1 on guest 2, 0 on the host", "R3 blow of 12 on w1 not on guest 1",
                "R2 made after the word on guest 1: Meteor", "R1 w1 was stunned on guest 1, never on the host" };
            var second = new[] { "R2 w1 Shard: 3 on guest 1, 1 on the host", "R2 exception on the host: NullReference" };
            var lasting = MomentVerdict.Lasting(first, second);
            T.Equal(string.Join("/", new[] { first[0], first[2], first[3], first[4], second[1] }), string.Join("/", lasting), "without the ward");
            T.Check(MomentVerdict.SameFault(new[] { first[2] }, new[] { "R3 blow of 7 on w1 not on guest 1" }), "another number");
            T.Check(!MomentVerdict.SameFault(new[] { first[2] }, new[] { "R3 blow of 12 on w1 not on guest 2", "R3 blow of 12 on w2 not on guest 1" }), "another wizard or screen");
        }
    }
}
