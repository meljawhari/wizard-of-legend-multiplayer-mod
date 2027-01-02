// Network/WizardHitWire.cs and Network/TrapClock.cs (W2-B).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WizardHitWireTests
    {
        private static WizardHit Hit() => new WizardHit
        {
            Number = 54321, Slot = 2, Attacker = WizardHit.EnemyAttacker, EnemyId = 0x4123, Met = 65001, Begun = 64990, Basics = 251, Cut = 5, Made = 3, Held = 2, HeldX = 21.5f, HeldY = -22.75f, Cast = 254, Press = 64990, CutX = 23.14f, CutY = -24.17f,
            Flags = HitFlags.Stunned | HitFlags.CanStun | HitFlags.FixedDamage | HitFlags.Parried | HitFlags.CastFired | HitFlags.IceFollows | HitFlags.Thaws | HitFlags.RelicParry, Effects = HitOutcome.Burn | HitOutcome.Root,
            Without = HitOutcome.Root, SetOff = 21, Element = 6, SubElement = 9, EffectLevel = 3, SkillLevel = 2, Faces = 3, Damage = -7,
            FromX = 1.5f, FromY = -2.5f, ParryX = -0.89f, ParryY = 0.29f, PushX = 30f, PushY = -4f, Push = 5f, Stun = 0.75f, RootSec = 1f,
            FreezeSec = 2f, IceX = 33.25f, IceY = -21.5f, IceFlies = true, Burst = BlowBurst.Of(BlowBurst.FireArc, -1.5f, 0.25f, -123456789, 2), Category = "EnemyFFA", Skill = "GhoulSlash"
        };

        [Test]
        private static void RoundTrip()
        {
            var hit = Hit();
            var back = WizardHitWire.Read(WizardHitWire.Write(hit));
            foreach (var field in typeof(WizardHit).GetFields(BindingFlags.Instance | BindingFlags.Public))
                T.Check(Equals(field.GetValue(hit), field.GetValue(back)), field.Name + " changed on the way");
        }

        [Test]
        private static void OnlyABlowThatCutACastShortSaysHowFarThatWas()
        {
            var hit = Hit();
            int with = WizardHitWire.Write(hit).Length;
            hit.Cut = WizardHit.NoCast;
            byte[] data = WizardHitWire.Write(hit);
            T.Equal(21, with - data.Length, "bytes for the cast, its place and that of what it held");
            var back = WizardHitWire.Read(data);
            T.Check(back.Cut == WizardHit.NoCast && back.Made == 0 && back.Held == 0 && back.Press == 0 && back.CutX == 0f && back.Skill == hit.Skill, "nothing about a cast, and the rest is in its place");
        }

        [Test]
        private static void OnlyABlowWithAFireGrowsByIt()
        {
            var hit = Hit();
            byte[] with = WizardHitWire.Write(hit);
            hit.Burst = default(BlowBurst);
            byte[] without = WizardHitWire.Write(hit);
            T.Equal(7, with.Length - without.Length, "bytes for the place of a fire, its shot and the how manieth it is");
            var back = WizardHitWire.Read(without);
            T.Check(back.Burst.Kind == BlowBurst.None && back.Faces == hit.Faces && back.Skill == hit.Skill, "no fire, and the rest is where it was");
            T.Throws<InvalidDataException>(() => WizardHitWire.Read(Of(BlowBurst.Last + 1, 5, 1)), "no such fire");
            T.Throws<InvalidDataException>(() => WizardHitWire.Read(Of(BlowBurst.FireOrb, 0, 1)), "the fire of no shot");
            T.Throws<InvalidDataException>(() => WizardHitWire.Read(Of(BlowBurst.FireOrb, 5, 0)), "a fire that is not the first nor any other");
        }

        private static byte[] Of(int kind, int shot, int nth)
        {
            var hit = Hit();
            hit.Burst = BlowBurst.Of((byte)kind, 1f, 1f, shot, nth);
            return WizardHitWire.Write(hit);
        }

        // soak-versus-4p 2026-12-30_15-26-47, 1260.1 s: the guest's wizard froze 3.2 units from the host's.
        [Test]
        private static void OnlyABlowThatFreezesSaysWhereTheWizardStood()
        {
            T.Check(WizardHit.Ices(HitFlags.None, HitOutcome.Freeze) && WizardHit.Ices(HitFlags.Stunned | HitFlags.IceFollows, HitOutcome.None), "both ways to freeze");
            T.Check(!WizardHit.Ices(HitFlags.Stunned | HitFlags.Thaws, HitOutcome.Slow), "a stun is no ice");
            var hit = Hit();
            hit.Effects &= ~HitOutcome.Freeze;
            hit.Without &= hit.Effects;
            int with = WizardHitWire.Write(hit).Length;
            hit.Flags &= ~HitFlags.IceFollows;
            byte[] data = WizardHitWire.Write(hit);
            T.Equal(9, with - data.Length, "bytes for the place and the leap");
            var back = WizardHitWire.Read(data);
            T.Check(back.IceX == 0f && back.Skill == hit.Skill && back.Category == hit.Category, "no place, and the rest is where it was");
        }

        [Test]
        private static void WhatStopsAWizardBeginsWhereTheHostsDid()
        {
            T.Check(BeginsAt.GoesThere(false, 0.1f, 1.5f) && BeginsAt.GoesThere(false, 37.7f, 1.5f), "a friend's copy always goes there");
            T.Check(!BeginsAt.GoesThere(true, 1.5f, 1.5f), "the own wizard is not thrown about for a little");
            T.Check(BeginsAt.GoesThere(true, 3.2f, 1.5f), "but from the wrong place it goes");
            // moments-random-versus 2026-12-31_20-05-28, 201.2 s: the host's wizard flew on in the ice for 3.6 units.
            T.Check(!BeginsAt.GoesThere(true, 3f, 1.5f, true, true) && !BeginsAt.GoesThere(true, 3f, 1.5f, true) && !BeginsAt.GoesThere(false, 3f, 1.5f, true, true), "nobody is taken out of a leap that goes on in the ice");
            T.Check(BeginsAt.GoesThere(true, 0.4f, 1.5f, false, true), "a leap that only this screen has ends at the host's place");
            T.Check(BeginsAt.IsThisIce(100, 100) && BeginsAt.IsThisIce(100, 101) && !BeginsAt.IsThisIce(100, 102), "ice that never came says nothing about the next");
        }

        // soak-versus-4p 2026-12-30_15-26-47, 1102.4 s: a hammer that a blow takes out of the hand bursts where it is in its spin.
        [Test]
        private static void OnlyACastThatHeldSomethingSaysWhereThatEnded()
        {
            var hit = Hit();
            int with = WizardHitWire.Write(hit).Length;
            hit.Held = 0;
            byte[] data = WizardHitWire.Write(hit);
            T.Equal(8, with - data.Length, "bytes for the place");
            var back = WizardHitWire.Read(data);
            T.Check(back.HeldX == 0f && back.HeldY == 0f && back.CutY == hit.CutY && back.Skill == hit.Skill, "the rest is in its place");
        }

        [Test]
        private static void OnlyAParrySaysWhereItWas()
        {
            var hit = Hit();
            int with = WizardHitWire.Write(hit).Length;
            hit.Flags &= ~HitFlags.Parried;
            byte[] data = WizardHitWire.Write(hit);
            T.Equal(8, with - data.Length, "bytes for the place");
            var back = WizardHitWire.Read(data);
            T.Check(back.ParryX == 0f && back.ParryY == 0f && back.Category == hit.Category && back.Skill == hit.Skill, "the rest is in its place");
        }

        // moments-random-refused 2026-12-28_15-34-31, 185.9 s: the guest's signature had begun 4 ms before the news of the blow, and its shield was up.
        [Test]
        private static void ABlowMeetsTheShieldThatItMetOnTheHost()
        {
            T.Equal(0, WizardHit.ShieldWhileShown(HitFlags.Stunned, 100, 20), "it hurt there: the shield of the later signature is not in its way");
            T.Equal(100, WizardHit.ShieldWhileShown(HitFlags.Shielded, 100, 20), "held on both");
            T.Equal(20, WizardHit.ShieldWhileShown(HitFlags.Shielded, 0, 20), "held there, and is over here already");
            T.Equal(1, WizardHit.ShieldWhileShown(HitFlags.Shielded, 0, 0), "a blow without damage");
            T.Equal(10, WizardHit.ShieldWhileShown(HitFlags.None, 10, 20), "it breaks on both");
            T.Equal(100, WizardHit.ShieldWhileShown(HitFlags.Guarded, 100, 20), "guarded: the shield has no say");
            var hit = Hit();
            hit.Flags = HitFlags.Shielded | HitFlags.Critical;
            T.Equal(hit.Flags, WizardHitWire.Read(WizardHitWire.Write(hit)).Flags, "it is told");
        }

        // spells-versus-water-guest 2026-12-29_17-26-11, 32.5 s: a blow that froze did not turn the guest's copy, for only one that stunned did.
        [Test]
        private static void ABlowTurnsWhomItTurnedOnTheHost()
        {
            const HitFlags Usual = HitFlags.CanStun | HitFlags.ShowEffect;
            foreach (var (what, flags, turns) in new[]
            {
                ("stunned", Usual | HitFlags.Stunned, true), ("frozen, or stunned nobody", Usual, true), ("no stun in it", HitFlags.ShowEffect, false),
                ("shows no effect", HitFlags.CanStun, false), ("a guard took it", Usual | HitFlags.Guarded, false), ("the shield took it", Usual | HitFlags.Shielded, false),
                ("it could not be hurt", Usual | HitFlags.Invulnerable, false),
            }) T.Check(WizardHit.TurnsWhomItHits(flags) == turns, $"{what}: turns should be {turns}");
        }

        // versus-match-air 2026-12-31_17-48-58, 213.2 s: cold that did not stun froze a wizard in the input that turned it, and only a hit that stuns or can stun brought the host's side.
        [Test]
        private static void IceKeepsAWizardAsItLookedOnTheHost()
        {
            T.Check(WizardHit.FreezesAsItLooks(HitFlags.ShowEffect, HitOutcome.Freeze), "cold that cannot stun");
            T.Check(WizardHit.FreezesAsItLooks(HitFlags.FromStatus, HitOutcome.Freeze), "one of a lasting harm");
            T.Check(WizardHit.FreezesAsItLooks(HitFlags.CanStun | HitFlags.ShowEffect, HitOutcome.Freeze), "a blow");
            T.Check(!WizardHit.FreezesAsItLooks(HitFlags.ShowEffect, default(HitOutcome)), "no ice: its player goes on turning it");
            T.Check(!WizardHit.FreezesAsItLooks(HitFlags.Stunned, HitOutcome.Freeze), "stunned: the stun says it");
        }

        [Test]
        private static void InvalidContentIsRefused()
        {
            void Refused(Action<WizardHit> spoil, string what)
            {
                var hit = Hit();
                spoil(hit);
                byte[] data = WizardHitWire.Write(hit);
                T.Throws<InvalidDataException>(() => WizardHitWire.Read(data), what);
            }
            Refused(h => h.Element = 10, "unknown element");
            Refused(h => h.Cut = 6, "no such button");
            Refused(h => h.Faces = 5, "no such direction");
            Refused(h => h.SubElement = 255, "unknown second element");
            Refused(h => h.PushX = float.NaN, "NaN");
            Refused(h => h.ParryY = float.NaN, "a parry nowhere");
            Refused(h => h.Stun = float.PositiveInfinity, "infinity");
            Refused(h => h.Skill = new string('x', 97), "long name");
            T.Throws<InvalidDataException>(
                () => WizardHitWire.Read(WizardHitWire.Write(Hit()).Concat(new byte[1]).ToArray()), "extra byte");
        }

        [Test]
        private static void LongestNamesFit()
        {
            var hit = Hit();
            hit.Category = hit.Skill = new string('x', WizardHitWire.MaxName);
            T.Check(WizardHitWire.Read(WizardHitWire.Write(hit)).Skill == hit.Skill, "two names of the longest kind");
        }

        [Test]
        private static void HostileInput()
        {
            var hostile = new Hostile();
            byte[] good = WizardHitWire.Write(Hit());
            for (int length = 0; length < good.Length; length++)
            {
                byte[] cut = good.Take(length).ToArray();
                bool refused = false;
                hostile.Run(() =>
                {
                    try { WizardHitWire.Read(cut); }
                    catch { refused = true; throw; }
                }, $"cut to {length}");
                T.Check(refused, $"a message cut to {length} bytes was accepted");
            }
            foreach (var (data, what) in Hostile.Random(12, 20000, 300)) hostile.Run(() => WizardHitWire.Read(data), what);
            foreach (var (data, what) in Hostile.Mutated(13, 20000, good)) hostile.Run(() => WizardHitWire.Read(data), what);
            T.Check(!hostile.Any, hostile.ToString());
        }

        [Test]
        private static void OnlyARollOfTheHostsMultipliesTheDamage()
        {
            foreach (var (came, critical, before, sure, damage) in new[]
                { (false, false, false, false, 15), (false, true, false, false, 22), (true, true, false, false, 15), (true, true, true, false, 15),
                  (false, true, true, true, 15), (false, true, false, true, 15), (true, false, true, false, 15) })
                T.Equal(damage, WizardHit.DamageOf(15, 1.5f, came, critical, before, sure), $"came {came}, critical {critical}, rolled before {before}, sure {sure}");
        }

        [Test]
        private static void TrapClockAcceptsOnlyFiveKnownStates()
        {
            TrapClock.Check(new byte[] { 0, 1, 2, 2, 1 });
            foreach (var bad in new[] { new byte[0], new byte[4], new byte[6], new byte[] { 0, 0, 3, 0, 0 }, new byte[] { 0, 0, 0, 0, 3 } })
                T.Throws<InvalidDataException>(() => TrapClock.Check(bad), $"{bad.Length} bytes");
        }

        [Test]
        private static void WhoJoinsHearsSinceWhenTheTrapsAreInTheirPhase()
        {
            byte[] sent = TrapClock.ForJoiner(new[] { 1500, -20, 0, int.MaxValue, 7 }, 0x15);
            TrapClock.Check(sent);
            T.Equal("1500,-20,0,2147483647,7", string.Join(",", TrapClock.ReadForJoiner(sent, out byte running)), "the five moments");
            T.Equal((byte)0x15, running, "the clocks that the host's traps go by");
            sent[sent.Length - 1] = 0x20; // there is no sixth clock
            T.Throws<InvalidDataException>(() => TrapClock.Check(sent), "a sixth clock");
        }

        [Test]
        private static void AStormThatIsUnderWayHasOnlyItsLastBlowsLeft()
        {
            foreach (var (left, blows) in new[] { (2f, 8), (1.9f, 8), (1.5f, 6), (1f, 4), (0.3f, 1), (0.05f, 1), (3f, 8) })
                T.Equal(blows, TrapClock.HitsLeft(8, 2f, left), $"{left} s of two left");
        }
    }
}
