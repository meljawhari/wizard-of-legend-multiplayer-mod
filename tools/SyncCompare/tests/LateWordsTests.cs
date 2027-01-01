// The host's word that a chaos ball has no room came after the guest's had struck: stopped-ball 2026-12-30_12-33-57, 38.4 s.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LateWordsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Session Strike(string slot = "w1", string arcana = "UseChaosBasic", double x = 1.34, double ends = 0.07, double word = 0.07, double burst = 0)
        {
            const double At = 90;
            var s = new Session();
            s.Guest.Add(New(At, "atk", "20", "w1", "UseChaosBasic", "1.33", "-0.01"));
            s.Guest.Add(New(At + burst, "cos", "31", "DashAirBurst", "2.58", "-0.01", "1.00", "90", "4-4-4-1", "Actor"));
            s.Guest.Add(New(At, "snd", "51", "ChaosBall", "1.33", "-0.01", "1", "0", "0", "-1.00", "1.03"));
            s.Guest.Add(New(At + ends, "went", "a20", "3.33", "-0.01"));
            if (slot != "") s.Guest.Add(New(At + word, "over", slot, arcana, x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture), "-0.01"));
            return s;
        }

        private static void Check(string what, bool clean, Session s)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind is "atk" or "cos" or "snd").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        [Test]
        private static void AStrokeThatTheLateWordEnded()
        {
            Check("ended with the word", true, Strike());
            Check("no word at all", false, Strike(slot: ""));
            Check("another wizard's", false, Strike(slot: "w2"));
            Check("another arcana", false, Strike(arcana: "UseFlakField"));
            Check("the host's stood elsewhere", false, Strike(x: 3.5));
            Check("it went on after the word", false, Strike(ends: 0.3));
            Check("a burst of another moment", false, Strike(burst: 0.4));
            Check("it had ended long before the word", false, Strike(word: 0.3));
        }

        // cast-back-lancers 2026-12-30_12-50-46, 12.7 s.
        private static Session Leap(double x = -2.77, double leapt = 0.13, double gone = 0.18, bool word = true, bool leaps = true, string y = "1.77")
        {
            const double At = 90;
            var s = new Session();
            s.Guest.Add(New(At, "cos", "17", "PhantomLancer.0", "-2.77", "1.77", "1.00", "90", "2-2-4-2", "Actor"));
            string place = x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            s.Guest.Add(New(At + leapt, "cos", "18", leaps ? "DustEmitter" : "ChaosLightningBurst", place, y, "-", "-", "-", "-"));
            s.Guest.Add(New(At + leapt, "snd", "35", leaps ? "StandardJump" : "ChaosLightningCrackle", place, y, "1", "0", "0", "-1.00", "0.95"));
            if (word) s.Guest.Add(New(At + gone, "gone", "w1", "PhantomLancer", "UsePhantomLancers", gone.ToString("F2", System.Globalization.CultureInfo.InvariantCulture), "1"));
            return s;
        }

        [Test]
        private static void TheLeapOfALancerThatWasTakenBack()
        {
            Check("a leap just before the word", true, Leap());
            Check("nobody took the lancer back", false, Leap(word: false));
            Check("somebody else's leap", false, Leap(x: 1.2));
            Check("a leap after the lancer had gone", false, Leap(leapt: 0.4));
            Check("it found nobody and vanished", true, Leap(leaps: false, y: "2.77")); // cast-back-lancers-versus 2026-12-30_13-24-01, 16.9 s
            Check("a flash that is not at its portal", false, Leap(leaps: false));
            Check("the flash with which it came", false, Leap(leaps: false, y: "2.77", leapt: 0.02));
        }

        // The numbers of 1758.387 s, with the word 0.03 s after the turn.
        private static Session Turned(string slot = "w3", double x = 10.30, double ends = 0.03, double sound = 0)
        {
            const double At = 90;
            var s = new Session();
            foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(At - 0.07, "atk", "10", "w3", "UseIceBoomerang", "12.02", "-28.38"));
            s.Host.Add(New(At - 0.01, "went", "a10", "11.70", "-28.41"));
            s.Guest.Add(New(At, "went", "a10", "10.77", "-28.46"));
            s.Guest.Add(New(At, "atk", "20", "w3", "UseIceBoomerang", "10.27", "-28.48"));
            s.Guest.Add(New(At + sound, "snd", "51", "IceSolidify", "10.27", "-28.48", "1", "0", "0", "-1.00", "0.91"));
            s.Guest.Add(New(At + ends, "went", "a20", "11.70", "-28.41"));
            if (slot != "") s.Guest.Add(New(At + 0.03, "over", slot, "UseIceBoomerang", x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture), "-28.48"));
            return s;
        }

        [Test]
        private static void ABoomerangThatHadTurnedAsTheWordCame()
        {
            Check("ended with the word", true, Turned());
            Check("no word at all", false, Turned(slot: ""));
            Check("another wizard's", false, Turned(slot: "w2"));
            Check("it hung elsewhere", false, Turned(x: 14));
            Check("it hovered on", false, Turned(ends: 0.66));
            Check("a sound of another moment", false, Turned(sound: 0.4));
        }
    }
}
