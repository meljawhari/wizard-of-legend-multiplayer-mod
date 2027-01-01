// When a guest's last boss has to fall although no message told of it, and when it is in the wrong form.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BossFormsTests
    {
        // playthrough-hard 2026-12-28_06-41-42, 1070.2 s, and playthrough-air 10-42-22, 1112.5 s: the shield of the copy burst before it fell.
        [Test]
        private static void TheShieldOfOneWhoFallsStaysUntilItShows()
        {
            foreach (var (what, hp, shield, host, own, stays) in new[]
            {
                ("dead, and his state still on its way", 0, 0, "FinalBossIdleShield", "FinalBossIdleShield", true), ("up again there with 1 health", 1, 0, BossForms.Entrance, "FinalBossIdleShield", true),
                ("he lies there", 1, 0, BossForms.Fall, "FinalBossIdleShield", true), ("he fell here too", 1, 0, BossForms.Entrance, BossForms.Fall, false),
                ("he makes his entrance here too", 1, 0, BossForms.Entrance, BossForms.Entrance, false), ("it was shot away", 700, 0, "FinalBossIdleShield", "FinalBossIdleShield", false),
                ("some of it is left", 1, 5, BossForms.Fall, "FinalBossIdleShield", false),
            })
                T.Check(BossForms.FallsWithHisShield(hp, shield, host, own) == stays, $"{what}: {stays}");
        }

        // attack-meets-4 2026-12-30_15-44-35, 436.4 s: he made two great attacks without getting ready in between, and his armor broke twice on the host.
        [Test]
        private static void HisArmorBreaksAfterEachGreatAttack()
        {
            foreach (var (what, first, after, next, again) in new[]
            {
                ("he evades after it", false, true, "Dash", true), ("his first form shows nothing", true, true, "Dash", false), ("he dashes on", false, false, "Dash", false),
                ("he gets ready", false, true, "Ready", false), ("a blow ends it", false, true, "Hurt", false),
            })
                T.Check(BossForms.BreaksAgain(first, after, next) == again, $"{what}: {again}");
        }

        // last-boss-3 2027-01-01_05-35-27, 51.2 s: the host's stood 98 ms before the killing blow and glowed on, the copies 49 and 50 ms and lay there dark.
        [Test]
        private static void HeGlowsAsHeFallsIfTheHostsStoodLongEnough()
        {
            foreach (var (what, formsFollow, before, glowedBefore, stood, glows) in new[]
            {
                ("the host's had faded in", true, "Ready", false, 98, (bool?)true), ("just so", true, "Ready", false, 80, (bool?)true), ("it had not", true, "Ready", false, 50, (bool?)false),
                ("he glowed already as he took his stance", true, "Ready", true, 50, (bool?)null), ("he fell in an attack", true, "Dash", false, 50, (bool?)null),
                ("his last fall: the game puts it out", false, "Ready", false, 98, (bool?)null),
            })
                T.Check(BossForms.GlowsOn(formsFollow, before, glowedBefore, stood) == glows, $"{what}: {glows}");
        }

        [Test]
        private static void TheSpeechesTravelWithTheFight()
        {
            byte fight = BossForms.WithSpeeches(3 | 4, 2);
            T.Check(BossForms.Speeches(fight) == 2 && (fight & 7) == 7, "both can be read");
            T.Check(BossForms.Speeches(BossForms.WithSpeeches(0, 1)) == 1, "after the first speech, before the fight");
            T.Check(BossForms.Speeches(7) == 0, "none yet");
            T.Check(BossForms.WithSpeeches(7 | BossForms.Intro, 100) == 127, "more speeches than there is room for touch no other bit");
            T.Check(BossForms.CanBe(127) && BossForms.CanBe(BossForms.WithSpeeches(BossForms.Beaten, 100)), "a guest accepts what a host says");
            for (int form = 1; form <= 3; form++) T.Check(!BossForms.CanBe((byte)(BossForms.Beaten | form)), "beaten, and he fights in form " + form);
            T.Check(!BossForms.CanBe(BossForms.Beaten | BossForms.Intro), "beaten, and he makes his entrance");
        }

        // soak-coop-3p 2026-12-29_22-02-08, 1374.1 s: the boss fell 0.03 s before the last wizard, and on both guests 0.1 s after.
        [Test]
        private static void TheHostSaysWhetherTheRoomIsWon()
        {
            byte fights = BossForms.WithSpeeches(1, 1), beaten = BossForms.WithSpeeches(BossForms.Beaten, 1);
            T.Check(BossForms.IsWon(beaten, false, 3, 3), "won there, though all lie there by the time the boss falls here");
            T.Check(!BossForms.IsWon(fights, false, 2, 3), "nobody has said so: the last wizard fell first on the host, or the word is on its way");
            T.Check(BossForms.IsWon(BossForms.AllSaid, false, 3, 3), "the host is past the fight");
            T.Check(BossForms.IsWon(null, false, 2, 3) && !BossForms.IsWon(null, false, 3, 3), "the host, and whoever plays alone, as in the game");
            T.Check(BossForms.IsWon(fights, true, 2, 3) && !BossForms.IsWon(fights, true, 3, 3), "the last boss falls between two forms: as in the game");
            T.Check(BossForms.MissedTheIntro(beaten) && BossForms.Speeches(beaten) == 1 && (beaten & 7) == 0, "the bit is no speech, no form and no intro");
        }

        [Test]
        private static void TheLastBossDashesOnlyIfTheHostsDid()
        {
            foreach (float away in new[] { 0f, 3f, 500f })
                T.Check(away > BossForms.DashRange(false) && !(away > BossForms.DashRange(true)), $"{away} units from his target");
        }

        [Test]
        private static void AGuestThatIsBehindSeesTheIntro()
        {
            byte intro = BossForms.WithSpeeches(BossForms.Intro, 1);
            T.Check(BossForms.Speeches(intro) == 1 && (intro & 7) == 0, "the bit is no speech and no form");
            T.Check(BossForms.SpeechIsOver(intro, 0, read: false), "the host has read it, so it is short there");
            T.Check(!BossForms.MissedTheIntro(intro), "behind: the strip is still to be crossed");
            T.Check(BossForms.MissedTheIntro(BossForms.WithSpeeches(0, 1)), "a joiner in the middle of it, or after the boss's fall");
            T.Check(BossForms.MissedTheIntro(BossForms.WithSpeeches(1, 1)), "the host's boss fights already");
        }

        // boss-speech-behind 19-11-44: held for 3.1 s after the host's fight began, and hit eight times by then.
        [Test]
        private static void AnIntroEndsSoonAfterTheHostsFightBegins()
        {
            byte fights = BossForms.WithSpeeches(1, 1);
            T.Check(BossForms.IntroIsLate(fights, 1, 0.3f), "seconds behind");
            T.Check(!BossForms.IntroIsLate(fights, 1, 0.025f) && !BossForms.IntroIsLate(fights, 1, 0.222f), "only the way of the news, also after a loss");
            T.Check(!BossForms.IntroIsLate(BossForms.WithSpeeches(BossForms.Intro, 1), 1, 60f), "the host's intro runs too, however long");
            T.Check(!BossForms.IntroIsLate(fights, 2, 60f), "his second intro, and the last word is still of the first fight");
            T.Check(BossForms.IntroIsLate(BossForms.WithSpeeches(3 | 4, 3), 1, 1f), "two forms behind");
            T.Check(!BossForms.IntroIsLate(BossForms.AllSaid, 1, 60f), "nobody fights: the room is cleared another way");
        }

        [Test]
        private static void SomebodyWhoJoinsInASpeechIsHeldAsOnTheHost()
        {
            T.Check(BossForms.IsHeld(false, true, true, false, 0.6f), "the host holds its wizard");
            T.Check(!BossForms.IsHeld(false, true, true, false, 0.2f), "perhaps only an own cast that is over here");
            T.Check(!BossForms.IsHeld(false, true, false, false, 9f), "it is casting, or lies dead");
            T.Check(BossForms.IsHeld(true, true, false, false, 9f), "held, so not free here either");
            T.Check(!BossForms.IsHeld(true, true, false, true, 0f), "the host lets go");
            T.Check(!BossForms.IsHeld(true, false, false, false, 9f), "the fight begins here");
        }

        [Test]
        private static void PastTheFightEverythingIsSaid()
        {
            for (int own = 0; own < 5; own++)
                T.Check(BossForms.SpeechIsOver(BossForms.AllSaid, own, read: false), "after " + own + " speeches here");
            T.Check((BossForms.AllSaid & 7) == 0, "no form: nobody fights any more");
        }

        [Test]
        private static void TheWaitIsToldAfterASecond()
        {
            var line = new WaitLine();
            T.Check(!line.Due(10f, false) && !line.Due(10.9f, false), "a short wait needs no words");
            T.Check(line.Due(11.1f, false), "after a second");
            T.Check(!line.Due(11.2f, true) && !line.Due(60f, true), "once is enough while it is there");
            T.Check(!line.Due(60.1f, false) && !line.Due(63f, false), "another notice has its time");
            T.Check(line.Due(64.1f, false), "then it comes back");
            line.Over();
            T.Check(!line.Due(70f, false) && line.Due(71.1f, false), "the next wait begins anew");
        }

        [Test]
        private static void ASpeechEndsWithTheHosts()
        {
            byte over = BossForms.WithSpeeches(0, 1);
            T.Check(BossForms.SpeechIsOver(over, 0, read: false), "the host is through, this player reads on");
            T.Check(!BossForms.SpeechIsOver(0, 0, read: true), "read here, not by the host");
            T.Check(!BossForms.SpeechIsOver(over, 1, read: false), "the next one");
            T.Check(!BossForms.SpeechIsOver(1, 0, read: false), "news of the last form, just before the next one speaks");
            T.Check(BossForms.SpeechIsOver(1, 0, read: true), "the host's boss did not speak: nobody waits for good");
        }

        [Test]
        private static void AnEntranceOutOfTheFightMeansThatHeFell()
        {
            T.Check(BossForms.FellUnseen("Hurt", "Intro", fights: true), "the fall was between two messages");
            T.Check(!BossForms.FellUnseen("Dead", "Intro", fights: true), "the fall is on this screen already");
            T.Check(!BossForms.FellUnseen("Idle", "Intro", fights: false), "his first entrance");
            T.Check(!BossForms.FellUnseen("Hurt", "Idle", fights: true), "just the next state");
        }

        [Test]
        private static void WhoComesAfterTheShieldGetsItsBarrier()
        {
            T.Check(BossForms.LacksBarrier(firstForm: true, "FinalBossChaosGrab", hasBarrier: false, 600, 450), "joined after the shield");
            T.Check(!BossForms.LacksBarrier(firstForm: true, "FinalBossChaosGrab", hasBarrier: true, 600, 450), "saw it");
            T.Check(!BossForms.LacksBarrier(firstForm: true, "FinalBossChaosShield", hasBarrier: false, 600, 600), "the state makes it itself");
            T.Check(!BossForms.LacksBarrier(firstForm: true, "Hurt", hasBarrier: false, 0, 0), "it is broken");
            T.Check(!BossForms.LacksBarrier(firstForm: true, "Hurt", hasBarrier: false, 0, 600), "the next one is up on the host, its state comes later here");
            T.Check(!BossForms.LacksBarrier(firstForm: true, "FinalBossChaosGrab", hasBarrier: false, 5, 0), "broke since the attack began");
            T.Check(!BossForms.LacksBarrier(firstForm: true, "Dead", hasBarrier: false, 600, 600), "his fall");
            T.Check(!BossForms.LacksBarrier(firstForm: true, "Intro", hasBarrier: false, 600, 600), "his next form");
        }

        // boss-sync-last1 2026-12-28_22-48-31, 19.0 s: his second form was ready to fight, with 500 of the first one's shield left on the host.
        [Test]
        private static void WhatIsLeftOfHisShieldRaisesNoBarrierInALaterForm()
        {
            T.Check(!BossForms.LacksBarrier(firstForm: false, "Ready", hasBarrier: false, 500, 500), "his second form");
            T.Check(!BossForms.LacksBarrier(firstForm: false, "Dash", hasBarrier: false, 500, 500), "and all that he does in it");
            T.Check(BossForms.LacksBarrier(firstForm: true, "Hurt", hasBarrier: false, 500, 500), "still in his first");
        }

        // boss-sync-last2 2026-12-27_17-33-11, 5.7 s: the second form with its armor off and 700 of a shield left.
        [Test]
        private static void OnlyTheFirstFormStandsFirmWithoutArmor()
        {
            T.Check(BossForms.StandsFirm(firstForm: true, armorOff: true), "first form");
            T.Check(!BossForms.StandsFirm(firstForm: false, armorOff: true), "a later form");
            T.Check(!BossForms.StandsFirm(firstForm: true, armorOff: false), "the armor itself says it");
        }

        [Test]
        private static void HisEvasionShowsOnce()
        {
            T.Check(BossForms.Evades(stunned: true, firstForm: true, "FinalBossChaosShield"), "at the host's word");
            T.Check(!BossForms.Evades(stunned: false, firstForm: true, "FinalBossChaosShield"), "a shield between two attacks");
            T.Check(!BossForms.Evades(stunned: true, firstForm: false, "FinalBossChaosShield"), "only the first form evades");
            T.Check(!BossForms.Evades(stunned: true, firstForm: true, "Dead"), "he fell");
            // The body must not slide there: the stream has to take it for a leap.
            T.Check(BossForms.Evaded("Hurt", "FinalBossChaosShield"), "out of a stun he is in the middle at once");
            T.Check(!BossForms.Evaded("Ready", "FinalBossChaosShield"), "else he calls it where he stands");
            T.Check(!BossForms.Evaded("Hurt", "Hurt"), "struck again");
        }

        [Test]
        private static void TheLastFormsAttacksComeAfterADash()
        {
            T.Check(BossForms.AfterADash(true, "FinalBossSuperSpear"), "the dash before it may never have run here");
            T.Check(!BossForms.AfterADash(true, "Dash"), "the dash does it itself");
            T.Check(!BossForms.AfterADash(true, "Intro"), "before the first dash");
            T.Check(!BossForms.AfterADash(false, "FinalBossSuperSpear"), "the earlier forms do not stay airborne");
        }

        [Test]
        private static void TheLastFormHasAnOutlineWhileItsArmorIsOn()
        {
            T.Check(BossForms.HasOutline(true, armorOff: false, "FinalBossSuperLunge"), "a guest that comes back in the middle of his attacks");
            T.Check(!BossForms.HasOutline(true, armorOff: true, "Dash"), "he can be stunned");
            T.Check(!BossForms.HasOutline(false, armorOff: false, "FinalBossSuperLunge"), "the attacks of the earlier forms draw it themselves, or there is none");
            T.Check(!BossForms.HasOutline(true, armorOff: false, "Intro"), "the entrance has its own colour");
            T.Check(!BossForms.HasOutline(true, armorOff: false, "Dead"), "fallen");
        }

        [Test]
        private static void ALaterFormOnTheHostIsTakenOver()
        {
            T.Check(BossForms.IsBehind(2, 1, "Idle", begun: true), "missed the second form");
            T.Check(BossForms.IsBehind(3, 2, "Idle", begun: true), "missed the third form");
            T.Check(!BossForms.IsBehind(2, 2, "Idle", begun: true), "the same form");
            T.Check(!BossForms.IsBehind(0, 1, "Idle", begun: true), "between two forms on the host");
            T.Check(!BossForms.IsBehind(2, 1, "Dead", begun: true), "would count as his last death");
            T.Check(!BossForms.IsBehind(2, 1, "Intro", begun: true), "is about to get there by itself");
            T.Check(!BossForms.IsBehind(2, 1, "Idle", begun: false), "still joining the fight");
        }
    }
}
