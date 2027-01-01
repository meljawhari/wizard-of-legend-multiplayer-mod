using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StunRecoverTests
    {
        [Test]
        private static void TheNewsIsChecked()
        {
            var news = new StunRecover { Enemy = 0xFFFE, X = 3f, Y = -4.5f };
            byte[] good = StunRecoverWire.Write(news);
            T.Equal(news, StunRecoverWire.Read(good), "an enemy is over its stun");
            T.Throws<InvalidDataException>(() => StunRecoverWire.Read(StunRecoverWire.Write(new StunRecover { Y = float.NaN })), "no place");
            T.Throws<InvalidDataException>(() => StunRecoverWire.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            T.Throws<EndOfStreamException>(() => StunRecoverWire.Read(good.Take(good.Length - 1).ToArray()), "cut short");
            var ice = new StunRecover { Enemy = 0xFFFE, Ice = true, State = 200, StoodMs = 33 };
            byte[] breaks = StunRecoverWire.Write(ice);
            T.Equal(ice, StunRecoverWire.Read(breaks), "its ice breaks");
            T.Throws<InvalidDataException>(() => StunRecoverWire.Read(breaks.Concat(new byte[8]).ToArray()), "ice with a place");
            T.Throws<InvalidDataException>(() => StunRecoverWire.Read(breaks.Take(breaks.Length - 1).Concat(new byte[] { 101 }).ToArray()), "ice that no guest has to make up for");
            good[2] = 2;
            T.Throws<InvalidDataException>(() => StunRecoverWire.Read(good), "neither a stun nor ice");
        }

        // ground-aims 2026-12-27_19-56-34, 133.0 s: a coffin gets up and dies 16 ms later; no message told of the state in between.
        [Test]
        private static void AGuestShowsItAsOftenAsTheHost()
        {
            // The states of the host's enemy after its stun, and those of them that a guest heard of.
            foreach (var one in new[]
            {
                new { What = "it got up", Host = new[] { "Ready" }, Guest = new[] { "Ready" }, Times = 1 },
                new { What = "up for 16 ms, then dead", Host = new[] { "Ready", "Dead" }, Guest = new[] { "Dead" }, Times = 1 },
                new { What = "up and hit again at once", Host = new[] { "Ready", "Hurt", "Dead" }, Guest = new[] { "Hurt", "Dead" }, Times = 1 },
                new { What = "killed in its stun", Host = new[] { "Dead" }, Guest = new[] { "Dead" }, Times = 0 },
                new { What = "dead there, up here", Host = new[] { "Dead" }, Guest = new[] { "Ready", "Dead" }, Times = 0 },
            })
            {
                int told = 0;
                T.Equal(one.Times, Play(one.Host, true, true, ref told), one.What + ", on the host");
                int heard = told;
                T.Equal(one.Times, heard + Play(one.Guest, true, false, ref told), one.What + ", on the guest");
                T.Equal(heard, told, one.What + ": a guest tells nobody");
            }
            int none = 0;
            T.Equal(1, Play(new[] { "Idle" }, false, false, ref none), "a wizard, on a guest");
            T.Equal(1, Play(new[] { "Idle" }, false, true, ref none), "a wizard, on the host");
            T.Equal(0, none, "every screen shows a wizard's itself");
        }

        // moments-random 2026-12-30_08-26-08, 290.9 s: 33 ms in the ice, between two messages.
        [Test]
        private static void IceThatNoMessageToldOfIsSeenOnTheGuest()
        {
            foreach (var one in new[]
            {
                new { What = "33 ms, never heard of", Sec = 0.033f, SameFrame = false, Had = false, Next = false, StandsMs = 33 },
                new { What = "the copy was frozen too", Sec = 0.033f, SameFrame = false, Had = true, Next = false, StandsMs = 0 },
                new { What = "it is in the next ice", Sec = 0.033f, SameFrame = false, Had = false, Next = true, StandsMs = 0 },
                new { What = "gone in the frame in which it came", Sec = 0f, SameFrame = true, Had = false, Next = false, StandsMs = 0 },
                new { What = "a very short frame", Sec = 0.0001f, SameFrame = false, Had = false, Next = false, StandsMs = 1 },
                new { What = "a guest that joined while it was frozen", Sec = 2.25f, SameFrame = false, Had = false, Next = false, StandsMs = 100 },
            })
                T.Equal(one.StandsMs, (int)(StunRecover.StandsFor(StunRecover.Stood(one.Sec, one.SameFrame), one.Had, one.Next) * 1000f + 0.5f), one.What);
        }

        // moments-4 2027-01-01_00-13-44, 326.5 s: the guest's game stood still, and it knew the stun after the ice before the word about the ice.
        [Test]
        private static void OnlyACopyThatIsFrozenIsInTheNextIce()
        {
            T.Equal(false, StunRecover.IsInTheNextIce(7, 8, false), "it is stunned by now");
            T.Equal(true, StunRecover.IsInTheNextIce(7, 8, true), "frozen again");
            T.Equal(false, StunRecover.IsInTheNextIce(7, 7, true), "the ice that broke");
            T.Equal(false, StunRecover.IsInTheNextIce(7, -1, true), "it follows no state yet");
        }

        // spells-water 2026-12-27_15-05-27, 99.3 s: frozen for 8 ms. Every ice that breaks on the host is told of, those of a refreeze are not.
        [Test]
        private static void IceBreaksOnlyWhereTheHostsDoes()
        {
            T.Equal(StunRecover.Step.Shows | StunRecover.Step.Tells, StunRecover.WhenOver(true, true, true), "an enemy's, on the host");
            T.Equal(StunRecover.Step.Nothing, StunRecover.WhenOver(true, true, false), "an enemy's, on a guest by itself");
            T.Equal(StunRecover.Step.Nothing, StunRecover.WhenOver(false, true, true), "frozen again at once");
            T.Equal(StunRecover.Step.Shows, StunRecover.WhenOver(true, false, false), "a wizard's, on a guest");
        }

        // moments-random 2026-12-29_13-17-58, 339.4 s, and 14-07-22, 335 s: hit out of its ice and frozen again in one frame of the host.
        [Test]
        private static void TheIceOfTheNextFreezeStays()
        {
            // 40: frozen, 41: the blow, with which the ice broke, 42: frozen again
            T.Check(StunRecover.IsTheIceBefore(41, 42), "the new state came before the word");
            T.Check(!StunRecover.IsTheIceBefore(41, 40), "still in the ice that broke");
            T.Check(!StunRecover.IsTheIceBefore(41, 41), "in the blow");
            T.Check(!StunRecover.IsTheIceBefore(41, -1), "in no state of the host's yet");
            T.Check(StunRecover.IsTheIceBefore(255, 0) && !StunRecover.IsTheIceBefore(0, 255), "past the last number");
        }

        // As the game's stun ends: the stars stay through another blow, and go without a word before a death or a fall.
        private static int Play(string[] after, bool hostsEnemy, bool isHost, ref int told)
        {
            string next = after.FirstOrDefault(state => state != "Hurt") ?? "";
            if (next == "") return 0;
            var step = StunRecover.WhenOver(next != "Dead" && next != "Fall", hostsEnemy, isHost);
            if ((step & StunRecover.Step.Tells) != 0) told++;
            return (step & StunRecover.Step.Shows) != 0 ? 1 : 0;
        }
    }
}
