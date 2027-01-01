using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The game moves its shots in the physics, a hundred times a second, and decides in Update, once per picture, where they stop or turn. Until package SWORDSTOP a slow picture
    // carried the signature's sword 2.7 units past the place where it was to stand. ShotStops ends that for the time of a flight and for the stages that it knows.
    // Every other place in which a shot's Update sets its way or speed has its answer here; a new one (a new version of the game) is a fault until it has.
    internal static class Stopping
    {
        private const string Held = "ShotStops.NextStage", Clock = "with the time of its flight: ShotStops", InTheHand = "while it is held and does not fly",
            Begins = "it stands still until then, so a slow picture does not carry it anywhere",
            Slowly = "a little in every picture and by the clock: one picture of 0.1 s is off by a third of a unit at most, and the next one is right again";

        private static readonly Dictionary<string, string> Answers = new Dictionary<string, string>
        {
            { "SwordThrowProjectile.Update", Held },
            { "MortalCoilProjectile.Update", Held },
            { "ShockDragon.Update", Held },
            { "WindBall.Update", Held },
            { "VacuumFlame.Update", Held },
            { "BallLightning.Update", Held },
            { "EarthBoomerang.ReturnBoomerang", Clock },
            { "IceBoomerang.Update", Clock },
            { "FlameReturner.Update", Clock },
            { "ShockBoomerang.SetReboundVars", Clock },
            { "WindArrowBall.Update", Clock },
            { "ChargedArrow.Update", InTheHand },
            { "ExplodingBoulder.Update", InTheHand },
            { "WaterBallProjectile.Update", InTheHand },
            { "EarthCascade.ReleaseProjectile", Begins },
            { "WindArcherChargedArrow.Update", Begins },
            { "ChaosBall.Update", "it is slow until it begins to hunt: a slow picture leaves it behind a little, and never carries it past" },
            { "HomingMissile.StartHoming", "it turns to whom it hunts and never stops: MissilesPast says where it flew by" },
            { "HomingMissile.Update", "it turns to whom it hunts and never stops: MissilesPast says where it flew by" },
            { "WindFalcon.Dive", "FalconTurns: by the host's word" },
            { "WindFalcon.Reposition", "FalconTurns: by the host's word" },
            { "BallLightning.HandleConverge", "the small ones around it, which it leads in every picture" },
            { "AirSentry.CreateArrow", "the way of the arrow that it makes" },
            { "ShockBoomerang.CreatePartnerBoom", "the way of the one that it makes" },
            { "IceLance.Update", "the speed of whom it takes along, not its own" },
            { "WindLance.Update", "the speed of whom it takes along, not its own" },
            { "SonicBoom.Update", Slowly },
            { "WaterArcProjectile.Update", Slowly },
            { "WindSlashProjectile.Update", Slowly },
        };

        // Kinds with a FixedUpdate of their own that does not call the common one, so that ShotStops does not see them.
        private static readonly Dictionary<string, string> OnTheirOwn = new Dictionary<string, string>
        {
            { "AirSpinner", "it has no speed: it goes around its wizard" },
        };

        private static readonly string[] Movement = { "moveVector", "moveSpeed", "updateVelocity", "boomerangReturning" };

        internal static List<string> Faults(IEnumerable<MethodBase> patched, string managed, string dll)
        {
            var faults = new List<string>();
            var ours = new HashSet<string>(patched.Where(HasOurPostfix).Select(method => method.DeclaringType!.Name + "." + method.Name));
            foreach (string name in new[] { "Projectile.FixedUpdate", "ShockDragon.FixedUpdate" })
                if (!ours.Contains(name)) faults.Add($"ShotStops does not see {name}: a shot flies on for a whole slow picture after its time is up");
            // The same slow picture on a guest: its next input goes out late, and the host's wizard dashes on under the last one. One point for an input is then up to 2 units wrong.
            var mod = Opened.Of(dll);
            faults.AddRange(mod.GetTypes().Where(type => type.Name != "PositionHistory").SelectMany(type => type.Methods).Where(method => method.HasBody)
                .Where(method => Calls(method).Any(to => to.DeclaringType.Name == "PositionHistory" && to.Name == "TryGet"))
                .Select(method => $"{method.DeclaringType.Name}.{method.Name} compares a place of the host's with PositionHistory.TryGet, which knows nothing of slow pictures: ask TryGetNear"));
            var found = new HashSet<string>();
            var alone = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var shots = WallEnds.Shots(game);
                foreach (var type in game.GetTypes().Where(type => shots.ContainsKey(type.Name)))
                {
                    var step = type.Methods.FirstOrDefault(method => method.Name == "FixedUpdate" && method.HasBody);
                    if (step != null && !Calls(step).Any(to => to.Name == "FixedUpdate") && !ours.Contains(type.Name + ".FixedUpdate")) alone.Add(type.Name);
                    foreach (var method in InUpdate(type))
                        if (method.Body.Instructions.Any(Steers)) found.Add(type.Name + "." + method.Name);
                }
            }
            Compare(faults, found, Answers, "sets a shot's way or speed once per picture, so a slow one carries the shot too far: say in tools/PatchCheck/Stopping.cs why not, or let ShotStops hold it");
            Compare(faults, alone, OnTheirOwn, "moves by a FixedUpdate of its own that ShotStops does not see: say in tools/PatchCheck/Stopping.cs why it need not, or patch it there");
            return faults;
        }

        private static void Compare(List<string> faults, HashSet<string> found, Dictionary<string, string> answers, string what)
        {
            faults.AddRange(found.Where(one => !answers.ContainsKey(one)).OrderBy(one => one).Select(one => $"{one} {what}"));
            faults.AddRange(answers.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} is not found in the game any more: take it off the list in tools/PatchCheck/Stopping.cs"));
        }

        private static bool HasOurPostfix(MethodBase method) =>
            Harmony.GetPatchInfo(method)?.Postfixes.Any(patch => patch.PatchMethod.DeclaringType?.Name == "ShotStops") == true;

        // Update and what it calls of the same kind.
        private static IEnumerable<MethodDefinition> InUpdate(TypeDefinition type)
        {
            var open = new Queue<MethodDefinition>(type.Methods.Where(method => method.HasBody && (method.Name == "Update" || method.Name == "LateUpdate")));
            var seen = new HashSet<MethodDefinition>(open);
            while (open.Count > 0)
            {
                var method = open.Dequeue();
                yield return method;
                foreach (var to in Calls(method).Where(to => to.DeclaringType.FullName == type.FullName).Select(to => to.Resolve()))
                    if (to != null && to.HasBody && seen.Add(to)) open.Enqueue(to);
            }
        }

        private static IEnumerable<MethodReference> Calls(MethodDefinition method) => method.Body.Instructions.Select(step => step.Operand).OfType<MethodReference>();

        private static bool Steers(Instruction step) =>
            step.OpCode == OpCodes.Stfld && step.Operand is FieldReference field && Movement.Contains(field.Name)
            || step.Operand is MethodReference call && call.Name == "set_velocity";
    }
}
