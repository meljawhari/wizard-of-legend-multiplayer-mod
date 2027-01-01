// Host: when a wizard counts as pushed along by something that rushed into it.
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ShoveTests
    {
        private static Vector2 V(float x, float y = 0f) => new Vector2(x, y);

        [Test]
        private static void OnlyARushPushes()
        {
            T.Check(Shove.Pushes(V(0f), V(30f), V(1f), V(50f)), "the air boss runs into a wizard that stands");
            T.Check(Shove.Pushes(V(-9f), V(20f), V(1f), V(50f)), "one that walks towards him");
            T.Check(!Shove.Pushes(V(0f), V(4f), V(1f), V(50f)), "he only brushes it");
            T.Check(!Shove.Pushes(V(0f), V(7f), V(1f), V(7f)), "an enemy that walks");
            T.Check(!Shove.Pushes(V(0f), V(30f), V(1f), V(0f)), "it lunges away from one that stands");
            T.Check(!Shove.Pushes(V(0f), V(30f), V(-1f), V(20f)), "it lunges at one, which that throws back");
            T.Check(!Shove.Pushes(V(30f), V(5f), V(-1f), V(20f)), "stopped by what it ran into");
            T.Check(!Shove.Pushes(V(0f), V(30f), V(1f), V(0f), 0.02f), "the same while the two touch");
            T.Check(Shove.Pushes(V(0f), V(30f), V(1f), V(0f), 0.6f), "a lancer came down on it and is dead by now");
            T.Check(Shove.Pushes(V(0f), new Vector2(-20f, 13f), new Vector2(-0.04f, 0.14f), V(0f), 0.6f), "not straight away from its middle, as in the playthrough");
            T.Check(!Shove.Pushes(V(0f), V(8f), V(1f), V(0f), 0.6f), "an enemy that walks into it pushes it out slowly");
            T.Check(!Shove.Pushes(V(30f), V(30f), V(1f), V(0f), 0.6f), "it was that fast before, through a small enemy");
            T.Check(!Shove.Pushes(V(-30f), V(0f), V(1f), V(0f), 0.6f), "stopped by one that it ran into");
            T.Check(!Shove.Pushes(V(0f), V(30f), V(0f), V(50f)), "exactly in the same place: no direction");
        }

        // How long it lasts after a push at 30 units a second that slows down by a fifth in each step.
        private static int Steps(System.Func<int, Vector2, Vector2> speed, int walksFrom = 1000)
        {
            var shove = new Shove();
            Vector2 now = V(30f);
            T.Check(!shove.Step(false, false, now, 0f), "fast, but nothing pushed it");
            T.Check(shove.Step(true, false, now, 0.02f), "pushed");
            for (int step = 1; step < 100; step++)
            {
                now = speed(step, now);
                if (!shove.Step(false, step >= walksFrom, now, 0.02f + step * 0.02f)) return step;
            }
            return 100;
        }

        // playthrough-air 2026-12-28_11-33-23, 587.0 s: a ghoul that leapt pushed the wizard into the wall below, and 0.1 s later its blow threw it to the left.
        [Test]
        private static void ABlowMeanwhileIsPartOfThePush()
        {
            bool After(float blowAt, bool blow = true, bool walks = false, bool wasPushed = true)
            {
                var shove = new Shove();
                shove.Step(wasPushed, false, V(20f), 1f);
                shove.Step(false, false, V(0f), 1.02f); // something stopped it
                if (blow) shove.Struck(blowAt);
                return shove.Step(false, walks, V(-35f), blowAt + 0.02f) && shove.Step(false, walks, V(-28f), blowAt + 0.04f);
            }
            T.Check(After(1.04f), "right after the glide: the guest may still follow");
            T.Check(!After(1.04f, blow: false), "no blow: its own doing");
            T.Check(!After(1.2f), "long after: the guest is free and shows the blow itself");
            T.Check(!After(1.04f, walks: true), "its player walks");
            T.Check(!After(0.05f, wasPushed: false), "nothing had pushed it");
            var on = new Shove();
            on.Step(true, false, V(20f), 1f);
            on.Struck(1.01f);
            T.Check(on.Step(false, false, V(-35f), 1.02f), "in the middle of it, the other way");
        }

        [Test]
        private static void ItSlidesAlongAWall()
        {
            bool Goes(Vector2 now, Vector2 wall)
            {
                var shove = new Shove();
                shove.Step(true, false, new Vector2(-15f, -20f), 1f);
                return shove.Step(false, false, now, 1.02f, wall);
            }
            var floor = new Vector2(0f, 1f);
            T.Check(Goes(new Vector2(-14f, 0f), floor), "along it");
            T.Check(Goes(new Vector2(-14f, 0f), new Vector2(0f, -1f)), "whichever way the engine gives the normal");
            T.Check(!Goes(new Vector2(-14f, 0f), new Vector2(0f, 0f)), "no wall there: its own doing");
            T.Check(!Goes(new Vector2(14f, 0f), floor), "back along it");
            T.Check(!Goes(new Vector2(-25f, 0f), floor), "faster than the wall leaves it");
        }

        [Test]
        private static void ItLastsUntilTheWizardGoesItsOwnWay()
        {
            Vector2 Slows(Vector2 v) => V(v.x * 0.8f, v.y * 0.8f);
            T.Equal(11, Steps((i, v) => Slows(v)), "until it hardly glides any more");
            T.Equal(3, Steps((i, v) => Slows(v), walksFrom: 3), "until its player walks");
            T.Equal(4, Steps((i, v) => i == 4 ? V(0f, 15f) : Slows(v)), "until it lunges another way");
            T.Equal(4, Steps((i, v) => i == 4 ? V(40f) : Slows(v)), "until it dashes on the same way");
            T.Equal(4, Steps((i, v) => i == 4 ? V(0f) : Slows(v)), "until a wall stops it");
            int longest = Steps((i, v) => v);
            T.Check(longest is >= 25 and <= 26, $"never longer than half a second: {longest} steps");
        }
    }
}
