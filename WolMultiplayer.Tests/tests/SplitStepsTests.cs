using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    // attack-meets, helpers and rebound were shared out among more scenarios on 2026-12-29 (package SPLITLONG). The steps that they played before that, from the logs of
    // runs, must all still be played: each in exactly one part. A step that is taken out on purpose is taken out here too.
    internal static class SplitStepsTests
    {
        private static string[] Words(string text) => text.Split(' ');

        // 2026-12-29_13-58-42_L4_attack-meets-1: 97 steps.
        private static readonly string[] OpenField = Words(
                "ThunderRogue-ThunderRogueTeleStrikeState-host ThunderRogue-ThunderRogueTeleStrikeState-guest ThunderRogue-ThunderRogueTeleStrikeState-late-host ThunderRogue-ThunderRogueTeleStabState-host "
                + "ThunderRogue-ThunderRogueTeleStabState-guest ThunderRogue-ThunderRogueTeleStabState-ended-host ThunderKnight-ThunderKnightThunderChargeState-host "
                + "ThunderKnight-ThunderKnightThunderChargeState-guest EarthLancer-EarthLancerDrillChargeState-host EarthLancer-EarthLancerDrillChargeState-guest BlobRoller-BlobRollState-host "
                + "BlobRoller-BlobRollState-guest BlobRoller-BlobRollState-stunned-host BlobRoller-BlobRollState-slow-host Blob-BlobAttackState-host Blob-BlobAttackState-guest Blob-BlobAttackState-struck-host "
                + "SuperBlob-SuperBlobAttackState-host SuperBlob-SuperBlobAttackState-guest MimicEnemy-MimicAttackState-host MimicEnemy-MimicAttackState-guest Cyclops-CyclopsAttackState-host "
                + "Cyclops-CyclopsAttackState-guest SuperKnight-SuperKnightLungeState-host SuperKnight-SuperKnightLungeState-guest Rogue-RogueLungeState-host Rogue-RogueLungeState-guest "
                + "BlobSpitter-volley-killed BlobSpitter-volley-late BlobSpitter-volley-stunned FlameZoneEnemy-fire-killed WindZoneEnemy-arrows-behind-killed FlameZoneEnemy-fire-stunned "
                + "EarthZoneEnemy-waves-late EarthZoneEnemy-waves-late-stunned ThunderZoneEnemy-bomb-late SuperLancer-lances-late SuperLancer-lances-as-time-stands WindLancer-flurry-as-time-stands WindZoneEnemy-arrows-as-time-stands ThunderMage-blast-late WindArcher-trap-late WindArcher-trap-late-stunned "
                + "EarthMage-wave-late EarthRogue-crater-stunned EarthMage-rock-stunned Cyclops-beam-stunned Cyclops-beam-killed-before Cyclops-beam-no-hum ThunderArcher-drawn-unheard ThunderArcher-second-unheard EarthMage-boulder-unheard "
                + "EarthKnight-shield-unheard BlobRoller-warning-unheard EarthRogue-wave-late EarthRogue-wave-late-stunned BlobRoller-roll-struck-early SuperArcher-fan-drawn-struck EarthKnight-reflect-struck "
                + "OrbMetalFamiliar-burst-hit OrbMetalFamiliar-burst-stood-hit OrbMetalFamiliar-burst-killed Lancer-dash-hit Rogue-hides-late SkeletonMage-aim FrostLancer-aim Knight-aim Rogue-aim Lancer-aim "
                + "SuperLancer-aim PoisonPlant-aim OrbShootFamiliar-aim OrbChargeFamiliar-aim SuperArcher-aim Cyclops-aim EarthArcher-mid-draw-aim SuperArcher-mid-draw-aim SuperArcher-leap-straight LightningMinion-aim WindMinion-aim "
                + "FireMinion-aim WaterMinion-aim FrostMage-two-looks ThunderMage-decoy-aim FrostArcher-shot-aim SuperArcher-shot-aim SuperArcher-fan-aim EnemyTurret-shot-aim EnemyTurret-after-extra-ball WindRogue-shurikens "
                + "WindArcher-traps ThunderArcher-bolt-one ThunderArcher-bolt-two ThunderArcher-bolt-late EarthMage-wave-hunts EarthMage-wave-way Rogue-strokes EarthMage-boulder-place FlameArcher-arrow-unmade "
                + "EarthMinion-landing-stunned EarthMinion-landing-late Coffin-landing-killed Coffin-landing-late blob-parts");

        // 2026-12-29_13-48-48_L4_attack-meets-2: 62 steps.
        private static readonly string[] BossRooms = Words(
                "FireBoss-dash-killed FinalBoss-evade-place FinalBoss-dash-stunned EarthBoss-EarthBossDrillAttackState-host AirBoss-AirBossTornadoDashState-host FireBoss-FireBossFireDashState-host AirBoss-AirBossVortexState-behind-host AirBoss-AirBossVortexState-host "
                + "AirBoss-AirBossVortexState-own-host EarthBoss-EarthBossDrillAttackState-guest AirBoss-AirBossTornadoDashState-guest FireBoss-FireBossFireDashState-guest AirBoss-AirBossVortexState-guest "
                + "AirBoss-AirBossVortexState-own-guest EarthBoss-walls EarthBoss-waves-hunt EarthBoss-clap-long-frame AirBoss-gale-ends AirBoss-gale-walls AirBoss-balls-own-arrows AirBoss-rail-own-arrows "
                + "AirBoss-gale-thrown-back AirBoss-gale-thrown-back-ended AirBoss-arrows-aim AirBoss-gale-aim AirBoss-gale-place AirBoss-rail-aim AirBoss-rail-early AirBoss-twister-aim AirBoss-twister-begins AirBoss-twister-word-late "
                + "EarthBoss-bombs-aim FireBoss-heel-aim FireBoss-barrage-pushed IceBoss-lances-aim IceBoss-dash-ends AirBoss-rail-sides AirBoss-rail-line FireBoss-line-slides FireBoss-line-slides-first FireBoss-line-slides-mirrored IceBoss-orbs-walls "
                + "FinalBoss-cluster-touched FinalBoss-storm-touched FinalBoss-beam-touched FinalBoss-first-beam-touched FinalBoss-erasers-touched FinalBoss-swords-touched FinalBoss-balls-touched FinalBoss-small-ball-touched FinalBoss-ball-touched-later FinalBoss-hunter-touches-two FinalBoss-hunter-beside-another "
                + "LightningBoss-shock-net LightningBoss-partner-struck LightningBoss-partner-comes LightningBoss-drum-dash LightningBoss-drum-nobody FinalBoss-no-dash FinalBoss-beam-pushed FinalBoss-line-slides FinalBoss-stones-aim LightningBoss-orb-burst-at-death "
                + "FireBoss-combo-first-step AirBoss-gale-first-step EarthBoss-rocks-killed EarthBoss-rocks-as-time-stands FireBoss-line-killed FinalBoss-dash-unheard FinalBoss-cluster-unheard FinalBoss-wave-late-stunned "
                + "FinalBoss-beams-late-stunned FinalBoss-coils-stunned FinalBoss-coils-ultimate-stunned FinalBoss-slash-fell FinalBoss-barrier-other-side FinalBoss-dash-place FinalBoss-rise-place FinalBoss-glow-stays FinalBoss-glow-goes-out FinalBoss-falls-at-once EarthBoss-falls-at-once "
                + "EarthBoss-pillars-word-late FinalBoss-balls-word-late FinalBoss-beam-word-late FinalBoss-coils-word-late FinalBoss-beam-no-word LightningBoss-drum-word-late LightningBoss-orbs-word-late LightningBoss-strike-word-late");

        // 2026-12-29_13-04-23_L0_helpers: 81 steps, and those that came since.
        private static readonly string[] Helpers = Words(
                "helper-SummonIceSeekers-host helper-UseChaosMinion-host helper-UseEarthMinion-host helper-UseEarthSeekers-host helper-UseFireMinion-host helper-UseFlameSeekers-host "
                + "helper-UseLightningMinion-host helper-UseThunderSeekers-host helper-UseWaterMinion-host helper-UseWindMinion-host helper-UseWindSeekers-host helper-AirChargeFamiliarItem-host "
                + "helper-EarthChargeFamiliarItem-host helper-FireChargeFamiliarItem-host helper-LightningChargeFamiliarItem-host helper-WaterChargeFamiliarItem-host last-enemy-AirChargeFamiliarItem-host "
                + "strong-UseThunderSeekers-host killed-UseThunderSeekers-host shots-UseChaosMinion-host shots-UseChaosWard-host shots-UseWindFalcon-host strong-UseFlameSeekers-host "
                + "strong-SummonIceSeekers-host last-UseFireMinion-host last-UseLightningMinion-host last-UseWaterMinion-host pushed-UseLightningMinion-host pushed-UseWaterMinion-host pushed-UseFireMinion-host pushed-UseWindMinion-host cut-short-UseWindMinion-host helper-SummonIceSeekers-guest helper-UseChaosMinion-guest "
                + "helper-UseEarthMinion-guest helper-UseEarthSeekers-guest helper-UseFireMinion-guest helper-UseFlameSeekers-guest helper-UseLightningMinion-guest helper-UseThunderSeekers-guest "
                + "helper-UseWaterMinion-guest helper-UseWindMinion-guest helper-UseWindSeekers-guest helper-AirChargeFamiliarItem-guest helper-EarthChargeFamiliarItem-guest helper-FireChargeFamiliarItem-guest "
                + "helper-LightningChargeFamiliarItem-guest helper-WaterChargeFamiliarItem-guest last-enemy-AirChargeFamiliarItem-guest strong-UseThunderSeekers-guest killed-UseThunderSeekers-guest "
                + "shots-UseChaosMinion-guest shots-UseChaosWard-guest shots-UseWindFalcon-guest strong-UseFlameSeekers-guest strong-SummonIceSeekers-guest last-UseFireMinion-guest "
                + "last-UseLightningMinion-guest last-UseWaterMinion-guest pushed-UseLightningMinion-guest pushed-UseWaterMinion-guest pushed-UseFireMinion-guest pushed-UseWindMinion-guest cut-short-UseWindMinion-guest set-down-AirTrapDash-co-op set-down-FireMineDash-co-op set-down-IceDash-co-op set-down-PoisonDash-co-op set-down-ShootBoltClaymore-co-op "
                + "set-down-SlicingFieldDash-co-op set-down-StalwartDefenders-co-op set-down-SummonBlizzard-co-op set-down-SummonShark-co-op "
                + "set-down-UseAirSentry-co-op set-down-UseChaosCluster-co-op set-down-UseChaosWard-co-op set-down-UseCircleBurner-co-op "
                + "set-down-UseEarthWard-co-op set-down-UseFireWard-co-op set-down-UseFlameTrap-co-op set-down-UseLightningWard-co-op "
                + "set-down-UseShockNova-co-op set-down-UseThunderAnchor-co-op set-down-UseVoidShift-co-op set-down-UseWaterWard-co-op "
                + "set-down-UseWindWard-co-op set-down-AirTrapDash-versus set-down-FireMineDash-versus set-down-IceDash-versus set-down-PoisonDash-versus "
                + "set-down-ShootBoltClaymore-versus set-down-SlicingFieldDash-versus set-down-StalwartDefenders-versus set-down-SummonBlizzard-versus "
                + "set-down-SummonShark-versus set-down-UseAirSentry-versus set-down-UseChaosCluster-versus set-down-UseChaosWard-versus "
                + "set-down-UseCircleBurner-versus set-down-UseEarthWard-versus set-down-UseFireWard-versus set-down-UseFlameTrap-versus "
                + "set-down-UseLightningWard-versus set-down-UseShockNova-versus set-down-UseThunderAnchor-versus set-down-UseVoidShift-versus "
                + "set-down-UseWaterWard-versus set-down-UseWindWard-versus sentry-at-nameless-co-op sentry-at-nameless-versus late-shot-UseLightningMinion-guest late-shot-UseWaterMinion-guest "
                + "late-shot-UseWindMinion-guest late-shot-UseWindMinion-guest-versus pace-UseFlameSeekers-host pace-UseFlameSeekers-guest "
                + "hunts-only-host-co-op hunts-only-guest-co-op hunts-only-host-versus hunts-only-guest-versus "
                + "late-word-UseWaterMinion-co-op late-word-UseFireMinion-co-op late-word-UseWaterMinion-versus late-word-UseFireMinion-versus "
                + "set-down-UsePlantBarrage-co-op set-down-UsePlantBarrage-versus set-down-UseVortexOrbital-co-op set-down-UseVortexOrbital-versus "
                + "unheard-UseWindMinion-host unheard-UseWindMinion-guest unheard-UseChaosMinion-host unheard-UseChaosMinion-guest unheard-UseWindMinion-host-versus "
                + "unheard-UseWindMinion-guest-versus unheard-UseChaosMinion-host-versus unheard-UseChaosMinion-guest-versus at-gone-AirChargeFamiliarItem-host at-gone-UseFireMinion-host at-gone-AirChargeFamiliarItem-guest at-gone-UseFireMinion-guest at-gone-AirChargeFamiliarItem-guest-versus "
                + "not-yet-named-UseChaosMinion-guest not-yet-named-UseWindMinion-host not-yet-named-UseChaosMinion-guest-versus not-yet-named-UseWindMinion-host-versus "
                + "ends-UseEarthMinion-host ends-UseEarthMinion-guest ends-UseWindMinion-host ends-UseWindMinion-guest ends-UseEarthMinion-host-versus ends-UseEarthMinion-guest-versus ends-UseWindMinion-host-versus ends-UseWindMinion-guest-versus sets-off-UseFireMinion-co-op sets-off-UseFireMinion-versus "
                + "set-down-UseDragonBreath-co-op set-down-UseDragonBreath-versus "
                + "bursts-UseWaterMinion-host bursts-UseWaterMinion-guest bursts-UseFireMinion-host bursts-UseWaterMinion-host-versus bursts-UseWaterMinion-guest-versus bursts-UseFireMinion-guest-versus familiars-next-floor");

        // 2026-12-29_12-51-42_L1_rebound: 124 steps. And the four of a boulder whose flight is over as it comes to its wall, since then. And ends-aside.
        private static readonly string[] Rebound = Words(
                "guest-misses-UseShockBoomerang-knight-host host-misses-UseShockBoomerang-knight-host guest-misses-UseShockBoomerang-knight-guest host-misses-UseShockBoomerang-knight-guest "
                + "guest-misses-UseIceBoomerang-knight-host host-misses-UseIceBoomerang-knight-host guest-misses-UseIceBoomerang-knight-guest host-misses-UseIceBoomerang-knight-guest "
                + "guest-misses-UseEarthBoomerang-knight-host host-misses-UseEarthBoomerang-knight-host guest-misses-UseEarthBoomerang-knight-guest host-misses-UseEarthBoomerang-knight-guest "
                + "guest-misses-SwordThrow-knight-host host-misses-SwordThrow-knight-host guest-misses-SwordThrow-knight-guest host-misses-SwordThrow-knight-guest guest-misses-UseDrillFan-knight-host "
                + "host-misses-UseDrillFan-knight-host guest-misses-UseDrillFan-knight-guest host-misses-UseDrillFan-knight-guest guest-misses-UseFlameReturner-knight-host "
                + "host-misses-UseFlameReturner-knight-host guest-misses-UseFlameReturner-knight-guest host-misses-UseFlameReturner-knight-guest guest-misses-UseWaterBounce-knight-host "
                + "host-misses-UseWaterBounce-knight-host word-first-UseWaterBounce-knight-host guest-misses-UseWaterBounce-knight-guest host-misses-UseWaterBounce-knight-guest "
                + "word-first-UseWaterBounce-knight-guest host-misses-last-UseVoltSplinter-knight-host guest-misses-UseVoltSplinter-knight-host host-misses-UseVoltSplinter-knight-host "
                + "word-first-UseVoltSplinter-knight-host word-passed-UseVoltSplinter-knight-host host-misses-last-UseVoltSplinter-knight-guest guest-misses-UseVoltSplinter-knight-guest "
                + "host-misses-UseVoltSplinter-knight-guest word-first-UseVoltSplinter-knight-guest word-passed-UseVoltSplinter-knight-guest guest-misses-UseShockSpear-knight-host "
                + "host-misses-UseShockSpear-knight-host word-first-UseShockSpear-knight-host guest-misses-UseShockSpear-knight-guest host-misses-UseShockSpear-knight-guest "
                + "word-first-UseShockSpear-knight-guest guest-misses-UseShockVolley-knight-host host-misses-UseShockVolley-knight-host word-first-UseShockVolley-knight-host "
                + "word-passed-UseShockVolley-knight-host guest-misses-UseShockVolley-knight-guest host-misses-UseShockVolley-knight-guest word-first-UseShockVolley-knight-guest "
                + "word-passed-UseShockVolley-knight-guest guest-over-first-ThunderOrbBasic-knight-host guest-over-first-ThunderOrbBasic-knight-guest axe-guest-blocked-co-op-host axe-guest-blocked-co-op-guest "
                + "axe-host-blocked-co-op-host axe-host-blocked-co-op-guest axe-guest-throw-co-op-host axe-guest-throw-co-op-guest axe-host-throw-co-op-host axe-host-throw-co-op-guest blast-co-op-host ends-aside-co-op-host over-before-its-wall-co-op-host over-before-its-wall-co-op-guest "
                + "guest-misses-UseShockBoomerang-wizard-host host-misses-UseShockBoomerang-wizard-host guest-misses-UseShockBoomerang-wizard-guest host-misses-UseShockBoomerang-wizard-guest "
                + "guest-misses-UseIceBoomerang-wizard-host host-misses-UseIceBoomerang-wizard-host guest-misses-UseIceBoomerang-wizard-guest host-misses-UseIceBoomerang-wizard-guest "
                + "guest-misses-UseEarthBoomerang-wizard-host host-misses-UseEarthBoomerang-wizard-host guest-misses-UseEarthBoomerang-wizard-guest host-misses-UseEarthBoomerang-wizard-guest "
                + "guest-misses-SwordThrow-wizard-host host-misses-SwordThrow-wizard-host guest-misses-SwordThrow-wizard-guest host-misses-SwordThrow-wizard-guest guest-misses-UseDrillFan-wizard-host "
                + "host-misses-UseDrillFan-wizard-host guest-misses-UseDrillFan-wizard-guest host-misses-UseDrillFan-wizard-guest guest-misses-UseFlameReturner-wizard-host "
                + "host-misses-UseFlameReturner-wizard-host guest-misses-UseFlameReturner-wizard-guest host-misses-UseFlameReturner-wizard-guest guest-misses-UseWaterBounce-wizard-host "
                + "host-misses-UseWaterBounce-wizard-host word-first-UseWaterBounce-wizard-host guest-misses-UseWaterBounce-wizard-guest host-misses-UseWaterBounce-wizard-guest "
                + "word-first-UseWaterBounce-wizard-guest host-misses-last-UseVoltSplinter-wizard-host guest-misses-UseVoltSplinter-wizard-host host-misses-UseVoltSplinter-wizard-host "
                + "word-first-UseVoltSplinter-wizard-host host-misses-last-UseVoltSplinter-wizard-guest guest-misses-UseVoltSplinter-wizard-guest host-misses-UseVoltSplinter-wizard-guest "
                + "word-first-UseVoltSplinter-wizard-guest guest-misses-UseShockSpear-wizard-host host-misses-UseShockSpear-wizard-host word-first-UseShockSpear-wizard-host "
                + "guest-misses-UseShockSpear-wizard-guest host-misses-UseShockSpear-wizard-guest word-first-UseShockSpear-wizard-guest guest-misses-UseShockVolley-wizard-host "
                + "host-misses-UseShockVolley-wizard-host word-first-UseShockVolley-wizard-host guest-misses-UseShockVolley-wizard-guest host-misses-UseShockVolley-wizard-guest "
                + "word-first-UseShockVolley-wizard-guest axe-guest-blocked-versus-host axe-guest-blocked-versus-guest axe-host-blocked-versus-host axe-host-blocked-versus-guest axe-guest-throw-versus-host "
                + "axe-guest-throw-versus-guest axe-host-throw-versus-host axe-host-throw-versus-guest blast-versus-host ends-aside-versus-host over-before-its-wall-versus-host over-before-its-wall-versus-guest");

        private static string? Code(string file) => SuiteTests.Root() is string root ? File.ReadAllText(Path.Combine(root, "WolMultiplayer", "AutoTest", file)) : null;

        private static string NameOf(int slot) => slot == 0 ? "host" : slot == 1 ? "guest" : "guest" + slot;

        private static void Same(IEnumerable<string> before, IEnumerable<string> now, string what)
        {
            var a = before.ToList();
            var b = now.ToList();
            T.Equal("", string.Join(", ", a.Except(b)), what + ": lost");
            T.Equal("", string.Join(", ", b.Except(a)), what + ": not known before");
            T.Equal("", string.Join(", ", b.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key)), what + ": twice");
        }

        // A scenario for each part, each of them in a suite, and none for a part that there is not.
        private static void HasItsScenarios(string file, string scenario, int parts)
        {
            string? code = Code(file);
            if (code == null) { T.Skip("needs the repository"); return; }
            string wanted = string.Join(" ", Enumerable.Range(1, parts).Select(p => $"{scenario}-{p}={p}"));
            T.Equal(wanted, string.Join(" ", Regex.Matches(code, @"\[Scenario\(""([\w\-]+)"", (\d+)\)\]").Select(m => m.Groups[1].Value + "=" + m.Groups[2].Value)), "the scenarios of " + file);
            var suites = Directory.GetFiles(Path.Combine(SuiteTests.Root()!, "scripts", "suites"), "*.txt").SelectMany(File.ReadLines).Select(l => l.Split(' ', '\t')[0]).ToList();
            for (int p = 1; p <= parts; p++) T.Check(suites.Contains($"{scenario}-{p}"), $"{scenario}-{p} is in a suite");
            T.Check(!suites.Contains(scenario), scenario + " itself is in none");
        }

        [Test]
        private static void EveryStepThatAttackMeetsHadIsInOnePart()
        {
            HasItsScenarios("AttackMeetsProof.cs", "attack-meets", StepParts.AttackParts);
            var all = OpenField.Concat(BossRooms).ToList();
            T.Equal(all.Count, all.Distinct().Count(), "each name once");
            foreach (string step in OpenField) T.Check(StepParts.OfAttack(step) is 1 or 3, step + " is in the open field");
            foreach (string step in BossRooms) T.Check(StepParts.OfAttack(step) is 2 or 4, step + " is in a boss's room");
            var sizes = Enumerable.Range(1, StepParts.AttackParts).Select(p => all.Count(step => StepParts.OfAttack(step) == p)).ToList();
            T.Equal(all.Count, sizes.Sum(), "none in a part that there is not");
            T.Check(sizes.Min() >= 25, "about as many in each: " + string.Join(", ", sizes));
            // The rooms: all steps of one boss together, as a part that has left one out begins with a new boss (AttackMeetsProof.MeetBoss).
            foreach (var boss in BossRooms.GroupBy(step => step.Split('-')[0])) T.Equal(1, boss.Select(StepParts.OfAttack).Distinct().Count(), boss.Key);
            // And each of them is still written down. Some names are put together, so their beginning is looked for.
            string? code = Code("AttackMeetsProof.cs");
            if (code == null) return;
            code += Code("AttackMeetsAims.cs") + Code("AttackMeetsBarrier.cs") + Code("AttackMeetsPartner.cs") + Code("AttackMeetsStops.cs");
            foreach (string step in all) T.Check(code.Contains("\"" + step + "\"") || code.Contains("\"" + step.Split('-')[0]) || code.Contains($"Minion = typeof({step.Split('-')[0]})"), step + " is gone from the table");
        }

        private static List<HelpersPlan.Row> HelpersTable(int guests)
        {
            var arcana = Helpers.Where(n => n.StartsWith("helper-") && n.EndsWith("-host") && !n.Contains("Item")).Select(n => n.Split('-')[1]).ToList();
            var relics = Helpers.Where(n => n.StartsWith("helper-") && n.EndsWith("Item-host")).Select(n => n.Split('-')[1]).ToList();
            var setDowns = Helpers.Where(n => n.StartsWith("set-down-") && n.EndsWith("-versus")).Select(n => n.Split('-')[2]).ToList();
            return HelpersPlan.Rows(guests == 1 ? arcana : new List<string> { "SummonIceSeekers", "UseChaosMinion" }, relics, setDowns, guests, NameOf);
        }

        [Test]
        private static void EveryStepThatHelpersHadIsInOnePart()
        {
            HasItsScenarios("HelpersProof.cs", "helpers", HelpersPlan.Parts);
            var all = HelpersTable(1);
            T.Equal(string.Join(" ", Helpers), string.Join(" ", all.Select(r => r.Name)), "the same steps in the same order");
            var parts = Enumerable.Range(1, HelpersPlan.Parts).Select(p => HelpersPlan.Of(all, p, 1)).ToList();
            Same(Helpers, parts.SelectMany(p => p).Select(r => r.Name), "in the parts");
            var sec = parts.Select(p => p.Sum(r => r.Sec)).ToList();
            // Five minutes, as docs/WORKING-METHOD.md says. It was 260 s: with the late words and the wind minion that is cut short all four hold 1042 s, so no split could keep that.
            T.Check(sec.Max() <= 300 && sec.Max() - sec.Min() <= 25, "about as long as each other: " + string.Join(", ", sec));
            foreach (var part in parts) T.Check(part.All(r => r.Kind != HelpersPlan.Floor) || part.Last().Kind == HelpersPlan.Floor, "the step that leaves the room is the last");
            T.Check(all.Any(r => r.Id == HelpersPlan.EarthMinion), "earth-minion-above-ground has its minion");
            // A new one at the end moves no other one, and is in a part by itself.
            all.Add(new HelpersPlan.Row { Name = "new", Sec = 5 });
            var after = Enumerable.Range(1, HelpersPlan.Parts).Select(p => HelpersPlan.Of(all, p, 1).Select(r => r.Name).ToList()).ToList();
            Same(Helpers.Concat(new[] { "new" }), after.SelectMany(p => p), "with a new one");
            for (int p = 0; p < parts.Count; p++) T.Equal(string.Join(" ", parts[p].Select(r => r.Name)), string.Join(" ", after[p].Where(n => n != "new")), "part " + (p + 1));
        }

        [Test]
        private static void WithFourWizardsOnePartOfHelpersPlaysTheWholeShortTable()
        {
            var all = HelpersTable(3);
            T.Equal(string.Join(" ", all.Select(r => r.Name)), string.Join(" ", HelpersPlan.Of(all, 1, 3).Select(r => r.Name)), "all of it");
            T.Equal("helper-SummonIceSeekers-guest3 helper-UseChaosMinion-guest3 helper-AirChargeFamiliarItem-guest3 last-enemy-AirChargeFamiliarItem-guest3 shots-UseChaosMinion-guest shots-UseChaosWard-guest "
                + "shots-UseWindFalcon-guest strong-UseFlameSeekers-guest strong-SummonIceSeekers-guest last-UseFireMinion-guest last-UseLightningMinion-guest last-UseWaterMinion-guest familiars-next-floor",
                string.Join(" ", all.Select(r => r.Name)), "as before");
            if (SuiteTests.Root() is not string root) return;
            var four = File.ReadLines(Path.Combine(root, "scripts", "suites", "sweep.txt")).Where(l => Regex.IsMatch(l, @"^helpers-\d+\s+4\s")).Select(l => l.Split(' ')[0]);
            T.Equal("helpers-1", string.Join(" ", four), "once in the suite");
        }

        // tools/PatchCheck/Aiming.cs asks that every such attack is in AimsAnew.
        [Test]
        private static void EveryAttackThatWaitsForTheWordHasAStepWithALateOne()
        {
            string? proof = Code("AttackMeetsProof.cs");
            if (proof == null) { T.Skip("needs the repository"); return; }
            string aims = File.ReadAllText(Path.Combine(SuiteTests.Root()!, "WolMultiplayer", "AimsAnew.cs"));
            var waits = Regex.Matches(Regex.Match(aims, @"States =\s*\{(.*?)\};", RegexOptions.Singleline).Groups[1].Value, @"typeof\(([\w.]+)\)").Select(m => m.Groups[1].Value).ToList();
            var late = Regex.Matches(proof, @"new BossAim \{[^}]*State = typeof\(([\w.]+)\)[^}]*WordLate = true").Select(m => m.Groups[1].Value).ToList();
            T.Check(waits.Count >= 6, "found: " + waits.Count);
            T.Equal("", string.Join(" ", waits.Except(late)), "without a step");
            T.Check(proof.Contains("NoWord = true"), "one where the word never comes");
        }

        // slam-lands put a wizard 2.5 units aside, and all that the cast left on its way was told: 166 rows in a run whose steps were all good (2026-12-30_07-28-02).
        [Test]
        private static void AShoveStaysWithinWhatTheComparisonLetsPass()
        {
            if (SuiteTests.Root() is not string root) return;
            double Number(string text, string pattern) => double.Parse(Regex.Match(text, pattern).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            string rules = File.ReadAllText(Path.Combine(root, "tools", "SyncCompare", "rules.default.json"));
            double passes = new[] { "atk", "cos", "snd" }.Min(kind => Number(rules, "\"" + kind + "\":[^\r\n]*?\"distance\": ([0-9.]+)"));
            string slams = Code("SlamLandsProof.cs")!;
            foreach (var (shove, off) in new[]
            {
                (Number(slams, @"PushedBy = ([0-9.]+)f"), Number(slams, @"SamePlace = ([0-9.]+)f")),
                (Number(Code("AttackMeetsProof.cs")!, @"PutAside = ([0-9.]+)f"), Number(Code("AttackMeetsProof.cs")!, @"BackWithin = ([0-9.]+)f")),
            })
                T.Check(shove <= passes - 0.1 && shove >= 2 * off, $"a shove of {shove} units: the comparison lets {passes} pass, and the step must still tell a landing that is {off} off");
        }

        [Test]
        private static void EveryStepThatReboundHadIsInOnePart()
        {
            HasItsScenarios("ReboundProof.cs", "rebound", ReboundPlan.Parts);
            string? code = Code("ReboundProof.cs");
            if (code == null) return;
            // The table of the scenario itself, so that a new arcana is counted too.
            var arcana = Regex.Matches(code, @"^\s+new Arcana \{ Id = ""(\w+)"", (.*)\},", RegexOptions.Multiline).Select(m => new ReboundPlan.Arcana
            {
                Id = m.Groups[1].Value, Chain = m.Groups[2].Value.Contains("Chain = true"), Immune = m.Groups[2].Value.Contains("Immune = true"),
                Circles = m.Groups[2].Value.Contains("typeof(VoltSplinterProjectile)"), OnlyOver = m.Groups[2].Value.Contains("typeof(ThunderOrbProjectile)"), Short = m.Groups[2].Value.Contains("typeof(ShockDart)"),
            }).ToList();
            var all = ReboundPlan.Rows(arcana, NameOf);
            T.Equal(string.Join(" ", Rebound), string.Join(" ", all.Select(r => r.Name).Where(Rebound.Contains)), "the same steps in the same order");
            var parts = Enumerable.Range(1, ReboundPlan.Parts).Select(p => ReboundPlan.Of(all, p)).ToList();
            Same(all.Select(r => r.Name), parts.SelectMany(p => p).Select(r => r.Name), "in the parts, a new one too"); // it needs no line here
            var sizes = parts.Select(p => p.Count).ToList();
            T.Check(sizes.Max() - sizes.Min() <= 18, "about as many in each: " + string.Join(", ", sizes));
            foreach (var part in parts) // passed-again judges more than one step of word-passed only
                T.Check(part.Count(r => r.Who == ReboundPlan.WordPassed) != 1, "one step of word-passed alone would not be judged by passed-again");
        }

        // What the parts are made of is what the scenarios play: nothing beside the table, and a row that was not played fails.
        [Test]
        private static void HelpersAndReboundPlayNothingBesideTheirTables()
        {
            foreach (string file in new[] { "HelpersProof.cs", "ReboundProof.cs" })
            {
                string? code = Code(file);
                if (code == null) { T.Skip("needs the repository"); return; }
                string play = Regex.Match(code, @"IEnumerator Play\(\)\s+\{(.*?)\n        \}", RegexOptions.Singleline).Groups[1].Value;
                T.Equal(1, Regex.Matches(play, @"foreach \(var row in Test\.OnlySome \? all : \w+Plan\.Of\(all, _part").Count, file + ": the rows of its part");
                T.Check(play.Contains("\"was not played\""), file + ": a row that was not played fails");
                string outside = play.Remove(play.IndexOf("foreach (var row in Test.OnlySome", StringComparison.Ordinal));
                T.Equal("Load,Until", string.Join(",", Regex.Matches(outside, @"yield return (\w+)\(").Select(m => m.Groups[1].Value)), file + ": before them");
            }
        }
    }
}
