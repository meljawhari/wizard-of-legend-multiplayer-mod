using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace WolMultiplayer.PatchCheck
{
    // What Reflected.cs must find and what not. Never run, only read.
#pragma warning disable CS0169, CS0414, CS0649
    internal sealed class ReflectedSamples
    {
        internal static readonly string[] Found =
        {
            "Reads Thing.Number", "Writes Thing.Number", "Calls Thing.Go", "ByRef Thing.Number", "Kept..cctor Thing.Number", "FromAList Thing.Name Thing.Number", "InALambda Thing.Number", "InAStep Thing.Number",
            "ByAHelper any", "OfWhatever any", "WithTraverse Thing.Number", "Typed Thing.Go", "Made any", "Nothing any",
        };
        internal const int ForHarmony = 4;

        private sealed class Thing
        {
            internal int Number;
            internal string Name = "";
            internal void Go() { }
        }

        private static object Reads(Thing thing) => typeof(Thing).GetField("Number").GetValue(thing);
        private static void Writes(Thing thing)
        {
            var field = AccessTools.Field(typeof(Thing), "Number");
            field.SetValue(thing, 1);
        }
        private static void Calls(Thing thing) => AccessTools.Method(typeof(Thing), "Go").Invoke(thing, null);
        private static int ByRef(Thing thing) => AccessTools.FieldRefAccess<Thing, int>("Number")(thing);
        private static class Kept
        {
            internal static readonly AccessTools.FieldRef<Thing, int> Number = AccessTools.FieldRefAccess<Thing, int>("Number");
        }
        private static void FromAList(Thing thing)
        {
            var all = new List<FieldInfo>();
            foreach (string name in new[] { "Number", "Name" }) all.Add(AccessTools.Field(typeof(Thing), name));
            foreach (var one in all) one.GetValue(thing);
        }
        private static Func<object> InALambda(Thing thing)
        {
            var field = AccessTools.Field(typeof(Thing), "Number");
            return () => field.GetValue(thing);
        }
        private static IEnumerator InAStep(Thing thing)
        {
            var field = AccessTools.Field(typeof(Thing), "Number");
            yield return null;
            yield return field.GetValue(thing);
        }
        private static object ByAHelper(object of, string name) => AccessTools.Field(of.GetType(), name).GetValue(of);
        private static object OfWhatever(Type type) { foreach (var one in type.GetFields()) return one.GetValue(null); return type; }
        private static object WithTraverse(Thing thing) => Traverse.Create(typeof(Thing)).Field("Number").GetValue();
        private static Action<Thing> Typed() => AccessTools.MethodDelegate<Action<Thing>>(AccessTools.Method(typeof(Thing), "Go"));
        private static object Made(Type type) => Activator.CreateInstance(type);
        private static object Nothing(Type type) => type.GetMethods();

        // Right as they are.
        private static void Patches(Harmony h) => h.Patch(AccessTools.Method(typeof(Thing), "Go"));
        private static void PatchesEach(Harmony h)
        {
            var all = new List<MethodInfo>();
            foreach (string name in new[] { "Go" }) all.Add(AccessTools.Method(typeof(Thing), name));
            foreach (var one in all) Put(h, one);
        }
        private static void Put(Harmony h, MethodBase method) => h.Patch(method);
        private static readonly MethodInfo Went = AccessTools.Method(typeof(Thing), "Go");
        private static IEnumerable<CodeInstruction> Rewrites(IEnumerable<CodeInstruction> code)
        {
            foreach (var one in code) { if (Equals(one.operand, Went)) one.operand = AccessTools.Method(typeof(Thing), "Go"); yield return one; }
        }
        private static int Direct(Thing thing) => thing.Number;
    }
}
