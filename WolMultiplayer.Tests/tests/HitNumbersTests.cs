// Network/HitNumbersWire.cs and Network/RepeatedNews.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HitNumbersTests
    {
        private static HitNumber One(int damage, ushort target = 0x4001) => new HitNumber { Target = target, Damage = damage, Size = 1 };

        private static HitLook Look(ushort enemy) => new HitLook { Enemy = enemy, Element = 1, Spark = SparkSize.Small };
        private static readonly List<HitNumber> NoHits = new List<HitNumber>();
        private static readonly List<HitLook> NoLooks = new List<HitLook>();

        [Test]
        private static void ArrivesAsItWas()
        {
            var sent = new List<HitNumber>();
            foreach (int damage in new[] { 0, 1, 127, 128, 16383, 16384, int.MaxValue }) sent.Add(One(damage));
            for (int color = 0; color <= 4; color++)
                sent.Add(new HitNumber { Target = HitNumber.OfWizard(color % 4), Damage = 9, Color = (NumberColor)color, Shielded = color == 1, Critical = color == 2,
                                         FromLeft = color == 3, Icon = (byte)(color % 3), Size = 255 });
            sent.Add(new HitNumber { Target = 7, Guard = true, Color = NumberColor.Grey });
            for (int color = 0; color <= 4; color++)
                sent.Add(new HitNumber { Target = 7, Partner = true, Damage = 300, Color = (NumberColor)color, Guard = false, Shielded = color == 1, Critical = color == 2, Icon = (byte)(color % 3), Size = 9 });
            sent.Add(new HitNumber { Target = 7, Partner = true, Guard = true, Color = NumberColor.Boosted });
            var looks = new List<HitLook>();
            for (byte element = 0; element <= HitLook.MostElement; element++)
                looks.Add(new HitLook { Enemy = (ushort)(0x4001 + element), Element = element, Critical = element == 1, Guarded = element == 2, Shielded = element == 3,
                                        FromStatus = element == 4, Armored = element == 5 || element == 7, Partner = element >= 6, Spark = (SparkSize)(element % 4), From = (byte)(element * 7),
                                        Burst = element % 3 == 0 ? default(BlowBurst) : BlowBurst.Of((byte)(element % 3), element * -0.5f, 0.25f, element * -70000, element), X = (short)(element * -3000), Y = (short)(element * 3001) });
            var back = HitNumbersWire.Read(HitNumbersWire.Write(65535, sent, looks), out ushort number, out var backLooks);
            T.Equal(65535, (int)number, "number");
            T.Check(back.SequenceEqual(sent), "the same numbers");
            T.Check(backLooks.SequenceEqual(looks), "the same looks");
            T.Equal("3", string.Join(" ", backLooks.Where(l => l.ShieldHolds).Select(l => l.Element.ToString()).ToArray()), "a shield that holds");
            T.Check(!new HitLook { Shielded = true }.ShieldHolds, "a shield that is used up");
            T.Equal(3 + 5 + 1 + 9, HitNumbersWire.Write(1, new List<HitNumber> { One(35) }, new List<HitLook> { Look(1) }).Length, "bytes for one hit");
            T.Equal(7, HitNumbersWire.Write(1, NoHits, new List<HitLook> { new HitLook { Enemy = 1, Burst = BlowBurst.Of(BlowBurst.FireOrb, 1f, 1f, 5, 1) } }).Length
                       - HitNumbersWire.Write(1, NoHits, new List<HitLook> { Look(1) }).Length, "bytes for the place of a burst, its shot and the how manieth it is");
            T.Equal("7.9375 -8", string.Join(" ", new[] { BlowBurst.Of(1, 100f, -100f, 5, 1) }.SelectMany(b => new[] { b.OffX, b.OffY }).Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()), "too far to be told");
            HitNumbersWire.Read(HitNumbersWire.Write(1, NoHits, looks), out _, out backLooks);
            T.Equal(looks.Count, backLooks.Count, "looks without a number");
        }

        [Test]
        private static void TheStopOfALuckyBlowComesWithItsNumber()
        {
            foreach (bool stops in new[] { false, true })
                foreach (int many in new[] { 1, HitNumbersWire.Most })
                {
                    var sent = Enumerable.Repeat(One(308), many).ToList();
                    var back = HitNumbersWire.Read(HitNumbersWire.Write(1, sent, new List<HitLook> { Look(1) }, stops), out _, out var looks, out bool read);
                    T.Check(back.SequenceEqual(sent) && looks.Count == 1, "the numbers and looks beside it");
                    T.Equal(stops, read, "the stop");
                }
            HitNumbersWire.Read(HitNumbersWire.Write(1, NoHits, NoLooks, true), out _, out _, out bool alone);
            T.Check(alone, "a stop without a number");
        }

        [Test]
        private static void TheMostOfOneMessageFitIntoAPacket()
        {
            byte[] data = HitNumbersWire.Write(1, Enumerable.Repeat(One(99999), HitNumbersWire.Most).ToList(), Enumerable.Repeat(Look(1), HitNumbersWire.Most).ToList());
            T.Check(data.Length < 1000, data.Length + " bytes");
            T.Equal(HitNumbersWire.Most, HitNumbersWire.Read(data, out _, out var looks).Count, "read");
            T.Equal(HitNumbersWire.Most, looks.Count, "looks");
            var burst = Look(1);
            burst.Burst = BlowBurst.Of(BlowBurst.FireArc, 1f, 1f, int.MinValue, 300);
            data = HitNumbersWire.Write(1, Enumerable.Repeat(One(99999), HitNumbersWire.Most).ToList(), Enumerable.Repeat(burst, HitNumbersWire.Most).ToList());
            T.Check(data.Length < 1000, data.Length + " bytes, each with a burst");
        }

        [Test]
        private static void WrongOnesAreRefused()
        {
            void Refused(byte[] data, string what) => T.Throws<InvalidDataException>(() => HitNumbersWire.Read(data, out _, out _), what);
            Refused(HitNumbersWire.Write(1, NoHits, NoLooks), "none");
            Refused(HitNumbersWire.Write(1, Enumerable.Repeat(One(1), HitNumbersWire.Most + 1).ToList(), NoLooks), "too many");
            Refused(HitNumbersWire.Write(1, new List<HitNumber> { One(1, HitNumber.OfWizard(4)) }, NoLooks), "a fifth wizard");
            Refused(HitNumbersWire.Write(1, NoHits, Enumerable.Repeat(Look(1), HitNumbersWire.Most + 1).ToList()), "too many looks");
            Refused(HitNumbersWire.Write(1, NoHits, new List<HitLook> { Look(HitNumber.OfWizard(0)) }), "the look of a hit on a wizard");
            Refused(HitNumbersWire.Write(1, NoHits, new List<HitLook> { new HitLook { Enemy = 1, Element = HitLook.MostElement + 1 } }), "no such element");
            Refused(HitNumbersWire.Write(1, NoHits, new List<HitLook> { new HitLook { Enemy = 1, Burst = BlowBurst.Of(BlowBurst.Last + 1, 1f, 1f, 5, 1) } }), "no such burst");
            Refused(HitNumbersWire.Write(1, NoHits, new List<HitLook> { new HitLook { Enemy = 1, Burst = BlowBurst.Of(BlowBurst.FireArc, 1f, 1f, 0, 1) } }), "the burst of no shot");
            Refused(HitNumbersWire.Write(1, NoHits, new List<HitLook> { new HitLook { Enemy = 1, Burst = BlowBurst.Of(BlowBurst.FireArc, 1f, 1f, 5, 0) } }), "a burst that is not the first nor any other");
            Refused(new byte[] { 1, 0, 1, 1, 0, 7, 5, 9, 1, 0 }, "the heal of a partner");
            Refused(new byte[] { 1, 0, 1, 1, 0xFF, 7, 0, 9, 1, 0 }, "the partner of a wizard");
            Refused(new byte[] { 1, 0, 1, 1, 0, 6, 9, 1 }, "the heal of an enemy as a floor begins");
            Refused(new byte[] { 1, 0, 1, 1, 0, 0xC0, 9, 1 }, "no such icon");
            Refused(new byte[] { 1, 0, 1, 1, 0, 0, 9, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F }, "more than an int");
            Refused(new byte[] { 1, 0, 1, 1, 0, 0, 9, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0 }, "without end");
            Refused(new byte[] { 1, 0, 1, 1, 0, 0, 9, 1, 0, 0 }, "a byte left over");
            T.Throws<EndOfStreamException>(() => HitNumbersWire.Read(new byte[] { 1, 0, 1, 1, 0, 0, 9 }, out _, out _), "cut short");
        }

        [Test]
        private static void TheSparkFliesFromTheAttacker()
        {
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                double at = degrees * Math.PI / 180, back = HitLook.AngleOf(HitLook.DirectionOf((float)Math.Cos(at), (float)Math.Sin(at)));
                T.Check(Math.Cos(back - at) > 0.998, $"{degrees} degrees");
            }
            T.Check(HitLook.SparkOf(24) == SparkSize.Small && HitLook.SparkOf(25) == SparkSize.Medium && HitLook.SparkOf(49) == SparkSize.Medium
                && HitLook.SparkOf(50) == SparkSize.Large, "sizes");
        }

        [Test]
        private static void TheSparkIsWhereTheHostsWasHit()
        {
            T.Check(HitLook.Told(-3.83f) == -61 && HitLook.Told(1e9f) == short.MaxValue && HitLook.Told(-1e9f) == short.MinValue, "in 1/16 of a unit, and no further than it goes");
            T.Equal(HitLook.Spot.AsTheNewsCame, HitLook.WhereShown(0.2f, 1.9f), "the water minion went on while the look waited");
            T.Equal(HitLook.Spot.Now, HitLook.WhereShown(3f, 0f), "the mage had yet to teleport here");
            T.Equal(HitLook.Spot.Now, HitLook.WhereShown(0.6f, 0.1f), "it walks a little behind the host's: where it is nearer");
            T.Equal(HitLook.Spot.AsTheNewsCame, HitLook.WhereShown(0f, 0f), "it stands still");
            T.Equal(HitLook.Spot.Now, HitLook.WhereShown(-1f, 0.3f), "it did not stand here as the news came");
            T.Equal(HitLook.Spot.Hosts, HitLook.WhereShown(3f, 4f), "a jump that it never makes here, or far behind in a dash");
            T.Equal(HitLook.Spot.Hosts, HitLook.WhereShown(-1f, 3f), "nor then");
        }

        // As OverheadNumberPool.SumAllNumbers does it.
        [Test]
        private static void OneNumberForEachTargetAndFrame()
        {
            var frame = new List<HitNumber>();
            HitNumber.Sum(frame, new HitNumber { Target = 1, Damage = 10, Size = 5 });
            HitNumber.Sum(frame, new HitNumber { Target = 2, Damage = 7 });
            HitNumber.Sum(frame, new HitNumber { Target = 1, Damage = 25, Size = 3, Critical = true });
            HitNumber.Sum(frame, new HitNumber { Target = 1, Damage = 100, Color = NumberColor.Boosted });
            HitNumber.Sum(frame, new HitNumber { Target = 1, Guard = true });
            T.Equal(2, frame.Count, "targets");
            T.Check(frame[0].Damage == 35 && frame[0].Size == 5 && frame[0].Critical, "added up, but not another color or the word");
            T.Check(frame[1].Damage == 7 && !frame[1].Critical, "another target");
            HitNumber.Sum(frame, new HitNumber { Target = 3, Guard = true });
            HitNumber.Sum(frame, new HitNumber { Target = 3, Damage = 4 });
            HitNumber.Sum(frame, new HitNumber { Target = 4, Blank = true });
            HitNumber.Sum(frame, new HitNumber { Target = 4, Damage = 4 });
            T.Check(frame[2].Guard && frame[2].Damage == 0 && frame[3].Blank && frame[3].Damage == 0, "the first one stays");
        }

        // The lightning boss and his partner have one id. A blow that strikes both in one frame has a number over each.
        [Test]
        private static void APartnerHasANumberOfItsOwn()
        {
            var frame = new List<HitNumber>();
            HitNumber.Sum(frame, One(10));
            HitNumber.Sum(frame, new HitNumber { Target = 0x4001, Partner = true, Damage = 20, Size = 1 });
            HitNumber.Sum(frame, new HitNumber { Target = 0x4001, Partner = true, Damage = 5, Size = 1 });
            HitNumber.Sum(frame, One(1));
            var back = HitNumbersWire.Read(HitNumbersWire.Write(7, frame, NoLooks), out _, out _);
            T.Check(back.Count == 2 && back[0].Damage == 11 && !back[0].Partner && back[1].Damage == 25 && back[1].Partner, "11 over the boss, 25 over the partner");
        }

        [Test]
        private static void AHealGoesTheSameWay()
        {
            HitNumber Heal(int amount, bool doubled = false, bool full = false, NumberColor color = NumberColor.Heal) => new HitNumber
                { Target = HitNumber.OfWizard(1), Damage = amount, Critical = doubled, FromLeft = doubled, Shielded = full, Color = color, Size = 1 };
            var sent = new List<HitNumber> { Heal(6, true), Heal(3, false, true), Heal(20, false, false, NumberColor.HealOnArrival) };
            var back = HitNumbersWire.Read(HitNumbersWire.Write(7, sent, NoLooks), out _, out _);
            for (int i = 0; i < sent.Count; i++) T.Equal(sent[i], back[i], "heal " + i);
            var enemy = new HitNumber { Target = 7, Damage = 16, Critical = true, Color = NumberColor.Heal, Size = 1 };
            T.Equal(enemy, HitNumbersWire.Read(HitNumbersWire.Write(8, new List<HitNumber> { enemy }, NoLooks), out _, out _)[0], "a super rogue heals itself");
            T.Check(!new HitNumber { Color = NumberColor.Reduced }.IsHeal && back[0].IsHeal && back[2].IsHeal, "which are heals");

            var frame = new List<HitNumber>();
            HitNumber.Sum(frame, Heal(3));
            HitNumber.Sum(frame, Heal(6, true, true));
            HitNumber.Sum(frame, new HitNumber { Target = HitNumber.OfWizard(1), Damage = 50, Color = NumberColor.Wizard });
            T.Check(frame.Count == 1 && frame[0].Damage == 9 && frame[0].Critical && frame[0].Shielded && !frame[0].FromLeft,
                "added up: large, at full health, with the first one's star; a blow is no heal");
        }

        // moments-2 2026-12-28_13-30-48, 285.0 s: a blow and a heal in one frame. The host heard the heal, its friends did not.
        [Test]
        private static void AHealAfterABlowIsHeard()
        {
            ushort wizard = HitNumber.OfWizard(1);
            HitNumber Heal(int amount, bool full = false) => new HitNumber { Target = wizard, Damage = amount, Color = NumberColor.Heal, Shielded = full, Size = 1 };
            var frame = new List<HitNumber>();
            HitNumber.Sum(frame, new HitNumber { Target = wizard, Damage = 1, Color = NumberColor.Wizard, Size = 1 });
            HitNumber.Sum(frame, Heal(5));
            HitNumber.Sum(frame, Heal(2, true));
            HitNumber.Sum(frame, new HitNumber { Target = wizard, Damage = 3, Color = NumberColor.Wizard });
            var back = HitNumbersWire.Read(HitNumbersWire.Write(7, frame, NoLooks), out _, out _);
            T.Check(back.Count == 2 && back[0].Damage == 4 && !back[0].IsOnlyHeard, "the number is the blow's");
            T.Check(back[1].IsOnlyHeard && back[1].Damage == 7 && back[1].Shielded, "the heals together are one sound, at full health");
            T.Check(!Heal(5).IsOnlyHeard && !new HitNumber { Icon = 1 }.IsOnlyHeard, "a heal alone has its number, and so has a blow with an icon");
        }

        [Test]
        private static void EachIsShownOnceAlsoWhenPacketsAreLost()
        {
            var random = new Random(4);
            RepeatedNews host = new RepeatedNews(HitNumbersWire.RepeatSec), guest = new RepeatedNews(HitNumbersWire.RepeatSec);
            int shown = 0, twice = 0, late = 0;
            float latest = 0f;
            var had = new HashSet<ushort>();
            var sentAt = new Dictionary<ushort, float>();
            void Arrive(byte[] message, float now)
            {
                if (random.Next(100) < 5) return;
                HitNumbersWire.Read(message, out ushort number, out _);
                if (!guest.IsNew(number)) return;
                shown++;
                if (!had.Add(number)) twice++;
                latest = Math.Max(latest, now - sentAt[number]);
                if (now - sentAt[number] > 0.13f) late++;
            }
            for (int frame = 0; frame < 6060; frame++)
            {
                float now = frame / 60f;
                if (frame < 6000) Arrive(host.Add(n => { sentAt[n] = now; return HitNumbersWire.Write(n, new List<HitNumber> { One(5) }, NoLooks); }, now), now);
                host.Repeat(now, m => Arrive(m, now));
            }
            T.Check(shown >= 5990, $"{shown} of 6000 shown at 5 % loss");
            T.Equal(0, twice, "shown twice");
            T.Check(late <= 3 && latest < 0.33f, $"{late} later than 0.13 s, the latest {latest:F2} s after the hit");
        }

        // The look and the sound of a hit or a heal come only with this message.
        [Test]
        private static void APauseOfTheLineLosesNone()
        {
            RepeatedNews host = new RepeatedNews(HitNumbersWire.RepeatSec), guest = new RepeatedNews(HitNumbersWire.RepeatSec);
            int shown = 0;
            for (int frame = 0; frame < 120; frame++)
            {
                float now = frame / 60f;
                void Arrive(byte[] message)
                {
                    if (now >= 0.5f && now < 0.75f) return;
                    HitNumbersWire.Read(message, out ushort number, out _);
                    if (guest.IsNew(number)) shown++;
                }
                if (frame < 90) Arrive(host.Add(n => HitNumbersWire.Write(n, NoHits, new List<HitLook> { Look(1) }), now));
                host.Repeat(now, Arrive);
            }
            T.Equal(90, shown, "shown, with a line that lets nothing through for a quarter of a second");
        }

        // As in fault-jitter-50 2027-01-02_12-14-29: the word was here up to 74 ms before the guest's partner of the lightning boss was made, and she came then.
        [Test]
        private static void ANumberWaitsForThePartnerThatIsNotMadeYet()
        {
            T.Equal(Arrival.ToCome, HitNumber.ArrivalOver(Arrival.Here, true, false), "the boss stands here, his partner does not");
            T.Equal(Arrival.Here, HitNumber.ArrivalOver(Arrival.Here, true, true), "both stand here");
            T.Equal(Arrival.Here, HitNumber.ArrivalOver(Arrival.Here, false, false), "over the boss himself");
            T.Equal(Arrival.Gone, HitNumber.ArrivalOver(Arrival.Gone, true, false), "the boss is gone: nobody comes any more");
            T.Equal(Arrival.ToCome, HitNumber.ArrivalOver(Arrival.ToCome, true, false), "the boss is to come");
            var early = new EarlyNews<HitNumber>(HitNumber.SeenSec);
            early.Add(new HitNumber { Target = 16439, Partner = true, Damage = 18 }, 67.34f);
            T.Equal(0, early.Take(67.39f, hit => HitNumber.ArrivalOver(Arrival.Here, hit.Partner, false)).Count, "before the statue bursts");
            T.Equal(1, early.Take(67.404f, hit => HitNumber.ArrivalOver(Arrival.Here, hit.Partner, true)).Count, "as it bursts");
        }

        // The blow that killed a seeker: its number mostly comes in the frame of the death's news or the next, and at the latest with the last repeat.
        [Test]
        private static void TheNumberOfABlowStillBelongsToADeathOfJustNow()
        {
            foreach (var (since, belongs) in new[] { (0f, true), (0.017f, true), (0.35f, true), (0.6f, false), (float.PositiveInfinity, false), (-1f, false) })
                T.Equal(belongs, HitNumber.StillBelongs(since), $"{since} s after the death");
        }
    }
}
