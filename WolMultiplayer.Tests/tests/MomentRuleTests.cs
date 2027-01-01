// AutoTest/MomentRule.cs
using System;
using System.Collections.Generic;
using System.Linq;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class MomentRuleTests
    {
        private const int Caster = 1;
        private const string Basic = "WindSlashBasic";

        // Host and two guests, all well. plain: the step in which the caster cast its basic arcana once.
        private static MomentPrint[] Screens(bool plain = false) => Enumerable.Range(0, 3).Select(screen =>
        {
            var print = new MomentPrint();
            for (int slot = 0; slot < 3; slot++)
            {
                var wizard = new MomentPrint.OfWizard { State = "Free", X = 4f * slot, Y = -2.5f };
                wizard.Numbers["health"] = "500";
                wizard.Numbers[MomentRule.Meter] = "40";
                wizard.Numbers[MomentRule.Cooldown + "UseFireball"] = "2.1";
                print.Wizards.Add(wizard);
            }
            print.Wizards.Add(new MomentPrint.OfWizard()); // the fourth slot
            print.Blows.Add(Blow("blow of 12 on e7", 0.5f));
            if (!plain) return print;
            print.Wizards[Caster].Casts[Basic] = 1;
            if (screen == 0) print.Struck["w1 " + Basic] = 1;
            return print;
        }).ToArray();

        private static MomentPrint.Blow Blow(string what, float from, float ago = 0.5f) => new MomentPrint.Blow { What = what, From = from, Ago = ago };

        private static List<string> Judge(MomentPrint?[] screens, bool plain = false, MomentEnd end = MomentEnd.Free) =>
            MomentRule.Judge(screens.Select(s => s == null ? null : MomentPrint.Read(s.Write())).ToArray(), Caster, end, plain ? Basic : "");

        private static void Well(MomentPrint?[] screens, string what, bool plain = false, MomentEnd end = MomentEnd.Free)
        {
            var wrong = Judge(screens, plain, end);
            T.Check(wrong.Count == 0, $"{what}: {string.Join("; ", wrong)}");
        }

        // Exactly these, each by its beginning.
        private static void Wrong(MomentPrint?[] screens, string what, bool plain, params string[] begins)
        {
            var wrong = Judge(screens, plain);
            T.Check(wrong.Count == begins.Length && begins.All(b => wrong.Any(w => w.StartsWith(b, StringComparison.Ordinal))), $"{what}: '{string.Join("; ", wrong)}'");
        }

        private static MomentPrint[] With(Action<MomentPrint[]> change, bool plain = false)
        {
            var screens = Screens(plain);
            change(screens);
            return screens;
        }

        // moments-4 2026-12-31_21-04-30, shot.strike-1.death.guest: a Flame Wolf that the host stopped before it struck, and both copies had struck.
        [Test]
        private static void WhatACopyStruckBeforeTheWordIsLookedAtAgain()
        {
            T.Check(MomentRule.IsOnlyTheGuests("R2 thing - FlameBurst: 1 on guest 1, 0 on the host") && MomentRule.IsOnlyTheGuests("R2 thing - FlameBurst: 1 on guest 2, 0 on the host"), "recorded");
            T.Check(!MomentRule.IsOnlyTheGuests("R2 thing - FlameBurst: 0 on guest 2, 1 on the host"), "the host's own thing that a guest lacks");
            T.Check(!MomentRule.IsOnlyTheGuests("R2 thing - FlameBurst: 2 on guest 2, 1 on the host"), "one too many");
            T.Check(!MomentRule.IsOnlyTheGuests("R2 w1 meter: 5 on guest 2, 0 on the host"), "a number is no thing");
            T.Check(!MomentRule.IsOnlyTheGuests("R1 w1 was stunned on guest 2, never on the host"), "nor is a stun");
        }

        // moments-3 2026-12-29_12-07-51, 232.7 s: the host's game stood still for 1.2 s, with its minion.
        [Test]
        private static void AGameThatStoodStillByItselfIsToldOfEachScreen()
        {
            for (int screen = 0; screen < 3; screen++)
            {
                var screens = Screens();
                T.Check(!MomentRule.StoodStill(screens), "none did");
                screens[screen].Stood = 0.3f; // the standstill that a cell asks for
                T.Check(!MomentRule.StoodStill(screens), "not for long");
                screens[screen].Stood = 1.214f;
                T.Check(MomentRule.StoodStill(screens.Select(one => (MomentPrint?)MomentPrint.Read(one.Write()))), $"screen {screen} did");
                T.Check(Judge(screens).Count == 0, "which is no fault by itself");
            }
            T.Check(!MomentRule.StoodStill(new MomentPrint?[] { null, null, null }), "nobody has answered");
        }

        // moments-4 2026-12-28_19-35-15: a storm of swords, looked at between two blows.
        [Test]
        private static void ABoxOfOneBlowIsNotAThingThatStays()
        {
            foreach (var (thing, oneBlow) in new[] { ("w1 AttackGenericPool/AttackGeneric", true), ("w1 PhantomKnight", false), ("w1 EnemyAttackBox", false) })
            {
                var screens = Screens();
                screens[0].Things[thing] = 1;
                screens[1].Things[thing] = 2;
                screens[2].Things[thing] = 1;
                var said = MomentRule.Judge(screens, Caster, MomentEnd.Free, "").ToList();
                T.Check(said.Count == 1, $"{thing}: told once: {string.Join(" | ", said.ToArray())}");
                T.Check(said.All(one => MomentRule.IsOneBlow(one) == oneBlow), $"{thing}: {oneBlow} was right");
            }
        }

        // moments-3 2026-12-29_04-24-58: the bolt of a Lightning Ward, on the host at one look and on its player's screen at the next.
        [Test]
        private static void WhatComesAndGoesIsLookedAtOnceMore()
        {
            foreach (var (here, host, hereLater, hostLater, screenLater, changed) in new[]
                     { (0, 1, 1, 0, 2, true), (1, 0, 0, 1, 2, true), (1, 0, 1, 0, 2, false), (0, 1, 0, 1, 2, false), (0, 1, 1, 0, 1, false), (0, 2, 2, 1, 2, false) })
            {
                string Said(int mine, int hosts, int screen)
                {
                    var screens = Screens();
                    foreach (var one in screens) one.Things["- LightningStrike"] = hosts;
                    screens[screen].Things["- LightningStrike"] = mine;
                    return MomentRule.Judge(screens, Caster, MomentEnd.Free, "").Single();
                }
                string first = Said(here, host, 2), second = Said(hereLater, hostLater, screenLater);
                T.Check(MomentRule.ChangedSides(first, second) == changed, $"{first} | {second}");
            }
        }

        // moments-3 2026-12-28_23-26-28: the last of twenty swords, the last of the streams.
        [Test]
        private static void WhatBothScreensHadGetsTimeToEnd()
        {
            foreach (var (here, host, both) in new[] { (1, 2, true), (4, 3, true), (1, 0, false), (0, 1, false), (10, 20, true) })
            {
                var screens = Screens();
                foreach (var one in screens) one.Things["w1 LightningSwordSummon/Attack"] = host;
                screens[2].Things["w1 LightningSwordSummon/Attack"] = here;
                var said = MomentRule.Judge(screens, Caster, MomentEnd.Free, "").ToList();
                T.Check(said.Count == 1 && MomentRule.HadOnBoth(said[0]) == both, $"{here} and {host}: {string.Join(" | ", said.ToArray())}");
            }
            T.Check(!MomentRule.HadOnBoth("R2 w1 health: 1 on guest 1, 2 on the host"), "only of things");
        }

        [Test]
        private static void WhenAllIsWellNothingIsSaid()
        {
            Well(Screens(), "after the moment");
            Well(Screens(true), "after the plain cast", true);
        }

        // Row 1023: the guest kept the blow that a signature had outlasted. The next cast that the host refused ended in that old stun, on its own screen.
        [Test]
        private static void AnOldBlowThatStunsLaterIsSeen()
        {
            Wrong(With(s => s[1].Wizards[Caster].Stuns = 1), "in the moment", false, "R1 w1 was stunned on guest 1, never on the host");
            Wrong(With(s =>
            {
                s[1].Wizards[Caster].Stuns = 1;
                s[1].Wizards[Caster].Casts.Clear();
            }, true), "at the plain cast", true, "R4 w1 was stunned on guest 1", "R4 WindSlashBasic began 0 times on guest 1");
            Well(With(s => { foreach (var one in s) one.Wizards[Caster].Stuns = 1; }), "a blow of the host's");
            // moments-random-versus 2026-12-31_15-08-59, stretch 8: one stun on every screen, some 99 ms before the signature, and only guest 2 did not take it for cut short.
            Well(With(s => { foreach (var one in s) one.Wizards[Caster].CutShort = 1; s[2].Wizards[Caster].Stuns = 1; s[2].Wizards[Caster].CutShort = 0; }), "the same stun, which counts as cut short on one screen only");
            Wrong(With(s => { foreach (var one in s) one.Wizards[Caster].CutShort = 1; s[1].Wizards[Caster].Stuns = 1; }), "one stun more than on the host", false, "R1 w1 was stunned on guest 1, never on the host");
        }

        // Row 1031: the leap of Rising Dragon ended in a burst after its refusal was known. It leaves nothing but what RefusedThings noted.
        [Test]
        private static void ABurstAfterTheRefusalIsSeen()
        {
            Wrong(With(s => { s[1].AfterTheWord.Add("a fire blast 0.00 s"); s[2].AfterTheWord.Add("a fire blast 0.00 s"); }), "both guests", false,
                "R2 made after the word on guest 1: a fire blast", "R2 made after the word on guest 2: a fire blast");
        }

        [Test]
        private static void AllEndAlikeAndInTheSamePlace()
        {
            Wrong(With(s => s[2].Wizards[Caster].State = "Frozen"), "frozen on one screen", false, "R1 w1 is Frozen on guest 2, not Free");
            Wrong(With(s => s[1].Wizards[2].X += 0.6f), "another place", false, "R1 w2 stands 0.6 units off on guest 1");
            Well(With(s => s[1].Wizards[2].X += 0.4f), "nearly the same place");
            Wrong(With(s => { foreach (var one in s) one.Wizards[0].State = "Fall"; }), "not over anywhere", false, "R1 w0 is Fall on the host", "R1 w0 is Fall on guest 1", "R1 w0 is Fall on guest 2");
            var dead = With(s => { foreach (var one in s) one.Wizards[Caster].State = "Dead"; });
            Well(dead, "all agree that it died", end: MomentEnd.Dead);
            Wrong(dead, "it should live", false, "R1 w1 is Dead on the host", "R1 w1 is Dead on guest 1", "R1 w1 is Dead on guest 2");
            Wrong(With(s => s[1].Wizards.RemoveAt(3)), "one wizard fewer", false, "R1 3 wizards on guest 1");
        }

        [Test]
        private static void AScreenThatSaysNothingIsAProblem()
        {
            var screens = Screens();
            Wrong(new[] { screens[0], null, screens[2] }, "a guest", false, "R1 no answer from guest 1");
            Wrong(new[] { null, screens[1], screens[2] }, "the host", false, "R1 no answer from the host");
        }

        [Test]
        private static void NothingIsLeftOver()
        {
            Wrong(With(s => s[2].Things["w1 FrostBlock"] = 1), "a thing on one screen", false, "R2 thing w1 FrostBlock: 1 on guest 2, 0 on the host");
            Wrong(With(s => { s[0].Things["w1 Axe"] = 2; s[1].Things["w1 Axe"] = 2; s[2].Things["w1 Axe"] = 1; }), "one fewer", false, "R2 thing w1 Axe: 1 on guest 2, 2 on the host");
            Well(With(s => { foreach (var one in s) one.Things["w1 Turret"] = 1; }), "what stays everywhere");
            Wrong(With(s => s[1].Exceptions.Add("Null|Reference\nException")), "an exception", false, "R2 exception on guest 1: Null Reference Exception");
        }

        // What the caster's own screen alone has fades there for longer than two looks, whichever guest it is. By number 1 alone it was known, and a Tornado Kick of the
        // guest in slot 2 was told as a fault (moments-1 2026-12-31_02-48-05).
        [Test]
        private static void WhatOnlyItsPlayerHasIsLookedAtAgainForEachGuest()
        {
            for (int caster = 1; caster <= 2; caster++)
            {
                int other = 3 - caster;
                T.Check(MomentRule.IsOnlyItsPlayers($"R2 thing w{caster} TornadoKickBase: 1 on guest {caster}, 0 on the host", caster), $"guest {caster}'s own");
                T.Check(!MomentRule.IsOnlyItsPlayers($"R2 thing w{caster} TornadoKickBase: 1 on guest {other}, 0 on the host", caster), $"guest {caster}'s, on the friend's screen");
                T.Check(!MomentRule.IsOnlyItsPlayers($"R2 thing w{caster} TornadoKickBase: 1 on guest {caster}, 1 on the host", caster), $"guest {caster}'s, the host has it too");
                T.Check(!MomentRule.IsOnlyItsPlayers($"R2 w{caster} meter: 1 on guest {caster}, 0 on the host", caster), "a number is no thing");
                T.Check(!MomentRule.IsOnlyItsPlayers($"R2 thing w0 TornadoKickBase: 1 on guest {caster}, 0 on the host", 0), "the host's own cast");
            }
        }

        [Test]
        private static void TheWizardIsTheSame()
        {
            void Number(string what, string key, string value, bool same) // guest 2 says it of the caster
            {
                var screens = With(s => s[2].Wizards[Caster].Numbers[key] = value);
                if (same) Well(screens, what);
                else Wrong(screens, what, false, $"R2 w1 {key}: {value} on guest 2");
            }
            Number("health", "health", "499", false);
            Number("a cooldown that began a line's delay earlier", MomentRule.Cooldown + "UseFireball", "1.8", true);
            Number("no cooldown", MomentRule.Cooldown + "UseFireball", "0", false);
            Number("a meter that runs out", MomentRule.Meter, "37", true);
            Number("a full meter", MomentRule.Meter, "100", false);
            Number("what the others have as before", "Movement.moveSpeedStat", "9", false);
            Number("a layer", MomentRule.Layer, "11", false);
            Wrong(With(s => { foreach (var one in s) one.Wizards[Caster].Numbers[MomentRule.Layer] = "11"; }), "left on all screens", false, "R2 w1 layer stayed 11 on the host");
        }

        [Test]
        private static void EveryBlowIsShownOnceEverywhere()
        {
            Wrong(With(s => s[1].Blows.Clear()), "missing", false, "R3 blow of 12 on e7 not on guest 1");
            Wrong(With(s => s[2].Blows.Add(Blow("blow of 12 on e7", 0.6f))), "twice", false, "R3 blow of 12 on e7 on guest 2 only");
            Wrong(With(s => s[1].Blows[0] = Blow("blow of 13 on e7", 0.5f)), "another number", false, "R3 blow of 13 on e7 on guest 1 only", "R3 blow of 12 on e7 not on guest 1");
            Well(With(s => s[0].Blows.Add(Blow("blow of 2 on e7", 1f, 0.05f))), "a burn at the very end, which the guests show in the next step");
            Well(With(s => s[1].Blows.Add(Blow("blow of 2 on e7", 0.05f))), "and at the beginning");
            // The one at the edge is the one without a partner, in whatever order they come.
            Well(With(s => s[0].Blows.Insert(0, Blow("blow of 12 on e7", 0.02f))), "two alike, one at the edge");
        }

        // A minion of this cast struck slot 0 on all three screens 17 ms before the look (moments-versus 2026-12-29_12-53-17).
        [Test]
        private static void AWizardThatWasStruckJustNowIsNotStuck()
        {
            MomentPrint[] Hurt(int slot, string what, float ago, bool plain = false) => With(all =>
            {
                foreach (var s in all)
                {
                    s.Wizards[slot].State = "Hurt";
                    s.Wizards[slot].Stuns = 1;
                    if (what != "") s.Blows.Add(Blow(what, 1f, ago));
                }
            }, plain);
            const string Fault = "R1 w0 is Hurt on ";
            string[] everywhere = { Fault + "the host", Fault + "guest 1", Fault + "guest 2" };
            Well(Hurt(0, "blow of 15 on w0", 0.017f), "as in the run");
            Wrong(Hurt(0, "", 0f), "nothing struck it", false, everywhere);
            Wrong(Hurt(0, "blow of 15 on w0", 0.7f), "its stun should be over", false, everywhere);
            Wrong(Hurt(0, "blow of 15 on w2", 0.017f), "somebody else was struck", false, everywhere);
            Wrong(Hurt(Caster, "blow of 15 on w" + Caster, 0.017f), "the caster", false, everywhere.Select(f => f.Replace("w0", "w" + Caster)).ToArray());
            Wrong(Hurt(0, "blow of 15 on w0", 0.017f, true), "nobody strikes in the plain cast", true, everywhere.Concat(new[] { "R4 w0 was stunned on the host", "R4 w0 was stunned on guest 1", "R4 w0 was stunned on guest 2" }).ToArray());
        }

        [Test]
        private static void ThePlainCastWorksOnceEverywhere()
        {
            Wrong(With(s => s[2].Wizards[Caster].Casts[Basic] = 2, true), "began twice", true, "R4 WindSlashBasic began 2 times on guest 2");
            Wrong(With(s => s[0].Struck.Clear(), true), "struck nobody", true, "R4 WindSlashBasic struck 0 times on the host");
            Wrong(With(s => s[0].Struck["w1 " + Basic] = 2, true), "struck twice", true, "R4 WindSlashBasic struck 2 times on the host");
            Wrong(With(s => s[1].Things["w1 WindSlash"] = 1, true), "the other rules hold again", true, "R2 thing w1 WindSlash");
        }

        [Test]
        private static void APrintIsOneLineThatReadsBack()
        {
            var screens = Screens(true);
            screens[0].Things["w1 a|b~c`d\r\ne"] = 3;
            screens[0].AfterTheWord.Add("x");
            string line = screens[0].Write();
            T.Check(line.IndexOfAny(new[] { '|', '\r', '\n' }) < 0, "a sign that parts answers: " + line);
            T.Equal(line, MomentPrint.Read(line).Write(), "read back");
            T.Equal(3, MomentPrint.Read(line).Things["w1 a b c d  e"], "the thing");
            T.Equal("", MomentPrint.Read(line).Wizards[3].State, "a slot that nobody has");
        }
    }
}
