using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace WolMultiplayer.PatchCheck
{
    // What a patch asks for has to be there and of a type that can hold it. Harmony looks up the names, but not the types: it puts a call together that hands over
    // something else, and the game ends the first call of that method with an InvalidProgramException, or reads one thing as another. swap-press on 648 died so: its patch took
    // the fifth and sixth argument of OverheadNumberPool.DisplayOverheadNumber for the sixth and seventh.
    internal static class Fits
    {
        /// <summary>What does not fit between a method and one of its patches (no transpiler).</summary>
        internal static List<string> Faults(MethodBase original, MethodInfo patch, bool isPostfix)
        {
            var faults = new List<string>();
            var given = original.GetParameters();
            var asks = patch.GetParameters();
            for (int i = 0; i < asks.Length; i++)
            {
                string name = asks[i].Name ?? "";
                Type asked = asks[i].ParameterType;
                void Is(Type there, bool byReference = false) // boxed: a copy of a number for an object
                {
                    if (!Holds(Bare(asked), Bare(there), asked.IsByRef && !byReference)) faults.Add($"{name} is a {Bare(there).Name}, not a {Bare(asked).Name}");
                }

                if (i == 0 && isPostfix && patch.ReturnType != typeof(void) && patch.ReturnType == asked)
                    Is(AccessTools.GetReturnedType(original)); // what comes in is handed on
                else if (name == "__instance")
                {
                    if (original.IsStatic) faults.Add("__instance: the method is static, so there is none");
                    else Is(original.DeclaringType!);
                }
                else if (name == "__result")
                {
                    if (AccessTools.GetReturnedType(original) == typeof(void)) faults.Add("__result: the method returns nothing");
                    else Is(AccessTools.GetReturnedType(original));
                }
                else if (name == "__originalMethod") Is(typeof(MethodBase));
                else if (name == "__runOriginal") Is(typeof(bool));
                else if (name == "__exception") Is(typeof(Exception));
                else if (name == "__args") Is(typeof(object[]));
                else if (name == "__state" || name == "__resultRef") { } // __state is judged over all patches of a class (States)
                else if (name.StartsWith("___", StringComparison.Ordinal))
                {
                    string field = name.Substring(3);
                    var there = field.Length > 0 && field.All(char.IsDigit) ? AccessTools.DeclaredField(original.DeclaringType, int.Parse(field)) : AccessTools.Field(original.DeclaringType, field);
                    if (there == null) faults.Add($"{name}: {original.DeclaringType!.Name} has no such field");
                    else if (original.IsStatic && !there.IsStatic) faults.Add($"{name}: the method is static and the field is not");
                    else Is(there.FieldType);
                }
                else
                {
                    if (asks[i].IsDefined(typeof(HarmonyArgument), false)) continue; // another way to say a name: none so far
                    bool isNumber = name.StartsWith("__", StringComparison.Ordinal);
                    if (isNumber && !int.TryParse(name.Substring(2), out _)) faults.Add($"{name} means nothing to Harmony");
                    else
                    {
                        var own = given.FirstOrDefault(one => isNumber ? "__" + one.Position == name : one.Name == name);
                        if (own == null) faults.Add($"{name}: the method has no such argument");
                        else Is(own.ParameterType);
                    }
                }
            }
            return faults;
        }

        /// <summary>The classes whose patches of one method do not agree what __state is.</summary>
        internal static IEnumerable<string> States(IEnumerable<MethodInfo> patches) =>
            patches.SelectMany(patch => patch.GetParameters().Where(asked => asked.Name == "__state").Select(asked => new { patch.DeclaringType, Kept = Bare(asked.ParameterType) }))
                .GroupBy(one => one.DeclaringType).Where(all => all.Select(one => one.Kept).Distinct().Count() > 1)
                .Select(all => $"{all.Key!.Name}: __state is {string.Join(" and ", all.Select(one => one.Kept.Name).Distinct().ToArray())}");

        private static Type Bare(Type type) => type.IsByRef ? type.GetElementType()! : type;

        // By value a class holds what comes from it, and an object any number (Harmony boxes it). A reference has to be of the same type: else the patch writes something else into it.
        private static bool Holds(Type asked, Type there, bool byReference)
        {
            if (asked == there || Plain(asked) == Plain(there)) return true;
            if (byReference) return false;
            return there.IsValueType ? asked == typeof(object) : !asked.IsValueType && asked.IsAssignableFrom(there);
        }

        private static Type Plain(Type type) => type.IsEnum ? Enum.GetUnderlyingType(type) : type;

        internal static string? FindsFaults()
        {
            string Of(string method, string patch) => string.Join("; ", Faults(typeof(Sample).GetMethod(method, AccessTools.all)!, typeof(Sample).GetMethod(patch, AccessTools.all)!, true).ToArray());
            if (Of("Shows", "Right") != "") return "that the arguments of a patch are right: " + Of("Shows", "Right");
            foreach (var wrong in new Dictionary<string, string>
            {
                { "NextOne", "__1 is a Sample, not a Single; __2 is a Single, not a Sample" }, { "Named", "size is a Single, not a Int32" }, { "OfAField", "____kept is a String, not a Int32" },
                { "Whose", "__instance is a Sample, not a String" }, { "WhatCame", "__result is a Boolean, not a Int32" }, { "TooMany", "__9: the method has no such argument" },
                { "Wide", "over is a Sample, not a Object" },
            })
                if (Of("Shows", wrong.Key) != wrong.Value) return $"what does not fit ({wrong.Key}): {Of("Shows", wrong.Key)}";
            if (Of("Still", "Whose") != "__instance: the method is static, so there is none") return "that a static method has no instance";
            return States(new[] { typeof(Sample).GetMethod("KeepsOne", AccessTools.all)!, typeof(Sample).GetMethod("KeepsOther", AccessTools.all)! }).Count() == 1 ? null : "two kinds of __state";
        }

        internal sealed class Sample
        {
            private string _kept = "";

            private bool Shows(string text, Sample over, float size, ref int count, AttributeTargets kind) => _kept == text && size > 0f && over != null && count > 0 && kind == 0;
            private static void Still() { }

            private static void Right(Sample __instance, ref bool __result, string ____kept, object __1, object size, int __3, ref string text, int kind) { }
            private static void NextOne(float __1, Sample __2) { }
            private static void Named(int size) { }
            private static void OfAField(int ____kept) { }
            private static void Whose(string __instance) { }
            private static void WhatCame(int __result) { }
            private static void TooMany(int __9) { }
            private static void Wide(ref object over) { }
            private static void KeepsOne(out int __state) => __state = 1;
            private static void KeepsOther(float __state) { }
        }
    }
}
