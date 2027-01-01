// Network/SteeredAim.cs: the aim that steers Sonic Booms in the air goes out as it turns
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SteeredAimTests
    {
        // A player's pictures: when the news of a turn goes out, seconds after it, and how many inputs went out in all. As InputCapture.SendIsDue asks.
        private static float Waits(int rate, int turnsIn, bool atOnce)
        {
            float next = 0f, sentAt = -1f, saidX = 1f, saidY = 0f;
            for (int picture = 0; picture < 100; picture++)
            {
                float now = picture / (float)rate + 0.0001f, x = picture < turnsIn ? 1f : 0f, y = 1f - x;
                bool isSlot = now >= next;
                if (!isSlot && !(atOnce && SteeredAim.GoesOut(true, now - sentAt, x, y, saidX, saidY))) continue;
                next = (isSlot ? Math.Max(next, now - 1f / 60f) : now) + 1f / 60f;
                sentAt = now;
                saidX = x;
                saidY = y;
                if (picture >= turnsIn) return (picture - turnsIn) / (float)rate;
            }
            return 9f;
        }

        [Test]
        private static void ATurnGoesOutInItsOwnPicture()
        {
            foreach (int rate in new[] { 30, 60, 100, 120 })
                for (int turnsIn = 20; turnsIn < 30; turnsIn++) T.Equal(0f, Waits(rate, turnsIn, true), $"{rate} pictures a second, in picture {turnsIn}");
            for (int turnsIn = 20; turnsIn < 30; turnsIn++) foreach (int rate in new[] { 144, 240, 1000 }) T.Check(Waits(rate, turnsIn, true) < 0.0088f, $"{rate} pictures a second: no longer than one picture at 120");
            float longest = 0f;
            for (int turnsIn = 20; turnsIn < 30; turnsIn++) longest = Math.Max(longest, Waits(120, turnsIn, false));
            T.Check(longest >= 0.008f, $"without it a turn waits for the slot at 120 a second: {longest}");
        }

        [Test]
        private static void OnlyATurnAndOnlyWhileItSteers()
        {
            T.Check(!SteeredAim.GoesOut(false, 1f, 0f, 1f, 1f, 0f), "nothing in the air is steered");
            T.Check(!SteeredAim.GoesOut(true, 1f, 2f, 0f, 1f, 0f), "the same way, a mouse further off");
            T.Check(!SteeredAim.GoesOut(true, 1f, 1f, 0.16f, 1f, 0f), "nine degrees");
            T.Check(SteeredAim.GoesOut(true, 1f, 1f, 0.2f, 1f, 0f), "eleven");
            T.Check(SteeredAim.GoesOut(true, 1f, -1f, 0f, 1f, 0f), "the other way round");
            T.Check(SteeredAim.GoesOut(true, 1f, 0f, 0f, 1f, 0f) && SteeredAim.GoesOut(true, 1f, 1f, 0f, 0f, 0f), "a stick that is let go or pushed");
            T.Check(!SteeredAim.GoesOut(true, 1f, 0f, 0f, 0f, 0f), "a stick at rest");
        }

        // All inputs of a player at 1000 pictures a second, as InputCapture.SendIsDue sends them, with a press or release every 50 ms.
        private static int Sent(float seconds, Func<float, double> angle, Action<float>? each = null)
        {
            int sent = 0;
            float next = 0f, sentAt = -1f, saidX = 1f, saidY = 0f;
            for (int picture = 0; picture < seconds * 1000; picture++)
            {
                float now = picture / 1000f, x = (float)Math.Cos(angle(now)), y = (float)Math.Sin(angle(now));
                bool isSlot = now >= next;
                if (!isSlot && picture % 50 != 0 && !SteeredAim.GoesOut(true, now - sentAt, x, y, saidX, saidY)) continue;
                next = (isSlot ? Math.Max(next, now - 1f / 60f) : now) + 1f / 60f;
                sent++;
                sentAt = now;
                saidX = x;
                saidY = y;
                each?.Invoke(now);
            }
            return sent;
        }

        [Test]
        private static void AMouseThatNeverRestsIsNoFlood()
        {
            var guard = new FloodGuard(0);
            int sent = Sent(60f, now => now * 100.0, now => T.Check(guard.Look(MsgType.InputState, 883, (long)(now * 1000f)) == FloodVerdict.Pass, "input at " + now));
            T.Check(sent > 100 * 60 && sent <= (128 + 20) * 60, $"{sent} in a minute at 1000 pictures a second");
        }

        // StunnedInput, SpentMeter and OwnPresses count inputs as time.
        [Test]
        private static void TheNumbersOfTheInputsStayAClock()
        {
            int still = Sent(1f, now => 0.0);
            T.Equal(still, Sent(1f, now => now * 5.0), "a mouse that turns once round in 1.3 s sends no more than one that rests");
            int flick = Sent(1f, now => Math.Min(1.0, now / 0.1) * Math.PI);
            T.Check(flick - still <= 8, $"half a turn in 0.1 s: {flick} for {still}");
        }
    }
}
