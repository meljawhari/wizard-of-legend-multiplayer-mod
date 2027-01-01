// Guest: a copy waits for the place where the host's enemy aimed (GroundAims.cs).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class AimWaitTests
    {
        private static ShotPlace Aim(ushort enemy, byte state, byte number, float x = 0f) =>
            new ShotPlace { What = ShotEvent.EnemyAims, By = ShotPlace.Boss, Enemy = enemy, State = state, Number = number, X = x };

        // ground-aims 2026-12-27_18-27-24: the second arrow of five was due before the host's place was here.
        [Test]
        private static void AnArrowIsNotShotBeforeItsPlaceIsHere()
        {
            var told = new ToldAims();
            told.Add(Aim(7, 3, 0, 1f), 0f);
            T.Check(told.Take(7, 3, 0, out var first) && first.X == 1f, "the first");
            T.Check(!told.Has(7, 3, 1) && !told.Take(7, 3, 1, out _), "the second has to wait");
            told.Add(Aim(8, 3, 1), 0.1f);
            told.Add(Aim(7, 4, 1), 0.1f);
            T.Check(!told.Has(7, 3, 1), "another enemy's, or another attack's, is not its");
            told.Add(Aim(7, 3, 1, 2f), 0.1f);
            told.Add(Aim(7, 3, 2, 3f), 0.1f);
            T.Check(told.Take(7, 3, 1, out var second) && second.X == 2f, "the second");
            T.Check(told.Take(7, 3, 2, out var third) && third.X == 3f && !told.Has(7, 3, 2), "the third, and each only once");
        }

        [Test]
        private static void WhoJoinsInTheMiddleGoesOnWithTheNextOne()
        {
            var told = new ToldAims();
            told.Add(Aim(7, 3, 3, 4f), 0f);
            told.Add(Aim(7, 3, 4, 5f), 0f);
            T.Check(told.Take(7, 3, 0, out var one) && one.X == 4f && told.Take(7, 3, 1, out var next) && next.X == 5f, "in order");
            told.Add(Aim(7, 3, 0), 0f);
            T.Check(!told.Has(7, 3, 1), "never an earlier one");
        }

        [Test]
        private static void OldPlacesAreForgotten()
        {
            var told = new ToldAims();
            told.Add(Aim(7, 3, 0), 0f);
            told.Add(Aim(8, 3, 0), ToldAims.KeepSec);
            T.Check(!told.Has(7, 3, 0) && told.Has(8, 3, 0), "after a while");
            for (int i = 0; i < ToldAims.Most; i++) told.Add(Aim(9, 3, (byte)i), ToldAims.KeepSec);
            T.Check(!told.Has(8, 3, 0) && told.Has(9, 3, 0), "the oldest, when there are too many");
        }

        [Test]
        private static void TheClockStartsAnewForEachAim()
        {
            var wait = new AimWait();
            T.Equal(0f, wait.Waited(0, 0, 5f), "it starts with the first question");
            T.Equal(0.25f, wait.Waited(0, 0, 5.25f), "and goes on");
            T.Equal(0f, wait.Waited(0, 1, 5.25f), "the next arrow");
            T.Equal(0f, wait.Waited(1, 1, 5.5f), "the next attack");
        }

        // Both screens must count alike, though their frames differ.
        [Test]
        private static void AnEnemyThatAimsTwiceInAStateIsCountedAlikeEverywhere()
        {
            foreach (float frame in new[] { 1f / 144f, 1f / 60f, 1f / 30f })
            {
                var aimed = new Aimed();
                int at = (int)(1f / frame);
                T.Equal((byte)1, aimed.Next(5, 1f, at), "as the state begins");
                T.Equal((byte)1, aimed.Next(5, 1f, at), "again in the same call");
                T.Equal((byte)2, aimed.Next(5, 1.5f, at + (int)(0.5f / frame)), "the next volley");
                T.Equal((byte)1, aimed.Next(6, 1.5f, at + (int)(0.5f / frame)), "the next state");
            }
            var beam = new Aimed();
            for (int step = 0; step < 100; step++) T.Equal((byte)1, beam.Next(9, step * 0.02f, step), "one that follows its target");
            T.Equal((byte)1, beam.Next(9, 2.3f, 100), "a long frame is no new aim");
            var wraps = new Aimed();
            T.Equal((byte)1, wraps.Next(0, 0f, 0), "a state with the number 0");
            for (int i = 1; i < 400; i++) wraps.Next(0, i, 10 * i);
            T.Equal(byte.MaxValue, wraps.Next(0, 500f, 5000), "never back to 0");
        }

        // enemies-frost 2026-12-29_23-21-55, 110.2 s: the message left between the two looks, and one guest had three shards 5 degrees beside the host's.
        [Test]
        private static void AMageThatLooksTwiceAimsOnce()
        {
            var volley = new AimOfVolley();
            float x = 1f, y = 0f;
            T.Check(!volley.Keeps(4, 1f, 100, 7, ref x, ref y) && x == 1f && y == 0f, "its first look");
            x = 0.8f;
            y = 0.6f;
            T.Check(volley.Keeps(4, 1.017f, 101, 7, ref x, ref y) && x == 1f && y == 0f, "the second, a frame later, keeps that aim");
            x = 0.8f;
            y = 0.6f;
            T.Check(volley.Keeps(4, 1.2f, 102, 7, ref x, ref y) && x == 1f, "also after a long frame");
            x = 0f;
            y = 1f;
            T.Check(!volley.Keeps(4, 1.217f, 103, 8, ref x, ref y) && y == 1f, "at somebody else it aims anew");
            T.Check(!volley.Keeps(4, 2f, 150, 8, ref x, ref y), "a later wave aims anew");
            x = -1f;
            y = 0f;
            T.Check(!volley.Keeps(5, 2.01f, 151, 8, ref x, ref y) && x == -1f, "and so does the next attack");
            var zero = new AimOfVolley();
            T.Check(!zero.Keeps(0, 0f, 0, 0, ref x, ref y) && x == -1f, "nothing is kept before the first look, also in a state with the number 0");
            if (!(SuiteTests.Root() is string root)) return;
            string code = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "WolMultiplayer", "OtherTargets.cs"));
            int keeps = code.IndexOf("EnemyStateSync.HostAimsVolley(__instance.parent, ref __result);", System.StringComparison.Ordinal);
            T.Check(keeps > 0 && keeps < code.IndexOf("if (Same(__instance.parent, ref __result))", System.StringComparison.Ordinal), "the host asks before it tells the aim");
        }

        [Test]
        private static void WhatCannotHurtAnyMoreIsNotMadeLate()
        {
            T.Check(AimWait.StillHurts(false, 0f) && AimWait.StillHurts(false, 0.29f) && !AimWait.StillHurts(false, 0.31f), "it strikes once");
            T.Check(AimWait.StillHurts(true, 1.4f) && !AimWait.StillHurts(true, 1.6f), "it lies there");
        }

        // The review of version 242: each of the holds had a clock of its own, and one change of state was up to 0.6 s late.
        [Test]
        private static void AShotAndAPlaceTogetherHoldNoLongerThanOne()
        {
            const float ready = 5f, step = 0.01f;
            foreach (bool blow in new[] { false, true })
            {
                float now = ready;
                while (ShotCount.Awaits(0, 1, now - ready)) now += step; // the last shot of the state before never comes
                var wait = new AimWait();
                float asked = now;
                T.Equal(0f, wait.Waited(4, 0, now), "the place is asked for only now");
                while (!AimWait.MayBegin(false, blow, now - ready)) now += step;
                T.Check(now - ready <= ShotCount.LongestSec + 2 * step, $"{now - ready} s in all");
                T.Check(wait.Waited(4, 0, now) <= now - asked + 0.001f, "of which only the rest is a wait for the place");
            }
            T.Check(!AimWait.MayBegin(false, false, 0.2f), "a shot that came after 0.2 s leaves time for the place");
        }

        [Test]
        private static void AnAttackGoesOnWithoutAnAimThatNeverComes()
        {
            var wait = new AimWait();
            T.Check(!AimWait.GivesUp(wait.Waited(4, 1, 5f), false) && !AimWait.GivesUp(wait.Waited(4, 1, 5.29f), false), "it waits");
            T.Check(AimWait.GivesUp(wait.Waited(4, 1, 5.31f), false), "but not for the rest of the attack");
            T.Check(!AimWait.GivesUp(wait.Waited(4, 2, 5.31f), false), "the next arrow has a limit of its own");
            T.Check(AimWait.GivesUp(0f, true), "and a kind that waited in vain too often does not wait");
            T.Check(wait.IsFor(4, 2) && !wait.IsFor(4, 1) && !wait.IsFor(5, 2) && !new AimWait().IsFor(0, 0), "what it waited for last");
        }

        [Test]
        private static void AnAimAtNobodyIsAnAnswerToo()
        {
            var told = new ToldAims();
            var nobody = Aim(7, 3, 0, 1f);
            nobody.What = ShotEvent.EnemyAimsAtNobody;
            told.Add(nobody, 0f);
            T.Check(told.Has(7, 3, 0), "the copy need not wait");
            T.Check(told.Take(7, 3, 0, out var news) && news.What == ShotEvent.EnemyAimsAtNobody && !told.Has(7, 3, 0), "and knows that there was no target");
            T.Check(nobody.IsAim && Aim(7, 3, 0).IsAim && !new ShotPlace { What = ShotEvent.StreamGoesOn }.IsAim, "both are aims");
        }

        [Test]
        private static void AnAimDoesNotTakeThePlaceOfWhatAStateTells()
        {
            T.Check(AimWait.MayTellAim(0, 2) && AimWait.MayTellAim(2, 2), "nothing told yet, or an earlier aim");
            T.Check(AimWait.MayTellAim(0, 5) && AimWait.MayTellAim(5, 5) && !AimWait.MayTellAim(EnemyStateEntry.StunGoal, 5)
                && !AimWait.MayTellAim(EnemyStateEntry.VolleyGoal, 5), "the way of a strafe too");
            T.Check(AimWait.MayTellAim(AimWait.Point, AimWait.Strafe) && !AimWait.MayTellAim(AimWait.Strafe, AimWait.Point), "a strafe's way counts more than the aim with which its state began");
            foreach (byte other in new byte[] { 1, EnemyStateEntry.StunGoal, 4, 5, 6, EnemyStateEntry.VolleyGoal, EnemyStateEntry.TouchGoal, EnemyStateEntry.PutGoal, EnemyStateEntry.HomeGoal })
                T.Check(!AimWait.MayTellAim(other, 2), $"goal {other} stays");
        }

        [Test]
        private static void AnAimHasRoomBesideTheWordOfAVolley()
        {
            foreach (byte number in new[] { AimWait.Point, AimWait.Strafe })
                for (byte kind = 0; kind < 4; kind++)
                    for (int degrees = 0; degrees < 360; degrees += 7)
                    {
                        float length = AimBesideVolley.LengthOf(number, kind), way = degrees * (float)System.Math.PI / 180f;
                        float x = OnWire(length * (float)System.Math.Cos(way)), y = OnWire(length * (float)System.Math.Sin(way));
                        T.Check(AimBesideVolley.Tells(x, y, number, out byte told), $"sort {number}, kind {kind}, at {degrees}");
                        T.Equal(number == AimWait.Strafe ? kind : 0, told, "its kind");
                        T.Check(!AimBesideVolley.Tells(x, y, number == AimWait.Point ? AimWait.Strafe : AimWait.Point, out _), "not the other sort");
                    }
            T.Check(!AimBesideVolley.Tells(0f, 0f, AimWait.Point, out _) && !AimBesideVolley.Tells(0f, 0f, AimWait.Strafe, out _), "no aim yet");
        }

        private static float OnWire(float place) => (float)System.Math.Round(place * 128f) / 128f;

        [Test]
        private static void TheWaitsHaveAnEnd()
        {
            T.Check(!AimWait.MayBegin(false, false, 0.29f) && AimWait.MayBegin(false, false, 0.31f) && AimWait.MayBegin(true, false, 0f), "the beginning of an attack");
            T.Check(!AimWait.MayBegin(false, true, 0.14f) && AimWait.MayBegin(false, true, 0.16f), "shorter if a blow has come after it");
            T.Check(AimWait.ComesFirst(true, false, false, 0.29f) && !AimWait.ComesFirst(true, false, false, 0.31f), "the next state");
            T.Check(AimWait.ComesFirst(true, false, true, 0.14f) && !AimWait.ComesFirst(true, false, true, 0.16f), "a blow and a death wait less");
            T.Check(AimWait.ComesFirst(false, true, false, 0f) && !AimWait.ComesFirst(false, false, false, 0f), "only for an attack that is still to come");
        }
    }
}
