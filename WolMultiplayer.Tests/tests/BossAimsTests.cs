// Where a boss aimed, told at once (Network/BossAims.cs).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BossAimsTests
    {
        private static ShotPlace Aim(ushort boss, byte state, byte pick, float x) =>
            new ShotPlace { What = ShotEvent.BossAims, By = 1, Enemy = boss, State = state, Number = pick, X = x };

        [Test]
        private static void EachPickHasItsOwnPlace()
        {
            var aims = new BossAims();
            aims.Hear(Aim(7, 255, 1, 1f), 0f);
            aims.Hear(Aim(7, 255, 2, 2f), 0f);
            aims.Hear(Aim(8, 255, 2, 3f), 0f);
            T.Check(aims.Find(7, 255, 2, out var second) && second.X == 2f, "the second, though the stream tells only of the last");
            T.Check(aims.Find(7, 255, 1, out var first) && first.X == 1f, "and the first");
            T.Check(aims.Find(7, 255, 1, out _), "it can be asked for again");
            T.Check(!aims.Find(7, 255, 3, out _) && !aims.Find(7, 0, 1, out _) && !aims.Find(9, 255, 1, out _), "no other pick, state or boss");
            aims.Hear(Aim(7, 255, 2, 4f), 0.01f);
            T.Check(aims.Find(7, 255, 2, out var orb) && orb.X == 4f, "the later word for one pick counts");
            aims.Hear(Aim(7, 255, 0, 5f), 0.02f);
            T.Check(aims.Find(7, 255, 256, out var over) && over.X == 5f, "the number starts over, as in the stream");
            aims.Hear(Aim(9, 1, 1, 6f), BossAims.KeepSec + 0.1f);
            T.Check(!aims.Find(7, 255, 2, out _), "the number of a state means another one some time later");
            aims.Clear();
            T.Check(!aims.Find(9, 1, 1, out _), "a new level");
        }

        // The fire boss lets off a burst as each of his three dashes ends, and picks once more before the next. A copy that comes later asks for that place.
        [Test]
        private static void WhereHeLetAPartOffIsNoPick()
        {
            var aims = new BossAims();
            ShotPlace Stands(byte number, float x) => new ShotPlace { What = ShotEvent.BossAims, By = ShotPlace.Boss, Enemy = 7, State = 3, Number = number, DirX = x, DirY = -x };
            for (int dash = 1; dash <= 3; dash++)
            {
                aims.Hear(Stands((byte)dash, 10f * dash), 0f);
                aims.Hear(Stands((byte)BossAims.PartNumber(dash), 10f * dash + 1f), 0f);
            }
            for (int dash = 1; dash <= 3; dash++)
            {
                T.Check(aims.Stood(7, 3, BossAims.PartNumber(dash), out float x, out float y) && x == 10f * dash + 1f && y == -x, $"burst {dash}: {x}");
                T.Check(aims.Stood(7, 3, dash, out x, out _) && x == 10f * dash, $"pick {dash} has its own place: {x}");
            }
            T.Check(!aims.Stood(7, 3, BossAims.PartNumber(4), out _, out _) && !aims.Stood(7, 4, BossAims.PartNumber(1), out _, out _), "no other part or attack");
            for (int part = 0; part < 300; part++)
                T.Check(BossAims.PartNumber(part) > AimsOut.FinalPick && BossAims.PartNumber(part) <= byte.MaxValue, $"part {part} is no pick and fits its byte");
        }

        // attack-meets 2026-12-28_08-50-26, 472.3 s: these two bodies, and the wizard between 0.7 and 1.2 units from them.
        [Test]
        private static void AWayIsTheSameFromWhereTheCopyStands()
        {
            const float hostX = -3.79f, hostY = 41.54f, copyX = -3.07f, copyY = 41.74f;
            float x = -4.17f, y = 42.17f;
            double way = System.Math.Atan2(y - hostY, x - hostX), length = System.Math.Sqrt((x - hostX) * (x - hostX) + (y - hostY) * (y - hostY));
            double Apart(float toX, float toY) => System.Math.Abs(System.Math.Atan2(toY - copyY, toX - copyX) - way) * 180 / System.Math.PI;
            T.Check(Apart(x, y) > 35, $"the place itself: {Apart(x, y)} degrees");
            BossAims.FarAlong(ref x, ref y, (float)((x - hostX) / length), (float)((y - hostY) / length));
            T.Check(Apart(x, y) < 0.5, $"{Apart(x, y)} degrees");
        }

        // The last boss's earth attack in playthrough-rush 2026-12-28_21-39-29, 435.4 s: a hundredth of a unit between the copies.
        [Test]
        private static void TheWayIsTheHostsHoweverCloseTheyStand()
        {
            var told = new ShotPlace { What = ShotEvent.BossAims, X = -0.97f, Y = 143.88f, DirX = -0.90f, DirY = 143.86f };
            T.Check(BossAims.Way(told, 0f, 0f, out float x, out float y) && System.Math.Abs(x * x + y * y - 1f) < 1e-4, "of length 1");
            double host = System.Math.Atan2(told.Y - told.DirY, told.X - told.DirX), copy = System.Math.Atan2(told.Y - 143.87f, told.X + 0.90f);
            T.Check(System.Math.Abs(copy - host) * 180 / System.Math.PI > 6, "from where the copy stands it is another way");
            T.Check(System.Math.Abs(System.Math.Atan2(y, x) - host) < 0.001, "the host's");
            T.Check(BossAims.Way(told, 0.07f, 1f, out x, out y) && System.Math.Abs(x) < 0.001 && y > 0.999f, "from his arm to the middle of the wizard");
            told.DirX = told.X;
            told.DirY = told.Y;
            T.Check(!BossAims.Way(told, 0f, 0f, out _, out _), "in one place there is no way");
        }

        [Test]
        private static void ItKeepsOnlyTheNewest()
        {
            var aims = new BossAims();
            for (int i = 0; i <= BossAims.Most; i++) aims.Hear(Aim(7, 1, (byte)i, i), 0f);
            T.Check(!aims.Find(7, 1, 0, out _) && aims.Find(7, 1, 1, out _) && aims.Find(7, 1, BossAims.Most, out _), "the oldest makes room");
        }

        [Test]
        private static void ABossThatPicksInEveryFrameDoesNotFloodTheLine()
        {
            var some = new AimsOut();
            for (int pick = 1; pick <= AimsOut.Always; pick++) T.Check(some.Goes(3, pick, 1f), $"pick {pick} of one frame");
            T.Check(some.Goes(3, AimsOut.Always, 1f), "the same pick again, with its place or its heading");
            T.Check(!some.Goes(3, AimsOut.Always + 1, 1.01f), "a fifth right after them");
            T.Check(some.Goes(3, AimsOut.Always + 2, 1.06f), "a later one");
            T.Check(some.Goes(4, 1, 1.06f), "a new state");

            // The air boss throws right after a wind-up with a pick in every frame, 9 on one screen and 14 on the other.
            var winds = new AimsOut();
            for (int pick = 1; pick <= 9; pick++) winds.Goes(5, pick, 2f + pick / 60f);
            T.Check(!winds.Goes(5, 10, 2.151f), "one more pick waits for the stream");
            winds = default(AimsOut);
            T.Check(winds.Goes(5, AimsOut.FinalPick + 1, 2.151f), "that of the throw goes at once");
            T.Check((byte)(AimsOut.FinalPick + 1) == AimsOut.FinalPick + 1, "and its number fits into the message");

            var each = new AimsOut();
            int sent = 0;
            for (int i = 0; i < 600; i++) if (each.Goes(9, i + 1, i / 60f)) sent++;
            T.Check(sent <= AimsOut.Always + 201, $"{sent} messages in 10 s");
        }
    }
}
