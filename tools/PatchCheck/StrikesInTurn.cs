using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // A shot that switches its own attack off on its way. PropSync.IsHeld takes a shot whose attack is off for one that is not let go yet, and the host's word of its end waits then.
    // Some switch the collider alone and not its object: a chaos ball that shrank went off although another shot had ended the host's (soak-versus-4p 2026-12-30_15-26-47, 1101.3 s).
    // An arrow of an Air Channel strikes four times with its attack off in between, so the word waited for the next strike, and one struck to its end first
    // (soak-versus-4p 2026-12-30_08-25-10, 730.7 s). ResetProjectile is the end of a shot and is not asked. Every such shot has its answer here; a new one is a fault until it has.
    internal static class StrikesInTurn
    {
        private const string Met = "ArcanaMeets.HasMetSomebody: it has met somebody, so it is not held";
        private const string Caught = "it has caught somebody and goes with him: nothing can meet it any more, and TargetCaughtSync says when it is over";

        private const string Step = "off for a single step of physics between two strikes: a word waits no longer than that";
        private const string Turns = "it turns back, and PropSync.IsHeld asks for that";

        private static readonly Dictionary<string, string> Answers = new Dictionary<string, string>
        {
            { "WindArcherChargedArrow.SetAttackCol", Met },
            { "WaterBallProjectile.OnTargetHit", Met },
            { "WaterBallProjectile.FixedUpdate", Met },
            { "ExplodingBoulder.FixedUpdate", Met },
            { "CurrentBurst.OnTargetHit", Met },
            { "AquaPrisonProjectile.OnTargetHit", Caught },
            { "ChaosEraser.OnTargetHit", Caught },
            { "ChaosBasic.Shrink", "it has stopped and shrinks: PropSync.IsHeld asks RoomForStroke.StandsStill" },
            { "EarthBoomerang.ReturnBoomerang", Turns },
            { "EarthBoomerang.FixedUpdate", Turns },
            { "IceBoomerang.FixedUpdate", Turns },
            { "EarthDrillProjectile.FixedUpdate", "it bores in whom it has met, and DrillSync says when it is over" },
            { "HomingMissile.Start", "it circles its wizard for its first 0.25 s and is not let go yet" },
            { "PoisonBolasProjectile.Update", "it has met somebody and thrown its poison: it is over" },
            { "ShockLine.FixedUpdate", Step },
            { "EarthHammer.ToggleAttack", Step },
            { "GravityVortex.Awake", "off until it opens; it flies meanwhile, and PropSync.IsHeld asks for one that stands" },
            { "LightningComboProjectile.OnTargetHit", "it stays at an enemy and keeps its speed: PropSync.IsHeld asks for one without" },
            { "ThunderFanBall.FixedUpdate", Step },
            { "WindSlashProjectile.FixedUpdate", Step },
            { "VacuumFlame.OnTargetHit", Met },
            { "VacuumFlame.FixedUpdate", Met },
            { "WindBall.FixedUpdate", Met },
            { "SwordThrowProjectile.Update", Turns },
            { "Projectile.OnBoomerangReturn", Turns },
            { "VacuumShot.FixedUpdate", "it only drags from there on: PropSync.IsHeld leaves it out" },
            { "ShockDragon.FixedUpdate", "on again in the same call, so that it strikes anew" },
            { "FlameBuster.DoubleBuster", "it has met another shot and breaks into several: it is over" },
            { "IceLance.HandleWallCollision", "it is stuck in the wall and breaks: it is over" },
        };

        private static TypeDefinition _shot;

        internal static List<string> Faults(string managed)
        {
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            _shot = game.GetType("Projectile");
            var found = new HashSet<string>(game.GetTypes().Where(IsShot).SelectMany(type => type.Methods.Where(m => m.HasBody && m.Name != "ResetProjectile" && SwitchesOff(m)).Select(m => $"{type.Name}.{m.Name}")));
            Console.WriteLine($"{found.Count} places where a shot of the game switches its own attack off, each with its answer");
            return found.Where(one => !Answers.ContainsKey(one)).Select(one =>
                    $"{one}: the shot switches its attack off, and PropSync.IsHeld takes it for one that is not let go yet: say in tools/PatchCheck/StrikesInTurn.cs why that does no harm")
                .Concat(Answers.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} is not found in the game any more: take it off the list in tools/PatchCheck/StrikesInTurn.cs")).ToList();
        }

        private static bool IsShot(TypeDefinition type)
        {
            for (var one = type; one != null; one = one.BaseType as TypeDefinition)
                if (one == _shot) return true;
            return false;
        }

        // SetActive of the attack or of the object that holds it, or the collider of the attack, with false or with a value that is given.
        private static bool SwitchesOff(MethodDefinition method)
        {
            foreach (var step in method.Body.Instructions)
            {
                if (step.Operand is MethodReference enabled && enabled.Name == "set_enabled" && step.Previous != null && step.Previous.OpCode != OpCodes.Ldc_I4_1
                    && step.Previous.Previous?.Operand is FieldReference strikes && strikes.FieldType.Name.EndsWith("Collider2D", StringComparison.Ordinal) && strikes.Name != "wallCollider") return true;
                if (!(step.Operand is MethodReference call) || call.Name != "SetActive" || step.Previous == null || step.Previous.OpCode == OpCodes.Ldc_I4_1) continue;
                var from = step.Previous.Previous;
                while (from != null && from.Operand is MethodReference) from = from.Previous;
                if (from?.Operand is FieldReference field && field.Name is "attackBox" or "atkObj") return true;
            }
            return false;
        }
    }
}
