// Network/GoneSweep.cs
using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class GoneSweepTests
    {
        private sealed class Thing { public bool Gone; }

        private delegate void Made(int level);

        // A match in versus is one level: half an hour, some shots a second, and nothing but the sweep lets go of them.
        [Test]
        private static void ListsStayShortWhileALevelLasts()
        {
            var sweep = new GoneSweep();
            var byThing = new Dictionary<Thing, int>();
            var bySeed = new Dictionary<int, Thing>();
            var set = new HashSet<Thing>();
            var list = new List<Thing>();
            sweep.Add(byThing, (thing, _) => thing.Gone);
            sweep.Add(bySeed, (_, thing) => thing.Gone);
            sweep.Add(set, thing => thing.Gone);
            sweep.Add(list, thing => thing.Gone);
            var stays = new Thing();
            var flying = new Queue<Thing>();
            byThing[stays] = -1;
            bySeed[-1] = stays;
            set.Add(stays);
            list.Add(stays);
            int most = 0;
            for (int i = 0; i < 30 * 60 * 10; i++) // ten a second, each flies for a second
            {
                var shot = new Thing();
                byThing[shot] = i;
                bySeed[i] = shot;
                set.Add(shot);
                list.Add(shot);
                flying.Enqueue(shot);
                if (flying.Count > 10) flying.Dequeue().Gone = true;
                sweep.Step(i / 10f);
                foreach (var one in flying) T.Check(byThing.ContainsKey(one) && set.Contains(one), "what flies stays");
                most = Math.Max(most, Math.Max(Math.Max(byThing.Count, bySeed.Count), Math.Max(set.Count, list.Count)));
            }
            T.Check(most <= 2 * GoneSweep.RoundSec * 10 + 20, $"{most} at most in one list");
            T.Check(byThing.ContainsKey(stays) && bySeed.ContainsKey(-1) && set.Contains(stays) && list.Contains(stays), "the one that lives is there");
            T.Check(sweep.LetGo > 4 * 17000, $"{sweep.LetGo} let go");
        }

        // AttackDice.GoneShot: the host's word about a shot can come after it has ended here.
        [Test]
        private static void WhatHasJustEndedIsStillThere()
        {
            for (int start = 0; start < 60; start++)
            {
                var sweep = new GoneSweep();
                var all = new Dictionary<int, Thing> { { 1, new Thing() } };
                sweep.Add(all, (_, thing) => thing.Gone);
                float wentAt = -1f;
                for (float now = start; all.Count > 0 && now < 300f; now += 0.5f)
                {
                    if (now >= 60f && wentAt < 0f)
                    {
                        all[1].Gone = true;
                        wentAt = now;
                    }
                    sweep.Step(now);
                    if (all.Count == 0) T.Check(now - wentAt >= GoneSweep.RoundSec && now - wentAt <= 2 * GoneSweep.RoundSec + 1f, $"after {now - wentAt} s");
                }
                T.Equal(0, all.Count, "it goes");
            }
        }

        [Test]
        private static void AListIsLookedThroughOnceARoundAlsoIfItWasGivenTwice()
        {
            var sweep = new GoneSweep();
            var all = new List<Thing> { new Thing() };
            int looks = 0;
            for (int i = 0; i < 2; i++)
                sweep.Add(all, _ =>
                {
                    looks++;
                    return false;
                });
            for (int frame = 0; frame < 60 * 60 * 5; frame++) sweep.Step(frame / 60f);
            T.Equal(10, looks, "looks in five minutes");
        }

        // Every small map of the game asks to hear of each new level, and none ever stops.
        [Test]
        private static void HandlersOfThingsThatAreGoneGo()
        {
            int heard = 0;
            Made? handlers = null;
            var maps = new List<Thing>();
            for (int i = 0; i < 5; i++)
            {
                var map = new Thing { Gone = i < 4 };
                maps.Add(map);
                handlers += new Made(new Ear { Map = map, Hears = () => heard++ }.Hear);
            }
            Made own = _ => heard += 100;
            handlers += own;
            handlers = (Made?)GoneSweep.Without(handlers, target => target is Ear ear && ear.Map.Gone);
            handlers!(1);
            T.Equal(101, heard, "the last map and the mod's own handler");
            T.Check(GoneSweep.Without(null, _ => true) == null, "no handlers at all");
            T.Check(GoneSweep.Without(new Made(new Ear { Map = maps[0] }.Hear), _ => true) == null, "all of them gone");
        }

        private sealed class Ear
        {
            public Thing Map = null!;
            public Action Hears = () => { };
            public void Hear(int level) => Hears();
        }

        // What an arena does: every round makes helpers anew, and nothing but the sweep takes them out (EnemyStateSync._byFsm held those of all rounds, 73 MB).
        [Test]
        private static void FiftyRoundsHoldNoMoreThanTheLastTwo()
        {
            var byFsm = new Dictionary<object, int>();
            var passing = new List<KeyValuePair<object, int>>(); // of a struct
            var sweep = new GoneSweep();
            int round = 0, most = 0;
            sweep.Add(byFsm, (_, of) => of < round);
            sweep.Add(passing, one => one.Value < round);
            for (; round < 50; round++)
            {
                for (int i = 0; i < 20; i++) { byFsm[new object()] = round; passing.Add(new KeyValuePair<object, int>(new object(), round)); }
                for (int second = 0; second < 40; second++) sweep.Step(round * 40f + second);
                most = System.Math.Max(most, System.Math.Max(byFsm.Count, passing.Count));
            }
            T.Check(most <= 80, $"{most} of 1000 were there at once");
        }

        [Test]
        private static void ShotBirthsLetGoOfWhatWasNeverAnnounced()
        {
            var births = new ShotBirths<object>();
            object gone = new object(), here = new object();
            births.Made(gone);
            births.Made(here);
            births.Settle(shot => ReferenceEquals(shot, gone));
            births.LetGo(shot => ReferenceEquals(shot, gone));
            T.Equal(ShotStage.Begun, births.StageOf(gone), "the gone one");
            T.Equal(ShotStage.Unbegun, births.StageOf(here), "the one that is there");
        }
    }
}
