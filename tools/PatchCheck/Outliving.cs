using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace WolMultiplayer.PatchCheck
{
    // What a session leaves in a static of the mod, the next one reads. The check in the game (nothing-left-behind) sees only what a scenario
    // happens to change, hours after the merge: here every static that can change has to be written or emptied where a session ends, or be named.
    internal static class Outliving
    {
        // Statics that the end of a session neither writes nor empties, and that are at rest again at the title screen all the same: the check in the
        // game goes on looking at them. One that may differ there (a time, a count, the last value) is a row of SessionResidue with its reason. A new
        // one is emptied in OnSessionEnd if the next session could read what this one left in it, and is named in one of the two only if not.
        private const string Scope = "true or set only while one call of the game or of the mod runs, and put back as that ends";
        private const string Searches = "a search of the scene, made once: what it found goes with its scene, and a row of SessionResidue says the rest";
        private const string OfTheGame = "names things of the game or what the game had set; put back, or taken anew, as the game makes the next";
        private const string Once = "set once as the mod or its patches start, or once for each start of the game";
        private const string OwnWay = "emptied by a method of its own that the end of a session reaches, or set there to the value it rests at";
        private const string Rests = "back at rest without the end of a session: by the next frame or the next scene, or because it only counts what runs now";
        private const string ForTests = "test builds only: noted or held back for a scenario or the recorder, which begin it anew";

        private static readonly string[][] AtRest =
        {
            new[] { Scope,
                "ArcanaMeets._applying AttackDice._running AttackTouchSync._fan AttackTouchSync._onRing AxeLanding._alone AxeLanding._goal BallNeedles._owing " +
                "BossFightJoin._steps BroomSync._told BuyerPlatinum._buyer CardShuffleSync._beginning CardShuffleSync._showing ChestSyncPatch._unanswered " +
                "ArcherVolley._onBow ArcherVolley._ready ArrowEnds._ending AttackTouchSync._applying AttackTouchSync._attacks AttackTouchSync._ending AttackTouchSync._trapsWay " +
                "EnemyStateSync.ComingOff EnemyStateSync._applying EnemyStateSync._entering EnemyStateSync._running EnemyStrikes._loose GroundAims.LateState GroundAims._late " +
                "PropSync._quiet Pump.Current SeekerSync._goesOff ShotTakeBack._endingOneThatNeverWas " +
                "ClapPlace._now CoffinBlocks._goesOn CursedRelicSale._allowed DrillSync._applying EarthWaves._made EarthWaves._making EnemyHeals.Running EnemyHeals._isCopy " +
                "EnemyPictures.Follows EnemyRecovers._breaks EnemyStrikes._thunders EnemyThrows._thrower EnemyThrows._thrown EvadePushSync._pushing WindShield._stays " +
                "FloorLootSync.MenuDrops FloorLootSync._creating FriendShots._applying FriendSounds._other GrassSync._byNews HazardRoomSync._switching HealRoll._given " +
                "HitCountSync._updating HitEffects._showing HitNumbers._arriving HitNumbers._healing HitNumbers._running KnockWallSync._applying " +
                "LaserOrbs.CallsSlow LateMeets._lent MinionLasers._fired MinionLasers._firing NetManager._callbacksHere NpcOwnershipPatch.LocalNpcScope " +
                "OwnAchievements._own NpcOwnershipPatch._byPress NpcOwnershipPatch._prescribed OwnActionPrediction._seesSpent OwnAddresses._busy OwnPrompts._othersTouch OwnStatusBar.Icons PitReturn._returning PropSync._blow " +
                "PictureTwice._making PropSync._heavy PropSync._push PropSync._spared PropSync._touched PvpMatchEnd.ClientRelayLoad PvpMatchEnd.Injecting " +
                "PvpMatchEnd.RelayDrivenReset PvpSkillDropRelayPatch.Applying ReboundSync._applying ReconnectFlow._dialing RefusedAttacks._own " +
                "RelicChance._finding RelicChance._given RelicChance._repeating RelicChance._rolled RelicStrikes._bombRelic RelicStrikes._showing " +
                "RoomKeepers._exiting RoomKeepers._lent RoomKeepers._ownOnly RunRestore._putting RunRestore._quiet SessionLoadout.RemoteEquipScope " +
                "SessionLoadout._othersPickup SessionLoadout._uncounted ShopSounds._listens ShopSounds._words ShotPlaceSync._applying ShotPlaceSync._grade " +
                "ShotPlaceSync._touches ShotTargetSync._adding ShotsMeet._applying SignatureSlowMo._casting SignatureSlowMo._inFreeze StoreStockSync._filling " +
                "SummonerOrbs.Calls SummonerOrbs.Puts SurvivalRoomSync._locking SurvivalRoomSync._resetting SwordTouchSync._applying TargetCaughtSync._applying " +
                "TutorialSync._startingCutscene VortexSync._applying WallContacts.AtWall WavesMeet._applying WavesMeet._maker WindShurikens._applying " +
                "WizardFacing.OfTheHit WizardHelpers._creating WizardHitSync._relicAnswers WizardHitSync._shown WizardHitSync._stunned " },
            new[] { Searches,
                "ArcanaMeets._scales BossDuel._rooms CardShuffleSync._shufflers ContactTraps._hazards ContactTraps._iceTraps ContactTraps._spikes PropSync._arcs PropSync._returners PropSync._standing StruckSync._props " +
                "ShieldCount._shields ShotPlaceSync._swords " },
            new[] { OfTheGame,
                "ActiveScene._scene BossFightJoin._cut " +
                "CameraUntetherPatch._untethered " +
                "GroundAims._hidden NpcCompany._visits RunNumbersSync._crates RunNumbersSync._hub RunOverWait._confirmText WallContacts._ended " +
                "WizardHelpers._familiars " },
            new[] { Once,
                "ArcanaMeets._kinds AttackDice._enemyStates CastMakers.Bursts CastMakers.RainOfClouds CastMakers._late CastMakers._makes CastMakers._steps CastThings._phantoms LoopSounds.Keepers " +
                "NetManager.GameVersion Plugin.LongestPatchFrameMs Plugin.LongestPatchWorkMs Plugin.PatchedWhere Plugin.PatchesLeft Plugin._patched " +
                "PatchOnce._listens PatchOnce._own Plugin.MethodsPut Plugin.MiddlePatchWorkMs Plugin.PatchPictures Plugin.ReadyPercent " +
                "PropSync._survive RefusedThings._atStart RefusedThings._makes RoomKeepers.Kinds SceneEnemySync.PlacedParent " +
                "Settings._config Settings._defs Settings._items SharedSearch._all SteamInvites._api SteamInvites._lobby " },
            new[] { OwnWay,
                "BossFightJoin._line EnemyStateSync._held EnemyStateSync._holds GroundAims._said NetManager._ownSlot NetManager._slottedConns " +
                "OwnActionPrediction._follow PauseSync._pace SignatureSlowMo._owner SurvivalRoomSync._follow VersusRound._watchLine " },
            new[] { Rests,
                "AttackTouchSync._inArena EnemyStateSync._deathNews NetManager._callbacks NetManager._readsFrom SaveBackup._done ShotTakeBack._beginning " },
            new[] { ForTests,
                "EnemyStateSync.HoldsUntilBlow ArcanaMeets.WordFirst ArcanaMeets.TouchAsWordComes ArcanaMeets.TouchDoesNothing ArcanaMeets.NamesCaster ArcanaMeets._held ArcanaMeets._wordDone KnockWallSync.Places " +
                "NetManager._lateWords PingEmoteHud._expressions PingEmoteHud._usual " +
                "ShotPlaceSync.Places WindShurikens.Early WindShurikens.Gusts WindShurikens.Made WindShurikens.Turns " },
        };

        internal static readonly string[] Changes = { "Add", "set_Item", "Enqueue", "Push", "Insert", "AddRange", "AddLast", "AddFirst", "UnionWith", "Clear", "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "Dequeue", "Pop", "Set" };
        private static readonly string[] TakesAway = { "Clear", "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "Dequeue", "Pop" }; // nothing more is in it after these

        // At least so many the mod has: fewer, and this does not see them any more.
        private const int Fewest = 900;

        // So many calls from the end of a session what empties a static may lie.
        private const int Farthest = 3;

        /// <summary>Test builds only: players' builds have fewer statics, and not the list of the game's check.</summary>
        internal static List<string> Faults(string dll, Assembly mod)
        {
            var faults = new List<string>();
            var residue = mod.GetType("WolMultiplayer.AutoTest.SessionResidue");
            if (residue == null) return faults;
            var there = (IDictionary)residue.GetField("Harmless", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
            var can = new Dictionary<string, string>();
            var ended = new HashSet<string>();
            var module = Opened.Of(dll); Read(module, can, ended, space => space == "WolMultiplayer" || space == "WolMultiplayer.Network");
            if (can.Count < Fewest) faults.Add($"only {can.Count} statics of the mod that change found: Outliving.cs does not see them any more");

            var listed = new Dictionary<string, string>();
            foreach (var kind in AtRest)
                foreach (string name in string.Join("", kind.Skip(1).ToArray()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    if (listed.ContainsKey(name)) faults.Add($"{name} is twice on the lists of tools/PatchCheck/Outliving.cs");
                    else listed[name] = kind[0];

            foreach (var one in can.OrderBy(one => one.Key, StringComparer.Ordinal))
                if (!ended.Contains(one.Key) && !there.Contains(one.Key) && !listed.ContainsKey(one.Key))
                    faults.Add($"{one.Key} is left as it is when a session ends ({one.Value} writes it): empty it in OnSessionEnd, or, if the next session is none the worse, say why in SessionResidue (or, if it is at rest at the title screen anyway, in tools/PatchCheck/Outliving.cs)");
            // "Back at rest" by itself needs something that puts it back.
            var putBack = PutBack(module.GetTypes().Where(t => !Growing.ForTests(t)).SelectMany(t => t.Methods).Where(m => m.HasBody).ToList());
            foreach (var one in listed.Where(one => (one.Value == Rests || one.Value == Scope) && can.ContainsKey(one.Key) && !putBack.Contains(one.Key)))
                faults.Add($"{one.Key} is on a list of tools/PatchCheck/Outliving.cs as back at rest by itself, but only calls of the game write it, and none of them empties it: empty it in OnSessionEnd");
            foreach (string name in listed.Keys)
                if (!can.ContainsKey(name) || ended.Contains(name) || there.Contains(name))
                    faults.Add($"{name} is emptied at the end of a session, is named by SessionResidue, or changes no longer: take it off the list in tools/PatchCheck/Outliving.cs");
            return faults;
        }

        // ---- that it would notice ----

        private static class Sample
        {
            private static int _left, _emptied;
            private static readonly List<int> _list = new List<int>();
            private static readonly List<Kept> _each = new List<Kept>();
            private static Action? _later;
            private static readonly int[] _counted = new int[1];
            private static readonly ushort[,] _table = new ushort[1, 1];
            private static readonly Dictionary<int, int[]> _made = new Dictionary<int, int[]>();
            private static readonly Looks<int> _search = new Looks<int>();

            private sealed class Looks<T>
            {
                private bool _soon;
                internal void Soon() => _soon = true;
            }

            private sealed class Kept
            {
                private int _value;
                internal void Forget() => _value = 0;
            }

            // Handed over as the mod starts, and run whenever that comes: not a thing of the start.
            private static void Init() => _later = Handle;
            private static void Handle() { _left = 1; _emptied = 1; _list.Add(1); _each.Add(new Kept()); _counted[0]++; _table[0, 0] = 1; _search.Soon(); }
            private static readonly byte[] _copied = new byte[1];
            private static void Turned(int clock, byte phase) { if (_copied[clock] != phase) _copied[clock] = phase; }
            private static int[] Made() => _made[0] = new int[1];

            // Filled by a call that is handed the array; what it is filled from is only read.
            private static readonly int[] _copiedInto = new int[1], _copiedPart = new int[1], _blockInto = new int[1], _arrayTo = new int[1], _listTo = new int[1], _readFrom = new int[1];
            private static readonly int[] _cleared = new int[1];
            private static void Fill()
            {
                Array.Copy(_readFrom, _copiedInto, _readFrom.Length);
                Array.Copy(_readFrom, 0, _copiedPart, 0, Math.Min(_readFrom.Length, _copiedPart.Length));
                Buffer.BlockCopy(_readFrom, 0, _blockInto, 0, 4);
                _readFrom.CopyTo(_arrayTo, 0);
                new List<int>().CopyTo(_listTo);
                Array.Copy(_readFrom, _cleared, 1);
            }

            // Written where a session ends, and not emptied: a note, one more in a list, the last thing sent.
            private static int _noted;
            private static readonly List<int> _added = new List<int>();
            private static int _onTheWay, _inTheScene;

            private static class NetManager
            {
                internal static bool IsGuest => false;
                internal static void SendMsg() { _onTheWay = 0; }
            }

            private static void OnSceneLoaded()
            {
                if (!NetManager.IsGuest) return;
                _inTheScene = 0;
            }

            // Told by a long expression, and emptied only at the end of a long way.
            private static readonly bool[] _reasoned = new bool[2];
            private static readonly List<int> _farAway = new List<int>();
            private static void Tell(int slot, bool a, bool b) => _reasoned[slot] = a || (slot != _left && b && _list.Count > slot && !_oneFlag[0] && _first + _second > slot * 2);
            private static void Way1() => Way2();
            private static void Way2() => Way3();
            private static void Way3() => Way4();
            private static void Way4() { _farAway.Clear(); _farAway.Add(1); }

            private static int _first, _second;
            private static bool[] _oneFlag = new bool[1], _otherFlag = new bool[1];
            private static int Held { get; set; }
            private static int Other { get; set; }
            private static volatile int _shared;

            private static void Note() { _first = _second = 1; _oneFlag[0] = _otherFlag[0] = true; Held = Other = 1; _shared = 1; _noted = 1; _added.Add(1); _onTheWay = 1; _inTheScene = 1; }

            private static void OnSessionEnd()
            {
                _first = _second = 0;
                _oneFlag[0] = _otherFlag[0] = false;
                Held = Other = 0;
                _shared = -1;
                _noted = _list.Count;
                _added.Add(2);
                NetManager.SendMsg();
                Way1();
                _emptied = 0;
                Array.Clear(_cleared, 0, _cleared.Length);
                foreach (var one in _each) one.Forget();
            }
        }

        /// <summary>null: of the sample above it names what outlives a session, and only that.</summary>
        internal static string? FindsFaults()
        {
            var can = new Dictionary<string, string>();
            var ended = new HashSet<string>();
            var own = Opened.Of(typeof(Outliving).Assembly.Location);
            Read(own, can, ended, space => space == typeof(Outliving).Namespace);
            var back = PutBack(own.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m.DeclaringType.FullName.Contains("Outliving/Sample")).ToList());
            if (back.Contains("Sample._copied") || !back.Contains("Sample._emptied") || !back.Contains("Sample._left")) return "Outliving.cs no longer tells what something puts back from what only follows the game";
            string left = string.Join(" ", can.Keys.Where(name => name.StartsWith("Sample.", StringComparison.Ordinal) && !ended.Contains(name)).OrderBy(name => name, StringComparer.Ordinal).ToArray());
            return left == "Sample._added Sample._arrayTo Sample._blockInto Sample._copied Sample._copiedInto Sample._copiedPart Sample._counted Sample._farAway Sample._inTheScene Sample._left Sample._list Sample._listTo Sample._made Sample._noted Sample._onTheWay Sample._reasoned Sample._search Sample._table" ? null : $"what outlives a session: of its sample it names \"{left}\"";
        }

        internal static HashSet<string> Changing(List<MethodDefinition> bodies) => new HashSet<string>(bodies.Where(m => !m.IsConstructor && !m.IsSetter)
                .Where(m => m.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).DeclaringType.GetElementType().FullName == m.DeclaringType.FullName))
                .Select(m => m.DeclaringType.FullName));

        /// <summary>Static fields that can change, and those of them that the end of a session writes or empties.</summary>
        internal static void Read(ModuleDefinition mod, Dictionary<string, string> can, HashSet<string> ended, Func<string, bool> ours)
        {
            var types = mod.GetTypes().Where(t => !Growing.ForTests(t)).ToList();
            var bodies = types.SelectMany(t => t.Methods).Where(m => m.HasBody).ToList();
            var byName = bodies.ToLookup(m => m.FullName);

            // Classes of the mod whose objects change after they are made.
            var changing = Changing(bodies);

            // What the end of a session runs, and what that calls, but not for ever: from the first scene after it a way of ten calls leads by way of the news that was held for
            // a level (there is none then) to an enemy's attack, which empties its list of echoes as it begins. By that way 22 statics passed for emptied, and EnemyStrikes._echoes
            // was not (roles 2026-12-29_18-50-15).
            var steps = new Dictionary<MethodDefinition, int>();
            var atEnd = new HashSet<MethodDefinition>();
            var queue = new Queue<MethodDefinition>(bodies.Where(m => m.Name == "OnSessionEnd" || m.Name == "ForgetGone"
                // The title screen loads after the session: what this does then only if it does not ask for the connection.
                || m.Name == "OnSceneLoaded" && !AsksForTheConnection(m) || m.DeclaringType.Name == "NetManager" && m.Name == "Disconnect"));
            foreach (var first in queue) steps[first] = 0;
            while (queue.Count > 0)
            {
                var one = queue.Dequeue();
                if (!atEnd.Add(one)) continue;
                steps.TryGetValue(one, out int far);
                if (far == Farthest) continue;
                foreach (var i in one.Body.Instructions)
                    if ((i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt || i.OpCode == OpCodes.Newobj || i.OpCode == OpCodes.Ldftn) && i.Operand is MethodReference called)
                        // What is sent empties nothing, and on the way there lies half of the mod.
                        if (!(called.DeclaringType.Name == "NetManager" && called.Name.StartsWith("Send", StringComparison.Ordinal)))
                            foreach (var body in byName[called.GetElementMethod().FullName])
                            {
                                if (!steps.ContainsKey(body)) steps[body] = far + 1; // breadth first: the shortest way
                                queue.Enqueue(body);
                            }
            }

            // What only runs as the mod starts.
            var atStart = Reach(bodies.Where(m => m.Name == "Patch" || m.Name == "PatchParts" || m.Name == "Init" || m.Name == "Awake" || m.Name == ".cctor" || m.Name == "AddHooks"), byName);
            var later = Reach(bodies.Where(m => !atStart.Contains(m) && !bodies.Any(c => false)), byName);
            var callers = new Dictionary<MethodDefinition, List<MethodDefinition>>();
            foreach (var m in bodies)
                foreach (var i in m.Body.Instructions)
                    if (i.Operand is MethodReference called)
                        foreach (var body in byName[called.GetElementMethod().FullName])
                        {
                            if (!callers.TryGetValue(body, out var list)) callers[body] = list = new List<MethodDefinition>();
                            list.Add(m);
                        }
            var startOnly = new HashSet<MethodDefinition>(atStart.Where(m => m.Name == "Patch" || m.Name == "PatchParts" || m.Name == "Init" || m.Name == ".cctor" || m.Name == "Awake"));
            // What is handed over to be called later runs whenever that comes.
            var handed = new HashSet<MethodDefinition>(bodies.SelectMany(m => m.Body.Instructions)
                .Where(i => (i.OpCode == OpCodes.Ldftn || i.OpCode == OpCodes.Ldvirtftn) && i.Operand is MethodReference)
                .SelectMany(i => byName[((MethodReference)i.Operand).GetElementMethod().FullName]));
            for (bool more = true; more;)
            {
                more = false;
                foreach (var m in atStart)
                    if (!startOnly.Contains(m) && !handed.Contains(m) && callers.TryGetValue(m, out var by) && by.All(startOnly.Contains)) more = startOnly.Add(m) || more;
            }

            foreach (var method in bodies)
            {
                if (startOnly.Contains(method)) continue;
                bool ends = atEnd.Contains(method);
                var code = method.Body.Instructions;
                for (int i = 0; i < code.Count; i++)
                {
                    // An auto-property of a class, emptied through its setter.
                    if (ends && code[i].OpCode == OpCodes.Call && code[i].Operand is MethodReference setter && !setter.HasThis && setter.Name.StartsWith("set_", StringComparison.Ordinal) && Nothing(code, i - 1))
                        ended.Add(setter.DeclaringType.Name + "." + setter.Name.Substring(4));
                    if (!(code[i].Operand is FieldReference field) || code[i].OpCode != OpCodes.Stsfld && code[i].OpCode != OpCodes.Ldsfld && code[i].OpCode != OpCodes.Ldsflda) continue;
                    if (field.DeclaringType.Name.Contains("<") || field.Name.StartsWith("<>") || field.DeclaringType.Scope != mod) continue;
                    var kind = field.Resolve()?.FieldType;
                    if (kind == null) continue;
                    if (kind.Name.StartsWith("Action") || kind.Name.StartsWith("Func") || kind.Name.EndsWith("Info") && kind.Namespace == "System.Reflection" || kind.FullName.Contains("FieldRef") || kind.Name.StartsWith("ConfigEntry") || kind.Name == "ManualLogSource" || kind.Name == "Harmony") continue;
                    string ns = Outer(field.DeclaringType).Namespace;
                    if (!ours(ns)) continue;
                    bool changes = code[i].OpCode == OpCodes.Stsfld ? method.Name != ".cctor" : code[i].OpCode == OpCodes.Ldsflda || Use(code, i, field, changing, byName);
                    string name = field.DeclaringType.Name + "." + field.Name.Replace(">k__BackingField", "").Replace("<", "");
                    if (changes && method.Name != ".cctor") { var w = method.DeclaringType.Name + "." + method.Name; if (!can.ContainsKey(name)) can[name] = field.FieldType.Name + "\t" + w; else if (!can[name].Contains(w)) can[name] += " " + w.Replace(field.DeclaringType.Name + ".", ""); }
                    if (ends && (Empties(code, i, field) || code[i].OpCode == OpCodes.Ldsfld && EmptiesEach(method, field.FieldType))) ended.Add(name);
                }
            }
        }

        /// <summary>
        /// Statics that something puts back: a method that empties them, takes from them or writes what was there before, or one that the mod runs by itself (its stages, a scene that loads).
        /// The rest only copy what the game does: TrapsUnderWay._phases was named as back at rest and never was (reconnect-give-up 2026-12-30_22-57-22).
        /// </summary>
        internal static HashSet<string> PutBack(List<MethodDefinition> bodies)
        {
            var byName = bodies.ToLookup(m => m.FullName);
            var byItself = Reach(bodies.Where(m => m.Name == "OnSceneLoaded").Concat(bodies.SelectMany(m => m.Body.Instructions)
                .Where(i => (i.OpCode == OpCodes.Ldftn || i.OpCode == OpCodes.Ldvirtftn) && i.Operand is MethodReference)
                .SelectMany(i => byName[((MethodReference)i.Operand).GetElementMethod().FullName])), byName);
            var all = new HashSet<string>();
            foreach (var method in bodies.Where(m => m.Name != ".cctor"))
            {
                var code = method.Body.Instructions;
                for (int i = 0; i < code.Count; i++)
                {
                    if (!(code[i].Operand is FieldReference field) || code[i].OpCode != OpCodes.Stsfld && code[i].OpCode != OpCodes.Ldsfld && code[i].OpCode != OpCodes.Ldsflda) continue;
                    bool writes = code[i].OpCode != OpCodes.Ldsfld;
                    bool back = Empties(code, i, field) || writes && byItself.Contains(method) || code[i].OpCode == OpCodes.Stsfld && i > 0 && (IsHeld(code[i - 1]) || code[i - 1].OpCode == OpCodes.Sub)
                        || code[i].OpCode == OpCodes.Ldsfld && Enumerable.Range(i + 1, 6).Any(k => k < code.Count && code[k].Operand is MethodReference called && TakesAway.Contains(called.Name)
                            && called.DeclaringType.GetElementType().FullName == field.FieldType.GetElementType().FullName);
                    if (back) all.Add(field.DeclaringType.Name + "." + field.Name.Replace(">k__BackingField", "").Replace("<", ""));
                }
            }
            return all;
        }

        // What a method kept, or was handed (a finalizer's __state).
        private static bool IsHeld(Instruction i) => i.OpCode.Name.StartsWith("ldloc", StringComparison.Ordinal) || i.OpCode.Name.StartsWith("ldarg", StringComparison.Ordinal);

        internal static bool AsksForTheConnection(MethodDefinition method) => method.Body.Instructions.Any(i => i.Operand is MethodReference called
            && (called.Name == "get_IsGuest" || called.Name == "get_IsHost" || called.Name == "get_IsConnected" || called.Name == "get_SessionActive" || called.Name == "get_State" || called.Name == "get_Hosting"));

        // The value that this puts on the stack is the one of a field that nothing was noted in: nothing, 0, -1, the least, or a new object.
        internal static bool Nothing(Mono.Collections.Generic.Collection<Instruction> code, int at)
        {
            // "a = b = c = 0": the value is copied for each of them.
            while (at > 0 && (code[at].OpCode == OpCodes.Dup || code[at].OpCode == OpCodes.Volatile || code[at].OpCode == OpCodes.Nop || (code[at].OpCode == OpCodes.Stsfld || code[at].OpCode.Name.StartsWith("stloc")
                || code[at].OpCode == OpCodes.Call && code[at].Operand is MethodReference set && set.Name.StartsWith("set_", StringComparison.Ordinal)) && code[at - 1].OpCode == OpCodes.Dup)) at--;
            if (at < 0) return false;
            var one = code[at];
            var op = one.OpCode;
            if (op == OpCodes.Ldnull || op == OpCodes.Ldc_I4_0 || op == OpCodes.Ldc_I4_M1 || op == OpCodes.Newobj || op == OpCodes.Newarr) return true;
            if (op == OpCodes.Ldc_I4) return (int)one.Operand == int.MinValue;
            if (op == OpCodes.Ldc_R4) return (float)one.Operand is var f && (f == 0f || f == -1f || f == float.MinValue || float.IsNegativeInfinity(f));
            if (op == OpCodes.Ldstr) return (string)one.Operand == "";
            if (op == OpCodes.Conv_I8 || op == OpCodes.Conv_U1 || op == OpCodes.Conv_U2) return Nothing(code, at - 1);
            // By way of a local: "x = default(T)", and the same value for several places of arrays.
            if (op.Name.StartsWith("ldloc"))
            {
                if (at >= 1 && code[at - 1].OpCode == OpCodes.Initobj) return true;
                for (int before = at - 1; before >= 0; before--)
                    if (code[before].OpCode.Name.StartsWith("stloc") && Local(code[before]) == Local(one)) return Nothing(code, before - 1);
                return false;
            }
            // "Vector2.zero", "string.Empty", and the mod's makers of empty tables: "NewWaits()".
            if (one.Operand is MethodReference made) return made.Name == "get_zero" || made.Name == "get_identity" || made.Name == "Fresh" || made.Name.StartsWith("New", StringComparison.Ordinal);
            return one.Operand is FieldReference known && (known.Name == "Empty" || known.Name.StartsWith("No", StringComparison.Ordinal)); // "NoAttacks", "NoWinner"
        }

        private static string Local(Instruction i) => i.Operand is VariableDefinition v ? v.Index.ToString() : i.OpCode.Name.Substring(i.OpCode.Name.Length - 1);

        private static bool EmptyingName(string name) => name == "Clear" || name.StartsWith("Forget", StringComparison.Ordinal) || name.StartsWith("Reset", StringComparison.Ordinal);

        // Whether the field at this place is emptied, not only written: a session's end that notes or adds something leaves it to the next one.
        internal static bool Empties(Mono.Collections.Generic.Collection<Instruction> code, int at, FieldReference field)
        {
            var load = code[at].OpCode;
            if (load == OpCodes.Stsfld) return Nothing(code, at - 1);
            var held = field.FieldType;
            bool array = held is ArrayType;
            while (held is ArrayType a) held = a.ElementType;
            for (int k = at + 1; k < code.Count && k < at + 12; k++)
            {
                var op = code[k].OpCode;
                if (op == OpCodes.Initobj) return load == OpCodes.Ldsflda || array; // "x = default", "x[i] = default"
                if (array && op.Name.StartsWith("stelem")) return Nothing(code, k - 1);
                if (op.Name.StartsWith("stind")) return Nothing(code, k - 1);
                if (op == OpCodes.Stfld) return Nothing(code, k - 1);
                if ((op == OpCodes.Call || op == OpCodes.Callvirt) && code[k].Operand is MethodReference called)
                {
                    if (called.DeclaringType.FullName == "System.Array" && called.Name == "Clear") return true;
                    if (called.Name == "Exchange" && called.DeclaringType.Name == "Interlocked") return Nothing(code, k - 1);
                    if (called.DeclaringType is ArrayType && called.Name == "Set") return Nothing(code, k - 1);
                    if (called.DeclaringType.GetElementType().FullName == held.GetElementType().FullName && EmptyingName(called.Name)) return true;
                }
                if (op == OpCodes.Ret || op == OpCodes.Stsfld) break;
            }
            return false;
        }

        private static HashSet<MethodDefinition> Reach(IEnumerable<MethodDefinition> from, ILookup<string, MethodDefinition> byName)
        {
            var all = new HashSet<MethodDefinition>();
            var queue = new Queue<MethodDefinition>(from);
            while (queue.Count > 0)
            {
                var one = queue.Dequeue();
                if (!all.Add(one)) continue;
                foreach (var i in one.Body.Instructions)
                    if (i.Operand is MethodReference called)
                        foreach (var body in byName[called.GetElementMethod().FullName]) queue.Enqueue(body);
            }
            return all;
        }

        // "foreach (var one in _them) one.Forget();": a list or array whose members a method at the end empties one by one.
        private static bool EmptiesEach(MethodDefinition method, TypeReference held)
        {
            var member = held is ArrayType array ? array.ElementType : held is GenericInstanceType many && many.GenericArguments.Count > 0 ? many.GenericArguments[many.GenericArguments.Count - 1] : null;
            return member != null && method.Body.Instructions.Any(i => i.Operand is MethodReference called && (called.Name == "Clear" || called.Name == "Forget" || called.Name == "Reset")
                && called.DeclaringType.GetElementType().FullName == member.GetElementType().FullName);
        }

        private static TypeReference Outer(TypeReference type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type;
        }

        /// <summary>The instruction that takes the value which this one puts on the stack, whatever is worked out between: "_met[slot] = stunned || Ignored(slot)". -1 = not told.</summary>
        internal static int Taker(Mono.Collections.Generic.Collection<Instruction> code, int at) => Taker(code, at, out _);

        // depth: how many values the taker finds from this one to the top, this one counted.
        private static int Taker(Mono.Collections.Generic.Collection<Instruction> code, int at, out int depth)
        {
            depth = 1; // of the value and what lies on it
            var jumps = new Dictionary<Instruction, int>();
            for (int k = at + 1; k < code.Count && k < at + 200; k++)
            {
                var i = code[k];
                if (jumps.TryGetValue(i, out int there)) depth = there;
                int takes = Takes(i);
                if (takes < 0) return -1;
                if (takes >= depth) return k;
                depth += Gives(i) - takes;
                if (i.Operand is Instruction to && (i.OpCode.FlowControl == FlowControl.Cond_Branch || i.OpCode.FlowControl == FlowControl.Branch)) jumps[to] = depth;
                if (i.OpCode.FlowControl == FlowControl.Return || i.OpCode.FlowControl == FlowControl.Throw || i.OpCode == OpCodes.Leave || i.OpCode == OpCodes.Leave_S) return -1;
            }
            return -1;
        }

        private static int Takes(Instruction i)
        {
            if (i.Operand is MethodReference called && (i.OpCode.FlowControl == FlowControl.Call))
                return called.Parameters.Count + (called.HasThis && i.OpCode != OpCodes.Newobj ? 1 : 0);
            switch (i.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8: case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8: case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8: case StackBehaviour.Popref_popi_popr4:
                case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref: return 3;
                default: return i.OpCode.Name.StartsWith("stelem", StringComparison.Ordinal) ? 3 : -1;
            }
        }

        private static int Gives(Instruction i)
        {
            if (i.Operand is MethodReference called && i.OpCode.FlowControl == FlowControl.Call)
                return i.OpCode == OpCodes.Newobj || called.ReturnType.FullName != "System.Void" ? 1 : 0;
            return i.OpCode.StackBehaviourPush == StackBehaviour.Push0 ? 0 : i.OpCode.StackBehaviourPush == StackBehaviour.Push1_push1 ? 2 : 1;
        }

        // "Array.Copy(new, _steps, n)": a call that writes into the array that it is handed. GroupBalance._steps was filled so, counted as never changed, and was found
        // left after a session by the check in the game only (run-over-wait+fps120 2027-01-02_08-33-43). Whether the field is what is written into or what is read from
        // says its place among the arguments.
        private static bool FilledBy(Mono.Collections.Generic.Collection<Instruction> code, int at, int call, MethodReference called)
        {
            var type = called.DeclaringType.FullName;
            var takes = called.Parameters;
            int into; // which argument is written into
            if (type == "System.Array" && (called.Name == "Copy" || called.Name == "ConstrainedCopy")) into = takes.Count == 3 ? 1 : 2;
            else if (type == "System.Buffer" && called.Name == "BlockCopy") into = 2;
            else if (called.Name == "CopyTo") into = takes.ToList().FindIndex(p => p.ParameterType.IsArray || p.ParameterType.FullName == "System.Array"); // of an array, a list, a text: their only array
            else return false;
            if (into < 0 || into >= takes.Count) return false;
            // The field's value is the argument at this place if that much lies on it when the call takes them.
            return Taker(code, at, out int depth) == call && takes.Count - depth == into;
        }

        // What happens with the object just read from the field: looked for in the next few steps, up to the end of the statement.
        internal static bool Use(Mono.Collections.Generic.Collection<Instruction> code, int at, FieldReference field, HashSet<string> changing, ILookup<string, MethodDefinition> byName, bool leavesMore = false)
        {
            var held = field.FieldType;
            bool array = held is ArrayType;
            while (held is ArrayType a) held = a.ElementType;
            for (int k = at + 1; k < code.Count && k < at + 12; k++)
            {
                var op = code[k].OpCode;
                if (array && (op.Name.StartsWith("stelem") || op == OpCodes.Ldelema)) return true; // "_counts[slot]++" takes the address
                if (op == OpCodes.Stfld && code[k].Operand is FieldReference f && f.DeclaringType.GetElementType().FullName == held.GetElementType().FullName) return true;
                if ((op == OpCodes.Call || op == OpCodes.Callvirt) && code[k].Operand is MethodReference called)
                {
                    if (called.DeclaringType.FullName == "System.Array" && called.Name == "Clear") return true;
                    if (called.DeclaringType is ArrayType && called.Name == "Set") return true; // an array of two dimensions
                    if (code[at].OpCode == OpCodes.Ldsfld && FilledBy(code, at, k, called)) return true;
                    if (called.DeclaringType.GetElementType().FullName == held.GetElementType().FullName)
                    {
                        if (held.Namespace.StartsWith("System") ? Changes.Contains(called.Name) && !(leavesMore && TakesAway.Contains(called.Name)) : changing.Contains(held.GetElementType().FullName)
                            && byName[called.Resolve()?.FullName ?? ""].Any(m => m.Body.Instructions.Any(x => x.OpCode == OpCodes.Stfld))) return true;
                    }
                }
                if (op == OpCodes.Ret || op == OpCodes.Stsfld || op == OpCodes.Stfld) break;
            }
            // What is put in can take longer to work out than those few steps.
            int filler = code[at].OpCode == OpCodes.Ldsfld ? Taker(code, at) : -1;
            if (filler >= 0 && code[filler].Operand is MethodReference fills && FilledBy(code, at, filler, fills)) return true;
            int taker = code[at].OpCode == OpCodes.Ldsfld ? Taker(code, at) : -1;
            if (taker < 0) return false;
            if (array) return code[taker].OpCode.Name.StartsWith("stelem", StringComparison.Ordinal);
            return held.Namespace.StartsWith("System") && code[taker].Operand is MethodReference puts && puts.DeclaringType.GetElementType().FullName == held.GetElementType().FullName
                && Changes.Contains(puts.Name) && !(leavesMore && TakesAway.Contains(puts.Name));
        }
    }
}
