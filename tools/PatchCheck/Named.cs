using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // The host names what met somebody (ArcanaMeets) by the seed of the attack that made it. What is made outside the table of AttackDice has none, and goes by its
    // place: of three twisters of the air boss around the same wizards the wrong one was meant, and one flew on through the room for 2.4 s
    // (playthrough-rush 2026-12-28_17-59-04, 320.7 s). So every method of an enemy that makes such a thing is in that table, or here with the reason.
    internal static class Named
    {
        private static readonly Dictionary<string, string> Left = new Dictionary<string, string>
        {
        };

        internal static List<string> Faults(Assembly mod, string managed)
        {
            var table = mod.GetType("WolMultiplayer.AttackDice", true).GetField("Table", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("AttackDice", "Table");
            var numbered = new HashSet<string>(((string[])table.GetValue(null)).SelectMany(line =>
                line.Substring(line.IndexOf(':') + 2).Split(' ').Select(name => line.Substring(0, line.IndexOf(':')) + ": " + name)));
            var found = new Dictionary<string, string>();
            var own = Opened.Of(mod.Location);
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            {
                var fill = own.GetType("WolMultiplayer.ArcanaMeets").Methods.Single(m => m.Name == "FillTable");
                var things = new HashSet<string>(fill.Body.Instructions.Where(step => step.OpCode == OpCodes.Ldtoken).Select(step => ((TypeReference)step.Operand).FullName));
                foreach (var type in game.GetTypes().Where(IsOfAnEnemy))
                    foreach (var method in type.Methods.Where(m => m.HasBody))
                        foreach (var step in method.Body.Instructions)
                            if (step.Operand is GenericInstanceMethod made && (made.Name == "ChaosInst" || made.Name == "Instantiate")
                                && things.Contains(made.GenericArguments[0].FullName))
                                found[NameOf(type, method)] = made.GenericArguments[0].Name;
            }

            var faults = found.Where(one => !numbered.Contains(one.Key) && !Left.ContainsKey(one.Key)).OrderBy(one => one.Key)
                .Select(one => $"{one.Key} makes a {one.Value}, which the host names: add it to AttackDice.Table, or to tools/PatchCheck/Named.cs with the reason why its place is enough").ToList();
            faults.AddRange(Left.Keys.Where(one => !found.ContainsKey(one) || numbered.Contains(one)).Select(one => $"{one} needs no reason: take it off the list in tools/PatchCheck/Named.cs"));
            faults.AddRange(ShotFaults(mod, managed, numbered));
            faults.AddRange(MoveFaults(mod));
            faults.AddRange(EnemyFaults(mod, managed));
            if (found.Count == 0) faults.Add("no enemy makes a thing that the host names: tools/PatchCheck/Named.cs looks for the wrong thing");
            Console.WriteLine($"{found.Count} methods of enemies that make a thing that the host names: {found.Keys.Count(numbered.Contains)} with a number, {found.Keys.Count(Left.ContainsKey)} left with a reason");
            return faults;
        }

        // Some of what the host names for wizards is made by enemies as well, and nobody told the guests whom an earth knight's Poison Bolas had met: it flew past him there and
        // burst 2.4 units further on (enemies-earth 2026-12-30_22-45-11, 38.1 s). coverage/touch.tsv called it handled, as the wizards' was. So each such thing is named for enemies
        // too (TargetCaught.ByEnemies), or is here with the reason.
        private static readonly Dictionary<string, string> OfEnemies = new Dictionary<string, string>
        {
            { "ChaosBall", "the last boss makes it, in his arena only: there AttackTouchSync tells of every touch that does something of its own" },
            { "ChaosCircle", "the last boss makes it, in his arena only: there AttackTouchSync tells of every touch that does something of its own" },
            { "ChaosLunge", "the last boss makes it, in his arena only: there AttackTouchSync tells of every touch that does something of its own" },
            { "DragonStomp", "the last boss makes it, in his arena only: there AttackTouchSync tells of every touch that does something of its own" },
            { "IonSpike", "a thunder mage's is never the stronger one (CreateIonSpike says so), and only that one does something at whom it met (IonSpike.Start)" },
        };

        private static List<string> EnemyFaults(Assembly mod, string managed)
        {
            var named = new Dictionary<string, object>(); // the class of the thing, and its Catcher
            var type = mod.GetType("WolMultiplayer.Network.TargetCaught", true);
            var byEnemies = type.GetMethod("ByEnemies", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new MissingMethodException("TargetCaught", "ByEnemies");
            var steps = Opened.Of(mod.Location).GetType("WolMultiplayer.ArcanaMeets").Methods.Single(m => m.Name == "FillTable").Body.Instructions;
            for (int i = 1; i < steps.Count; i++)
                if (steps[i].OpCode == OpCodes.Ldtoken && steps[i - 1].OpCode.Code.ToString().StartsWith("Ldc_I4", StringComparison.Ordinal))
                    named[((TypeReference)steps[i].Operand).FullName] = Enum.ToObject(byEnemies.GetParameters()[0].ParameterType, NumberIn(steps[i - 1]));
            var made = new SortedDictionary<string, string>(StringComparer.Ordinal); // and which enemy makes it
            foreach (var enemy in Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll")).GetTypes().Where(IsOfAnEnemy))
                foreach (var method in enemy.Methods.Where(m => m.HasBody))
                    foreach (var step in method.Body.Instructions)
                        if (step.Operand is MethodReference called && called.Name == "get_Prefab" && named.ContainsKey(called.DeclaringType.FullName))
                            made[called.DeclaringType.FullName] = NameOf(enemy, method);
            bool IsNamed(string thing) => (bool)byEnemies.Invoke(null, new[] { named[thing] })!;
            Console.WriteLine($"{made.Count} things that the host names for wizards are made by enemies too: {made.Keys.Count(IsNamed)} named for them, {made.Keys.Count(OfEnemies.ContainsKey)} left with a reason");
            var faults = made.Where(one => !IsNamed(one.Key) && !OfEnemies.ContainsKey(one.Key))
                .Select(one => $"{one.Value} makes a {one.Key}, and nobody tells the guests whom an enemy's met: add it to TargetCaught.ByEnemies and ArcanaMeets.IsOfAnEnemy, or to OfEnemies in tools/PatchCheck/Named.cs with the reason").ToList();
            faults.AddRange(OfEnemies.Keys.Where(one => !made.ContainsKey(one) || IsNamed(one)).Select(one => $"{one} needs no reason: take it off OfEnemies in tools/PatchCheck/Named.cs"));
            // And a guest's copy waits only for what the host tells, by one and the same question: whose it is, and whether that one's are told.
            foreach (string asks in new[] { "Meets", "NoteMet" })
                if (!Opened.Of(mod.Location).GetType("WolMultiplayer.ArcanaMeets").Methods.Single(m => m.Name == asks).Body.Instructions.Any(step => step.Operand is MethodReference called && called.Name == "IsTold"))
                    faults.Add($"ArcanaMeets.{asks} no longer asks IsTold: a guest's copy could wait for a word that the host never sends");
            if (named.Count == 0 || made.Count == 0) faults.Add("no enemy makes a thing that the host names for wizards: tools/PatchCheck/Named.cs looks for the wrong thing");
            return faults;
        }

        private static int NumberIn(Instruction step) =>
            step.Operand is sbyte small ? small : step.Operand is int big ? big : step.OpCode.Code - Code.Ldc_I4_0;

        // Many arcana move their wizard in another way once a stroke has met somebody. If only a guest's met somebody, its wizard is elsewhere until the host's word that its own met nobody: Earth
        // Rebound had none, and leapt four units back on both guests (soak-coop-3p 2026-12-30_08-35-52, 372.9 s). So each of the table has moves, slides or ends, or is here with the reason.
        private static readonly Dictionary<string, string> StaysOnItsWay = new Dictionary<string, string>
        {
            { "UsePiercingShock", "it goes on, slower for a moment at one that cannot be carried along; the bolts come after its dash" },
            { "UseExplosiveCharge", "it goes on, and leaves a bomb at each one it met" },
            { "UseMindControlCloud", "an arrow: its wizard has shot it and does nothing more" },
            { "UseTornadoKick", "it stops there and kicks on, a short way: 1 of 228 casts ended more than 1.5 units or 0.2 s apart (30 Dec 2026)" },
        };

        private static List<string> MoveFaults(Assembly mod)
        {
            const int Arguments = 12, Last = 3; // of ArcanaMeets.Cast; the last are ends, moves and slides
            var without = new List<string>();
            int casts = 0;
            using (var own = ModuleDefinition.ReadModule(mod.Location))
            {
                var steps = own.GetType("WolMultiplayer.ArcanaMeets").Methods.Single(m => m.Name == "FillTable").Body.Instructions;
                for (int i = Arguments; i < steps.Count; i++)
                {
                    if (!(steps[i].Operand is MethodReference called) || called.Name != "Cast") continue;
                    if (called.Parameters.Count != Arguments || called.Parameters[Arguments - 1].Name != "slides" || called.Parameters[Arguments - Last].Name != "ends")
                        return new List<string> { "ArcanaMeets.Cast has other arguments: put tools/PatchCheck/Named.cs right" };
                    casts++;
                    if (Enumerable.Range(i - Last, Last).All(at => steps[at].OpCode == OpCodes.Ldc_I4_0)) without.Add((string)steps[i - Arguments + 1].Operand);
                }
            }
            Console.WriteLine($"{casts} arcana whose casts the host names: {casts - without.Count} hear that the host's met nobody, {without.Count(StaysOnItsWay.ContainsKey)} left with a reason");
            var faults = without.Where(one => !StaysOnItsWay.ContainsKey(one))
                .Select(one => $"{one} does not hear that the host's met nobody: give it moves, slides or ends in ArcanaMeets.FillTable, or a reason in StaysOnItsWay in tools/PatchCheck/Named.cs").ToList();
            faults.AddRange(StaysOnItsWay.Keys.Where(one => !without.Contains(one)).Select(one => $"{one} needs no reason: take it off StaysOnItsWay in tools/PatchCheck/Named.cs"));
            if (casts == 0) faults.Add("the host names no cast: tools/PatchCheck/Named.cs looks for the wrong thing");
            return faults;
        }

        // The host also tells where a shot ends at a crate, an icicle or somebody (PropSync), and does that by its number only. The fireballs of the phantom mages had
        // none: the host's broke an icicle, and the guest's flew on over where it had stood, 2.1 units further (spells-chaos 2026-12-29_01-00-40, 23.9 s). So every
        // method of the game that makes a shot is in that table, or is called only by such as are, or is here with the reason.
        private static readonly Dictionary<string, string> ShotsLeft = new Dictionary<string, string>
        {
            { "Contestant/FireballState: Update", "nothing of the game creates a Contestant (coverage/not-synced.tsv)" },
            { "Contestant/SwordThrowState: Update", "nothing of the game creates a Contestant (coverage/not-synced.tsv)" },
            { "ProjectileFamiliar/AttackState: FireProjectile", "no code of the game uses the class or asks for its prefab (coverage/not-synced.tsv)" },
            { "HazardIceShard: OnWindup", "its number is the place and the way of its trap: AttackDice.ShardMade" },
            { "GaleBlast: CreateAllMultiShots", "the charged arrow: PoolUses.ToldElsewhere, ArrowEnds" },
            { "IceBoss/IceBossAquaBeamState: PlayWaterFormEffect", "looks: the drops as the ice boss turns to water" },
            { "IceBoss/IceBossIceLanceState: CreateLance", "its touch waits for the host already: PropSync.LanceWaits" },
            { "MortalCoil: CreateMortalCoilProj", "nothing can end it: its prefab ignores other shots and shields and does not end at whom it touches" },
            { "Player/LightningDashState: SpawnShockLine", "nothing can end it but a wall, the same on every screen: its prefab ignores other shots and shields and does not end at whom it touches" },
            { "ShockBoomerang: FixedUpdate", "the line between the two: nothing can end it, its prefab ignores other shots and shields" },
            { "WindLancer/WindLancerWindLanceState: CreateWindLance", "whatever ends it on a guest, it waits for the host's word: ShotPlaceSync.LanceMayBurst" },
        };

        private static List<string> ShotFaults(Assembly mod, string managed, HashSet<string> numbered)
        {
            var onCast = mod.GetType("WolMultiplayer.AttackDice", true).GetField("OnCast", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("AttackDice", "OnCast");
            var dice = new HashSet<string>(numbered.Concat(((string[])onCast.GetValue(null)).SelectMany(line =>
                line.Substring(line.IndexOf(':') + 2).Split(' ').Select(name => line.Substring(0, line.IndexOf(':')) + ": " + name))));
            var callers = new Dictionary<string, HashSet<string>>();
            var makers = new HashSet<string>();
            var game = Opened.Of(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (var type in game.GetTypes())
                foreach (var method in type.Methods.Where(m => m.HasBody))
                {
                    if (MakesByHand(method)) makers.Add(NameOf(type, method));
                    foreach (var step in method.Body.Instructions)
                    {
                        if (!(step.Operand is MethodReference called)) continue;
                        string from = NameOf(type, method);
                        if (called is GenericInstanceMethod made && made.Name == "ChaosInst" ? IsShot(made.GenericArguments[0])
                            : called.Name == "CreateProjectile" && called.DeclaringType.FullName == "Projectile") makers.Add(from);
                        if (!(called.DeclaringType is TypeDefinition whose)) continue;
                        string to = whose.Name[0] == '<' ? NameOf(whose, (MethodDefinition)called) : whose.FullName + ": " + called.Name;
                        if (!callers.TryGetValue(to, out var known)) callers[to] = known = new HashSet<string>();
                        known.Add(from);
                    }
                }
            makers.Remove("Projectile: CreateProjectile");
            bool HasDice(string one, int deep) => dice.Contains(one)
                || deep < 4 && callers.TryGetValue(one, out var by) && by.Any(b => b != one) && by.Where(b => b != one).All(b => HasDice(b, deep + 1));
            var without = makers.Where(one => !HasDice(one, 0)).ToList();
            Console.WriteLine($"{makers.Count} methods that make a shot: {makers.Count - without.Count} with a number, {without.Count(ShotsLeft.ContainsKey)} left with a reason");
            var faults = without.Where(one => !ShotsLeft.ContainsKey(one)).OrderBy(one => one)
                .Select(one => $"{one} makes a shot without a number, so nobody hears where the host's ended: add it to AttackDice.Table, or to ShotsLeft in tools/PatchCheck/Named.cs with the reason").ToList();
            faults.AddRange(ShotsLeft.Keys.Where(one => !without.Contains(one)).Select(one => $"{one} needs no reason: take it off ShotsLeft in tools/PatchCheck/Named.cs"));
            // "open, none seen to differ" stood there for 15 of them, and one was an Air Spin's gust that ended by itself (playthrough-rush 2026-12-29_01-56-21, 440.8 s).
            faults.AddRange(ShotsLeft.Where(one => one.Value.StartsWith("open", StringComparison.OrdinalIgnoreCase)).Select(one => $"{one.Key}: \"open\" is no reason: look whether something can end that shot, and give it a number if so"));
            // That another word tells whom it meets says nothing of what ends it: a guest's own Chaos Lunge ended the second Shock Boomerang there alone, and with it all
            // the lightning between the two (moments-random-versus 2026-12-29_17-00-15, 333.2 s).
            faults.AddRange(ShotsLeft.Where(one => one.Value.StartsWith("another word", StringComparison.OrdinalIgnoreCase)).Select(one => $"{one.Key}: say what can end that shot (its prefab: ignoreProjectileCollisions, ignoreNegate, alwaysWinCollision), or give it a number"));
            if (makers.Count == 0) faults.Add("nothing makes a shot: tools/PatchCheck/Named.cs looks for the wrong thing");
            return faults;
        }

        // An object is made and its shot is asked for afterwards. This way was not looked for, and a turret's ball had no number: the host's ended at the wizard, and the guest's
        // flew on to the wall, 7.4 units further (memory-floors 2026-12-29_23-53-19, 154.3 s).
        private static bool MakesByHand(MethodDefinition method)
        {
            var calls = method.Body.Instructions.Select(step => step.Operand).OfType<GenericInstanceMethod>().ToList();
            int made = calls.FindIndex(call => call.Name == "Instantiate" && call.GenericArguments[0].Name == "GameObject");
            return made >= 0 && calls.Skip(made + 1).Any(call => call.Name == "GetComponent" && IsShot(call.GenericArguments[0]));
        }

        private static bool IsShot(TypeReference type)
        {
            for (var one = type as TypeDefinition; one != null; one = one.BaseType as TypeDefinition)
                if (one.FullName == "Projectile") return true;
            return false;
        }

        // A coroutine is a class inside the attack, and "~Name" in the table.
        private static string NameOf(TypeDefinition type, MethodDefinition method) => type.Name[0] == '<'
            ? type.DeclaringType.FullName + ": ~" + type.Name.Substring(1, type.Name.IndexOf('>') - 1)
            : type.FullName + ": " + method.Name;

        private static bool IsOfAnEnemy(TypeDefinition type)
        {
            for (var outer = type; outer != null; outer = outer.DeclaringType)
                for (var one = outer; one != null; one = one.BaseType as TypeDefinition) // only the game's own classes: Unity's are elsewhere
                    if (one.FullName == "Enemy") return true;
            return false;
        }
    }
}
