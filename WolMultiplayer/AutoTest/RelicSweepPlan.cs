#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WolMultiplayer.AutoTest
{
    // relics-1 ... relics-16 and relics-duel-1 ... -16: which relic is tried when, what may differ and who is to blame. Without
    // the game, so that the unit tests can check it. RelicSweepProof does the rest.
    internal static class RelicSweepPlan
    {
        internal const int Parts = 16;

        /// <summary>
        /// The relic with which a wizard has this one, "" if it has not: itself, the group that it went into (two that raise the chance of
        /// a status become one), or the relic that it and the rest of a recipe became.
        /// </summary>
        /// <param name="carried">What the wizard carries.</param>
        /// <param name="inGroup">The relics inside one that is a group, else none.</param>
        /// <param name="recipes">The relics that become another one, by that one.</param>
        internal static string CarriedAs(string relic, IEnumerable<string> carried, Func<string, IEnumerable<string>> inGroup,
            IEnumerable<KeyValuePair<string, string[]>> recipes)
        {
            var all = carried.ToList();
            if (all.Contains(relic)) return relic;
            string? group = all.FirstOrDefault(r => inGroup(r).Contains(relic));
            if (group != null) return group;
            return recipes.Where(r => r.Value.Contains(relic) && r.Key != relic).Select(r => r.Key).FirstOrDefault(all.Contains) ?? "";
        }

        // What a relic keeps to one screen by design. Section: see WizardLook.
        internal static readonly string[][] ByDesign =
        {
            new[] { "BuyWithPlat", "platinum", "platinum belongs to each player: only the buyer pays, on the own screen" },
        };

        // What the game itself does not give back when the relic is gone: id, section, reason.
        internal static readonly string[][] Stays =
        {
            new[] { "RandomSkillAfterUse", "arcana", "it has swapped an arcana for good" },
            new[] { "LoseArcanaRelicOnHurtChance", "arcana", "it has taken an arcana for good" },
            new[] { "ResurrectArcanaLoss", "arcana", "it pays for the new life with arcana" },
        };

        // Objects a relic remembers that are not kept around the wizard: id, field, reason.
        internal static readonly string[][] NotAround =
        {
            new[] { "StoreRestock", "currentSI", "the shelf that it filled last, which it never looks at again. Only the host buys, so only its relic has one. "
                + "What players see, the new relic on the shelf, comes with StoreStock and is compared in store-stock" },
        };

        internal static bool IsAround(string relic, string field) => !NotAround.Any(n => n[0] == relic && n[1] == field);

        // Relics that cannot be given to a wizard: id, reason. Everything the game knows can be picked up.
        internal static readonly string[][] NotUsable = { };

        // Relics that nobody carries in a duel after a boss: id, reason.
        internal static readonly string[][] NoDuel =
        {
            new[] { "BuffWithFriendship", "the game holds no duel while somebody carries it" },
        };

        // These act only on a blow that kills.
        internal static readonly string[] Lethal = { "ResurrectRing", "ResurrectArcanaLoss", "DeathProofCrown", "IgnoreDeathChance" };

        // With one of these a wizard rightly survives three deadly critical blows. One takes a tenth of its health at most, 99 whatever the blow (for both
        // wizards, whoever carries it), and nothing if it is critical.
        internal const string TenthRelic = "CapDamageItem", FlatRelic = "FlatDamage", NoCriticalRelic = "EvadeCrit";

        internal static int? DeadlyBlowTakes(string strikers, string own, int maxHealth) =>
            own == NoCriticalRelic ? 0 : own == TenthRelic ? maxHealth / 10 : own == FlatRelic || strikers == FlatRelic ? 99 : (int?)null;

        // These act only when the party cannot pay.
        internal static readonly string[] ShortOfGold = { "BuyWithHP", "BuyWithPlat" };

        // These strike by chance at an enemy near by: the programme waits for one strike. The burst needs an enemy that begins to burn,
        // the charm and the pillars one that hurts the wizard.
        internal const string BurstRelic = "AoEStatusEffects", CharmRelic = "MindControlOnHurt", PillarRelic = "RootShield";
        internal static readonly string[] StrikesNearby = { "FrostAura", "LightningAura", "PoisonAura", "WindAuraItem", "AuraGroupItem", BurstRelic, CharmRelic, PillarRelic };

        // These change a number that none of the starting arcana has. Whoever tries one, in co-op, also carries an arcana that has it:
        // relic, slot, arcana, the number. The basic is cast with the others; in the fifth slot it is only carried, or its
        // minion would fight in the rest of the programme.
        internal static readonly string[][] NeedsArcana =
        {
            new[] { "BasicChargeTimeUp", "0", "UseEarthAxeBasic", "Player+NegMeleeState.chargeTimeStat" },
            new[] { "ReduceBasicChargeTime", "0", "UseEarthAxeBasic", "Player+NegMeleeState.chargeTimeStat" },
            new[] { "SummonHealthItem", "4", "UseWindMinion", "Player+UseBaseMinion.maxSummonStat" },
        };

        internal const int GuardedTimes = 5;    // LimitedGuard.guardCount at the start
        internal const float GuardedSec = 2.2f; // its activeStopwatch, 2 s, and some frames

        /// <summary>The order that gives each wizard the arcana for its relic, "" if neither needs one.</summary>
        internal static string ArcanaOrder(string[] relics)
        {
            string gifts = string.Join("", relics.SelectMany((relic, slot) =>
                NeedsArcana.Where(n => n[0] == relic).Select(n => $" {slot} {n[1]} {n[2]}")).ToArray());
            return gifts.Length > 0 ? "arcana" + gifts : "";
        }

        /// <summary>The number of this relic that is not among those which just changed alike on both screens, else null.</summary>
        internal static string? NumberMissing(string relic, ICollection<string> changed) =>
            NeedsArcana.Where(n => n[0] == relic && !changed.Contains(n[3])).Select(n => n[3]).FirstOrDefault();

        // These act only while all seven arcana of their wizard, the spare one too, are of one element: relic, element. With the arcana of the
        // start they do nothing, and that was alike on both screens. In co-op whoever tries one gets three hands of seven, one after the
        // other (RelicSweepProof.Hands): all of the element; one slot of another; and that one swapped with the spare one, which a player does in
        // the equip menu and which must not count as seven.
        internal static readonly string[][] NeedsHand =
        {
            new[] { "SevenFlushFire", "Fire" }, new[] { "SevenFlushWater", "Water" }, new[] { "SevenFlushAir", "Air" },
            new[] { "SevenFlushLightning", "Lightning" }, new[] { "SevenFlushEarth", "Earth" }, new[] { "PlayerWin", "Chaos" },
        };
        /// <summary>What both wizards have in relics-* otherwise. coverage/relic-kinds.tsv counts on it, and RelicSweepProof looks.</summary>
        internal static readonly string[] StartHand = { "WindSlashBasic", "Dash", "ShootFireArc", "ShootFireball" };
        internal const string FullHand = "full", SixHand = "six", SwappedHand = "swapped", OwnHand = "back";
        internal const int HandSize = 7;

        internal static string? ElementFor(string relic) => NeedsHand.Where(n => n[0] == relic).Select(n => n[1]).FirstOrDefault();

        /// <summary>One of the hands, the six slots and the spare one. Null if the game has too few arcana for it.</summary>
        /// <param name="basics">Those of the element for the first slot; <paramref name="dashes"/> for the second, <paramref name="rest"/> for the others.</param>
        /// <param name="foreign">One of another element, neither basic nor dash.</param>
        internal static string[]? Hand(string hand, IList<string> basics, IList<string> dashes, IList<string> rest, string foreign)
        {
            if (basics.Count == 0 || dashes.Count == 0 || rest.Count < HandSize - 2) return null;
            var all = new[] { basics[0], dashes[0] }.Concat(rest.Take(HandSize - 2)).ToArray();
            const int slot = HandSize - 2, spare = HandSize - 1;
            if (hand == SixHand) all[slot] = foreign;
            else if (hand == SwappedHand)
            {
                all[slot] = all[spare];
                all[spare] = foreign;
            }
            return all;
        }

        // These act when a floor is loaded: relics-floors-1 and -2. Six at a time; no two in a batch exclude each other.
        internal static readonly string[][] LoadBatches =
        {
            new[] { "BankLoan", "DamageOnStageLoad", "PlateEnemyPreventSkills", "StageMap", "NoRandomPits", "PotionPack" },
            new[] { "CurseEveryFloor", "DamageUpVsBoss", "ODIncreaseOnUse", "EnemyCountUp", "DoctorVial", "ExitRoomLocatorItem" },
            new[] { "DamageUpWithMapReveal", "EmpowerArcanaOnStageLoad", "LeatherEnemyPreventSkills", "ItemStoreLocatorItem", "RandomRelicChest" },
            new[] { "DeathProofCrown", "FullHPOnStartNoHeals", "RandomElementalEnemies", "SkillStoreLocatorItem", "PortableTreasure" },
            new[] { "HealOnStartZeroGold", "SignatureOnStageLoad", "ClothEnemyPreventSkills", "RandomExplosiveBarrels", "RandomArcanaChest", "PerfectRoomLocatorItem" },
            new[] { "HealWithMapReveal", "HealthToGold", "FreePurchaseChance", "MiscRoomLocatorItem", "StoreRestock" },
        };

        // What has to happen to the wizard before a relic does anything. Read from the events that each relic listens to and from what it asks there
        // (28 December). The host counts them in every step in co-op (RelicSweepProof.Watch); a step whose moment never came fails.
        // Every relic of the game is here or in Elsewhere. RelicSweepTests compares both with coverage/relics.txt, and PatchCheck that file with the game.
        internal const string Kill = "kill", Streak = "kill unhurt", PitKill = "kill in a pit", SummonKill = "kill by a minion", Crit = "critical hit",
            Hurt = "hurt", Bought = "purchase", Healed = "heal", Cast = "cast", Number = "change of a number", Grouped = "group of its parts", Load = "load of a floor", Swap = "other arcana",
            Appears = "enemy that appears", Shot = "shot of its own", EnemyShot = "shot of an enemy", PutOut = "shot put out", Strike = "strike at an enemy near by", Held = "blow at a burning enemy",
            FirstBlow = "blow at an enemy", Low = "low health", Gold = "gold", Platinum = "platinum", Fellow = "relic beside it", Overdrive = "overdrive", TimedOut = "overdrive that runs out",
            FromBasic = "arcana out of a basic one", ToDash = "dash out of an arcana", Burned = "blow that burns, freezes and so on", CritAt = "critical blow at the wizard", Parry = "parry",
            Evade = "evaded blow", DashEvade = "blow evaded in a dash", Deadly = "deadly blow";
        internal static readonly string[][] Needs =
        {
            new[] { Kill, "DamageUpWithKills", "ExplosionOnKill", "ExplosionOnKillChance", "FreeDashChargesOnKillChance", "FreezeOnKillChance", "HalfGlass", "HalfHammer",
                "KillsLowerCDs", "VampireSet", "Vampiricism" },
            new[] { Streak, "GoldOnKillStreak" }, new[] { PitKill, "HealWithPitKill" }, new[] { SummonKill, "SummonVampiricItem" },
            new[] { Crit, "HealOnCrit", "SuperCritChance", "VampireSet" },
            new[] { Hurt, "ArmorUpLoseGoldOnHit", "DamageUpWhenHurt", "DefenseUpOnTakeDamage", "DestroyEnemyProjectilesOnHit", "ElementalResistanceUpOnHurt", "EvadeUpOnHurt",
                "EarthArcanaCountItem", "GoldOnTakeDamage", "InvulnerableOnMultiHurt", "LimitedGuard", "LoseArcanaRelicOnHurtChance", "MaxHealthUpOnTakeDamage", "MaxHealthUpRegen",
                "MindControlOnHurt", "OverdriveDefense", "OverdriveOnTakeDamage", "OverdriveUpEmptyOnHurt", "PaperDefense", "RetributionHeal", "RootShield",
                "SequenceDefense", "ShockShield", "StunShield" },
            new[] { Bought, "BuyWithHP", "BuyWithPlat", "FreePurchaseChance", "StoreRestock",
                "ArmorUpStorePriceUp", "ArmorUpWithInventoryCount", "DamageUpStorePriceUp", "DamageUpWithInventoryCount", "RelicDiscount", "ReplaceNonCursedRelics" },
            new[] { Healed, "HealOverdriveItem", "MaxHealthUpOnHeal", "OverhealGrantsShield" },
            new[] { Cast, "AltElementLowersCD", "DamageUpSkillsCostGold", "IgnoreHurtDuringCast", "IncreaseWaveSize", "MagicianHat", "MagicianSet",
                "MoveSpeedUpPerCD", "ODIncreaseOnUse", "OnBasicAirTwisterItem", "OnBasicEarthDrillItem", "OnBasicFireArcItem", "OnBasicLightningStrikeItem",
                "OnBasicWaterShotItem", "RandomSkillAfterUse", "VampireSoul" },
            new[] { Number, "AirChargeFamiliarItem", "AirDamageUp", "AirResistanceUp", "ArcanaBalancer", "ArmorUp", "ArmorUpDamageDown", "AttackSpeedItem", "AutoBasicCombo",
                "BasicChargeTimeUp", "BasicDamageUpOtherDamageDown", "BlackWolfCoat", "BurnChanceUp", "BurnLevelUp", "CapDamageItem", "CritChanceDownDamageUp",
                "CritChanceUp", "CritDamageUp", "CritDamageUpDamageDown", "CritHealChanceUp", "CritHealChanceUpLow", "DamageUp", "DamageUpAtMaxHealth",
                "DamageUpClearInventory", "DamageUpNoOverdrive", "DoctorHpDamage", "DoctorPlacebo", "DoctorPrescription", "DoubleToil", "DoubleTrouble",
                "EarthChargeFamiliarItem", "EarthDamageUp", "EarthResistanceUp", "EvadeUp", "EvadeUpCritDown", "EvadeUpEnemyDamageUp", "ExtraSkillCharge",
                "FireAura", "FireChargeFamiliarItem", "FireDamageUp", "FireResistanceUp", "FireStanza", "FreezeChanceUp", "FrostFlameStanza", "GlassCannon",
                "GoldUp", "GradBouquet", "GradCap", "GradSet", "HealDropBoostItem", "HealthUp", "HorseMaskItem", "IceStanza", "IgnoreDashSlide", "IgnorePits",
                "KnockbackUp", "LightningChargeFamiliarItem", "LightningDamageUp", "LightningResistanceUp", "MagicianWand", "MaxHPDownDamageUpPercent",
                "MoveSpeedUp", "MovementSkillDamageUp", "OverdriveBuildDecayDown", "OverdriveDurationUp", "OverdriveGainUp", "PlayerEnemyCritChanceUp",
                "PoisonChanceUp", "PoisonLevelUp", "PreventHealDecrease", "RainbowTrail", "ReduceCDReduceDamage", "ReduceCooldown", "ShockChanceUp", "ShockLevelUp",
                "SlowChanceUp", "SpeedBoostOnSurvivalClear", "StatueCamo", "SummonCDItem", "SummonCountItem", "SummonDamageDurationUpCooldownUp", "SummonDamageItem",
                "SummonDurationItem", "SummonHealthItem", "TozysPocketWatch", "UnicornMask", "WaterChargeFamiliarItem", "WaterDamageUp", "WaterResistanceUp" },
            new[] { Grouped, "ArcanaCountGroupItem", "ChargeFamiliarGroupItem", "DiscountGroupItem", "GoldGroupItem", "OnBasicUseGroupItem", "ResistanceUpGroupItem",
                "RoomLocatorGroupItem", "StatusChanceUpGroupItem", "SummonGroupItem", "WithCursedRelicsGroupItem" },
            new[] { Load, "BankLoan", "ClothEnemyPreventSkills", "CurseEveryFloor", "DamageOnStageLoad", "DamageUpVsBoss", "DamageUpWithMapReveal", "DoctorVial",
                "EmpowerArcanaOnStageLoad", "EnemyCountUp", "ExitRoomLocatorItem", "FullHPOnStartNoHeals", "HealOnStartZeroGold", "HealWithMapReveal",
                "HealthToGold", "ItemStoreLocatorItem", "LeatherEnemyPreventSkills", "MiscRoomLocatorItem", "NoRandomPits", "PerfectRoomLocatorItem",
                "PlateEnemyPreventSkills", "PortableTreasure", "PotionPack", "RandomArcanaChest", "RandomElementalEnemies", "RandomExplosiveBarrels",
                "RandomRelicChest", "SignatureOnStageLoad", "SkillStoreLocatorItem", "StageMap" },
            new[] { Cast, "AirArcanaCountItem", "DamageUpWithDash", "ExtraBasicCombo", "FireArcanaCountItem", "KeepSigOnDash", "LightningArcanaCountItem",
                "MeleeBasicNegatesProjectiles", "OutOfCombatCrit", "ResetCDChance", "WaterArcanaCountItem" },
            new[] { Swap, "DamageUpWithDiffElement", "DamageUpWithSameElement", "ElementalResistanceWithArcana", "EmpowerAllArcanaAtMaxHealth", "EmpowerBasicItem",
                "EmpoweredDamageUp", "EnhanceDash", "HealthUpWithEmpowered", "HealthUpWithMoveArcana", "LaserSightItem", "MeleeCritChanceUp",
                "PlayerWin", "ProjDamageUpMeleeDamageDown", "ProjectileDamageUp", "ReduceBasicChargeTime", "SevenFlushAir", "SevenFlushEarth", "SevenFlushFire",
                "SevenFlushLightning", "SevenFlushWater", "WanderersDoll", "WanderersFigurine", "WanderersSet" },
            new[] { Appears, "DamageUpNoEnemyKnockback", "EnemyHPBars", "EnemyHealthDownEnemyDamageUp", "EnemyHealthDownPlayerHealthDown", "EnemyPlayerMoveSpeedUp", "FlatDamage",
                "OneHPOneDamage", "ReduceCDPlayerEnemy" },
            new[] { Shot, "AlwaysWinProjectiles" },
            new[] { EnemyShot, "SlowEnemyProjectiles" },
            new[] { PutOut, "BuffOnProjectileNegate", "ProjectileNegateShield", "ReflectProjectileShield" },
            new[] { Strike, "AoEStatusEffects", "AuraGroupItem", "FrostAura", "LightningAura", "PoisonAura", "WindAuraItem" },
            new[] { Held, "DamageUpWithCC" },
            new[] { FirstBlow, "DoubleAttackChance", "FirstHitDamageUp" },
            new[] { Low, "ArmorUpAtLowHealth", "CritUpAtLowHealth", "DamageUpAtLowHealth", "EvadeUpAtLowHealth", "FreeCooldownsAtLowHealth", "MaxHPDownRegenAtLowHP",
                "OverdriveMaxAtLowHealth" },
            new[] { Gold, "ArmorUpWithGold", "DamageUpWithGold" },
            new[] { Platinum, "ArmorUpWithPlatCount", "DamageUpWithPlatCount", "HealOnPlatPickup", "NoPlatinumAllGold", "NoPlatinumDamageUp" },
            new[] { Fellow, "ArmorHPUpWithCursedRelics", "BuffWithFriendship", "CursedSeal", "DamageCritUpWithCursedRelics", "HealthUpWithDefRelics", "ReduceCDWithCursedRelics" },
            new[] { Overdrive, "BuffWithOverdrive", "OverdriveDoubler", "OverdriveToHealth", "OverdriveToResetCDs", "WaveDamageUp" },
            new[] { TimedOut, "ShieldWithOverdriveTimeOut" },
            new[] { FromBasic, "BasicCancelIncreasesCrit" },
            new[] { ToDash, "DashCancelLowersCD" },
            new[] { Burned, "BurnImmune", "BurstOnDotItem", "FreezeImmune", "ImmuneGroupItem", "PlayerEnemyStatusImmune", "PoisonImmune", "ShockImmune", "SlowImmune" },
            new[] { CritAt, "EvadeCrit" },
            new[] { Parry, "ParryHeal", "ParrySet", "ParrySidestep", "ParryStun", "ParryTrio" },
            new[] { Evade, "CritAfterEvade" },
            new[] { DashEvade, "DashInvulnerability" },
            new[] { Deadly, "DeathProofCrown", "IgnoreDeathChance", "ResurrectArcanaLoss", "ResurrectRing" },
        };

        // Whose moment only another scenario brings about, or nobody: relic, scenario, what happens there. In relics-* only the pickup, the numbers and the removal
        // of these are compared, and their line says so.
        internal static readonly string[][] Elsewhere =
        {
            new[] { "RandomDisasters", "relic-chance", "the host lets it strike" }, new[] { "PlatFinderItem", "relic-chance", "it shows a part of the map" },
            new[] { "TokenDoctor", "room-npcs", "the doctor takes it" }, new[] { "TokenBanker", "room-npcs", "the banker takes it" },
            new[] { "TokenTailor", "room-npcs", "the tailor takes it" }, new[] { "TokenCollector", "room-npcs", "the collector takes it" },
            new[] { "DoctorDiscount", "room-npcs", "the doctor asks less" }, new[] { "SpellDiscount", "room-npcs", "as a part of the group of discounts" },
            new[] { "TokenCursed", "floor-places", "the cursed merchant takes it" }, new[] { "TokenPinata", "floor-places", "the pinata takes it" },
            new[] { "TokenShuffler", "journey", "the card shuffler takes it" },
            new[] { "HealRestock", "store-stock", "a potion is bought and a new one stands there" },
            new[] { "DamageUpWithBossPerfect", "boss-sync", "a boss is beaten without a hit" }, new[] { "GoldOnBossKillWithWeakness", "boss-sync", "a boss falls to the element he is weak to" },
            new[] { "BaseJumpSkillDamageUp", "relic-kinds-1", "a jump lands while its bonus lasts" }, new[] { "IncreaseBuffDuration", "relic-kinds-1", "a buff runs out" },
            new[] { "PlayerStart", "", "the relic of the start does nothing" },
        };

        // These count their fellows: relic, the one given with it, and to whom (own or other).
        internal const string Own = "own", Other = "other";
        internal static readonly string[][] Fellows =
        {
            new[] { "ArmorHPUpWithCursedRelics", "CritDamageUpDamageDown", Own }, new[] { "DamageCritUpWithCursedRelics", "CritDamageUpDamageDown", Own },
            new[] { "ReduceCDWithCursedRelics", "CritDamageUpDamageDown", Own }, new[] { "CursedSeal", "CritDamageUpDamageDown", Own },
            new[] { "HealthUpWithDefRelics", "ArmorUp", Own }, new[] { "BuffWithFriendship", "BuffWithFriendship", Other },
        };

        // The kinds of harm that a blow can leave, and the relic that keeps each away. PlayerEnemyStatusImmune keeps all away.
        internal const string AllImmune = "PlayerEnemyStatusImmune";
        internal static readonly string[][] Harms =
        {
            new[] { "burn", "BurnImmune" }, new[] { "freeze", "FreezeImmune" }, new[] { "poison", "PoisonImmune" }, new[] { "shock", "ShockImmune" }, new[] { "slow", "SlowImmune" },
        };

        /// <summary>What relics-* cannot bring about for this relic, "" if nothing: for its line.</summary>
        internal static string NotHere(string relic) =>
            Elsewhere.Where(e => e[0] == relic).Select(e => e[1] == "" ? e[2] : $"{e[2]} in {e[1]}, not here").FirstOrDefault()
            ?? (NeededBy(relic).Contains(Load) ? "its floor is loaded in relics-floors, not here" : "");

        /// <summary>The moments that a step of relics-* has to bring about.</summary>
        internal static List<string> NeededHere(string relic) => NeededBy(relic).Where(moment => moment != Load).ToList();

        // Relics that heal as a floor is loaded. relics-floors loaded it with full health until 28 December, so nobody saw a heal.
        internal static readonly string[] HealsOnLoad = { "FullHPOnStartNoHeals", "HealOnStartZeroGold", "DoctorVial" };

        internal const int StreakKills = 5;
        internal const string MinionArcana = "UseWindMinion"; // whose kills count as a minion's

        internal static List<string> NeededBy(string relic) => Needs.Where(n => n.Skip(1).Contains(relic)).Select(n => n[0]).ToList();

        internal static IEnumerable<string> NamedByHand() => ByDesign.Concat(Stays).Concat(NotAround).Concat(NotUsable).Concat(NoDuel).Select(e => e[0])
            .Concat(Lethal).Concat(ShortOfGold).Concat(new[] { TenthRelic, FlatRelic, NoCriticalRelic }).Concat(StrikesNearby).Concat(LoadBatches.SelectMany(b => b))
            .Concat(NeedsArcana.Select(n => n[0])).Concat(NeedsHand.Select(n => n[0])).Concat(Needs.SelectMany(n => n.Skip(1))).Concat(Elsewhere.Select(e => e[0])).Concat(Fellows.Select(f => f[1])).Distinct();

        internal static string? ReasonOf(string[][] list, string relic, string section)
        {
            foreach (string[] entry in list)
                if (entry[0] == relic && entry[1] == section) return entry[2];
            return null;
        }

        /// <summary>The relics of one part, 1 to Parts. All parts together are the whole list.</summary>
        internal static List<string> Part(IEnumerable<string> all, int part) =>
            all.Where(id => !NotUsable.Any(n => n[0] == id)).OrderBy(id => id, StringComparer.Ordinal)
                .Where((id, i) => i % Parts == part - 1).ToList();

        /// <summary>The same parts for the duel.</summary>
        internal static List<string> DuelPart(IEnumerable<string> all, int part) =>
            Part(all.Where(id => !NoDuel.Any(n => n[0] == id)), part);

        /// <summary>The host's wizard gets relics[step], the guest's relics[Partner(step)]: each relic once each.</summary>
        internal static int Partner(int step, int count) => (step + count / 2) % count;
    }

    // What a screen shows, as lines of "section|text". Sections of one wizard begin with "P0." or "P1.".
    internal static class RelicLook
    {
        /// <summary>What is new since then (+) and what is gone (-), by section.</summary>
        internal static SortedDictionary<string, string> Change(string before, string now)
        {
            var old = Lines(before);
            var current = Lines(now);
            var change = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in current.Except(old).Select(l => "+" + l).Concat(old.Except(current).Select(l => "-" + l))
                         .OrderBy(l => l.Substring(1), StringComparer.Ordinal))
            {
                int bar = line.IndexOf('|');
                string section = line.Substring(1, bar - 1), text = line[0] + line.Substring(bar + 1);
                change[section] = change.TryGetValue(section, out string? sofar) ? sofar + ", " + text : text;
            }
            // Each player has an own purse, filled differently on purpose. What has to agree is by how much it changed.
            if (change.ContainsKey("platinum")) change["platinum"] = "by " + (Purse(current) - Purse(old)).ToString("+0;-0;0");
            return change;
        }

        private static int Purse(List<string> lines)
        {
            const string start = "platinum|platinum ";
            string? line = lines.FirstOrDefault(l => l.StartsWith(start));
            return line != null && int.TryParse(line.Substring(start.Length), out int balance) ? balance : 0;
        }

        /// <summary>Where the two screens changed differently: section and what each shows.</summary>
        internal static SortedDictionary<string, string> Differences(SortedDictionary<string, string> host, SortedDictionary<string, string> guest)
        {
            var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string section in host.Keys.Union(guest.Keys))
            {
                host.TryGetValue(section, out string? a);
                guest.TryGetValue(section, out string? b);
                if (a != b) found[section] = $"host {a ?? "no change"}; guest {b ?? "no change"}";
            }
            return found;
        }

        private static readonly Regex Field = new Regex(@"(?:^|, )[+-]([A-Z][\w+]*\.\w+):");

        /// <summary>The numbers and switches of the game ("LootManager.itemDropModifier") that changed, and the same way on both screens.</summary>
        internal static IEnumerable<string> Fields(SortedDictionary<string, string> host, SortedDictionary<string, string> guest) =>
            host.Where(h => guest.TryGetValue(h.Key, out string? there) && there == h.Value)
                .SelectMany(h => Field.Matches(h.Value).Cast<Match>().Select(m => m.Groups[1].Value)).Distinct();

        /// <summary>0 or 1 for a section of one wizard, -1 for one they share.</summary>
        internal static int SlotOf(string section) => section.StartsWith("P0.") ? 0 : section.StartsWith("P1.") ? 1 : -1;

        internal static string NameOf(string section) => SlotOf(section) < 0 ? section : section.Substring(3);

        private static List<string> Lines(string look) =>
            look.Split('\n').Where(l => l.IndexOf('|') > 0).Distinct().ToList();
    }

    // Collects what went wrong and names the relic. Gold, platinum and the party's modifiers are shared by
    // both wizards. Every relic is tried twice with different partners, so the one that is there
    // both times is to blame.
    internal sealed class RelicVerdicts
    {
        private sealed class Shared
        {
            public string A = "", B = "", Section = "", Text = "";
        }

        private readonly Dictionary<string, List<string>> _problems = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, List<int>> _done = new Dictionary<string, List<int>>();
        private readonly List<Shared> _shared = new List<Shared>();

        internal void Tried(string relic, int slot)
        {
            if (!_done.TryGetValue(relic, out var slots)) _done[relic] = slots = new List<int>();
            if (!slots.Contains(slot)) slots.Add(slot);
        }

        internal void Problem(string relic, string text)
        {
            if (!_problems.TryGetValue(relic, out var list)) _problems[relic] = list = new List<string>();
            if (!list.Contains(text)) list.Add(text);
        }

        internal void SharedProblem(string a, string b, string section, string text) =>
            _shared.Add(new Shared { A = a, B = b, Section = section, Text = text });

        /// <summary>For every relic what is wrong with it, "" if nothing.</summary>
        internal SortedDictionary<string, string> Result(IEnumerable<string> relics, int wizards)
        {
            var all = _problems.ToDictionary(p => p.Key, p => new List<string>(p.Value));
            foreach (var s in _shared)
            {
                bool a = InTwoSteps(s.A, s.Section), b = InTwoSteps(s.B, s.Section);
                if (a || !b) Add(all, s.A, s.Text + (a ? "" : $" (or it was {s.B})"));
                if (b || !a) Add(all, s.B, s.Text + (b ? "" : $" (or it was {s.A})"));
            }
            var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string relic in relics)
            {
                int tried = _done.TryGetValue(relic, out var slots) ? slots.Count : 0;
                if (tried < wizards) Add(all, relic, $"tried on {tried} of {wizards} wizards");
                result[relic] = all.TryGetValue(relic, out var list) ? string.Join(" // ", list.ToArray()) : "";
            }
            return result;
        }

        private bool InTwoSteps(string relic, string section) =>
            _shared.Where(s => s.Section == section && (s.A == relic || s.B == relic))
                .Select(s => s.A == relic ? s.B : s.A).Distinct().Count() > 1;

        private static void Add(Dictionary<string, List<string>> all, string relic, string text)
        {
            if (!all.TryGetValue(relic, out var list)) all[relic] = list = new List<string>();
            if (!list.Contains(text)) list.Add(text);
        }
    }
}
#endif
