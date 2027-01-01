#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // For the steps number-* of shots-meet: shots that do not come from a cast itself but from something that a cast or an attack made, and those of three relics.
    // What makes them is put there on both screens with the same dice and let go, or the host's wizard swings with the relic. Each screen says the numbers of the
    // shots that came, and whether the first one ended as it met a stronger one, which only the guest's does.
    internal sealed class NumberedShots
    {
        internal static readonly string[] Names = { "number-twister", "number-fire-arc", "number-ball-lightning", "number-ice-shards", "number-air-trap", "number-thunder-fan", "number-fire-ring", "number-sword-shadow",
            "number-wind-trap", "number-earth-clap", "number-ice-shard-trap", EraserSecond, LightningEnds, LightningWeaker, PrisonEnds, ShockPartner, ComboInHand, SmallLightning };
        internal const string Basic = "WindSlashBasic";
        private const int Relics = 3, ThingOfTheTest = 99000;
        private const float ThrowSec = 0.1f;
        private static readonly string[] RelicIds = { "OnBasicAirTwisterItem", "OnBasicFireArcItem", "OnBasicLightningStrikeItem" };
        private static readonly Type[] Shots = { typeof(Twister), typeof(FireArc), typeof(BallLightning), typeof(IceDaggerProjectile), typeof(VacuumShot), typeof(ThunderFanProjectile), typeof(FlameBuster), typeof(SwordThrowProjectile),
            typeof(VacuumShot), typeof(EarthPellet), typeof(IceShard), typeof(ChaosEraser), typeof(BallLightning), typeof(BallLightning), typeof(AquaPrisonProjectile), typeof(ShockBoomerang), typeof(BlazingComboProjectile), typeof(BallLightning) };

        private readonly int _which;
        private readonly HashSet<Projectile> _before = new HashSet<Projectile>();
        private GameObject? _made;

        internal NumberedShots(int which) => _which = which;

        internal bool IsCast => _which < Relics;

        private const string SmallLightning = "number-lightning-small";
        internal const string LightningEnds = "lightning-ends", LightningWeaker = "lightning-weaker", PrisonEnds = "prison-ends", ShockPartner = "number-shock-partner", ComboInHand = "combo-in-hand", EraserSecond = "number-eraser-second";
        private const string Harmless = " harmless";
        internal const int Strikes = 5, Lost = 2;

        /// <summary>It meets another shot on the host's screen, not on the guest's.</summary>
        internal bool HostsMeets => Names[_which] == LightningEnds || Names[_which] == LightningWeaker || Names[_which] == PrisonEnds || Names[_which] == ComboInHand;
        internal bool Loses => HostsMeets && Names[_which] != LightningWeaker;

        /// <summary>What the host's says as it is over. burst: with whose attack its burst came.</summary>
        internal string Due => !Loses ? $"flies {Strikes - Lost}" : Names[_which] == ComboInHand ? Ended("") : Ended(null);
        internal string EndedWith(string? burst) => Ended(Names[_which] == ComboInHand ? burst ?? "none" : null);
        private static string Ended(string? burst) => "ended" + (burst == null ? "" : burst == "" ? Harmless : " with " + burst);

        internal static int StrikesLeft(Projectile ball) => !(ball is BallLightning) ? 0 : (int)AccessTools.Field(typeof(BallLightning), "currentCharge").GetValue(ball);
        private const int EachStrike = 10;

        /// <summary>
        /// The shots here strike for 1, to harm nobody. The game ends a ball lightning that has 10 or less left after it met another shot, so five strikes of 1 always ended
        /// (shots-meet 2026-12-29_03-49-00). Only what counts against other shots is raised.
        /// </summary>
        internal static void MakeStrong(Projectile ball)
        {
            AccessTools.Field(typeof(BallLightning), "baseDamage").SetValue(ball, EachStrike);
            AccessTools.Field(typeof(Projectile), "calculatedDamage").SetValue(ball, StrikesLeft(ball) * EachStrike);
        }

        private const string Combo = "UseBlazingCombo";
        private const float StaysSec = 5f;
        internal const float Speed = 0.05f; // slow, so that it is still far from the wall then, and at the same place on both screens

        // It flies for half a second by itself (the prison for one), and the step asks later: every one had ended by its own time on both screens, and "ends" passed
        // without a word of the host's (2026-12-29_04-15-39). And it is entered under its number as one of a cast is, else the host's word finds none ("none came there").
        private static void Stays(Projectile shot, int seed)
        {
            shot.moveSpeed = Speed;
            shot.flyTime = StaysSec;
            ChaosStopwatch.Refresh(shot.flyStopwatchID, StaysSec);
            AttackDice.Renumber(shot, seed);
        }

        /// <summary>For the log: what the game asks for as a shot meets another one, and what could end it.</summary>
        internal static string Says(Projectile? shot) => shot == null ? "gone"
            : $"strikes left {StrikesLeft(shot)}, of {(shot is BallLightning ? DamageOfOne(shot) : 0)} each, strength {AccessTools.Field(typeof(Projectile), "calculatedDamage").GetValue(shot)}, "
              + $"told to end {shot.flagForReset}, its time over {ChaosStopwatch.Check(shot.flyStopwatchID)}, on {shot.gameObject.activeInHierarchy}, at ({shot.transform.position.x:F2}, {shot.transform.position.y:F2})";

        internal static int DamageOfOne(Projectile ball) => (int)AccessTools.Field(typeof(BallLightning), "baseDamage").GetValue(ball);

        /// <summary>The relic is there and will work. The host gives it.</summary>
        internal bool Prepare(Player wizard, bool isHost)
        {
            foreach (var shot in All()) _before.Add(shot);
            if (!IsCast) return true;
            string id = RelicIds[_which];
            if (isHost && !wizard.inventory.ContainsItem(id)) wizard.inventory.AddItem(id, false, true);
            if (!wizard.inventory.ContainsItem(id)) return false;
            AccessTools.Field(typeof(OnBasicUseItem), "activationChance").SetValue(wizard.inventory.GetItem(id), 1000f); // else by chance
            return true;
        }

        internal void TakeBack(Player wizard)
        {
            if (IsCast && wizard.inventory.ContainsItem(RelicIds[_which])) wizard.inventory.RemoveItem(RelicIds[_which], true, false);
        }

        /// <summary>Puts there what makes the shots, and lets them go.</summary>
        internal void Make(Player wizard, Vector2 at, int order)
        {
            int seed = ThingOfTheTest + order;
            switch (Names[_which])
            {
                case "number-ice-shards":
                    var fist = New<FreezingLungeFist>(FreezingLungeFist.Prefab, at);
                    fist.parentObject = wizard.gameObject;
                    fist.parentEntity = wizard;
                    fist.SetSkillInfo(wizard.skillCategory, "FreezingLunge", 1, false);
                    AttackDice.Give(fist, seed);
                    Call(fist, "SpawnIceShards");
                    break;
                case "number-air-trap":
                    var trap = New<AirSlideTrap>(AirSlideTrap.Prefab, at);
                    trap.Initialize(wizard.skillCategory, "AirTrapDash", Vector2.right, false, wizard);
                    AttackDice.Give(trap, seed);
                    Call(trap, "CreateVacuumShot");
                    break;
                case "number-wind-trap":
                    var vortex = New<VortexTrap>(VortexTrap.Prefab, at);
                    vortex.SetSkillInfo(wizard.skillCategory, "WindArcherWindTrap", wizard);
                    AttackDice.Give(vortex, seed);
                    Call(vortex, "CreateVacuumShot", Vector2.right);
                    break;
                case "number-earth-clap":
                    var clap = New<EarthClap>(EarthClap.Prefab, at);
                    clap.SetAttack(wizard.skillCategory, "EarthBossEarthClap", Vector2.right);
                    AttackDice.Give(clap, seed);
                    Call(clap, "CreateEarthPellet", at, Vector2.right);
                    break;
                case "number-ice-shard-trap":
                    // The trap itself does not run, so it takes no part in the room's clock. But its object is on, as in the game: the shard hangs on it, and under one that
                    // is switched off it would never wake up and have no attack. Its number comes from its place.
                    _made = new GameObject("ShotsMeetTest");
                    _made.transform.position = at;
                    var shards = _made.AddComponent<HazardIceShard>();
                    shards.enabled = false;
                    AccessTools.Field(typeof(Hazard), "skillID").SetValue(shards, "HazardIceShard");
                    AccessTools.Field(typeof(HazardIceShard), "spawnVector").SetValue(shards, at);
                    AccessTools.Field(typeof(HazardIceShard), "attackVector").SetValue(shards, Vector2.right);
                    AccessTools.Field(typeof(HazardIceShard), "attackSpeed").SetValue(shards, 20f); // as the game's
                    AccessTools.Field(typeof(HazardIceShard), "attackRange").SetValue(shards, 10f);
                    Call(shards, "OnWindup");
                    Call(shards, "OnActivated"); // until then nothing that it meets ends it
                    break;
                case EraserSecond:
                    // The one that goes on once the first has caught somebody. It always wins, and so does what it meets here.
                    var eraser = Shot<ChaosEraser>(ChaosEraser.Prefab, wizard, at, "UseChaosEraser");
                    eraser.moveVector = Vector2.right;
                    AccessTools.Field(typeof(ChaosEraser), "hitAtkInfo").SetValue(eraser, eraser.attackBox.atkInfo);
                    AttackDice.Give(eraser, seed);
                    Call(eraser, "CreateContinuation");
                    break;
                case SmallLightning:
                    // Those that the ball of the signature calls to whom it caught. The ball itself does not count: it is _made.
                    var big = Shot<BallLightning>(BallLightning.Prefab, wizard, at, "ShootBallLightning");
                    big.moveVector = Vector2.right;
                    AttackDice.Give(big, seed);
                    Call(big, "CreateSecondaryBallLightnings", wizard.transform);
                    break;
                case LightningEnds:
                case LightningWeaker:
                    var lightning = Shot<BallLightning>(BallLightning.Prefab, wizard, at, "ShootBallLightning");
                    lightning.moveVector = Vector2.right;
                    AccessTools.Field(typeof(BallLightning), "currentCharge").SetValue(lightning, Strikes);
                    AccessTools.Field(typeof(BallLightning), "maxCharge").SetValue(lightning, Strikes);
                    lightning.released = true;
                    Stays(lightning, seed);
                    break;
                case PrisonEnds:
                    var prison = Shot<AquaPrisonProjectile>(AquaPrisonProjectile.Prefab, wizard, at, "UseAquaPrison");
                    prison.moveVector = Vector2.right;
                    Stays(prison, seed);
                    break;
                case ComboInHand:
                    var combo = Shot<BlazingComboProjectile>(BlazingComboProjectile.Prefab, wizard, at, Combo);
                    combo.moveVector = Vector2.right;
                    if (!Network.NetManager.IsHost)
                    {
                        combo.SetBurstInfo(wizard.skillCategory, Combo, 2); // thrown already
                        Diagnostics.SyncRecorder.StepApart("the Blazing Combo is thrown on this screen only");
                    }
                    Stays(combo, seed);
                    break;
                case "number-thunder-fan":
                    var ball = Shot<ThunderFanBall>(ThunderFanBall.Prefab, wizard, at, "UseThunderFan");
                    ball.moveVector = Vector2.right;
                    AttackDice.Give(ball, seed); // it shoots as it begins, in its first frame
                    break;
                case "number-fire-ring":
                    var buster = Shot<FlameBuster>(FlameBuster.Prefab, wizard, at, "UseFlameBuster");
                    buster.moveVector = Vector2.right;
                    buster.isPrimary = true; // only that one makes the ring
                    AttackDice.Give(buster, seed);
                    Call(buster, "DoubleBuster");
                    break;
                case ShockPartner:
                    var boomerang = Shot<ShockBoomerang>(ShockBoomerang.Prefab, wizard, at + 4f * Vector2.right, "UseShockBoomerang");
                    boomerang.moveVector = Vector2.right;
                    boomerang.flyTime = ThrowSec;
                    boomerang.Init(wizard.transform, false, true); // only the primary one makes a second
                    AttackDice.Give(boomerang, seed); // the second one comes as it turns
                    break;
                case "number-sword-shadow":
                    var sword = Shot<SwordThrowProjectile>(SwordThrowProjectile.Prefab, wizard, at + 4f * Vector2.right, "SwordThrow");
                    sword.moveVector = Vector2.right;
                    sword.flyTime = ThrowSec;
                    AccessTools.Field(typeof(SwordThrowProjectile), "isEmpowered").SetValue(sword, true);
                    AccessTools.Field(typeof(SwordThrowProjectile), "parentTrans").SetValue(sword, wizard.transform);
                    AttackDice.Give(sword, seed); // its shadow comes as it turns
                    break;
            }
        }

        /// <summary>Those that this step made, in the order of their numbers. None: they are still to come.</summary>
        internal List<Projectile> New() => All().Where(shot => shot.enabled && !_before.Contains(shot) && (HostsMeets || shot.gameObject != _made)).OrderBy(AttackDice.SeedOf).ToList();

        internal void Clear()
        {
            if (_made != null) UnityEngine.Object.Destroy(_made);
        }

        private IEnumerable<Projectile> All() => SceneThings.All<Projectile>().Where(shot => shot.GetType() == Shots[_which]);

        private T New<T>(GameObject prefab, Vector2 at) where T : MonoBehaviour
        {
            _made = (GameObject)UnityEngine.Object.Instantiate(prefab, at, Quaternion.identity);
            return _made.GetComponent<T>();
        }

        private T Shot<T>(GameObject prefab, Player wizard, Vector2 at, string skill) where T : Projectile
        {
            var shot = New<T>(prefab, at);
            shot.parentEntity = wizard;
            shot.parentObject = wizard.gameObject;
            shot.destroyOnDisable = true;
            shot.attackBox.SetAttackInfo(wizard.skillCategory, skill, 1, false);
            return shot;
        }

        private static void Call(Component of, string method, params object[] with)
        {
            if (!of.gameObject.activeInHierarchy) throw new InvalidOperationException($"{of.GetType().Name} is switched off: what it makes would never wake up");
            AccessTools.DeclaredMethod(of.GetType(), method).Invoke(of, with);
        }
    }
}
#endif
