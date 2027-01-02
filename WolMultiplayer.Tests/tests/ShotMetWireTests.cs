// Network/ShotMetWire.cs
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ShotMetWireTests
    {
        [Test]
        private static void EachKindComesAsItWent()
        {
            foreach (var sent in new[]
            {
                new ShotMet { Flight = -7, X = 1f, Y = -2f },
                new ShotMet { Kind = ShotMetKind.EndsBright, Flight = 7 },
                new ShotMet { Kind = ShotMetKind.Negated, Flight = 7, X = 3f, Wizard = 3 },
                new ShotMet { Kind = ShotMetKind.Negated, Flight = 7, X = 0.1f, Y = 30f, Wizard = ShotMet.Nobody, BladeX = 1.03f, BladeY = 24.95f }, // clear-view-4p 2027-01-01_19-47-57, 59.0 s
                new ShotMet { Kind = ShotMetKind.Negated, Flight = 7, X = 3f, Wizard = ShotMet.Nobody },
                new ShotMet { Kind = ShotMetKind.Negated, Flight = 7, X = 3f, Wizard = ShotMet.Nobody, Step = ShotMet.InHand }, // moments-random-versus 2026-12-29_17-00-15, 159.8 s
                new ShotMet { Flight = 7, X = 3f, Step = ShotMet.InHand },
                new ShotMet { Kind = ShotMetKind.Negated, Flight = 7, X = 3f, Wizard = ShotMet.Nobody, Step = ShotMet.Outward }, // soak-coop-3p 2026-12-30_08-35-52, 512.4 s
                new ShotMet { Kind = ShotMetKind.EndsBright, Flight = 7, X = 3f, Step = ShotMet.AtCorner(1) },
                new ShotMet { Flight = 7, X = 3f, Step = ShotMet.AtCorner(1000) },
                new ShotMet { Kind = ShotMetKind.EndsBright, Flight = 7, X = 3f, Step = ShotMet.Outward }, // soak-versus-4p 2026-12-30_08-25-10, 1758.4 s
                new ShotMet { Kind = ShotMetKind.Reflected, Flight = 7, X = 3f, Way = 200, Wizard = 3 },
                new ShotMet { Kind = ShotMetKind.Reflected, Flight = 7, Way = 1, Wizard = ShotMet.Enemy, EnemyId = 900 },
                new ShotMet { Kind = ShotMetKind.ShieldBreaks, Wizard = 0 },
                new ShotMet { Kind = ShotMetKind.ShieldGone, Wizard = ShotMet.Enemy, EnemyId = 7 },
                new ShotMet { Kind = ShotMetKind.ShieldBreaks, Wizard = ShotMet.Enemy, EnemyId = 5, BackSec = ShotMet.LongestSec },
                new ShotMet { Kind = ShotMetKind.Bursts, Flight = -9, X = 1.5f, Y = -2f },
                new ShotMet { Kind = ShotMetKind.WaveHits, Flight = 9, X = 1.5f, Y = -2f, Step = 4 },
                new ShotMet { Kind = ShotMetKind.WaveTaken, Flight = 9, Step = 255 },
                new ShotMet { Kind = ShotMetKind.WaveLoses, Flight = -9, X = 1f },
                new ShotMet { Kind = ShotMetKind.WaveStops, Flight = 9, Step = 3 },
                new ShotMet { Kind = ShotMetKind.Weaker, Flight = 9, X = 1f, Step = 2 },
            }) T.Equal(sent, ShotMetWire.Read(ShotMetWire.Write(sent)), sent.Kind.ToString());
        }

        // shots-meet 2026-12-30_12-14-38: the word came 0.01 s before the copy's own first corner, and it burst there, 2.3 units short.
        [Test]
        private static void AStrikeWaitsForTheCornerThatTheHostsHadPassed()
        {
            byte step = ShotMet.AtCorner(1);
            T.Check(ShotMet.IsBeforeCorner(step, 0) && !ShotMet.IsAtCorner(step, 0), "it still has that corner before it: it waits");
            T.Check(!ShotMet.IsBeforeCorner(step, 1) && ShotMet.IsAtCorner(step, 1), "it is between the same two corners: it ends at the next, from where it is");
            T.Check(!ShotMet.IsBeforeCorner(step, 2) && !ShotMet.IsAtCorner(step, 2), "it is a corner ahead: it is put back");
            T.Check(!ShotMet.IsBeforeCorner(ShotMet.AtCorner(0), 0) && ShotMet.IsAtCorner(ShotMet.AtCorner(0), 0), "neither has passed one");
            T.Check(!ShotMet.IsBeforeCorner(0, 0) && !ShotMet.IsAtCorner(0, 0) && !ShotMet.IsBeforeCorner(ShotMet.InHand, 0) && !ShotMet.IsAtCorner(ShotMet.InHand, 0), "no other shot waits for a corner");
            T.Check(!ShotMet.IsBeforeCorner(ShotMet.Outward, 0) && !ShotMet.IsAtCorner(ShotMet.Outward, 0) && ShotMet.AtCorner(0) != ShotMet.Outward, "nor one that a shield took on its way out");
        }

        // A wind rogue's shuriken turns once, and its way back often leads past the place where the host's was struck away on its way out, or the other way round.
        [Test]
        private static void AShurikenEndsOnTheSameWayAsTheHosts()
        {
            byte before = ShotMet.AtCorner(0), after = ShotMet.AtCorner(1);
            T.Check(ShotMet.IsBeforeCorner(after, 0) && !ShotMet.IsPastCorner(after, 0), "the host's had turned, this one has not yet: it waits for its turn");
            T.Check(!ShotMet.IsBeforeCorner(after, 1) && !ShotMet.IsPastCorner(after, 1), "both have turned: it ends at the place");
            T.Check(!ShotMet.IsBeforeCorner(before, 0) && !ShotMet.IsPastCorner(before, 0), "neither has turned: it ends at the place");
            T.Check(ShotMet.IsPastCorner(before, 1) && !ShotMet.IsBeforeCorner(before, 1), "this one has turned already, and the host's never did: it ends where it is");
            T.Check(!ShotMet.IsPastCorner(0, 1) && !ShotMet.IsPastCorner(ShotMet.InHand, 1) && !ShotMet.IsPastCorner(ShotMet.Outward, 1), "that is said of no other shot");
        }

        // playthrough-rush 2026-12-28_21-39-29, 311.8 s: a friend's fire arc met an arrow of the air boss, which has no number.
        [Test]
        private static void TheOneWithoutANumberLosesByTheGamesRule()
        {
            T.Equal(0, ShotMet.DamageLeft(10, false, 25, false), "the weaker one ends");
            T.Check(ShotMet.DoubtSec(200) > 0.36f && ShotMet.DoubtSec(200) < 0.5f, "an own shot strikes nobody until the host's word can be here");
            T.Check(!ShotMet.BladeMinds(true, "Player0", false), "a friend's blade lets it through: it strikes at once");
            T.Check(ShotMet.BladeMinds(true, "Player0", true), "in versus it takes it");
            T.Check(ShotMet.BladeMinds(true, "EarthKnight", false), "an enemy's takes it always");
            T.Check(!ShotMet.BladeMinds(false, "", false) && !ShotMet.BladeMinds(false, "", true), "one that was never switched on takes nothing");
            T.Check(!ShotMet.CanLose(true, false), "a Chaos Lunge that meets an arrow cannot be over, so it goes on striking");
            T.Check(ShotMet.CanLose(true, true) && ShotMet.CanLose(false, false) && ShotMet.CanLose(false, true), "two that always win end each other, and any other can end");
            T.Check(ShotMet.FlownSec(0.1f, 0.3f) == 0.1f && ShotMet.FlownSec(0.27f, 0.13f) == 0.13f && ShotMet.FlownSec(0.2f, -1f) == 0f, "the host's flies on until its flight is over");
            T.Check(ShotMet.DoubtSec(-1) > 0f, "the round trip is not known yet");
            T.Equal(15, ShotMet.DamageLeft(25, false, 10, false), "the stronger one has less left");
            T.Equal(0, ShotMet.DamageLeft(10, false, 10, false), "as strong as the other: both end");
            T.Equal(10, ShotMet.DamageLeft(10, true, 25, false), "it wins always");
            T.Equal(0, ShotMet.DamageLeft(25, false, 10, true), "the other one does");
        }

        // soak-versus-4p 2026-12-30_08-25-10, 1758.4 s: the own one had turned 1.4 units beyond the place, and the place lay ahead of it again.
        [Test]
        private static void ABoomerangThatHasTurnedIsPastAPlaceOnTheWayOut()
        {
            var place = new ShotEnd(11.7f, -28.4f);
            T.Check(!place.Reached(10.3f, -28.5f) && !place.IsBehind(10.3f, -28.5f, 1f, 0f), "by its way it would fly on until it is back there");
            var met = new ShotMet { Kind = ShotMetKind.EndsBright, Flight = 7, Step = ShotMet.Outward };
            T.Check(met.IsPast(true), "it has turned, and the host's was over before that");
            T.Check(!met.IsPast(false), "it still flies out: it ends there");
            met.Step = 0;
            T.Check(!met.IsPast(true), "the host's was over on its way back: it has yet to come there");
        }

        // clear-view-4p 2027-01-01_19-47-57, 59.1 s: a Dragon Breath took a boulder on the host, and all guests heard the boulder's blow.
        [Test]
        private static void AShotThatABladeTookDoesNotSoundAsIfItHadStruck()
        {
            var taken = ShotEnding.Of(ShotMetKind.Negated);
            T.Check(!ShotEnding.HasStruck(taken), "no blow, and an arrow falls on in pieces");
            T.Check(!ShotEnding.Sparks(taken) && ShotEnding.IsForced(taken), "the game marks it as taken");
            foreach (var kind in new[] { ShotMetKind.Ends, ShotMetKind.EndsBright })
                T.Check(ShotEnding.HasStruck(ShotEnding.Of(kind)) && !ShotEnding.IsForced(ShotEnding.Of(kind)), $"{kind}: the loser of two shots sounds its blow");
            T.Check(ShotEnding.HasStruck(EndedBy.Wall) && ShotEnding.Sparks(EndedBy.Wall), "at a wall, with a spark");
            T.Check(!ShotEnding.HasStruck(EndedBy.Nothing) && !ShotEnding.Sparks(EndedBy.Nothing) && !ShotEnding.IsForced(EndedBy.Nothing), "the host's only went away");
        }

        [Test]
        private static void WhatCannotBeIsRefused()
        {
            foreach (var bad in new[]
            {
                new ShotMet { X = 1f },                                                       // no shot
                new ShotMet { Flight = 7, Step = ShotMet.LastStep + 1 },                      // no strike has so many corners
                new ShotMet { Kind = ShotMetKind.Negated, Flight = 7, Wizard = ShotMet.Nobody, Step = ShotMet.LastStep + 1 },
                new ShotMet { Kind = ShotMetKind.Negated, Flight = 7, Wizard = ShotMet.Nobody, BladeX = float.NaN },
                new ShotMet { Kind = ShotMetKind.Reflected, Flight = 7 },                       // nowhere
                new ShotMet { Kind = ShotMetKind.Reflected, Flight = 7, Way = 1, Wizard = 4 },
                new ShotMet { Kind = ShotMetKind.Reflected, Flight = 7, Way = 1, EnemyId = 5 }, // of a wizard and of an enemy
                new ShotMet { Kind = ShotMetKind.ShieldBreaks, BackSec = -1f },
                new ShotMet { Kind = ShotMetKind.ShieldBreaks, BackSec = 61f },
                new ShotMet { Kind = ShotMetKind.ShieldBreaks, BackSec = float.NaN },
                new ShotMet { Kind = ShotMetKind.ShieldGone, Wizard = 4 },
                new ShotMet { Kind = (ShotMetKind)12, Flight = 7 },
                new ShotMet { Kind = ShotMetKind.Weaker, Flight = 7 },                            // by nothing
                new ShotMet { Kind = ShotMetKind.Weaker, Step = 2 },                             // no shot
                new ShotMet { Kind = ShotMetKind.WaveTaken, Step = 2 },                          // no wave
                new ShotMet { Kind = ShotMetKind.WaveStops, Step = 2 },
                new ShotMet { Kind = ShotMetKind.Bursts, X = 1f },                              // no ball
            }) T.Throws<InvalidDataException>(() => ShotMetWire.Read(ShotMetWire.Write(bad)), $"{bad.Kind} of {bad.Wizard}, {bad.EnemyId}, way {bad.Way}, back in {bad.BackSec}");
        }
    }
}
