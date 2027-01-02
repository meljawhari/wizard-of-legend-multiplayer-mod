using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // Every static list of the mod that something is added to must be emptied somewhere, or is here with the reason why it cannot grow
    // for as long as the game runs. That it is emptied often enough is for its own test; this finds the one that nobody thought of.
    internal static class Growing
    {
        private static readonly Dictionary<string, string> Bounded = new Dictionary<string, string>
        {
            { "InputInjector.StateOf", "five waits of the game, put in once as they are patched" },
            { "RunRestore._putOn", "one set for each wizard, of the relics of one list, and empty once that is put on" },
            { "WallGaps._rows", "three methods, put in once as they are patched" },
            { "ArcanaMemory.All", "filled once, when the patches come in" },
            { "OwnKicks.SetOnce", "one for each attack in its table, which is made once" },
            { "AttackBeats._layouts", "one for each class of the game" },
            { "FriendShots._plain", "one for each class of the game" },
            { "OwnClocks._fields", "one for each class of shot of the game" },
            { "StandingThings._recipes", "one for each class of the game" },
            { "LastingThings._canLast", "one for each class of the game" },
            { "AttackDice._enemyStates", "filled once, when the patches come in" },
            { "AttackDice._rolling", "one for each class of the game" },
            { "AttackDice._links", "one for each class of the game" },
            { "AttackTouchSync.Fsms", "one for each class of the game" },
            { "BossFightJoin._leadsTo", "filled once, when the patches come in" },
            { "LoopSounds.Keepers", "filled once, when the patches come in" },
            { "CastMakers._makes", "filled once, when the patches come in" },
            { "CastMakers._parents", "one for each class of the game" },
            { "CastMakers._steps", "filled once, when the patches come in" },
            { "CastMakers._late", "filled once, when the patches come in" },
            { "CastThings._fields", "filled once, when the patches come in" },
            { "CastThings._second", "filled once, when the patches come in" },
            { "DecorationPrefabs._paths", "one for each prefab in the game's bundle" },
            { "EnemyPuppets._still", "read once from the settings" },
            { "LostTimeSync._ofRelics", "one for each class of the game" },
            { "ModFeatures._names", "filled once, at the start" },
            { "PatchOnce._own", "one for each method that the session's patches patch, once for each start of the game" },
            { "PlayerRoomUIPatch._nextWarnAt", "one for each family of its warnings" },
            { "Pump._stages", "filled once, at the start" },
            { "SecondPresses._listeners", "filled once, when the patches come in" },
            { "WavePieces._waveFields", "one for each class of the game" },
            { "Pump._faults", "one for each stage" },
            { "RefusedAttacks._items", "one for each class of the game" },
            { "RefusedThings._makes", "filled once, when the patches come in" },
            { "RefusedThings._atStart", "filled once, when the patches come in" },
            { "Settings._items", "filled once, at the start" },
            { "Settings._defs", "filled once, at the start" },
            { "SharedSearch._all", "one for each search in the code" },
            { "WorldReplay.JoinHolds", "filled once, at the start" },
            { "LobbyScreen.Extras", "filled once, at the start" },
            { "TitleScreenPatch.Extras", "filled once, at the start" },
            { "ShotTakeBack._quiet", "filled once, when the patches come in" },
            { "TouchUndo._fields", "one for each class of the game" },
            { "ThrottledLog._windows", "one for each category in the code" },
            { "WireFit._said", "one for each kind of number in the code" },
            { "UnfiredShots`1._none", "the empty list; the callers replace it before they add" },
        };

        // Players' builds do not have these.
        private static readonly Dictionary<string, string> InTestBuilds = new Dictionary<string, string>
        {
            { "ArcanaMeets.Log", "only while its scenario asks for it" },
            { "CastMakers._refusedUnderWay", "a number for each refused cast of one scenario" },
            { "StepWays.Ways", "a few for each cast; its scenario empties it" },
            { "StepWays.Looks", "a few for each cast; its scenario empties it" },
            { "AttackDice.Turned", "a number for each shock net" },
            { "EnemyShots._uncounted", "one for each name of a prefab" },
            { "FloorLootSync.CoinEnds", "a few numbers for each coin" },
            { "GroundAims.Places", "only while its scenario asks for it" },
            { "KnockWallSync.Places", "only while its scenario asks for it" },
            { "KnockWallSync.Broken", "a number for each wall" },
            { "PropSync._unnumbered", "one for each name of a prefab" },
            { "ThrowLanding.Unnumbered", "one for each class of the game" },
            { "ShotPlaceSync.Places", "only while its scenario asks for it" },
            { "WindShurikens.Early", "only while its scenario asks for it" },
            { "WindShurikens.Gusts", "only while its scenario asks for it" },
            { "WindShurikens.Made", "only while its scenario asks for it" },
            { "WindShurikens.Turns", "only while its scenario asks for it" },
        };

        /// <summary>The lists that this method empties or takes something out of, or sets anew.</summary>
        internal static HashSet<string> EmptiedBy(MethodDefinition method)
        {
            var emptied = new HashSet<string>();
            Read(method, new Dictionary<string, string>(), emptied);
            return emptied;
        }

        /// <summary>The lists of its own object that this method takes something out of: "Class.field".</summary>
        internal static HashSet<string> EmptiedInside(MethodDefinition method)
        {
            var emptied = new HashSet<string>();
            string own = "";
            foreach (var one in method.Body.Instructions)
                if (one.OpCode == OpCodes.Ldfld && one.Operand is FieldReference field && field.FieldType.FullName.StartsWith("System.Collections")) own = field.DeclaringType.Name + "." + field.Name;
                else if (own != "" && one.Operand is MethodReference called && called.DeclaringType.FullName.StartsWith("System.Collections") && Empties.Contains(called.Name)) emptied.Add(own);
            return emptied;
        }

        private static readonly string[] Adds = { "Add", "set_Item", "Enqueue", "Push", "Insert", "AddRange", "AddLast", "AddFirst", "UnionWith" };
        private static readonly string[] Empties = { "Clear", "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "RemoveWhere", "RemoveFirst", "RemoveLast", "Dequeue", "Pop" };

        internal static List<string> Faults(string dll)
        {
            var added = new Dictionary<string, string>(); // list, by whom
            var emptied = new HashSet<string>();
            bool tests;
            var mod = Opened.Of(dll);
            {
                tests = Builds.IsForTests(mod);
                foreach (var type in mod.GetTypes())
                    foreach (var method in type.Methods)
                        if (method.HasBody && !ForTests(type)) Read(method, added, emptied);
            }
            var known = Bounded.Keys.Concat(tests ? InTestBuilds.Keys : Enumerable.Empty<string>()).ToList();

            var faults = new List<string>();
            foreach (var one in added)
                if (!emptied.Contains(one.Key) && !known.Contains(one.Key))
                    faults.Add($"{one.Key} only grows ({one.Value} adds to it): empty it, or say in tools/PatchCheck/Growing.cs why it stays small");
            foreach (string name in known)
                if (!added.ContainsKey(name) || emptied.Contains(name)) faults.Add($"{name} is emptied now or nothing is added to it: take it off the list in tools/PatchCheck/Growing.cs");
            if (added.Count < 100) faults.Add($"only {added.Count} lists of the mod found: Growing.cs does not see them any more");
            return faults;
        }

        internal static bool ForTests(TypeDefinition type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type.Namespace.EndsWith(".AutoTest") || type.Namespace.EndsWith(".Diagnostics");
        }

        private static void Read(MethodDefinition method, Dictionary<string, string> added, HashSet<string> emptied)
        {
            var code = method.Body.Instructions;
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].OpCode == OpCodes.Stsfld && method.Name != ".cctor") emptied.Add(Name((FieldReference)code[i].Operand));
                if (code[i].OpCode != OpCodes.Callvirt && code[i].OpCode != OpCodes.Call) continue;
                var called = (MethodReference)code[i].Operand;
                bool adds = Adds.Contains(called.Name), empties = Empties.Contains(called.Name);
                if (!called.DeclaringType.FullName.StartsWith("System.Collections")) continue;
                if (!adds && !empties) continue;
                // Whose: the field of that very type that was read last.
                for (int k = i - 1; k >= 0; k--)
                {
                    if (code[k].OpCode != OpCodes.Ldsfld || !(code[k].Operand is FieldReference field) || !OfType(field.FieldType, called.DeclaringType)) continue;
                    if (empties) emptied.Add(Name(field));
                    else if (method.Name != ".cctor" && !added.ContainsKey(Name(field))) added[Name(field)] = $"{method.DeclaringType.Name}.{method.Name}";
                    break;
                }
            }
        }

        private static string Name(FieldReference field) => field.DeclaringType.Name + "." + field.Name;

        // The list itself, or an array of such lists.
        private static bool OfType(TypeReference held, TypeReference wanted)
        {
            while (held is ArrayType array) held = array.ElementType;
            return held.FullName == wanted.FullName;
        }
    }
}
