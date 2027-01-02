using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A guest's screen acts at once, and the host refuses a press that its wizard met in a stun. What the cast sent out goes on by
    // itself all the same: the channel of air of a dash burst a second time 0.14 s later (relics-duel-4 2026-12-28_00-37-28, 78.3 s).
    // LateShots takes back the shots and the things of CastThings for such a press. Here are those that only a refused cast may lose,
    // for the game keeps no field that names them, or a blow does not stop them.
    // The new one is noted where it wakes, while the method that makes it runs: no search of the scene, and no garbage for a cast that
    // stands. Some kinds have no Awake: their Start comes a moment after the method, and belongs to the wizard whose method made
    // that kind in this frame or the one before.
    [ModFeature]
    internal static class RefusedThings
    {
        // Every dash that leaves something in the world, and the decoy dash. Not here: what the wizard wears after its cast
        // (wings, shields, auras), which changes its numbers as well; what carries the wizard's own move (FlamePunch, FlameLeap,
        // EarthRebound, VineJumpWhip) and ends with it (not the block of Frost Block: a blow only lets it off the wizard);
        // what is of a pool (VinePull); and what only Update makes, or a basic arcana.
        private struct Maker
        {
            internal readonly Type State;
            internal readonly string Method;
            internal readonly Type[] Makes;

            internal Maker(Type state, string method, params Type[] makes)
            {
                State = state;
                Method = method;
                Makes = makes;
            }
        }

        private static readonly Maker[] Makers =
        {
            // By their own kinds: a thing is known by its exact one, and there is no ward that is only a Ward.
            new Maker(typeof(Player.BaseWardState), nameof(Player.BaseWardState.CreateWard), typeof(FireWard), typeof(WaterWard), typeof(EarthWard),
                typeof(WindWard), typeof(LightningWard), typeof(ChaosWard)),
            new Maker(typeof(Player.UseBaseMinion), nameof(Player.UseBaseMinion.SummonMinion), typeof(FireMinion), typeof(WaterMinion), typeof(EarthMinion),
                typeof(WindMinion), typeof(LightningMinion), typeof(ChaosMinion)),
            // The other helpers. WizardHelpers would wait two seconds for the host's (soak-versus-4p 2026-12-29_22-02-09, 79.4 and 158.8 s).
            new Maker(typeof(Player.UseSeekers), nameof(Player.UseSeekers.CreateSeeker), typeof(FlameSeeker), typeof(IceSeeker), typeof(EarthSeeker), typeof(WindSeeker), typeof(ThunderSeeker)),
            new Maker(typeof(Player.PhantomMageDash), nameof(Player.PhantomMageDash.OnEnter), typeof(PhantomMage)),
            new Maker(typeof(Player.VineDash), nameof(Player.VineDash.SpawnDrill), typeof(EarthDrillProjectile)),
            new Maker(typeof(Player.DashState), nameof(Player.DashState.OnEnter), typeof(AirChannel), typeof(WindSlam)),
            new Maker(typeof(Player.AirTrapDash), nameof(Player.AirTrapDash.OnExit), typeof(AirSlideTrap), typeof(WindBurst)), // the blow that ends the dash sets it, with a burst that names nobody
            new Maker(typeof(Player.ChainedDash), nameof(Player.ChainedDash.CreateChain), typeof(ChainedDashOrb)),
            new Maker(typeof(Player.ChaosCloneDash), nameof(Player.ChaosCloneDash.CreateDashAttack), typeof(ChaosDashAttack)),
            new Maker(typeof(Player.ChaosCloneDash), nameof(Player.ChaosCloneDash.CreateClone), typeof(ChaosClone)),
            new Maker(typeof(Player.EarthDashState), nameof(Player.EarthDashState.OnEnter), typeof(EarthWave)),
            new Maker(typeof(Player.FireDashState), nameof(Player.FireDashState.OnEnter), typeof(FireWall)),
            // They strike nobody, and burst by themselves 0.23 s after the dash began (moments-versus 2026-12-29_03-08-54, 55.5 s, on both guests).
            // The wizard has one pair for good, which begins nothing as it is made: read from its field with each cast (ByField).
            new Maker(typeof(Player.FrostWingDash), nameof(Player.FrostWingDash.CreateWings), typeof(FrostWing)),
            new Maker(typeof(Player.FireMineDash), nameof(Player.FireMineDash.OnEnter), typeof(FireMine)),
            new Maker(typeof(Player.IceDashState), nameof(Player.IceDashState.CreateIceDecoy), typeof(IceDecoy)),
            new Maker(typeof(Player.LightningShadowDash), nameof(Player.LightningShadowDash.OnEnter), typeof(LightningShadow)),
            new Maker(typeof(Player.MagmaBombDash), nameof(Player.MagmaBombDash.OnEnter), typeof(MagmaBomb)),
            new Maker(typeof(Player.PoisonDash), nameof(Player.PoisonDash.CreatePoisonBomb), typeof(PoisonBomb)),
            new Maker(typeof(Player.SlicingFieldDash), nameof(Player.SlicingFieldDash.OnEnter), typeof(SlicingBarrageField)),
            new Maker(typeof(Player.UseAirTrailState), nameof(Player.UseAirTrailState.OnEnter), typeof(AirTrail)),
            new Maker(typeof(Player.WaterDash), nameof(Player.WaterDash.CreateWaterBall), typeof(WaterBallProjectile)),
            new Maker(typeof(Player.SummonDecoyDash), nameof(Player.SummonDecoyDash.OnEnter), typeof(DecoyDash)),
            // A copy of the wizard and a fist that go on by themselves: they stayed on a guest after a refusal (refused-sweep on
            // combined-444). Noted as they are made, so also when an earlier cast was a moment before.
            new Maker(typeof(Player.UseChaosDrop), nameof(Player.UseChaosDrop.CreateDropClone), typeof(ChaosDropClone)),
            new Maker(typeof(Player.UseChaosLunge), nameof(Player.UseChaosLunge.CreateLungeClone), typeof(ChaosLungeClone)),
            new Maker(typeof(Player.FreezingLungeState), nameof(Player.FreezingLungeState.CreateFreezingLunge), typeof(FreezingLungeFist)),
            // Arcana: what strikes or stands by itself once made. A refused cast comes this far only on a slow line.
            new Maker(typeof(Player.CircleStrikeState), nameof(Player.CircleStrikeState.CreateAquaVortex), typeof(AquaVortex)),
            new Maker(typeof(Player.SummonIceSwordState), nameof(Player.SummonIceSwordState.ExecuteSkill), typeof(IceSword)),
            new Maker(typeof(Player.SummonLightningStormState), nameof(Player.SummonLightningStormState.OnEnter), typeof(LightningStorm)),
            new Maker(typeof(Player.SummonMeteorStrikeState), nameof(Player.SummonMeteorStrikeState.CreateMeteorStrike), typeof(MeteorStrike)),
            new Maker(typeof(Player.SummonMeteorStrikeState), nameof(Player.SummonMeteorStrikeState.CreateMeteorCloud), typeof(MeteorRainCloud)),
            new Maker(typeof(Player.SummonStoneWallState), nameof(Player.SummonStoneWallState.OnEnter), typeof(StoneWall)),
            new Maker(typeof(Player.SummonTornadoState), nameof(Player.SummonTornadoState.SpawnTornado), typeof(Tornado)),
            new Maker(typeof(Player.SummonTumbleFistState), nameof(Player.SummonTumbleFistState.CreateTumbleFist), typeof(TumbleFist)),
            new Maker(typeof(Player.UseAeroRing), nameof(Player.UseAeroRing.ExecuteSkill), typeof(AeroRing)),
            new Maker(typeof(Player.UseAquaBlitz), nameof(Player.UseAquaBlitz.CreateAquaBlitz), typeof(AquaBlitzBall)),
            new Maker(typeof(Player.UseBlazingBlitz), nameof(Player.UseBlazingBlitz.CreateFlamePillar), typeof(FirePillar)),
            new Maker(typeof(Player.UseChaosBeam), nameof(Player.UseChaosBeam.CreateChaosBeamOrb), typeof(ChaosBeamOrb)),
            new Maker(typeof(Player.UseChaosLunge), nameof(Player.UseChaosLunge.CreateChaosLunge), typeof(ChaosLunge)),
            new Maker(typeof(Player.UseChaosNullifier), nameof(Player.UseChaosNullifier.ExecuteSkill), typeof(ChaosNullifier)),
            new Maker(typeof(Player.UseChessPiece), nameof(Player.UseChessPiece.CreateChessPiece), typeof(ChessPiece)),
            new Maker(typeof(Player.UseCreepingTendril), nameof(Player.UseCreepingTendril.CreateCreepingTendril), typeof(CreepingTendril)),
            new Maker(typeof(Player.UseDragonBreath), nameof(Player.UseDragonBreath.CreateDragonBreath), typeof(DragonBreath)),
            new Maker(typeof(Player.UseDragonGrade), nameof(Player.UseDragonGrade.CreateChaos), typeof(DragonGrade)),
            new Maker(typeof(Player.UseDragonGrade), nameof(Player.UseDragonGrade.CreateBlast), typeof(DragonBreath)),
            new Maker(typeof(Player.UseDragonGrade), nameof(Player.UseDragonGrade.CreateDive), typeof(DragonStomp)),
            new Maker(typeof(Player.UseDragonGrade), nameof(Player.UseDragonGrade.CreateSurge), typeof(AquaDragon)),
            new Maker(typeof(Player.UseEarthJump), nameof(Player.UseEarthJump.CreateEarthExplosion), typeof(EarthExplosion), typeof(UnstableGround)),
            new Maker(typeof(Player.UseFireBeam), nameof(Player.UseFireBeam.CreateFireBeam), typeof(FireBeam)),
            new Maker(typeof(Player.UseFireBlastState), nameof(Player.UseFireBlastState.ExecuteSkill), typeof(FireBlast)),
            new Maker(typeof(Player.UseFlameLeap), nameof(Player.UseFlameLeap.CreateFireWall), typeof(FireWall)),
            new Maker(typeof(Player.UseFlameLeap), nameof(Player.UseFlameLeap.CreateFlamePillar), typeof(FirePillar)),
            new Maker(typeof(Player.UseFlameSwirl), nameof(Player.UseFlameSwirl.CreateFlameSwirl), typeof(FlameSwirl)),
            new Maker(typeof(Player.UseFrostBlock), nameof(Player.UseFrostBlock.CreateFrostBlock), typeof(FrostBlock)), // it bursts 0.6 s later all the same
            new Maker(typeof(Player.UseFrostBlock), nameof(Player.UseFrostBlock.CreateIceTrap), typeof(IceTrap)),
            new Maker(typeof(Player.UseFrostSwing), nameof(Player.UseFrostSwing.CreateFrostSwing), typeof(FrostSwing)),
            new Maker(typeof(Player.UseHeroicLeap), nameof(Player.UseHeroicLeap.CreateTornado), typeof(Tornado)),
            new Maker(typeof(Player.UseMortalCoil), nameof(Player.UseMortalCoil.InitMortalCoil), typeof(MortalCoil)),
            new Maker(typeof(Player.UseMortalCoil), nameof(Player.UseMortalCoil.CreateChaosStorm), typeof(ChaosCircle)),
            new Maker(typeof(Player.UseLightningFist), nameof(Player.UseLightningFist.OnEnter), typeof(LightningFist)),
            new Maker(typeof(Player.UsePentaVortex), nameof(Player.UsePentaVortex.ExecuteFireAttack), typeof(CircleBurner)),
            new Maker(typeof(Player.UsePentaVortex), nameof(Player.UsePentaVortex.CreateEarthExplosion), typeof(EarthExplosion)),
            new Maker(typeof(Player.UsePentaVortex), nameof(Player.UsePentaVortex.CreateLightningBurst), typeof(LightningStrike), typeof(LightningBurst)),
            new Maker(typeof(Player.UsePentaVortex), nameof(Player.UsePentaVortex.ExecuteIceAttack), typeof(FrostFanProjectile)),
            new Maker(typeof(Player.UsePhantomArchers), nameof(Player.UsePhantomArchers.CreateArcher), typeof(PhantomArcher)),
            new Maker(typeof(Player.UsePhantomKnights), nameof(Player.UsePhantomKnights.ExecuteSkill), typeof(PhantomKnight)),
            new Maker(typeof(Player.UsePhantomLancers), nameof(Player.UsePhantomLancers.ExecuteSkill), typeof(PhantomLancer)),
            new Maker(typeof(Player.UsePhantomSummoners), nameof(Player.UsePhantomSummoners.CreateSummoner), typeof(PhantomSummoner)),
            new Maker(typeof(Player.UsePiercingShock), nameof(Player.UsePiercingShock.CreatePiercingShock), typeof(PiercingShock)),
            new Maker(typeof(Player.UsePiercingShock), nameof(Player.UsePiercingShock.CreateLightningStrike), typeof(LightningStrike)),
            new Maker(typeof(Player.UsePiercingShock), nameof(Player.UsePiercingShock.CreateLightningStream), typeof(LightningStream)),
            new Maker(typeof(Player.UsePlantBarrage), nameof(Player.UsePlantBarrage.CreatePlantBarrage), typeof(PlantBarrage)),
            // A burst goes off by itself a moment after it is made. The leap ends in one, also when a blow ends it (refused-sweep-fire
            // 2026-12-28_12-24-59: "a fire blast 0.00 s" on both guests).
            new Maker(typeof(Player.UseRisingDragon), nameof(Player.UseRisingDragon.StopVortexEffects), typeof(FlameBurst)),
            // One without damage is found by nobody else: it stood on both guests, and not on the host (moments-3 2026-12-29_01-30-36, shot.press.death.guest).
            new Maker(typeof(Player.UseFlameWolf), nameof(Player.UseFlameWolf.OnTargetHit), typeof(FlameBurst)),
            new Maker(typeof(Player.UseFlameWolf), nameof(Player.UseFlameWolf.CreateAttackBurst), typeof(FlameBurst)),
            new Maker(typeof(Player.FireDashState), nameof(Player.FireDashState.CreateBurst), typeof(FlameBurst)),
            new Maker(typeof(Player.UseBlazingBlitz), nameof(Player.UseBlazingBlitz.CreateUltBurst), typeof(FlameBurst)),
            new Maker(typeof(Player.UseFireBombard), nameof(Player.UseFireBombard.CreateThrownFireball), typeof(FlameBurst)),
            new Maker(typeof(Player.UseRisingDragon), nameof(Player.UseRisingDragon.OnEnter), typeof(FlameBurst)),
            new Maker(typeof(Player.UseFrostSurf), nameof(Player.UseFrostSurf.BurstAttack), typeof(IceBurst)),
            new Maker(typeof(Player.UseVineJump), nameof(Player.UseVineJump.OnKickHit), typeof(EarthBurst)),
            new Maker(typeof(Player.UseElectricAura), nameof(Player.UseElectricAura.CreateGroundShock), typeof(LightningBurst)),
            new Maker(typeof(Player.UseMagSphere), nameof(Player.UseMagSphere.OnEnter), typeof(LightningBurst), typeof(MagSphere)), // the field strikes nobody, but bends shots for seconds
            new Maker(typeof(Player.UsePiercingShock), nameof(Player.UsePiercingShock.HandleLightningStreams), typeof(LightningBurst)),
            new Maker(typeof(Player.UseThunderDrop), nameof(Player.UseThunderDrop.Update), typeof(LightningBurst), typeof(ThunderBlast)),
            new Maker(typeof(Player.UseVoltSplinter), nameof(Player.UseVoltSplinter.OnEnter), typeof(LightningBurst)),
            new Maker(typeof(Player.UseShatterStone), nameof(Player.UseShatterStone.StartSkillPrep), typeof(ShatterStone)),
            new Maker(typeof(Player.UseShockLace), nameof(Player.UseShockLace.ExecuteSkill), typeof(ShockLace)),
            new Maker(typeof(Player.UseShockNova), nameof(Player.UseShockNova.CreateShockNova), typeof(ShockNova)),
            new Maker(typeof(Player.UseShockWhip), nameof(Player.UseShockWhip.CreateThunderBlast), typeof(ThunderBlast)),
            new Maker(typeof(Player.UseShockWhip), nameof(Player.UseShockWhip.CreateGroundShock), typeof(LightningStrike), typeof(LightningBurst)),
            new Maker(typeof(Player.UseSlicingBarrage), nameof(Player.UseSlicingBarrage.CreateSlicingBarrage), typeof(SlicingBarrage)),
            new Maker(typeof(Player.UseThunderAnchor), nameof(Player.UseThunderAnchor.ExecuteSkill), typeof(ThunderAnchor)),
            new Maker(typeof(Player.UseThunderDrop), nameof(Player.UseThunderDrop.OnEnter), typeof(LightningStrike)),
            new Maker(typeof(Player.UseThunderDrop), nameof(Player.UseThunderDrop.CreateThunderJavelin), typeof(ThunderJavelin)),
            new Maker(typeof(Player.UseTornadoKick), nameof(Player.UseTornadoKick.CreateTornado), typeof(TornadoKickBase)),
            new Maker(typeof(Player.UseVoidShift), nameof(Player.UseVoidShift.CreateVoidShift), typeof(VoidShift)),
            new Maker(typeof(Player.UseVortexOrbital), nameof(Player.UseVortexOrbital.CreateVortexOrbital), typeof(VortexOrbital)),
            new Maker(typeof(Player.UseVortexWave), nameof(Player.UseVortexWave.ExecuteSkill), typeof(VortexWave)),
            new Maker(typeof(Player.UseWaterBlast), nameof(Player.UseWaterBlast.CreateWaterBlast), typeof(WaterBlast)),
            new Maker(typeof(Player.UseWaterSlam), nameof(Player.UseWaterSlam.ThrowVortexBomb), typeof(AquaVortexBomb)),
            new Maker(typeof(Player.UseWhirlingAxe), nameof(Player.UseWhirlingAxe.CreateWhirlingAxe), typeof(WhirlingAxe)),
            new Maker(typeof(Player.UseWindSlam), nameof(Player.UseWindSlam.CreateWindSlam), typeof(WindSlam)),
        };

        private static readonly HashSet<Type> RowKinds = new HashSet<Type>(Makers.SelectMany(m => m.Makes));

        // Kinds of the game's pool. A thing of a pool is handed out again: it goes back its own way and is never destroyed, or every
        // 18th meteor of this screen would throw from then on. refused-sweep fails for a pooled kind that is not here.
        private static readonly Dictionary<Type, Action<Component>> PutBack = new Dictionary<Type, Action<Component>>
        {
            { typeof(MeteorStrike), it => ((MeteorStrike)it).Reset() },
            { typeof(BlizzardIcicle), it => it.gameObject.SetActive(false) }, // as the end of its fall does
            { typeof(FrostWing), it => it.gameObject.SetActive(false) }, // the next cast spreads the same pair (Before), and their burst is an event of that picture
        };

        // Kinds that are told what they are by this method. One of a pool wakes only once, and a meteor rain has no Awake.
        private static readonly Dictionary<Type, string> BornBy = new Dictionary<Type, string>
        {
            { typeof(MeteorStrike), "Initialize" }, { typeof(BlizzardIcicle), "Emit" },
            // Its own Start is where it goes off, too late to take it back.
            { typeof(FlameBurst), "Awake" },
        };

        // What the burst is that a minion makes as it begins, before the minion itself is noted.
        private static readonly Type[] SpawnBurst = { typeof(FlameBurst) };

        // The doves of the magician's relic, which come out as the cast begins. A guest's enemy waits for the host's word: those of a refused cast stood there
        // without moving until the end of the floor, on both guests' screens (playthrough-earth 2026-12-29_20-50-34, 984.4 s).
        private static readonly Type[] Doves = { typeof(Dove) }, Wind = { typeof(WindBurst) };

        private static void RelicBegins(Player.SkillState __0, out Making __state)
        {
            __state = _now;
            _now = NetManager.IsConnected && Watched(__0?.parent) ? new Making { Wizard = __0!.parent, State = __0, Makes = Doves } : default(Making);
        }

        // MoveSpeedUpPerCD shows a burst of wind as a cast begins.
        private static void SpeedBegins(Player.SkillState __0, out Making __state)
        {
            __state = _now;
            _now = NetManager.IsConnected && Watched(__0?.parent) ? new Making { Wizard = __0!.parent, State = __0, Makes = Wind } : default(Making);
        }

        // The one whose method runs just now.
        internal struct Making
        {
            internal CastId Cast; // unknown: the last one of the arcana
            internal Player? Wizard;
            internal Player.SkillState? State;
            internal Type[] Makes;
            internal object? By;  // the thing that makes it, null: the cast itself
            internal int Nth;     // of a cast that works in steps, from 1; 0 = not known
        }

        // One that is still to start.
        private struct Due
        {
            internal Making By;
            internal Type Kind;
            internal int Frame;
        }

        private static readonly Dictionary<System.Reflection.MethodBase, Type[]> _makes = new Dictionary<System.Reflection.MethodBase, Type[]>();
        private static readonly HashSet<Type> _atStart = new HashSet<Type>();   // no Awake: noted when they start
        private static readonly List<Due> _due = new List<Due>();
        private static Making _now;
        private static UnfiredShots<CastThings.Thing>[] _things = New();

        internal static IEnumerable<Type> Kinds => Makers.SelectMany(m => m.Makes).Concat(CastMakers.Kinds).Distinct(); // for RefusedSounds and refused-sweep
#if DEBUG
        internal static bool GoesBack(Type kind) => PutBack.ContainsKey(kind);
        internal static readonly int[] Made = new int[NetManager.MaxSlots], TakenBack = new int[NetManager.MaxSlots]; // for stun-edge
#endif

        private const int MostThings = 256; // in 2 s: a blizzard or a storm of meteors makes more than the 24 of a volley

        private static UnfiredShots<CastThings.Thing>[] New()
        {
            var all = new UnfiredShots<CastThings.Thing>[NetManager.MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new UnfiredShots<CastThings.Thing>(MostThings);
            return all;
        }

#if DEBUG
        private const float BlastSec = 1f;

        // A blast is not one of the things that are noted. After the word, in the quiet room of refused-sweep, it can only be of the refused cast:
        // a Flame Buster that was taken back burst, on both guests' screens (refused-sweep-fire 2026-12-28_10-33-02, 193.3 s). In the grid (moments) the
        // wizard casts on: a blast is not noted if that wizard has begun a fire arcana since, with a press that was not refused.
        private static bool CastsFireSince(Refused one)
        {
            var arcana = GameController.playerScripts[one.Slot]?.assignedSkills;
            for (int i = 0; arcana != null && i < arcana.Length; i++)
            {
                if (arcana[i] == null || arcana[i].element != ElementType.Fire) continue;
                var cast = AttackDice.LastCast(one.Slot, i);
                if (cast.IsKnown && (short)(cast.Press - one.Press) > 0 && !_refused.Exists(r => r.Slot == one.Slot && r.Skill == i && r.Press == cast.Press)) return true;
            }
            return false;
        }

        // What calls FireExplosion.SpawnExplosion. Counted without its maker, the blasts of a friend's accepted meteor storm were laid to every refused cast of
        // that second: 7 stretches of the good mod failed by it (moments-random-refused 2026-12-28_15-34-31, 15-41-33).
        private const string Blasts = "Boss.PlayFireEffect CircleBurner.FixedUpdate CombustionWave.ActivateWave FireArc.OnTargetHit FireArc.ResetProjectile FireBomb.FixedUpdate "
            + "FireBoomerang.ResetProjectile FireBoss+FireBossFireBarrageState.ShootFireball FireBoss+FireBossFireComboState.CreateFlameCombo FireBoss+FireBossFireDashState.CreateFireBurst "
            + "FireBounce.CreateFireEffect FireMine.ResetProjectile FireMinionProjectile.ResetProjectile FireShuriken.ResetProjectile Fireball.PlayImpact FlakField.PlayFX FlameBurst.Start "
            + "FlameBuster.ResetProjectile FlameKnight+FlameKnightCombustionWaveState.CreateWarning FlameLance.OnLanding FlameLeap.Start FlameReturner.OnTargetHit "
            + "FlameRogue+FlameRogueFlameRushState.CreateBurst FlameTrap.FixedUpdate FlameTrap.Start HomingMissile.OnTargetHit HomingMissile.ResetProjectile MeteorRain.FixedUpdate MeteorStrike.Explode "
            + "MobiusIgnition.Start MobiusIgnitionMarker.TargetHit Player+FireMineDash.OnEnter Player+UseBlazingBlitz.CreateUltBurst Player+UseBlazingBlitz.Update Player+UseFireBombard.CreateThrownFireball "
            + "Player+UseFlameLeap.OnEnter Player+UseFlameWolf.CreateAttackBurst Player+UseRisingDragon.FixedUpdate ThrownFireTrail.OnLanding ThrownFireball.OnLanding VacuumExplosion.Update "
            + "VacuumFlame.FixedUpdate VacuumFlame.OnTargetHit";

        private static object? _blastBy;
        private static void BlastBegins(object __instance) => _blastBy = __instance;
        private static void BlastEnds() => _blastBy = null;

        // Null: nobody knows whose it is.
        private static bool? IsOf(object maker, Refused one)
        {
            if (maker is Boss || maker is Enemy.SkillState) return false;
            CastId cast;
            int slot;
            if (maker is Player.SkillState arcana)
            {
                slot = arcana.parent.playerID;
                cast = AttackDice.LastCast(slot, Array.IndexOf(arcana.parent.assignedSkills, arcana));
            }
            else if (RefusedAttacks.TryMaker(maker, out var wizard, out _, out cast)) slot = wizard!.playerID;
            else
            {
                // A barrel that explodes: laid to a wind slash of the host's wizard (roles 2027-01-01_03-37-02).
                if (maker is ElementalBurst burst && burst.attack?.atkInfo?.skillID?.StartsWith("Hazard", StringComparison.Ordinal) == true) return false;
                // A basic arcana is refused by nobody and noted nowhere: a friend's Fire Bounce was laid to this wizard's refused dash (moments-random 2026-12-28_23-41-47, stretch 24).
                var by = maker is Projectile shot ? shot.parentEntity as Player : null;
                string? basic = by != null ? by.assignedSkills[0]?.skillID : null;
                bool isBasic = basic != null && ((Projectile)maker).attackBox?.atkInfo?.skillID == basic;
                if (by != null && (by.playerID != one.Slot || isBasic)) return false;
                return null;
            }
            return one.Slot == slot && one.Skill == cast.Skill && one.Press == cast.Press && (one.Later || cast.Number == one.Number);
        }

        // The wings of a Frost Wing Dash burst as their picture ends: those of a refused cast must not (refused-FrostWingDash).
        private static void NoteWings(FrostWing __instance)
        {
            foreach (var one in _refused)
            {
                var arcana = GameController.playerScripts[one.Slot]?.assignedSkills;
                if (arcana == null || !(arcana[one.Skill] is Player.FrostWingDash dash) || dash.frostWing != __instance) continue;
                NoteAfterTheWord(one.Slot, AttackDice.LastCast(one.Slot, one.Skill), "the burst of the wings");
                return;
            }
        }

        private static void NoteBlast()
        {
            foreach (var one in _refused)
                if (Time.unscaledTime - one.At < BlastSec && ((_blastBy == null ? null : IsOf(_blastBy, one)) ?? !CastsFireSince(one)))
                {
                    AfterTheWord.Add($"a fire blast {Time.unscaledTime - one.At:F2} s, by {(_blastBy == null ? "something unknown" : _blastBy.GetType().Name)}");
                    return;
                }
        }
#endif

        // In parts: there are over a hundred.
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            foreach (var one in Makers)
                yield return () => Watch(h, one);
            foreach (var kind in Makers.SelectMany(m => m.Makes).Concat(Doves).Distinct())
                yield return () => Watch(h, kind, _births);
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(MagicianHat), nameof(MagicianHat.OnSkillEnter)),
                prefix: new HarmonyMethod(typeof(RefusedThings), nameof(RelicBegins)), postfix: new HarmonyMethod(typeof(RefusedThings), nameof(After)), finalizer: new HarmonyMethod(typeof(RefusedThings), nameof(GivesBack)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(MoveSpeedUpPerCD), nameof(MoveSpeedUpPerCD.OnSkillUse)),
                prefix: new HarmonyMethod(typeof(RefusedThings), nameof(SpeedBegins)), postfix: new HarmonyMethod(typeof(RefusedThings), nameof(After)), finalizer: new HarmonyMethod(typeof(RefusedThings), nameof(GivesBack)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(FireMinion), nameof(FireMinion.PlaySpawnEffect)),
                prefix: new HarmonyMethod(typeof(RefusedThings), nameof(SpawnBegins)), postfix: new HarmonyMethod(typeof(RefusedThings), nameof(After)), finalizer: new HarmonyMethod(typeof(RefusedThings), nameof(GivesBack)));
#if DEBUG
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(FrostWing), nameof(FrostWing.EndAnim)), postfix: new HarmonyMethod(typeof(RefusedThings), nameof(NoteWings)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(FireExplosion), nameof(FireExplosion.Explode)), postfix: new HarmonyMethod(typeof(RefusedThings), nameof(NoteBlast)));
            foreach (string each in Blasts.Split(' '))
            {
                string blast = each;
                yield return () =>
                {
                    int dot = blast.IndexOf('.');
                    var type = typeof(Player).Assembly.GetType(blast.Substring(0, dot));
                    var method = type == null ? null : AccessTools.DeclaredMethod(type, blast.Substring(dot + 1));
                    if (method == null) throw new MissingMethodException(blast);
                    h.Patch(method, prefix: new HarmonyMethod(typeof(RefusedThings), nameof(BlastBegins)), finalizer: new HarmonyMethod(typeof(RefusedThings), nameof(BlastEnds)));
                };
            }
#endif
        }

        private static void Watch(Harmony h, Maker one)
        {
            var maker = AccessTools.DeclaredMethod(one.State, one.Method) ?? throw new MissingMethodException(one.State.Name, one.Method);
            _makes[maker] = one.Makes;
            h.Patch(maker, prefix: new HarmonyMethod(typeof(RefusedThings), nameof(Before)),
                postfix: new HarmonyMethod(typeof(RefusedThings), nameof(After)), finalizer: new HarmonyMethod(typeof(RefusedThings), nameof(GivesBack)));
        }

        private const int InlinedBelow = 20; // bytes of IL, Mono's limit

        private static void Watch(Harmony h, Type kind, HashSet<System.Reflection.MethodBase> births)
        {
            // One with neither Awake nor Start is read from its state's field (ByField).
            var birth = BornBy.TryGetValue(kind, out string told) ? AccessTools.Method(kind, told) ?? throw new MissingMethodException(kind.Name, told)
                : Declared(kind, nameof(BlizzardIcicle.Awake));
            // Told by name, the game calls it itself: a small one Mono writes into its caller, and the patch is never run. MeteorRain.SetSkillInfo,
            // 15 bytes, was: no rain was ever noted, and it burst on a guest's screen after its cast was refused (refused-sweep-fire 2026-12-28_10-33-02).
            if (told != null && birth!.GetMethodBody()?.GetILAsByteArray().Length < InlinedBelow)
                throw new InvalidOperationException($"{kind.Name}.{told} is small enough to be written into its caller: note what it makes in another way");
            if (birth == null && (birth = Declared(kind, nameof(ChaosCircle.Start))) != null) _atStart.Add(kind);
            // The row of the wings stood here for a day and noted nothing (738).
            if (birth == null && !ByField.ContainsKey(kind)) throw new InvalidOperationException($"nothing sees a {kind.Name} begin, so its row notes nothing: name its field in ByField");
            if (birth != null && births.Add(birth)) h.Patch(birth, postfix: new HarmonyMethod(typeof(RefusedThings), nameof(Born)));
        }

        private static System.Reflection.MethodInfo? Declared(Type kind, string name)
        {
            for (Type? type = kind; type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            {
                var method = AccessTools.DeclaredMethod(type, name);
                if (method != null) return method;
            }
            return null;
        }

        // What the host refused a moment ago. Some of it is only made, or only starts, after that: the orb that a chained dash
        // leaves where the blow ends it (refused-sweep on combined-449).
        private struct Refused
        {
            internal int Number; // of the cast with this press
            internal int Slot, Skill;
            internal ushort Press;
            internal float At, Until;
            internal bool Later; // also what later casts of the press had made
            internal bool Began; // the host's wizard did cast, and was cut before its work
        }

        private const float LateSec = 3f;
        private static readonly List<Refused> _refused = new List<Refused>();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(100, "late things of refused casts", TakeLate);

        /// <summary>A cast begins under the name of one that never was: the refusal was of that one.</summary>
        internal static void NamedAgain(int slot, CastId cast) =>
            _refused.RemoveAll(one => !one.Later && one.Slot == slot && one.Skill == cast.Skill && one.Press == cast.Press && one.Number == cast.Number);

        internal static void TakeLate()
        {
            for (int i = _refused.Count - 1; i >= 0; i--)
            {
                var one = _refused[i];
                if (Time.unscaledTime > one.Until) _refused.RemoveAt(i);
                else Take(one.Slot, one.Skill, one.Press, one.Later, one.Number, one.Began);
            }
        }

        private static void OnSessionEnd()
        {
            _refused.Clear();
            _things = New();
            _due.Clear();
            _now = default(Making);
#if DEBUG
            _blastBy = null;
            AfterTheWord.Clear();
#endif
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            foreach (var things in _things) things.Forget(thing => thing.It == null);
            _due.RemoveAll(due => due.By.Wizard == null);
            CastThings.LetGoOfGone();
        }

        private static bool Watched(Player? wizard) =>
            NetManager.IsConnected && !NetManager.IsHost && wizard != null && wizard.playerID >= 0 && wizard.playerID < _things.Length;

        private static void Before(Player.SkillState __instance, System.Reflection.MethodBase __originalMethod, out Making __state)
        {
            __state = _now;
            // Its wings were taken back with a refused cast. Whatever has become of the session: the game never switches them on again itself.
            if (__instance is Player.FrostWingDash dash && dash.frostWing is FrostWing wings && wings != null && !wings.gameObject.activeSelf) wings.gameObject.SetActive(true);
            // A minion that is made here by the host's word is real there (REVIEW-450, L6).
            _now = Watched(__instance.parent) && !WizardHelpers.Creating
                ? new Making { Wizard = __instance.parent, State = __instance, Makes = _makes[__originalMethod],
                    Nth = StepShots.NumberOf(__instance) } : default(Making);
            // A coroutine of an earlier cast may call it after a newer press (CastMakers): that cast's, not the last one.
            if (_now.Wizard != null && CastMakers.Running != null && RefusedAttacks.TryMaker(CastMakers.Running, out var of, out int skill, out var cast)
                && of == __instance.parent && skill < of!.assignedSkills.Length && of.assignedSkills[skill] == __instance)
                _now.Cast = cast;
        }

        // The game's method threw, so After did not run. Without this the mark would stay for the session, for each later call gives back what it found (O506).
        private static void GivesBack(Exception? __exception, Making __state)
        {
            if (__exception != null) _now = __state;
        }

        private static void After(Making __state)
        {
            var by = _now;
            _now = __state;
            if (by.Wizard == null) return;
            foreach (var kind in by.Makes)
            {
                if (_atStart.Contains(kind))
                {
                    _due.RemoveAll(d => Time.frameCount - d.Frame > 1);
                    _due.Add(new Due { By = by, Kind = kind, Frame = Time.frameCount });
                }
                // It has nothing to note it by but the field that names it.
                else if (ByField.TryGetValue(kind, out var named) && named(by.State!) is Component made && made != null) Note(by, made);
            }
        }

        /// <summary>A thing of a cast makes others now (CastMakers): they are of its cast. Returns what to give EndLater.</summary>
        internal static Making BeginLater(object maker, Type[] makes)
        {
            var was = _now;
            _now = default(Making);
            if (makes.Length > 0 && RefusedAttacks.TryMaker(maker, out var wizard, out int skill, out var cast)
                && Watched(wizard) && skill < wizard!.assignedSkills.Length && wizard.assignedSkills[skill] != null)
                _now = new Making { Wizard = wizard, State = wizard.assignedSkills[skill], Makes = makes, Cast = cast, By = maker };
            return was;
        }

        internal static void EndLater(Making was) => _now = was;

        /// <summary>One that is made later and has no birth that a patch sees.</summary>
        internal static void MadeLater(Component? made)
        {
            if (made != null && _now.Wizard != null && Array.IndexOf(_now.Makes, made.GetType()) >= 0) Note(_now, made);
        }

        /// <summary>Those that are made later are noted as they wake, as the others.</summary>
        internal static void WatchBirths(Harmony h, IEnumerable<Type> kinds)
        {
            foreach (var kind in kinds) Watch(h, kind, _births);
        }

        private static readonly HashSet<System.Reflection.MethodBase> _births = new HashSet<System.Reflection.MethodBase>();

        // Kinds with neither Awake nor Start, so that no patch sees them begin: the field of their arcana that names them.
        private static readonly Dictionary<Type, Func<Player.SkillState, Component?>> ByField = new Dictionary<Type, Func<Player.SkillState, Component?>>
        {
            { typeof(ChaosDashAttack), state => state is Player.ChaosCloneDash dash ? dash.currentDA : null },
            { typeof(FrostWing), state => state is Player.FrostWingDash dash ? dash.frostWing : null },
        };

        private static void Born(Component __instance)
        {
            if (_now.Wizard != null)
            {
                if (Array.IndexOf(_now.Makes, __instance.GetType()) >= 0 && !_atStart.Contains(__instance.GetType())) Note(_now, __instance);
                return;
            }
            if (_due.Count == 0 || !_atStart.Contains(__instance.GetType())) return;
            int nearest = NearestDue(__instance);
            if (nearest >= 0) Note(_due[nearest].By, __instance);
        }

        // The cast that this one, which starts now, is waited for by. -1 = none. Its attack names the wizard. By nearness alone the Wind Slam of the host's charged Dash went to the plain dash of
        // the guest beside it, which waited for one that it never makes, and was taken back with that dash (relics-duel-11 2026-12-31_09-52-32, 62.7 s: 0.04 s for 0.63).
        private static int NearestDue(Component starting)
        {
            int nearest = -1, owner = WizardCategory.SlotOf(starting.GetComponentInChildren<Attack>(true)?.atkInfo?.skillCategory, NetManager.MaxSlots);
            float best = float.MaxValue;
            for (int i = 0; i < _due.Count; i++)
            {
                var due = _due[i];
                if (due.Kind != starting.GetType() || Time.frameCount - due.Frame > 1 || due.By.Wizard == null || owner >= 0 && owner != due.By.Wizard.playerID) continue;
                float far = (due.By.Wizard.transform.position - starting.transform.position).sqrMagnitude;
                if (far < best) { best = far; nearest = i; }
            }
            return nearest;
        }

        // A minion makes a burst in its Start, which is of the cast that summoned it: refused-sweep-fire 2026-12-28_12-24-59, a guest's
        // Fire Minion went out 4 ms after it had started, and the burst lit up all the same. The minion was noted as it woke, so it is
        // known as a maker by now. (It was looked for among those still due to start, where it never is, as Entity has an Awake:
        // the burst was noted by nobody, refused-sweep-fire 12-50-52.)
        private static void SpawnBegins(Component __instance, out Making __state) => __state = BeginLater(__instance, SpawnBurst);

        /// <summary>Guest: a thing that is given its arcana as it is made, by that cast (CastMakers).</summary>
        internal static void Gives(Player wizard, string arcanaID, Component made, CastId cast)
        {
            // Those of the rows are noted as they wake.
            if (!Watched(wizard) || RowKinds.Contains(made.GetType())) return;
            foreach (var state in wizard.assignedSkills)
                if (state != null && state.skillID == arcanaID)
                {
                    Note(new Making { Wizard = wizard, State = state, Cast = cast, By = CastMakers.Running }, made);
                    return;
                }
        }

        private static void Note(Making by, Component made)
        {
            var wizard = by.Wizard!;
            int slot = wizard.playerID, skill = Array.IndexOf(wizard.assignedSkills, by.State);
            if (skill < 0 || skill >= InputState.Skills) return;
            // The birth of one can be told by its own class and by the one below it: the ball of a Water Dash stood here twice, and was ended twice (last-cast 2026-12-30_06-49-01).
            bool again = _things[slot].Take(old => ReferenceEquals(old.It, made), Time.unscaledTime).Exists(old => Time.unscaledTime - old.At < 0.001f);
#if DEBUG
            if (!again) Made[slot]++;
#endif
            var thing = new CastThings.Thing { It = made, Name = made.name.Replace("(Clone)", ""), Skill = by.State!.skillID, At = Time.unscaledTime, By = by.By };
            var cast = by.Cast.IsKnown ? by.Cast : AttackDice.LastCast(slot, skill);
            _things[slot].Fired(thing, skill, -1, 0, 0, Time.unscaledTime, cast, by.Nth - 1);
#if DEBUG
            NoteAfterTheWord(slot, cast, thing.Name);
#endif
            // What it makes later is of this cast too (CastMakers).
            RefusedAttacks.Makes(made, slot, by.State.skillID, cast);
        }

#if DEBUG
        /// <summary>For refused-sweep: what a refused cast has made though its refusal was known here, and how long after it.</summary>
        internal static readonly List<string> AfterTheWord = new List<string>();
        private const float WithTheWordSec = 0.1f; // what the blow itself ends, or a frame that was under way: seen up to 0.06 s

        internal static void NoteAfterTheWord(int slot, CastId cast, string name)
        {
            foreach (var one in _refused)
                if (one.Slot == slot && one.Skill == cast.Skill && one.Press == cast.Press && (one.Later || cast.Number == one.Number) && Time.unscaledTime - one.At > WithTheWordSec)
                {
                    AfterTheWord.Add($"{name} {Time.unscaledTime - one.At:F2} s");
                    return;
                }
        }

#endif

        // The game keeps the wizard's summons in lists. Of the minions it lets the oldest go when there are too many, and only if
        // that one is still there: one that was destroyed here would keep its place for good, and no later one would ever go.
        private static void Unlist(int slot, CastThings.Thing thing)
        {
            var made = thing.It;
            var wizards = GameController.playerScripts;
            var wizard = wizards != null && slot < wizards.Length ? wizards[slot] : null;
            if (wizard == null) return;
            bool helps = made is BasicMinion || made is Seeker;
            if (made is Ward || helps) wizard.playerSummonsList?.Remove(made.gameObject);
            if (helps) WizardHelpers.NeverWas((Entity)made);
            if (made is Seeker seeker)
                foreach (var arcana in wizard.assignedSkills)
                    if (arcana is Player.UseSeekers seeking) RefusedCasts.SeekersOf(seeking)?.Remove(seeker);
            if (made is BasicMinion minion)
            {
                foreach (var arcana in wizard.assignedSkills)
                    if (arcana is Player.UseBaseMinion state && state.skillID == thing.Skill) state.minionList?.Remove(minion);
            }
        }

        /// <summary>Guest: the host's wizard met this press in a stun.</summary>
        /// <param name="began">The host's wizard did begin the cast: the relic's doves are there too.</param>
        /// <param name="number">Which cast with this press.</param>
        internal static void TakeBack(int slot, int skill, ushort press, bool later = false, int number = 1, bool began = false)
        {
            _refused.Add(new Refused { Slot = slot, Skill = skill, Press = press, At = Time.unscaledTime, Until = Time.unscaledTime + LateSec, Later = later, Number = number, Began = began });
            Take(slot, skill, press, later, number, began);
        }

        private static void Take(int slot, int skill, ushort press, bool later, int number, bool began)
        {
#if DEBUG
            CastMakers.CountRefused(slot, skill, press, later, number);
#endif
            CastMakers.StopSteps(slot, skill, press, later, number);
            var things = _things[slot].OfPress(skill, press, Time.unscaledTime, later, number);
            if (began && things.Count > 0) things.RemoveAll(thing => thing.It is Dove);
            End(slot, things);
        }

        /// <summary>Guest: a cast that works in steps was cut on the host after so many. Of an arcana of StepShots.Numbered only: the others have no numbers.</summary>
        internal static void TakeBeyond(int slot, CastId cast, int made, bool andLater)
        {
            var beyond = _things[slot].BeyondTheCut(cast, made, Time.unscaledTime, andLater);
            foreach (var thing in beyond) RefusedAttacks.TakeMadeBy(thing.It);
            End(slot, beyond);
        }

        /// <summary>Guest: things of this kind that this very cast made here, and the host's did not. Not by the press: a button that is held casts again with the same one.</summary>
        /// <param name="since">Only what was made then or later, unscaled time.</param>
        /// <param name="wasHeld">The host's wizard had made it too, and lost it before it went off (HeldShots.NeverSetOff).</param>
        internal static int TakeOfCast(int slot, CastId cast, Type kind, bool brokeThere, float since = float.MinValue, bool wasHeld = false)
        {
            var made = _things[slot].OfCast(cast, Time.unscaledTime, thing => kind.IsInstanceOfType(thing.It) && thing.At >= since);
            foreach (var thing in made) RefusedAttacks.TakeMadeBy(thing.It);
            End(slot, made, brokeThere, wasHeld);
            return made.Count;
        }

        /// <summary>Guest: what this very cast made here of this kind, and nothing is done to it.</summary>
        internal static Component? MadeByCast(int slot, CastId cast, Type kind) => _things[slot].FindOfCast(cast, Time.unscaledTime, thing => kind.IsInstanceOfType(thing.It) && thing.It != null)?.It;

        /// <summary>Guest: the host's cast made this one not, for a wall (WallGaps).</summary>
        internal static void TakeBackOne(int slot, Component it)
        {
            RefusedAttacks.TakeMadeBy(it);
            var noted = _things[slot].Take(thing => ReferenceEquals(thing.It, it), Time.unscaledTime);
            if (noted.Count > 0) End(slot, noted);
            else if (it != null) CastThings.End(it);
        }

        /// <summary>Guest: LateShots knows this one from here on.</summary>
        internal static void HandOver(int slot, Component it) => _things[slot].Take(thing => ReferenceEquals(thing.It, it), Time.unscaledTime);

        /// <summary>Guest: this cast was a plain dash on the host. A plain Chaos Clone Dash has its slash too, and only the clones go. No other dash of the game makes a thing that asks for no
        /// charge, but for the Air Trail, which the game never creates.</summary>
        internal static void KeepOfAPlainDash(Player wizard, int skill, CastId cast)
        {
            if (!(wizard.assignedSkills[skill] is Player.ChaosCloneDash dash) || !AttackDice.LastCast(wizard.playerID, skill).Equals(cast)) return;
            var slash = dash.currentDA;
            if (slash == null) return;
            HandOver(wizard.playerID, slash);
            RefusedAttacks.Keep(slash);
        }

        internal static bool IsOfARow(Type kind) => RowKinds.Contains(kind);

        /// <summary>Guest: see RefusedAttacks.TakeMadeBy, which knows what strikes. since: unscaled time.</summary>
        internal static void TakeMadeBy(object root, float since)
        {
            for (int slot = 0; slot < _things.Length; slot++)
                End(slot, _things[slot].Take(thing => thing.By != null && thing.At >= since && RefusedAttacks.ComesFrom(thing.By, root), Time.unscaledTime));
        }

        private static void End(int slot, List<CastThings.Thing> things, bool brokeThere = false, bool wasHeld = false)
        {
            foreach (var thing in things)
            {
                if (thing.It is Dove && thing.It != null && thing.It.GetComponent<EnemyNetId>() != null) continue; // the host has named it, so it has one there
#if DEBUG
                TakenBack[slot]++;
#endif
                bool there = thing.It != null && thing.It.gameObject.activeSelf;
                if (SyncRecorder.On) SyncRecorder.ThingTakenBack(slot, thing.Name, thing.Skill, Time.unscaledTime - thing.At, there);
                RefusedSounds.GoesOut(slot, thing.It, brokeThere: brokeThere, wasHeld: wasHeld);
#if DEBUG
                if (!brokeThere && (RefusedSounds.LeftOf(thing.It, wasHeld) ?? RefusedLooks.LeftOf(thing.It, wasHeld)) is string left) AfterTheWord.Add($"{left} of the {thing.Name}");
#endif
                if (!there) continue; // it has ended by itself
                Plugin.Log.LogInfo($"[Shots] P{slot}: {thing.Name} goes out, the host's wizard did not cast it");
                if (thing.It is Projectile shot) ShotTakeBack.NeverWas(shot, brokeThere); // of a pool, or it blows up
                else if (PutBack.TryGetValue(thing.It!.GetType(), out var back)) back(thing.It);
                else
                {
                    // Enemies aim at a decoy by this list.
                    if (thing.It is IceDecoy decoy) decoy.parentGroup?.Remove(decoy.gameObject);
                    Unlist(slot, thing);
                    CastThings.End(thing.It!);
                }
            }
        }
    }
}
