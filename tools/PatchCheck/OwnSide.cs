using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A state of the game that asks whether something lies on this or that side of a line, and does one thing or another. An enemy's copy stands a little beside the
    // host's, so close to the line it takes the other way: the air boss began his slide with twisters an eighth of a second early on every guest
    // (playthrough-rush 2026-12-28_23-03-27). So every method that asks this is here, with why the screens agree. It sees where one part of a place is compared
    // as it is; a distance or a sum of places it does not see.
    internal static class OwnSide
    {
        private const string Look = "only which picture or hand it is and how that is turned, by the way of an attack and not by where somebody stands";
        private static readonly Dictionary<string, string> Agree = new Dictionary<string, string>
        {
            { "AirBoss/AirBossTwisterSlideState::OnEnter", "BossAimPlaces.StoodAt: by where the host's stood" },
            { "LightningBoss/LightningBossChainSpinState::Update", "only the spark along the chain between the two: it is higher or lower" },
            { "Dove/DoveFlyState::OnEnter", "a bird in the scenery: it strikes nobody" },
            { "ChaosDropClone/CloneDropState::InitCrashDown", Look }, { "ChaosDropClone/CloneDropState::PlaySlamAnim", Look },
            { "FlameLancer/FlameLancerThrownFireballState::OnEnter", Look }, { "FlameZoneEnemy/FlameZoneAttackState::CreateThrownFireball", Look },
            { "WhirlingAxe/AttackState::OnEnter", Look },
            { "WindZoneEnemy/WindZoneAttackState::OnEnter", "by its size, not its place" }, { "WindZoneEnemy/WindZoneAttackState::ShootArrows", "by its size, not its place" },
        };

        internal static List<string> Faults(string managed)
        {
            var faults = new List<string>();
            var game = Opened.Of(System.IO.Path.Combine(managed, "Assembly-CSharp.dll"));
            var met = new HashSet<string>();
            // A wizard's own states go by its own place, which PlayerStateSync keeps right.
            foreach (var type in game.GetTypes().Where(type => type.IsNested && type.DeclaringType.Name != "Player" && IsState(type)))
                foreach (var method in type.Methods.Where(one => one.HasBody && one.Body.Instructions.Any(AsksForASide)))
                {
                    string name = type.DeclaringType.Name + "/" + type.Name + "::" + method.Name;
                    met.Add(name);
                    if (!Agree.ContainsKey(name))
                        faults.Add($"{name} asks on which side of a line something is, and nobody said why a guest's copy, which stands a little beside the host's, finds the same (Agree in tools/PatchCheck/OwnSide.cs)");
                }
            faults.AddRange(Agree.Keys.Where(name => !met.Contains(name)).Select(name => $"{name} does not ask on which side something is: a row in tools/PatchCheck/OwnSide.cs is wrong"));
            return faults;
        }

        private static bool IsState(TypeDefinition type)
        {
            for (var one = type.BaseType; one != null; one = one.Resolve()?.BaseType)
                if (one.Name == "State`1") return true;
            return false;
        }

        // x or y of a place is read, and compared before anything is worked out with it.
        private static bool AsksForASide(Instruction step)
        {
            if (!(step.OpCode == OpCodes.Ldfld && step.Operand is FieldReference { Name: "x" or "y", DeclaringType: { Name: "Vector2" or "Vector3" } })) return false;
            for (var next = step.Next; next != null; next = next.Next)
            {
                if (next.OpCode.FlowControl == FlowControl.Cond_Branch) return next.OpCode.StackBehaviourPop == StackBehaviour.Pop1_pop1;
                if (next.OpCode == OpCodes.Clt || next.OpCode == OpCodes.Cgt || next.OpCode == OpCodes.Clt_Un || next.OpCode == OpCodes.Cgt_Un) return true;
                bool onlyLoads = next.OpCode.Name.StartsWith("ld")
                    || next.Operand is MethodReference called && (called.Name.StartsWith("get_") || called.Name == "op_Implicit") && called.Parameters.Count <= 1;
                if (!onlyLoads) return false;
            }
            return false;
        }
    }
}
