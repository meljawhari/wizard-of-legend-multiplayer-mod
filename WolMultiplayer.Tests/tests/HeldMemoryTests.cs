// Forgetting.cs, HeldThings.cs, HeldWalk.cs, GrowthMeter.cs, PatchQueue.Tidy
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HeldMemoryTests
    {
        [Test]
        private static void WhatNoLongerCountsIsForgotten()
        {
            // Two hours of enemies, one every second, each of which struck once with a hit that counts for 2 seconds.
            var hits = new Dictionary<string, float>();
            int forgotten = 0, most = 0;
            for (int second = 0; second < 7200; second++)
            {
                hits["enemy" + second] = second + 2f;
                if (second % 10 != 0) continue;
                forgotten += Forgetting.Old(hits, until => until, second - 60f);
                most = System.Math.Max(most, hits.Count);
            }
            T.Check(most <= 63, $"no more than a minute of them stays, not {most}");
            T.Equal(7200, forgotten + hits.Count, "each is forgotten once or still there");
            T.Check(hits.ContainsKey("enemy7199") && hits.ContainsKey("enemy7140"), "none that may count still");
        }

        [Test]
        private static void OneAtTheLimitStays()
        {
            var hits = new Dictionary<int, float> { { 1, 9.9f }, { 2, 10f }, { 3, 11f } };
            T.Equal(1, Forgetting.Old(hits, until => until, 10f), "only what ended before");
            T.Equal("2,3", string.Join(",", hits.Keys.OrderBy(k => k).Select(k => k.ToString()).ToArray()), "the others");
            T.Equal(0, Forgetting.Old(new Dictionary<int, float>(), until => until, 10f), "an empty list");
        }

        // The recorder kept every shot of a run, long after the game had destroyed it.
        [Test]
        private static void WhatTheGameHasDestroyedIsForgotten()
        {
            var shots = new Dictionary<Thing, int>();
            for (int i = 0; i < 10; i++) shots[new Thing { Destroyed = i % 3 != 0 }] = i;
            T.Equal(6, Forgetting.Keys(shots, shot => shot.Destroyed), "those that are gone");
            T.Equal("0,3,6,9", string.Join(",", shots.Values.OrderBy(i => i).Select(i => i.ToString()).ToArray()), "the others stay");
            T.Equal(0, Forgetting.Keys(shots, shot => shot.Destroyed), "once each");
        }

        private class Thing
        {
            public bool Destroyed;
            public object? Holds;
        }

        private struct Pair { public int Number; public Thing What; }

        private static HeldWalk.Kind KindOf(object one) => !(one is Thing thing) ? HeldWalk.Kind.Plain : thing.Destroyed ? HeldWalk.Kind.Dead : HeldWalk.Kind.Live;

        [Test]
        private static void TheOneThatKeepsDestroyedThingsIsNamed()
        {
            var text = new string('x', 1000);
            var enemy = new Thing { Destroyed = true, Holds = text };
            enemy.Holds = new object[] { text, enemy }; // it names itself
            var shot = new Thing { Destroyed = true, Holds = enemy };
            var walk = new HeldWalk(KindOf, 10000);
            walk.From("shots", new Dictionary<int, Pair> { { 1, new Pair { Number = 1, What = shot } } });
            walk.From("again", new List<object> { enemy, new Thing { Holds = new byte[9000] } });
            walk.From("scene", new Thing { Holds = new byte[5000] }, live: true);
            walk.From("scene", new Thing { Holds = null }, live: true);
            walk.From("nothing", null);
            var shares = walk.Shares.ToDictionary(share => share.Root);
            T.Equal("again,scene,shots", string.Join(",", shares.Keys.OrderBy(k => k, System.StringComparer.Ordinal).ToArray()), "the roots");
            T.Equal(2, shares["shots"].Dead, "the shot in a struct in a list, and the enemy behind it");
            T.Equal(2, shares["shots"].DeadTypes["Thing"], "by class");
            T.Check(shares["shots"].Bytes > 2000 && shares["shots"].Bytes < 3000, $"the text counts once: {shares["shots"].Bytes}");
            T.Equal(0, shares["again"].Dead, "what another root holds already is not counted again");
            T.Check(shares["again"].Bytes < 200, "and what stands in the scene is its own: " + shares["again"].Bytes);
            T.Check(shares["scene"].Bytes > 5000 && shares["scene"].Bytes < 5200, "both of one class together: " + shares["scene"].Bytes);
            T.Check(!walk.CutShort, "it came to the end");
        }

        [Test]
        private static void WhatThereIsMoreOfIsNamed()
        {
            HeldWalk.Census After(int shots)
            {
                var walk = new HeldWalk(KindOf, 10000);
                walk.From("shots", Enumerable.Range(0, shots).Select(i => new Thing { Destroyed = true, Holds = new byte[2000] }).ToList());
                walk.From("numbers", new int[100]);
                return walk.Count();
            }
            var before = After(3);
            var now = After(10);
            T.Equal("shots", string.Join(",", HeldWalk.Census.More(before.Roots, now.Roots, 5).Select(line => line.Split(' ')[0]).ToArray()), "the list that grew, and not the other");
            var classes = HeldWalk.Census.More(before.Classes, now.Classes, 5).ToList();
            T.Check(classes[0].StartsWith("System.Byte[] 10 (+7), 13 KB more"), "the class with the most bytes first: " + classes[0]);
            T.Check(classes.Any(line => line.Contains("Thing 10 (+7)")), "and what holds them");
            T.Equal(0, HeldWalk.Census.More(now.Roots, now.Roots, 5).Count(), "nothing against itself");
        }

        [Test]
        private static void TheLookEndsInTime()
        {
            Thing? chain = null;
            for (int i = 0; i < 5000; i++) chain = new Thing { Destroyed = true, Holds = chain };
            var walk = new HeldWalk(KindOf, -1);
            walk.From("chain", chain);
            T.Check(walk.CutShort, "the time was up");
            walk.From("more", new List<int>());
            T.Equal(1, walk.Shares.Count(), "nothing after that");
        }

        [Test]
        private static void GrowthIsAgainstTheSameAreaOneLapBefore()
        {
            var meter = new GrowthMeter();
            T.Check(!meter.Result(out _, out _, out _), "nothing measured");
            string[] areas = { "Ice", "Fire" };
            double minute = 0;
            for (int lap = 1; lap <= 4; lap++)
                for (int i = 0; i < areas.Length; i++)
                {
                    // Fire needs 20 MB more; the first lap reads in 50 that stay; then 1 MB a floor stays, and a floor takes half a minute.
                    int floor = (lap - 1) * 2 + i;
                    meter.Add(lap, areas[i], minute, 100 + 20 * i + (lap > 1 ? 50 : 0) + floor);
                    minute += 0.5;
                    if (lap == 2) T.Check(!meter.Result(out _, out _, out _), "the first lap does not count");
                }
            T.Check(meter.Result(out double perMinute, out double perFloor, out int pairs), "two laps after the first");
            T.Equal(4, pairs, "two areas, laps three and four");
            T.Check(System.Math.Abs(perMinute - 2) < 0.001, $"2 MB a minute, not {perMinute}");
            T.Check(System.Math.Abs(perFloor - 1) < 0.001, $"1 MB a floor, not {perFloor}");
        }

        private static class Sample
        {
            internal static readonly List<int> Numbers = new List<int> { 1, 2 };
            internal static readonly Dictionary<int, List<string>> Nested = new Dictionary<int, List<string>>();
            internal static readonly HashSet<string> Set = new HashSet<string>();
            internal static readonly Queue<int>[] Slots = { new Queue<int>(), new Queue<int>() };
            internal static readonly byte[] Buffer = new byte[5000];
            internal static readonly string Text = "no list";
            internal static List<int>? None = null;
            internal static int Count = 7;
        }

        [Test]
        private static void TheListThatGrowsIsNamed()
        {
            var fields = HeldThings.ListsOf(new[] { typeof(Sample) }).ToList();
            T.Equal("Nested,None,Numbers,Set,Slots", string.Join(",", fields.Select(f => f.Name).OrderBy(n => n, System.StringComparer.Ordinal).ToArray()), "lists only");
            var held = new HeldThings(fields);
            T.Equal(2, held.Look(out string grew), "at first");
            T.Equal("", grew, "nothing grew yet");
            for (int i = 0; i < 30; i++) Sample.Set.Add("s" + i);
            Sample.Nested[1] = new List<string> { "a", "b", "c" };
            Sample.Slots[1].Enqueue(5);
            T.Equal(37, held.Look(out grew), "with the lists in a list");
            T.Equal("Sample.Set 30 (+30), Sample.Nested 4 (+4), Sample.Slots 1 (+1)", grew, "those that grew, most first");
            Sample.Set.Clear();
            held.Look(out grew, 1);
            T.Equal("Sample.Nested 4 (+4)", grew, "one that was emptied is not named");
        }

        private struct Note { public int Slot; }

        // Any look at its things is too much: another thread may be writing.
        private sealed class NotToBeWalked<T> : List<T>, IEnumerable
        {
            IEnumerator IEnumerable.GetEnumerator() => throw new System.InvalidOperationException("Collection was modified");
        }

        private static class OfAnotherThread
        {
            internal static readonly List<Note> Notes = new NotToBeWalked<Note> { new Note(), new Note() };
            internal static readonly List<string> Names = new NotToBeWalked<string> { "a" };
            internal static readonly List<List<int>> Lists = new NotToBeWalked<List<int>> { new List<int> { 1, 2 }, new List<int>(), new List<int>() };
            internal static readonly List<List<int>> Busy = new List<List<int>>();
        }

        [Test]
        private static void AListThatAnotherThreadChangesIsCountedAllTheSame()
        {
            var held = new HeldThings(HeldThings.ListsOf(new[] { typeof(OfAnotherThread) }));
            T.Equal(2 + 1 + 3, held.Look(out _), "the numbers of the lists alone");
            // The real thing: one thread adds and takes away, the other counts.
            bool over = false;
            var other = new System.Threading.Thread(() =>
            {
                while (!System.Threading.Thread.VolatileRead(ref _stop).Equals(1))
                {
                    OfAnotherThread.Busy.Add(new List<int> { 1 });
                    if (OfAnotherThread.Busy.Count > 200) OfAnotherThread.Busy.Clear();
                }
                over = true;
            });
            other.Start();
            try { for (int i = 0; i < 3000; i++) T.Check(held.Look(out _) >= 6, "it counts"); }
            finally
            {
                System.Threading.Thread.VolatileWrite(ref _stop, 1);
                other.Join();
                OfAnotherThread.Busy.Clear();
            }
            T.Check(over, "the other thread went on");
        }

        private static int _stop;

        [Test]
        private static void TheQueueTidiesUpOnTheWayAndAtTheEnd()
        {
            var tidied = new List<int>();
            int ran = 0;
            var queue = new PatchQueue(() => 0) { Tidy = () => tidied.Add(ran) };
            for (int i = 0; i < 18; i++) queue.Add("p" + i, () => ran++);
            while (queue.Left > 0) queue.Run(0); // one a frame
            T.Equal("8,16,18", string.Join(",", tidied.Select(n => n.ToString()).ToArray()), "after so many parts");
        }

        private sealed class Names { public object? It; }
        private sealed class Statics
        {
            internal static readonly Dictionary<object, Names> Rounds = new Dictionary<object, Names>();
            internal static readonly List<object> Fine = new List<object>();
        }

        [Test]
        private static void TheListThatNeverLetsGoIsNamed()
        {
            var gone = new HashSet<object>();
            var held = new HeldThings(HeldThings.ListsOf(new[] { typeof(Statics) }));
            Dictionary<string, int> Look(int more)
            {
                for (int i = 0; i < more; i++) { var one = new object(); gone.Add(one); Statics.Rounds[new object()] = new Names { It = one }; }
                Statics.Fine.Add(new object());
                return held.Gone(gone.Contains);
            }
            var first = Look(200);
            T.Equal(200, first["Statics.Rounds"], "named inside of an object of the mod");
            T.Check(!first.ContainsKey("Statics.Fine"), "nothing in it is gone");
            Statics.Rounds.Clear();
            Statics.Fine.Clear();
        }

        private sealed class Shot { public bool Gone; }
        private sealed class Level
        {
            internal static readonly Dictionary<Shot, int> Owners = new Dictionary<Shot, int>();
        }

        // Five shots a second that end at once (151 by the 30th second, with the first), for two levels, the second of three minutes or more; asked for in each at its 20th second. What the two looks found of each level, "-" if the second never came.
        private static string Levels(Action<GoneSweep> sweeps, System.Func<int, bool> isSwept, int levelSec = 180, System.Func<int, bool>? stands = null)
        {
            Level.Owners.Clear();
            var held = new HeldThings(HeldThings.ListsOf(new[] { typeof(Level) }));
            System.Func<object, bool> isGone = one => one is Shot shot && shot.Gone;
            var sweep = new GoneSweep();
            sweeps(sweep);
            var look = new LaterLook();
            var found = new List<string>();
            float now = 0f;
            for (int level = 0; level < 2; level++)
            {
                Level.Owners.Clear(); // a level load does
                Dictionary<string, List<WeakReference>>? then = null;
                T.Check(look.Frame(1f, true, false) == LaterLook.Due.Nothing, "no look while it loads");
                string of = "-";
                for (int frame = 0; frame < (level == 0 ? levelSec : Math.Max(180, levelSec)) * 20; frame++)
                {
                    now += 0.05f;
                    if (frame % 4 == 0) Level.Owners[new Shot { Gone = true }] = frame;
                    if (frame == 400) look.Want();
                    bool still = stands != null && stands(frame / 20);
                    if (isSwept(level) && !still) sweep.Step(now);
                    var due = look.Frame(0.05f, false, still);
                    if (due == LaterLook.Due.First) then = held.Remember(isGone);
                    else if (due == LaterLook.Due.Again) of = string.Join(";", held.StillThere(then!, isGone).Select(one => $"{one.Key} {one.Value.Key} ({one.Value.Value})").ToArray());
                }
                found.Add(of);
            }
            Level.Owners.Clear();
            return string.Join("|", found.ToArray());
        }

        // soak-versus-4p 2026-12-30_15-26-47: 51 helpers with some 200 objects each, and shots by the hundred beside them. Each has its own limit, so they are counted apart.
        [Test]
        private static void WhatWeighsMuchIsCountedApart()
        {
            Level.Owners.Clear();
            var held = new HeldThings(HeldThings.ListsOf(new[] { typeof(Level) }));
            var heavy = new HashSet<object>();
            for (int i = 0; i < 12; i++)
            {
                var shot = new Shot { Gone = i != 0 };
                if (i < 4) heavy.Add(shot); // one of them is still there
                Level.Owners[shot] = i;
            }
            System.Func<object, bool> isGone = one => one is Shot shot && shot.Gone;
            var then = held.Remember(isGone);
            var late = new Shot { Gone = true };
            heavy.Add(late);
            Level.Owners[late] = 12;
            var bodies = new Dictionary<string, int>();
            var all = held.StillThere(then, isGone, heavy.Contains, bodies);
            T.Equal(11, all["Level.Owners"].Key, "all that were gone at the first look");
            T.Equal(3, bodies["Level.Owners"], "three of them weigh much; the living one and the one that came since do not count");
            bodies.Clear();
            heavy.Clear();
            held.StillThere(then, isGone, heavy.Contains, bodies);
            T.Equal(0, bodies.Count, "a list without any is not named");
            Level.Owners.Clear();
        }

        private static void Swept(GoneSweep sweep) => sweep.Add(Level.Owners, (shot, _) => shot.Gone);

        // playthrough-loop 2026-12-30_14-56-02: 246 entries of the last minute, all let go of right after.
        [Test]
        private static void AFierceMinuteIsNoListThatKeeps()
        {
            T.Equal("|", Levels(Swept, _ => true), "each entry goes within two rounds");
            T.Equal("|", Levels(Swept, _ => true, 300, sec => sec >= 25 && sec < 125), "a paused game sweeps nothing and does not count");
        }

        [Test]
        private static void AListThatKeepsIsNamedWithWhatItKeeps()
        {
            T.Equal("Level.Owners 151 (Shot 151)|Level.Owners 151 (Shot 151)", Levels(_ => { }, _ => true), "never lets go: all that were gone at the first look, none that came since");
            int nth = 0;
            var half = new HashSet<Shot>();
            var seen = new HashSet<Shot>();
            T.Equal("Level.Owners 76 (Shot 76)|Level.Owners 75 (Shot 75)", Levels(sweep => sweep.Add(Level.Owners, (shot, _) =>
            {
                if (seen.Add(shot) && nth++ % 2 == 1) half.Add(shot);
                return half.Contains(shot);
            }), _ => true), "lets go of half");
            T.Equal("|Level.Owners 151 (Shot 151)", Levels(Swept, level => level == 0), "not swept in one scene");
        }

        [Test]
        private static void ALevelLoadBetweenTheLooksHidesNothing()
        {
            T.Equal("-|Level.Owners 151 (Shot 151)", Levels(_ => { }, _ => true, 90), "the load emptied the list: the first look is taken anew in the next level");
        }

        [Test]
        private static void WhatIsRememberedIsNotKept()
        {
            var held = new HeldThings(HeldThings.ListsOf(new[] { typeof(Level) }));
            var then = Gone(held);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            T.Check(then["Level.Owners"].All(one => !one.IsAlive), "the memory of the test holds nothing");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static Dictionary<string, List<WeakReference>> Gone(HeldThings held)
        {
            Level.Owners.Clear();
            for (int i = 0; i < 20; i++) Level.Owners[new Shot { Gone = true }] = i;
            var then = held.Remember(one => one is Shot);
            Level.Owners.Clear();
            return then;
        }
    }
}
