using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // One arcana on two screens. The host's leaves out what it refused; the guest's casts everything and takes it back.
    internal static class CastMemoryTests
    {
        private const float Pace = 0.2f; // a charged arcana sets it as it begins, after it has used the one before

        // The charged arcana: what the guest's next cast begins with after a refusal.
        [Test]
        private static void WhatWindSlamKeepsGoesAsOneNumberAndBack()
        {
            foreach (var (sent, count, flying) in new[] { (false, 0, false), (true, 2, false), (false, 1, true), (true, 2, true) })
            {
                SentSlams.Read(SentSlams.Of(sent, count, flying), out bool s, out int c, out bool fl);
                T.Check(s == sent && c == count && fl == flying, $"{sent} {count} {flying} came back as {s} {c} {fl}");
            }
            // The refused cast was the arcana's first here: the host's has still sent nothing.
            var casts = new CastMemory();
            casts.Begins(5, 1, SentSlams.Of(false, 0, false));
            float now = SentSlams.Of(true, 2, false);
            T.Check(casts.NeverMade(5, false, false, ref now) && now == SentSlams.Of(false, 0, false), $"now {now}");
        }

        // Earth Enhance throws its rock the way of the strike before (O543).
        [Test]
        private static void TheWayOfAStrikeGoesAsOneNumberAndBack()
        {
            T.Check(StrikeWay.Of(0f, 0f) == 0f, "no strike yet");
            StrikeWay.Read(0f, out float noX, out float noY);
            T.Check(noX == 0f && noY == 0f, "and none again");
            for (int degrees = 0; degrees < 360; degrees += 15)
            {
                float x = (float)System.Math.Cos(degrees * System.Math.PI / 180.0), y = (float)System.Math.Sin(degrees * System.Math.PI / 180.0);
                float told = StrikeWay.Of(x, y);
                StrikeWay.Read(told, out float backX, out float backY);
                T.Check(told > 0f && told <= 360f && System.Math.Abs(backX - x) < 0.0001f && System.Math.Abs(backY - y) < 0.0001f, $"{degrees} degrees: told as {told}, back as {backX}, {backY}");
            }
        }

        [Test]
        private static void AStrikeThatNeverBeganLeavesNoWay()
        {
            var strikes = new CastMemory();
            strikes.Begins(50, 1, 0f); // the first one, to the right
            float now = 360f;
            T.Check(strikes.NeverMadeThis(50, 1, false, ref now) && now == 0f, "as before the first strike");
            strikes.Begins(60, 1, now);
            now = 90f;
            strikes.Begins(60, 2, now);
            now = 180f;
            T.Check(!strikes.NeverMadeThis(60, 1, false, ref now) && now == 180f, "the later strike keeps its own way");
            T.Check(strikes.NeverMadeThis(60, 2, false, ref now) && now == 0f, "and with that one gone too there was none");
        }

        [Test]
        private static void TheFirstCastWasRefusedSoTheNextOneIsTheFirst()
        {
            var casts = new CastMemory();
            casts.Begins(11739, 1, 0f);
            float now = Pace;
            T.Check(casts.NeverMade(11739, false, false, ref now) && now == 0f, "it charges at once, as the host's: the Water Ball bursts, the tornado, the strike, the caltrops");
            casts.Begins(11841, 1, now);
            now = Pace;
            casts.Begins(11923, 1, now);
            T.Check(!casts.NeverMade(11923, false, false, ref now) && now == Pace, "a later refusal changes nothing");
        }

        [Test]
        private static void TheBladeGoesToTheHostsSideAfterARefusal()
        {
            var casts = new CastMemory();
            casts.Begins(50, 1, 1f);
            float now = 0f;
            T.Check(casts.NeverMade(50, false, true, ref now) && now == 1f, "the side of before");
            casts.Begins(60, 1, now);
            T.Check(!casts.NeverMade(60, false, true, ref now) && now == 1f, "a cast that was refused before it threw had not turned it");
        }

        // The word can come after the next cast began.
        [Test]
        private static void AWordThatComesLateLeavesTheCastAfterItRight()
        {
            var casts = new CastMemory();
            float now = 1f;
            foreach (ushort press in new ushort[] { 50, 60, 70 })
            {
                casts.Begins(press, 1, now);
                now = 1f - now;
            }
            T.Check(casts.NeverMade(50, false, true, ref now) && now == 1f, "two throws are left: the side it began with");
            T.Check(casts.NeverMade(60, false, true, ref now) && now == 0f, "one is left");
            T.Check(casts.NeverMade(70, false, true, ref now) && now == 1f, "none");

            casts.Clear();
            casts.Begins(50, 1, 0f);
            casts.Begins(60, 1, Pace);
            now = Pace;
            T.Check(!casts.NeverMade(50, false, false, ref now) && now == Pace, "the host's second has set the pace by now");
            T.Check(casts.NeverMade(60, false, false, ref now) && now == 0f, "and if that was refused as well, there was none yet");
        }

        // A held button: the first cast goes at once, the others with it only when the host's wizard had its chance (NeverCast).
        [Test]
        private static void TheLaterCastsOfAPressGoWithTheirOwnWord()
        {
            var casts = new CastMemory();
            float now = 1f;
            for (int number = 1; number <= 3; number++)
            {
                casts.Begins(50, number, now);
                now = 1f - now;
            }
            T.Check(casts.NeverMade(50, false, true, ref now) && now == 1f, "without the first one");
            T.Check(!casts.NeverMade(50, true, true, ref now) && now == 1f, "two turns more make no other side");
            T.Check(!casts.NeverMade(50, true, true, ref now), "nothing is taken out twice");
        }

        [Test]
        private static void OneThatMetACooldownOnTheHostIsTheLast()
        {
            var casts = new CastMemory();
            casts.Begins(50, 1, 0f);
            casts.Begins(50, 2, Pace);
            float now = Pace;
            T.Check(!casts.NeverMadeThis(50, 2, false, ref now) && now == Pace, "the first with this press was the host's too");
            T.Check(casts.NeverMadeThis(50, 1, false, ref now) && now == 0f, "it was not");
            T.Check(!casts.NeverMadeThis(50, 1, false, ref now), "no more");
        }

        // The wizard was stunned here before it met the press, and the host's was hit out of that cast.
        [Test]
        private static void TheVeryFirstCastWasTheHostsAlone()
        {
            var casts = new CastMemory();
            float now = 0f;
            T.Check(casts.CutThere(50, 1, false, false, Pace, ref now) && now == Pace, "the next one charges step by step, as the host's");
            T.Check(!casts.CutThere(50, 1, false, false, Pace, ref now) && now == Pace, "the same news again");
            T.Check(casts.Begins(50, 1, now) == 0f, "it began here after all: with what it had before");
            now = Pace;
            T.Check(!casts.CutThere(50, 1, false, false, 9f, ref now) && now == Pace, "one that began here has set it by itself");
            T.Check(casts.Begins(60, 1, now) == Pace && casts.NeverMade(60, false, false, ref now) == false && now == Pace, "the next begins with what is there");
            casts.Begins(0, 1, 0f);
            T.Check(casts.Begins(0, 1, Pace) == Pace, "casts whose press nobody knows are not one and the same");
        }

        [Test]
        private static void ACutCastTurnsAsOftenAsOnTheHost()
        {
            var casts = new CastMemory();
            float now = 1f;
            T.Check(casts.CutThere(50, 1, true, true, 0f, ref now) && now == 0f, "it never began here, three blades on the host");
            T.Check(!casts.CutThere(50, 1, true, true, 0f, ref now) && now == 0f, "the news of a fall comes many times");
            T.Check(!casts.CutThere(60, 1, true, false, 0f, ref now) && now == 0f, "two blades, or none");
            casts.Begins(70, 1, now);
            now = 1f; // three here, two there
            T.Check(casts.CutThere(70, 1, true, false, 0f, ref now) && now == 0f, "one blade more here than on the host");
            casts.Begins(80, 1, now);
            now = 1f;
            T.Check(!casts.CutThere(80, 1, true, true, 0f, ref now) && now == 1f, "as many");
        }

        [Test]
        private static void ACutCastCountsWhereItBelongs()
        {
            var casts = new CastMemory();
            float now = 0f;
            casts.Begins(65530, 1, now);
            now = 1f;
            casts.Begins(5, 1, now); // the count of inputs has gone round
            now = 0f;
            T.Check(casts.CutThere(65534, 1, true, true, 0f, ref now) && now == 1f, "in between: the later one is turned with it");
            T.Check(casts.NeverMade(5, false, true, ref now) && now == 0f, "without the later one: what the host's left");
            T.Check(casts.NeverMade(65534, false, true, ref now) && now == 1f, "and without that one");

            casts.Clear();
            casts.Begins(50, 1, 0f);
            casts.Begins(70, 1, Pace);
            now = 9f;
            T.Check(!casts.CutThere(60, 1, false, false, Pace, ref now) && now == 9f, "a later cast has set the pace anew");
            casts.Clear();
            casts.Begins(50, 3, 1f);
            now = 0f;
            T.Check(casts.CutThere(50, 2, true, true, 0f, ref now) && now == 1f && casts.NeverMade(50, true, true, ref now) == false,
                "two casts with one press: neither leaves another side");
        }

        [Test]
        private static void ACutCastBeforeAllThatIsKnownChangesNothing()
        {
            var casts = new CastMemory();
            for (ushort press = 11; press < 11 + CastMemory.Most; press++) casts.Begins(press, 1, 0f);
            float now = 0f;
            T.Check(!casts.CutThere(10, 1, true, true, 0f, ref now) && now == 0f, "too long ago");
            T.Check(casts.CutThere(30, 1, true, true, 0f, ref now) && now == 1f, "a new one has room");
            T.Check(!casts.NeverMade(11, true, true, ref now), "the first is out of the row");
            T.Check(casts.NeverMade(30, true, true, ref now) && now == 0f, "the new one is in it");

            casts.Clear();
            for (ushort press = 11; press < 11 + 2 * CastMemory.Most; press += 2) casts.Begins(press, 1, 0f);
            T.Check(casts.CutThere(12, 1, true, true, 0f, ref now) && now == 1f, "right after the oldest there is still room");
            T.Check(casts.Begins(14, 1, now) == now && casts.CutThere(16, 1, true, true, 0f, ref now) && casts.Begins(16, 1, now) == 1f, "a cast that is taken up again after others");
        }

        [Test]
        private static void OldCastsAreForgotten()
        {
            var casts = new CastMemory();
            for (ushort press = 1; press <= CastMemory.Most + 1; press++) casts.Begins(press, 1, press == 1 ? 1f : 0f);
            float now = 0f;
            T.Check(!casts.NeverMade(1, true, true, ref now) && now == 0f, "the first is out of the row");
        }

        // A cast that the host was hit out of and that never began here, ten minutes after the last one: it was put before that one.
        [Test]
        private static void ACutCastTenMinutesLaterIsTheLastOne()
        {
            foreach (int minutes in new[] { 1, 10, 17 })
            {
                var casts = new CastMemory();
                const ushort Old = 100;
                casts.Begins(Old, 1, 0f);
                float now = Pace;
                T.Check(casts.CutThere((ushort)(Old + 3600 * minutes), 1, false, false, 2f * Pace, ref now) && now == 2f * Pace, $"after {minutes} minutes: now {now}");
            }
            var late = new CastMemory();
            late.Begins(100, 1, 0f);
            float then = Pace;
            T.Check(!late.CutThere(90, 1, false, false, 2f * Pace, ref then) && then == Pace, "one before the last changes nothing");
        }

        // The word of a fall comes again and again: said twice, it must not take the cast before that one out too (LateShots.TakeCast).
        [Test]
        private static void ACastThatNeverBeganGoesOnce()
        {
            var casts = new CastMemory();
            casts.Begins(50, 1, 1f);
            casts.Begins(60, 1, 0f);
            float now = 1f;
            T.Check(casts.NeverMadeThis(60, 1, true, ref now) && now == 0f, "the side after the first throw");
            T.Check(!casts.NeverMadeThis(60, 1, true, ref now) && now == 0f, "the first throw stays");
        }
    }
}
