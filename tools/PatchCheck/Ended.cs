using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Somebody who comes back is told what stands (StandingThings.cs). What is over already and only lies there for its last moment must not be told: the copy begins with the mark of its end,
    // so nothing ends it. A burst shot of a fire minion left its smoke until the next level (moments-rooms 2027-01-01_12-52-22). EndSigns.cs knows such marks. Here: every class of the game
    // that has itself taken away some time later sets one of those marks as it does so, or stands here with the reason; the same for a shot that notes something as it ends.
    internal static class Ended
    {
        private const string OwnClock = "no mark, and none is needed: it ends as the last of its clocks has run, and is not told then";
        private const string AtOnce = "its end stops its clocks and takes it away at once; only its particles or its blast last longer";
        private const string FliesOn = "what it notes is no end: it flies on from there, and a copy does the same";
        private const string FromTheStart = "says in its Start how long it lasts, and a copy does the same";

        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "AeroRipple", "fades by a flight clock that it sets anew, and a copy does the same" },
            { "AirVolleyArrow", OwnClock },
            { "ArrowShower", OwnClock },
            { "BlazingComboProjectile", AtOnce },
            { "BoulderDrop", OwnClock },
            { "ChaosNullifier", FromTheStart },
            { "ChaosWeapon", FliesOn },
            { "CupidArrow", AtOnce },
            { "CurrentBurst", FliesOn },
            { "EarthDrillProjectile", AtOnce },
            { "EarthExplosion", FromTheStart },
            { "EarthFloorSpike", "breaks with the attack that made it, and its clock only says how long it strikes" },
            { "EarthHammer", AtOnce },
            { "EarthPillar", OwnClock },
            { "ElementalBurst", FromTheStart },
            { "EnemyFireball", AtOnce },
            { "ExplodingBoulder", AtOnce },
            { "ExplosionShield", OwnClock },
            { "FireBounce", AtOnce },
            { "FireMine", AtOnce },
            { "FlameLance", OwnClock },
            { "FlameReturner", AtOnce },
            { "FlameSlash", AtOnce },
            { "GaleBlast", OwnClock },
            { "IceBeam", "its Beam has the mark (beamActive); this only takes away its snow" },
            { "IgnitionOrb", AtOnce },
            { "LightningXStrike", FliesOn },
            { "ShockDart", AtOnce },
            { "ShockDragon", AtOnce },
            { "ShockNetOrb", OwnClock },
            { "SwordStorm", FliesOn },
            { "ThrownFireTrail", OwnClock },
            { "ThrownItem", OwnClock },
            { "TornadoKickBase", "a kick that is broken off: the copy has the same life clock, which takes it away" },
            { "TremorLance", OwnClock },
            { "VinePullProjectile", AtOnce },
            { "VortexOrbital", OwnClock },
            { "WaterBallProjectile", AtOnce },
            { "WhirlingAxe", "over in its state Dead, which StandingThings.IsOver asks for" },
            { "WindShuriken", FliesOn },
        };

        private delegate bool? Sign(string declaredIn, string field);

        internal static List<string> Faults(Assembly mod, string managed) => Compare(Look(managed, SignsOf(mod)), Left, ListOf(mod), FieldsIn(managed));

        private static Type Signs(Assembly mod) => mod.GetType("WolMultiplayer.Network.EndSigns") ?? throw new MissingMemberException("EndSigns");

        private static Sign SignsOf(Assembly mod)
        {
            var method = Signs(mod).GetMethod("OverAt", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingMethodException("EndSigns", "OverAt");
            return (Sign)Delegate.CreateDelegate(typeof(Sign), method);
        }

        private static string[] ListOf(Assembly mod) => (string[])Signs(mod).GetField("All", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);

        private static IEnumerable<TypeDefinition> Up(TypeDefinition type)
        {
            for (var up = type; up != null; up = up.BaseType as TypeDefinition) yield return up;
        }

        private static bool IsClock(FieldDefinition field) => field.FieldType.Name == "ChaosQuickStopwatch"
            || (field.FieldType.Name == "Int32" && field.Name.EndsWith("topwatchID", StringComparison.Ordinal));

        // As StandingThings.RecipeOf: it strikes, has a clock and is no entity. With the classes that they are made from.
        private static List<TypeDefinition> Kinds(string managed) => Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetTypes()
            .Where(type => !type.IsAbstract && Up(type).Any(up => up.BaseType?.FullName == "UnityEngine.MonoBehaviour") && Up(type).All(up => up.FullName != "Entity"))
            .Where(type =>
            {
                var fields = Up(type).SelectMany(up => up.Fields).Where(field => !field.IsStatic).ToList();
                return fields.Any(IsClock) && fields.Any(field => field.FieldType.Name == "Attack" || (field.FieldType.Name == "String" && field.Name.StartsWith("skillCat", StringComparison.Ordinal)));
            }).SelectMany(Up).Distinct().ToList();

        private static HashSet<string> FieldsIn(string managed) => new HashSet<string>(Kinds(managed).SelectMany(type => type.Fields.Where(field => field.FieldType.Name == "Boolean")
            .SelectMany(field => new[] { type.Name + "." + field.Name, "*." + field.Name })));

        /// <summary>Each class that ends later than it is over, and whether it sets a mark of EndSigns as it does so.</summary>
        private static Dictionary<string, bool> Look(string managed, Sign sign)
        {
            var found = new Dictionary<string, bool>();
            foreach (var type in Kinds(managed))
            {
                foreach (var method in type.Methods.Concat(type.NestedTypes.SelectMany(nested => nested.Methods)).Where(one => one.HasBody))
                {
                    bool later = method.Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == "Destroy" && called.Parameters.Count == 2
                        && called.DeclaringType.FullName == "UnityEngine.Object");
                    bool notes = method.Name == "ResetProjectile" && Up(type).Any(up => up.Name == "Projectile") && type.Name != "Projectile" && Marks(method).Any();
                    if (!later && !notes) continue;
                    found.TryGetValue(type.Name, out bool marked);
                    found[type.Name] = marked || With(type, method).SelectMany(Marks).Any(mark => sign(mark.Key.DeclaringType.Name, mark.Key.Name) == mark.Value);
                }
            }
            return found;
        }

        // And what it calls of its own class or those above it: the end of a beam is in Beam.StopBeam.
        private static IEnumerable<MethodDefinition> With(TypeDefinition type, MethodDefinition method) => new[] { method }.Concat(method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>()
            .Where(called => Up(type).Any(up => up.FullName == called.DeclaringType.FullName))
            .SelectMany(called => Up(type).SelectMany(up => up.Methods).Where(one => one.HasBody && one.Name == called.Name)));

        // The yes-or-no fields of the class that the method sets, and to what.
        private static IEnumerable<KeyValuePair<FieldReference, bool>> Marks(MethodDefinition method)
        {
            foreach (var step in method.Body.Instructions)
                if (step.OpCode == OpCodes.Stfld && ((FieldReference)step.Operand).FieldType.Name == "Boolean" && (step.Previous.OpCode == OpCodes.Ldc_I4_1 || step.Previous.OpCode == OpCodes.Ldc_I4_0))
                    yield return new KeyValuePair<FieldReference, bool>((FieldReference)step.Operand, step.Previous.OpCode == OpCodes.Ldc_I4_1);
        }

        private static List<string> Compare(Dictionary<string, bool> found, Dictionary<string, string> left, string[] signs, HashSet<string> fields)
        {
            var faults = found.Where(one => !one.Value && !left.ContainsKey(one.Key)).Select(one => one.Key).OrderBy(one => one, StringComparer.Ordinal)
                .Select(one => $"a {one} lies there for a moment after its end, and StandingThings would tell who comes back of it: name the field that says so in Network/EndSigns.cs, or give the reason in tools/PatchCheck/Ended.cs").ToList();
            faults.AddRange(left.Keys.Where(one => !found.TryGetValue(one, out bool marked) || marked).Select(one => $"{one} has a mark of its end, or does not end like that: take it off the list in tools/PatchCheck/Ended.cs"));
            faults.AddRange(signs.Where(one => !fields.Contains(one.TrimStart('-').Replace("!", ""))).Select(one => $"EndSigns.cs: the game has no {one} in anything that stands"));
            if (found.Count < 40 || found.Count(one => one.Value) < 30) faults.Add($"only {found.Count} classes end later than they are over: tools/PatchCheck/Ended.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} classes lie there for a moment after their end: {found.Count(one => one.Value)} say so, {left.Count} left with a reason");
            return faults;
        }

        /// <summary>null, or what this check would not notice.</summary>
        internal static string? FindsFaults(Assembly mod, string managed)
        {
            var sign = SignsOf(mod);
            var without = Look(managed, (declaredIn, field) => field == "destroyQueued" ? null : sign(declaredIn, field));
            return without.TryGetValue("FireMinionProjectile", out bool marked) && !marked ? null : "a burst shot of a fire minion that nobody knows to be over";
        }
    }
}
