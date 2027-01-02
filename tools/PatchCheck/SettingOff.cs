using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A blow tells guests whether the attack that it ended had let something off (EnemyStateSync.HasLetOff). The game's own mark for that, windupComplete, is
    // set by ExecuteSkill. Nine attacks strike or sound outside of that, before the mark, and each was found by chance, as one that was hit in that moment and
    // that no guest saw. So every attack of an enemy that shows, sounds or hurts in its Update, its FixedUpdate or its wind-up must be one that HasLetOff
    // asks about, or be here with the reason. A boss's counts as begun from its first moment on.
    internal static class SettingOff
    {
        private const string OwnMark = "sets the mark by itself, just before", Warns = "only warns, from the first step of its wind-up on, which every copy is given (LateAttack.HadItsFirstUpdate)";
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "FlameRogue/FlameRogueFlameRushState", OwnMark },
            { "FrostKnight/FrostKnightIceBashState", OwnMark },
            { "FrostRogue/FrostRogueIceBombState", OwnMark },
            { "FrostRogue/FrostRogueIceDecoyState", OwnMark },
            { "EarthKnight/EarthKnightPoisonBolasState", Warns },
            { "FlameKnight/FlameKnightCombustionWaveState", Warns },
            { "FlameRogue/FlameRogueFireBlastState", Warns },
            { "ThunderKnight/ThunderKnightThunderBoomState", Warns },
            { "WindKnight/WindKnightWindSlashState", Warns },
            { "WindMage/WindMageSummonTwister", Warns },
            { "LaserOrb/LaserOrbAttackState", "only shows where its lasers will go, in the second step, which every copy is given too" },
            { "FrostArcher/FrostArcherArrowShowerState", "each arrow has a place from the host, and one that is owed comes down after the blow (GroundAims.Leaves)" },
            { "Enemy/RegenState", "heals only as the host says (EnemyHeals)" },
            { "MiniBoss/MiniBossRegenState", "heals only as the host says (EnemyHeals)" },
            { "SuperMovingStatue/GroundSlamState", "the game never makes a super moving statue (EnemyKindsProof.Unused)" },
        };

        // Attacks that are no SkillState, and what tells a guest how far the host's was if not the count of its parts.
        private const string Shoots = "all it does is to shoot, and shots are counted one by one (EnemyShots)", NeverMade = "the game never makes a contestant (EnemyKindsProof.Unused)";
        private static readonly Dictionary<string, string> NoSkill = new Dictionary<string, string>
        {
            { "BasicMinion/MinionAttackState", "only what the attacks of the minions are built on, and those are counted" },
            { "Contestant/AttackState", NeverMade },
            { "Contestant/FireballState", NeverMade },
            { "Contestant/SwordThrowState", NeverMade },
            { "EnemyTurret/TurretAttackState", Shoots },
            { "OrbShootFamiliar/OrbShootAttackState", Shoots },
            { "PoisonPlant/PoisonPlantAttackState", Shoots },
            { "OrbMetalFamiliar/SpinAttackState", "flies at somebody, moved by the stream, and only sounds as it begins" },
        };
        private static readonly string[] NoAttack = { "IntroState", "OutroState", "IdleState", "DeadState", "FallState", "RepositionState" }; // these strike nobody

        // What only a picture calls (an event in its clip, which no code names) shows nothing in the state that plays it. Hit right after it, an enemy had done it on the host's
        // screen alone: a mimic's bite. So each such method of an enemy is here, with what tells a guest of it.
        private const string ByTime = "a copy that is behind does it as the blow comes, by the length of the host's attack (EnemyStateSync.SoundsOfThePicture)",
            Step = "a puff at one step of its way, which each copy goes by itself", Falls = "belongs to its death, which nothing ends";
        private static readonly Dictionary<string, string> ByPicture = new Dictionary<string, string>
        {
            { "Coffin::Land", "a note of its attack, which a blow and a death tell of (AttackBeats.Landed)" },
            { "MimicEnemy::PlayChompEffect", "a blow and a death tell of it (MimicBite)" },
            { "SuperCoffin::StompEffect", ByTime },
            { "SuperCoffin::CatchBlock", ByTime },
            { "LightningBoss::DropHammerEffect", ByTime },
            { "FlameZoneEnemy::PlayFootstep", Step },
            { "MovingStatue::EmitFootstepDust", Step },
            { "Pinata::PlayRunEffect", Step },
            { "ThunderZoneEnemy::EmitSpark", Step },
            { "ThunderZoneEnemy::EmitDestroyEffects", Falls },
            { "WaterMinion::PlayDeadEffects", Falls },
        };

        private static readonly HashSet<string> Engine = new HashSet<string> { "Awake", "Start", "Update", "FixedUpdate", "LateUpdate" }; // and all that begin with On

        private static List<string> OfPictures(ModuleDefinition game, Dictionary<string, TypeDefinition> types, Func<TypeDefinition?, string, bool> isOne)
        {
            var called = new HashSet<string>();
            foreach (var method in game.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
                foreach (var line in method.Body.Instructions)
                    if (line.Operand is MethodReference one) called.Add(one.DeclaringType.FullName + "::" + one.Name);
            var found = new List<string>();
            foreach (var type in types.Values.Where(t => isOne(t, "Enemy") || isOne(t, "BasicMinion")))
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody || method.IsStatic || method.IsVirtual || method.IsConstructor || method.Parameters.Count > 1 || method.ReturnType.FullName != "System.Void"
                        || Engine.Contains(method.Name) || method.Name.StartsWith("On", StringComparison.Ordinal)
                        || types.Values.Any(t => (isOne(t, type.FullName) || isOne(type, t.FullName)) && called.Contains(t.FullName + "::" + method.Name))) continue;
                    if (Shown(type, type, method.Name, types, new HashSet<string>()).Any()) found.Add(type.FullName + "::" + method.Name);
                }
            return found;
        }

        // Attacks, bosses' too, that show something in a step of the physics but not in the first. The fire boss's combo and the air boss's gale do so in the first: hit in that
        // frame, the fire boss had burst off on the host's screen alone (hit-count 2026-12-29_01-21-54, 191.6 s).
        private static readonly Dictionary<string, string> LaterSteps = new Dictionary<string, string>
        {
            { "BlobRoller/BlobRollState", "its hum is asked for by HasShownSomething, and ComeOff takes that step" },
            { "FinalBoss/FinalBossDashState", "at the end of his way, by a clock; its beginning shows in OnEnter" },
            { "FinalBoss/FinalBossWaterAttackState", "after its shot has begun, and AttackBeats counts those" },
            { "SuperKnight/SuperKnightLungeState", "at the end of its lunge; the beginning is asked for by SetOffBy" },
            { "ThunderRogue/ThunderRogueTeleStrikeState", "at the end of its way through the air, which HasShownSomething asks for" },
            { "ThunderRogue/ThunderRogueThunderDropState", "at the end of its way through the air, which HasShownSomething asks for" },
        };

        private static readonly string[] Steps = { "Update", "FixedUpdate", "WindupUpdate" };

        internal static List<string> Faults(string dll, string managed)
        {
            var mod = Opened.Of(dll);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var types = game.GetTypes().ToDictionary(t => t.FullName);
                TypeDefinition? Base(TypeDefinition type) => type.BaseType != null && types.TryGetValue(type.BaseType.FullName, out var up) ? up : null;
                bool Is(TypeDefinition? type, string name)
                {
                    for (; type != null; type = Base(type)) if (type.FullName == name) return true;
                    return false;
                }
                var asked = Asked(mod);
                var counted = Named(mod.GetTypes().First(t => t.Name == "AttackBeats").Methods.First(m => m.Name == "CountsForDeath"));
                counted.UnionWith(Named(mod.GetTypes().First(t => t.Name == "EnemyStateSync").Methods.First(m => m.Name == "CameOff" && m.IsStatic)));
                var shows = new Dictionary<string, string>();
                foreach (var type in types.Values)
                {
                    if (type.IsAbstract || !Is(type, Skill) || type.FullName == Skill || Is(type, "Boss/BossSkillState")) continue;
                    var seen = new HashSet<string>();
                    string what = string.Join(", ", Steps.SelectMany(step => Shown(type, type, step, types, seen)).Distinct().Take(4).ToArray());
                    if (what.Length > 0) shows[type.FullName] = what;
                }
                var known = shows.Keys.Where(name => asked.Any(one => Is(types[name], one))).ToList();
                var faults = shows.Where(one => !known.Contains(one.Key) && !Left.ContainsKey(one.Key)).OrderBy(one => one.Key, StringComparer.Ordinal)
                    .Select(one => $"{one.Key} lets something off outside of ExecuteSkill ({one.Value}): a blow must say so (EnemyStateSync.SetOffBy), or it goes into tools/PatchCheck/SettingOff.cs with the reason").ToList();
                faults.AddRange(Left.Keys.Where(one => !shows.ContainsKey(one)).Select(one => $"{one} lets nothing off outside of ExecuteSkill: take it off the list in tools/PatchCheck/SettingOff.cs"));
                faults.AddRange(Left.Keys.Where(known.Contains).Select(one => $"{one} is asked by HasLetOff: take it off the list in tools/PatchCheck/SettingOff.cs"));
                // A copy must not let go once the host's attack has ended without. AttackBeats sees to it for all that it counts; the kinds that it leaves out for their own steps need it said.
                var own = Named(mod.GetTypes().First(t => t.Name == "AttackBeats").Methods.First(m => m.Name == "HasOwnSteps"));
                var stopped = Named(mod.GetTypes().First(t => t.Name == "EnemyStateSync").Methods.First(m => m.Name == "IsAboutToLetGo"));
                faults.AddRange(own.Where(one => one != "Mage/BaseSpreadShotState" && !stopped.Contains(one)).Select(one =>
                    $"{one} counts its own steps, and nothing stops a copy that lets go in the frame in which its enemy falls: add it to EnemyStateSync.IsAboutToLetGo"));
                if (!own.Contains("Mage/BaseSpreadShotState")) faults.Add("no mage counts its own steps: tools/PatchCheck/SettingOff.cs looks for the wrong thing");
                // A copy has its first step of the physics only two frames after its attack began, and the host's has it before its first Update.
                var inAStep = types.Values.Where(t => !t.IsAbstract && Is(t, Skill) && Shown(t, t, "FixedUpdate", types, new HashSet<string>()).Any()).Select(t => t.FullName).ToList();
                var taken = Named(mod.GetTypes().First(t => t.Name == "EnemyStateSync").Methods.First(m => m.Name == "ShowsInItsFirstStep"));
                bool Taken(string one) => taken.Any(kind => Is(types[one], kind));
                faults.AddRange(inAStep.Where(one => !Taken(one) && !LaterSteps.ContainsKey(one)).Select(one =>
                    $"{one} shows something in a step of the physics. If it can be the first one: EnemyStateSync.ShowsInItsFirstStep, else LaterSteps in tools/PatchCheck/SettingOff.cs with the reason"));
                faults.AddRange(LaterSteps.Keys.Where(one => !inAStep.Contains(one) || Taken(one)).Select(one => $"{one} shows nothing in a step of the physics, or is taken care of now: take it off LaterSteps in tools/PatchCheck/SettingOff.cs"));
                if (!inAStep.Any(Taken)) faults.Add("no attack that shows something in its first step of the physics was found: tools/PatchCheck/SettingOff.cs looks for the wrong thing");
                // The mark of some is set in a step of the physics, which the count of the parts can forbid: ComeOff takes that step for them.
                var steps = Named(mod.GetTypes().First(t => t.Name == "EnemyStateSync").Methods.First(m => m.Name == "SetsOffInPhysics"));
                var inPhysics = known.Where(one => MarkOfPhysics(types[one], types, Marks(mod)) != null).ToList();
                faults.AddRange(inPhysics.Where(one => !steps.Any(kind => Is(types[one], kind))).Select(one =>
                    $"{one} lets off in its FixedUpdate ({MarkOfPhysics(types[one], types, Marks(mod))}): add it to EnemyStateSync.SetsOffInPhysics, or a copy that is a step behind never does it"));
                faults.AddRange(steps.Where(kind => !inPhysics.Any(one => Is(types[one], kind))).Select(one => $"{one} lets nothing off in its FixedUpdate: take it off EnemyStateSync.SetsOffInPhysics"));
                // A beam hums from its first Update on, one frame after it came out: a blow has to say whether the host's did.
                var beams = types.Values.Where(t => t.FullName != "Laser" && t.Methods.Any(m => m.HasBody && m.Body.Instructions.Any(i =>
                    i.Operand is MethodReference called && called.DeclaringType.FullName == "Laser" && called.Name == "Activate"))).Select(t => t.FullName).ToList();
                var hums = Named(mod.GetTypes().First(t => t.Name == "EnemyStateSync").Methods.First(m => m.Name == "BeamIsOver"));
                faults.AddRange(beams.Where(one => !hums.Any(kind => Is(types[one], kind))).Select(one => $"{one} lights a beam, which hums a frame later: add it to EnemyStateSync.BeamIsOver and RushNotes"));
                if (beams.Count == 0) faults.Add("no attack that lights a beam was found: tools/PatchCheck/SettingOff.cs looks for the wrong thing");
                // An enemy that keeps a second picture beside its own, as the air boss his ball: that sounds too, and an end that comes early here must look at it.
                var second = types.Values.Where(t => Is(t, "Enemy") && t.FullName != "Entity" && t.Fields.Any(f => !f.IsStatic && f.FieldType.FullName == "UnityEngine.Animator")).Select(t => t.FullName).ToList();
                var beside = Named(mod.GetTypes().First(t => t.Name == "EnemyStateSync").Methods.First(m => m.Name == "PictureBeside"));
                faults.AddRange(second.Where(one => !beside.Contains(one)).Select(one => $"{one} keeps a picture beside its own: add it to EnemyStateSync.PictureBeside, or a copy that goes on early leaves out its sound"));
                faults.AddRange(beside.Where(one => types.ContainsKey(one) && Is(types[one], "Enemy") && one != "Enemy" && !second.Contains(one)).Select(one => $"{one} keeps no picture beside its own: take it off EnemyStateSync.PictureBeside"));
                if (second.Count == 0) faults.Add("no enemy with a second picture was found: tools/PatchCheck/SettingOff.cs looks for the wrong thing");
                var ofPictures = OfPictures(game, types, Is);
                faults.AddRange(ofPictures.Where(one => !ByPicture.ContainsKey(one)).Select(one => $"{one} is called by a picture only, and shows something: a blow right after it must tell guests, or it goes into ByPicture in tools/PatchCheck/SettingOff.cs with the reason"));
                faults.AddRange(ByPicture.Keys.Where(one => !ofPictures.Contains(one)).Select(one => $"{one} is not called by a picture only, or shows nothing: take it off ByPicture in tools/PatchCheck/SettingOff.cs"));
                // Attacks that are no SkillState. A metal orb died before its burst, and burst on both guests all the same.
                var others = new Dictionary<string, string>();
                foreach (var type in types.Values)
                {
                    if (type.IsAbstract || type.DeclaringType == null || Is(type, Skill) || !IsState(type) || !Is(type.DeclaringType, "Enemy") && !Is(type.DeclaringType, "BasicMinion")
                        || NoAttack.Any(end => type.Name.EndsWith(end, StringComparison.Ordinal))) continue;
                    var seen = new HashSet<string>();
                    string what = string.Join(", ", Steps.SelectMany(step => Shown(type, type, step, types, seen)).Distinct().Take(4).ToArray());
                    if (what.Length > 0) others[type.FullName] = what;
                }
                bool IsState(TypeDefinition? type)
                {
                    for (; type != null; type = Base(type)) if (type.BaseType != null && type.BaseType.Name == "State`1") return true;
                    return false;
                }
                bool Told(string one) => counted.Any(kind => Is(types[one], kind));
                faults.AddRange(others.Keys.Where(one => !Told(one) && !NoSkill.ContainsKey(one)).OrderBy(one => one, StringComparer.Ordinal).Select(one =>
                    $"{one} lets something off ({others[one]}), and its death does not say how far it was: add it to AttackBeats.CountsForDeath, or to NoSkill in tools/PatchCheck/SettingOff.cs with the reason"));
                faults.AddRange(NoSkill.Keys.Where(one => !others.ContainsKey(one) || Told(one)).Select(one => $"{one} lets nothing off, or is asked for now: take it off NoSkill in tools/PatchCheck/SettingOff.cs"));
                if (!others.Keys.Any(Told)) faults.Add("no attack without a SkillState was found: tools/PatchCheck/SettingOff.cs looks for the wrong thing");
                if (known.Count == 0) faults.Add("no attack that strikes outside of ExecuteSkill was found: tools/PatchCheck/SettingOff.cs looks for the wrong thing");
                Console.WriteLine($"{shows.Count} attacks of enemies that let something off outside of ExecuteSkill: {known.Count} that a blow tells of, {shows.Keys.Count(Left.ContainsKey)} left with a reason");
                return faults;
            }
        }

        private const string Skill = "Enemy/SkillState";

        // The names of the game's fields that EnemyStateSync reads, among them all marks of HasLetOff.
        // A FieldRef has the name in the static constructor; since O1333 HasLetOff reads the field itself.
        private static HashSet<string> Marks(ModuleDefinition mod)
        {
            var sync = mod.GetTypes().First(t => t.Name == "EnemyStateSync");
            var marks = new HashSet<string>(sync.Methods.Where(m => m.Name == ".cctor").SelectMany(m => m.Body.Instructions).Where(line => line.OpCode.Code == Code.Ldstr).Select(line => (string)line.Operand));
            var seen = new HashSet<MethodDefinition>();
            void Read(MethodDefinition of)
            {
                if (!seen.Add(of) || !of.HasBody) return;
                foreach (var line in of.Body.Instructions)
                    if (line.OpCode.Code == Code.Ldfld && line.Operand is FieldReference field && field.DeclaringType.Scope.Name.StartsWith("Assembly-CSharp", StringComparison.Ordinal)) marks.Add(field.Name);
                    else if (line.Operand is MethodDefinition called && called.Module == mod) Read(called);
            }
            Read(sync.Methods.First(m => m.Name == "HasLetOff"));
            return marks;
        }

        // The mark that this attack sets in its FixedUpdate and in no other step. Beginning and ending an attack only take marks back.
        private static string? MarkOfPhysics(TypeDefinition attack, Dictionary<string, TypeDefinition> types, HashSet<string> marks)
        {
            // The thunder rogue's two lightning moves have it from the state that they are made from.
            if (attack.FullName == Skill) return null;
            if (attack.BaseType != null && types.TryGetValue(attack.BaseType.FullName, out var up) && MarkOfPhysics(up, types, marks) is string its) return its;
            IEnumerable<string> SetIn(Func<string, bool> method) => attack.Methods.Where(m => m.HasBody && method(m.Name)).SelectMany(m => m.Body.Instructions)
                .Where(line => line.OpCode.Code == Code.Stfld && ((FieldReference)line.Operand).DeclaringType.FullName == attack.FullName).Select(line => ((FieldReference)line.Operand).Name);
            var others = new HashSet<string>(SetIn(name => name == "Update" || name == "ExecuteSkill" || name == "WindupUpdate"));
            return SetIn(name => name == "FixedUpdate").FirstOrDefault(field => marks.Contains(field) && !others.Contains(field));
        }

        // The game's types that this method and those that it calls ask for.
        private static HashSet<string> Named(MethodDefinition method)
        {
            var found = new HashSet<string>();
            foreach (var line in method.Body.Instructions)
                if (line.OpCode.Code == Code.Isinst) found.Add(((TypeReference)line.Operand).FullName);
                else if (line.Operand is MethodDefinition called && called.HasBody && called != method) found.UnionWith(Named(called));
            return found;
        }

        // The game's types that HasLetOff and what it calls look for, and those of the table SetOffBy.
        private static HashSet<string> Asked(ModuleDefinition mod)
        {
            var sync = mod.GetTypes().First(t => t.Name == "EnemyStateSync");
            var found = new HashSet<string>();
            var seen = new HashSet<MethodDefinition>();
            void Read(MethodDefinition of)
            {
                if (!seen.Add(of) || !of.HasBody) return;
                foreach (var line in of.Body.Instructions)
                {
                    if (line.OpCode.Code == Code.Isinst) found.Add(((TypeReference)line.Operand).FullName);
                    else if (line.Operand is MethodDefinition called && called.Module == mod) Read(called);
                }
            }
            Read(sync.Methods.First(m => m.Name == "HasLetOff"));
            var table = new List<string>();
            foreach (var line in sync.Methods.First(m => m.Name == ".cctor").Body.Instructions)
            {
                if (line.OpCode.Code == Code.Newobj && ((MethodReference)line.Operand).DeclaringType.Name == "Dictionary`2") table.Clear();
                if (line.OpCode.Code == Code.Ldtoken && line.Operand is TypeReference type) table.Add(type.FullName);
                if (line.OpCode.Code == Code.Stsfld && ((FieldReference)line.Operand).Name == "SetOffBy") found.UnionWith(table);
            }
            // Not by itself: it says nothing about the one kind that is meant.
            found.Remove(Skill);
            return found;
        }

        // What the method of that name does for an object of type "of" that somebody could see, hear or be hurt by, in it and in what it calls of the object's
        // own. ExecuteSkill is left out: that is where the mark is set.
        private static IEnumerable<string> Shown(TypeDefinition of, TypeDefinition from, string name, Dictionary<string, TypeDefinition> types, HashSet<string> seen)
        {
            MethodDefinition? method = null;
            for (var type = from; type != null && type.FullName != Skill && method == null; type = type.BaseType != null && types.TryGetValue(type.BaseType.FullName, out var up) ? up : null)
                method = type.Methods.FirstOrDefault(m => m.Name == name && m.HasBody);
            if (method == null || name == "ExecuteSkill" || name == "ExitTransition" || !seen.Add(method.FullName)) yield break;
            foreach (var line in method.Body.Instructions)
            {
                if (!(line.Operand is MethodReference called)) continue;
                string owner = called.DeclaringType.Name;
                if (owner == "SoundManager" && called.Name.StartsWith("Play", StringComparison.Ordinal) || called.Name.StartsWith("Emit", StringComparison.Ordinal)
                    || called.Name == "GetPoolItem" || called.Name == "Instantiate" || called.Name == "SetAttackInfo" || owner == "Attack")
                    yield return owner + "." + called.Name;
                else if (types.TryGetValue(called.DeclaringType.FullName, out var its) && its.FullName != Skill && IsOwn(of, its, types))
                    foreach (string more in Shown(of, line.OpCode.Code == Code.Callvirt ? of : its, called.Name, types, seen)) yield return more;
            }
        }

        private static bool IsOwn(TypeDefinition of, TypeDefinition its, Dictionary<string, TypeDefinition> types)
        {
            for (TypeDefinition? type = of; type != null; type = type.BaseType != null && types.TryGetValue(type.BaseType.FullName, out var up) ? up : null)
                if (type == its) return true;
            return false;
        }
    }
}
