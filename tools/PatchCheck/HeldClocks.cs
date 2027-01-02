using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A shot of a friend stands still for the host's word at whom it touches (FriendShots), and its own clocks with it (OwnClocks). A Fire Mine's had run on, and it smoked 1.9 units before the
    // place of the host's (moments-random-versus 2027-01-01_17-06-38, 30.5 s). OwnClocks finds a clock by its type or its name. So for each kind of shot that the game ends plainly at a touch:
    // every clock that it starts has such a name, and a kind that counts time in its own steps, without a clock, is here with what becomes of that while it stands.
    internal static class HeldClocks
    {
        private static readonly string[] PlainEnds = { "Projectile", "Arrow", "ChargedArrow" }; // FriendShots.EndsPlainly
        private static readonly string[] Times = { "get_deltaTime", "get_fixedDeltaTime" };

        private static readonly Dictionary<string, string> Counted = new Dictionary<string, string>
        {
            { "AirSentry::FixedUpdate", "its picture turns, nothing else; and it stands by itself (SentryShots)" },
            { "Arrow::FixedUpdate", "FriendShots.MayGoOut leaves those steps out" },
            { "ChaosBall::Update", "never held: ArcanaMeets tells whom it met" },
            { "FireBoomerang::FixedUpdate", "never held: ReboundSync tells where it turns" },
            { "Projectile::HandleRotation", "its picture turns, nothing else" },
            { "Shuriken::HandleHomingMovement", "FriendShots.MayTurnOn leaves those steps out" },
            { "Shuriken::HandleSpeedUp", "it goes by the clock durationStopwatch, which stands" },
            { "VacuumFlame::HandleRotation", "its picture turns, nothing else; and ArcanaMeets tells whom it met" },
            { "WindSlashProjectile::Update", "FriendShots.FlyOn gives it its speed of before" },
        };

        private static bool IsClock(FieldReference field) => field.FieldType.FullName == "ChaosQuickStopwatch" // as OwnClocks.IsClock
            || field.FieldType.FullName == "System.Int32" && (field.Name.EndsWith("StopwatchID", StringComparison.Ordinal) || field.Name.EndsWith("TimerID", StringComparison.Ordinal) || field.Name.EndsWith("Timer", StringComparison.Ordinal));

        internal static List<string> Faults(string dll, string managed)
        {
            using (var mod = ModuleDefinition.ReadModule(dll))
            using (var game = ModuleDefinition.ReadModule(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                var types = game.GetTypes().ToDictionary(t => t.FullName);
                List<TypeDefinition> Chain(TypeDefinition? type)
                {
                    var chain = new List<TypeDefinition>();
                    for (; type != null; type = type.BaseType != null && types.TryGetValue(type.BaseType.FullName, out var up) ? up : null) chain.Add(type);
                    return chain;
                }
                var started = new HashSet<string>();
                var counting = new HashSet<string>();
                int kinds = 0;
                foreach (var chain in game.GetTypes().Select(Chain).Where(chain => chain.Any(type => type.FullName == "Projectile")))
                {
                    if (!PlainEnds.Contains(chain.First(type => type.Methods.Any(method => method.Name == "HandleCollision")).Name)) continue;
                    kinds++;
                    foreach (var method in chain.TakeWhile(type => type.FullName != "MonoBehaviour").SelectMany(type => type.Methods).Where(method => method.HasBody))
                    {
                        var body = method.Body.Instructions;
                        for (int i = 0; i < body.Count; i++)
                        {
                            if (!(body[i].Operand is MethodReference called)) continue;
                            if (Times.Contains(called.Name)) counting.Add(method.DeclaringType.Name + "::" + method.Name);
                            if (called.DeclaringType.Name != "ChaosStopwatch" || called.Name != "Begin") continue;
                            // By reference: the last address of a number before the call. Else where the result goes.
                            var into = called.Parameters[0].ParameterType.IsByReference
                                ? body.Take(i).LastOrDefault(one => one.OpCode == OpCodes.Ldflda)?.Operand as FieldReference
                                : i + 1 < body.Count && body[i + 1].OpCode == OpCodes.Stfld ? body[i + 1].Operand as FieldReference : null;
                            if (into == null) started.Add($"{method.DeclaringType.Name}::{method.Name} starts a clock that no field keeps");
                            else if (!IsClock(into)) started.Add($"{into.DeclaringType.Name}.{into.Name} is a clock");
                        }
                    }
                }
                Console.WriteLine($"{kinds} kinds of shot end plainly at a touch, and {counting.Count} methods of theirs count time without a clock");
                var faults = Compare(started, counting, Counted);
                foreach (var name in new[] { "Stand", "GoOn" })
                    if (!Calls(mod, "FriendShots", "OwnClocks", name)) faults.Add($"FriendShots does not call OwnClocks.{name}: the clocks of a shot that stands for the host's word run on");
                return faults;
            }
        }

        private static bool Calls(ModuleDefinition mod, string from, string type, string name) =>
            mod.GetTypes().First(one => one.Name == from).Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Any(one => one.Operand is MethodReference called && called.DeclaringType.Name == type && called.Name == name);

        internal static List<string> Compare(ICollection<string> started, ICollection<string> counting, Dictionary<string, string> known)
        {
            var faults = started.Select(one => $"{one}, and OwnClocks.IsClock does not know it: it runs on while the shot stands for the host's word").ToList();
            faults.AddRange(counting.Where(one => !known.ContainsKey(one)).Select(one => $"{one} counts time without a clock: say in HeldClocks.Counted what becomes of it while the shot stands for the host's word"));
            faults.AddRange(known.Keys.Where(one => !counting.Contains(one)).Select(one => $"HeldClocks.Counted: {one} counts no time"));
            return faults;
        }

        internal static string? FindsFaults()
        {
            var known = new Dictionary<string, string> { { "Arrow::FixedUpdate", "left out" } };
            var none = new string[0];
            if (Compare(none, new[] { "Arrow::FixedUpdate" }, known).Count != 0) return "that a shot whose steps are left out is right";
            if (Compare(none, new[] { "Arrow::FixedUpdate", "Dart::Update" }, known).Count != 1) return "a shot that counts its time and is not held back";
            if (Compare(none, none, known).Count != 1) return "a row for a shot that counts nothing"; // so the rows prove that the reading of the game finds them
            return Compare(new[] { "Dart.spin is a clock" }, new[] { "Arrow::FixedUpdate" }, known).Count == 1 ? null : "a clock of a shot under another name";
        }
    }
}
