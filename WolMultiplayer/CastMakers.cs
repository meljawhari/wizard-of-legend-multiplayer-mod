using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Guest: whose code is running, of the things that act by themselves and name attacks or make things as they go: a minion, a
    // sentry, a ward, a clone, a ball. What they make is of the cast that made them (RefusedAttacks), not of the newest press of the
    // arcana: a sentry's later arrows went with a second press that the host refused, though they hit there (REVIEW-450, M1), and
    // what a clone made before its cast was refused stayed, because an earlier cast was close (refused-sweep on combined-449).
    [ModFeature]
    internal static class CastMakers
    {
        /// <summary>The thing whose method runs now, or null.</summary>
        internal static object? Running { get; private set; }

        /// <summary>It is one of LateMakers: only an attack of its own arcana, or a nameless one, is its.</summary>
        internal static bool RunningLate { get; private set; }

        private static readonly HashSet<System.Reflection.MethodBase> _late = new HashSet<System.Reflection.MethodBase>();

        private struct Later
        {
            internal Type? Type;
            internal string Method;
            internal Type[] Makes; // what it makes that names no attack of its own

            internal Later(Type? type, string method, params Type[] makes)
            {
                Type = type;
                Method = method;
                Makes = makes;
            }
        }

        private static readonly Later[] Methods =
        {
            new Later(typeof(BasicMinion), nameof(BasicMinion.Update)),
            // The blow of an earth minion's leap comes as its rock lands, outside its update.
            new Later(typeof(EarthMinion.EarthMinionAttackState), nameof(EarthMinion.EarthMinionAttackState.HandleLanding)),
            new Later(typeof(AirSentry), nameof(AirSentry.Update)),
            new Later(typeof(AirSentry), nameof(AirSentry.ResetProjectile)), // the arrows it still holds as it ends
            new Later(typeof(LightningSword), nameof(LightningSword.CreateSummon)),
            new Later(typeof(LightningFist), nameof(LightningFist.FixedUpdate)),
            new Later(typeof(LightningFist), nameof(LightningFist.Activate)),
            new Later(typeof(LightningFist), nameof(LightningFist.Disable)), // its last burst, also of a cast that a blow stops
            new Later(typeof(Turret.AttackState), nameof(Turret.AttackState.Update)),
            new Later(typeof(ProjectileFamiliar.AttackState), nameof(ProjectileFamiliar.AttackState.FireProjectile)),
            new Later(typeof(ChaosLungeClone.CloneLungeState), nameof(ChaosLungeClone.CloneLungeState.OnEnter)),
            new Later(typeof(ChaosWard), nameof(ChaosWard.CreateChaosCircle), typeof(ChaosPillar)),
            new Later(typeof(ChaosWard), nameof(ChaosWard.CreateChaosCluster)),
            new Later(typeof(ChaosBall), nameof(ChaosBall.Start)), // the signature's ball makes its small ones here
            new Later(typeof(ChaosBall), nameof(ChaosBall.CreateChaosPillar), typeof(ChaosPillar)),
            // The falling dragon of Dragon Grade comes down before a late refusal: its pillar and circle are named by nothing.
            new Later(typeof(DragonGrade), nameof(DragonGrade.CreatePillar), typeof(ChaosPillar)),
            new Later(typeof(DragonGrade), nameof(DragonGrade.CreateCircle), typeof(ChaosCircle)),
            new Later(typeof(DragonGrade), nameof(DragonGrade.CreateExplosion)),
            new Later(typeof(ChaosCluster), nameof(ChaosCluster.OnLanding)), // its secondary clusters
            new Later(typeof(ChaosCluster), nameof(ChaosCluster.CreateChaosPillar), typeof(ChaosPillar)),
            new Later(typeof(ChaosDropClone), nameof(ChaosDropClone.CreateChaosPillar), typeof(ChaosPillar)),
            new Later(typeof(ChaosDropClone), nameof(ChaosDropClone.CreateChaosDrop)),
            new Later(typeof(ChaosDropClone), nameof(ChaosDropClone.CreateChaosHado)),
            new Later(typeof(BoltClaymore), nameof(BoltClaymore.SpawnLightningStrike), typeof(LightningStrike)), // it names no attack
            new Later(typeof(LightningStrike), nameof(LightningStrike.Start)), // its burst
            new Later(typeof(Blizzard), nameof(Blizzard.SpawnIcicle), typeof(BlizzardIcicle)), // they fell and broke after the blizzard was gone
        };

        // Coroutines of an arcana or of its thing that make something. They go on after their cast, also after a newer press.
        // All that arcana start were looked through (BOTFIX5). Left out, because they make nothing that hurts: those that wait for a press to set off a thing that is
        // there already, and end with it (Gravity Vortex, the vine, Chaos Sword Summon), cooldowns (Void Shift, Vortex Orbital), buffs (RefusedCasts ends them), and
        // Whirlwind's wind, which asks itself whether the cast is over.
        private static readonly Later[] Coroutines =
        {
            new Later(typeof(Player.UseChaosSwordStorm), nameof(Player.UseChaosSwordStorm.SpawnSwords)),
            new Later(typeof(Player.SummonTornadoState), nameof(Player.SummonTornadoState.SummonControlnado)),
            new Later(typeof(Player.SummonMeteorStrikeState), nameof(Player.SummonMeteorStrikeState.CreateMeteorStorm)),
            new Later(typeof(Player.SummonHomingMissilesState), nameof(Player.SummonHomingMissilesState.CreateHomingCloud)),
            new Later(typeof(Player.UseChaosStasis), nameof(Player.UseChaosStasis.HandleStatis)),
            new Later(typeof(Player.UseFireBeam), nameof(Player.UseFireBeam.FireBeamArc)),
            new Later(typeof(Player.UseThunderDrop), nameof(Player.UseThunderDrop.CreateThunderField)),
            new Later(typeof(Player.UseWaterBlast), nameof(Player.UseWaterBlast.SummonWaterBlasts)),
            new Later(typeof(Player.ThunderDash), nameof(Player.ThunderDash.CreateLightningStrike)),
            new Later(typeof(Player.IceDashState), nameof(Player.IceDashState.DelayedClone)),
            new Later(typeof(BoltClaymore), nameof(BoltClaymore.Detonation)),
            new Later(typeof(IceWaveBase), nameof(IceWaveBase.CreateReturnWave)),
        };

        private static readonly Type[] RainOfClouds = { typeof(MeteorRain) };

        // A burst goes off by itself a moment after it is made, so one that such a thing makes is noted as its cast's (RefusedThings).
        private static readonly Type[] Bursts = { typeof(FlameBurst) };

        private struct Step
        {
            internal System.Reflection.FieldInfo This, PC;
        }

        private static readonly Dictionary<Type, Step> _steps = new Dictionary<Type, Step>();
        private static readonly Dictionary<System.Reflection.MethodBase, Type[]> _makes = new Dictionary<System.Reflection.MethodBase, Type[]>();
        private static readonly Dictionary<Type, System.Reflection.FieldInfo?> _parents = new Dictionary<Type, System.Reflection.FieldInfo?>();

        internal static IEnumerable<Type> Kinds // for RefusedThings.Kinds
        {
            get
            {
                foreach (var one in Methods)
                    foreach (var kind in one.Makes) yield return kind;
                foreach (var kind in RainOfClouds) yield return kind;
                yield return typeof(ChaosCluster);
                yield return typeof(Wave);
            }
        }

        // About 130 methods, a quarter of a second to a whole one in one frame.
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(CastMakers), name);
            foreach (var each in Methods)
            {
                var one = each;
                yield return () => Watch(h, one.Type, one.Method, one.Makes, Own(nameof(Before)), Own(nameof(After)));
            }
            foreach (var each in Coroutines)
            {
                var one = each;
                yield return () =>
                {
                    var steps = AccessTools.Inner(one.Type, "<" + one.Method + ">c__Iterator0") ?? throw new MissingMethodException(one.Type!.Name, one.Method);
                    _steps[steps] = new Step { This = AccessTools.Field(steps, "$this"), PC = AccessTools.Field(steps, "$PC") };
                    Watch(h, steps, "MoveNext", new Type[0], Own(nameof(Before)), Own(nameof(AfterStep)));
                };
            }
            foreach (string each in LateMakers.Methods)
            {
                string name = each;
                yield return () =>
                {
                    int dot = name.IndexOf('.');
                    var type = typeof(GameController).Assembly.GetType(name.Substring(0, dot)) ?? throw new MissingMethodException(name);
                    // A lightning ward calls strikes, which name no attack: noted as they wake, as a claymore's. The rain of a meteor cloud
                    // has none before it lands.
                    var makes = type == typeof(LightningWard) ? new[] { typeof(LightningStrike) } : type == typeof(MeteorRainCloud) ? RainOfClouds : Bursts;
                    _late.Add(Watch(h, type, name.Substring(dot + 1), makes, Own(nameof(Before)), Own(nameof(After))));
                };
            }
            yield return () => PatchGiven(h);
        }

        private static void PatchGiven(Harmony h)
        {
            // A sentry, a turret and a familiar that shoots are given their arcana, and no attack of their own.
            h.Patch(AccessTools.DeclaredMethod(typeof(AirSentry), nameof(AirSentry.Init)), postfix: new HarmonyMethod(typeof(CastMakers), nameof(SentryStands)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Turret), nameof(Turret.Start)), postfix: new HarmonyMethod(typeof(CastMakers), nameof(TurretStands)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ProjectileFamiliar), nameof(ProjectileFamiliar.InitParams)), postfix: new HarmonyMethod(typeof(CastMakers), nameof(FamiliarComes)));
            // A cluster and a wave have no attack of their own, and are given their arcana here. A wave that stays turns its
            // columns on again one after another, so it goes itself.
            h.Patch(AccessTools.DeclaredMethod(typeof(ChaosCluster), nameof(ChaosCluster.SetSkillInfo)), postfix: new HarmonyMethod(typeof(CastMakers), nameof(ArcanaGiven)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Wave), nameof(Wave.SetSkillData)), postfix: new HarmonyMethod(typeof(CastMakers), nameof(ArcanaGiven)));
            RefusedThings.WatchBirths(h, Methods.SelectMakes());
            // A cloud's rain is read from the cloud: its SetSkillInfo is written into the caller, and no patch of it runs.
            h.Patch(AccessTools.DeclaredMethod(typeof(MeteorRainCloud), nameof(MeteorRainCloud.CreateMeteorRain)), postfix: new HarmonyMethod(typeof(CastMakers), nameof(RainMade)));
        }

        private static System.Reflection.MethodBase Watch(Harmony h, Type? type, string method, Type[] makes, HarmonyMethod before, HarmonyMethod after)
        {
            var found = type == null ? null : AccessTools.DeclaredMethod(type, method);
            if (found == null) throw new MissingMethodException(type?.Name ?? "a nested type", method);
            _makes.Add(found, makes); // once: a method that is listed twice fails here, also in tools/PatchCheck
            h.Patch(found, prefix: before, finalizer: after);
            return found;
        }

        private static IEnumerable<Type> SelectMakes(this Later[] methods)
        {
            var seen = new HashSet<Type>();
            foreach (var one in methods)
                foreach (var kind in one.Makes)
                    if (seen.Add(kind)) yield return kind;
        }

        // A state belongs to its parent; a minion, a ward or the steps of an arcana's coroutine to themselves; the steps of a
        // thing's coroutine to the thing.
        private static object OwnerOf(object instance)
        {
            if (instance is Component) return instance;
            if (_steps.TryGetValue(instance.GetType(), out var step)) return step.This.GetValue(instance) as Component ?? instance;
            var type = instance.GetType();
            if (!_parents.TryGetValue(type, out var field)) _parents[type] = field = AccessTools.Field(type, "parent");
            return field?.GetValue(instance) ?? instance;
        }

        private struct Was
        {
            internal object? Running;
            internal bool Late;
            internal RefusedThings.Making Making;
            internal bool Set;
        }

        private static void Before(object __instance, System.Reflection.MethodBase __originalMethod, out Was __state)
        {
            __state = default(Was);
            if (!NetManager.IsConnected || NetManager.IsHost) return;
#if DEBUG
            using var timed = Diagnostics.PatchCost.Measure();
#endif
            var owner = OwnerOf(__instance);
            // The first step of a coroutine runs at once, inside its cast.
            if (_steps.TryGetValue(__instance.GetType(), out var step) && (int)step.PC.GetValue(__instance) == 0
                && step.This.GetValue(__instance) is Player.SkillState state)
            {
                RefusedAttacks.Makes(__instance, state.parent.playerID, state.skillID);
                // The cloud of homing missiles ends in its own way (ShotTargetSync.EndCloud).
                if (!(state is Player.SummonHomingMissilesState))
                {
                    _underWay.RemoveAll(one => one.Wizard == null || !RefusedAttacks.Knows(one.Steps));
                    _underWay.Add(new UnderWay { Steps = (IEnumerator)__instance, Wizard = state.parent, Arcana = state });
                }
            }
            bool late = _late.Contains(__originalMethod);
            // A thing whose cast is not known: of an enemy, or one that was never noted. What it makes is booked as before.
            if (late && !RefusedAttacks.Knows(owner)) return;
            __state = new Was { Running = Running, Late = RunningLate, Set = true, Making = RefusedThings.BeginLater(owner, _makes[__originalMethod]) };
            Running = owner;
            RunningLate = late;
        }

        private static void After(Was __state)
        {
            if (!__state.Set) return;
#if DEBUG
            using var timed = Diagnostics.PatchCost.Measure();
#endif
            Running = __state.Running;
            RunningLate = __state.Late;
            RefusedThings.EndLater(__state.Making);
        }

        // Guest: the coroutines that arcana have begun and that have not run out. The game runs them on the wizard, and no blow stops them.
        private struct UnderWay
        {
            internal IEnumerator Steps;
            internal Player Wizard;
            internal Player.SkillState Arcana;
        }

        private static readonly List<UnderWay> _underWay = new List<UnderWay>();

        /// <summary>
        /// Guest: the host's wizard did not cast with this press. What its arcana still does step by step stops. To take back only what
        /// each step had made was not enough: a storm of swords opened and closed swords for 1.7 s more (chaos 470, 129.8 s) and shared
        /// its counts with the next one, and a meteor storm called a meteor every 0.1 s for a second, with its bursts and its shaking
        /// (refused-sweep-fire 2026-12-28_08-25-12, 100.2 s). later: also those of later casts with the press.
        /// The great tornadoes and the plain Water Blast keep their wizard in the cast until these steps say that they are done. All who call this wait until the
        /// wizard is out of the arcana; should it still be in that very cast, it leaves it here, or it would stand in it until something hits it.
        /// </summary>
        internal static void StopSteps(int slot, int skill, ushort press, bool later, int number)
        {
            for (int i = _underWay.Count - 1; i >= 0; i--)
            {
                var one = _underWay[i];
                if (one.Wizard == null || !RefusedAttacks.TryMaker(one.Steps, out _, out int its, out var cast))
                {
                    _underWay.RemoveAt(i);
                    continue;
                }
                if (one.Wizard.playerID != slot || its != skill || cast.Press != press || cast.Number != number && !later) continue;
                // Its last steps give the enemies back that it holds, so it goes on to these at once.
                if (one.Arcana is Player.UseChaosStasis stasis)
                {
                    stasis.stasisTimer.IsRunning = false;
                    continue;
                }
                _underWay.RemoveAt(i);
                one.Wizard.StopCoroutine(one.Steps);
                RefusedAttacks.Finished(one.Steps);
                var fsm = one.Wizard.fsm;
                if (CopiedCast.HoldsItsWizard(ReferenceEquals(fsm.currentState, one.Arcana), cast, AttackDice.LastCast(slot, skill)))
                    fsm.ChangeState(fsm.defaultStateName);
                Plugin.Log.LogInfo($"[Shots] P{slot}: what {one.Arcana.skillID} still did step by step stops, the host's wizard did not cast it");
            }
        }

#if DEBUG
        /// <summary>For moments-random-refused: refused casts that still had steps to do. Not counted in StopSteps, which the proof of that test takes out.</summary>
        internal static int RefusedUnderWay => _refusedUnderWay.Count;
        // Each cast once: the news of it is looked at in every frame for three seconds (RefusedThings.TakeLate). With each look counted, one storm made 60 of 5 expected.
        private static readonly HashSet<int> _refusedUnderWay = new HashSet<int>();

        internal static void CountRefused(int slot, int skill, ushort press, bool later, int number)
        {
            foreach (var one in _underWay)
                if (one.Wizard != null && one.Wizard.playerID == slot && RefusedAttacks.TryMaker(one.Steps, out _, out int its, out var cast)
                    && its == skill && cast.Press == press && (cast.Number == number || later))
                {
                    _refusedUnderWay.Add(slot << 20 | skill << 16 | press);
                    return;
                }
        }

        /// <summary>It does its work step by step after its cast, and StopSteps stops that.</summary>
        internal static bool WorksInSteps(Player.SkillState arcana)
        {
            foreach (var one in Coroutines)
                if (one.Type!.IsInstanceOfType(arcana)) return !(arcana is Player.SummonHomingMissilesState);
            return false;
        }

        internal static bool IsUnderWay(Player.SkillState arcana) =>
            _underWay.Exists(one => ReferenceEquals(one.Arcana, arcana) && RefusedAttacks.Knows(one.Steps)); // for stun-edge

#endif

        private static void RainMade(MeteorRainCloud __instance) => RefusedThings.MadeLater(__instance.curMeteorRain);

        private static void SentryStands(AirSentry __instance, string __2)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || WizardHelpers.Creating) return;
            var wizard = __instance.parentEntity as Player;
            if (wizard != null) RefusedAttacks.Makes(__instance, wizard.playerID, __2);
        }

        // A storm makes a sword a frame, and a tornado signature one tornado after another. Ended only later, one of a refused cast
        // would be there for a frame each time: end it now, after it was switched on.
        private static void AfterStep(object __instance, bool __result, Was __state)
        {
            After(__state);
            if (!__state.Set) return;
            // Run out: it makes nothing any more. Not asked of the iterator later: while a step runs, it looks run out too.
            if (!__result) RefusedAttacks.Finished(__instance);
#if DEBUG
            using var timed = Diagnostics.PatchCost.Measure();
#endif
            RefusedAttacks.EndLate(); // it never throws: an exception here would stop the game's coroutine
        }

        private static void TurretStands(Turret __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || WizardHelpers.Creating) return;
            var wizard = __instance.parentPlayer;
            if (wizard != null) RefusedAttacks.Makes(__instance, wizard.playerID, __instance.skillID);
        }

        // __0, __1: the category and the arcana in both methods.
        private static void ArcanaGiven(Component __instance, string __0, string __1)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || WizardHelpers.Creating) return;
            var cast = default(CastId);
            Player? wizard = null;
            if (Running != null && RefusedAttacks.TryMaker(Running, out wizard, out _, out var its)) cast = its;
            else
            {
                var wizards = GameController.playerScripts;
                int slot = string.IsNullOrEmpty(__0) ? -1 : WizardCategory.SlotOf(__0, NetManager.MaxSlots);
                if (slot >= 0 && wizards != null && slot < wizards.Length) wizard = wizards[slot];
            }
            if (wizard != null) RefusedThings.Gives(wizard, __1, __instance, cast);
        }

        private static void FamiliarComes(ProjectileFamiliar __instance, Entity ent, string skillID)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || WizardHelpers.Creating) return;
            var wizard = ent as Player;
            if (wizard != null) RefusedAttacks.Makes(__instance, wizard.playerID, skillID);
        }

        private static void OnSessionEnd()
        {
            Running = null;
            RunningLate = false;
            _underWay.Clear();
        }
    }
}
