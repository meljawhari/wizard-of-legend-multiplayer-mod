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
    // What an arcana makes in its ExecuteSkill is never made on the host if a blow comes before that, and a guest can be ahead. So each is in CutBefore,
    // or in CastThings, or here with the reason. The dragon of Dragon Grade was in none (moments-3 2026-12-29_03-25-04).
    // The work may be done by a method that ExecuteSkill calls: seekers and minions were missed for that (soak-versus-4p 2026-12-29_22-02-09).
    internal static class BeforeTheWork
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "FreezingLungeState", "its fist goes as the state ends, and the blow ends the state here too" },
            { "SummonTumbleFistState", "its fists go as the state ends (OnExit), and the blow ends the state here too" },
            { "SummonIceSwordState", "its sword goes as the state ends" },
            { "UseFireBlastState", "its blast goes as the state ends" },
            { "UsePiercingShock", "all of it goes as the state ends" },
            { "UseVineJump", "its whip and kick go as the state ends" },
        };

        // The word that the work is done can come as the cast begins (OnEnter calls ExecuteSkill), and what it makes in a later Update. Then the word proves nothing, and the host's wizard can be
        // hit in between: a whirl of Tornado Kick stood on every guest's screen (moments-1 2026-12-31_02-48-05). So each is in CutBefore.AFrameLater, is counted, or is here with the reason.
        private static readonly Dictionary<string, string> Later = new Dictionary<string, string>
        {
            // The strike at their end, long after the first things of the cast, so "it had made nothing" does not fit them. A copy that is behind makes it up (LateStrikes).
            // Of a copy that struck before the host's wizard was stopped, what stands there for a second goes out (LateStrikes.TakeAhead, Kind.Stands). A burst is over at once and stays.
            { "UseBlazingBlitz", "the last blow of the signature: a burst" },
            { "UseFlameWolf", "its burst, once it has met somebody" },
            { "UseMortalCoil", "the storm of the signature, once the coil has struck: TakeAhead" },
            { "UseThunderDrop", "the slam after the landing: a burst, and the late blast of the upgraded one: TakeAhead" },
        };

        // The work may also be a coroutine that ExecuteSkill starts: no blow stops it. Its body is a class of its own, so a look at the state's methods did not find
        // what it makes, and nobody took back a storm of chaos swords (soak-versus-4p 2026-12-30_08-25-10, 627.5 s).
        private static readonly Dictionary<string, string> Steps = new Dictionary<string, string>
        {
            { "SummonHomingMissilesState", "LateShots.EndCast: ShotTargetSync.EndCloud ends the cloud, and the missiles are counted as shots" },
            { "ShootBoltClaymore", "it only waits for the second press, and the claymore is counted as a shot" },
            { "UseChaosSwordSummon", "it only waits for the button, and the swords are counted as shots" },
            { "UseBuffSkill", "CutBefore.TakeBack ends the buff (CutCast.EndsBuff)" },
            { "UseFireBeam", "StepShots numbers its beams, and those beyond the host's go" },
        };

        // What the game asks to be told each time that any cast has done its work. A guest's cast tells it although the host's was cut before that: Chaos Weapons
        // flew off on the guest's screen alone (soak-versus-4p 2026-12-29_22-02-09).
        private static readonly Dictionary<string, string> Told = new Dictionary<string, string>
        {
            { "UseChaosWeapons.OnSkillExec", "WeaponsBack: the weapon comes back" },
            { "UseElectricAura.OnSkillUse", "ShotPlaceSync.AuraLooks: a guest's strikes where and when the host says" },
            { "UseAquaCooling.OnSkillUse", "it shortens cooldowns, and what is ready goes by the host's count" },
            { "OnBasicUseItem.OnSkillExec", "LateShots.RelicsOnBasic: the shot that the relic added goes out" },
            { "OnDashUseItem.OnSkillExec", "a dash says so as it begins, on both screens; the signature meter is the host's" },
            { "ChaosClone.OnParentDash", "a dash says so as it begins, so a cut one has told it on both screens; of one that never began see taken-along.tsv" },
            { "MeleeBasicNegatesProjectiles.OnMeleeBasicExec", "it switches something on at the swing itself, which ends with the swing" },
            { "WaterArcanaCountItem.OnSkillExec", "RelicChance: its owner's screen rolls and tells the others, so all agree" },
        };

        private static List<string> Listeners(ModuleDefinition game)
        {
            var told = new HashSet<string>();
            foreach (var method in game.GetTypes().SelectMany(type => type.Methods).Where(one => one.HasBody))
            {
                string? listener = null;
                foreach (var step in method.Body.Instructions)
                {
                    if (step.OpCode == OpCodes.Ldftn && step.Operand is MethodReference it) listener = it.DeclaringType.Name + "." + it.Name;
                    else if (step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field)
                    {
                        if (field.Name == "skillExecEventHandlers" && listener != null) told.Add(listener);
                        listener = null;
                    }
                }
            }
            return told.ToList();
        }

        private static bool CallsBase(Instruction step) =>
            step.OpCode == OpCodes.Call && step.Operand is MethodReference its && its.Name == "ExecuteSkill" && its.DeclaringType.Name == "SkillState";

        private static bool StartsSteps(TypeDefinition state, string from, HashSet<string> seen)
        {
            if (!seen.Add(from)) return false;
            var called = state.Methods.Where(one => one.Name == from && one.HasBody).SelectMany(one => one.Body.Instructions).Select(step => step.Operand).OfType<MethodReference>().ToList();
            return called.Any(one => one.Name == "StartCoroutine")
                || called.Where(one => one.DeclaringType.Name == state.Name).Select(one => one.Name).Distinct().ToList().Any(name => StartsSteps(state, name, seen));
        }

        // The game makes such a state, or one that comes from it, for a wizard. Some arcana are in the code only.
        private static HashSet<string> Used(ModuleDefinition game, TypeDefinition player)
        {
            var used = new HashSet<string>();
            foreach (var made in game.GetTypes().SelectMany(type => type.Methods).Where(one => one.HasBody).SelectMany(one => one.Body.Instructions)
                         .Where(step => step.OpCode == OpCodes.Newobj).Select(step => ((MethodReference)step.Operand).DeclaringType).Where(type => type.DeclaringType?.Name == "Player"))
                for (var type = player.NestedTypes.FirstOrDefault(one => one.Name == made.Name); type != null && used.Add(type.Name);)
                {
                    string? above = type.BaseType?.Name;
                    type = player.NestedTypes.FirstOrDefault(one => one.Name == above);
                }
            return used;
        }

        // By name, and through the state's own methods and those of the states that come from it.
        private static bool Reaches(TypeDefinition player, string state, string from, string maker, HashSet<string> seen)
        {
            if (from == maker) return true;
            if (!seen.Add(from)) return false;
            // All are nested in Player: no other assembly has to be there.
            bool IsIts(string? type) => type != null && (type == state || IsIts(player.NestedTypes.FirstOrDefault(one => one.Name == type)?.BaseType?.Name));
            return player.NestedTypes.Where(type => IsIts(type.Name)).SelectMany(type => type.Methods).Where(one => one.Name == from && one.HasBody).SelectMany(one => one.Body.Instructions)
                .Select(step => step.Operand).OfType<MethodReference>().Where(called => IsIts(called.DeclaringType.Name))
                .Select(called => called.Name).Distinct().ToList().Any(name => Reaches(player, state, name, maker, seen));
        }

        // Its own OnEnter calls ExecuteSkill, or that of the state it comes from.
        private static bool SaysSoAsItBegins(TypeDefinition player, string state)
        {
            for (var type = player.NestedTypes.FirstOrDefault(one => one.Name == state); type != null; type = player.NestedTypes.FirstOrDefault(one => one.Name == type.BaseType?.Name))
                if (type.Methods.FirstOrDefault(one => one.Name == "OnEnter" && one.HasBody) is { } enter)
                    return enter.Body.Instructions.Any(step => step.Operand is MethodReference its && its.Name == "ExecuteSkill");
            return false;
        }

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object List(string type, string name) => (mod.GetType("WolMultiplayer." + type, true).GetField(name, All) ?? throw new MissingFieldException(type, name)).GetValue(null);
            var atOnce = new HashSet<string>(((Type[])List("CutBefore", "AtOnce")).Select(one => one.Name));
            var inSteps = new HashSet<string>((string[])List("CutBefore", "InSteps"));
            var stepped = new HashSet<string>(inSteps.Select(one => one.Split(' ')[0]));
            var counted = new HashSet<string>(((string[])List("CastThings", "Makers")).Select(one => one.Split(' ')[0]));

            var numbered = new HashSet<string>((string[])List("StepShots", "Counted")); // and StepShots.Numbered takes back those beyond the host's
            var takenBack = new HashSet<string>(((Type[])List("StepShots", "Numbered")).Select(one => one.Name));
            var aFrameLater = new HashSet<string>(((Type[])List("CutBefore", "AFrameLater")).Select(one => one.Name));
            var later = new HashSet<string>();
            var faults = new List<string>();
            var found = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var told = Listeners(game);
                faults.AddRange(told.Where(one => !Told.ContainsKey(one)).Select(one =>
                    $"{one} does something each time that a cast has done its work, also for one of a guest that the host's was cut before: take it back, and say how in tools/PatchCheck/BeforeTheWork.cs"));
                faults.AddRange(Told.Keys.Where(one => !told.Contains(one)).Select(one => $"{one} is not told of casts: take it off the list in tools/PatchCheck/BeforeTheWork.cs"));
                Console.WriteLine($"{told.Count} arcana and relics that are told of every cast that has done its work, each with what a cut one means for it");
                var player = game.GetType("Player");
                foreach (object row in (IEnumerable)List("RefusedThings", "Makers"))
                {
                    string state = ((Type)row.GetType().GetField("State", All)!.GetValue(row)!).Name, maker = (string)row.GetType().GetField("Method", All)!.GetValue(row)!;
                    var work = player.NestedTypes.Single(one => one.Name == state).Methods.FirstOrDefault(one => one.Name == "ExecuteSkill" && one.HasBody);
                    if (work == null) continue;
                    var steps = work.Body.Instructions;
                    if (!Reaches(player, state, "ExecuteSkill", maker, new HashSet<string>())) continue;
                    found.Add(state);
                    if (atOnce.Contains(state))
                    {
                        if (!CallsBase(steps[1])) faults.Add($"{state} makes something before it says that its work is done: its makers belong in CutBefore.InSteps");
                    }
                    else if (stepped.Contains(state))
                    {
                        if (!inSteps.Contains(state + " " + maker)) faults.Add($"{state}.{maker} is not counted: add it to CutBefore.InSteps");
                    }
                    else if (!counted.Contains(state) && !Left.ContainsKey(state))
                        faults.Add($"{state}.{maker}: a guest makes it, and the host's wizard was hit before it did: add it to CutBefore, or to tools/PatchCheck/BeforeTheWork.cs with the reason");
                }
                foreach (object row in (IEnumerable)List("RefusedThings", "Makers"))
                {
                    string state = ((Type)row.GetType().GetField("State", All)!.GetValue(row)!).Name, maker = (string)row.GetType().GetField("Method", All)!.GetValue(row)!;
                    bool From(string method) => Reaches(player, state, method, maker, new HashSet<string>());
                    if (!SaysSoAsItBegins(player, state) || From("OnEnter") || From("ExecuteSkill") || !From("Update") && !From("FixedUpdate")) continue;
                    later.Add(state);
                    if (takenBack.Contains(state) && numbered.Contains(state + " " + maker)) continue;
                    if (!aFrameLater.Contains(state) && !counted.Contains(state) && !Later.ContainsKey(state))
                        faults.Add($"{state}.{maker}: it says that its work is done as it begins and makes this in a later Update: add it to CutBefore.AFrameLater and SwingWays.HasWorked, or to Later in tools/PatchCheck/BeforeTheWork.cs with the reason");
                }
                faults.AddRange(aFrameLater.Concat(Later.Keys).Where(one => !later.Contains(one)).Select(one =>
                    $"{one} makes nothing in an Update after it says that its work is done: take it off CutBefore.AFrameLater, or off Later in tools/PatchCheck/BeforeTheWork.cs"));
                Console.WriteLine($"{later.Count} arcana that say so as they begin and make something later: {later.Count(aFrameLater.Contains)} taken back when the host's was hit before that, {Later.Count} left with a reason");
                var used = Used(game, player);
                var inCoroutines = player.NestedTypes.Where(one => used.Contains(one.Name) && StartsSteps(one, "ExecuteSkill", new HashSet<string>())).ToList();
                foreach (var one in inCoroutines.Where(one => !Steps.ContainsKey(one.Name)))
                {
                    if (!atOnce.Contains(one.Name))
                        faults.Add($"{one.Name} starts a coroutine as it does its work, and no blow stops that: add it to CutBefore, or to Steps in tools/PatchCheck/BeforeTheWork.cs with the reason");
                    else if (!CallsBase(one.Methods.Single(its => its.Name == "ExecuteSkill" && its.HasBody).Body.Instructions[1]))
                        faults.Add($"{one.Name} starts its coroutine before it says that its work is done, so the host's word that it had not is no proof");
                    found.Add(one.Name);
                }
                faults.AddRange(Steps.Keys.Where(one => atOnce.Contains(one) || !inCoroutines.Exists(its => its.Name == one))
                    .Select(one => $"{one} needs no reason: take it off Steps in tools/PatchCheck/BeforeTheWork.cs"));
                if (inCoroutines.Count == 0) faults.Add("no arcana that starts a coroutine in ExecuteSkill was found: tools/PatchCheck/BeforeTheWork.cs looks for the wrong thing");
                Console.WriteLine($"{inCoroutines.Count} arcana that start a coroutine as they do their work: {inCoroutines.Count(one => atOnce.Contains(one.Name))} taken back when the host's was hit before that, {Steps.Count} left with a reason");
            }
            faults.AddRange(Left.Keys.Where(one => !found.Contains(one) || atOnce.Contains(one) || stepped.Contains(one) || counted.Contains(one))
                .Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/BeforeTheWork.cs"));
            faults.AddRange(atOnce.Concat(stepped).Where(one => !found.Contains(one)).Select(one => $"{one} makes nothing in ExecuteSkill that RefusedThings knows: take it out of CutBefore"));
            if (found.Count == 0) faults.Add("no arcana that makes something in ExecuteSkill was found: tools/PatchCheck/BeforeTheWork.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} arcana that make something as they do their work: {found.Count(one => atOnce.Contains(one) || stepped.Contains(one))} taken back when the host's was hit before that, {found.Count(Left.ContainsKey)} left with a reason");
            return faults;
        }
    }
}
