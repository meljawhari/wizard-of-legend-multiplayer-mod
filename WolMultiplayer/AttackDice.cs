using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Random = UnityEngine.Random;

namespace WolMultiplayer
{
    // Many attacks roll dice for where, which way or when they strike, on each instance for itself, while
    // only the host decides who is hit. Here those dice depend on what every screen knows: for an enemy its
    // id and the number of the state it is in (StateSeq), for a wizard the slot, the number of the last press
    // of that skill's button and its casts begun since. So every screen shows the attack where the host has it.
    //
    // Like SharedDice this is no shared generator: each part of an attack in the table below gets a seed
    // of its own when it runs, and the game's generator goes on afterwards as if nothing had been rolled.
    // Nothing else can roll in between, and a use that one screen missed changes no other use.
    //
    // The game shuffles orders with a new System.Random each time; while a part runs, that one is seeded too.
    [ModFeature]
    internal static class AttackDice
    {
        // Type: the methods that roll, or create something that rolls later. A method that only rolls for
        // sounds and looks is left out. "~Name" is the coroutine of that name.
        private static readonly string[] Table =
        {
            "AirBoss/AirBossAirRailState: OnEnter GetDashVector ~CreateRailVolley",
            "AirBoss/AirBossWindArrowBallState: CreateWindArrowBall", // rolls nothing: for ArrowBalls
            "AirBoss/AirBossTwisterSlideState: CreateTwister", // for ArcanaMeets: three fly at one wizard, and each goes out at its own fifth touch
            "EarthBoss/EarthBossPoisonBombState: OnEnter ThrowBomb",
            "FireBoss/FireBossVacuumExplosionState: ExecuteSkill CreateVacuumExplosion",
            "FireBoss/FireBossHeelDropState: ~MeteorRain",
            // Which pose he strikes while he can be hurt, and with which sound (IdleBegins).
            "FireBoss/FireBossIdleState: PlayAnimation",
            "EarthBoss/EarthBossIdleState: PlayAnimation",
            "IceBoss/IceBossWaterBarrageState: CreateUltBurst CreateWaterBarrageRing",
            "IceBoss/IceBossWaterBombState: ThrowWaterBombs",
            "LightningBoss/LightningBossShockNetState: CreateAllOrbs",
            "LightningBoss/LightningBossSkyJavelinState: UpdateTargetPosition GetMovePosition",
            "LightningBoss/LightningBossTeleStrikeState: DeterminePath GetOverShootPosition",
            "LightningBoss/LightningBossChainSpinState: OnEnter",
            "FinalBoss/FinalBossChaosBallState: CreateAllChaos CreateChaosBall",
            "FinalBoss/FinalBossLightningBossState: OnEnter",
            "FinalBoss/FinalBossSuperClusterState: CreateChaosCluster",
            "FinalBoss/FinalBossSuperBeamState: CreateChaosBeamOrb", // these two roll nothing: their beams get a number, for AttackTouchSync
            "FinalBoss/FinalBossChaosBeamState: CreateChaosBeamOrb",
            "FinalBoss/FinalBossSuperSpearState: CreateChaosSword",
            "FinalBoss/FinalBossDashState: OnEnter",
            // These roll nothing, and their numbers are for ArcanaMeets: three stomps go off side by side.
            "FinalBoss/FinalBossEarthAttackState: CreateDragonStomp",
            "FinalBoss/FinalBossChaosGrabState: CreateChaosStorm",
            "FinalBoss/FinalBossSuperLungeState: CreateChaosLunge",

            // These and three of the wizards' below roll nothing that matters: for PropSync, which names a shot by its seed.
            "Archer/ArcherAttackSkillState: CreateProjectile",
            "EarthKnight/EarthKnightPoisonBolasState: CreateBola",
            "EarthMage/EarthMageShootRockState: SummonBoulder",
            "FrostRogue/FrostRogueThrowDaggerState: CreateDagger",
            "FireMinion/FireMinionAttackState: FireProjectile",
            "Mage/BaseSpreadShotState: CreateProjectile",
            "OrbShootFamiliar/OrbShootAttackState: ShootFireball",
            "SuperMage/SuperMageQuickShotState: CreateProjectile",
            "SuperRogue/SuperRogueShurikenState: ThrowShuriken",
            "ThunderRogue/ThunderRogueTeleStabState: CreateLightningShuriken",
            "WaterMinion/WaterMinionAttackState: ShootProjectiles",
            "WindRogue/WindRogueWindShurikenState: CreateWindShuriken",
            // The same for ShotsMeet.
            "EarthBoss/EarthBossRockThrowState: CreateRock",
            "FinalBoss/FinalBossAirAttackState: CreateWindSlash",
            "FinalBoss/FinalBossWaterAttackState: FixedUpdate",
            "FireBoss/FireBossFireBarrageState: CreateFireball",
            "FireBoss/FireBossFlareFadeState: CreateFlare",
            "FlameLancer/FlameLancerFlameSlashState: CreateFlameSlash",
            "FlameRogue/FlameRogueFireShurikenState: ExecuteSkill",
            "FrostLancer/FrostLancerIceLanceState: CreateIceLance",
            "SuperArcher/SuperArcherAttackState: CreateProjectile",
            "SuperArcher/SuperArcherSpreadShotState: CreateProjectiles",
            "WindKnight/WindKnightWindSlashState: ExecuteSkill",
            "WindRogue/WindRogueSlicingBarrageState: CreateSlice",
            "ThunderSummoner/ThunderSummonerAttackState: CreateThunderFan",
            "EnemyTurret/TurretAttackState: CreateProjectile",
            "PoisonPlant/PoisonPlantAttackState: CreateProjectile",
            "EarthBoss/EarthBossEarthClapState: CreateEarthClap", // this and the next make what shoots later, below
            "WindArcher/WindArcherWindTrapState: CreateVortexTrap",

            // To which side a lancer or knight leaps first. The copy leapt to a side of its own, with its puff of air, and then slid to where the host's was
            // (attack-meets-1 2026-12-28_19-12-48, 283.6 s).
            "Enemy/DiagonalDashState: OnEnter",
            "Pinata/PinataTauntState: OnEnter", // which of its taunts it says
            "Blob/BlobAttackState: Update",
            "SuperBlob/SuperBlobAttackState: Update",
            "BlobSpitter/BlobSpitState: CreateThrownBlob",
            "EarthArcher/EarthArcherPoisonBombState: ExecuteSkill", // the bomb rolls how far beside its target it lands (InitThrow)
            "EarthLancer/EarthLancerSpearSpikeState: ExitTransition",
            "EarthMage/EarthMageThrowBoulderState: CreateBoulder",
            "EarthMinion/EarthMinionAttackState: Update",
            "EarthSeeker/EarthSeekerIdleState: CreateBurst",
            "EarthSummoner/EarthSummonerAttackState: CreateEarthShot",
            "ChaosMinion/ChaosMinionAttackState: Update",
            "EarthZoneEnemy/EarthZoneAttackState: ExecuteAttack",
            "FlameArcher/FlameArcherFireBoomerangState: ExecuteSkill", // rolls nothing: for ReboundSync, which needs the seed
            "FlameMage/FlameMageFirePillarState: CreateFirePillar",
            "FlameMage/FlameMageSpreadShotState: ExtraCreateSettings",
            "FlameZoneEnemy/FlameZoneAttackState: ExecuteAttack",
            "FrostArcher/FrostArcherArrowShowerState: FireArrow",
            "FrostSummoner/FrostSummonerAttackState: OnEnter",
            "FrostZoneEnemy/FrostZoneAttackState: ExecuteAttack",
            "FrostZoneEnemy/FrostZoneRepositionState: OnEnter Update", // when its walk chimes: once on a guest and never on the host (rooms-ice-1 2026-12-29_20-30-17, 29.2 s)
            "LaserOrb/LaserOrbAttackState: CreateLasers",
            "SuperArcher/SuperArcherStrafeState: GetStrafeVector ShootArrow",
            "SuperCoffin/SuperCoffinAttackState: ExecuteSkill", // this and the next roll nothing: for CoffinBlocks
            "SuperCoffin/SuperCoffinBlockBounceState: ExecuteSkill",
            "SuperCoffin/SuperCoffinJumpAttackState: ExecuteSkill CreateBlockRing",
            "SuperLancer/SuperLancerHundredLanceState: ExecuteSkill",
            "SuperRogue/SuperRogueStealthState: OnEnter",
            "FlameLancer/FlameLancerThrownFireballState: CreateThrownFireball", // this and the next two for ThrowLanding
            "FlameArcher/FlameArcherThrowFlameState: ExecuteSkill",
            "ThunderArcher/ThunderArcherThunderAnchorState: CreateThunderAnchor", // rolls nothing: for ThrowLanding, as the next two that name it
            "ThunderArcher/ThunderArcherThunderSpreadState: OnEnter CreateShockArrow",
            "ThunderLancer/ThunderLancerGroundShockState: ExecuteSkill CreateGroundShock",
            "ThunderMage/ThunderMageThunderBlastState: ExecuteSkill",
            "ThunderMage/ThunderMageIonSpreadState: CreateIonSpike",
            "ThunderRogue/ThunderRogueTeleStrikeState: OnTargetHit",
            "WindLancer/WindLancerWindFlurryState: ExecuteSkill CreateWindFlurry",
            "WindMage/WindMageSummonTwister: ExecuteSkill", // rolls nothing: for ArcanaMeets, as the air boss's
            "WindZoneEnemy/WindZoneAttackState: OnEnter CreateArrow",
            "ZoneEnemy/ZoneAttackState: get_EnterTime get_ExitTime",

            "Player/ProjectileAttackState: CreateProjectile",
            "Player/IceDaggerBasic: CreateProjectile", // this and the next two for ShotsMeet
            "Player/AirSpinBasic: CreateAirSpinner",
            "Player/UsePentaVortex: ExecuteIceAttack",
            "Player/AirTrapDash: OnExit", // its trap, and the fist of the next, shoot later, below
            "Player/FreezingLungeState: CreateFreezingLunge",
            "Player/AirChannelDash: SpawnArrow",
            "Player/BubbleDash: CreateBubbleProjectile FixedUpdate",
            "Player/ChargeState: SpawnSpike",
            "Player/PoisonDash: CreatePoisonBomb",
            "Player/FireMineDash: OnEnter",
            "Player/FrostWingDash: CreateFW",
            "Player/UseRockThrowBasic: CreateRockThrow",
            "Player/ShootEarthShotgun: ShootShotgun",
            "Player/ShootFireArc: FireFireArc",
            "Player/SummonBoulderShield: OnEnter", // each boulder rolls when it gives its puff of dust, and is somewhere else on its circle by then (moments-random, 113 to 117 s)
            "Player/SummonBubbleBarrageState: FireChainProjectile",
            "Player/SummonHomingMissilesState: CreateHomingRing ~CreateHomingCloud",
            "Player/SummonIceWaveState: ExecuteSkill",
            "Player/SummonMeteorStrikeState: CreateMeteorCloud ~CreateMeteorStorm",
            "Player/SummonSnowman: ExecuteSkill",
            "Player/SummonTurretState: ExecuteSkill",
            "Player/TeleStrikeState: GetTargetPosition SpawnNewTeleStrike OnTargetHit",
            "Player/ThrowIceLance: ExecuteSkill ShootIceLance",
            "Player/ChaosCloneDash: CreateClone",
            "Player/UseAquaBlitz: OnEnter CreateAquaBlitz FireAquaBlitz",
            "Player/UseAquaDragon: CreateAquaDragon",
            "Player/UseBaseMinion: GetSpawnLocation SummonMinion",
            "Player/ThunderOrbBasic: CreateThunderOrb", // this and the next for ReboundSync too
            "Player/UseFireOrbBasic: CreateFlameReturner",
            "Player/UseChaosBall: PlayChargeEffects",
            "Player/UseChaosBasic: CreateChaosBasic",
            "Player/UseChaosBeam: CreateChaosBeamOrb",
            "Player/UseChaosCluster: ExecuteSkill",
            "Player/UseChaosDrop: OnEnter CreateDropClone",
            "Player/BaseWardState: CreateWard", // that of the Chaos Ward calls it; the others roll nothing: for WardHealth
            "Player/UseChaosWeapons: CreateChaosWeapon",
            "Player/UseChaosSwordSummon: CreateChaosSword",
            "Player/UseChaosSwordStorm: QueueSword ~SpawnSwords",
            "Player/SummonSwordStorm: SummonSwords", // rolls nothing: for ArcanaMeets, which tells its swords apart
            "Player/UseCreepingTendril: CreateCreepingTendril",
            "Player/UseDragonGrade: CreateArc CreateCircuit CreateSurge CreateChaos", // the last one rolls nothing: for ArcanaMeets, as the storm of the Mortal Coil and the rift of the Void Shift
            "Player/UseMortalCoil: CreateChaosStorm",
            "Player/UseVoidShift: CreateVoidShift",
            "Player/UseThunderAnchor: ExecuteSkill", // ThrowLanding, as the next three
            "Player/UseFrostBlock: CreateIceTrap",
            "Player/SummonShark: ExecuteSkill",
            "Player/UseWaterSlam: ThrowVortexBomb",
            "ExplodingBoulder: CreateCaltrop", // ThrowLanding: up to a ring of them as it bursts
            "Player/UseEarthAxe: CreateEarthAxe", // rolls nothing: for AxeLanding
            "Player/UseEarthCascade: ExecuteSkill",
            "Player/UseEarthDrill: CreateEarthProjDrill",
            "Player/UseEarthEnhance: CreateEarthShot",
            "Player/UseEarthRebound: CreateEarthRebound",
            "Player/UseElectricAura: CreateGroundShock",
            "Player/UseFireBombard: ExecuteSkill CreateThrownFireball",
            "Player/UseFlakField: CreateProj",
            "Player/UseFlameTrap: CreateFlameTrap",
            "Player/UseIonSpike: CreateIonSpike",
            "Player/UsePhantomArchers: CreateArcher",
            "Player/UsePhantomKnights: ExecuteSkill",
            "Player/UsePhantomLancers: ExecuteSkill",
            "Player/UseGraspingEarth: ExecuteSkill", // rolls nothing: for InReach
            "Player/UsePhantomRoguesBasic: ExecuteAttack",
            "Player/UsePhantomSummoners: CreateSummoner",
            "Player/UseSeekers: CreateSeeker", // each is thrown out from its wizard, and the flame seeker leaps
            "Player/UseShockLace: ExecuteSkill",
            "Player/UseShockVolley: FireChainProjectile",
            "Player/UseShockWhip: CreateGroundShock CreateStream",
            "Player/UseSonicBoom: CreateSonicBoom",
            "Player/UseThunderDrop: OnEnter CreateThunderJavelin ~CreateThunderField",
            "Player/UseWhirlingAxe: ExecuteSkill",
            "Player/UseWhirlpool: Update",
            "Player/VineDash: SpawnDrill", // rolls nothing: for DrillSync
            "Player/VinePullDash: OnEnter CreateVine",
            "Player/WaterDash: CreateWaterBall",
            // Roll nothing: what they make gets its number, by which the host names it (IceDecoys, ContactTraps).
            "Player/IceDashState: CreateIceDecoy",
            "FrostRogue/FrostRogueIceDecoyState: CreateIceDecoy",
            "FrostArcher/FrostArcherIceTrapState: ExecuteSkill",

            // Things that an attack created. What creates one needs a line too, else it has no dice: tools/Catalog checks that (Makers.cs).
            "AirSentry: Start Update ResetProjectile",
            // Shots that these let go. They roll nothing but looks: for ShotsMeet and PropSync.
            "AirSlideTrap: CreateVacuumShot",
            "VortexTrap: CreateVacuumShot",
            "Player/ShootVacuumShot: CreateVacuumShot",
            "VacuumShot: Start", // when its first swirl comes: it flies on meanwhile
            "EarthClap: CreateEarthPellet",
            "FlameBuster: DoubleBuster",
            "FreezingLungeFist: SpawnIceShards",
            // These roll nothing either. They always win, and lose only to another such (Earth Hammer, Chaos Weapon, Wind Slash): without a number a guest's own ended them by itself.
            "ChaosEraser: CreateContinuation",
            "BallLightning: CreateSecondaryBallLightnings", // the small ones of its signature
            "ChaosLungeClone: CreateChaosLunge", // and that of the wizard, below
            "FinalBoss/FinalBossSuperEraserState: CreateChaosEraser",
            "ShockBoomerang: CreatePartnerBoom", // rolls nothing: for ShotsMeet, else a guest's own shot ends the second one by itself
            "SwordThrowProjectile: Update",
            "ThunderFanBall: ShootThunderFan",
            "WindArrowBall: CreateArrow",
            "AquaDragon: Start",
            "BasicMinion: Start",
            "BoulderShield: Start",
            "ChaosBeamOrb: CreateChaosBeam", // its beam, the grade's and the rift's pillars and circles roll nothing either
            "DragonGrade: CreatePillar CreateCircle",
            "VoidShift: CreateExitVS CreateChaosPillar",
            "ChaosBall: Start AddSubProjectile InitHoming CreateChaosPillar", // this pillar, the clone's and the ward's roll nothing: for ArcanaMeets
            "ChaosCluster: OnLanding",
            "ChaosClone/CloneIdleState: OnEnter",
            "ChaosDropClone: CreateChaosDrop CreateChaosPillar",
            "ChaosDropClone/CloneDropState: OnEnter",
            "ChaosDropClone/CloneHadoState: FixedUpdate",
            "ChaosSwordProjectile: OnTargetHit Detonate",
            "ChaosWard: CreateChaosCluster CreateChaosCircle",
            "ChaosWeapon: FireWeapon",
            "EarthRebound: OnTargetHit",
            "FlakFieldProjectile: CreateFlakField",
            "FlakField: Start",
            "IonSpike: OnTargetHit",
            "MeteorRainCloud: Start FixedUpdate",
            "PhantomArcher: Update FindTarget",
            "PhantomMage: Update", // rolls nothing: its fireballs get their numbers, for PropSync
            "PhantomLancer: Start FindTarget OnLanding",
            "PhantomOrb: Attack FindTarget",
            "PhantomRogue: OnTargetHit",
            "PhantomSummoner: Start Update",
            "PoisonBolasProjectile: CreatePoisonBomb",
            "ShockDart: HandleCollision",
            "ShockDragon: Update",
            "ShockLace: Start FixedUpdate",
            "SonicBoom: Start",
            "ThrownItem: InitThrow",
            "Turret/AttackState: Update",
            "WaterBallProjectile: CreateWaterBurst",
            "WindFalcon: Dive OnTargetHit", // the signature's calls five more where it strikes

            // Things that ask the walls how far their way reaches (WallReach.cs): their number is what the host's answer goes by.
            "AirChannel: Start",
            "AirWave: Start Respawn",
            "ChaosCoilOrb: CreateMortalCoil",
            "IceChargeSword: CreateIceBurst",
            "MortalCoil: SetLineVars",
            "PlantBarrage: Initialize",
            "ThunderWave: ActivateWave",
            // What creates them.
            "FinalBoss/FinalBossChaosGrabState: CreateChaosCoilOrb",
            "FinalBoss/FinalBossSuperCoilState: ExecuteSkill",
            "LightningBoss/LightningBossThunderDrumState: CreateThunderWave",
            "Player/DashState: OnEnter",
            // Shots whose end the host tells by their number (PropSync). They roll nothing but looks.
            "Player/AirDartBasic: CreateAirDart",
            "Player/AquaCrestBasic: CreateAquaCrest",
            "Player/FireBounceBasic: CreateFireBounce",
            "Player/WaterArcBasic: CreateWaterArc", // makes it itself, not by way of ProjectileAttackState: without this line no word could name it
            "Player/UseSlicingBarrage: CreateWindSlash",
            "Player/WindSlashBasic: CreateEmpoweredProjectile",
            "Player/SummonThunderWaveState: CreateThunderWave",
            "Player/UseAirWave: ExecuteSkill",
            "Player/UseChaosLunge: CreateCloneArmy CreateChaosLunge",
            "Player/UseIceChargeSwordBasic: CreateSword",
            "Player/UseMortalCoil: InitMortalCoil",
            "Player/UsePlantBarrage: CreatePlantBarrage",
            "ThunderMage/ThunderMageThunderWaveState: CreateThunderWave",
            "WindKnight/WindKnightWindLungeState: ExecuteSkill",
            "WindRogue/WindRogueBlastDashState: CreateAirChannel",

            // Things that no attack created, see Standing.
            "OrbRevolveFamiliar: SummonOrbs", // which way its orbs begin
            "NpcWizard/ShootFireArcState: OnEnter",
            "ProjectileHazard: InstantiateProjectile",

            // A relic whose strikes the host starts, with a seed of their own (RelicStrikes).
            "RandomDisasters: SpawnDisaster SpawnThunderBlast ~SpawnMeteor ~SpawnBlizzard ~SpawnBoulderDrop ~SpawnPressureWave",
        };

        // Relics that roll when a wizard casts, for the state that is their first parameter. They use the
        // dice of that cast.
        private static readonly string[] OnCast =
        {
            "MagicianHat: CheckForActivation",
            "FireArcanaCountItem: OnSkillEnter",
            "LightningArcanaCountItem: OnSkillEnter",
            "AirArcanaCountItem: OnSkillEnter",
            "OnBasicUseItem: CheckActivationChance",
            "OnBasicEarthDrillItem: CreateItemEffect",
            "OnBasicWaterShotItem: CreateItemEffect", // for ReboundSync
            "OnBasicAirTwisterItem: CreateItemEffect", // this and the next two for ShotsMeet and TargetCaughtSync
            "OnBasicFireArcItem: CreateItemEffect",
            "OnBasicLightningStrikeItem: CreateItemEffect",
        };

        // The things above take their dice here, while the attack that creates them runs.
        private static readonly Type[] Things =
        {
            typeof(Projectile), typeof(ThrownItem), typeof(IonSpike), typeof(MeteorRainCloud),
            typeof(Ward), typeof(ChaosClone), typeof(PhantomArcher), typeof(PhantomLancer), typeof(PhantomOrb), typeof(PhantomRogue), typeof(PhantomSummoner),
            typeof(BasicMinion), typeof(Turret), typeof(AquaDragon), typeof(EarthRebound), typeof(EarthClap), typeof(FreezingLungeFist),
            typeof(ChaosPillar), typeof(ChaosCircle), typeof(ChaosBeam), typeof(ChaosBeamOrb), // roll nothing: their seed is their number, see ArcanaMeets
            typeof(IceDecoy), // the same, see IceDecoys
            typeof(BoulderShield), // without this its line in the table did nothing, and each boulder gave its puff of dust when it liked (moments-versus 2026-12-29_03-12-04, 246.2 s)
            typeof(AirChannel), typeof(AirWave), typeof(ChaosCoilOrb), typeof(MortalCoil), typeof(ThunderWave) // ask the walls, see WallReach
        };

        // These take one of all targets in reach by its place in the list, see OneTarget.
        private static readonly string[] PicksOne = { "FindTarget", "GetTargetPosition", "HandleCollision" };

        private sealed class Owner
        {
            public AttackRolls? Rolls;
            public FSM? Fsm;            // of an enemy's state
            public int Id, StateSeq = -1;
        }

        // One part of an attack that runs now. They nest.
        private sealed class Roll
        {
            public object Who = null!;
            public string Part = "";
            public string? Row;       // Part and which row of strikes, for those that count for themselves
            public string Key => Row ?? Part;
            public AttackRolls? Rolls;
            public int Seed, Things;
            public Random.State Before, Start;
            public Roll? Outer;

            public void Begin(AttackRolls rolls)
            {
                if (LateShots.IsAtItsEnd(Who)) Part = AttackRolls.AsItEnds(Part);
                Rolls = rolls;
                Seed = rolls.SeedFor(Key);
                Things = 0;
                Random.InitState(Seed);
                Start = Random.state;
            }
        }

        private sealed class SameObject : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }

        private static readonly Dictionary<object, Owner> _owners = new Dictionary<object, Owner>(new SameObject());
        private static readonly Dictionary<int, Projectile> _shots = new Dictionary<int, Projectile>(); // by seed; see TryFindShot
        private static readonly Dictionary<Type, FieldInfo> _links = new Dictionary<Type, FieldInfo>();
        private static readonly ushort[,] _begunAt = new ushort[NetManager.MaxSlots, InputState.Skills];
        private static readonly Player.SkillState?[,] _by = new Player.SkillState?[NetManager.MaxSlots, InputState.Skills]; // the arcana of the last cast
        private static readonly float[,] _begunSec = new float[NetManager.MaxSlots, InputState.Skills];
        private static readonly List<Type> _enemyStates = new List<Type>(); // those in the table
        private static readonly Dictionary<Type, bool> _rolling = new Dictionary<Type, bool>();
        private static Roll? _running;

        // These have no Awake.
        private static void PatchWithoutAwake(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(AttackDice), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(ShockLace), nameof(ShockLace.SetSkillInfo)), postfix: Own(nameof(Created)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FlakFieldProjectile), nameof(FlakFieldProjectile.CreateFlakField)), postfix: Own(nameof(FlakCreated))); // of a FlakField
            h.Patch(AccessTools.DeclaredMethod(typeof(DragonGrade), nameof(DragonGrade.Init)), postfix: Own(nameof(Created)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Wave), nameof(Wave.Awake)), postfix: Own(nameof(StompCreated)));
            h.Patch(AccessTools.DeclaredMethod(typeof(IceChargeSword), nameof(IceChargeSword.Init)), postfix: Own(nameof(Created)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VortexTrap), nameof(VortexTrap.SetSkillInfo)), postfix: Own(nameof(Created)));
            h.Patch(AccessTools.DeclaredMethod(typeof(AirSlideTrap), nameof(AirSlideTrap.Initialize)), postfix: Own(nameof(Created)));
            h.Patch(AccessTools.DeclaredMethod(typeof(HazardIceShard), nameof(HazardIceShard.OnWindup)), postfix: Own(nameof(ShardMade)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PlantBarrage), nameof(PlantBarrage.Initialize)), prefix: Own(nameof(Created))); // it asks in there
        }

        private static void PatchRest(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(AttackDice), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.GetAllTargetsInRange)), postfix: Own(nameof(OneTarget)));
            // The constructor without a seed ends here too, and is short enough to be inlined.
            h.Patch(AccessTools.Constructor(typeof(System.Random), new[] { typeof(int) }), prefix: Own(nameof(SeedShuffle)));
            h.Patch(AccessTools.DeclaredMethod(AccessTools.Inner(typeof(LightningBoss), nameof(LightningBoss.LightningBossShockNetState)), nameof(LightningBoss.LightningBossShockNetState.CreateAllOrbs)),
                transpiler: Own(nameof(TurnsFromTheStart)));
            foreach (var state in new[] { typeof(FireBoss.FireBossIdleState), typeof(EarthBoss.EarthBossIdleState) })
                h.Patch(AccessTools.DeclaredMethod(state, nameof(EarthBoss.EarthBossIdleState.OnEnter)), prefix: Own(nameof(IdleBegins)));
            // First, because relics roll in there.
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.BaseOnEnter)),
                prefix: Own(nameof(CastBegins)), postfix: Own(nameof(CastBegun)));

            // The camera shakes on one screen and not on another: three shakes at once at most, and none for a player who has turned them off. The first jolt
            // rolls at once, in the middle of the attack, and moved its dice on: the waves of an earth spirit went 60 degrees beside the host's
            // (playthrough-loop 2026-12-28 on 588, 1501.2 s, four spirits striking within 0.1 s).
            h.Patch(AccessTools.Method(typeof(CameraController), nameof(CameraController.ShakeCamera)), prefix: Own(nameof(CameraShakes)), finalizer: Own(nameof(CameraHasShaken)));

            // An enemy that dies may still finish the attack, so the dice are set when the state begins.
            h.Patch(AccessTools.Method(typeof(FSM), nameof(FSM.ChangeState)), postfix: Own(nameof(StateBegun)));

            // Inside an attack only the host makes these choices. Its dice must be where the guests' are afterwards.
            foreach (var type in new[] { typeof(Boss), typeof(FinalBoss) })
                foreach (string choice in new[] { nameof(FinalBoss.UpdateTargetInfo), nameof(FinalBoss.TransitionToNextState) })
                    h.Patch(AccessTools.DeclaredMethod(type, choice), prefix: Own(nameof(HostChooses)), finalizer: Own(nameof(HostHasChosen)));
        }

#if DEBUG
        /// <summary>attack-meets: whether an emitter that is made while an attack rolls changes what the attack rolls next.</summary>
        internal static bool NewEmitterMovesTheDice()
        {
            var emitter = PoolManager.GetPoolItem<ParticleEffect>("FloorCrater");
            var roll = new Roll { Who = emitter, Part = "emitter", Before = Random.state, Outer = _running };
            roll.Begin(new AttackRolls(1));
            _running = roll;
            try
            {
                emitter.SetRandomSeed();
                return !Random.state.Equals(roll.Start);
            }
            finally { End(roll); }
        }
#endif

        // The tables: about 180 methods, half a second and more in one frame.
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            GoneThings.Sweep(_owners, (thing, _) => GoneThings.IsGone(thing));
            GoneThings.Sweep(_shots, (_, shot) => shot == null);
            // An emitter of sparks or dust rolls its own look once, as it is made. That is whenever the pool of a screen has none free, and all that the attack rolled
            // after it came out otherwise there: rings of an earth zone's waves lay turned by half a step (playthrough-loop 2026-12-28_13-56-09, 1501.2 s: 3 of 8).
            // The shock net's ring (TurnsFromTheStart) most likely turned by this too.
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ParticleEffect), nameof(ParticleEffect.SetRandomSeed)), prefix: new HarmonyMethod(typeof(AttackDice), nameof(HostChooses)), finalizer: new HarmonyMethod(typeof(AttackDice), nameof(HostHasChosen)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(ParticleAutoSeed), nameof(ParticleAutoSeed.Awake)), prefix: new HarmonyMethod(typeof(AttackDice), nameof(HostChooses)), finalizer: new HarmonyMethod(typeof(AttackDice), nameof(HostHasChosen)));
            foreach (var each in Things)
            {
                var type = each;
                yield return () => h.Patch(AccessTools.DeclaredMethod(type, nameof(AirChannel.Awake)), postfix: new HarmonyMethod(typeof(AttackDice), nameof(Created)));
            }
            yield return () => PatchWithoutAwake(h);
            yield return () => PatchRest(h);
            // Nearly every sound rolls its pitch. A Chaos Ball in the hand hums by a clock of its own, and its needles roll in the same method: when that clock ran out once more on the
            // host before the needles began, the hum counted as a use, and each volley of that cast flew where the guest's next one did (held-casts-versus 2026-12-29_16-18-00, 25.7 s, and
            // 16-18-55, 22.1 s). SoundManager.StandardPitchRange itself is written into its callers by Mono. The 17 parts that ask it past these two do so together with their attack.
            // HostChooses: what it rolls goes on with the game's own dice.
            foreach (string each in new[] { nameof(SoundManager.PlayWithDistAndSPR), nameof(SoundManager.PlayIfNotPlaying) })
            {
                string sound = each;
                yield return () => h.Patch(AccessTools.Method(typeof(SoundManager), sound), prefix: new HarmonyMethod(typeof(AttackDice), nameof(HostChooses)), finalizer: new HarmonyMethod(typeof(AttackDice), nameof(HostHasChosen)));
            }
            foreach (string line in Table)
            {
                string one = line;
                yield return () => PatchLine(h, one, nameof(Begin));
            }
            foreach (string line in OnCast)
            {
                string one = line;
                yield return () => PatchLine(h, one, nameof(BeginRelic));
            }
        }

        private static void PatchLine(Harmony h, string line, string begin)
        {
            int colon = line.IndexOf(':');
            string typeName = line.Substring(0, colon).Replace('/', '+');
            var type = typeof(Player).Assembly.GetType(typeName);
            if (type != null && typeof(IState).IsAssignableFrom(type) && !typeof(Player.SkillState).IsAssignableFrom(type)) _enemyStates.Add(type);
            var missing = new List<string>();
            foreach (string name in line.Substring(colon + 2).Split(' '))
            {
                var method = type == null ? null : name[0] == '~' ? Coroutine(type, name.Substring(1)) : AccessTools.DeclaredMethod(type, name);
                if (method == null) missing.Add(typeName + "." + name);
                else h.Patch(method, prefix: new HarmonyMethod(typeof(AttackDice), begin), finalizer: new HarmonyMethod(typeof(AttackDice), nameof(End)));
            }
            if (missing.Count > 0) throw new MissingMethodException(string.Join(", ", missing.ToArray()));
        }

        private static MethodInfo? Coroutine(Type state, string name)
        {
            var steps = state.GetNestedTypes(AccessTools.all).FirstOrDefault(t => t.Name.StartsWith("<" + name + ">"));
            return steps == null ? null : AccessTools.DeclaredMethod(steps, "MoveNext");
        }

        private static void OnSceneLoaded(string scene) => Forget();

        private static void Forget()
        {
            _owners.Clear();
            _shots.Clear();
            Array.Clear(_by, 0, _by.Length);
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings).
        private static void ForgetGone()
        {
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
                for (int skill = 0; skill < InputState.Skills; skill++)
                    if (_by[slot, skill] is Player.SkillState arcana && arcana.parent == null) _by[slot, skill] = null;
        }

        private static void OnSessionEnd()
        {
            Forget();
            Array.Clear(_begunSec, 0, _begunSec.Length);
            Array.Clear(_begunAt, 0, _begunAt.Length); // press numbers begin anew with each session
        }

        // LightningBoss's shock net turns its ring of orbs by one roll, after effects that it shows. playthrough-rush, version
        // 363, 386.7 s: the host's ring stood elsewhere than both guests' with the dice of the same use, so something had rolled
        // before it on one side. The roll is made from where the part began, whatever came between.
        private static IEnumerable<CodeInstruction> TurnsFromTheStart(IEnumerable<CodeInstruction> code)
        {
            var range = AccessTools.Method(typeof(Random), "Range", new[] { typeof(int), typeof(int) });
            var all = code.ToList();
            var rolls = all.Where(one => one.opcode == OpCodes.Call && Equals(one.operand, range)).ToList();
            if (rolls.Count != 1) throw new InvalidOperationException($"the shock net rolls {rolls.Count} times, not once");
            rolls[0].operand = AccessTools.Method(typeof(AttackDice), nameof(Turn));
            return all;
        }

        private static int Turn(int min, int max)
        {
            if (_running?.Rolls == null) return Random.Range(min, max);
#if DEBUG
            if (RollBeforeTurn) Random.Range(0, 1000);
#endif
            if (!Random.state.Equals(_running.Start))
            {
                Note("attack-dice-turn", "[AttackDice] something rolled before the shock net turned its orbs");
                Random.state = _running.Start;
            }
            int turn = Random.Range(min, max);
#if DEBUG
            Turned.Add(turn);
#endif
            return turn;
        }

#if DEBUG
        /// <summary>attack-meets: as if something had rolled on this screen only.</summary>
        internal static bool RollBeforeTurn;
        internal static readonly List<int> Turned = new List<int>(); // how the shock nets of this screen stood
#endif

        private static void Begin(object __instance, MethodBase __originalMethod, out object? __state)
        {
            __state = null;
            if (!NetManager.SessionActive) return;
            var rolls = RollsOf(__instance is Player.UseEarthEnhance && LateShots.RockFor is Player.SkillState strike ? strike : __instance);
            // A wizard's state that is just being entered gets its dice in CastBegins.
            if (rolls == null && !(__instance is Player.SkillState)) return;
            var roll = new Roll { Who = __instance, Part = __originalMethod.Name, Before = Random.state, Outer = _running };
            if (__instance is Player.TeleStrikeState) roll.Row = StrikeRows.Key(roll.Part, InReach.RowNow(__instance));
            if (rolls != null) roll.Begin(rolls);
            __state = _running = roll;
        }

        private static void BeginRelic(Item __instance, Player.SkillState __0, MethodBase __originalMethod, out object? __state)
        {
            __state = null;
            var rolls = NetManager.SessionActive && __0 != null ? RollsOf(__0) : null;
            if (rolls == null) return;
            var roll = new Roll { Who = __instance, Part = __instance.ID + "." + __originalMethod.Name, Before = Random.state, Outer = _running };
            roll.Begin(rolls);
            __state = _running = roll;
        }

        /// <summary>For something that begins now and whose seed every screen has been told. A shot that the host's word has to find by it needs Renumber.</summary>
        internal static void Give(object thing, int seed) => _owners[thing] = new Owner { Rolls = new AttackRolls(seed) };

        /// <summary>The seed of the first thing that this shot will make in that part of it, or 0.</summary>
        internal static int SeedOfWhatItMakes(Projectile shot, string part) =>
            _owners.TryGetValue(shot, out var owner) && owner.Rolls != null ? AttackRolls.OfThing(owner.Rolls.SeedFor(part), 0).Seed : 0;

        /// <summary>The same, for something without an Awake that this cast makes as its nth: it and what it shoots have numbers that all screens share.</summary>
        internal static void GiveFrom(object cast, object thing, int nth)
        {
            if (RollsOf(cast) is AttackRolls rolls) Give(thing, AttackRolls.OfThing(rolls.SeedFor(thing.GetType().Name), nth).Seed);
        }

        /// <summary>For what an attack takes from a store and is no Projectile: the next of its kind in this attack.</summary>
        internal static void GiveNext(object attack, object thing)
        {
            if (!(RollsOf(attack) is AttackRolls rolls)) return;
            string kind = thing.GetType().Name;
            int seed = rolls.SeedFor(kind);
            rolls.Rolled(kind);
            Give(thing, AttackRolls.OfThing(seed, 0).Seed);
        }

        /// <summary>The number that GiveFrom gives, without the thing: its nth of that kind. 0: no dice.</summary>
        internal static int NumberFrom(object cast, string kind, int nth) => RollsOf(cast) is AttackRolls rolls ? AttackRolls.OfThing(rolls.SeedFor(kind), nth).Seed : 0;

        /// <summary>This use of the running part made nothing here, for a wall, and counts all the same: what comes after it keeps its dice (WallGaps).</summary>
        internal static void CountsAllTheSame(object who)
        {
            if (_running != null && ReferenceEquals(_running.Who, who)) _running.Things++;
        }

        /// <summary>Made up for later: that part of this cast rolls as in its nth use, and the uses go on as if nothing had been.</summary>
        internal static void AsUse(object cast, string part, int nth, Action what)
        {
            var rolls = RollsOf(cast);
            int before = rolls?.GoTo(part, nth) ?? 0;
            try { what(); }
            finally { rolls?.GoTo(part, before); }
        }

        /// <summary>Made up for later by a method of the game that has no line here: what it makes gets the numbers that the nth use of that part gave on the host.</summary>
        internal static void Within(object cast, string part, int nth, Action what)
        {
            if (!(RollsOf(cast) is AttackRolls rolls))
            {
                what();
                return;
            }
            AsUse(cast, part, nth, () =>
            {
                var roll = new Roll { Who = cast, Part = part, Before = Random.state, Outer = _running };
                roll.Begin(rolls);
                _running = roll;
                try { what(); }
                finally
                {
                    _running = roll.Outer;
                    Random.state = roll.Before;
                }
            });
        }

        /// <summary>The same for something that belongs into that part and does not run in it here: it rolls what it would have rolled there.</summary>
        internal static void AsInUse(object cast, string part, int nth, Action what) => AsUse(cast, part, nth, () =>
        {
            var rolls = RollsOf(cast);
            if (rolls == null) { what(); return; }
            var roll = new Roll { Who = cast, Part = part, Before = Random.state, Outer = _running };
            roll.Begin(rolls);
            _running = roll;
            try { what(); }
            finally
            {
                _running = roll.Outer;
                Random.state = roll.Before;
            }
        });

        /// <summary>How often this part of it has rolled.</summary>
        internal static int UsesOf(object who, string part)
        {
            if (!(RollsOf(who) is AttackRolls rolls)) return 0;
            int before = rolls.GoTo(part, 0);
            rolls.GoTo(part, before);
            return before;
        }

        /// <summary>It was taken back to an earlier use, and did that once more: its next use is the nth all the same.</summary>
        internal static void NextUseIs(object who, string part, int nth) => RollsOf(who)?.GoTo(part, nth);

        /// <summary>In the midst of an attack: its number, and how many things it has made.</summary>
        internal static void WhereItStands(out int seed, out int things)
        {
            seed = _running?.Seed ?? 0;
            things = _running?.Things ?? 0;
        }

        /// <summary>Something that only this screen has to do, in the midst of an attack: the dice of the attack do not notice.</summary>
        internal static void Aside(Action what)
        {
            var running = _running;
            var state = Random.state;
            _running = null;
            try { what(); }
            finally
            {
                _running = running;
                Random.state = state;
            }
        }

        /// <summary>What tells this thing apart on every screen, or 0: no attack with dice created it.</summary>
        internal static int SeedOf(MonoBehaviour thing) => _owners.TryGetValue(thing, out var owner) && owner.Rolls != null ? owner.Rolls.Seed : 0;

        /// <summary>
        /// A boss takes this shot from a pool: it is a new one, with the number of this use and no other (PoolUses). The
        /// number that it had is over (TryFindShot). None: the use has no dice.
        /// </summary>
        internal static void Taken(Projectile shot, object who)
        {
            _owners.Remove(shot);
            if (!NetManager.SessionActive || !(RollsOf(who) is AttackRolls use)) return;
            var rolls = use.OfNextTaken();
            _owners[shot] = new Owner { Rolls = rolls };
            _shots[rolls.Seed] = shot;
        }
        /// <summary>This shot goes on in the stead of the one with this number, which is over here.</summary>
        internal static void Renumber(Projectile shot, int seed)
        {
            Give(shot, seed);
            _shots[seed] = shot;
        }

        /// <summary>The same for the last cast of an arcana, or 0.</summary>
        internal static int SeedOfCast(Player.SkillState arcana) => _owners.TryGetValue(arcana, out var owner) && owner.Rolls != null ? owner.Rolls.Seed : 0;

        /// <summary>The shot with this seed. True and null: it was here and is over.</summary>
        internal static bool TryFindShot(int seed, out Projectile? shot)
        {
            shot = null;
            if (!_shots.TryGetValue(seed, out var found)) return false;
            // One that the game has used again since is another shot: the one with this number is over.
            if (found != null && SeedOf(found) == seed) shot = found;
            return true;
        }

        /// <summary>The shot with this number, which the game has destroyed or put away: only what it noted can be read. Null: used again, or not known.</summary>
        internal static Projectile? GoneShot(int seed) => _shots.TryGetValue(seed, out var found) && SeedOf(found) == seed ? found : null;

        /// <summary>That part of this thing is done once more and must roll the same.</summary>
        internal static void Again(MonoBehaviour thing, string part)
        {
            if (_owners.TryGetValue(thing, out var owner)) owner.Rolls?.Again(part);
        }

        private static void End(object? __state)
        {
            if (!(__state is Roll roll)) return;
            // Some run every frame and roll now and then; how many frames that takes differs per screen.
            if (roll.Rolls != null && (roll.Things > 0 || !Random.state.Equals(roll.Start))) roll.Rolls.Rolled(roll.Key);
            Random.state = roll.Before;
            _running = roll.Outer;
        }

        // Also for what rolls on one screen only.
        private static void HostChooses(out object? __state)
        {
            __state = null;
            if (_running == null) return;
            __state = Random.state;
            Random.state = Outermost.Before;
        }

        private static void HostHasChosen(object? __state)
        {
            if (__state == null || _running == null) return;
            Outermost.Before = Random.state;
            Random.state = (Random.State)__state;
        }

        private static void CameraShakes(out object? __state) => __state = _running == null ? null : (object)Random.state;

        private static void CameraHasShaken(object? __state)
        {
            if (__state != null) Random.state = (Random.State)__state;
        }

#if DEBUG
        /// <summary>For guards: whether that, done in the middle of an attack, leaves its dice alone. Without a session too.</summary>
        internal static bool LeavesDiceAlone(Action act)
        {
            var before = Random.state;
            _running = new Roll { Who = act, Part = "guards", Before = before, Outer = _running };
            try
            {
                _running.Begin(AttackRolls.OfEnemy(1, 1, "guards"));
                act();
                return Random.state.Equals(_running.Start);
            }
            finally
            {
                _running = _running.Outer;
                Random.state = before;
            }
        }
#endif

        // Its Before is where the game's own generator stands.
        private static Roll Outermost
        {
            get
            {
                var roll = _running!;
                while (roll.Outer != null) roll = roll.Outer;
                return roll;
            }
        }

        private static void SeedShuffle(ref int __0)
        {
            if (NetManager.OnMainThread && _running?.Rolls != null) __0 = Random.Range(0, int.MaxValue);
        }

        private static void Created(MonoBehaviour __instance)
        {
            if (_running?.Rolls == null) return;
            var rolls = AttackRolls.OfThing(_running.Seed, _running.Things++);
            _owners[__instance] = new Owner { Rolls = rolls };
            WallReach.Made(__instance);
            if (__instance is Projectile shot && !(TryFindShot(rolls.Seed, out var other) && other != null)) _shots[rolls.Seed] = shot;
        }

        // A trap has one shard at a time, and the next comes two seconds later at the soonest. So its number is the place and the way of the trap. Counted, a guest who came
        // later would have other numbers than the host for good, and nothing would end his shards where they meet something.
        private static void ShardMade(HazardIceShard __instance, IceShard ___currentIS, Vector2 ___attackVector)
        {
            if (!NetManager.SessionActive || ___currentIS == null) return;
            Vector2 at = __instance.transform.position;
            int seed = PlaceSeed.Of("HazardIceShard" + Heading.Of(___attackVector.x, ___attackVector.y), at.x, at.y);
            Give(___currentIS, seed);
            _shots[seed] = ___currentIS;
        }

        private static void StompCreated(Wave __instance)
        {
            if (__instance is DragonStomp) Created(__instance);
        }

        private static void FlakCreated(FlakField ___curField) => Created(___curField);

        // The list has the order in which the enemies came to be on this screen, and one more or less in reach changes
        // every place in it. So the target with the highest rank is taken: a screen that misses another one still
        // takes the same. Whether there is anybody at all, and who, is the host's word: InReach, SentryShots and what coverage/nearest.tsv names.
        private static void OneTarget(List<GameObject> __result)
        {
            if (_running?.Rolls == null) return;
            bool told = InReach.Tells(_running.Who, _running.Part); // also that there is nobody
            if (__result.Count == 0 && !told && !(_running.Who is AirSentry)) return;
            // These take one after the other from the front: an arrow for each while there are any, the first six, the first eight.
            bool all = _running.Who is AirSentry || _running.Who is Player.SummonIceWaveState || _running.Who is Player.VinePullDash || _running.Who is Player.UseGraspingEarth;
            if (!all && Array.IndexOf(PicksOne, _running.Part) < 0) return;
            var ranked = __result.OrderByDescending(target => AttackRolls.RankOf(_running.Seed, NumberOf(target))).ToList();
            __result.Clear();
            if (all) __result.AddRange(ranked);
            else if (ranked.Count > 0) __result.Add(ranked[0]);
            if (_running.Who is AirSentry sentry) SentryShots.InReach(sentry, __result);
            else if (told) InReach.Looked(_running.Who, _running.Part, __result);
        }

        // The same on every screen: the slot of a wizard, the id of an enemy, else where it stands.
        internal static int NumberOf(GameObject target)
        {
            var entity = target.GetComponent<Entity>();
            if (entity is Player wizard) return wizard.playerID;
            var id = target.GetComponent<EnemyNetId>();
            if (id != null && id.Id >= 0) return NetManager.MaxSlots + id.Id;
            Vector2 at = entity is Destructible prop ? PropSync.HomeOf(prop) : (Vector2)target.transform.position;
            return PlaceSeed.Of("target", at.x, at.y);
        }

        private static void CastBegins(Player.SkillState __instance)
        {
            if (!NetManager.SessionActive) return;
            int slot = __instance.parent.playerID;
            int skill = Array.IndexOf(__instance.parent.assignedSkills, __instance);
            if (slot < 0 || slot >= NetManager.MaxSlots || skill < 0 || skill >= InputState.Skills) return;
            if (slot == NetManager.OwnSlot) PressFacing.OwnBegins(__instance.parent);
            if (slot == NetManager.OwnSlot) PlayerConfigSync.OwnCasts();
            ushort press = LastPress(slot, skill);
            _begunAt[slot, skill] = press == NetManager.NextInputSeq ? press : NetManager.LastInputSeq;
            _begunSec[slot, skill] = Time.time;
            _by[slot, skill] = __instance;
            int cast = RefusedCounts.Begins(slot, skill, press) - 1;
            var rolls = AttackRolls.OfWizard(slot, press, cast, __instance.GetType().Name);
            _owners[__instance] = new Owner { Rolls = rolls };
            CastHands.Begins(__instance, slot, skill);
            if (skill == 0) LateShots.BasicBegins(slot);
            RefusedSounds.Begins(slot, skill);
            ArcanaMemory.Begins(__instance, slot, skill);
            CastCosts.Begins(__instance, slot, skill, press);
            WizardHitSync.CastBegins(__instance, slot, skill, press);
            Note("attack-dice", $"[AttackDice] slot {slot} casts {__instance.skillID}: press {press}, cast {cast + 1}");
        }

        /// <summary>How many casts this wizard has begun here with the last press of this skill button.</summary>
        internal static int CastsSincePress(int slot, int skill) =>
            LastPress(slot, skill) == RefusedCounts.Of(slot, skill).Press ? RefusedCounts.Of(slot, skill).Last : 0;

        /// <summary>The same without those that the host's wizard never began: what a release says, and what it is compared with.</summary>
        internal static int RealCastsSincePress(int slot, int skill) =>
            LastPress(slot, skill) == RefusedCounts.Of(slot, skill).Press ? RefusedCounts.Of(slot, skill).Real : 0;

        /// <summary>The same with those that got the number of one that never was.</summary>
        internal static int AllCastsSincePress(int slot, int skill) =>
            LastPress(slot, skill) == RefusedCounts.Of(slot, skill).Press ? RefusedCounts.Of(slot, skill).All : 0;

        /// <summary>The number that the next cast of this arcana gets, from 1.</summary>
        internal static int NextCast(int slot, int skill) => RefusedCounts.Of(slot, skill).Next(LastPress(slot, skill));

        /// <summary>For Player.HandleOverdrive, which rolls just before the signature's cast begins.</summary>
        internal static float SignatureRoll(Player wizard)
        {
            var arcana = wizard.GetSignatureSkill();
            int slot = wizard.playerID, skill = arcana == null ? -1 : Array.IndexOf(wizard.assignedSkills, arcana);
            if (!NetManager.SessionActive || slot < 0 || slot >= NetManager.MaxSlots || skill < 0 || skill >= InputState.Skills) return UnityEngine.Random.value;
            ushort press = LastPress(slot, skill);
            int casts = NextCast(slot, skill) - 1;
            float roll = AttackRolls.SignatureShare(slot, press, casts);
            Note("signature-roll", $"[AttackDice] slot {slot} rolls {roll:F3} for its signature: press {press}, cast {casts + 1}");
            return roll;
        }

        /// <summary>Own wizard: the newest input when its last cast of this arcana began.</summary>
        internal static ushort BegunAt(int skill) => _begunAt[NetManager.OwnSlot, skill];

        /// <summary>How long ago the last cast of this arcana began here (s of the game), null = there was none.</summary>
        internal static float? CastAgo(Player.SkillState arcana)
        {
            int slot = arcana.parent.playerID, skill = Array.IndexOf(arcana.parent.assignedSkills, arcana);
            if (slot < 0 || slot >= NetManager.MaxSlots || skill < 0 || skill >= InputState.Skills || _begunSec[slot, skill] <= 0f) return null;
            return Time.time - _begunSec[slot, skill];
        }

        /// <summary>The arcana that cast with this press. Not always the one that its button has now: a relic takes one from its wizard with the blow that stops its cast
        /// (LoseArcanaRelicOnHurtChance), and the loss is here before the word of the blow (moments-random-fight 2026-12-31_20-08-52, 33.7 s).</summary>
        internal static Player.SkillState? CastBy(Player wizard, int skill, ushort press)
        {
            if (skill < 0 || skill >= InputState.Skills || skill >= wizard.assignedSkills.Length) return null;
            int slot = wizard.playerID;
            return slot >= 0 && slot < NetManager.MaxSlots && _by[slot, skill] is Player.SkillState cast && ReferenceEquals(cast.parent, wizard) && RefusedCounts.Of(slot, skill).Press == press
                ? cast : wizard.assignedSkills[skill];
        }

        /// <summary>The button of the last cast of this arcana, also if its wizard has lost it since; -1: none.</summary>
        internal static int ButtonOf(Player.SkillState arcana)
        {
            int now = Array.IndexOf(arcana.parent.assignedSkills, arcana), slot = arcana.parent.playerID;
            for (int skill = 0; now < 0 && slot >= 0 && slot < NetManager.MaxSlots && skill < InputState.Skills; skill++)
                if (ReferenceEquals(_by[slot, skill], arcana)) return skill;
            return now;
        }

        /// <summary>The last cast of this arcana that began here.</summary>
        internal static CastId LastCast(int slot, int skill) => slot < 0 || slot >= NetManager.MaxSlots || skill < 0 || skill >= InputState.Skills
            ? default(CastId) : new CastId { Skill = skill, Press = RefusedCounts.Of(slot, skill).Press, Number = Numbers.InAByte(RefusedCounts.Of(slot, skill).Last) };

        /// <summary>The number of the last cast of this arcana, the same on every screen. 0 for one that no button has.</summary>
        internal static ushort CastNumber(Player.SkillState arcana)
        {
            var cast = LastCast(arcana.parent.playerID, Array.IndexOf(arcana.parent.assignedSkills, arcana));
            return HunterNumbers.Cast(cast.Press, cast.Number);
        }

        // The harness compares every one of them between the screens.
        private static void Note(string category, string text)
        {
#if DEBUG
            Plugin.Log.LogInfo(text);
#else
            ThrottledLog.Info(category, text);
#endif
        }

        // Not before the relics had their turn: some roll on one screen only.
        private static void CastBegun(Player.SkillState __instance)
        {
            if (_running == null || !ReferenceEquals(_running.Who, __instance)) return;
            var rolls = RollsOf(__instance);
            if (rolls != null) _running.Begin(rolls);
        }

        // A key that goes down now is sent at the end of this frame, with the next number.
        internal static ushort LastPress(int slot, int skill)
        {
            if (slot == NetManager.OwnSlot)
            {
                string button = InputCapture.GameplayActions[skill];
                if (OwnActionPrediction.RepeatsDown(button)) return OwnActionPrediction.RepeatedSeq;
                if (OwnActionPrediction.StartsAnew == skill) return NetManager.NextInputSeq;
                if (InputCapture.AnyPlayerButtonDown(button)) return NetManager.NextInputSeq;
            }
            return NetManager.LastPress(slot, skill);
        }

        // The roll says how many poses to go on from the last one, so the last one must be the same too. A screen can have missed some.
        private static void IdleBegins(object __instance, ref int ___animIndex, int ___animCount)
        {
            if (NetManager.SessionActive && Link(__instance.GetType()).GetValue(__instance) is FSM fsm
                && EnemyStateSync.StateNumber(fsm, out _, out byte seq)) ___animIndex = seq % ___animCount;
        }

        private static void StateBegun(FSM __instance)
        {
            if (NetManager.SessionActive && __instance.currentState is object state && EnemyStateSync.StateNumber(__instance, out _, out _)
                && IsRolling(state.GetType())) RollsOf(state);
        }

        private static bool IsRolling(Type state)
        {
            if (!_rolling.TryGetValue(state, out bool rolls))
                _rolling[state] = rolls = _enemyStates.Any(t => t.IsAssignableFrom(state));
            return rolls;
        }

        private static AttackRolls? RollsOf(object who)
        {
            _owners.TryGetValue(who, out var owner);
            if (who is MonoBehaviour thing) return (owner ?? Standing(thing))?.Rolls;
            if (who is Player.SkillState || who is Item) return owner?.Rolls;
            if (owner == null)
            {
                // A coroutine keeps the dice of the use that started it, also when the next one has begun.
                object? link = Link(who.GetType()).GetValue(who);
                owner = new Owner { Fsm = link as FSM };
                if (owner.Fsm == null)
                {
                    var starter = link == null ? null : RollsOf(link);
                    if (starter == null) return null;
                    owner.Rolls = AttackRolls.OfThing(starter.SeedFor(who.GetType().Name), 0);
                    starter.Rolled(who.GetType().Name);
                }
                // A wizard's minion or turret has the dice of the cast that created it until it has a number as enemies have.
                else if (AccessTools.Field(who.GetType(), "parent").GetValue(who) is MonoBehaviour helper
                    && RollsOf(helper) is AttackRolls created)
                    owner.Rolls = AttackRolls.OfThing(created.SeedFor(who.GetType().Name), 0);
                _owners[who] = owner;
            }
            // What a state still does after the enemy has left it belongs to the use before.
            if (owner.Fsm != null && ReferenceEquals(owner.Fsm.currentState, who)
                && (owner.Rolls == null || !IsLeaving(owner.Fsm))
                && EnemyStateSync.StateNumber(owner.Fsm, out int id, out byte seq) && (id != owner.Id || seq != owner.StateSeq))
            {
                owner.Id = id;
                owner.StateSeq = seq;
                owner.Rolls = AttackRolls.OfEnemy(id, seq, who.GetType().Name);
                Note("attack-dice-enemy", $"[AttackDice] enemy {id} {who.GetType().Name}: use {seq}");
            }
            return owner.Rolls;
        }

        // What a state does as it is left belongs to it too, but the host has counted the next one by then, and a guest whose copy dies has not: the
        // ring of blocks of a super coffin that was killed in its jump lay another way on the guests each time (enemies-super-1 2026-12-28_03-12-33, 73.4 s).
        private static bool IsLeaving(FSM fsm) => !string.IsNullOrEmpty(fsm.nextStateName);

        // An enemy that rolls as it appears has its id, what belongs to the level its place.
        private static Owner? Standing(MonoBehaviour thing)
        {
            string name = thing.GetType().Name;
            AttackRolls rolls;
            if (thing is OrbRevolveFamiliar)
            {
                var id = thing.GetComponent<EnemyNetId>();
                if (id == null) return null;
                rolls = AttackRolls.OfEnemy(id.Id, 0, name);
            }
            else if (thing is NpcWizard) rolls = new AttackRolls(PlaceSeed.Of(name, 0f, 0f)); // there is one, and it walks
            else if (thing is ProjectileHazard)
                rolls = new AttackRolls(PlaceSeed.Of(name, thing.transform.position.x, thing.transform.position.y));
            else return null;
            return _owners[thing] = new Owner { Rolls = rolls };
        }

        // From a coroutine to its state, from an enemy's state to its FSM.
        private static FieldInfo Link(Type type)
        {
            if (!_links.TryGetValue(type, out var field))
                _links[type] = field = AccessTools.Field(type, type.Name[0] == '<' ? "$this" : "fsm");
            return field;
        }
    }
}
