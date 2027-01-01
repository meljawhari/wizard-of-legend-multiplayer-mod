using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A step of a test that has to meet a moment shorter than a few frames ("25 ms before it lands") is played again if a long picture swallowed it (SweepSession.UntilMet).
    // Found: tests that look how much is left of a clock, a picture or a flight, and compare that with less than 100 ms. Each has to be asked for by a step that is given an
    // Attempt, or has its row below with the reason why one try is enough. EarthZoneEnemy-waves-late, the landing coffin and three more were red for one long picture each,
    // one after the other, before each of them had a loop of its own.
    internal static class InTime
    {
        private const float Short = 0.1f;
        private const int Deep = 5; // from the step to the look: lambdas, and helpers of helpers

        // How much is left, or how far it is.
        private static readonly string[] Left = { "GetRemainingTime", "get_normalizedTime", "get_PercentComplete", "get_TimePercentage", "GetAnimTime", "RemainingTime" };

        // By class or method: why it looks by hand.
        private static readonly Dictionary<string, string> ByHand = new Dictionary<string, string>
        {
            { "AttackMeetsProof.SleepBeforeTheStroke", "the guest's part of EarthBoss-clap-long-frame: the host plays that step with UntilMet" },
            { "LandingCutProof.StandsStill", "the guest's part of long-picture-FreezingLunge: the host plays that step with UntilMet, and the guest says if its game did not stand still" },
            { "LastShotsProof.TryHeard", "last-shots has a repeat of its own (Repeats): a try that missed its moment is played again a few times, and says \"no try\" if it never came" },
            { "StepsCutProof.Ripens", "it looks before the game does, and a picture that comes late counts as that far: no long one swallows it, and the cast stands from there on" },
            { "StunEdgeProof.PollPair", "the guest's part of two-buttons and second-held: the host plays those steps with UntilMet, and the guest says if its press did not meet the moment" },
            { "RunSlideProof.Poll", "a player's stick, let go 50 ms before the wizard gets fast: a longer picture makes one slide too many, and the run is red. Left: never red for it so far" },
        };

        // Classes that begin a step anew with a loop of their own (they make Moments forget what was waited for). They are older than UntilMet and were not red for a missed moment since they have it.
        // Left as they are: each loops for a reason of its own beside the missed moment. A new step takes UntilMet.
        private static readonly Dictionary<string, string> OwnLoop = new Dictionary<string, string>
        {
            { "AttackMeetsProof", "Try alone: the second try is another one on purpose, after a touch that never came" },
            { "CoffinBlocksProof", "a blow in the jump that came too late" },
            { "HitCountProof", "a swing that met nobody" },
            { "LastMomentsProof", "a whole fall or purchase, which sets up a floor" },
            { "RefusedSweepProof", "the cast again if it was not refused; the table counts how often" },
            { "SlamLandsProof", "a fixed number of slams, judged together" },
            { "StunEdgeProof", "a press beside the end of a stun, judged over all tries" },
            { "SwingTurnProof", "a fixed number of swings, judged together" },
        };

        internal static List<string> Faults(string dll)
        {
            var faults = new List<string>();
            var mod = Opened.Of(dll);
            if (!Builds.IsForTests(mod)) return faults;
            var methods = mod.GetTypes().Where(IsATest).SelectMany(type => type.Methods).Where(one => one.HasBody).ToList();
            var askedBy = new Dictionary<MethodDefinition, List<MethodDefinition>>();
            foreach (var method in methods)
                foreach (var named in Names(method))
                {
                    if (!askedBy.TryGetValue(named, out var by)) askedBy[named] = by = new List<MethodDefinition>();
                    by.Add(method);
                }
            var says = new HashSet<string>(methods.Where(one => one.DeclaringType.Name != "Attempt" && one.Body.Instructions.Any(step => step.Operand is MethodReference { Name: "Miss" or "Again", DeclaringType: { Name: "Attempt" } }))
                .Select(Searching.NameOf));
            var loops = new HashSet<string>();
            int looks = 0, again = 0;
            var met = new HashSet<string>();
            foreach (var method in methods.Where(LooksForAMoment))
            {
                looks++;
                if (HasTries(method, askedBy, says))
                {
                    again++;
                    continue;
                }
                string name = Searching.NameOf(method), of = name.Substring(0, name.IndexOf('.'));
                string? row = ByHand.Keys.FirstOrDefault(key => key == name || key == of);
                if (row != null) met.Add(row);
                else faults.Add($"{name} waits by hand for a moment shorter than {Short * 1000:F0} ms, and one long picture swallows it: play the step with SweepSession.UntilMet and say attempt.Miss, or give the reason in tools/PatchCheck/InTime.cs");
            }
            foreach (var method in methods.Where(one => one.Body.Instructions.Any(step => step.Operand is MethodReference { Name: "Forget", DeclaringType: { Name: "Moments" } })))
            {
                string name = Searching.NameOf(method), of = name.Substring(0, name.IndexOf('.'));
                if (name == "SweepSession.UntilMet") continue;
                loops.Add(of);
                if (!OwnLoop.ContainsKey(of)) faults.Add($"{name} plays a step again with a loop of its own: SweepSession.UntilMet does it, and says it by the step's name if the moment never came (tools/PatchCheck/InTime.cs)");
            }
            faults.AddRange(OwnLoop.Keys.Where(key => !loops.Contains(key)).Select(key => $"{key} has no loop of its own any more: its row in tools/PatchCheck/InTime.cs is of no use"));
            faults.AddRange(ByHand.Keys.Where(key => !met.Contains(key)).Select(key => $"{key} waits for no short moment by hand any more: its row in tools/PatchCheck/InTime.cs is of no use"));
            if (again == 0) faults.Add("tools/PatchCheck/InTime.cs finds no step that is played until its moment came: a name in it has changed");
            Console.WriteLine($"{looks} looks for a moment shorter than {Short * 1000:F0} ms in the tests: {again} in steps that try again, {met.Count} by hand with a reason; {loops.Count} tests with a loop of their own");
            return faults;
        }

        private static bool IsATest(TypeDefinition type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type.Namespace.EndsWith(".AutoTest");
        }

        private static bool LooksForAMoment(MethodDefinition method)
        {
            var steps = method.Body.Instructions;
            return steps.Any(one => one.Operand is MethodReference called && Left.Contains(called.Name)) && steps.Any(one => one.OpCode == OpCodes.Ldc_R4 && (float)one.Operand > 0f && (float)one.Operand < Short && IsCompared(one));
        }

        // Something may still be added to it: a frame.
        private static bool IsCompared(Instruction small)
        {
            var step = small.Next;
            for (int on = 0; step != null && on < 6; step = step.Next, on++)
            {
                string code = step.OpCode.Code.ToString();
                if (code.StartsWith("Bl") || code.StartsWith("Bg") || code.StartsWith("Clt") || code.StartsWith("Cgt")) return true;
                if (step.OpCode.FlowControl == FlowControl.Branch || step.OpCode.FlowControl == FlowControl.Return || code == "Mul" || code == "Div") return false;
            }
            return false;
        }

        // Calls, functions that are handed over, and the scripts that a method begins.
        private static IEnumerable<MethodDefinition> Names(MethodDefinition method)
        {
            foreach (var step in method.Body.Instructions)
            {
                if (!(step.Operand is MethodReference called)) continue;
                MethodDefinition? one = called.Module == method.Module && called.DeclaringType.Scope == method.Module ? called.Resolve() : null;
                if (one == null) continue;
                yield return one;
                if (one.IsConstructor && one.DeclaringType.Methods.FirstOrDefault(m => m.Name == "MoveNext") is MethodDefinition script) yield return script;
            }
        }

        private static bool HasTries(MethodDefinition look, Dictionary<MethodDefinition, List<MethodDefinition>> askedBy, HashSet<string> says)
        {
            var seen = new HashSet<MethodDefinition> { look };
            var now = new List<MethodDefinition> { look };
            for (int deep = 0; deep <= Deep && now.Count > 0; deep++)
            {
                if (now.Any(one => TakesOne(one) && says.Contains(Searching.NameOf(one)))) return true;
                now = now.SelectMany(one => askedBy.TryGetValue(one, out var by) ? by : new List<MethodDefinition>()).Where(seen.Add).ToList();
            }
            return false;
        }

        // Its own parameter, or that of the step whose script or lambda it is.
        private static bool TakesOne(MethodDefinition method) =>
            method.Parameters.Any(one => one.ParameterType.Name == "Attempt") || method.DeclaringType.Name.StartsWith("<", StringComparison.Ordinal) && method.DeclaringType.Fields.Any(one => one.FieldType.Name == "Attempt");
    }
}
