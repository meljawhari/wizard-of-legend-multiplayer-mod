// What two screens settle about arcana: where the runs of phantom knights end, beats while a button is held, when a
// charging arcana lets go, the last bolt of Thunder Fan.
using System.Collections.Generic;
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SpellRowTests
    {
        private const float Tick = 0.02f;

        private static void Go(SharedRun run, ref float x, ref float y, float sec)
        {
            run.Turns(0f, 0f, out _, out _);
            for (float t = 0f; t < sec - 0.001f; t += Tick)
                if (run.Step(Tick, out float dx, out float dy)) { x += dx; y += dy; }
        }

        [Test]
        private static void AKnightDashesOnFromWhereTheHostsDoes()
        {
            foreach (bool hostFirst in new[] { true, false })
            {
                var run = new SharedRun();
                float x = 1f, y = -2f;
                if (hostFirst) run.EndedThere(2, -1.5f, -1f);
                run.EndsHere(2, x, y);
                if (!hostFirst)
                {
                    Go(run, ref x, ref y, 0.04f);
                    T.Check(x == 1f && y == -2f, "nothing happens before the host's word");
                    run.EndedThere(2, -1.5f, -1f);
                }
                Go(run, ref x, ref y, Tick);
                T.Check(x < 1f && x > -1.5f, "not in one jump");
                Go(run, ref x, ref y, SharedRun.MoveSec);
                T.Check(Math.Abs(x + 1.5f) < 0.01f && Math.Abs(y + 1f) < 0.01f, $"host first {hostFirst}: ({x}, {y})");
                T.Check(!run.Step(Tick, out _, out _), "and stays there");
            }
        }

        [Test]
        private static void OnlyTheRunBeforeThisDashCounts()
        {
            var run = new SharedRun();
            run.EndedThere(1, 3f, 3f);
            run.EndsHere(2, 0f, 0f);
            T.Check(!run.Step(Tick, out _, out _), "the host is one run ahead");
            run.EndedThere(2, 1f, 1f);
            run.Turns(0f, 0f, out _, out _);
            T.Check(run.Step(Tick, out _, out _), "its word for this one");
            run.Strikes();
            T.Check(!run.Step(Tick, out _, out _), "it strikes, and is left alone");
            run.EndedThere(2, 2f, 2f);
            T.Check(!run.Step(Tick, out _, out _), "a word that comes too late");
            run.EndsHere(1, 0f, 0f);
            run.Turns(0f, 0f, out _, out _);
            T.Check(run.Step(Tick, out float x, out _) && x > 0f, "the early word was kept");
            run.EndedThere(200, 1f, 1f); // from a broken message
        }

        // spells-chaos 2026-12-27_21-53-35, 94.3 s of the recordings: the host's knight had struck for the last time as it looked for another
        // target, the guest's too, and struck once more.
        [Test]
        private static void AKnightStrikesOnceMoreOnlyWhereTheHostsStillWill()
        {
            T.Equal(3, SharedRun.ToCome(3, false), "in its dash");
            T.Equal(2, SharedRun.ToCome(3, true), "it has struck");
            T.Equal(0, SharedRun.ToCome(1, true), "for the last time");
            T.Equal(0, SharedRun.ToCome(0, true), "and is over");
            for (int here = 0; here < 6; here++)
                for (int host = 0; host < 6; host++)
                {
                    T.Equal(here < host, SharedRun.StrikesAgain(here, host), $"{here} to come here, {host} on the host: it struck the wrong one");
                    T.Equal(here > host, SharedRun.ChoosesLater(here, host), $"{here} to come here, {host} on the host: it is behind");
                }
        }

        // spells-chaos 2027-01-02_04-40-00, 82.8 s: the body of its target was gone 0.05 s into the last run of the host's knight.
        [Test]
        private static void AKnightCutShortInItsLastRunIsToldAndEndsTheGuests()
        {
            T.Check(SharedRun.EndsEarly(1, true), "in its last run");
            T.Check(SharedRun.EndsEarly(1, false) && SharedRun.EndsEarly(3, true) && SharedRun.EndsEarly(3, false), "before that");
            T.Check(!SharedRun.EndsEarly(0, true) && !SharedRun.EndsEarly(0, false), "at the end of its way: nothing to tell");
            int word = SharedRun.Progress(1, true);
            T.Check(SharedRun.IsOver(SharedRun.Progress(1, true), word), "the guest's runs no further");
            T.Check(!SharedRun.IsOver(SharedRun.Progress(1, false), word), "one that is behind strikes first");
            T.Check(!SharedRun.IsOver(SharedRun.Progress(2, true), word), "and makes its run before");
        }

        // Red in turn as the guest's had struck 57 ms after the host's, 58 ms and about 100 ms before it (shots-apart 2027-01-02_05-13-32, 05-26-03, 05-36-30). Every order of the strike here, the two
        // words and the end of its own run, at several frame rates and pings: it lies where the host's was cut short.
        [Test]
        private static void AGuestsLastRunEndsWhereTheHostsWasCutShortWhoeverStruckFirst()
        {
            const float Own = 0.15f, Gone = 0.5f; // its run, and that and its vanishing
            float Far(float sec) => 4.4f * (1f - (float)Math.Exp(-12f * Math.Max(0f, Math.Min(sec, Own)))) / (1f - (float)Math.Exp(-12f * Own));
            int late = 0, past = 0, over = 0;
            foreach (float picture in new[] { 1f / 144, 1f / 60, 1f / 30 })
                foreach (float cut in new[] { 0.03f, 0.05f, 0.1f })
                    foreach (float trip in new[] { 0f, 0.02f, 0.1f })
                        for (float strikes = -0.25f; strikes <= 0.25f; strikes += 0.01f) // how long after the host's it strikes
                        {
                            float after = strikes;
                            var run = new CutRun();
                            bool struck = false, told = false, gone = false, ended = false;
                            float ends = -1f, back = 0f;
                            for (float now = -0.3f; now < after + Gone && !ended; now += picture)
                            {
                                if (!told && now >= trip) { told = true; run.HostStruckLast(1000); }
                                if (!gone && now >= trip + cut) { gone = true; run.HostIsGone(1000 + (int)Math.Round(1000 * cut)); }
                                if (!struck && now >= after) { struck = true; after = now; run.Strikes(picture); }
                                if (!struck) continue;
                                bool vanishes = now - after >= Own;
                                if (!run.Ends(picture, Far(now - after), vanishes, out back)) continue;
                                ended = true;
                                ends = Far(now - after) - back;
                                if (vanishes) over++;
                                else if (back > 0.1f) past++;
                                else late++;
                            }
                            T.Check(ended && Math.Abs(ends - Far(cut)) <= 0.5f, $"struck {after:0.00} s after the host's, cut after {cut}, trip {trip}, picture {picture:0.000}: {ends:0.00} instead of {Far(cut):0.00}");
                        }
            T.Check(late > 50 && past > 50 && over > 50, $"each kind came: {late} late, {past} past it, {over} over already");
            var blind = new CutRun();
            blind.HostIsGone(1000);
            blind.Strikes(0.01f);
            T.Check(blind.Ends(0.01f, 1f, false, out float none) && none == 0f, "without the word of the strike it ends where it is");
            T.Check(!blind.Ends(0.01f, 2f, true, out _), "once");
            var alone = new CutRun();
            alone.Strikes(0.01f);
            for (int i = 0; i < 30; i++) T.Check(!alone.Ends(0.01f, 1f, i > 15, out _), "the host's ran to its end: nothing is said, nothing is done");
        }

        // spells-chaos 2026-12-28_06-16-24, 85.0 s: the host's knight found nobody any more, the guest's struck twice more.
        [Test]
        private static void AKnightIsGoneWhereTheHostsWas()
        {
            int[] way = { SharedRun.Progress(3, false), SharedRun.Progress(3, true), SharedRun.Progress(2, false), SharedRun.Progress(2, true), SharedRun.Progress(1, false), SharedRun.Progress(1, true) };
            for (int i = 0; i < way.Length; i++)
            {
                T.Check(i == 0 || way[i] < way[i - 1], $"step {i} is further on");
                for (int host = 0; host < way.Length; host++)
                    T.Equal(i >= host, SharedRun.IsOver(way[i], way[host]), $"{i} here, the host's gone at {host}");
                T.Check(!SharedRun.IsOver(way[i], -1), "the host's strikes to its end");
            }
        }

        [Test]
        private static void AShotMeetsEachOneOnce()
        {
            var met = new MetOnce<object, string>();
            object lunge = new object(), other = new object();
            T.Check(met.First(lunge, "knight") && met.First(lunge, "mage") && met.First(other, "knight"), "each for the first time");
            T.Check(!met.First(lunge, "knight"), "again in the same flight");
            met.Thrown(lunge);
            T.Check(met.First(lunge, "knight") && !met.First(other, "knight"), "it was thrown anew, the other one was not");
            met.Clear();
            T.Check(met.First(other, "knight"), "a new floor");
        }

        // The knight of 82.2 s: it struck at (-5.15, 37.56) on the host and at (-4.74, 37.35) on the guest, whose enemy was a moment behind,
        // and dashed again 0.47 s later. A run goes on at 13 units a second until then; the game calls it over after 0.19 s.
        [Test]
        private static void AKnightRunsOnTheWayTheHostsDoes()
        {
            const double Speed = 13, Over = 0.19, Dash = 0.47;
            double Apart(bool turned, double wordAt)
            {
                double hx = 0.954, hy = 0.30, gx = -0.849, gy = 0.531; // the ways
                double x = -4.74, y = 37.35, vx = Speed * gx, vy = Speed * gy, endX = 0, endY = 0;
                var run = new SharedRun();
                bool ended = false, told = false;
                for (double t = 0; t < Dash; t += Tick)
                {
                    if (!ended && t >= Over)
                    {
                        ended = true;
                        endX = x; endY = y;
                        run.EndsHere(1, (float)(x + 2.97), (float)(y - 38.3)); // seen from its enemy
                    }
                    if (!told && t >= wordAt)
                    {
                        told = true;
                        double thereX = -5.15 + Speed * Over * hx + 2.97, thereY = 37.56 + Speed * Over * hy - 38.3;
                        run.EndedThere(1, (float)thereX, (float)thereY, SharedRun.Way((float)hx, (float)hy));
                    }
                    if (run.Turns((float)(turned ? x - endX : 0), (float)(turned ? y - endY : 0), out float wx, out float wy) && turned)
                    {
                        vx = Speed * wx;
                        vy = Speed * wy;
                    }
                    if (run.Step(Tick, out float dx, out float dy)) { x += dx; y += dy; }
                    x += vx * Tick;
                    y += vy * Tick;
                }
                double ex = -5.15 + Speed * Dash * hx - x, ey = 37.56 + Speed * Dash * hy - y;
                return Math.Sqrt(ex * ex + ey * ey);
            }
            T.Check(Apart(false, 0.1) > 5, $"as it was: {Apart(false, 0.1):0.0} units");
            T.Check(Apart(true, 0.1) < 0.6, $"the word was there before: {Apart(true, 0.1):0.0} units");
            T.Check(Apart(true, 0.3) < 0.6, $"the word comes while it runs on: {Apart(true, 0.3):0.0} units");
        }

        [Test]
        private static void AKnightThatIsAheadWaitsForTheWordButNotForLong()
        {
            var run = new SharedRun();
            T.Check(!run.Waits(0f, 100), "before its first strike there is nothing to wait for");
            run.EndsHere(2, 1f, 1f);
            T.Check(run.Waits(0.2f, 100), "a round trip and some");
            T.Check(run.Waits(0.3f, 100), "and the stutter of its player's game at the press");
            T.Check(!run.Waits(0.36f, 100), "no longer: the host's may be gone");
            T.Check(!run.Waits(SharedRun.LastWordSec, 2000), "nor with a bad connection");
            T.Check(run.Waits(0.1f, -1), "no round trip known yet");
            run.EndedThere(2, 0f, 0f);
            T.Check(run.Waits(0.3f, 100), "and until it is there");
            float x = 1f, y = 1f;
            Go(run, ref x, ref y, 0.1f);
            T.Check(!run.Waits(0.3f, 100) && Math.Abs(x) < 0.01f, "then it dashes");
            run.Strikes();
            T.Check(!run.Waits(0f, 100), "in a run it does not wait");
            run.EndsHere(1, 1f, 1f, 5);
            run.EndedThere(1, 0f, 0f, 0, 6);
            T.Check(!run.Waits(0f, 100), "a word that says nothing here");
        }

        // shots-apart 2026-12-30_12-40-08 and 12-41-34: speeds of the host's knight and the guest's as their runs ended, and how long the host's glided until it dashed again.
        [Test]
        private static void ALateKnightDashesOnFromWhereTheHostsHasGlidedTo()
        {
            const float Drag = 8f; // 14 units a second came 0.9 units far in 99 ms and 1.7 in 563 ms
            foreach (var (host, here, sec, name) in new[] { (15f, 0f, 0.348f, "23"), (14f, 0f, 0.563f, "43"), (15f, 2f, 0.447f, "33"), (15f, 2f, 0.232f, "12"), (14f, 0f, 0.121f, "02 of versus"), (15f, 14f, 0.348f, "one that is level") })
            {
                float Apart(bool asTheHosts)
                {
                    var run = new SharedRun();
                    run.EndedThere(SharedRun.RoundOf(2, false, SharedRun.Glides(host, Drag, sec)), 1f, 1f, SharedRun.Way(1f, 0f));
                    run.EndsHere(2, 2.5f, 1.8f); // it had come farther as its run ended
                    float x = 2.5f, y = 1.8f, speed = here;
                    T.Check(run.Turns(0f, 0f, out _, out _, asTheHosts ? SharedRun.Lacks(run.HostsGlide, 0f, SharedRun.Glides(speed, Drag, sec)) : 0f), "the word was there");
                    for (float t = 0f; t < sec; t += Tick)
                    {
                        if (run.Step(Tick, out float dx, out float dy)) { x += dx; y += dy; }
                        x += speed * Tick;
                        speed *= 1f - Drag * Tick;
                    }
                    float hostX = 1f + host / Drag * (1f - (float)Math.Exp(-Drag * sec));
                    return (float)Math.Sqrt((x - hostX) * (x - hostX) + (y - 1f) * (y - 1f));
                }
                if (here < 5f) T.Check(Apart(false) > 1f, $"{name}, as it was: {Apart(false):0.0} units");
                T.Check(Apart(true) < 0.75f, $"{name}: {Apart(true):0.0} units");
            }
        }

        // moments-random-fight 2026-12-30_17-05-15, 292.6 s: the host's dashed on from where its run had ended, the guest's 1.7 units farther along.
        [Test]
        private static void AKnightDashesOnAsFarAlongAsTheHostsHoweverFarThatGlides()
        {
            const float Drag = 8f;
            foreach (float host in new[] { 0f, 3f, 8f, 14f, 16f })
                foreach (float here in new[] { 0f, 8f, 14f })
                    foreach (float hostSec in new[] { 0.033f, 0.115f, 0.56f })
                        foreach (float sec in new[] { 0.033f, 0.115f, 0.56f })
                            foreach (float heard in new[] { 0f, 0.05f, 0.7f }) // the word comes in the middle of its glide, or as it stands and waits
                            {
                                var run = new SharedRun();
                                float glides = SharedRun.Glides(host, Drag, hostSec), before = Math.Min(heard, sec), ran = SharedRun.Glides(here, Drag, before);
                                run.EndsHere(2, 2.5f, 1f);
                                run.EndedThere(SharedRun.RoundOf(2, false, glides), 1f, 1f, SharedRun.Way(1f, 0f));
                                float still = SharedRun.Glides(here * (float)Math.Exp(-Drag * before), Drag, sec - before);
                                T.Check(run.Turns(ran, 0f, out _, out _, SharedRun.Lacks(run.HostsGlide, ran, still)), "the word was there");
                                run.Step(SharedRun.MoveSec, out float x, out _);
                                float off = 2.5f + ran + x + still - (1f + glides);
                                T.Check(Math.Abs(off) < 0.15f, $"the host's {host} fast for {hostSec} s, here {here} for {sec} s, heard after {heard} s: {off:0.00} units off");
                            }
        }

        // shots-apart 2026-12-30_14-35-52, knights-stutter-host: how long the host's knights glided until their next dash, and how far.
        [Test]
        private static void TheHostReckonsHowFarItsKnightGlides()
        {
            const float Drag = 8f, ClipSec = 0.76f; // a run ends at 0.6 of the picture; each knight of a cast waits for 0.15 more of it than the one before
            foreach (var (from, sec, far) in new[] { (0.75f, 0.115f, 0.94f), (0.9f, 0.232f, 1.48f), (1.35f, 0.562f, 1.86f) })
            {
                float gathers = SharedRun.Gathers(from, 0.615f, ClipSec), glides = SharedRun.Glides(14f, Drag, gathers);
                T.Check(Math.Abs(gathers - sec) < 0.035f, $"{from}: gathers {gathers:0.000} s, {sec} there");
                T.Check(Math.Abs(glides - far) < 0.25f, $"{from}: {glides:0.00} units, {far} there");
            }
            T.Check(SharedRun.Glides(3f, Drag, SharedRun.Gathers(0.75f, 1.4f, ClipSec)) < 0.1f, "one that has slowed down and whose picture is far enough dashes on at once");
        }

        // spells-chaos 2026-12-30_22-42-16: how far the host's knights of the signature came between a run and the next dash. The word ended at 2.25 units, and the guest's stayed 0.8 to 1.5 short.
        [Test]
        private static void TheWordSaysHowFarTheFastestKnightGlides()
        {
            foreach (float glides in new[] { 3.26f, 3.01f, 2.65f, 2.41f, 1.8f })
                T.Check(Math.Abs(SharedRun.GlideOf(SharedRun.RoundOf(5, false, glides)) - glides) < 0.12f, $"{glides:0.00} came as {SharedRun.GlideOf(SharedRun.RoundOf(5, false, glides)):0.00}");
        }

        [Test]
        private static void TheWordOfARunHoldsTheStrikesTheFloorAndTheGlide()
        {
            foreach (bool isFixed in new[] { false, true })
                for (int left = 1; left < 8; left++)
                    for (float glides = 0f; glides < 4f; glides += 0.07f)
                    {
                        byte round = SharedRun.RoundOf(left, isFixed, glides);
                        T.Equal(left, SharedRun.LeftOf(round), $"strikes left, {glides:0.00}");
                        T.Equal(isFixed, (round & SharedRun.Fixed) != 0, $"on the floor, {left}, {glides:0.00}");
                        T.Check(Math.Abs(SharedRun.GlideOf(round) - Math.Min(glides, 3.45f)) < 0.12f, $"{glides:0.00} came as {SharedRun.GlideOf(round):0.00}");
                    }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 250.3 s: the game stood still for 0.2 s after the first strikes, and the knights were as late at their last ones.
        [Test]
        private static void AKnightThatAStandstillMadeLateIsLevelAtItsLastStrike()
        {
            const float frame = 1f / 60f, stepSec = 0.3f, word = 0.05f;
            foreach (float lost in new[] { 0f, 0.08f, 0.2f, 0.35f })
                foreach (bool early in new[] { false, true }) // the own wizard's, ahead of the word
                {
                    const int all = 8;
                    var late = new CatchUp();
                    int here = all, most = 0, fast = 0;
                    float done = early ? word : 0f, lastLate = 0f; // how much of the way it has made
                    for (float now = 0f; here > 1 && now < 9f; now += frame)
                    {
                        bool stands = now >= 0.5f && now < 0.5f + lost;
                        if (stands) continue; // the words of that time are read after it, with the time at which they came
                        for (int p = all - 1; p >= 1; p--)
                            if ((all - p) * stepSec + word <= now) late.Hears(p, (all - p) * stepSec + word);
                        float pace = late.Look(here, now, frame);
                        if (pace > 1f) fast++;
                        done += pace * frame;
                        while (here > 1 && done >= (all - here + 1) * stepSec + word)
                        {
                            here--;
                            lastLate = now - ((all - here) * stepSec + word);
                        }
                        most++;
                    }
                    T.Check(here == 1, "it comes to its last strike");
                    T.Check(lastLate < CatchUp.Least + 2 * frame, $"stood {lost} s, early {early}: {lastLate} s late at the last strike");
                    if (lost >= 0.2f) T.Check(fast > 0 && lastLate < 0.05f, $"stood {lost} s, early {early}: {lastLate} s late, fast in {fast} of {most} frames");
                    if (lost == 0f) T.Check(fast == 0, "one that is not late goes as always");
                }
        }

        // moments-random-versus 2026-12-30_23-32-58, 78.7 s: the host's pictures took 45 ms, and a guest's knight struck a tenth of a second before the host's at every strike.
        [Test]
        private static void AKnightThatIsAheadGathersUntilTheHostsDoes()
        {
            const float frame = 1f / 60f, there = 5f;
            foreach (float gathers in new[] { 0.12f, 0.35f, 0.56f })
                foreach (float ahead in new[] { -0.1f, 0f, 0.02f, 0.05f, 0.1f, 0.16f, 0.3f })
                {
                    var late = new CatchUp();
                    float ended = there - ahead, dashes = 0f;
                    T.Check(!late.IsEarly(6, ended, gathers, ended), "without a word it is another's to wait: SharedRun.Waits");
                    for (float now = ended; dashes == 0f; now += frame)
                    {
                        if (now >= there) late.Hears(6, there);
                        // The word about the run is awaited as before.
                        if (now >= there && now - ended >= gathers && !late.IsEarly(6, ended, gathers, now)) dashes = now;
                    }
                    float host = there + gathers, off = dashes - host;
                    string what = $"gathers {gathers} s, {ahead} s ahead: dashes {off} s after the host's";
                    if (ahead > 0.03f) T.Check(Math.Abs(off) <= 0.03f, what);
                    else T.Check(dashes <= Math.Max(there, ended + gathers) + frame + 0.001f, "one that is level or behind waits for nothing: " + what);
                }
        }

        // Trial of KNIGHTSLATE2, 2026-12-30_09-45-15: it wins less than it counts, and stayed 0.13 to 0.15 s behind.
        [Test]
        private static void AKnightThatWinsLessThanItCountsHurriesUntilItIsLevel()
        {
            const float frame = 1f / 60f, stepSec = 0.2f;
            foreach (float wins in new[] { 0.4f, 0.6f, 1f }) // in a second of hurry
            {
                const int all = 10;
                var late = new CatchUp();
                float lost = 0.35f, done = 0f, lastLate = 9f;
                int here = all;
                for (float now = 0f; here > 1 && now < 9f; now += frame)
                {
                    for (int p = all - 1; p >= 1; p--) if ((all - p) * stepSec <= now) late.Hears(p, (all - p) * stepSec);
                    done += (late.Look(here, now, frame) - 1f) * wins * frame;
                    while (here > 1 && now - lost + done >= (all - here + 1) * stepSec)
                    {
                        here--;
                        lastLate = now - (all - here) * stepSec;
                    }
                }
                T.Check(here == 1 && lastLate < 0.06f, $"wins {wins} s: {lastLate} s late at the last strike");
            }
        }

        [Test]
        private static void AKnightInAHurryRunsAsFarInHalfTheTime()
        {
            const float step = 0.02f, drag = 11f;
            float Runs(float pace, int steps, bool slows)
            {
                float speed = 68f, way = 0f;
                for (int i = 0; i < steps; i++)
                {
                    if (slows) speed *= CatchUp.Slowed(drag, pace, step);
                    way += (pace - 1f) * step * speed;
                    speed /= 1f + drag * step; // the engine's own step
                    way += speed * step;
                }
                return way;
            }
            float always = Runs(1f, 12, true), hurried = Runs(CatchUp.Faster, 6, true), before = Runs(CatchUp.Faster, 6, false);
            T.Check(Math.Abs(hurried - always) < 0.05f, $"{hurried} units in a hurry, {always} as always");
            T.Check(before > 1.4f * always, $"without it {before}, as in the trial (8.3 instead of 5.5)");
            T.Check(CatchUp.Slowed(drag, 1f, step) == 1f && CatchUp.Slowed(0f, 2f, step) == 1f && CatchUp.Slowed(-1f, 2f, step) == 1f, "nothing to slow");
        }

        // shots-apart 2026-12-30_10-33-14, 56.8 s: a frame of 362 ms began at 480, the word came at 500 and was read at 842, still in that frame.
        [Test]
        private static void AWordThatWaitedOutAStandstillIsAsOldAsItIs()
        {
            foreach (int stands in new[] { 200, 362, 1500 })
                foreach (int waited in new[] { 12, 100, 150, 190 }) // ms from the word to the end of the standstill
                {
                    var clock = new FrameClock();
                    int began = 10000;
                    float engine = 3f, now = 2f;
                    for (int i = 0; i < 40; i++, began += 17, engine += 0.017f, now += 0.017f) clock.Sees(began + 3 + i % 4, engine);
                    clock.Sees(began + stands, engine); // late in the frame that stands still
                    var late = new CatchUp();
                    late.Look(9, now, 0.017f);
                    late.Came(7, began + stands - waited);
                    began += stands;
                    engine += stands / 1000f;
                    now += Math.Min(stands / 1000f, 1f / 3f); // no more than that the game counts
                    T.Check(Math.Abs(clock.BeganMs(engine) - began) <= 5, $"stood {stands} ms: the next frame began at {clock.BeganMs(engine)}, not {began}");
                    late.Reads(now, clock.BeganMs(engine), 1f);
                    T.Check(late.Look(9, now, 0.017f) > 1f == waited / 1000f > CatchUp.Least, $"stood {stands} ms, a word {waited} ms before its end");
                }
        }

        [Test]
        private static void AFrameClockIsRightAfterManyFramesAndLongOnes()
        {
            var clock = new FrameClock();
            int began = 5000;
            for (int i = 0; i < 500; i++)
            {
                float engine = (began - 1234) / 1000f;
                bool longOne = i % 9 == 4;
                clock.Sees(began + (longOne ? 400 : 4), engine);
                int seen = clock.BeganMs(engine);
                T.Check(i < 5 || seen >= began && seen <= began + 5, $"frame {i}: {seen} instead of {began}");
                began += longOne ? 401 : 17;
            }
        }

        [Test]
        private static void AKnightWithoutAWordNeverHurries()
        {
            var late = new CatchUp();
            late.Hears(-1, 0f);
            late.Hears(99, 0f);
            for (int i = 0; i < 100; i++) T.Check(late.Look(8 - i / 15, i * 0.1f, 0.1f) == 1f, "frame " + i);
        }

        [Test]
        private static void PlacesSeenFromTwoTargetsAreNotCompared()
        {
            var run = new SharedRun();
            run.EndsHere(2, 1f, 1f, 10);
            run.EndedThere(2, -4f, 2f, 0, 11);
            T.Check(!run.Step(Tick, out _, out _), "seen from another one");
            run.EndedThere(1, -4f, 2f, 0, 11);
            run.EndsHere(1, 1f, 1f, 11);
            run.Turns(0f, 0f, out _, out _);
            T.Check(run.Step(Tick, out _, out _), "the next run, from the same one");
        }

        // The enemy was dead or gone as the run ended: the knights stood at (0.02, 39.33) and (0.53, 39.62), and one run later 5 units apart.
        [Test]
        private static void WithoutALivingTargetTheKnightStandsWhereTheHostsStandsOnTheFloor()
        {
            foreach (var (hx, hy, gx, gy) in new[] { (0.02f, 39.33f, 0.53f, 39.62f), (-5.78f, 44.69f, -6.7f, 39.42f), (7.9f, -8.1f, 8.3f, -7.7f), (-120.5f, 300f, -123f, 303f) })
                foreach (bool wordFirst in new[] { false, true })
                {
                    var run = new SharedRun();
                    ushort word = SharedRun.PackFixed(hx, hy);
                    void Told() => run.EndedThere(2 | SharedRun.Fixed, SharedRun.X(word), SharedRun.Y(word), 0, 7);
                    if (wordFirst) Told();
                    run.EndsHere(2, 0f, 0f, SharedRun.NoTarget, gx, gy);
                    if (!wordFirst)
                    {
                        T.Check(run.Waits(0f, 20), "it waits for the word, also without a target");
                        Told();
                    }
                    float x = gx, y = gy;
                    Go(run, ref x, ref y, 0.1f);
                    T.Check(Math.Abs(x - hx) < 0.05f && Math.Abs(y - hy) < 0.05f, $"({x}, {y}), the host's ({hx}, {hy})");
                }
            var other = new SharedRun();
            other.EndsHere(2, 0f, 0f, SharedRun.NoTarget, 5f, 5f);
            other.EndedThere(2, 1f, 1f, 0, 7);
            T.Check(!other.Step(Tick, out _, out _), "seen from a target that this one has not");
        }

        [Test]
        private static void OneThatStruckBeforeTheWordGoesOverToTheHostsWay()
        {
            var run = new SharedRun();
            run.EndsHere(2, 0f, 0f);
            run.EndedThere(2, 1f, 0f);
            run.Turns(0f, 0f, out _, out _);
            run.Strikes();
            T.Check(!run.Step(Tick, out _, out _), "what was left of the way to the end of the run before is over");
            run.GoesOver(3f, -2f);
            float x = 0f, y = 0f;
            for (int i = 0; i < 10; i++)
            {
                run.Strikes(); // in every step of its run
                if (run.Step(Tick, out float dx, out float dy)) { x += dx; y += dy; }
            }
            T.Check(Math.Abs(x - 3f) < 0.01f && Math.Abs(y + 2f) < 0.01f, $"all of it: {x}/{y}");
            run.GoesOver(3f, 0f);
            run.EndsHere(1, 0f, 0f);
            T.Check(!run.Step(Tick, out _, out _), "its run is over: the word about the end counts from where it is");
        }

        [Test]
        private static void ABodyStaysOnlyForAKnightThatIsBehind()
        {
            var run = new SharedRun();
            T.Check(!run.WantsBody(false, 0f), "it is ahead, or has not run yet: it looks for another one as the host's will");
            run.EndsHere(2, 0f, 0f, SharedRun.NoTarget, 5f, 5f);
            T.Check(!run.WantsBody(false, 0f), "no word about this run");
            run.EndedThere(3 | SharedRun.Fixed, 5f, 5f);
            T.Check(!run.WantsBody(false, 0f), "only about the one before");
            run.EndedThere(2 | SharedRun.Fixed, 5f, 5f);
            T.Check(run.WantsBody(false, 0f), "the host's was there first");
            T.Check(!run.WantsBody(false, SharedRun.BodySec), "but not for good");
            run.Strikes();
            T.Check(!run.WantsBody(false, 0f) && run.WantsBody(true, 0f), "before the first run the host's strike says so");
        }

        [Test]
        private static void ARunThatEndsFartherThanAWordSaysStaysWhereItIs()
        {
            var run = new SharedRun();
            ushort word = SharedRun.Pack(12f, -1f);
            run.EndsHere(2, 13.5f, -1f);
            run.EndedThere(2, SharedRun.X(word), SharedRun.Y(word));
            float x = 13.5f, y = -1f;
            Go(run, ref x, ref y, 0.1f);
            T.Check(Math.Abs(x - 13.5f) < 0.05f && Math.Abs(y + 1f) < 0.05f, $"({x}, {y}), not pulled to the edge of what a word says");
        }

        // As in the game: from 2.5 units on it strikes where it is, and a frame more or less moves the end of the run through by a unit.
        [Test]
        private static void KnightsDoNotDriftApart()
        {
            double Worst(bool told)
            {
                var dice = new Random(5);
                double worst = 0;
                for (int knight = 0; knight < 200; knight++)
                {
                    double angle = dice.NextDouble() * 6.28, hx = 5 * Math.Cos(angle), hy = 5 * Math.Sin(angle), gx = hx, gy = hy;
                    var run = new SharedRun();
                    for (int left = 3; left > 0; left--)
                    {
                        void Dash(ref double x, ref double y)
                        {
                            double far = Math.Sqrt(x * x + y * y);
                            if (far > 2.5) { x *= 2.5 / far; y *= 2.5 / far; }
                        }
                        Dash(ref hx, ref hy);
                        Dash(ref gx, ref gy);
                        worst = Math.Max(worst, Math.Sqrt((hx - gx) * (hx - gx) + (hy - gy) * (hy - gy)));
                        double through = 4 + dice.NextDouble(), there = through + 2 * dice.NextDouble() - 1;
                        double h = Math.Atan2(-hy, -hx), g = Math.Atan2(-gy, -gx);
                        double tx = dice.NextDouble() * 2 - 1, ty = dice.NextDouble() * 2 - 1; // the blow moves its target
                        hx += through * Math.Cos(h) - tx; hy += through * Math.Sin(h) - ty;
                        gx += there * Math.Cos(g) - tx; gy += there * Math.Sin(g) - ty;
                        if (!told) continue;
                        run.Strikes();
                        run.EndsHere(left - 1, (float)gx, (float)gy);
                        ushort word = SharedRun.Pack((float)hx, (float)hy);
                        run.EndedThere(left - 1, SharedRun.X(word), SharedRun.Y(word));
                        float x = (float)gx, y = (float)gy;
                        Go(run, ref x, ref y, 0.1f);
                        gx = x; gy = y;
                    }
                }
                return worst;
            }
            T.Check(Worst(false) > 1.5, $"without the host's word they drift apart as in the recording: {Worst(false):0.0} units");
            T.Check(Worst(true) < 0.2, $"with it they do not: {Worst(true):0.0} units");
        }

        [Test]
        private static void APlaceFitsInTwoBytes()
        {
            foreach (var (x, y) in new[] { (0f, 0f), (7.9f, -7.9f), (-0.05f, 0.05f), (-3.3f, 2.7f) })
            {
                ushort word = SharedRun.Pack(x, y);
                T.Check(Math.Abs(SharedRun.X(word) - x) <= 0.04f && Math.Abs(SharedRun.Y(word) - y) <= 0.04f, $"({x}, {y})");
            }
            T.Check(SharedRun.X(SharedRun.Pack(50f, -50f)) > 7.5f && SharedRun.Y(SharedRun.Pack(50f, -50f)) < -7.5f, "farther than a byte says");
        }

        // spells-chaos 2026-12-27_17-09-53: at 28.6 s the host's wizard shot once more than its copy, at 120.5 s the guest's own did.
        [Test]
        private static void ACopyBeatsAsOftenAsTheOwnWizard()
        {
            var own = new OwnBeats();
            own.Begins();
            var copy = new ToldBeats();
            copy.Begins(own.Word, 1);
            T.Check(!copy.MayBeat, "a clock that is ahead waits");
            for (int i = 0; i < 6; i++) own.Beats();
            copy.Hear(own.Word, 1);
            int beats = 0;
            while (copy.Owes) { copy.Beat(); beats++; }
            T.Equal(ToldBeats.Ahead, beats, "no more than that before its own clock says so");
            for (int i = 0; i < 6; i++) copy.Due();
            while (copy.Owes) { copy.Beat(); beats++; }
            T.Equal(6, beats, "made up for");
            T.Check(!copy.MayBeat && !copy.LetGo && !copy.MayLetGo, "no more than those, and the button is still down");
            own.LetsGo();
            copy.Hear(own.Word, 1);
            T.Check(copy.LetGo && copy.MayLetGo, "there it went off by itself");
        }

        // moments-random-versus 2026-12-29_17-00-15, 78.0 s: a Vacuum Flame that was full at once on its player's screen, and that charged every 0.2 s on another guest's.
        [Test]
        private static void AGuestsCopyIsChargedAsFarAsItsPlayersOwn()
        {
            var own = new OwnBeats();
            own.Begins();
            var copy = new ToldBeats();
            copy.Begins(own.Word, 1);
            for (int i = 0; i < 5; i++) own.Beats();
            copy.Hear(own.Word, 1);
            int charges = 0;
            while (copy.IsBehind) { copy.Beat(); charges++; }
            T.Equal(5, charges, "all of them, before its own clock has given one");
            T.Check(!copy.MayBeat, "and none more by its own clock");
        }

        // held-casts-versus 2026-12-29_22-25-47, 53.0 s: five charges and three shots on the host, five and two on the guest, whose clock still charged as the first shot was told.
        [Test]
        private static void AClockThatStillChargesUsesUpNoShot()
        {
            const int Charges = 5;
            var own = new OwnBeats();
            own.Begins();
            var copy = new ToldBeats();
            copy.Begins(own.Word, 1);
            for (int i = 0; i < Charges - 1; i++) own.Beats();
            copy.Hear(own.Word, 1);
            while (copy.IsBehind) copy.Beat();
            own.Beats();
            copy.Hear(own.Word, 1);
            copy.Due();
            T.Check(copy.MayBeat && copy.IsNext(false, Charges), "the last charge");
            T.Check(!copy.IsNext(true, Charges), "a clock that is through does not shoot in its place");
            copy.Beat();
            own.Beats();
            copy.Hear(own.Word, 1);
            copy.Due();
            T.Check(copy.MayBeat && !copy.IsNext(false, Charges), "the ball is full: that beat shoots");
            T.Check(copy.IsNext(true, Charges) && copy.Owes, "and it is made up for in the same frame");
            T.Check(copy.IsNext(true, 0) && !copy.IsNext(false, 0), "a signature only shoots");
            var alone = new ToldBeats();
            alone.Begins(own.Word, 0);
            T.Check(alone.IsNext(true, Charges) && alone.IsNext(false, Charges), "without a word its own clock has to do");
        }

        [Test]
        private static void TheLastCastsBeatsAreNotThisOnes()
        {
            var own = new OwnBeats();
            own.Begins();
            for (int i = 0; i < 7; i++) own.Beats();
            own.LetsGo();
            var copy = new ToldBeats();
            copy.Begins(own.Word, 0); // the press came before the news of the new cast
            copy.Hear(own.Word, 0);
            T.Check(!copy.Owes && !copy.LetGo && copy.MayBeat, "old news: its own clock has to do");
            own.Begins();
            copy.Hear(own.Word, 1);
            T.Check(!copy.MayBeat && !copy.Owes, "now it knows");
            copy.Hear(5, 1); // a volley, cast after the ball
            T.Check(!copy.Owes, "that is not about beats");
            for (int i = 0; i < 100; i++) own.Beats();
            T.Equal(OwnBeats.Mark | OwnBeats.Most, (int)own.Word, "the count does not run into the marks");
        }

        // The press can wait here for the end of another cast. By then the ball was let go on its player's own screen, and no other word came any more.
        [Test]
        private static void ABallThatIsLetGoBeforeItsCopyBeginsHasItsBeats()
        {
            var own = new OwnBeats();
            var copy = new ToldBeats();
            byte casts = 0, last = 0;
            void Told()
            {
                casts = ToldBeats.Count(casts, last, own.Word);
                last = own.Word;
            }
            void Cast(int beats)
            {
                own.Begins();
                Told();
                for (int i = 0; i < beats; i++) { own.Beats(); Told(); Told(); }
            }
            Cast(4);
            copy.Begins(last, casts);
            for (int i = 0; i < 9; i++) copy.Due();
            int here = 0;
            while (copy.Owes) { copy.Beat(); here++; }
            T.Check(here == 4 && !copy.MayBeat, $"the first ball: {here} of 4");
            copy.Hear(last, casts);
            Cast(4); // as often as the one before: the word is the same again
            copy.Begins(last, casts);
            T.Check(copy.Owes && copy.MayBeat, "the second has beaten there");
            for (int i = 0; i < 9; i++) copy.Due();
            for (here = 0; copy.Owes; here++) copy.Beat();
            T.Check(here == 4 && !copy.MayBeat, $"the second ball: {here} of 4, and no fifth by the own clock");
            copy.Begins(last, casts);
            T.Check(!copy.Owes && copy.MayBeat, "a third of which nothing was heard: not the second's");
        }

        // The way of the release stands beside the beats, and until then that of the press does.
        [Test]
        private static void TheWayOfAReleaseIsKnownOnceItWentOffThere()
        {
            var own = new OwnBeats();
            own.Begins();
            own.Beats();
            T.Check(!HoldRule.WayIsBesideTheBeats(own.Word, true), "it still charges there");
            T.Check(HoldRule.WayIsBesideTheBeats(own.Word, false), "it went off there");
            T.Check(!HoldRule.WayIsBesideTheBeats(ToldShots.WordOfStep(1), false) && !HoldRule.WayIsBesideTheBeats(3, false) && !HoldRule.WayIsBesideTheBeats(0, false), "no word of beats");
        }

        // playthrough-earth 2026-12-29_20-50-34, 857.9 s: let go just as it was charged, two bursts on its player's screen and none on the host.
        [Test]
        private static void ASwingIsChargedWhereItsPlayersWas()
        {
            var charges = ChargeRule.Word(true, false);
            var charged = ChargeRule.Word(false, true);
            var plain = ChargeRule.Word(false, false);
            T.Check(ChargeRule.Of(true, false, charged, false) == ChargeRule.Verdict.Charged, "charged there, whatever the clock here says");
            T.Check(ChargeRule.Of(true, false, plain, false) == ChargeRule.Verdict.Plain, "let go too early there");
            T.Check(ChargeRule.Of(true, false, charges, false) == ChargeRule.Verdict.Wait && ChargeRule.Of(false, false, charged, false) == ChargeRule.Verdict.Wait, "still in its hand there, or not begun");
            T.Check(ChargeRule.Of(true, false, charges, true) == ChargeRule.Verdict.Game && ChargeRule.Of(false, false, plain, true) == ChargeRule.Verdict.Game, "not for ever");
            T.Check(ChargeRule.Of(false, true, plain, false) == ChargeRule.Verdict.Game, "there it has swung again: the word is of another one");
            T.Check(ChargeRule.Of(true, false, AimOptions.WindsUp, false) == ChargeRule.Verdict.Wait, "one bit alone is no charged swing");
        }

        // The same run, 909.0 s: 0.08 to 0.2 of a picture of 0.5 s is due 60 ms after it let go, and the frame had lasted 0.2 s.
        [Test]
        private static void ASwingThatWasDueInALongFrameStrikesBeforeTheNextBlow()
        {
            T.Check(ChargeRule.IsOverdue(0.11f, 0.2f, 0.5f, 1f, 0.2f), "due in that frame");
            T.Check(!ChargeRule.IsOverdue(0.11f, 0.2f, 0.5f, 1f, 0.033f), "a usual frame: the game's own time");
            T.Check(!ChargeRule.IsOverdue(0.02f, 0.2f, 0.5f, 1f, 0.06f), "long, but not long enough");
            T.Check(!ChargeRule.IsOverdue(0.11f, 0.2f, 0.5f, 0f, 0.2f), "its picture stands still");
        }

        [Test]
        private static void ACopyLetsGoWhenThePlayersOwnWizardDid()
        {
            const AimOptions windsUp = AimOptions.WindsUp, holds = AimOptions.Holds, nothing = AimOptions.None;
            T.Check(!HoldRule.LetsGo(true, false, holds, 0f) && !HoldRule.LetsGo(true, false, nothing, 0f), "held all along");
            T.Check(HoldRule.LetsGo(false, true, holds, 0f) && HoldRule.LetsGo(false, true, nothing, 0f), "let go, the usual way: at once");
            // 17-07-29, 193.8 s: the guest's own went off between the two presses.
            T.Check(HoldRule.LetsGo(true, true, nothing, 0f), "pressed again, but there it has gone off");
            // 16-07-33, 192.4 s: the guest's own looked only after the second press.
            T.Check(!HoldRule.LetsGo(false, true, windsUp, 0.9f), "between the two presses, and there it has not looked yet");
            T.Check(!HoldRule.LetsGo(true, true, windsUp, 0f) && !HoldRule.LetsGo(true, true, holds, 0f), "it charges there with the second press");
        }

        // spells-lightning 2026-12-30_10-44-02, 51.1 s: the last charge comes in the look that finds the button up, and is told with the input after that.
        [Test]
        private static void ACopyThatIsNotFullWaitsForTheLastCharge()
        {
            const AimOptions holds = AimOptions.Holds, nothing = AimOptions.None;
            T.Check(!HoldRule.LetsGo(false, true, holds, 0f, true), "the input with the released button does not know yet what that look gave");
            T.Check(HoldRule.LetsGo(false, true, nothing, 0.02f, true), "the next one does");
            T.Check(HoldRule.LetsGo(false, true, holds, 0f), "a full one goes off at once");
            T.Check(HoldRule.LetsGo(false, true, holds, HoldRule.LastChargeWaitSec, true), "no longer than that, whatever is lost on the way");
            T.Check(!HoldRule.LetsGo(true, false, holds, 9f, true), "it is held all along");
        }

        // spells-water 2026-12-30_06-33-00, 75.3 s: ice swords that went off charged, then a Water Ball. It was in the host's hand for 25 s. The inputs of that player, one after the other.
        [Test]
        private static void AHeldArcanaAfterAChargedSwingIsLetGo()
        {
            // As InputCapture puts them together: what a held arcana says, or else what the last swing left.
            AimOptions Says(AimOptions arcana, bool charges, bool wentOffCharged) => arcana != AimOptions.None ? arcana : ChargeRule.Word(charges, wentOffCharged);
            foreach (bool charged in new[] { false, true })
            {
                var afterSwing = Says(AimOptions.None, false, charged);
                T.Check(!HoldRule.IsInHand(afterSwing), "no held arcana is in the hand");
                var raises = Says(AimOptions.WindsUp, false, charged);
                T.Check(!HoldRule.LetsGo(true, false, raises, 0f) && !HoldRule.LetsGo(false, true, raises, 0f), "its arm is not up yet");
                T.Check(!HoldRule.LetsGo(true, false, Says(AimOptions.Holds, false, charged), 0f), "it charges");
                T.Check(HoldRule.LetsGo(false, true, Says(AimOptions.None, false, charged), 0f), "it went off, charged swing before it or not");
                T.Check(HoldRule.LetsGo(true, true, Says(AimOptions.None, false, charged), 0f), "also if the button is down again");
            }
            T.Check(HoldRule.LetsGo(false, true, AimOptions.WindsUp, HoldRule.LongestWaitSec), "whatever the word says, not for good");
        }

        [Test]
        private static void TheLastBoltFliesOnBothScreens()
        {
            FanCount After(int bolts)
            {
                var fan = new FanCount();
                for (int i = 0; i < bolts; i++) fan.Shoots();
                return fan;
            }
            // 17-07-29, 138.2 s: the ball ended 0.121 s after the 13th bolt on the guest, 0.131 s on the host.
            foreach (float since in new[] { 0.115f, 0.121f, 0.125f })
                T.Check(After(13).OneMore(since, false) && After(13).OneMore(since, true), $"{since} s: nearly due");
            T.Check(!After(14).OneMore(0.005f, false) && !After(14).OneMore(0.005f, true), "it has just flown");
            T.Check(!After(24).OneMore(0.12f, false) && !After(0).OneMore(0.12f, false), "no more than the game's, and none before the first");
            var guest = After(6);
            T.Check(guest.OneMore(0.08f, true) && !After(6).OneMore(0.08f, false), "in doubt a guest has one too many");
            guest.Shoots();
            guest.HostHad(6);
            T.Equal(1, guest.TooMany, "it goes out");
            var told = After(6);
            told.HostHad(6);
            T.Check(!told.OneMore(0.12f, true) && told.TooMany == 0, "the host's ball ended first");
            told = After(5);
            told.HostHad(6);
            T.Check(told.OneMore(0.01f, true), "and had one more");
            told = After(5);
            T.Check(!told.OneMore(0.01f, true) && told.Missing == 0, "nothing is known of the host's yet");
            told.Ends(1f);
            told.HostHad(8);
            T.Check(told.Missing == 3 && told.TooMany == 0, "the host's ball flew on: three are still to come");
            told = After(20);
            told.HostHad(byte.MaxValue);
            T.Equal(FanCount.Most - 20, told.Missing, "no word of a host makes more than the game's 24");
        }

        // spells-lightning 2026-12-28_08-04-12, 300.7 s: the host's bolt met its wall in the frame in which the ball ended, the guest's 14 ms after it.
        [Test]
        private static void ABoltSendsLightningBackWhereTheHostsDid()
        {
            int streams = FanCount.WithStream(FanCount.WithStream(0, 0), FanCount.Most - 1);
            T.Equal(streams, FanCount.WithStream(FanCount.WithStream(streams, FanCount.Most), -1), "no bolt of a ball");
            var over = new ShotTarget { Caster = 1, Kind = ShotTarget.FanOver, Index = 13, Target = 1, Streams = streams };
            var word = ShotTargetWire.Read(ShotTargetWire.Write(over));
            var fan = new FanCount(1);
            for (int i = 0; i < 13; i++) fan.Shoots();
            T.Check(!fan.HostStreamed(0), "nothing is known yet");
            fan.HostHad(word.Index, word.Streams);
            T.Equal(streams, word.Streams, "all 24 go over the wire");
            for (int bolt = -1; bolt <= 32; bolt++)
                T.Equal(bolt == 0 || bolt == FanCount.Most - 1, fan.HostStreamed(bolt), "bolt " + bolt);
        }

        // spells-lightning 2026-12-29_22-27-16, 136.8 s: from (5.68, 28.06) to the ball a corner of the wall was in the way on the host, and just not on the guest.
        [Test]
        private static void ABoltAsksTheHostWhereItsLightningIsInDoubt()
        {
            foreach (var (what, distance, free, one, other, doubt) in new[]
            {
                ("a free way", 11.4f, true, true, true, false), ("behind a wall", 11.4f, false, false, false, false),
                ("free, a corner beside it", 11.4f, true, true, false, true), ("a corner in it", 11.4f, false, false, true, true),
                ("at the end of its reach", 15.8f, true, true, true, true), ("just out of reach", 16.2f, true, true, true, true),
                ("there, but behind a wall", 15.8f, false, false, false, false), ("out of reach", 17f, true, false, true, false),
            })
                T.Equal(doubt, FanCount.IsInDoubt(distance, FanCount.GuestAside, free, one, other), what);
            T.Check(FanCount.HostAside > FanCount.GuestAside, "the host tells wherever a guest waits");

            var fan = new FanCount(1);
            fan.HostStreams(4);
            T.Check(fan.HostStreamed(4) && !fan.HostStreamed(5) && !fan.IsTold, "the word about one bolt says nothing about the ball");
            fan.HostHad(9, FanCount.WithStream(0, 6));
            T.Check(fan.HostStreamed(4) && fan.HostStreamed(6), "and is kept as the ball ends");
            var word = ShotTargetWire.Read(ShotTargetWire.Write(new ShotTarget { Caster = 1, Kind = ShotTarget.FanStream, Cast = 9, Index = 4, Target = 1 }));
            T.Check(word.Kind == ShotTarget.FanStream && word.Index == 4 && word.Cast == 9, "over the wire");
        }

        // soak-versus-4p 2026-12-30_08-25-10, 420.1 s: four of the seven bolts of an enhanced Thunder Fan sent lightning back on the host, two on its player's own screen.
        [Test]
        private static void EachBoltOfBothFansIsTold()
        {
            const int inFirst = 3, inSecond = 4;
            var numbers = new HashSet<int>();
            foreach (bool first in new[] { true, false })
                for (int i = 0; i < (first ? inFirst : inSecond); i++) numbers.Add(FanCount.FirstOf(first) + i);
            T.Check(numbers.Count == inFirst + inSecond, "no two bolts have one number");
            T.Check(!numbers.Contains(FanCount.Most), "all of them can be told");
            var fan = new FanCount(1, 9);
            fan.Ends(5f);
            T.Check(FanCount.Meant(new List<FanCount> { fan }, 1, 9, 6f) == fan, "it is kept for the words about it");
            foreach (int number in numbers)
            {
                T.Check(!fan.HostStreamed(number), "not told yet: " + number);
                var word = ShotTargetWire.Read(ShotTargetWire.Write(new ShotTarget { Caster = 1, Kind = ShotTarget.FanBack, Cast = 9, Index = (byte)number, Target = 1 }));
                fan.HostStreams(word.Index);
                T.Check(word.Kind == ShotTarget.FanBack && fan.HostStreamed(number), "told: " + number);
            }
        }

        [Test]
        private static void TheHostsCountGoesToTheBallThatItIsAbout()
        {
            var first = new FanCount(1);
            var balls = new List<FanCount> { first, new FanCount(2) };
            T.Check(FanCount.Meant(balls, 0, 0, 5f) == null, "a wizard without a ball");
            T.Check(FanCount.Meant(balls, 1, 0, 5f) == first, "one that still flies");
            first.Ends(5f);
            T.Check(FanCount.Meant(balls, 1, 0, 5.5f) == first, "one that has ended here first");
            first.HostHad(0);
            T.Check(first.IsTold, "told, also of none");
            T.Check(FanCount.Meant(balls, 1, 0, 5.6f) == null, "the next ball ended on the host before it exists here: its word waits");
            var second = new FanCount(1);
            balls.Add(second);
            T.Check(FanCount.Meant(balls, 1, 0, 5.7f) == second, "and goes to it, not to the one before");
            second.Ends(6f);
            T.Check(FanCount.Meant(balls, 1, 0, 6f + FanCount.ForgetSec + 0.1f) == null, "no word came about it: it does not take the next one's");
        }

        // The host refused the first of two casts: no word came about its ball, and it took that of the second.
        [Test]
        private static void ABallThatTheHostNeverHadTakesNoWord()
        {
            FanCount refused = new FanCount(1, 7), next = new FanCount(1, 9);
            var balls = new List<FanCount> { refused, next };
            refused.Ends(5f);
            T.Check(FanCount.Meant(balls, 1, 9, 6f) == next, "the word names the cast");
            T.Check(FanCount.Meant(balls, 1, 8, 6f) == null, "a ball that is not here yet");
        }

        [Test]
        private static void TheHostsCountSaysWhatIsMissingOrTooMany()
        {
            var count = new HostsCount();
            T.Check(!count.IsKnown && count.TooMany(5) == 0 && count.Missing(5) == 0, "not known yet");
            count.HostHad(3);
            T.Check(count.IsKnown && count.TooMany(5) == 2 && count.Missing(5) == 0, "two too many");
            T.Check(count.TooMany(1) == 0 && count.Missing(1) == 2, "two are missing");
            count.HostHad(0);
            T.Check(count.IsKnown && count.TooMany(1) == 1, "the host had none");
        }
    }
}
