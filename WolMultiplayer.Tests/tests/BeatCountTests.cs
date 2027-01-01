using System;
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // A boss or an enemy dies in the middle of an attack, and a guest's copy that is a little behind makes as many parts as the host's boss did.
    internal static class BeatCountTests
    {
        private const float Step = 1f / 60f; // the game's clocks move with the physics step

        // The game's ChaosStopwatch, as far as an attack uses it.
        private sealed class Clocks
        {
            private sealed class One { public float End, Every; public int Left, Ready; }
            private readonly Dictionary<int, One> _all = new Dictionary<int, One>();
            private int _last;
            private float _now;
            public float Now => _now;

            public int Begin(float sec) { _all[++_last] = new One { End = _now + sec }; return _last; }
            public int Every(float sec, int times) { _all[++_last] = new One { End = _now + sec, Every = sec, Left = times }; return _last; }
            public bool Runs(int id) => _all.ContainsKey(id);
            public int Ready(int id) => Runs(id) ? _all[id].Ready : 0;
            public int Unused(int id) => Runs(id) ? _all[id].Ready + _all[id].Left : 0;
            public bool Use(int id) { if (Ready(id) == 0) return false; _all[id].Ready--; return true; }

            public void MoveTo(float now)
            {
                _now = now;
                foreach (int id in new List<int>(_all.Keys))
                {
                    var one = _all[id];
                    if (one.Every == 0f) { if (one.End <= now) _all.Remove(id); }
                    else if (one.Left > 0) { if (one.End <= now) { one.End += one.Every; one.Left--; one.Ready++; } }
                    else if (one.Ready == 0) _all.Remove(id);
                }
            }
        }

        private abstract class Attack
        {
            public readonly Clocks Clocks = new Clocks();
            public readonly int[] Ids = new int[2];
            public int Parts;
            public abstract void Enter();
            public abstract void Update();
        }

        // Three rocks: made, thrown after a wind-up, and the next after a pause (EarthBossRockThrowState).
        private sealed class Rocks : Attack
        {
            private bool _thrown;
            private int _made;
            public override void Enter() { Ids[0] = Clocks.Begin(0.44f); Make(); }
            private void Make() { _made++; Parts++; _thrown = false; }

            public override void Update()
            {
                if (Clocks.Runs(Ids[0])) return;
                if (!_thrown) { _thrown = true; Parts++; Ids[1] = Clocks.Begin(0.22f); }
                else if (_made < 3 && !Clocks.Runs(Ids[1])) { Ids[0] = Clocks.Begin(0.22f); Make(); }
            }
        }

        // Twelve balls, one for each interval, after a wind-up.
        private sealed class Balls : Attack
        {
            private bool _started;
            public override void Enter() => Ids[0] = Clocks.Begin(0.3f);

            public override void Update()
            {
                if (Clocks.Runs(Ids[0])) return;
                if (!_started) { _started = true; Ids[1] = Clocks.Every(0.1f, 12); }
                if (Clocks.Use(Ids[1])) Parts++;
            }
        }

        // Three balls of fire, the first as soon as the wind-up is over (FlameZoneAttackState).
        private sealed class Fire : Attack
        {
            private bool _started;
            public override void Enter() => Ids[0] = Clocks.Begin(0.6f);

            public override void Update()
            {
                if (Clocks.Runs(Ids[0])) return;
                if (!_started) { _started = true; Ids[1] = Clocks.Every(0.5f, 3); }
                if (Clocks.Use(Ids[1])) Parts++;
            }
        }

        // One screen: its frames, and the attack that began at some time in them.
        private sealed class Screen
        {
            public readonly Attack Attack;
            public readonly BeatCount Count = new BeatCount(2, 0);
            public readonly float Began;
            private readonly float _frame;
            private int _steps;
            public float Now;

            public Screen(Attack attack, float frame, float phase, float began)
            {
                Attack = attack;
                _frame = frame;
                Now = phase;
                while (Now < began) Advance(false);
                Began = Now;
                attack.Ids[0] = attack.Ids[1] = -7; // left from the attack before
                Count.Begin();
                for (int i = 0; i < 2; i++) Count.Old(i, attack.Ids[i]);
                attack.Enter();
            }

            public void Look(bool noted)
            {
                for (int i = 0; i < 2; i++) Count.See(i, Attack.Ids[i], Attack.Clocks.Runs(Attack.Ids[i]), Attack.Clocks.Unused(Attack.Ids[i]), noted);
            }

            public bool IsDue()
            {
                for (int i = 0; i < 2; i++) if (Count.IsDue(i, Attack.Clocks.Runs(Attack.Ids[i]), Attack.Clocks.Ready(Attack.Ids[i]))) return true;
                return false;
            }

            public void Advance(bool update = true)
            {
                Now += _frame;
                while ((_steps + 1) * Step <= Now) Attack.Clocks.MoveTo(++_steps * Step);
                if (!update) return;
                Look(false);
                if (!Count.MayGoOn(Count.Limit != int.MaxValue && IsDue())) return;
                Look(true);
                Attack.Update();
            }
        }

        // How many parts the host's boss had made when it died, and how many the copy ends with.
        private static void Play(Func<Attack> make, float hostFrame, float frame, float phase, float late, float dies, bool byBeats, out int onHost, out int here) =>
            Play(make, hostFrame, frame, phase, late, dies, byBeats, false, out onHost, out here, out _);

        private static void Play(Func<Attack> make, float hostFrame, float frame, float phase, float late, float dies, bool byBeats, bool falls, out int onHost, out int here, out float fellAfter)
        {
            var host = new Screen(make(), hostFrame, 0f, 1f);
            while (host.Now - host.Began < dies) host.Advance();
            host.Look(false);
            onHost = host.Attack.Parts;
            float ranOnHost = host.Now - host.Began;
            int steps = 1 + host.Count.Beats;

            var copy = new Screen(make(), frame, phase, 1f + late);
            float heard = host.Now + 0.02f;
            while (copy.Now < heard) copy.Advance();
            while (true)
            {
                float ran = copy.Now - copy.Began, waited = copy.Now - heard, margin = Step + 2f * frame;
                if (!byBeats)
                {
                    if (!LateAttack.ComesFirst(ran, ranOnHost, margin, waited)) break;
                }
                else
                {
                    copy.Look(false);
                    copy.Count.Limit = steps - 1;
                    if (!copy.Count.MayGoOn(copy.IsDue()) || !LateAttack.ComesFirst(1 + copy.Count.Beats, steps, false, ran, ranOnHost, margin, waited, falls: falls)) break;
                }
                copy.Advance();
            }
            here = copy.Attack.Parts;
            fellAfter = copy.Now - heard;
        }

        private static void PlayAll(Func<Attack> make, float until, bool byBeats, out int more, out int fewer, out int all)
        {
            more = fewer = all = 0;
            foreach (float hostFrame in new[] { 1f / 144f, 1f / 60f, 1f / 30f })
                foreach (float frame in new[] { 1f / 144f, 1f / 60f, 1f / 40f })
                    for (float phase = 0f; phase < 0.016f; phase += 0.005f)
                        for (float dies = 0.02f; dies < until; dies += 0.004f)
                        {
                            Play(make, hostFrame, frame, phase, 0.09f, dies, byBeats, out int onHost, out int here);
                            all++;
                            if (here > onHost) more++;
                            if (here < onHost) fewer++;
                        }
        }

        // A super lancer that guarded an exit struck nine times and died, its room was won and the time all but stood: the copy, two lances behind, struck eight times.
        [Test]
        private static void WhatIsMissingAsTheTimeStandsIsMadeInItsOrder()
        {
            var beats = new BeatCount(4, 0);
            for (int i = 0; i < 4; i++) beats.Old(i, i + 1);
            beats.Begin();
            beats.See(0, 11, true, 3, noted: false); // the lances
            beats.See(1, 12, true, 0, noted: false); // until its first strike
            beats.See(2, 13, true, 0, noted: false);
            beats.LooksInStep(2, both: false);
            var left = new float?[] { 0.04f, 0.3f, 0.02f, 0.001f }; // the last is not of this attack: its number is an old one
            T.Check(beats.Next(i => left[i], false) == 2 && beats.OnlyInStep(2) && !beats.OnlyInStep(0), "the one that runs out next comes first, where the attack looks at it");
            left[2] = null;
            T.Check(beats.Next(i => left[i], false) == 0, "one that is paused never does");
            left[0] = 0f;
            T.Check(beats.Next(i => left[i], false) == 0 && beats.Next(i => left[i], true) == 1, "one that has run out comes at once, and is passed over if the attack did nothing with it");
            beats.See(0, 11, true, 2, noted: false);
            T.Check(beats.Beats == 1, "a lance is a beat");
            beats.See(0, 11, false, 0, noted: true);
            beats.See(1, 12, false, 0, noted: true);
            T.Check(beats.Next(i => 0f, false) == 2, "and one whose end the attack knows is not awaited");
        }

        [Test]
        private static void ACopyOfADeadBossMakesAsManyRocks() => AsMany(() => new Rocks(), 1.3f);

        // A big ghoul (GhoulLargeAttackState): it strikes when its animation is that far, and begins the next blow after a pause. Three times.
        private sealed class Blows : Attack
        {
            private const float ToStrike = 0.12f;
            private float _since = -1f;
            private bool _struck;
            public override void Enter() => Ids[0] = Clocks.Begin(0.3f);

            public override void Update()
            {
                if (Clocks.Runs(Ids[0])) return;
                if (_since < 0f) { _since = Clocks.Now; _struck = false; }
                else if (!_struck) { if (Clocks.Now - _since >= ToStrike) { _struck = true; Parts++; Ids[1] = Clocks.Begin(0.23f); } }
                else if (!Clocks.Runs(Ids[1]) && Parts < 3) _since = -1f;
            }
        }

        // Not all of its strikes go by a clock, so a copy whose frames fall otherwise can still have one more or fewer, but far fewer do.
        [Test]
        private static void ACopyOfADeadGhoulSeldomStrikesOnceMore()
        {
            PlayAll(() => new Blows(), 1.4f, false, out int before, out _, out int all);
            PlayAll(() => new Blows(), 1.4f, true, out int more, out int fewer, out _);
            T.Check(before > 0 && more * 3 < before, $"once more: {more} of {all}, by the time alone {before}");
            T.Check(fewer * 50 < all, $"{fewer} of {all} have one fewer: that one can hurt somebody who does not see it");
        }

        [Test]
        private static void ACopyOfADeadBossMakesAsManyBalls() => AsMany(() => new Balls(), 1.4f);

        // A thunder rogue stabs three times, 0.15 s after it has touched somebody. playthrough-loop 2026-12-28_13-56-09, 1967.7 s: stunned right before a stab.
        private sealed class Stabs : Attack
        {
            public override void Enter() => Ids[0] = Clocks.Begin(0.3f);

            public override void Update()
            {
                if (Clocks.Runs(Ids[0])) return;
                if (Ids[1] < 0) Ids[1] = Clocks.Every(0.15f, 3);
                if (Clocks.Use(Ids[1])) Parts++;
            }
        }

        [Test]
        private static void ACopyOfAStunnedRogueStabsAsOften() => AsMany(() => new Stabs(), 1f);

        // The clock of its way, which a touch stops: it had run out first on one screen only. So it is not counted (AttackBeats.LayoutOf).
        [Test]
        private static void AClockThatATouchStopsCountsTwiceIfItHadRunOut()
        {
            int Count(bool ranOut)
            {
                var way = new BeatCount(1, 0);
                way.Old(0, -1);
                way.Begin();
                way.See(0, 5, true, 0, true);
                if (ranOut) way.See(0, 5, false, 0, true);
                way.See(0, -1, false, 0, true);
                return way.Beats;
            }
            T.Check(Count(true) == 2 && Count(false) == 1, "one beat apart");
        }

        [Test]
        private static void ACopyOfADeadZoneEnemyThrowsAsMuchFire() => AsMany(() => new Fire(), 2.2f);

        private static void AsMany(Func<Attack> make, float until)
        {
            PlayAll(make, until, false, out int more, out _, out int all);
            T.Check(more > all / 50, $"by the time alone there are too many in some: {more} of {all}");
            PlayAll(make, until, true, out more, out int fewer, out all);
            T.Check(more == 0 && fewer == 0, $"by the beats never: {more} more, {fewer} fewer of {all}");
        }

        // A lightning minion walks up, winds up and strikes: the same clock is begun anew each time. spells-lightning 2026-12-27 22-42-31, 154.6 s:
        // the host's was over before the first ran out, the guest's struck.
        [Test]
        private static void AMinionWhoseTimeWasUpInItsWindupDoesNotStrike()
        {
            var count = new BeatCount(1, 1);
            count.Old(0, 7);
            count.Begin();
            count.Note(0, false);
            count.NotesSeen();
            count.See(0, 7, false, 0, true);
            count.Limit = 0; // the host's: no beat
            T.Check(count.MayGoOn(count.IsDue(0, false, 0)), "it still walks: the clock is that of its last attack");
            count.Note(0, true);
            count.See(0, 8, true, 0, true);
            T.Check(count.MayGoOn(count.IsDue(0, true, 0)), "it winds up");
            count.See(0, 8, false, 0, false);
            T.Check(!count.MayGoOn(count.IsDue(0, false, 0)), "and does not strike");
            count.Limit = 1;
            T.Check(count.MayGoOn(count.IsDue(0, false, 0)), "unless the host's did");
        }

        // A wind minion looks at its windup in FixedUpdate and spins there. helpers-1 2026-12-30_00-14-20, 100.6 s: a new cast ended it 2 ms later, before its next Update, and no guest saw that spin.
        [Test]
        private static void AMinionThatIsEndedRightAfterItsSpinHasSpunOnEveryScreen()
        {
            BeatCount Winding()
            {
                var count = new BeatCount(1, 1);
                count.LooksInStep(0, both: false);
                count.Old(0, 7);
                count.Begin();
                count.Note(0, false);
                count.NotesSeen();
                count.See(0, 8, true, 0, true, inStep: true);
                return count;
            }
            var host = Winding();
            host.See(0, 8, false, 0, true);
            T.Equal(0, host.Beats, "over, but Update does not look at it: it has not spun yet");
            host.See(0, 8, false, 0, true, inStep: true);
            host.Note(0, true);
            T.Equal(1, host.Beats, "it spins, and is ended before the next Update");

            var copy = Winding();
            copy.Limit = host.Beats;
            T.Check(LateAttack.ComesFirst(1 + copy.Beats, 1 + host.Beats, true, 0.3f, 0.4f, 0.03f, 0.01f), "the end waits for the spin of the copy");
            copy.See(0, 8, false, 0, false, inStep: true);
            T.Check(copy.MayGoOn(copy.IsDue(0, false, 0)), "which comes");
            copy.See(0, 8, false, 0, true, inStep: true);
            T.Check(!LateAttack.ComesFirst(1 + copy.Beats, 1 + host.Beats, false, 0.4f, 0.4f, 0.03f, 0.02f), "and then the end does");

            var ended = Winding(); // the host's was ended in its windup
            ended.Limit = Winding().Beats;
            ended.See(0, 8, false, 0, false, inStep: true);
            T.Check(!ended.MayGoOn(ended.IsDue(0, false, 0)), "a spin that the host's never came to does not come");
        }

        [Test]
        private static void AClockThatIsLookedAtInBothPlacesCountsOnceAndInTheFirst()
        {
            foreach (bool step in new[] { false, true })
            {
                var dash = new BeatCount(1, 0);
                dash.LooksInStep(0, both: true);
                dash.Old(0, 7);
                dash.Begin();
                dash.See(0, 8, true, 0, true, step);
                dash.See(0, 8, false, 0, true, step);
                T.Equal(1, dash.Beats, "counted there");
                dash.See(0, 8, false, 0, true, !step);
                T.Equal(1, dash.Beats, "and not again");
            }
        }

        // A water minion shoots its volley after a windup, a fire minion its ball in its first step, before any clock. The beats keep the first from
        // a volley that the host's never shot. They cannot do that for the second, whose shot only the count of shots takes back (ShotCount), and
        // they must not take one back that the host's has made.
        [Test]
        private static void TheShotsOfFireAndWaterMinionsAreCountedBothWays()
        {
            var water = new BeatCount(1, 1);
            water.Old(0, 7);
            water.Begin();
            water.Note(0, false);
            water.NotesSeen();
            water.See(0, 8, true, 0, true);
            water.Limit = 0; // the host's was over in its windup
            water.See(0, 8, false, 0, false);
            T.Check(!water.MayGoOn(water.IsDue(0, false, 0)), "no volley");
            water.Limit = 1; // the host's shot
            T.Check(water.MayGoOn(water.IsDue(0, false, 0)), "the volley of the host's comes");
            T.Check(LateAttack.ComesFirst(1 + water.Beats, 2, false, 0.5f, 0.4f, 0.03f, 0.01f), "and the death waits for it");

            var fire = new BeatCount(1, 1);
            fire.Old(0, 7);
            fire.Begin();
            fire.Note(0, false);
            fire.NotesSeen();
            fire.Limit = 0; // the host's was over before its first step
            fire.See(0, 7, false, 0, false);
            T.Check(fire.MayGoOn(fire.IsDue(0, false, 0)), "no clock keeps the ball back");
            T.Check(!LateAttack.ComesFirst(1 + fire.Beats, 1, false, 0f, 0f, 0.03f, 0f), "but the death does not wait for it either");
            fire.Note(0, true); // it was heard of too late
            fire.See(0, 8, true, 0, true);
            T.Equal(0, fire.Beats, "the ball is of no later beat, so the beats leave it alone");
            T.Equal(2, ShotCount.FirstTooMany(5, 5, 2), "by its number it is one too many: the host's had made two");
            T.Check(LateAttack.ComesFirst(1, 1, true, 0.01f, 0.01f, 0.03f, 0f), "the host's had fired: the copy gets a frame for it");
        }

        // playthrough-loop 2026-12-28_10-42-21, 1926.0 s: the archer was hit 16 ms after its bow was heard. No shot was missing yet.
        [Test]
        private static void TheBowThatWasHeardOnTheHostIsHeardBeforeTheBlow()
        {
            T.Check(!LateAttack.ComesFirst(0, 0, 0f), "neither had drawn it: the blow comes at once");
            T.Check(LateAttack.ComesFirst(0, 0, 0f, true), "the host's had: the copy draws it first");
            T.Check(!LateAttack.ComesFirst(0, 0, LateAttack.LongestShortSec, true), "but not for ever");
        }

        // A coffin's leap has no clock. rooms-ice-1 2026-12-27_22-40-30: the host's was dead after 1.027 s, the copy's came down after 1.050 s and heard of it 10 ms later.
        [Test]
        private static void ACoffinThatCameDownOnlyHereGoesOut()
        {
            var copy = new BeatCount(0, 1);
            copy.Begin();
            copy.Note(0, false);
            copy.NotesSeen();
            T.Check(copy.MayGoOn(false), "nothing holds its picture back");
            T.Check(!LateAttack.ComesFirst(1, 1, false, 1.03f, 1.027f, 0.036f, 0f), "the host's had not come down: no frame more");
            T.Check(LateAttack.ComesFirst(1, 1, true, 1.03f, 1.027f, 0.036f, 0f), "it had: the copy gets a frame for it");
            // attack-meets 2026-12-28_12-19-07, 391.0 s: heard of 0.166 s before, and due in the next frame.
            T.Check(LateAttack.ComesFirst(1, 1, true, 1.044f, 1.045f, 0.036f, 0.166f, lands: true), "a copy further behind comes down too");
            T.Check(!LateAttack.ComesFirst(1, 1, true, 1.044f, 1.045f, 0.036f, LateAttack.LongestShortSec, lands: true), "but it does not wait for ever");
            T.Check(!LateAttack.ComesFirst(1, 1, true, 1.044f, 1.045f, 0.036f, 0.166f), "for a mere note as before");
            copy.Note(0, true);
            copy.NotesSeen();
            T.Equal(1, copy.Changes, "it came down");
            T.Check(LateAttack.IsTooMuch(copy.Beats, copy.Changes, 1, 0), "the host's had not: that goes out");
            T.Check(!LateAttack.IsTooMuch(copy.Beats, copy.Changes, 1, 1), "it had: that stays");
        }

        [Test]
        private static void WhatFollowsTheLastBeatIsStillSeen()
        {
            T.Check(LateAttack.ComesFirst(3, 3, false, 0.60f, 0.66f, 0.03f, 0.01f), "the copy is behind in time: it goes on");
            T.Check(!LateAttack.ComesFirst(3, 3, false, 0.66f, 0.66f, 0.03f, 0.01f), "as long as the host's, and no frame more");
            T.Check(LateAttack.ComesFirst(3, 3, true, 0.67f, 0.66f, 0.03f, 0.01f), "the host's had landed: one frame for that");
            T.Check(LateAttack.ComesFirst(2, 3, false, 0.70f, 0.66f, 0.03f, 0.01f), "a part is missing");
            T.Check(LateAttack.ComesFirst(2, 3, false, 0.60f, 0.66f, 0.03f, LateAttack.LongestSec), "a part is still missing: longer");
            T.Check(!LateAttack.ComesFirst(2, 3, true, 0.60f, 0.66f, 0.03f, LateAttack.LongestShortSec), "never longer");
            T.Check(!LateAttack.ComesFirst(3, 3, true, 0.60f, 0.66f, 0.03f, LateAttack.LongestSec), "by the time alone not longer than ever");
        }

        // playthrough-earth 2026-12-30_17-08-13, 1159.4 s: the last boss fell 0.16 s late on both guests, as late as his last state had begun there, and the slow motion with him.
        [Test]
        private static void ACopyThatLacksNothingFallsAtOnce()
        {
            T.Check(!LateAttack.ComesFirst(3, 3, false, 0.60f, 0.66f, 0.03f, 0f, falls: true), "it has all parts: it falls, however late it began");
            T.Check(LateAttack.ComesFirst(2, 3, false, 0.60f, 0.66f, 0.03f, 0.1f, falls: true), "the host's had made one more: that comes first");
            T.Check(LateAttack.ComesFirst(3, 3, true, 0.60f, 0.66f, 0.03f, 0.1f, falls: true), "it had landed, too");
            T.Check(LateAttack.ComesFirst(3, 3, true, 0.60f, 0.66f, 0.03f, 0.1f, lands: true, falls: true), "a landing that no clock tells");
            T.Check(LateAttack.ComesFirst(3, 3, false, 0.60f, 0.66f, 0.03f, 0f), "a blow that only stuns goes by the time as before");
        }

        // Falling at once must not cost a part that hurts on the host, and none may be one too many.
        [Test]
        private static void ACopyThatFallsAtOnceMakesAsManyParts()
        {
            foreach (var make in new Func<Attack>[] { () => new Rocks(), () => new Balls() })
            {
                int all = 0, other = 0, atOnce = 0, atOnceBefore = 0;
                foreach (float frame in new[] { 1f / 144f, 1f / 60f, 1f / 40f })
                    for (float dies = 0.02f; dies < 1.3f; dies += 0.004f)
                    {
                        Play(make, 1f / 60f, frame, 0.005f, 0.09f, dies, true, true, out int onHost, out int here, out float after);
                        Play(make, 1f / 60f, frame, 0.005f, 0.09f, dies, true, false, out _, out int before, out float usual);
                        all++;
                        if (here != onHost && here != before) other++;
                        if (after <= 2f * frame) atOnce++;
                        if (usual <= 2f * frame) atOnceBefore++;
                    }
                T.Equal(0, other, $"of {all}: other parts than the host's, and than without falling at once");
                T.Check(atOnce * 2 > all && atOnce > 2 * atOnceBefore, $"at once: {atOnce} of {all}, by the time {atOnceBefore}");
            }
        }

        // attack-meets-3 2026-12-30_07-00-37, 64.9 s.
        [Test]
        private static void ADeadlyBlowHeardOfBeforeTheAttackCountsInIt()
        {
            BeatCount known = new BeatCount(0, 0), attack = new BeatCount(1, 0);
            known.Doomed(99999, 65, 1f);
            attack.Begin();
            T.Check(!attack.WaitsForDeath(65, 1.03f), "it does not know of it by itself");
            attack.KnowsOf(known);
            T.Check(attack.WaitsForDeath(65, 1.03f), "nothing begins in it");
            T.Check(!attack.WaitsForDeath(65, 1.001f + BeatCount.DoomedSec), "it counts from the number, not from the attack");
            T.Check(!attack.WaitsForDeath(40, 1.03f), "the host says that it lives");
            attack.Begin();
            attack.KnowsOf(null);
            attack.KnowsOf(new BeatCount(0, 0));
            T.Check(!attack.WaitsForDeath(65, 1.03f), "no blow, nothing to wait for");
        }

        // moments-random-fight 2026-12-30_20-34-44, 67.9 s: the number at 67.912, the copy's shuriken at 67.928, the state at 67.931.
        [Test]
        private static void AfterABlowNothingNewBeginsUntilTheHostSaysWhatItStopped()
        {
            var count = new BeatCount(1, 0);
            count.Begin();
            T.Check(!count.WaitsForWord(190, 0f), "no blow");
            count.Struck(0, 190, 0f);
            T.Check(!count.WaitsForWord(190, 0.01f), "one that took nothing: no other health would come");
            count.Struck(5, 190, 1f);
            T.Check(count.WaitsForWord(190, 1.016f), "the number alone");
            T.Check(!count.WaitsForDeath(190, 1.016f), "it is not dead");
            T.Check(!count.WaitsForWord(185, 1.016f), "the message with its health is here");
            T.Check(!count.WaitsForWord(190, 1f + BeatCount.StruckSec), "no message came: it goes on");
            count.Struck(5, 190, 1.1f);
            T.Check(!count.WaitsForWord(190, 1.01f + BeatCount.StruckSec), "hit again and again it is not held for ever");
            count.Struck(5, 190, 1.25f);
            T.Check(count.WaitsForWord(190, 1.26f), "but later once more");
            count.Limit = 2;
            T.Check(!count.WaitsForWord(190, 1.26f), "the word is here, and only its health is not: what the host's had done has to come");
            count.Begin();
            T.Check(!count.WaitsForWord(190, 1.27f), "another attack");
            count.Struck(190, 190, 2f);
            T.Check(!count.WaitsForWord(190, 2.01f), "a deadly one waits for the death");
        }

        // moments-random-fight 2026-12-31_01-03-25, 264.6 s: the health and the number of 25 in one frame, the stream first.
        [Test]
        private static void ANumberThatComesAfterItsHealthHoldsNothing()
        {
            var blows = new ToldBlows();
            blows.HealthIs(165, 140, 1f);
            T.Check(blows.Number(25, 1f), "the health of it was here first");
            T.Check(!blows.Number(25, 1.05f), "the next number is first");
            blows.HealthIs(140, 115, 1.07f);
            T.Check(!blows.Number(5, 1.08f), "that health was the second blow's, not this one's");
            blows.HealthIs(115, 110, 1.1f);
            blows.HealthIs(110, 100, 1.2f);
            T.Check(blows.Number(4, 1.21f) && blows.Number(6, 1.21f), "two blows in one message");
            blows.HealthIs(100, 91, 1.3f);
            T.Check(blows.Number(10, 1.3f), "the stream says whole numbers");
            blows.HealthIs(91, 60, 2f);
            T.Check(!blows.Number(31, 2.01f + ToldBlows.TogetherSec), "too long ago to be of one blow");
            blows.HealthIs(60, 160, 3f);
            T.Check(!blows.Number(10, 3f), "healed: no blow");
            T.Check(!blows.Number(0, 4f), "a blow of nothing");
            // last-shots-1 2026-12-31_02-06-37, 96.9 s: a blow of 1 at a wind rogue. It is as little as the rounding, held nothing, and the copy threw what the host's never threw.
            T.Check(!blows.Number(1, 5f), "a blow of 1, and its health is not here");
            blows.HealthIs(190, 189, 5.03f);
            blows.HealthIs(189, 188, 6f);
            T.Check(blows.Number(1, 6f), "a blow of 1 whose health was here first");
            T.Check(!blows.Number(1, 6.01f), "and another one");
        }

        // One at a shield takes no health, so its health never comes.
        [Test]
        private static void TheStateThatABlowBroughtEndsTheWaitWhateverTheHealth()
        {
            var count = new BeatCount(1, 0);
            count.Begin();
            count.Struck(5, 190, 1f);
            T.Check(count.WaitsForWord(190, 1.01f), "the number alone");
            count.WordIsHere();
            T.Check(!count.WaitsForWord(190, 1.02f), "the state is here");
        }

        // rooms-ice-1 2026-12-29_20-30-17, 209.6 s: the number at 232.998, the copy's ice at 233.012, the death at 233.030.
        [Test]
        private static void AfterTheDeadlyBlowNothingNewBeginsUntilTheDeathIsHere()
        {
            var count = new BeatCount(1, 0);
            count.Begin();
            T.Check(!count.WaitsForDeath(65, 0f), "no blow");
            count.Doomed(30, 65, 0f);
            T.Check(!count.WaitsForDeath(65, 0.014f), "it survives that one");
            count.Doomed(65, 65, 0f);
            T.Check(count.WaitsForDeath(65, 0.014f), "that was its last");
            T.Check(!count.WaitsForDeath(40, 0.014f), "the host says that it lives, with other health");
            T.Check(count.WaitsForDeath(65, 0.12f), "the number alone, and the death 0.12 s after it");
            T.Check(!count.WaitsForDeath(65, BeatCount.DoomedSec), "no death came: it goes on");
            count.Doomed(99999, 65, 1f);
            count.DeathIsHere();
            T.Check(!count.WaitsForDeath(65, 1.01f), "the death says how far the host's was");
            count.Doomed(99999, 65, 2f);
            count.Begin();
            T.Check(!count.WaitsForDeath(65, 2.01f), "another attack");
            count.Doomed(65, 65, 3f);
            T.Check(count.WaitsForDeath(0, 3.02f), "after the number the host says that no health is left: that is no other health");
            count.Begin();
            T.Check(count.WaitsForDeath(0, 4f), "that comes before the number, or without one");
            count.Doomed(99999, 0, 4.016f);
            T.Check(count.WaitsForDeath(0, 4.099f), "and then the number");
            T.Check(count.WaitsForDeath(0, 4.194f), "the host's frame lasted 190 ms, and its news waits for the end of it (rooms-earth-1 2026-12-29_21-53-39)");
            T.Check(!count.WaitsForDeath(0, 4.02f + BeatCount.DoomedSec) && !count.WaitsForDeath(0, 4.4f), "no death came: it goes on, and is not held once more");
            count.DeathIsHere();
            T.Check(!count.WaitsForDeath(0, 4.41f), "the death is here: what the host's did do still comes");
        }

        // A rogue strikes and falls into a pit: the fall takes all health, and no blow is to be told of (EnemyStateSync.ClientDrive).
        [Test]
        private static void AFallIsNoBlowWhoseDeathIsStillToCome()
        {
            var count = new BeatCount(1, 0);
            count.Begin();
            count.See(0, 7, true, 0, true);
            count.DeathIsHere();
            T.Check(!count.WaitsForDeath(0, 1f), "the word of the fall says that the attack was over: the strike comes as it is due");
            T.Check(count.IsDue(0, false, 0) && count.MayGoOn(true), "and nothing limits it");
            count.Doomed(5, 0, 1.01f);
            T.Check(!count.WaitsForDeath(0, 1.02f), "a number that comes later changes nothing in this attack");
            count.Begin();
            T.Check(count.WaitsForDeath(0, 2f), "without that word it waits, as before");
        }

        // attack-meets-3 2026-12-30_16-07-26: the news read at 169.967, the copy's shot at 170.065, the number of the blow read at 170.078.
        [Test]
        private static void AfterAStandstillNothingNewBeginsUntilTheNewsIsRead()
        {
            var news = new UnreadNews();
            T.Check(!news.Waits(5f), "nothing was read yet: no session");
            news.Read(169.950f);
            news.Read(169.967f);
            T.Check(!news.Waits(169.984f), "an ordinary frame");
            T.Check(!news.Waits(170.001f), "30 frames a second");
            T.Check(news.Waits(170.065f), "the game stood still for 98 ms");
            news.Read(170.078f);
            T.Check(!news.Waits(170.085f), "that news is read");
            T.Check(!news.Waits(170.178f), "a second long frame at once: it goes on, or a slow game never would");
            news.Read(170.180f);
            T.Check(!news.Waits(170.280f), "nor the third");
            news.Read(170.197f);
            news.Read(170.214f);
            T.Check(news.Waits(170.300f), "after an ordinary frame a long one counts again");
            news.Forget();
            T.Check(!news.Waits(200f), "another session or floor");
        }

        [Test]
        private static void OnceTheHostHasSaidHowFarItsAttackCameNothingIsOpen()
        {
            var count = new BeatCount(1, 0);
            count.Begin();
            T.Check(count.IsOpen, "it runs");
            count.Limit = 2;
            T.Check(!count.IsOpen, "a limit is known: what the host's did still comes");
            count.Begin();
            T.Check(count.IsOpen, "the next attack");
            count.DeathIsHere();
            T.Check(!count.IsOpen, "the death is here");
        }

        [Test]
        private static void AClockOfTheAttackBeforeIsNoBeat()
        {
            var count = new BeatCount(1, 1);
            count.Old(0, 5);
            count.Begin();
            count.Note(0, true);
            count.NotesSeen();
            count.See(0, 5, false, 0, true);
            T.Check(count.Beats == 0 && count.Changes == 0 && !count.IsDue(0, false, 0), "it ran out long ago");
            count.See(0, 6, true, 0, true);
            count.See(0, 6, false, 0, false);
            T.Check(count.Beats == 0 && count.IsDue(0, false, 0), "run out, and the attack has not looked yet");
            count.Limit = 0;
            T.Check(!count.MayGoOn(true) && count.MayGoOn(false), "the host's never came to it");
            count.See(0, 6, false, 0, true);
            count.See(0, 6, false, 0, true);
            count.Note(0, false);
            T.Check(count.Beats == 1 && count.Changes == 1, "once");
        }
    }
}
