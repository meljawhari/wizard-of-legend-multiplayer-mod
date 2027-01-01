using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What a test does takes the way of a player.
    // Its presses: only the device asks whether a press is scripted. Five places of the mod had a way of their own for them and guessed what the wizard would do
    // with a press; with a signature in the air, a dash out of a cast and the aim they guessed wrong, and the test failed where the game was right.
    // A guest's Interact is answered on its own screen only where a player's is: in all three questions of the device (InputInjector.ScriptIsHeard).
    // Its relics: given to a wizard by FoundRelic, with the notice and the sound that the others get too.
    // Its relics on the floor: dropped by FoundRelic too. The game's spawner alone is silent on the host, and the guests hear them fall.
    // Its enemies that are to strike nobody: by HarmlessEnemy. With a reach of 0 alone they struck whoever could be walked into. With next to none their ordered attacks saw
    // nobody (attack-meets-1 2026-12-28_21-24-42), so every place of the game that goes by the reach has its row below.
    internal static class Scripted
    {
        private static readonly string[] AsksForScripts = { "InputInjector", "InputCapture" };
        private static readonly string[] GivesRelics = { "FoundRelic",
            "HostileGuest", "HostileGuestProof", "CorruptFuzz", "CoopCorruptFuzz" }; // these send what no game would send

        // Who in the tests asks for a special attack alone, by class or method.
        private static readonly Dictionary<string, string> AsksForSkills = new Dictionary<string, string>
        {
            { "EnemyKept", "it has the plain blow beside it" },
            { "HarmlessEnemy", "only attacks that look for their target within the reach: a plain blow does not" },
            { "AttackMeetsProof.MayBegin", "it has the plain blow beside it, and lets a boss that gets ready go on" },
            { "AttackMeetsProof.TryShot", "the arrow on the bow of an archer's special attack" },
            { "AttackMeetsProof.TryLone", "the name of the special attack that it begins itself" },
        };

        // States of the game's enemies that are no attack. Those that are one stand in EnemyKept.Attacks: a test asks there before it keeps an enemy still, sends it off or kills it.
        private static readonly HashSet<string> NoAttack = new HashSet<string>
        {
            "Entity/DeadState", "Entity/HurtState", "Entity/FallState", "Entity/FrozenState",
            "Enemy/IdleState", "Enemy/ChaseState", "Enemy/RoamState", "Enemy/GoBackState", "Enemy/SurroundState", "Enemy/WaitState",
            "Boss/BossIntroState", "AirBoss/AirBossOutroState", "EarthBoss/EarthBossOutroState", "FinalBoss/FinalBossOutroState", "FireBoss/FireBossOutroState", "IceBoss/IceBossOutroState",
            "LightningBoss/LightningBossOutroState", "MiniBoss/MiniBossReadyState", "Mage/BaseAttackCheckState", "FrostKnight/FrostKnightGuardState",
            "ZoneEnemy/ZoneIdleState", "ZoneEnemy/ZoneRepositionState", "EnemyTurret/TurretHurtState", "PoisonPlant/PoisonPlantSpawnState",
            "OrbFamiliar/OrbIdleState", "OrbFamiliar/OrbRoamState", "OrbMetalFamiliar/MetalSpawnState", "Spider/ChaseState", "Spider/PauseState", "SpikeSpider/SpiderDazedState",
            "Pinata/PinataGoBackState", "Pinata/PinataIdleState", "Pinata/PinataRoamState", "Pinata/PinataTauntState",
            "Dove/DoveFlyState", "Dove/DoveIdleState", "Dove/DoveRoamState", "Rat/RatRoamState", "TrainingDummy/IdleState",
        };

        private static bool IsOf(TypeDefinition? type, Func<TypeDefinition, bool> one)
        {
            for (; type != null; type = type.BaseType?.GetElementType() as TypeDefinition) if (one(type)) return true;
            return false;
        }

        private static void StatesOfEnemies(ModuleDefinition mod, ModuleDefinition game, List<string> faults)
        {
            var attacks = new HashSet<string>(mod.GetTypes().First(type => type.Name == "EnemyKept").Methods.First(method => method.Name == "Attacks").Body.Instructions
                .Where(step => step.OpCode == OpCodes.Isinst).Select(step => ((TypeReference)step.Operand).FullName));
            var met = new HashSet<string>();
            foreach (var type in game.GetTypes().Where(one => one.DeclaringType != null && one.BaseType != null
                && IsOf(one.DeclaringType, of => of.Name == "Enemy") && IsOf(one, of => of.BaseType != null && of.BaseType.Name == "State`1")))
            {
                if (IsOf(type, of => attacks.Contains(of.FullName))) continue;
                if (IsOf(type, of => NoAttack.Contains(of.FullName) && (met.Add(of.FullName) || true))) continue;
                faults.Add($"{type.FullName} is a state of an enemy, and nobody said whether it is an attack (EnemyKept.Attacks, or NoAttack in tools/PatchCheck/Scripted.cs)");
            }
            faults.AddRange(NoAttack.Where(row => !met.Contains(row)).Select(row => $"{row} is no state of an enemy: its row in tools/PatchCheck/Scripted.cs is of no use"));
        }

        private const string Decides = "whether it strikes or goes closer: it is not to strike", Looks = "HarmlessEnemy.SeesAsUsual";
        private static readonly Dictionary<string, string> GoesByReach = new Dictionary<string, string>
        {
            { "Enemy::HandleExitTransitions", Decides }, { "Enemy/ChaseState::OnEnter", Decides }, { "Enemy/SurroundState::Update", Decides },
            { "Mage/BaseAttackCheckState::Update", Decides }, { "Contestant/ContestantChaseState::Update", Decides }, { "Spider/ChaseState::Update", Decides },
            { "OrbFamiliar/OrbRoamState::ExitTransition", Decides }, { "OrbFamiliar/OrbRoamState::OnEnter", Decides },
            { "Enemy/RushState/<Rushing>c__Iterator0::MoveNext", "it runs on until its time is up" },
            { "EnemyTurret/TurretIdleState::Update", "it looks after nobody while it rests, and strikes nobody by itself" },
            { "PoisonPlant/PoisonPlantIdleState::UpdateAndFaceTarget", "the same" },
            { "Blob/BlobDeadState::SpawnBlob", "its parts are as harmless" },
            { "OrbChargeFamiliar::Start", Decides }, { "OrbShootFamiliar::Start", Decides },
            { "Archer/ArcherAttackSkillState::Update", Looks }, { "FrostArcher/FrostArcherAttackState::Update", Looks },
            { "SuperArcher/SuperArcherAttackState::Update", Looks }, { "SuperArcher/SuperArcherSpreadShotState::Update", Looks },
            { "EnemyTurret/TurretAttackState::Update", Looks }, { "PoisonPlant/PoisonPlantAttackState::OnEnter", Looks },
            { "ThunderMage/ThunderMageIonSpreadState::CreateIonSpike", "HarmlessEnemy.SpikeBegins" },
            { "FlameZoneEnemy/FlameZoneAttackState::ExecuteAttack", "HarmlessEnemy.FireBegins" },
        };

        /// <summary>What in the game goes by an enemy's reach and is not known here, and whether HarmlessEnemy still has its answers.</summary>
        internal static List<string> OfTheGame(string dll, string managed)
        {
            var faults = new List<string>();
            var mod = Opened.Of(dll);
            if (!Builds.IsForTests(mod)) return faults;
            var harmless = mod.GetTypes().First(type => type.Name == "HarmlessEnemy").Methods.Select(method => method.Name).ToList();
            var game = Opened.Of(System.IO.Path.Combine(managed, "Assembly-CSharp.dll"));
            StatesOfEnemies(mod, game, faults);
            var met = new HashSet<string>();
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods.Where(one => one.HasBody && one.Name != "InitFSM" && one.Name != ".ctor"))
                    if (method.Body.Instructions.Any(one => one.OpCode == OpCodes.Ldfld && one.Operand is FieldReference { Name: "attackRadius", DeclaringType: { Name: "Enemy" } }))
                    {
                        string name = type.FullName + "::" + method.Name;
                        met.Add(name);
                        if (!GoesByReach.ContainsKey(name))
                            faults.Add($"{name} goes by an enemy's reach, and nobody said what that does to one that a test made harmless (GoesByReach in tools/PatchCheck/Scripted.cs, HarmlessEnemy)");
                    }
            foreach (var row in GoesByReach)
            {
                if (!met.Contains(row.Key)) faults.Add($"{row.Key} does not go by an enemy's reach: a row in tools/PatchCheck/Scripted.cs is wrong");
                if (row.Value.StartsWith("HarmlessEnemy.") && !harmless.Contains(row.Value.Substring("HarmlessEnemy.".Length))) faults.Add($"{row.Key}: there is no {row.Value}");
            }
            return faults;
        }

        internal static List<string> Faults(string dll)
        {
            var faults = new List<string>();
            var mod = Opened.Of(dll);
            if (!Builds.IsForTests(mod)) return faults;
            int asked = 0, given = 0, harmless = 0, dropped = 0, heard = 0, kept = 0, attacks = 0;
            var askedFor = new HashSet<string>();
            foreach (var type in mod.GetTypes())
                foreach (var method in type.Methods.Where(one => one.HasBody))
                    foreach (var step in method.Body.Instructions)
                    {
                        string name = Searching.NameOf(method), of = name.Substring(0, name.IndexOf('.'));
                        if (step.OpCode == OpCodes.Stfld && step.Operand is FieldReference { Name: "attackRadius", DeclaringType: { Name: "Enemy" } })
                        {
                            if (of == "HarmlessEnemy") harmless++;
                            else if (IsNought(step.Previous)) faults.Add($"{name} takes an enemy's reach away: it strikes all the same whom it can walk into. HarmlessEnemy.Make does it (tools/PatchCheck/Scripted.cs)");
                        }
                        if (step.OpCode == OpCodes.Isinst && step.Operand is TypeReference { Name: "SkillState", DeclaringType: { Name: "Enemy" } } && Growing.ForTests(type))
                        {
                            attacks++;
                            askedFor.Add(of);
                            askedFor.Add(name);
                            if (!AsksForSkills.ContainsKey(of) && !AsksForSkills.ContainsKey(name))
                                faults.Add($"{name} takes only a special attack of an enemy for an attack, and a plain blow is none (Enemy.AttackState). EnemyKept.Attacks knows both (tools/PatchCheck/Scripted.cs)");
                        }
                        if (!(step.Operand is MethodReference called)) continue;
                        if (called.DeclaringType.Name == "InputCapture" && called.Name == "ScriptedOwns")
                        {
                            asked++;
                            if (!AsksForScripts.Contains(of)) faults.Add($"{name} asks whether a press is scripted: a scripted press goes the way of a real one (tools/PatchCheck/Scripted.cs)");
                        }
                        if (called.DeclaringType.Name == "ItemSpawner" && called.Name == "SpawnItem" && Growing.ForTests(type))
                        {
                            if (of == "FoundRelic") dropped++;
                            else faults.Add($"{name} drops something by itself, without its sound on the host: a test does so with FoundRelic.Drop (tools/PatchCheck/Scripted.cs)");
                        }
                        if (called.DeclaringType.Name == "SyncRecorder" && called.Name == "KeptStill")
                        {
                            if (of == "EnemyKept") kept++;
                            else faults.Add($"{name} keeps an enemy still by itself: in the middle of an attack its copy goes on alone. EnemyKept.Still does it (tools/PatchCheck/Scripted.cs)");
                        }
                        if (called.DeclaringType.Name == "InputInjector" && called.Name == "ScriptIsHeard") heard++;
                        if (called.DeclaringType.Name == "InputInjector" && called.Name == "AnswerWorldActionLocally" && of != "InputInjector")
                            faults.Add($"{name} decides by itself where a guest's Interact is heard: InputInjector.ScriptIsHeard does it for every test (tools/PatchCheck/Scripted.cs)");
                        if (called.DeclaringType.Name == "PickupSyncPatch" && called.Name == "SendEvent" && Growing.ForTests(type) && SendsItem(step))
                        {
                            given++;
                            if (!GivesRelics.Contains(of)) faults.Add($"{name} gives a wizard a relic by itself: a test does so with FoundRelic.Give, as from the floor (tools/PatchCheck/Scripted.cs)");
                        }
                    }
            faults.AddRange(AsksForSkills.Keys.Where(row => !askedFor.Contains(row)).Select(row => $"{row} asks for no special attack any more: its row in tools/PatchCheck/Scripted.cs is of no use"));
            if (heard != 3) faults.Add($"InputInjector asks ScriptIsHeard in {heard} places, not in GetButtonDown, GetButtonUp and GetButton: a scripted guest would act in the world by itself (tools/PatchCheck/Scripted.cs)");
            if (asked == 0 || given == 0 || dropped == 0 || harmless == 0 || kept == 0 || attacks == 0) faults.Add("tools/PatchCheck/Scripted.cs finds nothing to look at: a name in it has changed");
            return faults;
        }

        // Also as the last of several that are set at once, where the number is kept in between.
        private static bool IsNought(Instruction step)
        {
            for (int back = 0; step != null && back < 8; step = step.Previous, back++)
            {
                if (step.OpCode == OpCodes.Ldc_R4) return (float)step.Operand == 0f;
                if (step.OpCode != OpCodes.Dup && step.OpCode.Code.ToString().IndexOf("loc", StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            return false;
        }

        // The kind is the first argument, before the function that writes the rest.
        private static bool SendsItem(Instruction call)
        {
            int back = 0;
            for (var step = call.Previous; step != null && back < 20; step = step.Previous, back++)
            {
                if (step.OpCode == OpCodes.Ldc_I4_3) return true; // PickupSyncPatch.KindItem
                if (step.Operand is MethodReference { Name: "SendEvent" }) return false;
            }
            return false;
        }
    }
}
