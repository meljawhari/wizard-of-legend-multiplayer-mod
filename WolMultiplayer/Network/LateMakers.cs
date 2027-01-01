namespace WolMultiplayer.Network
{
    // The methods of a wizard's things that name an attack or make a burst after their cast: a ward that pulses, a javelin that
    // lands, a seeker that dies. CastMakers watches each, so that what it makes is of the thing's own cast and not of the newest
    // press. A thing whose cast is not known there is booked by name as before. Read from the game's code (every method that makes a
    // burst or names an attack, without the states of wizards and what is of enemies, traps, relics and shops). Left says why
    // the others are not watched; those of coroutines and the first ones are in CastMakers itself. tools/PatchCheck reads the
    // game's code and fails for a method that names an attack and is in no list.
    internal static class LateMakers
    {
        /// <summary>"Type.Method" of the game; a nested type with +.</summary>
        internal static readonly string[] Methods =
        {
            "AirSlideTrap.CreateVacuumShot", "AirWave.Respawn", "AquaVortex.FixedUpdate", "PhantomArcher.CreateProjectile",
            "PhantomKnight.FixedUpdate", "PhantomLancer.CreatePillar", "PhantomLancer.CreateCircle", "PhantomMage.CreateFireball",
            "PhantomSummoner.CreateOrb", "ThrownFireball.OnLanding", "AquaVortexBomb.OnLanding",
            "BallLightning.CreateSecondaryBallLightnings", "BlazingComboProjectile.ResetProjectile", "Boulder.CreateBurst",
            "ChainedDashOrb.Update", "ChaosBeamOrb.CreateChaosBeam", "ChaosClone.SetDashAttackStatus", "ChaosDrop.EndAttack",
            "ChaosEraser.CreateContinuation", "ChaosHado.ResetProjectile", "ChaosSwordProjectile.Detonate",
            "ChaosWeapon.FixedUpdate", "ChaosWeapon.ResetProjectile", "ChessPiece+JumpState.HandleLandingEvent",
            "CombustionWave.ActivateWave", "CreepingTendril.OnTargetColHit", "CurrentBurst.ResetProjectile",
            "CurrentBurst.FireLightningStream", "EarthAxe.CreateBurst", "EarthDrillProjectile.ResetProjectile",
            "EarthHammer.ResetProjectile", "EarthSeeker+EarthSeekerIdleState.CreateBurst", "ElectricAura.CreateBurst",
            "ExplodingBoulder.ResetProjectile", "ExplodingBoulder.CreateCaltrop", "FlakFieldProjectile.CreateFlakField",
            "FlakField.Start", "FlakField.FixedUpdate", "FireWard.Start", "FlameBuster.DoubleBuster", "FlameSeeker.HandleCollision",
            "FlameSeeker.OnDead", "FlameShield.Update", "FlameTrap.OnTargetHit", "FreezingLungeFist.SpawnIceShards",
            "FrostBlock.Update", "GraspingEarthWave.GrabTarget", "GraspingEarth.Reset", "IceDecoy.Update",
            "IceSeeker.CreateIceWave", "IonSpike.CreateIonSpike", "LightningShadow.Reset", "LightningStorm.StrikeLocation",
            "LightningSword.OnEntityHit", "LightningWard.OnPulseActivate", "LightningWard.Start", "LightningXStrike.CreateBurst",
            "MagmaBomb.Detonate", "MeteorRain.FixedUpdate", "MeteorRainCloud.CreateMeteorRain", "MortalCoil.InitAttackBox",
            "MortalCoil.CreateMortalCoilProj", "PoisonBolasProjectile.CreatePoisonBomb", "SharkBait.OnLanding",
            "ShieldCharge.CreateBurst", "ShockBoomerang.FixedUpdate", "ShockBoomerang.CreatePartnerBoom",
            "ShockDragon.CreateDropBurst", "ShockLace.CreateLightStream", "SwordThrowProjectile.Update",
            "ThunderAnchor.FixedUpdate", "ThunderAnchor.OnLanding", "ThunderAnchor.ShootLightningStream",
            "ThunderBlast.FixedUpdate", "ThunderFanBall.CreateThunderFanBurst", "ThunderFanBall.ShootThunderFan",
            "ThunderFanProjectile.ResetProjectile", "ThunderJavelin.FixedUpdate", "ThunderJavelin.OnLanding",
            "ThunderSeeker.HandleCollision", "ThunderSeeker.OnDead", "VinePull.CreateAttack", "VoidShift.CreateChaosPillar",
            "WaterBallProjectile.CreateWaterBurst", "WindBall.FixedUpdate", "WindFalcon.OnTargetHit",
            "WindSeeker.CreateBurst",
            // The burst that a ward begins with names nobody, and is a thing of its own: it stayed on a guest's screen as the ward of a refused cast went
            // (refused-sweep-earth 2026-12-29_05-25-11, refused-sweep-water 07-12-00).
            "WaterWard.Start", "WindWard.Start", "EarthWard.Start",
        };

        /// <summary>Not watched, by what a class is (also what is made from it): why, and which.</summary>
        internal static readonly string[][] LeftKinds =
        {
            new[] { "the wizard's own code runs its states: what they make is of the present cast (RefusedAttacks); its coroutines are not left", "Player" },
            new[] { "of an enemy, never of a wizard", "Enemy" },
            new[] { "a trap of a room", "Hazard" },
            new[] { "a barrel, a wall and the like of a level", "Destructible" },
            new[] { "a relic: no cast is taken back with it", "Item" },
            new[] { "something a shop sells or does", "StoreItem" },
            new[] { "the burst or the blow itself, which its caller names", "ElementalBurst", "Attack", "AttackGeneric" },
        };

        /// <summary>Not watched: why, and which.</summary>
        internal static readonly string[][] Left =
        {
            new[]
            {
                "a state of a minion: it runs inside BasicMinion.Update, which is watched",
                "ChaosMinion.CreateLaserBeam",
                "FireMinion+FireMinionAttackState.FireProjectile",
                "LightningMinion+LightningMinionAttackState.FireLightningStream",
                "WaterMinion+WaterMinionAttackState.ShootProjectiles",
            },
            new[]
            {
                "only a method that is watched calls it",
                "AirSentry.CreateArrow", "ChainedDashOrb.CreateLightningStream", "ChaosCluster.CreateSecondaryCluster",
            },
            new[]
            {
                "a helper: who calls it is checked as naming",
                "Wave.ApplySkillData", "LightningStream.Create", "ShockWhip.Create", "Surfboard.Create", "FrostNova.CreateFrostNova",
                "FrostNova.SetAttackInfo", "PhantomRogue.Create", "FireBomb.SpawnFireBomb", "WindArcherChargedArrow.Create",
            },
            new[]
            {
                "only enemies make such a thing",
                "EarthClap.SetAttack", "EarthClap.CreateEarthPellet", "EarthPillar.Update", "FireZone.FixedUpdate",
                "FlameLance.OnLanding", "GaleBlast.CreateAllMultiShots", "Laser+ShootState.OnEnter",
                "MetalOrb.ActivateBurst", "ShockBomb.Update", "ShockBurstOrb.ThrowUpdate", "ShockBurstOrb.Burst",
                "TremorLance.OnLanding", "VortexTrap.CreateVacuumShot", "VortexTrap.SetSkillInfo", "IgnitionOrb.Start",
                "IgnitionOrb.ResetProjectile", "WindArrowBall.CreateArrow", "WindLance.ResetProjectile",
                "ShockNetOrb.FireLightningStream", "ThrownFireTrail.OnLanding", "ThrownFireTrail.CreateTrail",
                "LightningGirl.CreateBurst",
            },
            new[]
            {
                "a relic made it",
                "ChargeFamiliar.HandleElement", "FrostField.Start", "PoisonField.Update", "WindField.Update",
            },
            new[]
            {
                "of a room or of the hub, not of a wizard",
                "ProjectileHazard.InstantiateProjectile", "ProjectileHazard.ShootProj", "NPCSpawner.OnTriggerEnter2D",
                "NpcWizard+ShootProjectileState.OnEnter",
            },
            new[]
            {
                "the arcana is the basic one, which is never taken back",
                "BoltRail.CheckCollision", "BoltRail.CreateChain", "IceChargeSword.Init", "IceChargeSword.CreateIceBurst",
                "EarthAxeBasic.EndAttack", "ShockTouchObject.FixedUpdate", "ThunderOrbProjectile.CreateBurst",
                "WaterArcProjectile.MarkProjectileForDestroy", "LightningShadow.Initialize", "FlameStrike.Start",
            },
            new[]
            {
                "the Start of a thing that the cast itself makes, which names its own attack there: it runs in the next frame, no other press can come between",
                "ChurningEarth.Start", "FreezingLungeFist.Start", "BasicMinion.Start", "AirBossVortex.Start", "FireMinion.PlaySpawnEffect",
                "Wave.InitStartCalculations",
            },
            new[]
            {
                "the cast calls it itself, or a state of the wizard does",
                "AeroRing.Init", "ElectricAura.Init", "ChaosLunge.SetVars", "FlameTrap.SetInfo", "IonSpike.SetSkillInfo",
                "ShieldCharge.SetAttackVars", "AirSlideTrap.Initialize", "VoidShift.CreateExitVS", "ShatterStone.Shatter",
                "EarthRebound.Detonate", "ChaosBall.CreateSubChaosBall",
            },
            new[]
            {
                "no code of the game makes such a thing",
                "BoltRush.CreateBurst", "ThunderBeacon.CreateBlast", "VineMinion+VineAttackState.OnEnter",
            },
        };
    }
}
