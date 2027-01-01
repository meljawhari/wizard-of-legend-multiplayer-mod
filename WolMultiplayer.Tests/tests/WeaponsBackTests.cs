// Network/WeaponsLetGo.cs, and the list that WeaponsBack keeps (Network/UnfiredShots.cs): soak-versus-4p 2026-12-29_22-02-09, 824.7 and 825.9 s
using System.Collections.Generic;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WeaponsBackTests
    {
        private const int AsItBegan = UnfiredShots<string>.AsItBegan;

        private static CastId Cast(byte number, ushort press = 500) => new CastId { Skill = 2, Press = press, Number = number };

        private static string Names(List<string> all) => string.Join(",", all.ToArray());

        private static UnfiredShots<string> Gone()
        {
            var gone = new UnfiredShots<string>();
            gone.Fired("began", 2, -1, 500, 500, 1f, Cast(1), AsItBegan);
            gone.Fired("worked", 2, -1, 505, 500, 1.1f, Cast(1), UnfiredShots<string>.OfARelic);
            gone.Fired("next", 2, -1, 530, 500, 1.2f, Cast(2), UnfiredShots<string>.OfARelic);
            return gone;
        }

        [Test]
        private static void AWeaponOfACutCastComesBack()
        {
            T.Equal("worked", Names(Gone().BeyondTheCut(Cast(1), WizardHit.GoesOn, 1.3f, false, false)), "the cast was cut before it worked; it had begun on the host too");
            T.Equal("worked,next", Names(Gone().BeyondTheCut(Cast(1), WizardHit.GoesOn, 1.3f, true, false)), "and that of a cast that a held button began since");
            T.Equal("", Names(Gone().BeyondTheCut(Cast(1), WizardHit.GoesOn, 1.3f, false, true)), "it had worked: the host's went too");
            T.Equal("", Names(Gone().BeyondTheCut(Cast(1, 501), WizardHit.GoesOn, 1.3f, false, false)), "another press");
        }

        [Test]
        private static void AllOfARefusedCastComeBack() =>
            T.Equal("began,worked", Names(Gone().OfPress(2, 500, 1.3f)), "the host's never began: not those of a signature either");

        [Test]
        private static void OnlyThoseOfThatCastComeBack()
        {
            T.Equal("next", Names(Gone().OfPress(2, 500, 1.3f, false, 2)), "a held button cast twice, and the host's never began the second");
            T.Equal("", Names(Gone().BeyondTheCut(Cast(1), 0, 1.3f, false, true)), "what came as the cast began stays with a cast that the host's had begun: a signature's weapons, the rock of Earth Enhance");
        }

        [Test]
        private static void WhatWorksInPartsLetsGoWithTheFirst()
        {
            T.Check(!WeaponsLetGo.HadLetGo(false, 0, true) && WeaponsLetGo.HadLetGo(false, 1, true), "a volley says so with its first shot");
            T.Check(!WeaponsLetGo.HadLetGo(false, 3, false), "a dragon only when it is done");
            T.Check(WeaponsLetGo.HadLetGo(true, 0, false), "done");
        }

        [Test]
        private static void ItKeepsTheTimeThatItHad()
        {
            T.Equal(4f, WeaponsLetGo.StillLeft(4.25f, 0.25f), "less what went by");
            T.Check(WeaponsLetGo.StillLeft(0.1f, 0.3f) > 0f, "its time is up in a moment, not never");
        }
    }
}
