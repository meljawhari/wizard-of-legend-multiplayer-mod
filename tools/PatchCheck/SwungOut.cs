using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A basic arcana can hand its strike to a thing that then goes on without the wizard. If the blow came before the strike on the host and after it on a guest,
    // that thing goes on for the guest alone: both swords of Ice Charge burst after the blow (soak-versus-4p 2026-12-29_22-02-09, 601.9 s). So each thing that the ExecuteAttack
    // of an arcana takes from a field of its own, or puts there, is in CastThings.Makers or HeldShots, or here with the reason.
    internal static class SwungOut
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "EarthSpikeBasic.curEarthSpike", "it ends whenever the state ends, and the blow ends the state here too" },
            { "EarthSpikeBasic.spriteSorter", "it only says what is drawn before what" },
            { "FlameStrikeBasic.currentEffect", "the glow of the charge, which the swing itself puts out" },
            { "IceDaggerBasic.leftAtkObj", "CreateAttackObject made it, and that is in CastThings.Makers" },
            { "IceDaggerBasic.rightAtkObj", "CreateAttackObject made it, and that is in CastThings.Makers" },
            { "ShockTouchBasic.shockTouchObj", "the currentAttackObject of MeleeAttackState, which is in CastThings.Makers" },
            { "UseEarthAxeBasic.currentEA", "the same axe as its currentAttackObject, which is in CastThings.Makers" },
            { "UseLightningFistBasic.auraEffect", "the glow of the charge, which goes with the swing and whenever the state ends" },
            { "UseLightningFistBasic.chargeEffect", "the glow of the charge, which goes with the swing and whenever the state ends" },
            { "UseMobiusIgnition.currentMarker", "the mark on somebody whom the swing has hit: no swing makes it, only its hit" },
        };

        // The same for an arcana that lets go of a thing (sets its field to null) as it does its work and stops it in OnExit before that: HeldShots.SetOff, or here with the reason.
        // Shots are not asked for: the host says how many its wizard still held (WizardHit.Held).
        private static readonly Dictionary<string, string> Harmless = new Dictionary<string, string>
        {
            { "FreezingLungeState.currentFL", "it is reset before the arcana lets go of it" },
            { "UseEarthDrill.currentED", "it is reset before the arcana lets go of it" },
            { "UseExplosiveCharge.currentAtk", "EndAttack ends the strike before the arcana lets go of it" },
            { "UseExplosiveCharge.effectEmitter", "the sparks of that strike: it stops them before the arcana lets go of them" },
            { "UseFlamePunch.currentFP", "it carries the wizard's own move, which the blow ends here too (RefusedThings.cs)" },
            { "UseFrostBlock.currentFB", "the block stays as long either way: OnExit only stops it from going with the wizard" },
            { "UseGraspingEarth.castCircle", "the circle on the floor: it is reset before the arcana lets go of it" },
            { "UsePiercingShock.currentPS", "it is reset before the arcana lets go of it" },
            { "UseShieldCharge.currentSC", "it explodes or is reset before the arcana lets go of it" },
        };

        // And an arcana whose OnExit asks the thing itself whether it may still stop it: from some moment on the thing goes off without its wizard, and how many things the cast has made says nothing
        // of that moment. A Dragon Breath blew up on its player's screen alone (clear-view-versus-4p 2027-01-02_02-54-28, 61.7 s). Each with what tells the moment.
        private static readonly Dictionary<string, string> Asked = new Dictionary<string, string>
        {
            { "SummonTumbleFistState TumbleFist.attackCompleted", "the fist is over by then and strikes no more: the game only does not stop it twice" },
            { "TeleStrikeState PlayerMarker.isActive", "the circle under the wizard itself, which its touch asks for and not its end" },
            { "ThrowIceLance IceLance.thrown", "HeldShots.cs: the host says how many lances its wizard still held" },
            { "UseAquaBlitz AquaBlitzBall.activated", "UnthrownBalls.cs: a ball counts as it is thrown" },
            { "UseDragonBreath DragonBreath.blastQueued", "LateStrikes.cs and DragonBreaths.cs: the moment counts as a strike and as a step of the cast" },
        };

        private static List<string> AskedByTheEnd(ModuleDefinition game)
        {
            var found = new HashSet<string>();
            foreach (var state in game.GetType("Player").NestedTypes.Where(type => Comes(type, "SkillState")))
                foreach (var step in Steps(state, "OnExit"))
                    if (step.OpCode == OpCodes.Ldfld && step.Operand is FieldDefinition field && field.FieldType.MetadataType == MetadataType.Boolean
                        && field.DeclaringType.DeclaringType == null && Comes(field.DeclaringType, "MonoBehaviour") && !Comes(field.DeclaringType, "Entity") && field.DeclaringType.Name != "Health") // its own body and whom it struck
                        found.Add(state.Name + " " + field.DeclaringType.Name + "." + field.Name);
            return found.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        private static IEnumerable<string> Unanswered(ICollection<string> found, ICollection<string> known) =>
            found.Where(one => !known.Contains(one)).Select(one => $"{one}: as it ends, this arcana asks its thing whether it may still stop it. A blow before that moment on the host and after it on a guest leaves the thing on one screen: "
                    + "count the moment (LateStrikes.cs, Kind.Has), and name it in Asked in tools/PatchCheck/SwungOut.cs")
                .Concat(known.Where(one => !found.Contains(one)).Select(one => $"{one} is asked by no end of a cast: take it out of Asked in tools/PatchCheck/SwungOut.cs"));

        internal static List<string> Faults(Assembly mod, string managed)
        {
            const BindingFlags All = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var makers = (string[])(mod.GetType("WolMultiplayer.CastThings", true)!.GetField("Makers", All) ?? throw new MissingFieldException("CastThings", "Makers")).GetValue(null)!;
            var known = new HashSet<string>(makers.Select(line => line.Split(' ')).SelectMany(words => words.Skip(2).Select(field => words[0] + "." + field)));
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var found = InGame(game);
                Console.WriteLine($"{found.Count} things with which a basic arcana strikes and that go on without its wizard: {found.Count(known.Contains)} taken back after a blow, {found.Count(Left.ContainsKey)} with a reason");
                var faults = Compare(found, known, Left.Keys);
                var setOff = (System.Collections.IDictionary)(mod.GetType("WolMultiplayer.HeldShots", true)!.GetField("SetOff", All) ?? throw new MissingFieldException("HeldShots", "SetOff")).GetValue(null)!;
                var arcana = new HashSet<string>(setOff.Keys.Cast<Type>().Select(type => type.Name));
                var letGo = LetGo(game);
                Console.WriteLine($"{letGo.Count} things that an arcana lets go of as it does its work and stops before: {letGo.Count(one => arcana.Contains(one.Split('.')[0]))} taken back after a blow, {letGo.Count(Harmless.ContainsKey)} with a reason");
                faults.AddRange(Compare(letGo, letGo.FindAll(one => arcana.Contains(one.Split('.')[0])), Harmless.Keys));
                var asked = AskedByTheEnd(game);
                Console.WriteLine($"{asked.Count} things that an arcana asks as it ends whether it may still stop them");
                faults.AddRange(Unanswered(asked, Asked.Keys));
                return faults;
            }
        }

        private static List<string> Compare(ICollection<string> found, ICollection<string> known, ICollection<string> left)
        {
            var faults = found.Where(one => !known.Contains(one) && !left.Contains(one))
                .Select(one => $"{one}: the arcana strikes with it, and a blow that came before that on the host does not end it on a guest's screen: add it to CastThings.Makers (what the arcana lets go of: to HeldShots.SetOff), or to tools/PatchCheck/SwungOut.cs with the reason").ToList();
            faults.AddRange(left.Where(one => !found.Contains(one) || known.Contains(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/SwungOut.cs"));
            if (found.Count == 0) faults.Add("no arcana that strikes with a thing was found: tools/PatchCheck/SwungOut.cs looks for the wrong thing");
            return faults;
        }

        private static List<string> LetGo(ModuleDefinition game)
        {
            var found = new HashSet<string>();
            foreach (var state in game.GetType("Player").NestedTypes.Where(type => Comes(type, "SkillState")))
            {
                var atTheEnd = new HashSet<FieldDefinition>(Steps(state, "OnExit").Select(step => step.Operand).OfType<FieldDefinition>());
                foreach (var step in Steps(state, "ExecuteSkill"))
                    if (step.OpCode == OpCodes.Stfld && step.Previous?.OpCode == OpCodes.Ldnull && step.Operand is FieldDefinition field && atTheEnd.Contains(field)
                        && Comes(field.FieldType as TypeDefinition, "MonoBehaviour") && !Comes(field.FieldType as TypeDefinition, "Projectile")) found.Add(state.Name + "." + field.Name);
            }
            return found.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        // Of this method and of those of the same class that it calls.
        private static IEnumerable<Instruction> Steps(TypeDefinition state, string name)
        {
            var seen = new HashSet<MethodDefinition>();
            var open = new Queue<MethodDefinition>(state.Methods.Where(one => one.Name == name && one.HasBody));
            while (open.Count > 0)
            {
                var method = open.Dequeue();
                if (!seen.Add(method)) continue;
                foreach (var step in method.Body.Instructions)
                {
                    yield return step;
                    if (step.Operand is MethodDefinition called && called.DeclaringType == state && called.HasBody) open.Enqueue(called);
                }
            }
        }

        private static List<string> InGame(ModuleDefinition game)
        {
            var found = new HashSet<string>();
            foreach (var state in game.GetType("Player").NestedTypes.Where(type => Comes(type, "MeleeAttackState")))
                foreach (var step in Steps(state, "ExecuteAttack"))
                    if (step.Operand is FieldDefinition field && field.DeclaringType == state && !field.IsStatic && Comes(field.FieldType as TypeDefinition, "MonoBehaviour")) found.Add(state.Name + "." + field.Name);
            return found.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }

        private static bool Comes(TypeDefinition? type, string from)
        {
            for (; type != null; type = type.BaseType as TypeDefinition)
                if (type.Name == from || type.BaseType?.Name == from) return true;
            return false;
        }

        /// <summary>The check sees what it is for. null = it does.</summary>
        internal static string? FindsFaults()
        {
            string[] none = { }, sword = { "A.sword" };
            if (Compare(sword, none, none).Count != 1) return "SwungOut: a thing that nobody lists is no fault";
            if (Compare(sword, sword, none).Count != 0) return "SwungOut: a thing that is listed is a fault";
            if (Compare(sword, sword, sword).Count != 1) return "SwungOut: a reason too many is no fault";
            if (Unanswered(sword, none).Count() != 1 || Unanswered(none, sword).Count() != 1 || Unanswered(sword, sword).Any()) return "SwungOut: a thing that is asked as a cast ends is not seen, or a good one is a fault";
            return Compare(none, none, none).Count == 1 ? null : "SwungOut: nothing found is no fault";
        }
    }
}
