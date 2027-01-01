using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A guest shows the body of an enemy at the host's places in real time, and its copy winds up in the game's time. An attack that lets something off where the body stands and moves
    // that body off at once began up to 1.8 units beside the host's, if slow motion or a long picture came between the two (spells-water 2026-12-29_15-21-12, 240.7 s, a water minion).
    // OwnKicks.Next names those whose copy stays until it has let off. So every attack of an enemy, a boss or a helper that moves its owner and makes something, a thing or a burst, is there, or here
    // with the reason. That Slow is slow is read from the game as far as the speed stands in the call.
    internal static class Kicking
    {
        private const float Fast = 15f; // units a second, as in StrikeHold
        private const string Slow = "moves off with less than 15 units a second: one message is 0.7 units at most", Carried = "what it makes goes along with its body",
            StopsFirst = "strikes where its way ends, and the body is there by then", NotItself = "does not move its owner, but what it makes or carries",
            OnlyDust = "raises only dust, also as it winds up and all along its way", Begun = "the host says where it begins (LetOff.Begins)",
            Walks = "walks on as it strikes and is not moved off by it", NoAttack = "no attack";
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "AirBoss/AirBossGaleBlastState", Slow },
            { "FinalBoss/FinalBossAirBossState", Slow },
            { "FinalBoss/FinalBossSuperBeamState", Slow },
            { "ThunderKnight/ThunderKnightThunderBoomState", Slow },
            { "WindMage/WindMageSpreadShotState", Slow },
            { "WindRogue/WindRogueSlicingBarrageState", Slow },
            { "ChaosMinion/ChaosMinionAttackState", "its laser has its place from the beginning of the attack" },
            { "AirBoss/AirBossTornadoDashState", Carried },
            { "EarthBoss/EarthBossDrillAttackState", Carried },
            { "EarthBoss/EarthBossEarthClapState", Carried },
            { "EarthLancer/EarthLancerDrillChargeState", Carried },
            { "FinalBoss/FinalBossSuperLungeState", Carried },
            { "FinalBoss/FinalBossSuperScytheState", Carried },
            { "ThunderLancer/ThunderLancerPiercingShockState", Carried + "; its stream of light comes at the end of the way" },
            { "WindLancer/WindLancerWindLanceState", Carried },
            { "GhoulLarge/GhoulLargeAttackState", StopsFirst + "; and the host says where (GroundAims)" },
            { "ProjectileFamiliar/AttackState", StopsFirst },
            { "FinalBoss/FinalBossDashState", StopsFirst },
            { "Coffin/CoffinAttackState", StopsFirst },
            { "EarthSeeker/EarthSeekerIdleState", StopsFirst + "; and the host says where (SeekerSync)" },
            { "SuperArcher/SuperArcherStrafeState", StopsFirst + ", and it only walks on after its shot" },
            { "EarthBoss/EarthBossRockThrowState", NotItself },
            { "FinalBoss/FinalBossEarthBossState", NotItself },
            { "EarthMage/EarthMageShootRockState", NotItself },
            { "IceBoss/IceBossWaterBombState", NotItself },
            { "IceBoss/IceBossIceDashState", "he follows his wave from a standstill, slowly at first" },
            { "AirBoss/AirBossTwisterSlideState", Walks },
            { "SuperLancer/SuperLancerHundredLanceState", Walks },
            { "BasicMinion/FollowParentState", NoAttack },
            { "FinalBoss/FinalBossHurtState", NoAttack },
            { "Contestant/DashState", NoAttack },
            { "Ghost/IdleState", NoAttack },
            { "KnockbackWall/KnockbackWallHurtState", NoAttack },
            { "SuperMage/SuperMageRepositionState", NoAttack },
            { "BlobRoller/BlobRollState", OnlyDust },
            { "Enemy/DiagonalDashState", Begun },
            { "SuperBlob/SuperBlobAttackState", StopsFirst },
        };

        // Those whose copy is held as they begin. What do they let off later, when their body is already on its way and cannot be held? The fire boss's burst and flares as a dash of his ends
        // began up to 1.4 units beside the host's (FLARES). "told by Class.Method": that method of the mod puts it where the host's stood.
        private const string Told = "told by ", OnlyThen = "nothing", EachHeld = "nothing: each part of it is held", Rests = "what comes as its dash ends comes from a standstill, and the body is there by then";
        private static readonly Dictionary<string, string> Later = new Dictionary<string, string>
        {
            { "FireBoss/FireBossFireDashState", Told + "BossAimPlaces.BurstFromHosts" },
            { "FireBoss/FireBossFlareFadeState", Told + "BossAimPlaces.EndOfDash" },
            { "AirBoss/AirBossAirRailState", EachHeld },
            { "FinalBoss/FinalBossAirAttackState", EachHeld },
            { "FireBoss/FireBossFireComboState", EachHeld },
            { "LightningMinion/LightningMinionAttackState", EachHeld },
            { "ThunderRogue/ThunderRogueTeleStrikeState", Told + "GroundAims.AtEndOfFlight" },
            { "FlameRogue/FlameRogueFlameRushState", Rests },
            { "ThunderKnight/ThunderKnightThunderChargeState", Rests },
            { "EarthRogue/EarthRogueEarthDashState", OnlyThen },
            { "FinalBoss/FinalBossFireBossState", OnlyThen },
            { "FinalBoss/FinalBossSuperEraserState", OnlyThen },
            { "FireBoss/FireBossDragonLineState", OnlyThen },
            { "FrostKnight/FrostKnightIceBashState", OnlyThen },
            { "FrostRogue/FrostRogueIceBombState", OnlyThen },
            { "FrostRogue/FrostRogueIceDecoyState", OnlyThen },
            { "WaterMinion/WaterMinionAttackState", OnlyThen },
            { "WindKnight/WindKnightWindLungeState", OnlyThen },
            { "WindRogue/WindRogueBlastDashState", Rests },
            { "OrbChargeFamiliar/OrbChargeAttackState", Rests },
            { "OrbChargeFamiliar/OrbQueueAttackState", Rests },
            { "Enemy/DashState", OnlyThen },
            { "WindKnight/WindKnightShieldDashState", OnlyThen },
            { "Enemy/LungeState", OnlyThen },
            { "Rogue/RogueLungeState", OnlyThen },
            { "SuperKnight/SuperKnightLungeState", Rests },
            { "WindMinion/WindMinionAttackState", OnlyThen },
        };

        private static readonly Regex Makes = new Regex("^(Create|Summon|Spawn|Shoot|Fire|Throw|Instantiate|ChaosInst|Drop|Place|Emit)");
        private static readonly HashSet<string> Moves = new HashSet<string> { "MoveToMoveVector", "DashToTarget", "MoveToTarget", "OrbitTarget", "MoveToTargetOrFollowPath", "MovePosition", "set_velocity" };
        private static readonly string[] Steps = { "OnEnter", "WindupUpdate", "Update", "FixedUpdate", "ExecuteSkill" };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var rows = (IEnumerable)(mod.GetType("WolMultiplayer.OwnKicks", true)!.GetField("Next", All) ?? throw new MissingFieldException("OwnKicks", "Next")).GetValue(null)!;
            var held = rows.Cast<object>().Select(row => ((Type)row.GetType().GetProperty("Key")!.GetValue(row, null)!).FullName!.Replace('+', '/')).ToList();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            var types = game.GetTypes().ToDictionary(t => t.FullName);
            TypeDefinition? Base(TypeDefinition type) => type.BaseType != null && types.TryGetValue(type.BaseType.GetElementType().FullName, out var up) ? up : null;
            bool Is(TypeDefinition? type, string name)
            {
                for (; type != null; type = Base(type)) if (type.FullName == name) return true;
                return false;
            }
            MethodDefinition? Find(TypeDefinition? type, string name, int count)
            {
                for (; type != null; type = Base(type))
                    if (type.Methods.FirstOrDefault(m => m.Name == name && m.Parameters.Count == count && m.HasBody) is MethodDefinition one) return one;
                return null;
            }
            // What this method and those of the attack and its owner that it calls do: moves, makes, and the speeds that stand in the calls.
            void Look(TypeDefinition attack, TypeDefinition owner, MethodDefinition? method, HashSet<string> seen, List<float> speeds, ref bool moves, ref bool makes)
            {
                if (method == null || !seen.Add(method.FullName)) return;
                foreach (var line in method.Body.Instructions)
                {
                    if (!(line.Operand is MethodReference called)) continue;
                    if (Makes.IsMatch(called.Name)) makes = true;
                    if (Moves.Contains(called.Name))
                    {
                        moves = true;
                        if (called.Name == "MoveToMoveVector" && line.Previous?.Previous is Instruction { OpCode: { Code: Code.Ldc_R4 } } speed) speeds.Add((float)speed.Operand);
                        continue;
                    }
                    string of = called.DeclaringType.GetElementType().FullName;
                    if (of == "Entity" || !types.TryGetValue(of, out var type)) continue;
                    if (Is(attack, of)) Look(attack, owner, Find(line.OpCode.Code == Code.Callvirt ? attack : type, called.Name, called.Parameters.Count), seen, speeds, ref moves, ref makes);
                    else if (Is(owner, of)) Look(attack, owner, Find(owner, called.Name, called.Parameters.Count), seen, speeds, ref moves, ref makes);
                }
            }
            var found = new Dictionary<string, List<float>>();
            foreach (var type in types.Values)
            {
                if (type.IsAbstract || type.DeclaringType == null || !Is(type.DeclaringType, "Entity") || Is(type.DeclaringType, "Player") || !Is(type, "State`1")) continue;
                bool moves = false, makes = false;
                var speeds = new List<float>();
                var seen = new HashSet<string>();
                foreach (string step in Steps) Look(type, type.DeclaringType, Find(type, step, 0), seen, speeds, ref moves, ref makes);
                if (moves && makes) found[type.FullName] = speeds;
            }
            bool Held(string name) => held.Any(one => Is(types[name], one));
            var faults = found.Keys.Where(one => !Held(one) && !Left.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal).Select(one =>
                $"{one} moves its owner and makes something. If it is moved off right after that: WolMultiplayer/OwnKicks.cs, else tools/PatchCheck/Kicking.cs with the reason").ToList();
            faults.AddRange(Left.Keys.Where(one => !found.ContainsKey(one)).Select(one => $"{one} moves nobody or makes nothing: take it off the list in tools/PatchCheck/Kicking.cs"));
            faults.AddRange(Left.Keys.Where(one => types.ContainsKey(one) && Held(one)).Select(one => $"{one} is in OwnKicks: take it off the list in tools/PatchCheck/Kicking.cs"));
            faults.AddRange(Left.Where(one => one.Value == Slow && found.TryGetValue(one.Key, out var speeds) && speeds.Any(speed => speed >= Fast)).Select(one =>
                $"{one.Key} is said to move off slowly, and it does so with {found[one.Key].Max()} units a second: tools/PatchCheck/Kicking.cs"));
            faults.AddRange(held.Where(one => !found.Keys.Any(name => Is(types[name], one))).Select(one => $"{one} moves nobody or makes nothing: take it out of WolMultiplayer/OwnKicks.cs"));
            var begins = found.Keys.Where(Held).ToList();
            faults.AddRange(begins.Where(one => !Later.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal).Select(one =>
                $"{one} is held as it begins. What does it let off later, when its body is on its way? Say it in tools/PatchCheck/Kicking.cs, Later"));
            faults.AddRange(Later.Keys.Where(one => !begins.Contains(one)).Select(one => $"{one} is not held as it begins: take it out of Later in tools/PatchCheck/Kicking.cs"));
            foreach (var row in Later.Where(row => row.Value.StartsWith(Told, StringComparison.Ordinal)))
            {
                string[] by = row.Value.Substring(Told.Length).Split('.');
                if (mod.GetType("WolMultiplayer." + by[0])?.GetMethod(by[1], All) == null) faults.Add($"{row.Key} is {row.Value}, and the mod has no such method: tools/PatchCheck/Kicking.cs");
            }
            // Until: a mark that the game takes back within the attack stands for more than one part, and the host's word about the first would count for the next.
            var once = (IEnumerable)(mod.GetType("WolMultiplayer.OwnKicks", true)!.GetField("SetOnce", All) ?? throw new MissingFieldException("OwnKicks", "SetOnce")).GetValue(null)!;
            int marks = 0;
            bool asked = false;
            foreach (KeyValuePair<Type, string> mark in once)
            {
                marks++;
                string field = mark.Key.FullName!.Replace('+', '/') + "::" + mark.Value;
                faults.AddRange(from type in types.Values
                                where Held(type.FullName)
                                from method in type.Methods
                                where method.HasBody && method.Name != "OnEnter" && !method.IsConstructor
                                from line in method.Body.Instructions
                                where line.OpCode.Code == Code.Stfld && ((FieldReference)line.Operand) is var to && to.DeclaringType.FullName + "::" + to.Name == field
                                    && line.Previous?.OpCode.Code == Code.Ldc_I4_0
                                select $"{type.FullName}.{method.Name} takes {mark.Value} back within the attack: give its parts numbers of their own in WolMultiplayer/OwnKicks.cs");
            }
            // The fire boss's next dash: none after a touch, which queues the exit and leaves the number of dashes as it is. The host told of one that never came (KICKBACK).
            foreach (object row in rows)
                if ((Type)row.GetType().GetProperty("Key")!.GetValue(row, null)! is { Name: "FireBossFireDashState" } fire)
                {
                    var next = (Delegate)row.GetType().GetProperty("Value")!.GetValue(row, null)!;
                    object dash = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(fire);
                    void Put(string name, object value) => HarmonyLib.AccessTools.Field(fire, name).SetValue(dash, value);
                    Put("maxDashCount", 3);
                    Put("dashCounter", 1);
                    if ((int)next.DynamicInvoke(dash)! != 1) faults.Add("OwnKicks: the fire boss's second dash is not part 1");
                    Put("exitQueued", true);
                    if ((int)next.DynamicInvoke(dash)! != -2) faults.Add("OwnKicks: after a touch the fire boss's next dash is not dropped");
                    Put("dashStarted", true);
                    if ((int)next.DynamicInvoke(dash)! != -1) faults.Add("OwnKicks: the fire boss's last dash, which queues the exit, counts as dropped");
                    asked = true;
                }
            if (!asked) faults.Add("OwnKicks holds no fire dash: tools/PatchCheck/Kicking.cs asks nothing");
            if (marks == 0) faults.Add("OwnKicks.SetOnce is empty: tools/PatchCheck/Kicking.cs sees no mark");
            if (!found.ContainsKey("WaterMinion/WaterMinionAttackState")) faults.Add("the water minion, which its shot throws back, was not found: tools/PatchCheck/Kicking.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} attacks move their owner and make something: {found.Keys.Count(Held)} hold the copy ({Later.Values.Count(how => how.StartsWith(Told, StringComparison.Ordinal))} are told where they let something off later), {found.Keys.Count(Left.ContainsKey)} left with a reason");
            return faults;
        }
    }
}
