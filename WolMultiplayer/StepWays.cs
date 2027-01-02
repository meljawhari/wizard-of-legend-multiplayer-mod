using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Some arcana take the aim anew long after the press. Three signatures do at each of their steps, some 0.06 to 0.2 s apart: the great tornadoes (five, each some units on from the
    // one before), the second Fireball, and Earth Cascade (15 rows, which turn slowly after the aim). A step falls at another moment on each screen, so a player who
    // turned meanwhile had tornadoes up to 12 units from where the host's hurt (moments-random-refused 2026-12-28_15-34-31, seed 2, 30.5 s, and nearly every other run).
    // Now the player's own screen names each step and its way, as it does the shots of a volley (InputState.Shot), and the others take that. A step that is due
    // waits for the word, HoldSec at most, and only once in a cast: the clock of the cast runs on, so the next step is not late.
    // Hammer Throw steers its wizard by the aim while the hammer goes round, and throws it the way of the last look: that throw is its first step here.
    // The Chaos Weapons around a wizard take the aim when another of its arcana strikes, some 0.1 s after that one's press. Each cast has one way, told already
    // (SwingWays), so the weapon takes that.
    // Until then they stand behind their wizard, and the game goes by its speed for that. One that two knights pushed along has none on a guest's screen, where it
    // follows the host's places: its weapons stood beside it, and went off there, up to 3.3 units from the host's (spells-chaos 2026-12-29_00-09-47, 53.5 s).
    // So where a wizard has no speed here the host's word counts, as in AimAhead. Since 1 Jan 2027 the host tells for which way the ring itself stands (WeaponRing); this is for before its word.
    // The great Freezing Lunge keeps its first way, but the game looks for a dash only while it draws back for the second and the third lunge. Both guests' copies of the host's
    // wizard were 0.05 s past that as its player dashed: they lunged once more, with three daggers that the host never had, and showed no dash at all (moments-random
    // 2026-12-30_20-19-53, 132.8 s). So each lunge after the first is a step too, and a copy draws back until it is told.
    // The same with the charged Chaos Scythe, which looks for a dash in the 0.15 s before its last spin and not after that (steps-cut-2 2026-12-30_21-45-15: one spin more on the other screen), and with
    // the Shield Charge, which does so until it begins to go off.
    // The second dash of an empowered Earth Drill takes the aim as it begins. The host's wizard took its own, a long picture later, and its word (AimReadSync) turned the player's own drill,
    // wizard and way round after the drill had already come out on the other side (spells-versus-earth-guest at 120 pictures, 2027-01-02_08-01-35, 91.4 s). Now that dash is a step too.
    [ModFeature]
    internal static class StepWays
    {
        private const float HoldSec = AwaitWord.WaitSec; // as VolleyShots
        private static readonly OnceWait[] _waits = new OnceWait[NetManager.MaxSlots]; // by the time of the game
        private static readonly int[] _rows = new int[NetManager.MaxSlots]; // of the Earth Cascade that runs

#if DEBUG
        internal static readonly List<Vector2>[] Ways = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new List<Vector2>()).ToArray(); // for step-ways
        internal static int Untold, Told;
        internal static readonly List<string>[] Looks = Enumerable.Range(0, NetManager.MaxSlots).Select(_ => new List<string>()).ToArray(); // likewise: the side to which each step turned its wizard, and the way
        internal static bool LooksAway; // step-ways: the aim of another's wizard is the opposite one here as a step asks for it
#endif

        private static readonly Type Tornadoes = typeof(Player.SummonTornadoState).GetNestedTypes(AccessTools.all).First(t => t.Name.StartsWith("<SummonControlnado>"));
        private static FieldInfo Of(string name) => AccessTools.Field(Tornadoes, name) ?? throw new MissingFieldException(Tornadoes.Name, name);
        private static readonly FieldInfo Stage = Of("$PC"), Current = Of("$current"), Counter = Of("<ultCounter>__0"), Clock = Of("<ultStopwatchID>__0"), Its = Of("$this");
        private static readonly AccessTools.FieldRef<Player.SummonTornadoState, bool> Steers = AccessTools.FieldRefAccess<Player.SummonTornadoState, bool>("ultInProgress");
        private static readonly AccessTools.FieldRef<Player.ShootFireball, bool> AllShot = AccessTools.FieldRefAccess<Player.ShootFireball, bool>("ultFinished");
        private static readonly AccessTools.FieldRef<Player.ShootFireball, int> Shot = AccessTools.FieldRefAccess<Player.ShootFireball, int>("ultCounter");
        private static readonly AccessTools.FieldRef<Player.ShootFireball, int> ShotClock = AccessTools.FieldRefAccess<Player.ShootFireball, int>("ultStopwatchID");
        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, bool> Spins = AccessTools.FieldRefAccess<Player.UseHammerThrow, bool>("spinStarted");
        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, bool> SpinOver = AccessTools.FieldRefAccess<Player.UseHammerThrow, bool>("spinCompleted");
        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, Vector2> ThrownTo = AccessTools.FieldRefAccess<Player.UseHammerThrow, Vector2>("throwVector");
        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, bool> HasTarget = AccessTools.FieldRefAccess<Player.UseHammerThrow, bool>("targetCompleted");
        private static readonly AccessTools.FieldRef<Player.UseHammerThrow, ChaosQuickStopwatch> SpinTime = AccessTools.FieldRefAccess<Player.UseHammerThrow, ChaosQuickStopwatch>("spinStopwatch");
        private static readonly AccessTools.FieldRef<Player.UseEarthCascade, bool> RowsBegun = AccessTools.FieldRefAccess<Player.UseEarthCascade, bool>("ultStarted");
        private static readonly AccessTools.FieldRef<Player.UseEarthCascade, int> RowClock = AccessTools.FieldRefAccess<Player.UseEarthCascade, int>("ultStopwatchID");
        private static readonly AccessTools.FieldRef<Player.UseEarthCascade, Vector2> RowWay = AccessTools.FieldRefAccess<Player.UseEarthCascade, Vector2>("targetVector");
        private static readonly AccessTools.FieldRef<Player.UseEarthCascade, Vector2> RowSide = AccessTools.FieldRefAccess<Player.UseEarthCascade, Vector2>("perpendVec");

        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var drill = typeof(Player.UseEarthDrill);
            yield return () => h.Patch(AccessTools.DeclaredMethod(drill, "ExecuteSkill"), prefix: new HarmonyMethod(typeof(StepWays), nameof(SecondDrillMayGo)));
            yield return () => h.Patch(AccessTools.DeclaredMethod(drill, "OnEnterVars"), transpiler: new HarmonyMethod(typeof(StepWays), nameof(AskForTheDrill)));
        }

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(StepWays), name);
            h.Patch(AccessTools.DeclaredMethod(Tornadoes, "MoveNext"), prefix: Own(nameof(TornadoMayCome)), postfix: Own(nameof(TornadoCame)), transpiler: Own(nameof(AskHere)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.ShootFireball), "ConcludeSkill"), prefix: Own(nameof(FireballMayGo)), transpiler: Own(nameof(AskHere)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthCascade), "OnEnter"), postfix: Own(nameof(RowsBegin)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthCascade), "ExecuteSkill"), prefix: Own(nameof(RowMayCome)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthCascade), "SetUltInput"), postfix: Own(nameof(RowTurned)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseHammerThrow), "FixedUpdate"), prefix: Own(nameof(HammerMayGo)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosWeapons), "WhileBuffActive"), transpiler: Own(nameof(AskTheSpeed)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosWeapons), "OnSkillExec"), transpiler: Own(nameof(AskTheCast)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.FreezingLungeState), "HandleHoldButton"), postfix: Own(nameof(LungeDrawn)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseChaosScytheBasic), "FixedUpdate"), prefix: Own(nameof(SpinMayCome)), postfix: Own(nameof(SpinCame)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), "BaseOnEnter"), postfix: Own(nameof(CastBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.UseShieldCharge), "ExecuteSkill"), prefix: Own(nameof(ShieldMayGo)), postfix: Own(nameof(ShieldGoes)));
        }

        private static readonly AccessTools.FieldRef<Player.FreezingLungeState, int> LungesDone = AccessTools.FieldRefAccess<Player.FreezingLungeState, int>("ultCounter");
        private const int TheLastSpin = 1, TheBurst = 1, TheSecondDrill = 1; // the only step of a Chaos Scythe, of a Shield Charge and of an Earth Drill that is told
        private static readonly AccessTools.FieldRef<Player.UseEarthDrill, bool> DrillIsOver = AccessTools.FieldRefAccess<Player.UseEarthDrill, bool>("dashCompleted");
        private static readonly AccessTools.FieldRef<Player.UseEarthDrill, bool> DrillsAgain = AccessTools.FieldRefAccess<Player.UseEarthDrill, bool>("wasEmpowered");
        private static readonly AccessTools.FieldRef<Player.UseEarthDrill, ChaosQuickStopwatch> DrillRests = AccessTools.FieldRefAccess<Player.UseEarthDrill, ChaosQuickStopwatch>("exitStopwatch");
        private static readonly AccessTools.FieldRef<Player.UseShieldCharge, bool> ShieldIsThere = AccessTools.FieldRefAccess<Player.UseShieldCharge, bool>("dashCompleted");
        private static readonly AccessTools.FieldRef<Player.UseShieldCharge, bool> ShieldGoesOff = AccessTools.FieldRefAccess<Player.UseShieldCharge, bool>("explodeStarted");
        private static readonly AccessTools.FieldRef<Player.UseChaosScytheBasic, bool> ScytheSpins = AccessTools.FieldRefAccess<Player.UseChaosScytheBasic, bool>("atkStarted");
        private static readonly AccessTools.FieldRef<Player.UseChaosScytheBasic, bool> LastIsNext = AccessTools.FieldRefAccess<Player.UseChaosScytheBasic, bool>("queueFinalSpin");
        private static readonly AccessTools.FieldRef<Player.UseChaosScytheBasic, bool> LastIsMade = AccessTools.FieldRefAccess<Player.UseChaosScytheBasic, bool>("atkCompleted");
        private static readonly AccessTools.FieldRef<Player.UseChaosScytheBasic, int> SpinClock = AccessTools.FieldRefAccess<Player.UseChaosScytheBasic, int>("atkStopwatchID");

        private static void OnSessionEnd()
        {
            Array.Clear(_waits, 0, _waits.Length);
            Array.Clear(_rows, 0, _rows.Length);
            _step = 0;
        }

        private static IEnumerable<CodeInstruction> AskHere(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            var asks = AccessTools.DeclaredMethod(typeof(Player.SkillState), "GetInputVector");
            var all = code.ToList();
            var calls = all.Where(one => Equals(one.operand, asks)).ToList();
            if (calls.Count == 0) throw new InvalidOperationException($"{original.DeclaringType!.Name}.{original.Name} does not ask for the aim");
            foreach (var call in calls)
            {
                call.opcode = System.Reflection.Emit.OpCodes.Call;
                call.operand = AccessTools.Method(typeof(StepWays), nameof(WayOfStep));
            }
            return all;
        }

        private static IEnumerable<CodeInstruction> AskTheCast(IEnumerable<CodeInstruction> code) => AskTheWizard(code, "the chaos weapons", nameof(WayOfCast));

        private static IEnumerable<CodeInstruction> AskForTheDrill(IEnumerable<CodeInstruction> code) => AskTheWizard(code, "Earth Drill", nameof(WayOfDrill));

        private static IEnumerable<CodeInstruction> AskTheWizard(IEnumerable<CodeInstruction> code, string who, string instead)
        {
            var asks = AccessTools.DeclaredMethod(typeof(Player), "GetInputVector", new[] { typeof(bool), typeof(bool), typeof(bool) });
            var all = code.ToList();
            var calls = all.Where(one => Equals(one.operand, asks)).ToList();
            if (calls.Count != 1) throw new InvalidOperationException($"{who}: {calls.Count} questions for the aim, not one");
            calls[0].opcode = System.Reflection.Emit.OpCodes.Call;
            calls[0].operand = AccessTools.Method(typeof(StepWays), instead);
            return all;
        }

        private static IEnumerable<CodeInstruction> AskTheSpeed(IEnumerable<CodeInstruction> code)
        {
            var asks = AccessTools.PropertyGetter(typeof(Rigidbody2D), "velocity");
            var all = code.ToList();
            var calls = all.Where(one => Equals(one.operand, asks)).ToList();
            if (calls.Count != 1) throw new InvalidOperationException($"the chaos weapons ask {calls.Count} times for the speed, not once");
            calls[0].opcode = System.Reflection.Emit.OpCodes.Call;
            calls[0].operand = AccessTools.Method(typeof(StepWays), nameof(SpeedOf));
            return all;
        }

        // Instead of Rigidbody2D.velocity. The game takes only its direction.
        private static Vector2 SpeedOf(Rigidbody2D body)
        {
            Vector2 speed = body.velocity;
            if (!NetManager.SessionActive || NetManager.IsHost) return speed;
            var wizard = body.GetComponent<Player>();
            if (wizard == null) return speed;
            if (WeaponRing.IsTold(wizard, out var told)) return told;
            if (speed != Vector2.zero || !PlayerStateSync.HasStreamPos[wizard.playerID]) return speed;
            Heading.Read(PlayerStateSync.LastHeading[wizard.playerID], out float x, out float y);
            return new Vector2(x, y);
        }

        // Instead of Player.GetInputVector.
        private static Vector2 WayOfCast(Player wizard, bool mouse, bool move, bool facing)
        {
            if (!NetManager.SessionActive || !(wizard.fsm.currentState is Player.SkillState cast) || cast.inputVector == Vector2.zero) return wizard.GetInputVector(mouse, move, facing);
            NoteWay(wizard.playerID, cast.inputVector);
            return cast.inputVector;
        }

        private static int SlotOf(Player.SkillState arcana)
        {
            int slot = arcana.parent != null ? arcana.parent.playerID : -1;
            return NetManager.SessionActive && slot >= 0 && slot < _waits.Length ? slot : -1;
        }

        // The step that asks at this moment, 0 = none.
        private static int _step;

        // Instead of SkillState.GetInputVector. turns: the game also turns the wizard to the aim that it finds. That is this screen's, a moment older or newer than the one its
        // player threw by: near a diagonal the second Fireball of a friend flew the right way out of a wizard that looked to another side for 0.2 s (step-ways-versus
        // 2026-12-29_16-07-55, 39.0 and 44.1 s). So it turns once more, to the way that was told, before the picture of the step begins.
        private static Vector2 WayOfStep(Player.SkillState arcana, bool turns, bool aim, bool facing)
        {
            return AsTold(arcana, arcana is Player.ShootFireball fireball ? Shot(fireball) : _step, arcana.GetInputVector(turns, aim, facing), turns);
        }

        // Instead of Player.GetInputVector. The game asks only for the second dash: the others take the aim of the press.
        private static Vector2 WayOfDrill(Player wizard, bool turns, bool aim, bool facing)
        {
            var way = wizard.GetInputVector(turns, aim, facing);
#if DEBUG
            if (LooksAway && wizard.playerID != NetManager.OwnSlot) way = -way;
#endif
            return wizard.fsm.currentState is Player.UseEarthDrill drill ? AsTold(drill, TheSecondDrill, way, turns) : way;
        }

        private static Vector2 AsTold(Player.SkillState arcana, int step, Vector2 way, bool turns)
        {
            int slot = SlotOf(arcana);
            if (slot < 0 || step == 0) return way;
#if DEBUG
            if (LooksAway && turns && slot != NetManager.OwnSlot) Face(arcana.parent, -way);
#endif
            var agreed = Agreed(arcana, slot, step, way, arcana.inputVector);
            if (!turns) return agreed;
            if (slot != NetManager.OwnSlot) Face(arcana.parent, agreed);
            NoteLook(slot, arcana.parent, agreed);
            return agreed;
        }

        // As the game does when it asks for the aim.
        internal static void Face(Player wizard, Vector2 way)
        {
            if (way != Vector2.zero) wizard.FaceTarget(wizard.transform.position + (Vector3)way, FaceArgument, false);
        }

        // Of the own wizard it is told, of any other it is what its player's screen told. otherwise: with neither stick nor mouse it goes on as it went.
        private static Vector2 Agreed(Player.SkillState arcana, int slot, int step, Vector2 way, Vector2 otherwise)
        {
            if (way == Vector2.zero) way = otherwise;
            if (slot == NetManager.OwnSlot) VolleyShots.TellStep(step, way);
            else if (NetManager.StepTold(slot, step, out var told))
            {
                way = told;
#if DEBUG
                Told++;
#endif
            }
            else
            {
#if DEBUG
                Untold++;
#endif
                ThrottledLog.Info("step-untold", $"[Volley] slot {slot}: step {step} of {arcana.skillID} goes without its player's word of it");
            }
            if (arcana is Player.ShootFireball) NoteWay(slot, way);
            return way;
        }

        private static bool Waits(int slot, int step)
        {
            if (slot < 0 || slot == NetManager.OwnSlot) return false;
            return _waits[slot].Holds(step == 1, NetManager.AwaitsStep(slot, step), Time.time, HoldSec); // in a slow motion its player's game is slow too
        }

        // Of a cast that a dash can cut short, the rest of the step that waits.
        private static bool Leaves(Player.SkillState arcana) => arcana.CancelToDash(false);

        private static bool TornadoMayCome(object __instance, ref bool __result)
        {
            _step = 0;
            int done = (int)Counter.GetValue(__instance);
            if ((int)Stage.GetValue(__instance) != 1 || done >= Most) return true;
            var arcana = (Player.SummonTornadoState)Its.GetValue(__instance);
            int slot = SlotOf(arcana);
            if (slot < 0 || !ChaosStopwatch.Check((int)Clock.GetValue(__instance))) return true;
            if (!Waits(slot, done + 1))
            {
                _step = done + 1;
                // A dash ends the steering on its player's screen at one step and here at another.
                if (slot != NetManager.OwnSlot && !Steers(arcana) && NetManager.StepTold(slot, _step, out var told)) arcana.inputVector = told;
                return true;
            }
            if (Steers(arcana) && Leaves(arcana)) Steers(arcana) = false;
            Current.SetValue(__instance, null);
            __result = true;
            return false;
        }

        private const int Most = 5; // the game's

        private static void TornadoCame(object __instance)
        {
            if (_step == 0) return;
            var arcana = (Player.SummonTornadoState)Its.GetValue(__instance);
            int slot = SlotOf(arcana);
            // Told also when it did not ask, because a dash had ended the steering.
            if (slot == NetManager.OwnSlot) VolleyShots.TellStep(_step, arcana.inputVector);
            NoteWay(slot, arcana.inputVector);
            _step = 0;
        }

        private static bool FireballMayGo(Player.ShootFireball __instance)
        {
            if (!__instance.isUltimate || AllShot(__instance) || ChaosStopwatch.GetRemainingCharges(ShotClock(__instance)) <= 0) return true;
            if (!Waits(SlotOf(__instance), Shot(__instance))) return true;
            Leaves(__instance);
            return false;
        }

        // The first dash and its rest are over, and the second would begin in this call.
        private static bool SecondDrillMayGo(Player.UseEarthDrill __instance) =>
            __instance.isUltimate || !DrillsAgain(__instance) || !DrillIsOver(__instance) || DrillRests(__instance).IsRunning || !Waits(SlotOf(__instance), TheSecondDrill);

        private static bool HammerMayGo(Player.UseHammerThrow __instance)
        {
            if (!Spins(__instance) || SpinOver(__instance) || HasTarget(__instance) || SpinTime(__instance).TimePercentage < 1f) return true;
            int slot = SlotOf(__instance);
            if (slot < 0) return true;
            if (Waits(slot, 1)) return false;
            __instance.inputVector = Agreed(__instance, slot, 1, __instance.inputVector, __instance.inputVector); // the game throws that way now
            NoteWay(slot, __instance.inputVector);
            return true;
        }

        // The game has just looked for a dash and found none.
        private static void LungeDrawn(Player.FreezingLungeState __instance)
        {
            int slot = SlotOf(__instance), step = LungesDone(__instance);
            if (slot < 0 || !DashWindow.LungeIsDue(__instance.isUltimate, step, __instance.holdReleased)) return;
            var wizard = __instance.parent;
            if (slot == NetManager.OwnSlot)
            {
                TellOwn(__instance, step);
                return;
            }
            if (!StaysForDash(slot, step)) return;
            __instance.holdReleased = false;
            // The lunge lasts until its picture has come to an end. If the picture ran on meanwhile, the lunge would be shorter than its player's by as much.
            wizard.anim.Play(wizard.anim.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, __instance.animExecTime);
        }

        private static void CastBegins(Player.SkillState __instance)
        {
            int slot = SlotOf(__instance);
            if (slot >= 0) _waits[slot].CastBegins();
        }

        private static bool StaysForDash(int slot, int step) => DashWindow.Stays(ref _waits[slot], step, NetManager.StepTold(slot, step, out _), Time.time, HoldSec);

        // The game looks for the dash first and then makes the last spin, all in this one call.
        private static bool SpinMayCome(Player.UseChaosScytheBasic __instance, out bool __state)
        {
            __state = LastIsMade(__instance);
            int slot = SlotOf(__instance);
            if (slot < 0 || slot == NetManager.OwnSlot || LateStrikes.Owing || !DashWindow.LastSpinIsDue(ScytheSpins(__instance), LastIsNext(__instance), __state, ChaosStopwatch.Check(SpinClock(__instance)))) return true;
            if (!StaysForDash(slot, TheLastSpin)) return true;
            __instance.CancelToDash(true);
            return false;
        }

        // Its swing has struck long ago, so nobody needs the name of it any more (CutCasts.Owes).
        private static void SpinCame(Player.UseChaosScytheBasic __instance, bool __state)
        {
            if (!__state && LastIsMade(__instance)) TellOwn(__instance, TheLastSpin);
        }

        // The game asks for the dash once more as the wizard has arrived, and in the same call the shield begins to go off, 0.1 s later. Nothing stops it after that.
        private static bool ShieldMayGo(Player.UseShieldCharge __instance, out bool __state)
        {
            __state = ShieldGoesOff(__instance);
            int slot = SlotOf(__instance);
            if (slot < 0 || slot == NetManager.OwnSlot || !DashWindow.BurstIsDue(ShieldIsThere(__instance), __state) || !StaysForDash(slot, TheBurst)) return true;
            __instance.CancelToDash(true);
            return false;
        }

        private static void ShieldGoes(Player.UseShieldCharge __instance, bool __state)
        {
            // The dash can begin inside this very call, and CutCasts then lets the shield begin to go off on the way out.
            bool runs = __instance.parent != null && ReferenceEquals(__instance.parent.fsm.currentState, __instance);
            if (DashWindow.BurstBegan(__state, ShieldGoesOff(__instance), runs)) TellOwn(__instance, TheBurst);
            else if (!__state && ShieldGoesOff(__instance) && SlotOf(__instance) == NetManager.OwnSlot && NetManager.SessionActive)
                ThrottledLog.Info("burst-cut", "[Volley] own UseShieldCharge: the dash came inside the call in which the shield began to go off; its burst is not told");
        }

        private static void TellOwn(Player.SkillState arcana, int step)
        {
            // A shield that a dash cuts begins to go off on its player's screen in that same moment (CutCasts), and never does. Told so, its copy burst (steps-cut-2-versus 2026-12-30_22-08-29).
            if (SlotOf(arcana) != NetManager.OwnSlot || !NetManager.SessionActive || CutCasts.IsCutting) return;
            CopyFacing.ToTell(arcana.inputVector.x, arcana.inputVector.y, (int)arcana.parent.facingDirection, out float x, out float y);
            VolleyShots.TellStep(step, new Vector2(x, y));
        }

        /// <summary>Guest: the hammer is thrown at once, the way that its player's screen told if that is here (LateStrikes).</summary>
        internal static void AimHammer(Player.UseHammerThrow cast)
        {
            if (HasTarget(cast)) return;
            int slot = SlotOf(cast);
            if (slot >= 0) cast.inputVector = Agreed(cast, slot, 1, cast.inputVector, cast.inputVector);
            ThrownTo(cast) = cast.inputVector;
            HasTarget(cast) = true;
        }

        private static void RowsBegin(Player.UseEarthCascade __instance)
        {
            int slot = SlotOf(__instance);
            if (slot >= 0) _rows[slot] = 0;
        }

        private static bool RowMayCome(Player.UseEarthCascade __instance)
        {
            int slot = SlotOf(__instance);
            // The first call starts the clock and makes the first row at once: it has to wait before it. It never did, and a copy that was as fast as its player threw that row the way
            // of the newest aim (step-ways 2026-12-30_11-01-12: 71.2 and 70.0 degrees; in 16 logs of two days before it).
            if (slot < 0 || !__instance.isUltimate || RowsBegun(__instance) && ChaosStopwatch.GetRemainingCharges(RowClock(__instance)) <= 0) return true;
            if (!Waits(slot, _rows[slot] + 1)) return true;
            Leaves(__instance);
            return false;
        }

        // The way of a row is that of the row before, turned a little after the aim. So the way itself is told: a word that is lost changes nothing for the next.
        private static void RowTurned(Player.UseEarthCascade __instance)
        {
            int slot = SlotOf(__instance);
            if (slot < 0) return;
            var way = Agreed(__instance, slot, ++_rows[slot], RowWay(__instance), RowWay(__instance));
            NoteWay(slot, way);
            if (slot == NetManager.OwnSlot || way == RowWay(__instance)) return;
            RowWay(__instance) = way;
            RowSide(__instance) = Globals.GetPerpendicular(way, true) * RowHalf;
            Face(__instance.parent, way);
        }

        private const float RowHalf = 0.75f; // the game's: SetUltInput
        private const int FaceArgument = 4;

        [System.Diagnostics.Conditional("DEBUG")]
        internal static void NoteLook(int slot, Player wizard, Vector2 way)
        {
#if DEBUG
            if (slot < Looks.Length) Looks[slot].Add((int)wizard.facingDirection + ":" + Mathf.RoundToInt(Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg * 10f));
#endif
        }

        [System.Diagnostics.Conditional("DEBUG")]
        internal static void NoteWay(int slot, Vector2 way)
        {
#if DEBUG
            if (slot >= 0 && slot < Ways.Length) Ways[slot].Add(way);
#endif
        }
    }
}
