// Guest: when the own wizard and an enemy pass through each other.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class OverlapTests
    {
        [Test]
        private static void OnlyBodiesDeepInEachOtherPassUntilTheyAreApart()
        {
            T.Check(!Overlap.Passes(false, 0.5f), "apart");
            T.Check(!Overlap.Passes(false, -0.02f), "they touch: an enemy stays solid");
            T.Check(!Overlap.Passes(false, -0.1f), "a knight walks into a wizard");
            T.Check(Overlap.Passes(false, -0.8f), "the wizard landed on it");
            T.Check(Overlap.Passes(true, -0.1f), "nearly out: pushed now, it would go to the side it is on");
            T.Check(!Overlap.Passes(true, 0.01f), "apart again: solid");
            T.Check(Overlap.Passes(false, 0.05f, led: true) && Overlap.Passes(true, 0.05f, led: true), "led back: no body stops it");
            T.Check(!Overlap.Passes(false, 0.5f, led: true), "a body out of its way stays solid");
            T.Check(Overlap.WizardsPass(false, 0.05f, led: true), "two wizards, one is led back");
            T.Check(!Overlap.WizardsPass(false, 0.5f, led: true), "two wizards, not in each other's way");
            T.Check(!Overlap.WizardsPass(false, -0.8f, led: false), "two wizards put on one spot push each other apart, as on the host");
            T.Check(Overlap.WizardsPass(true, -0.1f, led: false), "two wizards, not yet out of each other");
            T.Check(!Overlap.WizardsPass(true, 0.01f, led: false), "two wizards, apart again: solid");
        }

        // The super coffin's block on a stunned wizard in a corner: enemies-super-1 2027-01-02_08-31-20, 56.1 s.
        [Test]
        private static void WhoGoesWithTheHostsPassesThroughAThingAndIsNotLetWalkOnThroughIt()
        {
            T.Check(Overlap.PassesThing(false, -0.53f, true), "the block came down on a stunned wizard");
            T.Check(Overlap.PassesThing(false, 0.05f, true) && !Overlap.PassesThing(false, 0.5f, true), "only what is in its way");
            T.Check(!Overlap.PassesThing(false, -0.53f, false), "one that stands there by itself is pushed, as on the host");
            T.Check(Overlap.PassesThing(true, -0.53f, false), "the stun is over while it is in the block: nothing throws it out");
            T.Check(!Overlap.PassesThing(true, -0.01f, false), "it only rests against it: solid, or it would walk through");
            T.Check(!Overlap.PassesThing(true, 0.02f, false), "beside it: solid");
        }

        // The box of a block, 1.5 by 0.75, and feet of 0.25.
        [Test]
        private static void WhoStillPassesThroughAThingIsHeldUpWhereTheHostsIs()
        {
            float x = 8f, y = 3f;
            T.Check(Overlap.StopsAtBox(ref x, ref y, -0.25f, 0.4f, 0f, 0f, 1.5f, 0.75f, 0.25f) && Math.Abs(x) < 0.001f && y == 3f, $"against its side: it slides along ({x}|{y})");
            x = -8f; y = 0f;
            T.Check(!Overlap.StopsAtBox(ref x, ref y, -0.2f, 0.4f, 0f, 0f, 1.5f, 0.75f, 0.25f) && x == -8f, "away from it");
            x = 8f; y = 0f;
            T.Check(!Overlap.StopsAtBox(ref x, ref y, -1f, 0.4f, 0f, 0f, 1.5f, 0.75f, 0.25f) && x == 8f, "the host's has not come to it yet");
            T.Check(!Overlap.StopsAtBox(ref x, ref y, 0.7f, 0.4f, 0f, 0f, 1.5f, 0.75f, 0.25f) && x == 8f, "the host's is in the middle of it too");
        }

        // The ring around the earth boss: playthrough-rush 2026-12-29_02-56-24, 176.5 s.
        [Test]
        private static void WhoStandsWhereAPillarRisesPassesThroughItAndItsNeighbours()
        {
            T.Check(Overlap.PassesRising(false, false, -0.4f, 0f), "it rises in the wizard");
            T.Check(Overlap.PassesRising(false, false, 0.25f, 0.05f), "just beside: the host's may stand in it");
            T.Check(!Overlap.PassesRising(false, false, 1f, 0f), "it rises elsewhere");
            T.Check(!Overlap.PassesRising(false, false, -0.05f, 0.5f), "somebody walks against one that stands: solid, as on the host");
            T.Check(Overlap.PassesRising(false, true, -0.1f, 0.5f), "on its way to the host's place, through the next one of the ring");
            T.Check(Overlap.PassesRising(true, true, 0.25f, 0.9f), "in the middle of the ring");
            T.Check(!Overlap.PassesRising(true, true, 0.31f, 0.9f), "clear of it: solid again");
        }

        // fault-dropout-8s-on-death-rejoin 2026-12-29_15-26-45, 35.4 s: eight pillars 1.25 units around the middle, each with a radius of 0.75, and feet of 0.35.
        // Whoever walks to the middle from outside comes as far as the edge of the first pillar, or into the notch between two.
        [Test]
        private static void WhoPassesThroughARingDoesNotWalkIntoIt()
        {
            const float Reach = 1.1f, Speed = 8f, Step = 1f / 60f;
            foreach (int angle in new[] { 0, 10, 22, 23, 45, 70, 100, 200, 300 })
            {
                double way = angle * System.Math.PI / 180;
                float atX = (float)(2.5 * System.Math.Cos(way)), atY = (float)(2.5 * System.Math.Sin(way)), nearest = 9f;
                for (int step = 0; step < 60; step++)
                {
                    float far = (float)System.Math.Sqrt(atX * atX + atY * atY), x = -Speed * atX / far, y = -Speed * atY / far;
                    var toX = new float[8];
                    var toY = new float[8];
                    var reach = new float[8];
                    int count = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        float dx = (float)(1.25 * System.Math.Cos(i * System.Math.PI / 4)) - atX, dy = (float)(1.25 * System.Math.Sin(i * System.Math.PI / 4)) - atY;
                        if (System.Math.Sqrt(dx * dx + dy * dy) > Reach + Overlap.Touches) continue;
                        toX[count] = dx;
                        toY[count] = dy;
                        reach[count++] = Reach;
                    }
                    if (count > 0) Overlap.StopsAtPillars(ref x, ref y, toX, toY, reach, count);
                    atX += x * Step;
                    atY += y * Step;
                    nearest = System.Math.Min(nearest, (float)System.Math.Sqrt(atX * atX + atY * atY));
                }
                T.Check(nearest > 1.9f, $"from {angle} degrees it came to {nearest} units from the middle, the host's to 2.1 or more");
            }
            float awayX = 8f, awayY = 0f;
            T.Check(!Overlap.StopsAtPillars(ref awayX, ref awayY, new[] { -1f }, new[] { 0f }, new[] { Reach }, 1) && awayX == 8f, "away from it nothing holds it");
        }

        // fault-lossy-5 2026-12-30_00-18-43, 69.8 to 70.2 s: three wizards ran into the notch between two pillars of the ring around the earth boss, and the host's stood there. The guests'
        // went on beside the second pillar at 2.5 units a second, were taken back and shook, the own one 17 times in half a second.
        [Test]
        private static void WhoIsHeldInANotchStandsThereToo()
        {
            foreach (float lineSec in new[] { 0.01f, 0.035f, 0.1f })
                foreach (float beside in new[] { -0.3f, 0f, 0.3f })
                    foreach (float angle in new[] { 90f, 100f, 107f, 113.5f, 120f, 132f })
                    {
                        var (off, shakes) = InTheNotch(angle, lineSec, beside);
                        T.Check(off < 0.06f && shakes.Count == 0, $"at {angle} degrees, line {lineSec} s, {beside} beside at first: {off:0.00} units off, {shakes.Count} steps back");
                    }
        }

        // moved-aside 2027-01-02_06-18-45, 113.5 s: the physics of the game pushed the host's own wizard to and fro there, and the copy went after it.
        [Test]
        private static void ACopyInANotchGoesAfterAHostThatTrembles()
        {
            int after = 0;
            foreach (float lineSec in new[] { 0.01f, 0.035f })
                foreach (float angle in new[] { 90f, 113.5f, 132f })
                {
                    var (off, shakes) = InTheNotch(angle, lineSec, 0f, 0.04f);
                    after += shakes.WithHost;
                    T.Check(off < 0.1f && shakes.Count == 0, $"at {angle} degrees, line {lineSec} s: {off:0.00} units off, {shakes.Count} steps back of its own, {shakes.WithHost} after the host's");
                }
            T.Check(after > 10, $"it does go after the host's: {after} steps back");
        }

        // What in-a-notch of moved-aside counts. The fault's steps were as small as those of the game's own trembling, so their size does not tell them apart.
        [Test]
        private static void OnlyAStepBackAfterTheHostsIsNoStepBack()
        {
            foreach (var (what, follows, hostUntil, least, most) in new[]
            {
                ("a copy shakes, the host's stands", true, 0, 20, 24),
                ("an own wizard shakes, the host's stands", false, 0, 20, 24),
                ("an own wizard shakes, the host's trembles too", false, 24, 20, 24),
                ("a copy shakes as the host's trembles", true, 24, 0, 2),
                ("a copy shakes on after the host's came to rest", true, 8, 8, 11),
            })
            {
                var steps = new StepsBack();
                for (int i = 0; i < 25; i++)
                    steps.Look(i / 60f, i % 2 * 0.015f, 0f, i <= hostUntil ? i % 2 * 0.03f : 0f, 0f, follows, true);
                T.Check(steps.Count >= least && steps.Count <= most, $"{what}: {steps.Count} steps back, {least} to {most} expected, {steps.WithHost} after the host's");
            }
        }

        // The farthest from the host's in the last half second, and how often it went against its way there.
        private static (float Off, StepsBack Shakes) InTheNotch(float angle, float lineSec, float beside, float trembles = 0f)
        {
            const float Reach = 1.1f, Tick = 0.01f, Speed = 8f;
            var pillars = new[] { new Vector2(0f, -1.25f), new Vector2(0.884f, -0.884f) };
            var notch = new Vector2(0.821f, -1.982f); // 1.1 from both
            var way = new Vector2((float)Math.Cos(angle * Math.PI / 180), (float)Math.Sin(angle * Math.PI / 180));
            Vector2 hosts = new Vector2(notch.x - 3f * way.x, notch.y - 3f * way.y), here = new Vector2(hosts.x + beside, hosts.y), before = hosts;
            var path = new CopyPath();
            var news = new Queue<(float At, ushort Seq, Vector2 Place)>();
            float worst = 0f;
            var shakes = new StepsBack();
            var heard = hosts;
            int late = (int)(lineSec / Tick + 0.5f);
            for (int tick = 0; tick < 120; tick++)
            {
                float now = tick * Tick;
                hosts = Far(notch, hosts) <= Speed * Tick ? notch : new Vector2(hosts.x + way.x * Speed * Tick, hosts.y + way.y * Speed * Tick);
                if (Far(notch, hosts) < trembles) hosts = new Vector2(notch.x + (tick % 4 < 2 ? trembles / 2f : -trembles / 2f), notch.y);
                news.Enqueue((now + lineSec, (ushort)(100 + tick * 60 / 100), hosts));
                path.Record((ushort)(100 + Math.Max(0, tick - late) * 60 / 100), here, now, false, false);
                while (news.Count > 0 && news.Peek().At <= now)
                {
                    var one = news.Dequeue();
                    if (path.Hear(one.Seq, one.Place, Far(one.Place, before) == 0f, here, now) == CopyPath.Answer.Place) here = one.Place;
                    before = heard = one.Place;
                }
                float x = way.x * Speed, y = way.y * Speed;
                float[] toX = new float[2], toY = new float[2], reach = new float[2];
                int count = 0;
                foreach (var pillar in pillars)
                {
                    var to = new Vector2(pillar.x - here.x - path.Left.x, pillar.y - here.y - path.Left.y); // as RisingPillars.WalksAgainst
                    if (Far(to, new Vector2(0f, 0f)) > Reach + Overlap.Touches) continue;
                    (toX[count], toY[count]) = (to.x, to.y);
                    reach[count++] = Reach;
                }
                if (count > 0) Overlap.StopsAtPillars(ref x, ref y, toX, toY, reach, count);
                var back = path.TakeBack(Tick, (float)Math.Sqrt(x * x + y * y));
                float stepX = x * Tick + back.x, stepY = y * Tick + back.y;
                here = new Vector2(here.x + stepX, here.y + stepY);
                if (trembles == 0f || tick % 2 == (late + 1) % 2) // the copy goes 0.006 units in a step of the physics, and a picture has one or two of them: 0.012 counts
                    shakes.Look(now, here.x, here.y, heard.x, heard.y, true, tick >= 70);
                if (tick >= 70) worst = Math.Max(worst, Far(here, notch));
            }
            return (worst, shakes);
        }

        private static float Far(Vector2 a, Vector2 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

        // spells-water 2026-12-28_17-18-59, 166.2 s: a friend's Creeping Tendril threw its wizard through a knight that stopped the host's.
        [Test]
        private static void AnEnemyInTheSamePlaceStillStopsALunge()
        {
            foreach (var (what, x, y, toX, toY, leftX, leftY) in new[]
            {
                ("straight at it", 32f, 0f, 0.55f, 0f, 0f, 0f), ("past it", 32f, 0f, 0.4f, 0.4f, 14.22f, -15.9f), ("deeper, on the same way", 32f, 0f, 0.1f, 0.4f, 14.22f, -15.9f), ("by its edge", 32f, 0f, 0.1f, 0.61f, 32f, 0f),
                ("away from it", 32f, 0f, -0.55f, 0f, 32f, 0f), ("a run", 8f, 0f, 0.55f, 0f, 8f, 0f), ("on its very middle", 32f, 0f, 0f, 0f, 32f, 0f)
            })
            {
                float nowX = x, nowY = y;
                bool stops = Overlap.Stops(ref nowX, ref nowY, toX, toY, 0.6f);
                T.Check(System.Math.Abs(nowX - leftX) < 0.01f && System.Math.Abs(nowY - leftY) < 0.01f && stops == (leftX != x), $"{what}: {nowX}, {nowY}");
            }
        }

        // moved-aside 2026-12-28_23-18-31, 106 s: the host's wizard slid 0.22 units along the knight, the copy, half a unit deeper in it, a whole one round it.
        [Test]
        private static void OneThatIsDeepInTheEnemySlidesAsFarAsTheHosts()
        {
            const float Reach = 0.6f, Speed = 15f, Step = 0.0006f;
            foreach (float deep in new[] { 0.35f, 0.15f })
            {
                float x = -deep, y = 0f, angle = (float)System.Math.Asin(0.05 / Reach); // the knight's middle is 0.05 higher than the wizard's
                for (int step = 0; step < 120; step++) // 1.08 units of its way, as in that run
                {
                    float vx = Speed, vy = 0f;
                    Overlap.Stops(ref vx, ref vy, -x, 0.05f - y, Reach);
                    x += vx * Step;
                    y += vy * Step;
                    angle += Speed * (float)System.Math.Sin(angle) / Reach * Step;
                }
                float host = 0.05f - Reach * (float)System.Math.Sin(angle);
                T.Check(System.Math.Abs(y - host) < 0.02f && host < -0.1f, $"{deep} before its middle: slid to {y}, the host's to {host}");
                T.Check(System.Math.Abs(x + deep) < 0.1f, $"{deep} before its middle: at {x}");
            }
        }

        // playthrough-rush 2026-12-28_23-44-41, 313.4 s: the second Wind Slash of a friend stepped through the air boss, and the copy slid back 0.8 units.
        [Test]
        private static void InACastTheStepOfASwingIsStoppedToo()
        {
            foreach (var (what, casts, hostsApart, speed, stopped) in new[]
            {
                ("a swing, the host's touches it", true, 0.02f, 9f, true), ("a swing, the host's is in it too", true, -0.2f, 9f, true),
                ("a swing, the host's has some way to go", true, 0.5f, 9f, false), ("a run, the host's touches it", true, 0.02f, 8f, true), ("a run, the host's has some way to go", true, 0.5f, 8f, false), ("neither", false, 0.02f, 8f, false),
                ("a lunge, wherever the host's is", true, 0.5f, 32f, true), ("it nearly stands", true, 0f, 0.5f, false)
            })
            {
                float x = speed, y = 0f;
                T.Check(Overlap.Stops(ref x, ref y, 0.55f, 0f, 0.6f, Overlap.StopsFrom(casts, hostsApart)) == stopped && (x == 0f) == stopped, what);
            }
            // Past the middle it slides along as a lunge does, only slower.
            float swingX = 9f, swingY = 0f, lungeX = 32f, lungeY = 0f;
            T.Check(Overlap.Stops(ref swingX, ref swingY, 0.1f, 0.4f, 0.6f, Overlap.StopsFrom(true, 0f)) && Overlap.Stops(ref lungeX, ref lungeY, 0.1f, 0.4f, 0.6f), "both are stopped");
            T.Check(System.Math.Abs(swingX / 9f - lungeX / 32f) < 0.001f && System.Math.Abs(swingY / 9f - lungeY / 32f) < 0.001f && swingY < 0f, "both slide the same way");
        }

        // leap-strike 2026-12-27_21-55-51: lancers that died in their leap took the guest's own wizard along for three units.
        [Test]
        private static void ADeadBodyOnItsLastWayPushesNobody()
        {
            foreach (float apart in new[] { 3f, 0f, -0.1f, -0.8f })
                foreach (bool passes in new[] { false, true })
                    T.Check(Overlap.Passes(passes, apart, glides: true), $"{apart} apart, passes already: {passes}");
            T.Check(Overlap.Passes(true, -0.1f), "it has come to rest on the wizard");
        }

        // leap-strike 2027-01-02_10-25-52, 46.0 s: a blow met a lancer in its leap. The host's had passed the wizards, the copy was three units behind it and solid at once.
        [Test]
        private static void OneThatABlowStoppedIsBehindUntilItsBodyIsThere()
        {
            const float Frame = 1f / 120f, Fast = 19f;
            const int Hit = 30, Every = 6; // a message each 0.05 s
            foreach (float late in new[] { 0f, 0.15f })
                for (int phase = 0; phase < Every; phase++)
                {
                    EnemyTrack? track = null;
                    ushort tick = 0;
                    float there = 0f, freeAt = -1f;
                    bool was = true;
                    for (int i = 0; i < 90; i++)
                    {
                        float now = i * Frame, host = System.Math.Min(i, Hit) * Frame * Fast;
                        if ((i + phase) % Every == 0)
                        {
                            var entry = new EnemyStateEntry { Id = 1, State = i >= Hit ? "Hurt" : "Leap", StateSeq = (byte)(i >= Hit ? 8 : 7), X = host, Hp = 1, MaxHp = 1 };
                            if (track == null) track = new EnemyTrack(tick++, entry, now);
                            else track.Receive(tick++, entry, now);
                        }
                        there = System.Math.Max(there, host);
                        if (track == null || i < Hit) continue; // the word of the blow is here at once, before a message knows of it
                        bool behind = track.IsBefore(8, now - late);
                        track.PositionAt(now - late, out float x, out _);
                        T.Check(behind || there - x < 0.01f, $"{late} late, phase {phase}, {i}: {there - x} short of it and solid");
                        T.Check(was || !behind, "once there it stays so");
                        if (was && !behind) freeAt = now - Hit * Frame;
                        was = behind;
                    }
                    T.Check(!was && freeAt >= late && freeAt <= late + 2 * EnemyTrack.SendInterval + 2 * Frame, $"{late} late, phase {phase}: solid again after {freeAt}");
                }
        }

        // moved-aside 2026-12-29_21-07-13, 137.3 s: the host's had slid 0.24 aside before the copy struck.
        [Test]
        private static void ACopyThatCastsLateSlidesNoFurtherThanTheHosts()
        {
            var place = new CastPlace();
            place.Hear(-0.65f, 38f, false, 10f);
            place.Since(10f, out float x, out float y);
            T.Check(x == 0f && y == 0f, "nothing yet");
            place.Hear(-0.53f, 37.76f, true, 10.05f);
            place.Since(10.06f, out x, out y);
            T.Check(System.Math.Abs(x - 0.12f) < 0.001f && System.Math.Abs(y + 0.24f) < 0.001f, $"it has come {x}, {y}");
            float Slides(float toX, float toY)
            {
                float speedX = 30f, speedY = 0f;
                T.Check(Overlap.Stops(ref speedX, ref speedY, toX, toY, 0.7f), "it is stopped");
                return (float)System.Math.Sqrt(speedX * speedX + speedY * speedY);
            }
            float asTheHosts = Slides(0.65f, 0.1f);
            T.Check(System.Math.Abs(Slides(0.53f + x, 0.34f + y) - asTheHosts) < 0.01f, "as the host's");
            T.Check(Slides(0.53f, 0.34f) > 2f * asTheHosts, "from where the host's is now it would slide much faster");
            place.Since(10f + CastPlace.LateSec, out x, out y);
            T.Check(x == 0f && y == 0f, "a long cast can have turned");
            place.Hear(5f, 5f, false, 11f);
            place.Clear();
            place.Since(11f, out x, out y);
            T.Check(x == 0f && y == 0f, "forgotten");
        }
    }
}
