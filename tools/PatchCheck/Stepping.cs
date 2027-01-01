using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // An arcana that makes one thing after another by a clock can be cut between two of them, on each screen between other ones. StepShots makes up for what is
    // missing. So each state of a wizard that asks such a clock is a row there, or here with the reason.
    internal static class Stepping
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "ProjectileChainAttackState", "VolleyShots counts its shots and fires those that are missing" },
            { "ShootFireball", "its signature throws where the word of each step says, and waits for it (StepWays); the ball in the hand is HeldShots'" },
            { "UseBlazingBlitz", "LateStrikes brings it to its strike, blow by blow; the bursts of its signature are counted" },
            { "UseFlameSwirl", "LateStrikes brings it to its strike" },
            { "UseRisingDragon", "its steps are puffs of fire that are over at once; what it hits is the host's, and LateStrikes brings the end" },
            { "UseChaosScytheBasic", "one blade for all, which SwingWays names; its last spin waits for its player's word (StepWays.SpinMayCome), and LateStrikes brings it if a blow comes first" },
            { "UseWhirlwind", "one box around the wizard for all its hits, which are the host's" },
            { "UseWhirlpool", "one box around the wizard for all its hits, which are the host's" },
            { "TeleStrikeState", "it leaps from one that it finds to the next: the host moves the wizard and tells the hits" },
            { "UseCoiledVine", "the clock only charges it, and it throws once" },
            { "UseShockNova", "the clock only charges it, and it goes off once" },
            { "ProjectileChargeAttackState", "the clock only charges it, and it throws once" },
            { "UseChaosSwordStorm", "the swords come out of a coroutine, which goes on without the wizard" },
            { "UseThunderDrop", "the field comes out of a coroutine, which goes on without the wizard" },
            { "SummonTornadoState", "the tornadoes come out of a coroutine, which goes on without the wizard" },
            { "UseWindSlam", "LateStrikes brings it to its landing. Open (O1033): the two slams that an enhanced one sends after that are not made up for" },
            { "ChargeState", "it runs for as long as its player holds the button, and leaves a spike every moment on the way that it ran" },
        };

        // Arcana with steps, of which RefusedThings knows something that has no number: when the cast is cut, one too many is not taken back by it.
        private static readonly Dictionary<string, string> NoNumber = new Dictionary<string, string>
        {
            { "UseAquaBlitz", "UnthrownBalls puts its balls back" },
            { "UseFireBombard", "the burst at the first ball only: LateShots takes the balls back" },
            { "UseWaterBlast", "all its blasts are there from the start, and those that wait go with the cast" },
        };

        // It waits for its picture: AnimPlayed(animExecTime).
        private static bool WaitsForPicture(TypeDefinition state, string step)
        {
            var code = state.Methods.Single(one => one.Name == step && one.HasBody).Body.Instructions;
            return Enumerable.Range(1, code.Count - 1).Any(i => code[i].Operand is MethodReference called && called.Name == "AnimPlayed"
                && code[i - 1].Operand is FieldReference field && field.Name == "animExecTime");
        }

        // It sets something up out of a coroutine as it begins, and its steps wait for that.
        private static bool SetsUpFirst(TypeDefinition state) =>
            state.Methods.Any(one => one.Name == "OnEnter" && one.HasBody && one.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == "StartCoroutine"));

        private static bool AsksClock(TypeDefinition type) =>
            type.Methods.Any(one => one.HasBody && one.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == "CheckInterval" && called.DeclaringType.Name == "ChaosStopwatch"))
            || type.Methods.Any(CountsByOneClock) || type.NestedTypes.Any(AsksClock);

        // The other way: a clock that runs once, and the same method begins it anew and counts on (Flame Punch).
        private static bool CountsByOneClock(MethodDefinition method)
        {
            if (!method.HasBody) return false;
            var code = method.Body.Instructions;
            bool Calls(string name) => code.Any(step => step.Operand is MethodReference called && called.Name == name && called.DeclaringType.Name == "ChaosStopwatch");
            return Calls("Check") && Calls("Begin") && Enumerable.Range(3, Math.Max(0, code.Count - 3)).Any(i => code[i].OpCode.Code == Code.Stfld && code[i - 1].OpCode.Code == Code.Add
                && code[i - 2].OpCode.Code == Code.Ldc_I4_1 && code[i - 3].OpCode.Code == Code.Ldfld && ((FieldReference)code[i].Operand).FullName == ((FieldReference)code[i - 3].Operand).FullName);
        }

        private static IEnumerable<TypeDefinition> Bases(TypeDefinition type)
        {
            for (var one = type; one != null && one.Name != "SkillState"; one = one.BaseType?.Resolve()) yield return one;
        }

        // Its shots are counted as LateShots counts them, or in one of the lists.
        private static bool IsCounted(TypeDefinition state, HashSet<string> listed) =>
            Bases(state).Any(one => listed.Contains(one.Name) || one.Name == "ProjectileAttackState");

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object List(string type, string name) => (mod.GetType("WolMultiplayer." + type, true).GetField(name, All) ?? throw new MissingFieldException(type, name)).GetValue(null);
            var rows = ((IEnumerable)List("StepShots", "Rows")).Cast<object>().ToList();
            object Of(object row, string name) => row.GetType().GetField(name, All)!.GetValue(row)!;
            var listed = new HashSet<string>(((string[])List("CastThings", "Makers")).Concat((string[])List("CutBefore", "InSteps")).Concat((string[])List("StepShots", "Counted"))
                .Select(one => one.Split(' ')[0]));
            var numbered = new HashSet<string>(((Type[])List("StepShots", "Numbered")).Select(one => one.Name));
            var made = new HashSet<string>(((IEnumerable)List("RefusedThings", "Makers")).Cast<object>().Select(one => ((Type)Of(one, "State")).Name));
            var faults = new List<string>();
            var asks = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var states = game.GetType("Player").NestedTypes.Where(one => Bases(one).LastOrDefault()?.BaseType?.Name == "SkillState").ToList();
                foreach (var state in states.Where(AsksClock)) asks.Add(state.Name);
                foreach (var row in rows)
                {
                    string name = ((Type)Of(row, "State")).Name;
                    var state = states.Single(one => one.Name == name);
                    if (row.GetType().GetField("Counter", All)!.GetValue(row) == null && !IsCounted(state, listed))
                        faults.Add($"{name}: nobody counts what its steps make: add its maker to CastThings, CutBefore.InSteps or StepShots.Counted");
                    if (made.Contains(name) && !numbered.Contains(name) && !NoNumber.ContainsKey(name))
                        faults.Add($"{name}: what its steps make has no number, so one too many stays when it is cut: add it to StepShots.Numbered, or to tools/PatchCheck/Stepping.cs with the reason");
                    if (NoNumber.ContainsKey(name) && (numbered.Contains(name) || !made.Contains(name))) faults.Add($"{name} needs no reason any more: see NoNumber in tools/PatchCheck/Stepping.cs");
                    if (WaitsForPicture(state, ((MethodInfo)Of(row, "Step")).Name) != (bool)Of(row, "ByPicture"))
                        faults.Add($"{name}: its row in StepShots and the game do not agree whether a step waits for the picture (ByPicture)");
                    if (SetsUpFirst(state) && row.GetType().GetField("Ready", All)!.GetValue(row) == null)
                        faults.Add($"{name}: it sets something up out of a coroutine before its first step, and nothing brings that to its end when a step is made up for (Ready)");
                    foreach (var heir in states.Where(one => one != state && Bases(one).Contains(state)))
                        faults.Add($"{heir.Name} is a {name} and has no row of its own in StepShots");
                    if (((Array)Of(row, "Clocks")).Length > 0 && !asks.Contains(name)) faults.Add($"{name} asks no clock for its steps any more: see its row in StepShots");
                }
            }
            // What the end of a cast makes is no step of it, and the host counts after the end.
            var atEnd = new HashSet<string>(((Type[])List("StepShots", "MakeAsTheyEnd")).Select(one => one.Name));
            var makers = new HashSet<string>(((string[])List("CastThings", "Makers")).Concat((string[])List("CutBefore", "InSteps")).Concat((string[])List("StepShots", "Counted")));
            foreach (var state in game.GetType("Player").NestedTypes)
            {
                var exit = state.Methods.FirstOrDefault(one => one.Name == "OnExit" && one.HasBody);
                bool makes = exit != null && exit.Body.Instructions.Any(step => step.Operand is MethodReference called && makers.Contains(called.DeclaringType.Name + " " + called.Name));
                if (makes && !atEnd.Contains(state.Name)) faults.Add($"{state.Name} makes something as it ends that is counted as a step: add it to StepShots.MakeAsTheyEnd");
                if (!makes && atEnd.Contains(state.Name)) faults.Add($"{state.Name} makes nothing that is counted as it ends: take it out of StepShots.MakeAsTheyEnd");
            }
            var known = new HashSet<string>(rows.Select(row => ((Type)Of(row, "State")).Name));
            faults.AddRange(asks.Where(one => !known.Contains(one) && !Left.ContainsKey(one))
                .Select(one => $"{one} works step by step: a copy that is behind when it is cut lacks what the host's made. Add it to StepShots, or to tools/PatchCheck/Stepping.cs with the reason"));
            faults.AddRange(Left.Keys.Where(one => !asks.Contains(one) || known.Contains(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/Stepping.cs"));
            if (asks.Count == 0) faults.Add("no arcana that asks a clock was found: tools/PatchCheck/Stepping.cs looks for the wrong thing");
            Console.WriteLine($"{asks.Count} arcana that work step by step by a clock: {asks.Count(known.Contains)} are made up for when they are cut, {Left.Count} left with a reason");
            return faults;
        }
    }
}
