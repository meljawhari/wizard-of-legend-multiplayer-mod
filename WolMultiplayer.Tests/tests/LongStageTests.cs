// Work of the mod that is spread over pictures, and what the game's thread did in a stage that lasts long.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LongStageTests
    {
        [Test]
        private static void ManyStepsAreSpreadOverPicturesAndAllAreDone()
        {
            foreach (var (stepMs, steps, most) in new[] { (8.3, 15, 3), (1.0, 15, 15), (60.0, 5, 1) })
            {
                var share = new WorkShare(20);
                double now = 1000;
                int done = 0, pictures = 0;
                while (done < steps && pictures < 100)
                {
                    share.NewPicture(now);
                    pictures++;
                    double began = now;
                    int here = 0;
                    while (done < steps && share.MayBegin(now)) { now += stepMs; done++; here++; }
                    T.Check(here >= 1 && here <= most && share.Steps == here, $"{stepMs} ms each: {here} in one picture");
                    T.Check(now - began < 20 + stepMs, $"{stepMs} ms each: {now - began} ms in one picture");
                    now += 16;
                }
                T.Equal(steps, done, stepMs + " ms each, all of them");
            }
        }

        // The masks of the relics for the head: each takes four frames here, and the loading screen is gone for a while in between.
        [Test]
        private static void WhatTakesLongIsReadOneByOneWhileNobodyPlays()
        {
            int frame = 0, running = 0, most = 0, begunInPlay = 0, ends = 0;
            bool nobody = false;
            var ahead = new ReadAhead<string, string>(name =>
            {
                if (!nobody) begunInPlay++;
                most = System.Math.Max(most, ++running);
                return name + "@" + (frame + 4);
            }, job => frame >= int.Parse(job.Split('@')[1]), job =>
            {
                running--;
                return job.StartsWith("gone") ? null : job;
            });
            T.Check(!ahead.IsThrough, "nothing has been asked for");
            ahead.Ask(new[] { "shark", "gone", "cap", "horse" });
            for (frame = 0; frame < 60; frame++)
            {
                nobody = frame < 6 || frame >= 40;
                if (ahead.Tick(nobody)) ends++;
                if (frame == 39) T.Check(ahead.Kept == 1 && !ahead.IsThrough, $"in play nothing more is begun, and what had begun is finished: {ahead.Kept}");
            }
            T.Check(most == 1 && begunInPlay == 0, $"at most {most} at once, {begunInPlay} begun in play");
            T.Check(ahead.Asked == 4 && ahead.Kept == 3 && ahead.IsThrough && ends == 1, $"{ahead.Kept} of {ahead.Asked}, {ends} times through; one is not in the game");
        }

        [Test]
        private static void TheStageThatStoodLongestWithoutAProcessorIsNamed()
        {
            var seen = new StageStands();
            seen.See("props", 7, 100, 1, 0);  // the first look: what was before is not known
            seen.See("props", 7, 115, 1, 0);
            seen.See("props", 7, 130, 2, 0);  // it runs
            seen.See("props", 7, 400, 7, 0);  // nobody looked for long
            seen.See("cards", 8, 420, 1, 0);  // another run
            seen.See("cards", 8, 430, 5, 37);
            seen.See("cards", 8, 445, 5, 6);
            var sums = seen.Take();
            T.Equal("props", sums.ReadyIn, "ready in");
            T.Equal(55.0, sums.ReadyMs, "ready for");
            T.Equal("cards", sums.WaitedIn, "waited in");
            T.Equal(25.0, sums.WaitedMs, "waited for");
            T.Equal(6, sums.Reason, "the last reason");
            T.Equal("", seen.Take().ReadyIn, "taken");
        }

        // by-hand 2027-01-02_12-30-13, 117.8 s: 2.3 s in the death of a wizard, and nothing said who worked meanwhile.
        [Test]
        private static void WhoeverRanWhileAStageStoodIsNamed()
        {
            System.Collections.Generic.Dictionary<int, WhoRan.Program> Programs(double scan, double build, string third = "idle") => new()
            {
                [4] = new WhoRan.Program { Name = "scan", Ms = scan }, [8] = new WhoRan.Program { Name = "build", Ms = build },
                [12] = new WhoRan.Program { Name = third, Ms = 900 }, [16] = new WhoRan.Program { Name = "still", Ms = 70 },
            };
            WhoRan.Own Own(double ms, uint disk, long mb) => new() { ThreadsMs = ms, HardFaults = disk, InUse = mb << 20 };

            var ran = new WhoRan();
            T.Equal(0.0, ran.Take().ForMs, "nothing was seen");
            ran.See(7, 100, Programs(5000, 100), Own(40, 10, 800));
            T.Check(!ran.Due(7, 115) && ran.Due(7, 130) && ran.Due(8, 101), "not at each look, but at each new stage");
            ran.See(7, 1100, Programs(5700, 350, "new one"), Own(55, 15, 790));
            T.Check(!ran.Due(7, 1340) && ran.Due(7, 1350), "the longer it stands, the rarer");
            var sums = ran.Take();
            T.Equal("new one 900, scan 700, build 250", sums.Most, "the busiest first; a number that went over to another program counts from nothing");
            T.Equal(1000.0, sums.ForMs, "for");
            T.Check(sums.MostMs == 900 && sums.OwnThreadsMs == 15 && sums.HardFaults == 5 && sums.MoreMb == -10, $"{sums.MostMs} {sums.OwnThreadsMs} {sums.HardFaults} {sums.MoreMb}");
            T.Equal(0.0, ran.Take().ForMs, "taken");
            ran.See(9, 2000, Programs(1, 1), Own(0, 0, 0));
            T.Equal(0.0, ran.Take().ForMs, "one look says nothing");
        }

        // The places in what Windows answers: a thread that sleeps, one that waits for a lock and one that works must look like that.
        [Test]
        private static void WindowsSaysWhatAThreadDoes()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
            var look = new ThreadLook();
            var gate = new object();
            bool over = false;
            lock (gate)
                foreach (var (name, work, waits) in new (string, ThreadStart, bool)[]
                {
                    ("asleep", () => { while (!Volatile.Read(ref over)) Thread.Sleep(500); }, true),
                    ("at a lock", () => { lock (gate) { } }, true),
                    ("at work", () => { while (!Volatile.Read(ref over)) { } }, false),
                })
                {
                    int id = 0;
                    new Thread(() => { Volatile.Write(ref id, GetCurrentThreadId()); work(); }) { IsBackground = true }.Start();
                    int state = -1, reason = -1;
                    // A full computer lets the thread begin late, and the first look only finds out how much room it needs.
                    Wait.Until(() => Volatile.Read(ref id) != 0 && look.At(id, out state, out reason) && state == 5 == waits, 10000);
                    T.Check(state is >= 1 and <= 7 && state == 5 == waits, $"{name}: state {state}, reason {reason}");
                }
            Volatile.Write(ref over, true);
            T.Check(!look.At(-5, out _, out _), "a thread that is none");
            var programs = look.Programs();
            T.Check(programs.Count > 3 && System.Linq.Enumerable.Any(programs.Values, p => p.Ms > 0 && p.Name.EndsWith(".exe")), $"{programs.Count} other programs");
            var own = look.Own(-5);
            T.Check(own.InUse > 1 << 20 && own.InUse < 1L << 40 && own.ThreadsMs > 0, $"this program: {own.InUse} bytes, its threads ran {own.ThreadsMs} ms");
            look.Free();
        }

        [DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();
    }
}
