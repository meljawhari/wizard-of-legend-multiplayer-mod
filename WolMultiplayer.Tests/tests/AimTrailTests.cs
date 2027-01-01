// Network/AimTrail.cs, and how old the word of a step is (Network/ShotAims.cs)
using System;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class AimTrailTests
    {
        private static void Near(float wanted, float got, string what) => T.Check(Math.Abs(wanted - got) < 0.001f, $"{what}: {got}, not {wanted}");

        [Test]
        private static void ItSaysWhereThePlayerAimedThen()
        {
            var trail = new AimTrail();
            T.Check(!trail.At(1f, out _, out _), "nothing was heard");
            trail.Note(1f, 1f, 0f);
            trail.Note(2f, 0f, 1f);
            float XAt(float when) { T.Check(trail.At(when, out float x, out _), "it knows one"); return x; }
            T.Equal(1f, XAt(0.5f), "before the first: the aim of the press");
            Near(0.1f, XAt(1.9f), "between two the way between them");
            T.Equal(0f, XAt(2f), "from then on");
            T.Equal(0f, XAt(9f), "and for as long as nothing newer came");
            for (int i = 0; i < 1000; i++) trail.Note(10f + i, i, 0f);
            T.Equal(999f, XAt(2000f), "the newest of many");
            Near(950.5f, XAt(960.5f), "one a while back");
            T.Equal(872f, XAt(0f), "of those that are gone the oldest that is left");
            trail.Clear();
            trail.Note(1f, 1f, 0f);
            trail.Note(2f, -1f, 0f);
            T.Equal(1f, XAt(1.4f), "between two opposite ways there is none: the nearer one");
            T.Equal(-1f, XAt(1.6f), "the nearer one");
            trail.Clear();
            T.Check(!trail.At(2000f, out _, out _), "the next cast begins without");
        }

        // The player turns from 0 to 90 degrees at once, 0.25 s into the cast. The copy casts late, and its frames fall otherwise. Steering by the newest aim its first eight booms turned up to five
        // frames too early, which put them 1.1 units aside (step-ways 2026-12-30_08-01-44, booms 81 to 88).
        [Test]
        private static void ALateCopySteersAsItsPlayerDid()
        {
            foreach (int late in new[] { 0, 1, 3, 5, 9 })
            {
                var trail = new AimTrail();
                float ownX = 1f, ownY = 0f, x = 1f, y = 0f, newestX = 1f, newestY = 0f;
                int apart = 0, apartByNewest = 0;
                var own = new double[60];
                trail.Note(0f, 1f, 0f);
                for (int frame = 1; frame < 60; frame++)
                {
                    float aimX = frame < 15 ? 1f : 0f, aimY = frame < 15 ? 0f : 1f;
                    BoomTurn.Turn(ref ownX, ref ownY, aimX, aimY, BoomTurn.GamesShare);
                    own[frame] = Math.Atan2(ownY, ownX);
                    trail.Note(frame, aimX, aimY);
                    if (frame <= late) continue;
                    trail.At(frame - late, out float thenX, out float thenY);
                    BoomTurn.Turn(ref x, ref y, thenX, thenY, BoomTurn.GamesShare);
                    BoomTurn.Turn(ref newestX, ref newestY, aimX, aimY, BoomTurn.GamesShare);
                    if (Math.Abs(Math.Atan2(y, x) - own[frame - late]) > 0.001) apart++;
                    if (Math.Abs(Math.Atan2(newestY, newestX) - own[frame - late]) > 0.001) apartByNewest++;
                }
                T.Equal(0, apart, $"{late} frames late: frames in which a boom flies another way than its player's did at that moment of the cast");
                T.Check(late == 0 || apartByNewest > 10, $"{late} frames late: by the newest aim it did, in {apartByNewest} frames");
            }
        }

        // As in the game: the word of a throw leaves at the end of the frame of the throw with the aim of that frame, comes between two frames of the copy, is stamped with the game's time as
        // the last frame left it, and the copy notes the aim in its next frame. The copy had looked 1.5 frames too far back, and its booms came 0.25 units further aside than their player's.
        [Test]
        private static void ACopyTurnsInTheFrameInWhichItsPlayerDid()
        {
            const double Frame = 1000.0 / 60.0;
            const int Throw = 10, Turn = 16, Frames = 60;
            const float X = 1f;
            foreach (int behind in new[] { 1, 2, 4 })
                foreach (double jitter in new[] { -0.6, 0.0, 0.6 })
                {
                    var trail = new AimTrail();
                    var told = new ToldShots();
                    double Starts(int frame) => frame * Frame + (frame % 2 == 0 ? jitter : -jitter);
                    double own = 0.0, copy = 0.0;
                    for (int frame = 1; frame < Frames; frame++)
                    {
                        own += frame < Turn ? X : 0f;
                        // What the player did in this frame comes before the copy's next one.
                        if (frame - 1 == Throw) told.Hear(ToldShots.WordOfStep(2), new Vector2(X, 0f), (int)Starts(frame - 1));
                        float now = (float)(Starts(frame) / 1000.0);
                        bool turned = frame - 1 >= Turn;
                        trail.Note(now, turned ? 0f : X, turned ? 1f : 0f);
                        if (frame == Throw + 1 + behind) trail.CopyThrows(told.AgeOfStep(2, (int)Starts(frame - 1)) / 1000f);
                        if (frame <= behind + 1) continue;
                        trail.Then(now, out float x, out _);
                        copy += x;
                    }
                    T.Check(Math.Abs(copy - own) <= 0.5, $"{behind} frames behind, {jitter} ms: it steered to the right in {copy:F2} frames, its player in {own:F2}");
                }
        }

        [Test]
        private static void TheWordOfAStepSaysHowOldItIs()
        {
            var told = new ToldShots();
            T.Equal(-1, told.AgeOfStep(2, 1000), "no word yet");
            told.Hear(ToldShots.WordOfStep(2), new Vector2(1f, 0f), 1000);
            told.Hear(ToldShots.WordOfStep(4), new Vector2(0f, 1f), 1100);
            T.Equal(150, told.AgeOfStep(2, 1150), "its own");
            T.Equal(50, told.AgeOfStep(3, 1150), "that of the next one if its own was lost");
            T.Equal(-1, told.AgeOfStep(5, 1150), "one to come");
            T.Equal(-1, told.AgeOfStep(2, 1100 + ToldShots.FreshMs), "one of an older cast");
        }
    }
}
