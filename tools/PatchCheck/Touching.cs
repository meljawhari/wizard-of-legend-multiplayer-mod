using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // An enemy's attack state that goes on differently once it has touched somebody (AttackTouchSync.States): if its handler never looks at whom it touched, a crate
    // counts as well, and crates break on each screen at another moment. The host must then tell of things too: AttackTouchSync.ByAnything.
    // The handlers are those that such a state adds to the events of an attack.
    internal static class Touching
    {
        // The word about a touch names the state by its number. Where one state strikes in several parts, each with a touch of its own, that is not enough: the word about the air boss's second
        // tornado met the first (own-kicks 2026-12-29_18-36-37). A state that counts its parts needs a line here, with the reason or what tells them apart.
        private static readonly Dictionary<string, string> InParts = new Dictionary<string, string>
        {
            { "ThunderRogue/ThunderRogueTeleStrikeState", "only the first strike has the handler; the three that it counts follow from its touch" },
            { "AirBoss/AirBossTornadoDashState", "the word says with which dash (AttackTouchWire.DashOf)" },
            { "FireBoss/FireBossFireDashState", "a burst is gone after 0.125 s, the next comes 0.47 s after it at the earliest: a dash of 0.25 s, before it half a wind-up of at least 0.44 s" },
            { "SuperBlob/SuperBlobAttackState", "each jump enters the state anew, which gets another number" },
        };

        private static bool Counts(TypeDefinition type)
        {
            for (var one = type; one != null && one.DeclaringType != null; one = one.BaseType?.Resolve())
                foreach (var step in one.Methods.Where(m => m.HasBody && !m.IsConstructor).SelectMany(m => m.Body.Instructions))
                    if (step.OpCode == OpCodes.Stfld && ((FieldReference)step.Operand).FieldType.MetadataType == MetadataType.Int32 && step.Previous?.OpCode == OpCodes.Add) return true;
            return false;
        }

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var sync = mod.GetType("WolMultiplayer.AttackTouchSync", true);
            object Field(string name) => (sync.GetField(name, BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingFieldException("AttackTouchSync", name)).GetValue(null);
            var states = ((System.Collections.IDictionary)Field("States")).Keys.Cast<Type>().Select(NameOf).ToList();
            var byAnything = new HashSet<string>(((IEnumerable<Type>)Field("ByAnything")).Select(NameOf));
            var byHelpers = new HashSet<string>(((IEnumerable<Type>)Field("ByHelpers")).Select(NameOf));
            var faults = new List<string>();
            int anything = 0, helpers = 0;
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (string name in states)
            {
                var type = game.GetType(name);
                var handlers = type == null ? new List<MethodDefinition>() : HandlersOf(type);
                if (handlers.Count == 0)
                {
                    faults.Add($"no handler of a touch was found in {name}: tools/PatchCheck/Touching.cs looks for the wrong thing");
                    continue;
                }
                if (Counts(type!) != InParts.ContainsKey(name)) faults.Add(InParts.ContainsKey(name) ? $"{name} counts no parts any more: take it off InParts in tools/PatchCheck/Touching.cs"
                    : $"{name} strikes in parts: a word about a touch must say with which (AttackTouchSync), or InParts in tools/PatchCheck/Touching.cs why that is not needed");
                bool any = handlers.Any(one => !LooksAtWhom(one));
                if (any) anything++;
                if (any && !byAnything.Contains(name)) faults.Add($"{name} goes on differently whatever it touches, a crate too: add it to AttackTouchSync.ByAnything");
                if (!any && byAnything.Contains(name)) faults.Add($"{name} looks at whom it touches: take it out of AttackTouchSync.ByAnything, or give it whom (AttackTouchSync.MeetAThing gives nobody)");
                // It looks, but only leaves out crates: what helps a wizard counts as one.
                bool helper = handlers.Any(one => LooksAtWhom(one) && !AsksForAWizard(one));
                if (helper) helpers++;
                if (helper != byHelpers.Contains(name)) faults.Add(helper ? $"{name} goes on differently after a touch of a minion or a likeness of ice too: add it to AttackTouchSync.ByHelpers"
                    : $"{name} goes by wizards only, or by anything: take it out of AttackTouchSync.ByHelpers");
            }
            faults.AddRange(byAnything.Where(one => !states.Contains(one)).Select(one => $"{one} is in AttackTouchSync.ByAnything and not in States"));
            faults.AddRange(byHelpers.Where(one => !states.Contains(one)).Select(one => $"{one} is in AttackTouchSync.ByHelpers and not in States"));
            if (helpers == 0) faults.Add("no attack that goes by a wizard's helper was found: tools/PatchCheck/Touching.cs looks for the wrong thing");
            if (anything == 0) faults.Add("no attack that goes by anything it touches was found: tools/PatchCheck/Touching.cs looks for the wrong thing");
            Console.WriteLine($"{states.Count} attacks that go on differently after a touch, {anything} of them whatever they touch, {helpers} after a wizard's helper too");
            return faults;
        }

        private static string NameOf(Type type) => type.FullName.Replace('+', '/');

        private static List<MethodDefinition> HandlersOf(TypeDefinition type)
        {
            var found = new HashSet<MethodDefinition>();
            foreach (var method in type.Methods.Where(m => m.HasBody))
                foreach (var step in method.Body.Instructions)
                    if (step.OpCode == OpCodes.Newobj && step.Operand is MethodReference made && made.DeclaringType.Name.EndsWith("CollisionEventHandler", StringComparison.Ordinal)
                        && step.Previous.Operand is MethodReference named && named.Resolve() is MethodDefinition handler && handler.DeclaringType == type)
                        found.Add(handler);
            return found.ToList();
        }

        private static bool AsksForAWizard(MethodDefinition handler) => handler.Body.Instructions.Any(step =>
            step.OpCode == OpCodes.Isinst && step.Operand is TypeReference kind && kind.Name == "Player");

        private static bool LooksAtWhom(MethodDefinition handler) => handler.Body.Instructions.Any(step =>
            step.OpCode == OpCodes.Ldarg_1 || (step.OpCode == OpCodes.Ldarg_S || step.OpCode == OpCodes.Ldarg) && step.Operand == handler.Parameters[0]);
    }
}
