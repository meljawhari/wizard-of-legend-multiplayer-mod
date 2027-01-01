using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CopyFacingTests
    {
        // versus-duel-4p 2026-12-28_02-25-32, 59.1 s: one degree apart, and one screen showed the wizard's side, the other its back.
        [Test]
        private static void OneDegreeAcrossADiagonalShowsAnotherSide()
        {
            bool Alike(double one, double other)
            {
                float X(double d) => (float)System.Math.Cos(d * System.Math.PI / 180);
                float Y(double d) => (float)System.Math.Sin(d * System.Math.PI / 180);
                return CopyFacing.LooksAlike(X(one), Y(one), X(other), Y(other));
            }
            foreach (int corner in new[] { 45, 135, 225, 315 })
            {
                T.Check(!Alike(corner - 0.6, corner + 0.6), $"across {corner}");
                T.Check(Alike(corner + 0.6, corner + 1.8) && Alike(corner - 0.6, corner - 1.8), $"beside {corner}");
                bool sideIsBelow = corner == 45 || corner == 225; // two keys at once look to the side
                T.Check(Alike(corner, corner - 0.6) == sideIsBelow && Alike(corner, corner + 0.6) != sideIsBelow, $"on {corner}");
            }
            foreach (int straight in new[] { 0, 90, 180, 270 }) T.Check(Alike(straight - 5, straight + 5) && !Alike(straight, straight + 180), $"around {straight}");
        }

        // playthrough-loop 2026-12-28_07-03-33, 1050.3 s: two guests struck beside a diagonal, each saw its own wizard's front and the others its side.
        [Test]
        private static void ASwingBesideADiagonalShowsTheSameSideToAll()
        {
            const double Turn = 2 * System.Math.PI;
            (float X, float Y) Sent(float x, float y)
            {
                double step = System.Math.Round(System.Math.Atan2(y, x) / Turn * 65536.0);
                return ((float)System.Math.Cos(step / 65536.0 * Turn), (float)System.Math.Sin(step / 65536.0 * Turn));
            }
            int wrong = 0, all = 0;
            double most = 0;
            foreach (int corner in new[] { 45, 135, 225, 315 })
                for (int i = -2000; i <= 2000; i++)
                {
                    double at = corner * Turn / 360 + i * 1e-6;
                    float x = (float)System.Math.Cos(at), y = (float)System.Math.Sin(at);
                    int side = CopyFacing.SideOf(x, y);
                    var plain = Sent(x, y);
                    if (CopyFacing.SideOf(plain.X, plain.Y) != side) wrong++;
                    CopyFacing.ToTell(x, y, side, out float tellX, out float tellY);
                    var told = Sent(tellX, tellY);
                    // The game adds the wizard's place and takes it off again.
                    float farX = (float)((float)(371.53f + told.X) - 371.53f), farY = (float)((float)(-512.77f + told.Y) + 512.77f);
                    T.Check(CopyFacing.SideOf(told.X, told.Y) == side && CopyFacing.SideOf(farX, farY) == side, $"{corner} and {i}: {side}");
                    most = System.Math.Max(most, System.Math.Abs(System.Math.IEEERemainder(System.Math.Atan2(tellY, tellX) - at, Turn)));
                    all++;
                }
            T.Check(wrong > 0, $"as it was, {wrong} of {all} showed another side");
            T.Check(most < 0.1 / 360 * Turn, $"told {most * 360 / Turn:0.000} degrees beside at most");
            foreach (int far in new[] { 10, 80, 100, 200, 300 })
            {
                float x = 3 * (float)System.Math.Cos(far * Turn / 360), y = 3 * (float)System.Math.Sin(far * Turn / 360);
                CopyFacing.ToTell(x, y, CopyFacing.SideOf(x, y), out float tellX, out float tellY);
                T.Check(tellX == x && tellY == y, $"{far} is told as it is");
                CopyFacing.ToTell(x, y, (CopyFacing.SideOf(x, y) + 2) % 4, out tellX, out tellY);
                T.Check(tellX == x && tellY == y, $"{far}, with a wizard that looks elsewhere for another reason");
            }
        }

        // no-aim 2026-12-30_09-31-35, 26.1 s: the host's wizard looked right and dropped on the spot, its copy was told a rolled way and stood with its back to the guest.
        [Test]
        private static void ARolledWayIsNotToldAsItsLook()
        {
            const double Turn = 2 * System.Math.PI;
            for (int side = 0; side < 4; side++)
                for (int degrees = 0; degrees < 360; degrees += 15)
                {
                    float x = (float)System.Math.Cos(degrees * Turn / 360), y = (float)System.Math.Sin(degrees * Turn / 360);
                    CopyFacing.ToTell(x, y, side, true, out float tellX, out float tellY);
                    T.Equal(side, CopyFacing.SideOf(tellX, tellY), $"rolled {degrees}, it looks {side}");
                    CopyFacing.ToTell(x, y, side, false, out float ownX, out float ownY);
                    CopyFacing.ToTell(x, y, side, out float asX, out float asY);
                    T.Check(ownX == asX && ownY == asY, "a way of its own is told as before");
                }
        }

        [Test]
        private static void OneThatStandsTurnsAfterAWhile()
        {
            var watch = new CopyFacing();
            T.Check(!watch.IsWrong("Idle", 2, 1, 10f, 0f), "just now");
            T.Check(!watch.IsWrong("Idle", 2, 1, 10.14f, 0f), "news may still be on the way");
            T.Check(watch.IsWrong("Idle", 2, 1, 10.16f, 0f), "too long");
            T.Check(!watch.IsWrong("Idle", 1, 1, 10.22f, 0f), "turned");
        }

        // versus-match 2026-12-28_07-04-07, 329.8 s: the host's took one step more, to the other side, and the own wizard looked away from it for 0.28 s.
        [Test]
        private static void TheOwnWizardIsGivenTheRoundTripToo()
        {
            var watch = new CopyFacing();
            watch.IsOwnWrong("Idle", 2, 1, 10f, 500, 488);
            T.Check(!watch.IsOwnWrong("Idle", 2, 1, 10.17f, 510, 498), "the news is from before");
            T.Check(!watch.IsOwnWrong("Idle", 2, 1, 10.2f, 512, 500), "now the host has met it");
            T.Check(!watch.IsOwnWrong("Idle", 2, 1, 10.34f, 520, 508) && watch.IsOwnWrong("Idle", 2, 1, 10.36f, 521, 509), "0.15 s and the trip");
        }

        // playthrough-fire 2026-12-28_07-20-45, 221.0 s: the last round trip had been measured as 176 ms, but the news was 20 ms old.
        [Test]
        private static void HowOldTheNewsIsItSaysItself()
        {
            var watch = new CopyFacing();
            watch.IsOwnWrong("Idle", 3, 1, 10f, 65535, 65534);
            T.Check(!watch.IsOwnWrong("Idle", 3, 1, 10.02f, 1, 65535), "the host has met it, just now");
            T.Check(watch.IsOwnWrong("Idle", 3, 1, 10.18f, 11, 10), "0.15 s later it turns, whatever was measured, also where the numbers begin again");
            watch.IsOwnWrong("Idle", 3, 0, 11f, 60, 59);
            T.Check(!watch.IsOwnWrong("Idle", 3, 0, 13f, 180, 59), "a host that stands still has met nothing: no turn by old news");
            watch.IsOwnWrong("Idle", 3, 2, 14f, 200, 0);
            T.Check(watch.IsOwnWrong("Idle", 3, 2, 14.2f, 212, 0), "a host that never heard an input");
        }

        // versus-match 2026-12-28_04-11-52, 251.8 s: a step of two frames that this screen had not seen, and 0.3 s of looking another way.
        [Test]
        private static void AFriendsWizardIsNotAheadAndTurnsSooner()
        {
            var watch = new CopyFacing();
            watch.IsWrong("Idle", 2, 1, 10f, CopyFacing.Friend);
            T.Check(!watch.IsWrong("Idle", 2, 1, 10.09f, CopyFacing.Friend) && watch.IsWrong("Idle", 2, 1, 10.11f, CopyFacing.Friend), "0.1 s");
        }

        [Test]
        private static void EveryChangeBeginsTheWaitAgain()
        {
            var watch = new CopyFacing();
            watch.IsWrong("Idle", 2, 1, 10f, 0f);
            T.Check(!watch.IsWrong("Hurt", 2, 1, 10.4f, 0f), "another state");
            T.Check(!watch.IsWrong("Hurt", 2, 3, 10.8f, 0f), "the host's turned");
            T.Check(!watch.IsWrong("Hurt", 0, 3, 11.2f, 0f), "this one turned");
            T.Check(watch.IsWrong("Hurt", 0, 3, 11.6f, 0f), "and then none did");
        }

        // relics-duel-11 2026-12-27_23-51-19, 56.3 and 129.2 s: the game's own sum at places like those, the way of two keys.
        [Test]
        private static void ADiagonalIsOneWhereverTheWizardStands()
        {
            const float Half = 0.70710678f;
            int up = 0, all = 0;
            foreach (float x in new[] { -2.12f, 0.35f, 3.08f, 371.53f, -199.47f })
                foreach (float y in new[] { -3.62f, -1.15f, 1.58f, 128.31f, -512.77f })
                    foreach (float side in new[] { Half, -Half })
                    {
                        float wayX = (float)((float)(x + side) - x), wayY = (float)((float)(y + Half) - y);
                        T.Check(CopyFacing.IsDiagonal(wayX, wayY), $"at {x}, {y}: {wayX}, {wayY}");
                        all++;
                        if (System.Math.Abs(wayX) <= System.Math.Abs(wayY)) up++;
                    }
            T.Check(up > 0 && up < all, $"the game would look up in {up} of {all}: without the rule it is chance");
        }

        [Test]
        private static void AnyOtherWayIsNoDiagonal()
        {
            foreach (var (x, y) in new[] { (0f, 0f), (1f, 0f), (0f, -1f), (0.7f, 0.714f), (0.714f, -0.7f), (-3f, 3.01f) })
                T.Check(!CopyFacing.IsDiagonal(x, y), $"{x}, {y}");
        }

        [Test]
        private static void ATurnThatIsTakenBackAtOnceIsCountedOnce()
        {
            var watch = new CopyFacing();
            T.Check(!watch.WasTakenBack(2, 5f), "never turned");
            watch.Turned(2, 10f);
            T.Check(!watch.WasTakenBack(1, 10.2f) && !watch.WasTakenBack(0, 10.4f), "looks the new way, or a third");
            T.Check(watch.WasTakenBack(2, 10.9f) && !watch.WasTakenBack(2, 10.91f), "the old way again");
            watch.Turned(2, 20f);
            T.Check(!watch.WasTakenBack(2, 21.1f) && !watch.WasTakenBack(2, 20.5f), "more than a second later");
        }

        // versus-result 2026-12-28_02-39-19, 48.4 s: all four rose for the next round and stood sideways for 232 ms.
        [Test]
        private static void OneThatHasJustRisenTurnsAtOnce()
        {
            var watch = new CopyFacing();
            T.Check(!watch.IsWrong(CopyFacing.Fallen, 1, 2, 10f, 0f) && !watch.IsWrong(CopyFacing.Fallen, 1, 2, 20f, 0f), "the dead have one picture");
            T.Check(watch.IsWrong("Idle", 1, 2, 20.01f, 0.2f), "risen");
            T.Check(!watch.IsWrong("Idle", 2, 2, 20.02f, 0f) && !watch.IsWrong("Idle", 1, 2, 20.03f, 0f), "after that as always");
            watch.IsWrong(CopyFacing.Fallen, 1, 2, 30f, 0f);
            T.Check(!watch.IsWrong("", 1, 2, 30.1f, 0f) && !watch.IsWrong("Idle", 1, 2, 30.2f, 0f), "its player has walked meanwhile");
        }

        // landing-press 2026-12-28_13-22-10, 36.8 s: a room pulled the wizard out of a cast that the host's never made.
        [Test]
        private static void OneThatACastTurnedOnlyHereTurnsBackAtOnce()
        {
            const int Up = 0, Right = 1, Down = 2;
            const ushort Press = 65534;
            string flies = CopyFacing.PictureOf("TeleToLoc");
            T.Equal("Hurt", flies, "it flies with the picture of a hit");
            CopyFacing Refused()
            {
                var one = new CopyFacing();
                one.CastNeverWas(Up, Press);
                return one;
            }
            var watch = Refused();
            T.Check(!watch.IsLeftFromACast(flies, Up, Right, Press - 1), "news from before the press");
            T.Check(watch.IsLeftFromACast(flies, Up, Right, 1), "the first that includes it, also where the numbers begin again");
            T.Check(!watch.IsLeftFromACast(flies, Up, Right, 2), "once");
            watch = Refused();
            T.Check(!watch.IsLeftFromACast("Idle", Up, Up, Press) && !watch.IsLeftFromACast("Idle", Up, Right, Press), "the host's looked the same way");
            watch = Refused();
            T.Check(!watch.IsLeftFromACast("Hurt", Down, Right, Press) && !watch.IsLeftFromACast("Hurt", Up, Right, Press), "a blow has turned it since");
            watch = Refused();
            T.Check(!watch.IsLeftFromACast("", Up, Right, Press) && !watch.IsLeftFromACast("Idle", Up, Right, Press), "its player has walked since");
            T.Check(!new CopyFacing().IsLeftFromACast(flies, Up, Right, Press), "no such cast");
        }

        [Test]
        private static void OneThatWalksOrCastsIsLeftAlone()
        {
            var watch = new CopyFacing();
            watch.IsWrong("", 2, 1, 10f, 0f);
            T.Check(!watch.IsWrong("", 2, 1, 20f, 0f), "its input turns it");
        }

        [Test]
        private static void APictureHasANameWithoutItsSide()
        {
            T.Equal("GroundSlam", CopyFacing.WithoutSide("GroundSlamUp"), "the back");
            T.Equal("Backhand", CopyFacing.WithoutSide("BackhandRight"), "the side");
            T.Equal("Idle", CopyFacing.WithoutSide("IdleDown"), "the front");
            T.Equal("", CopyFacing.WithoutSide("Dead"), "one for all sides");
            T.Equal("", CopyFacing.WithoutSide("Up"), "nothing but a side");
            T.Check(CopyFacing.IsStroke("ForehandUp") && CopyFacing.IsStroke("BackhandRight") && !CopyFacing.IsStroke("GroundSlamUp"), "strokes");
        }

        [Test]
        private static void APictureOfAnotherSideIsPutRightOnceTheAnimatorHasRun()
        {
            var watch = new CopyFacing();
            int frame = 0;
            T.Check(!watch.ShowsAnOldSide("Right", "Up", ++frame) && !watch.ShowsAnOldSide("Right", "Up", ++frame) && watch.ShowsAnOldSide("Right", "Up", ++frame), "at the third look");
            T.Check(!watch.ShowsAnOldSide("Right", "Up", ++frame) && !watch.ShowsAnOldSide("Up", "Up", ++frame) && !watch.ShowsAnOldSide("Right", "Up", ++frame), "it came right by itself");
            T.Check(!watch.ShowsAnOldSide("Right", "Up", ++frame) && !watch.ShowsAnOldSide("", "Up", ++frame) && !watch.ShowsAnOldSide("Right", "Up", ++frame), "another picture");
            // After a long frame the news of all of it come in one picture.
            watch = new CopyFacing();
            for (int news = 0; news < 6; news++) T.Check(!watch.ShowsAnOldSide("Right", "Up", 50), "the animator has not run yet");
            T.Check(!watch.ShowsAnOldSide("Right", "Up", 51) && watch.ShowsAnOldSide("Right", "Up", 52), "the third picture");
        }

        [Test]
        private static void OnlyAFallKeepsThePictureThroughABlow()
        {
            foreach (string state in new[] { "Fall", "Hurt", "Frozen", "TeleToLoc", "Idle", "Run", "PlayerSlide" })
                T.Equal(state == "Fall", CopyFacing.KeepsItsPicture(state), state);
        }

        [Test]
        private static void AFrozenWizardIsTurnedLikeOneThatIsHit()
        {
            T.Equal("Hurt", CopyFacing.PictureOf("Frozen"), "it shows the picture of a hit");
            T.Equal("Hurt", CopyFacing.PictureOf("Hurt"), "hit");
            T.Equal("", CopyFacing.PictureOf("ShootFireArc"), "a cast turns its wizard itself");
        }
    }
}
