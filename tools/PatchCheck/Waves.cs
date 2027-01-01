using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;

namespace WolMultiplayer.PatchCheck
{
    // Every method of the game that makes a wave of rocks, ice or fire is in WavesMeet.Makers, so that the wave has a number and ends where the
    // host's does, or here with the reason. The first list of the mod had missed all walls of fire, whose class has no "Wave" in its name.
    internal static class Waves
    {
        private const string Ignores = "its prefab ignores other waves and shields, and stops at nobody";

        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
            { "IceWaveBase+<CreateReturnWave>c__Iterator0: MoveNext", "WavesMeet.BeginReturn" },
            { "HazardFireWall: OnActivated", "it makes its wall ignore other waves and shields" },
            { "AirWave: Respawn", Ignores },
            { "EarthBoss+EarthBossEarthPillarState: CreatePillarWave", Ignores },
            { "FinalBoss+FinalBossChaosWaveState: CreateChaosWave", Ignores },
            { "LightningBoss+LightningBossThunderDrumState: CreateThunderWave", Ignores },
            { "Player+SummonPoisonWave: ExecuteSkill", Ignores },
            { "Player+SummonThunderWaveState: CreateThunderWave", Ignores },
            { "Player+UseAirWave: ExecuteSkill", Ignores },
            { "Player+UseWaterWall: Update", Ignores },
            { "RandomDisasters+<SpawnPressureWave>c__Iterator4: MoveNext", Ignores },
            { "SuperLancer+SuperLancerRainLanceState: CreateLanceWave", Ignores },
            { "ThunderMage+ThunderMageThunderWaveState: CreateThunderWave", Ignores },
            { "WindKnight+WindKnightWindLungeState: ExecuteSkill", Ignores },
        };

        // All code that makes a wave turn towards somebody. Its way must be told (WaveWays), or a small difference between the screens grows with each piece.
        private static readonly Dictionary<string, string> Steering = new Dictionary<string, string>
        {
            { "AirBoss+AirBossPressureWaveState: CreatePressureWave", "WaveWays" },
            { "EarthBoss+EarthBossLeapAttackState: CreateEarthWaves", "WaveWays" },
            { "EarthMage+EarthMageEarthWaveState: CreateWave", "WaveWays" },
            { "IceBoss+IceBossIceDashState: CreateIceWave", "WaveWays" },
            { "IceBoss+IceBossIceDashState: ExecuteSkill", "it stops that wave from steering; IceDashEnd has its way from there" },
            { "Player+SummonIceWaveState: SetUltVars", "WaveWays; CreateIceWave makes the wave" },
            { "GraspingEarthWave: Start", "it goes straight at whom it is for, whom GripSync tells, and ends there" },
            { "EarthRogue+EarthRogueEarthDashState: PlayDashEffects", "it makes its wave go straight" },
            { "Player+EarthDashState: OnEnter", "it makes its wave go straight" },
        };
        // All code whose wave comes up where a body is. A copy that is late has its body elsewhere, so WaveWays tells each piece of an enemy's: that goes by the number.
        private static readonly Dictionary<string, string> GoesWithOthers = new Dictionary<string, string>
        {
            { "IceBoss+IceBossIceDashState: CreateIceWave", "the ice at the sides goes with the ice in the middle, which WaveWays leads" },
            { "Player+FireDashState: OnEnter", "the copy of a wizard follows its player in another way" },
        };
        private static readonly HashSet<string> SteeringFields = new HashSet<string> { "homing", "targetTrans", "homingBias", "homingRange" };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var list = mod.GetType("WolMultiplayer.WavesMeet", true).GetField("Makers", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("WavesMeet", "Makers");
            var numbered = new HashSet<string>((string[])list.GetValue(null));
            var found = new HashSet<string>();
            var steering = new HashSet<string>();
            var goesWith = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods)
                {
                    if (method.HasBody && type.Name != "Wave" && method.Body.Instructions.Any(step =>
                        step.Operand is MethodReference called && called.Name == "SetSkillData" && called.DeclaringType.Name == "Wave"))
                        found.Add(type.FullName.Replace('/', '+') + ": " + method.Name);
                    if (method.HasBody && type.Name != "Wave" && method.Body.Instructions.Any(step => step.OpCode.Code == Mono.Cecil.Cil.Code.Stfld
                        && step.Operand is FieldReference field && field.DeclaringType.Name == "Wave" && SteeringFields.Contains(field.Name)))
                        steering.Add(type.FullName.Replace('/', '+') + ": " + method.Name);
                    if (method.HasBody && type.Name != "Wave" && method.Body.Instructions.Any(step => step.OpCode.Code == Mono.Cecil.Cil.Code.Stfld
                        && step.Operand is FieldReference body && body.DeclaringType.Name == "Wave" && body.Name == "spawnTransform"))
                        goesWith.Add(type.FullName.Replace('/', '+') + ": " + method.Name);
                }

            var faults = found.Where(one => !numbered.Contains(one) && !Left.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"{one} makes a wave: add it to WavesMeet.Makers, or to tools/PatchCheck/Waves.cs with the reason why nothing ends that wave").ToList();
            faults.AddRange(Left.Keys.Where(one => !found.Contains(one)).Select(one => $"{one} makes no wave: take it off the list in tools/PatchCheck/Waves.cs"));
            faults.AddRange(Left.Keys.Where(numbered.Contains).Select(one => $"{one} is in WavesMeet.Makers: take it off the list in tools/PatchCheck/Waves.cs"));
            faults.AddRange(steering.Where(one => !Steering.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"{one} makes a wave steer: see that WaveWays tells its way (a number from WavesMeet.Makers), then add it to Steering in tools/PatchCheck/Waves.cs"));
            faults.AddRange(Steering.Keys.Where(one => !steering.Contains(one)).Select(one => $"{one} makes no wave steer: take it off Steering in tools/PatchCheck/Waves.cs"));
            faults.AddRange(Steering.Where(one => one.Value == "WaveWays" && !numbered.Contains(one.Key)).Select(one => $"{one.Key}: WaveWays goes by the number, so it has to be in WavesMeet.Makers"));
            faults.AddRange(goesWith.Where(one => !numbered.Contains(one) && !GoesWithOthers.ContainsKey(one)).Select(one => $"{one} makes a wave that comes up where a body is: WaveWays tells its places by the number, so it has to be in WavesMeet.Makers"));
            faults.AddRange(GoesWithOthers.Keys.Where(one => !goesWith.Contains(one)).Select(one => $"{one} gives no wave a body to go with: take it off GoesWithOthers in tools/PatchCheck/Waves.cs"));
            if (goesWith.Count == 0) faults.Add("no wave goes with a body any more: tools/PatchCheck/Waves.cs looks for the wrong field");
            if (found.Count == 0) faults.Add("no method that makes a wave was found: tools/PatchCheck/Waves.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} methods that make a wave: {found.Count(numbered.Contains)} with a number, {found.Count(Left.ContainsKey)} left with a reason; {steering.Count} make one steer");
            return faults;
        }
    }
}
