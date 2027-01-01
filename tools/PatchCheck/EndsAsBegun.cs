using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace WolMultiplayer.PatchCheck
{
    // The end of a session gives a field another value than the one it begins with: a time that is 0 at the start of the game and float.MinValue after a session. The game's check takes
    // that for something that the session left (host-quits 2026-12-30_08-03-10: WizardCopies._hitAt). Here the end of a session is called on each feature with nothing before it: what
    // that changes is made to begin like that, or SessionResidue says why it does no harm. The unit tests know only the features without a type of the game (WhatIsLeftTests).
    // Nothing of the engine runs here, so an end that asks it is judged up to there, and is counted.
    internal static class EndsAsBegun
    {
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private const string End = "OnSessionEnd";

        // Their Init, which does not run here, gives them what the end of a session does. One that is alike without it has to leave the list.
        private static readonly string[] ByInit = { "PingEmote._hostLimit", "SignatureBonusSync._counts" };

        /// <summary>Test builds only: players' builds have not the list of the game's check.</summary>
        internal static List<string> Faults(Assembly mod)
        {
            var residue = mod.GetType("WolMultiplayer.AutoTest.SessionResidue");
            if (residue == null) return new List<string>();
            var ends = HarmonyLib.AccessTools.GetTypesFromAssembly(mod).Where(type => type.Namespace == "WolMultiplayer" && EndOf(type) != null).ToList();
            var faults = new List<string>();
            var cutShort = new List<string>();
            var byInit = ByInit.ToList();
            foreach (var type in ends)
            {
                var all = Changed(residue, type, out bool whole);
                foreach (string changed in all.Where(one => !byInit.Remove(one.Substring(0, one.IndexOf(':')))))
                    faults.Add($"{changed}: the end of a session gives it another value than it begins with. Let it begin with that one, or say in SessionResidue why it does no harm");
                if (!whole) cutShort.Add(type.Name);
            }
            faults.AddRange(byInit.Select(name => $"{name} is as it begins after the end of a session: take it off the list in tools/PatchCheck/EndsAsBegun.cs"));
            if (ends.Count - cutShort.Count < 100) faults.Add($"only {ends.Count - cutShort.Count} of {ends.Count} features could end a session: EndsAsBegun.cs sees too little. Not whole: {string.Join(", ", cutShort.ToArray())}");
            return faults;
        }

        private static MethodInfo? EndOf(Type type) => type.GetMethod(End, All, null, Type.EmptyTypes, null);

        private static List<string> Changed(Type residue, Type type, out bool whole)
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var memory = residue.GetMethod("Memory", any)!;
            Func<Type, bool> only = one => one == type;
            object Look() => memory.Invoke(null, new object?[] { type.Assembly, only, null, null })!;
            object before = Look();
            whole = true;
            try { EndOf(type)!.Invoke(null, null); }
            catch (TargetInvocationException) { whole = false; }
            var of = residue.GetMethod("Of", any)!;
            var others = Array.CreateInstance(before.GetType(), 1);
            others.SetValue(before, 0);
            return (List<string>)of.Invoke(null, new[] { Look(), others })!;
        }
    }
}
