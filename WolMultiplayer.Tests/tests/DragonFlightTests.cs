// The way of a dragon that finds nobody, as in refused-sweep-water 2026-12-28_22-31-17.
using System;
using System.Collections.Generic;
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class DragonFlightTests
    {
        private const float Tick = 0.02f, Speed = 10f;

        // As AquaDragon.IdleState: it turns towards the side of its wizard, who stands at (0, 0).
        private sealed class Dragon
        {
            public float X, Y, Way, Age;
            public readonly DragonFlight Flight = new DragonFlight();

            public void Fly()
            {
                float side = (float)(Math.Atan2(-Y, -X) - Math.PI / 2 * (X * X + Y * Y < 9f ? 1 : 0.2));
                Way += (float)Math.IEEERemainder(side - Way, 2 * Math.PI) * 3f * Tick;
                X += Speed * Tick * (float)Math.Cos(Way);
                Y += Speed * Tick * (float)Math.Sin(Way);
                Age += Tick;
            }

            public DragonPlace Word => new DragonPlace { AgeMs = (ushort)Math.Round(Age * 1000), X = X, Y = Y, Way = SharedRun.Way((float)Math.Cos(Way), (float)Math.Sin(Way)) };
        }

        // later: by how much the guest's was made after the host's; the word takes delay.
        private static float ApartAtTheEnd(bool told, float later, float delay)
        {
            Dragon host = new Dragon { X = 2f }, guest = new Dragon { X = 2.4f, Y = 0.3f, Way = 0.2f };
            var ways = new List<DragonPlace>();
            var sent = new Queue<(float At, DragonPlace Word)>();
            for (int step = 0; step < 440; step++)
            {
                float now = step * Tick;
                host.Fly();
                ways.Add(host.Word);
                if (told && step % 5 == 0 && step % 35 != 0) sent.Enqueue((now + delay, host.Word)); // some are lost
                while (sent.Count > 0 && sent.Peek().At <= now) guest.Flight.Hears(sent.Dequeue().Word);
                if (now < later) continue;
                guest.Flight.Is(guest.Age, guest.X, guest.Y, guest.Way);
                guest.Flight.Step(out float x, out float y, out float turn);
                guest.X += x;
                guest.Y += y;
                guest.Way += turn;
                guest.Fly();
            }
            var there = ways[(int)Math.Round(guest.Age / Tick) - 1];
            return (float)Math.Sqrt(Math.Pow(guest.X - there.X, 2) + Math.Pow(guest.Y - there.Y, 2));
        }

        [Test]
        private static void ADragonThatWandersIsWhereTheHostsWasAtTheSameAge()
        {
            T.Check(ApartAtTheEnd(false, 0f, 0f) > 0.5f, $"by itself: {ApartAtTheEnd(false, 0f, 0f):0.00} units");
            foreach (var (later, delay) in new[] { (0f, 0.02f), (0f, 0.3f), (0.2f, 0.02f), (0.2f, 0.2f) })
                T.Check(ApartAtTheEnd(true, later, delay) < 0.4f, $"made {later} s later, told after {delay} s: {ApartAtTheEnd(true, later, delay):0.00} units");
        }

        // spells-water 2026-12-30_10-07-34, 281.8 s: the guest's was 90 ms ahead of the host's, and the word is under way for a while. The clock of one that has run out cannot be set any more.
        [Test]
        private static void ADragonBurstsWhenTheHostsWordOfItIsThere()
        {
            const float Frame = 1 / 60f;
            foreach (var (what, wordAt, from, to) in new[]
            {
                ("the word is 0.2 s late", 1.2f, 1.2f, 1.2f + 2 * Frame), ("in time", 0.95f, 1f, 1f + 2 * Frame), ("long before, the guest's is behind", 0.5f, 1f, 1f + 2 * Frame),
                ("never", 99f, 1f + DragonEnd.WaitSec - Frame, 1f + DragonEnd.WaitSec + 2 * Frame)
            })
            {
                float ends = 1f, waited = 0f, now = 0f;
                for (; now < ends; now += Frame)
                {
                    float longer = DragonEnd.Longer(now >= wordAt, ends - now, waited);
                    ends += longer;
                    waited += longer;
                }
                T.Check(now >= from && now <= to, $"{what}: it burst after {now:0.00} s, not between {from:0.00} and {to:0.00}");
            }
        }

        // moments-random-versus 2026-12-31_01-57-21, 41.2 s: 18 units a second, and the guest's took one step more than the host's. It touched a wizard whom the host's was 0.3 units short of.
        [Test]
        private static void ADragonTouchesNobodyInItsLastSteps()
        {
            const float Frame = 1 / 60f;
            foreach (float word in new[] { 0.5f, 1f, 1.01f, 1.2f, 99f })
            {
                float ends = 1f, waited = 0f;
                for (float now = 0f; now < ends; now += Frame)
                {
                    bool past = DragonEnd.IsPast(ends - now, waited);
                    T.Check(now <= 1f - DragonEnd.LastSec - Frame ? !past : now < 1f - DragonEnd.LastSec + 0.001f || past, $"told at {word} s: after {now:0.000} s of 1 it is {(past ? "" : "not ")}past");
                    float longer = DragonEnd.Longer(now >= word, ends - now, waited);
                    ends += longer;
                    waited += longer;
                }
            }
            T.Check(DragonEnd.LastSec > 2 * Frame && DragonEnd.CryToldSec > DragonEnd.LastSec + 2 * Frame, "a cry between the two is lost");
        }

        [Test]
        private static void TheHostsLastCryIsHeardOnce()
        {
            foreach (bool cried in new[] { false, true })
            {
                var back = DragonFlightWire.ReadEnd(DragonFlightWire.WriteEnd(new DragonEnd { Caster = 2, Cast = 7, Number = 1, Cried = cried, At = new float[2 * DragonFlightWire.MostPieces] }));
                T.Check(back.Cried == cried && back.Caster == 2 && back.At.Length == 2 * DragonFlightWire.MostPieces, $"cried {cried}: {back.Cried}, {back.At.Length} numbers");
            }
            T.Check(DragonEnd.CriesNow(true, 5f), "the host's cried, and nothing is heard");
            T.Check(!DragonEnd.CriesNow(true, 0.05f), "heard twice");
            T.Check(!DragonEnd.CriesNow(false, 5f), "heard though the host's was silent");
        }

        [Test]
        private static void ACryInTheMiddleOfTheFlightIsHeardOnce()
        {
            // moments-1 2027-01-02_01-33-23: the heads of the host's two grazed a knight 6.31 s after the cast, and only the bodies of the guest's touched him.
            const float Cried = 6.31f, Frame = 1 / 60f;
            int Heard(float own, float word, float from = 0f)
            {
                int times = 0;
                for (float age = from; age < 8f; age += Frame)
                    if (DragonEnd.Owes(age >= word ? Cried : 0f, own, age)) { times++; own = age; }
                return times;
            }
            T.Equal(1, Heard(0f, Cried + 0.05f), "never by itself");
            T.Equal(1, Heard(0f, Cried - 0.03f), "the word is here before this one is as old");
            T.Equal(1, Heard(3.2f, Cried + 0.05f), "the one before that, three seconds ago, is another");
            T.Equal(0, Heard(Cried - 0.05f, Cried + 0.05f), "its own came just before");
            T.Equal(0, Heard(Cried + 0.05f, Cried + 0.02f), "its own came just after");
            T.Equal(0, Heard(0f, 99f), "the host's was silent");
            T.Equal(0, Heard(0f, 0f, Cried + 1.5f), "who joined after it");
            T.Check(!DragonEnd.Owes(Cried, 0f, Cried + 0.05f), "its own may still come");
        }

        [Test]
        private static void TheWordOfABurstIsNoWordOfAFlight()
        {
            var end = DragonFlightWire.WriteEnd(new DragonEnd { Caster = 1, At = new[] { 1f, 2f } });
            T.Check(DragonFlightWire.IsEnd(end), "a burst is not known as one");
            T.Check(!DragonFlightWire.IsEnd(DragonFlightWire.Write(new List<DragonPlace> { new DragonPlace() })), "a flight is taken for a burst");
            foreach (var bad in new[] { new byte[] { 128, 1, 0, 0 }, new byte[] { 145, 1, 0, 0 } })
            {
                bool refused = false;
                try { DragonFlightWire.ReadEnd(bad); }
                catch (InvalidDataException) { refused = true; }
                T.Check(refused, $"{bad[0] - 128} places are taken");
            }
        }

        // spells-water 2026-12-29_12-09-08, 143.9 to 147 s: the host's game stood still and did not count 0.46 s of it. The guest's dragon flew on, and its clock was
        // set back by that much. Its age by the time since it was made was past every word of the host's in the end.
        [Test]
        private static void ADragonWhoseClockWasSetBackComesToTheHostsWay()
        {
            foreach (bool byItsClock in new[] { false, true })
            {
                Dragon host = new Dragon { X = 2f }, guest = new Dragon { X = 2f };
                const int stands = 200, back = 23;
                float told = 0f, apart = 0f;
                for (int step = 0; step < 400; step++)
                {
                    if (step < stands || step >= stands + back) host.Fly();
                    if (step == stands + back && byItsClock) guest.Age -= back * Tick;
                    if (step % 5 == 0) guest.Flight.Hears(host.Word);
                    guest.Flight.Is(guest.Age, guest.X, guest.Y, guest.Way);
                    guest.Flight.Step(out float x, out float y, out float turn);
                    guest.X += x;
                    guest.Y += y;
                    guest.Way += turn;
                    guest.Fly();
                    told = host.Age;
                }
                apart = (float)Math.Sqrt(Math.Pow(guest.X - host.X, 2) + Math.Pow(guest.Y - host.Y, 2));
                T.Check(byItsClock ? apart < 0.5f : apart > 1f, $"{(byItsClock ? "by its clock" : "by the time since it was made")}: {apart:0.00} units at {told:0.0} s");
            }
        }

        // The same run, 214.4 s: each piece of the great wave turns towards an enemy that the pieces before it have carried along.
        [Test]
        private static void AGreatWaveOfIceComesUpWhereTheHostsDoes()
        {
            float End(bool told, int late)
            {
                Dragon host = new Dragon { X = 4f }, guest = new Dragon { X = 4f, Way = 0.3f };
                var flight = new DragonFlight(0.5f);
                var words = new List<DragonPlace>();
                var places = new List<Dragon>();
                for (int piece = 0; piece < 40 + late; piece++)
                {
                    if (piece < 40)
                    {
                        host.Fly();
                        places.Add(new Dragon { X = host.X, Y = host.Y });
                        if (piece % 2 == 0) words.Add(host.Word);
                    }
                    if (told && piece >= late && (piece - late) / 2 < words.Count && (piece - late) % 2 == 0) flight.Hears(words[(piece - late) / 2]);
                    if (piece >= 40) continue;
                    flight.Is(guest.Age, guest.X, guest.Y, guest.Way);
                    flight.Step(out float x, out float y, out float turn);
                    guest.X += x;
                    guest.Y += y;
                    guest.Way += turn;
                    guest.Fly();
                }
                return (float)Math.Sqrt(Math.Pow(guest.X - places[39].X, 2) + Math.Pow(guest.Y - places[39].Y, 2));
            }
            T.Check(End(false, 0) > 0.4f, $"by itself: {End(false, 0):0.00} units");
            foreach (int late in new[] { 0, 2, 6 }) T.Check(End(true, late) < End(false, 0) / 2f, $"told {late} pieces later: {End(true, late):0.00} of {End(false, 0):0.00} units");
        }

        private static float Length(float[] wave) => (float)Math.Sqrt(wave[2] * wave[2] + wave[3] * wave[3]);

        // The host's wave had passed its wizard and turned round, the guest's a piece later: same place, same way, 0.31 and 0.54 units to the next piece (attack-meets-1
        // 2026-12-29_13-40-33, ninth piece). Told only the way, the guest's stayed that much faster.
        [Test]
        private static void AWaveThatTurnedRoundLaterGoesAsFastAsTheHosts()
        {
            var flight = new DragonFlight(0.5f);
            float host = 0f, here = 0f, pace = 0.54f;
            for (int piece = 0; piece < 6; piece++)
            {
                var word = WaveWayWire.Read(WaveWayWire.Write(new WavePlace { Number = 9, Step = (ushort)piece, X = host, Way = 0, Pace = WaveWayWire.PaceOf(0.31f) }));
                flight.Hears(new DragonPlace { AgeMs = (ushort)(word.Step * 50), X = word.X, Y = word.Y, Way = word.Way, Pace = WaveWayWire.LengthOf(word.Pace) });
                flight.Is(piece * 0.05f, here, 0f, 0f, pace);
                flight.Step(out float x, out _, out float turn, out float longer);
                T.Check(turn == 0f, "the way is the same");
                pace += longer;
                here += x + pace;
                host += 0.31f;
            }
            T.Check(Math.Abs(pace - 0.31f) < 0.02f && Math.Abs(here - host) < 0.05f, $"{pace:0.00} a piece, {here - host:0.00} units ahead");
        }

        // An Ice Wave of a wizard whose copy cast 0.7 units beside the host's: its fifth piece met a wall that the host's passed by (soak-coop-3p 2026-12-29_07-31-13, 1141.7 s).
        // The host tells every second piece; the words are here before the copy begins, or come two pieces late.
        [Test]
        private static void AStraightWaveThatBeganAsideIsOnTheHostsWayBeforeItsFifthPiece()
        {
            foreach (int late in new[] { -10, 0, 1 })
            {
                var flight = new DragonFlight(0.5f);
                float x = 0f, y = 0.7f;
                for (int piece = 0; piece < 5; piece++)
                {
                    for (int told = 1; told < 11; told += 2)
                        if (told + late == piece || piece == 0 && told + late < 0) flight.Hears(new DragonPlace { AgeMs = (ushort)(told * 50), X = told * 1.25f, Y = 0f, Way = 0, Pace = 1f });
                    flight.Is(piece * 0.05f, x, y, 0f, 1f);
                    flight.Step(out float dx, out float dy, out float turn, out float longer);
                    T.Check(turn == 0f && Math.Abs(longer) < 0.0001f, "it goes the same way as before");
                    x += dx + 1.25f;
                    y += dy;
                }
                T.Check(y < (late == 1 ? 0.18f : 0.1f) && Math.Abs(x - 6.25f) < 0.01f, $"words {late} pieces late: the fifth piece is at ({x:0.00}, {y:0.00})");
            }
        }

        [Test]
        private static void ThePaceOfAWaveKeepsItsLimits()
        {
            foreach (float length in new[] { 0f, 0.02f, 0.31f, 1f, 2.55f })
                T.Check(Math.Abs(WaveWayWire.LengthOf(WaveWayWire.PaceOf(length)) - length) < 0.006f, length + " there and back");
            T.Check(WaveWayWire.PaceOf(9f) == byte.MaxValue && WaveWayWire.PaceOf(-1f) == 0, "no more than the byte holds");
        }

        // As Wave.ActivateWave does it for the rocks of an earth mage: a fifth of each step turns towards the wizard, who stands at (wizardX, wizardY). The wave of
        // attack-meets-1 2026-12-28_21-24-42 passed him, came back and was 1.4 units from the host's.
        [Test]
        private static void TheRocksOfAnEarthMageComeUpWhereTheHostsDo()
        {
            float Farthest(bool told, int late, float wizardX, float wizardY)
            {
                var host = new float[] { 0f, -1.2f, 0.02f, -1f };
                var here = (float[])host.Clone();
                void Next(float[] wave)
                {
                    float x = wizardX - wave[0], y = wizardY - wave[1], far = (float)Math.Sqrt(x * x + y * y);
                    wave[2] = (wave[2] * 4f + x / far) / 5f;
                    wave[3] = (wave[3] * 4f + y / far) / 5f;
                    wave[0] += wave[2];
                    wave[1] += wave[3];
                }
                var flight = new DragonFlight(0.5f);
                var words = new List<WavePlace>();
                float farthest = 0f;
                for (int piece = 0; piece < 20; piece++)
                {
                    float x = here[0] - host[0], y = here[1] - host[1];
                    if (piece >= 10) farthest = Math.Max(farthest, (float)Math.Sqrt(x * x + y * y));
                    if (piece == 5)
                    {
                        float before = Length(here), aside = 1.4f / before;
                        here[0] -= aside * here[3];
                        here[1] += aside * here[2];
                    }
                    words.Add(WaveWayWire.Read(WaveWayWire.Write(new WavePlace { Number = 9, Step = (ushort)piece, X = host[0], Y = host[1], Way = SharedRun.Way(host[2], host[3]), Pace = WaveWayWire.PaceOf(Length(host)) })));
                    if (told && piece >= late)
                    {
                        var word = words[piece - late];
                        flight.Hears(new DragonPlace { AgeMs = (ushort)(word.Step * 50), X = word.X, Y = word.Y, Way = word.Way, Pace = WaveWayWire.LengthOf(word.Pace) });
                    }
                    float heads = (float)Math.Atan2(here[3], here[2]);
                    flight.Is(piece * 0.05f, here[0], here[1], heads, Length(here));
                    flight.Step(out x, out y, out float turn, out float longer);
                    here[0] += x;
                    here[1] += y;
                    float length = Math.Max(0f, Length(here) + longer);
                    here[2] = length * (float)Math.Cos(heads + turn);
                    here[3] = length * (float)Math.Sin(heads + turn);
                    Next(host);
                    Next(here);
                }
                return farthest;
            }
            for (float x = -2f; x <= 2f; x++)
                for (float y = -2f; y <= 1f; y++)
                {
                    T.Check(Farthest(false, 0, x, y) > 0.45f, $"wizard at {x} {y}, by itself: {Farthest(false, 0, x, y):0.00} units");
                    foreach (int late in new[] { 0, 1 }) T.Check(Farthest(true, late, x, y) < 0.4f, $"wizard at {x} {y}, told {late} pieces later: {Farthest(true, late, x, y):0.00} units");
                }
        }

        [Test]
        private static void AWordThatWasOvertakenSaysNothing()
        {
            var flight = new DragonFlight();
            for (int i = 0; i <= 10; i++) flight.Is(i * Tick, 0f, 0f, 0f);
            flight.Hears(new DragonPlace { AgeMs = 180, X = 1f });
            flight.Hears(new DragonPlace { AgeMs = 100, X = 9f });
            flight.Step(out float x, out _, out _);
            T.Check(Math.Abs(x - DragonFlight.Part) < 0.001f, x + " towards the newer one");
        }

        [Test]
        private static void AWordAboutDragonsKeepsItsLimits()
        {
            var one = new DragonPlace { Caster = 3, Cast = 255, Number = 9, AgeMs = 8999, X = -120.5f, Y = 301.25f, Way = 200, CriedMs = 6313 };
            var back = DragonFlightWire.Read(DragonFlightWire.Write(new List<DragonPlace> { one, one }));
            T.Check(back.Count == 2 && back[1].Equals(one), "there and back");
            T.Throws<InvalidDataException>(() => DragonFlightWire.Read(DragonFlightWire.Write(new List<DragonPlace>())), "none");
            T.Throws<InvalidDataException>(() => DragonFlightWire.Read(DragonFlightWire.Write(new List<DragonPlace> { new DragonPlace { Caster = 4 } })), "a fifth wizard");
            T.Throws<InvalidDataException>(() => DragonFlightWire.Read(DragonFlightWire.Write(new List<DragonPlace> { new DragonPlace { X = float.NaN } })), "no place");
            var many = new List<DragonPlace>();
            for (int i = 0; i < 100; i++) many.Add(one);
            T.Check(DragonFlightWire.Read(DragonFlightWire.Write(many)).Count == DragonFlightWire.Most, "no more than a message holds");
        }
    }
}
