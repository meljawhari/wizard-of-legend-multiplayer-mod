using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Logging;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using MonoMod.Cil;
using MonoMod.Utils;

namespace WolMultiplayer.PatchCheck
{
    internal static class Check
    {
        // Their Patch calls Unity itself, which only runs inside the game. One that is not here any more has to leave the list, and
        // another one that fails is a fault.
        private static readonly string[] NeedTheGame = { "SceneEnemySync", "StoreStockSync" };

        private const string Failed = "[Patch] Deferred patch FAILED: ", OfUnity = "ECall "; // what .NET says of a method that the engine itself has
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        internal static int Run(string dll, string managed)
        {
            var mod = Assembly.LoadFrom(dll);
            string? kept = Memory.Fault(mod) ?? Once.Fault(mod); // before the patcher of this program takes over
            PatchManager.ResolvePatcher += (sender, wanted) => wanted.MethodPatcher = new OnlyPutTogether(wanted.Original);
            string? blind = FindsFaults() ?? ThrownAway.FindsFaults() ?? GoingBack.FindsFaults() ?? Staying.FindsFaults() ?? MetOther.FindsFaults() ?? Aimless.FindsFaults() ?? SwungOut.FindsFaults() ?? TakenOnce.FindsFaults() ?? StartsTheGame.FindsFaults() ?? Untouched.FindsFaults() ?? ByAddress.FindsFaults() ?? EndBursts.FindsFaults() ?? TooEarly.FindsFaults() ?? Skipped.FindsFaults() ?? Counting.FindsFaults() ?? Passing.FindsFaults() ?? Solids.FindsFaults() ?? LeadsBack.FindsFaults() ?? GoneHere.FindsFaults() ?? Outliving.FindsFaults() ?? Lookups.FindsFaults() ?? Fits.FindsFaults() ?? Direct.FindsFaults() ?? Scratch.FindsFaults() ?? Placing.FindsFaults() ?? Keeping.FindsFaults() ?? WallEnds.FindsFaults() ?? TwiceMoved.FindsFaults() ?? Beside.FindsFaults() ?? Turning.FindsFaults() ?? Gestures.FindsFaults() ?? Paces.FindsFaults() ?? Emptied.FindsFaults() ?? HostsScript.FindsFaults() ?? Yielding.FindsFaults() ?? HelperPlaces.FindsFaults() ?? PutBack.FindsFaults() ?? Nobody.FindsFaults() ?? ByFrame.FindsFaults();
            blind ??= Made.FindsFaults(managed);
            blind ??= HeldClocks.FindsFaults();
            blind ??= ShownByCasts.FindsFaults();
            blind ??= Ended.FindsFaults(mod, managed);
            blind ??= Reused.FindsFaults();
            blind ??= PlainDashes.FindsFaults();
            blind ??= Reflected.FindsFaults();
            blind ??= Kinds.FindsFaults();
            OnlyPutTogether.TakeCause();
            if (blind != null)
            {
                Console.WriteLine($"PatchCheck does not notice {blind}");
                return 2;
            }

            var plugin = mod.GetType("WolMultiplayer.Plugin", true);
            var faults = new List<string>();
            int parts = 0;

            var log = new ManualLogSource("PatchCheck");
            log.LogEvent += (sender, line) =>
            {
                if ((line.Level & (LogLevel.Fatal | LogLevel.Error | LogLevel.Warning)) != 0) faults.Add(line.Data + OnlyPutTogether.TakeCause());
            };
            Field(plugin, "Log").SetValue(null, log);

            var harmony = new Harmony("PatchCheck");
            foreach (var type in AccessTools.GetTypesFromAssembly(mod))
                try
                {
                    if (harmony.CreateClassProcessor(type).Patch() != null) parts++;
                }
                catch (Exception e)
                {
                    faults.Add($"{type.Name}: {Why(e)}");
                }

            faults.AddRange(Hooked.Faults(mod, dll));
            BindFeatures(mod);
            var it = FormatterServices.GetUninitializedObject(plugin); // its constructor would ask Unity
            Field(plugin, "harmony").SetValue(it, harmony);
            var queue = Activator.CreateInstance(mod.GetType("WolMultiplayer.PatchQueue", true), All & ~BindingFlags.Static, null, new object?[] { null }, null);
            Field(plugin, "_deferred").SetValue(it, queue);
            Method(plugin, "ListDeferredPatches").Invoke(it, null);
            int beforeTheGameRan = OnlyPutTogether.Order.Count; // what follows is patched once the game has been running
            parts += (int)queue.GetType().GetProperty("Parts", All).GetValue(queue, null);
            RunOneByOne(queue, faults);

            foreach (string name in NeedTheGame)
                if (faults.RemoveAll(fault => fault.StartsWith(Failed + name + ": " + OfUnity, StringComparison.Ordinal)) == 0)
                    faults.Add($"{name} can be checked now: take it off the list in tools/PatchCheck/Check.cs");
            faults.AddRange(ButtonClocks.Faults(managed));
            faults.AddRange(Stronger.Faults(managed));
            faults.AddRange(WhenItCame.Faults(dll));
            faults.AddRange(KeptFromBefore.Faults(managed));
            faults.AddRange(SaidBefore.Faults(dll, managed));
            faults.AddRange(Overridden.Faults(harmony.GetPatchedMethods(), managed));

            faults.AddRange(Waiting.Faults(mod, dll, harmony));
            faults.AddRange(Patient.Faults(mod, dll));
            faults.AddRange(WhileSilent.Faults(mod, dll));
            faults.AddRange(WaitingBlows.Faults(mod, dll));
            faults.AddRange(WaitClocks.Faults(mod, dll));
            faults.AddRange(Counting.Faults(dll));
            faults.AddRange(Passing.Faults(dll));
            faults.AddRange(Solids.Faults(managed));
            faults.AddRange(LeadsBack.Faults(harmony, dll, managed));
            faults.AddRange(GoneHere.Faults(dll));
            faults.AddRange(Relics.Faults(managed));
            faults.AddRange(RelicKinds.Faults(managed));
            faults.AddRange(Naming.Faults(mod, managed));
            faults.AddRange(Waves.Faults(mod, managed));
            faults.AddRange(WallEnds.Faults(mod, managed));
            faults.AddRange(ByFrame.Faults(dll, managed));
            faults.AddRange(HeldClocks.Faults(dll, managed));
            faults.AddRange(BasicBlows.Faults(mod, managed));
            faults.AddRange(EndBursts.Faults(managed));
            faults.AddRange(EndBursts.Unnumbered(mod, managed));
            faults.AddRange(Believed.Faults(dll));
            faults.AddRange(Givers.Faults(mod, harmony.GetPatchedMethods(), managed));
            faults.AddRange(BeforeTheWork.Faults(mod, managed));
            faults.AddRange(TakenAlong.Faults(dll, managed));
            faults.AddRange(InTheHand.Faults(mod, managed));
            faults.AddRange(SwungOut.Faults(mod, managed));
            faults.AddRange(LateCooldowns.Faults(mod, managed));
            faults.AddRange(Beginning.Faults(mod, managed));
            faults.AddRange(Unready.Faults(mod));
            faults.AddRange(TooEarly.Faults(dll, managed));
            faults.AddRange(Kicking.Faults(mod, managed));
            faults.AddRange(PutElsewhere.Faults(mod, managed));
            faults.AddRange(Stepping.Faults(mod, managed));
            faults.AddRange(OwnUpdates.Faults(mod, managed));
            faults.AddRange(InOneCall.Faults(mod, dll, managed));
            faults.AddRange(SharedClocks.Faults(harmony.GetPatchedMethods(), managed));
            faults.AddRange(Asking.Faults(managed));
            faults.AddRange(SkillsReady.Faults(managed));
            faults.AddRange(Pressing.Faults(managed));
            faults.AddRange(Named.Faults(mod, managed));
            faults.AddRange(Meters.Faults(mod, managed));
            faults.AddRange(Scenes.Faults(mod, dll, managed));
            faults.AddRange(StunStars.Faults(dll, managed));
            faults.AddRange(Setters.Faults(dll, managed));
            faults.AddRange(Touching.Faults(mod, managed));
            faults.AddRange(Statuses.Faults(dll, managed));
            faults.AddRange(StatusSounds.Faults(dll, managed));
            faults.AddRange(Standing.Faults(dll, managed));
            faults.AddRange(Lasting.Faults(dll, managed));
            faults.AddRange(WizardClocks.Faults(managed));
            faults.AddRange(Refusals.Faults(managed, OnlyPutTogether.Order));
            faults.AddRange(WallChecks.Faults(managed));
            faults.AddRange(OwnWays.Faults(harmony.GetPatchedMethods(), managed));
            faults.AddRange(Collecting.Faults(dll, managed));
            faults.AddRange(RelicClocks.Faults(managed));
            faults.AddRange(Unmade.Faults(dll, managed));
            faults.AddRange(Ungenerated.Faults(dll, managed));
            faults.AddRange(Hanging.Faults(harmony.GetPatchedMethods(), managed));
            faults.AddRange(Throwing.Faults(mod, managed));
            faults.AddRange(StrikesInTurn.Faults(managed));
            faults.AddRange(PictureCalls.Faults(mod, managed));
            faults.AddRange(Charging.Faults(harmony.GetPatchedMethods(), managed));
            faults.AddRange(Stopping.Faults(harmony.GetPatchedMethods(), managed, dll));
            faults.AddRange(Shared.Faults(managed));
            faults.AddRange(SettingOff.Faults(dll, managed));
            faults.AddRange(Blinking.Faults(dll, managed));
            faults.AddRange(Touched.Faults(dll, managed));
            faults.AddRange(StepClocks.Faults(dll, managed));
            faults.AddRange(OwnClocks.Faults(managed));
            faults.AddRange(HostsScript.Faults(dll));
            faults.AddRange(HitHistory.Faults(managed));
            faults.AddRange(Yielding.Faults(dll));
            faults.AddRange(CriticalHits.Faults(harmony.GetPatchedMethods(), managed));
            faults.AddRange(Saving.Faults(mod, managed));
            faults.AddRange(StartsTheGame.Faults(mod, managed));
            faults.AddRange(Growing.Faults(dll));
            faults.AddRange(Ageless.Faults(dll));
            faults.AddRange(Held.Faults(dll, managed));
            faults.AddRange(ReadsInOneFrame(dll));
            faults.AddRange(Scratch.Faults(dll));
            faults.AddRange(Outliving.Faults(dll, mod));
            faults.AddRange(Emptied.Faults(dll, mod));
            faults.AddRange(Afterwards.Faults(harmony.GetPatchedMethods(), dll, Builds.IsForTests(mod)));
            faults.AddRange(AskedTwice.Faults(harmony.GetPatchedMethods(), dll));
            faults.AddRange(GivenBack.Faults(harmony.GetPatchedMethods(), dll, Builds.IsForTests(mod)));
            faults.AddRange(Reasons(mod));
            faults.AddRange(WithoutASession(mod));
            faults.AddRange(Searching.Faults(dll));
            faults.AddRange(Lookups.Faults(mod, dll));
            faults.AddRange(Untouched.Faults(mod, dll, managed));
            faults.AddRange(Aimless.Faults(dll, managed));
            faults.AddRange(Leaping.Faults(mod));
            faults.AddRange(PlainDashes.Faults(mod, managed));
            faults.AddRange(Leaping.Layers(managed));
            faults.AddRange(Leaping.Places(mod, managed));
            faults.AddRange(Leaping.Standing(mod, managed));
            faults.AddRange(Aiming.Faults(mod, managed));
            faults.AddRange(Leftover.Faults(mod, managed));
            faults.AddRange(Made.Faults(dll, managed));
            faults.AddRange(Scripted.Faults(dll));
            faults.AddRange(InTime.Faults(dll));
            faults.AddRange(Scripted.OfTheGame(dll, managed));
            faults.AddRange(OwnSide.Faults(managed));
            faults.AddRange(Distances.Faults(managed));
            faults.AddRange(OwnBody.Faults(dll, managed));
            faults.AddRange(HelperPlaces.Faults(dll, managed));
            faults.AddRange(PutBack.Faults(dll, managed));
            faults.AddRange(Nobody.Faults(dll));
            faults.AddRange(TakenOnce.Faults(dll, managed));
            faults.AddRange(Borrowed.Faults(dll, System.IO.Path.Combine(managed, "Assembly-CSharp.dll")));
            faults.AddRange(Forms.Faults(dll, System.IO.Path.Combine(managed, "Assembly-CSharp.dll")));
            faults.AddRange(Inlining.Faults(OnlyPutTogether.Order, beforeTheGameRan, managed));
            faults.AddRange(Reassigned.Faults(harmony.GetPatchedMethods(), mod, dll));
            faults.AddRange(Placing.Faults(dll, managed));
            faults.AddRange(Keeping.Faults(managed));
            faults.AddRange(TwiceMoved.Faults(dll));
            faults.AddRange(Reused.Faults(dll, managed));
            faults.AddRange(Beside.Faults(dll));
            faults.AddRange(RunsOver.Faults(dll));
            faults.AddRange(ThrownAway.Faults(dll));
            faults.AddRange(Turning.Faults(mod, managed));
            faults.AddRange(GoingBack.Faults(mod, managed));
            faults.AddRange(Staying.Faults(dll, managed));
            faults.AddRange(ShownByCasts.Faults(dll, managed));
            faults.AddRange(Ended.Faults(mod, managed));
            faults.AddRange(MetOther.Faults(mod, managed));
            faults.AddRange(Gestures.Faults(managed));
            faults.AddRange(Paces.Faults(harmony.GetPatchedMethods(), managed));
            faults.AddRange(Begun.Faults(managed));
            faults.AddRange(Begun.Faults(managed));
            faults.AddRange(Unheard.Faults(dll, managed));
            faults.AddRange(LeavesFirst.Faults(dll, managed));
            faults.AddRange(Leaving.Faults(mod, managed));
            faults.AddRange(Disclosed.Faults(dll));
            faults.AddRange(LoadsNothing.Faults(Opened.Of(dll)));
            faults.AddRange(Reflected.Faults(dll, managed));
            faults.AddRange(Kinds.Faults(dll, managed));
            faults.AddRange(Results.Faults(harmony.GetPatchedMethods(), mod, dll));
            faults.AddRange(Skipped.Faults(harmony.GetPatchedMethods(), dll, managed, Builds.IsForTests(mod)));
            OwnWay(mod, queue, harmony, faults);
            var ofTheMod = Harmony.GetAllPatchedMethods().Where(method => method.Module.Assembly != typeof(Check).Assembly).ToList(); // without the samples of FindsFaults
            faults.AddRange(SetApart.Faults(dll));
            faults.AddRange(SaidNames.Faults(dll));
            faults.AddRange(SameNumber.Faults(dll));
            faults.AddRange(Direct.Unfit(ofTheMod));
            faults.AddRange(Direct.Faults(harmony, mod, dll, new HashSet<string>(OnlyPutTogether.Callers))); // last: the checks above are about the patches of the mod
            if (kept != null) faults.Add(kept);
            faults.AddRange(EndsAsBegun.Faults(mod)); // it runs the mod's code: after all that only reads it

            foreach (string fault in faults) Console.WriteLine("FAIL  " + fault);
            Console.WriteLine($"{parts} parts with patches, {ofTheMod.Count} methods patched, {faults.Count} faults. Not checked, they need the game: {string.Join(", ", NeedTheGame)}");
            return faults.Count == 0 ? 0 : 1;
        }

        // What a session may leave in the mod's memory, by name (test builds). A row whose field is gone hides the next one of that name.
        private static IEnumerable<string> Reasons(Assembly mod)
        {
            var type = mod.GetType("WolMultiplayer.AutoTest.SessionResidue");
            if (type == null) return new string[0];
            var there = new HashSet<string>(AccessTools.GetTypesFromAssembly(mod).SelectMany(one => one.GetFields(All).Select(field =>
                one.Name + "." + field.Name.Replace(">k__BackingField", "").Replace("<", ""))));
            var rows = (Dictionary<string, string>)Field(type, "Harmless").GetValue(null);
            // What a test's script does is not the session's: one that begins after the first look (roles) would be named as left behind.
            var scripts = there.Where(field => field.StartsWith("InputCapture._scripted", StringComparison.Ordinal)).ToList();
            return rows.Keys.Where(row => !there.Contains(row)).Select(row => $"SessionResidue.Harmless: there is no field {row}")
                .Concat(scripts.Where(field => !rows.ContainsKey(field)).Select(field => $"{field} belongs to the tests' script and has no row in SessionResidue.Harmless"))
                .Concat(scripts.Count > 0 ? new string[0] : new[] { "InputCapture has no field _scripted...: this check looks at nothing (tools/PatchCheck/Check.cs)" });
        }

        // The patches that may step in without a session, "Class.Method" or "Class.*" (test builds). A row for a method that is gone would excuse the next of that name.
        private static IEnumerable<string> WithoutASession(Assembly mod)
        {
            var type = mod.GetType("WolMultiplayer.AutoTest.AloneSheet");
            if (type == null) return new string[0];
            var types = AccessTools.GetTypesFromAssembly(mod);
            return ((Dictionary<string, string>)Field(type, "PatchesOnPurpose").GetValue(null)).Keys.Where(row =>
            {
                string[] part = row.Split('.');
                return !types.Any(one => one.Name == part[0] && (part[1] == "*" || one.GetMethods(All).Any(method => method.Name == part[1])));
            }).Select(row => $"AloneSheet.PatchesOnPurpose: there is no method {row}");
        }

        // One part is done in one frame, at 2 to 8 ms a method. One of 130 stopped the picture for a quarter of a second, and for a whole one on a busy
        // computer (versus-match-air 2026-12-28_07-50-33). A feature with more says them in parts: PatchParts instead of Patch.
        // Those with 14 to 19 are in parts too since hit-count 2026-12-28_08-58-41, where 16 took 532 ms on a computer at 100 %.
        private const int MostInOne = 13;

        // To read the code of many of the game's methods costs as much as to patch them: PoolUses read those of all bosses in Patch, which is one frame,
        // and the picture stood for 350 ms at every start (relics-floors-2 2026-12-28_19-31-52).
        private static IEnumerable<string> ReadsInOneFrame(string dll)
        {
            var mod = Opened.Of(dll);
            foreach (var type in mod.GetTypes())
                foreach (var method in type.Methods.Where(one => one.HasBody && (one.Name == "Patch" || one.Name.StartsWith("<Patch>"))))
                    if (method.Body.Instructions.Any(step => step.Operand is Mono.Cecil.MethodReference { Name: "GetOriginalInstructions" }))
                        yield return $"{type.FullName}.{method.Name} reads the code of the game's methods in one frame: use PatchParts, a few of them in each part";
        }

        // With no time to spend the queue does one part a call, as it would in a frame.
        private static void RunOneByOne(object queue, List<string> faults)
        {
            var left = queue.GetType().GetProperty("Left", All);
            var parts = (IEnumerable<KeyValuePair<string, Action>>)Field(queue.GetType(), "_parts").GetValue(queue);
            while ((int)left.GetValue(queue, null) > 0)
            {
                string name = parts.First().Key;
                OnlyPutTogether.Done = 0;
                Method(queue.GetType(), "Run").Invoke(queue, new object[] { 0.0 });
                if (OnlyPutTogether.Done > MostInOne) faults.Add($"{name} patches {OnlyPutTogether.Done} methods in one frame, more than {MostInOne}: use PatchParts");
            }
        }

        // Two parts of the mod are not patched with the others: what protects the save is as online play is chosen, and the recorder's as it starts.
        private static void OwnWay(Assembly mod, object queue, Harmony harmony, List<string> faults)
        {
            try
            {
                Method(mod.GetType("WolMultiplayer.SessionLoadout", true), "ApplyPatches").Invoke(null, null);
            }
            catch (Exception e)
            {
                faults.Add($"SessionLoadout, which online play needs: {Why(e)}{OnlyPutTogether.TakeCause()}");
            }
            var recorder = AccessTools.GetTypesFromAssembly(mod).Single(type => type.Name == "RecorderHooks");
            Method(recorder, "AddTo").Invoke(null, new[] { queue, harmony });
            RunOneByOne(queue, faults);
        }

        // As ModFeatures.DiscoverAndInit, without the Init of each feature. Whether each hook has the parameters it is called with: Hooked.cs.
        private static void BindFeatures(Assembly mod)
        {
            var features = mod.GetType("WolMultiplayer.ModFeatures", true);
            var marked = mod.GetType("WolMultiplayer.ModFeatureAttribute", true);
            var names = (IList)Field(features, "_names").GetValue(null);
            var bind = Method(features, "Bind");
            foreach (var type in AccessTools.GetTypesFromAssembly(mod))
            {
                if (!type.IsDefined(marked, false)) continue;
                names.Add(type.Name);
                bind.MakeGenericMethod(typeof(Action<Harmony>)).Invoke(null, new[] { type, "Patch", Field(features, "_patch").GetValue(null) });
                bind.MakeGenericMethod(typeof(Func<Harmony, IEnumerable<Action>>)).Invoke(null, new[] { type, "PatchParts", Field(features, "_patchParts").GetValue(null) });
            }
        }

        private static FieldInfo Field(Type type, string name) => type.GetField(name, All) ?? throw new MissingFieldException(type.Name, name);
        private static MethodInfo Method(Type type, string name) => type.GetMethod(name, All) ?? throw new MissingMethodException(type.Name, name);

        private static string Why(Exception e)
        {
            while (e.InnerException != null) e = e.InnerException;
            return $"{e.GetType().Name}: {e.Message}";
        }

        // ---- that it would notice ----

        private sealed class Sample
        {
            private int _sum;
            public void Add(int number) => _sum += number;
            public void Twice() => _sum *= 2;
            public void Twice(int times) => _sum *= 2 * times;
            public int Get() => _sum;
        }

        private static void Right(int number) { }
        private static void WrongName(int count) { }
        private static IEnumerable<CodeInstruction> NotThere(IEnumerable<CodeInstruction> code) => throw new InvalidOperationException("place not found");

        // null: it notices each of these. Else the one that it let pass.
        private static string? FindsFaults()
        {
            var harmony = new Harmony("PatchCheck.Sample");
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(Check), name);
            bool Applies(Action patch)
            {
                try { patch(); return true; }
                catch (Exception) { return false; }
            }
            var add = AccessTools.Method(typeof(Sample), "Add");
            if (!Applies(() => harmony.Patch(add, prefix: Own(nameof(Right))))) return "that a patch is right";
            // A method of its own for each: a patch that failed stays there and fails the next one.
            var twice = AccessTools.Method(typeof(Sample), "Twice", new[] { typeof(int) });
            if (Applies(() => harmony.Patch(twice, prefix: Own(nameof(WrongName))))) return "a parameter with another name";
            if (Applies(() => harmony.Patch(AccessTools.Method(typeof(Sample), "Get"), transpiler: Own(nameof(NotThere))))) return "a transpiler that fails";
            if (Applies(() => harmony.Patch(AccessTools.Method(typeof(Sample), "Twice"), prefix: Own(nameof(Right))))) return "a name that is there twice";
            if (Applies(() => harmony.Patch(AccessTools.Method(typeof(Sample), "Gone"), prefix: Own(nameof(Right))))) return "a method that is not there";
            if (Reassigned.Taken(typeof(Reassigned.Sample).GetMethod("Keeps", All)!, typeof(Reassigned.Sample).GetMethod("AsksBoth", All)!).Count != 2) return "an argument that the method changes";
            if (Results.Read(typeof(Results.Sample).Module.FullyQualifiedName, Results.Sample.Methods).Count != 2) return "a result that is easy to misread";
            if (LoadsNothing.Faults(Opened.Of(typeof(Check).Module.FullyQualifiedName)).Count != 2) return "a program that loads assemblies by itself, as this one does in two ways";
            if (Disclosed.Faults(typeof(Check).Module.FullyQualifiedName).Count() != 2) return "a DLL that does not say that it was written with AI";
            var rows = new Dictionary<string, string[]>();
            if (Relics.Compare(new[] { "A", "B" }, new[] { "B", "C" }).Count != 2) return "a new relic, and one that is gone";
            var pair = new[] { "A", "dash", "relics", "Dash", "words enough" };
            if (RelicKinds.Compare(new[] { "A dash" }, new[] { pair }, (id, kind) => id == "Dash" && kind == "dash").Count != 0) return "a relic and its kind of arcana";
            if (RelicKinds.Compare(new[] { "A dash", "A jump" }, new[] { pair }, (id, kind) => true).Count != 1) return "a relic for a kind that nobody plays";
            if (RelicKinds.Compare(new[] { "A dash" }, new[] { pair }, (id, kind) => false).Count != 1) return "an arcana of another kind";
            if (Relics.Compare(new[] { "A" }, new[] { "A" }).Count != 0) return "a list of relics that is right";
            if (Waiting.Compare(new[] { "note A._waits" }, rows, limit => 0, true).Count != 1) return "a wait without a limit";
            rows["note A._waits"] = new[] { "note", "A._waits", "A.GoneSec", "something that comes" };
            if (Waiting.Compare(rows.Keys, rows, limit => 0, true).Count != 1) return "a limit that is gone";
            if (Waiting.Compare(rows.Keys, rows, limit => 5, true).Count != 0) return "a wait with its limit";
            if (Waiting.Compare(new string[0], rows, limit => 5, false).Count != 1) return "a wait that is gone from a Release build";
            rows["note A._waits"] = new[] { "note", "A._waits", "-", "Debug only: words" };
            if (Waiting.Compare(new string[0], rows, limit => 0, true).Count != 1) return "a test's wait that is gone";
            if (Waiting.Compare(new string[0], rows, limit => 0, false).Count != 0) return "that a Release build needs no test's wait";
            if (Waiting.Compare(rows.Keys, rows, limit => 0, false).Count != 1) return "a test's wait in a Release build";
            var wait = new[] { "note", "A._waits", "A.GoneSec", "something that comes" };
            if (Waiting.NoAnswer(wait, test => true) == null) return "a wait that does not say what happens late";
            wait = new[] { "note", "A._waits", "A.GoneSec", "something that comes", "late=a; twice=b; never=c" };
            if (Waiting.NoAnswer(wait, test => true) == null) return "a limit without a test that plays late";
            wait = new[] { "note", "A._waits", "A.GoneSec", "something that comes", "late=a; twice=b; never=c", "XTests.Gone" };
            if (Waiting.NoAnswer(wait, test => false) == null) return "a test that is not there";
            if (Waiting.NoAnswer(wait, test => true) != null) return "a wait that says it all";
            if (Waiting.NoAnswer(new[] { "note", "A._waits", "-", "the host's word" }, test => true) == null) return "a wait for the host without an answer";
            if (Waiting.NoAnswer(new[] { "note", "A._waits", "-", "the next frame" }, test => true) != null) return "that the next frame needs no answer";
            var length = new List<string[]> { new[] { "trip", "A.Waits", "A.HoldSec", "own", "it hangs there", "it goes on", "words enough" } };
            if (Patient.Compare(new[] { "trip A.Waits" }, length, name => 0.25, true).Count != 0) return "a wait that is long enough";
            if (Patient.Compare(new[] { "trip A.Waits" }, length, name => 0.15, true).Count != 1) return "a wait that a stutter outlasts";
            if (Patient.Compare(new[] { "trip A.Waits", "length B.WaitSec" }, length, name => 0.25, true).Count != 1) return "a length that the list misses";
            if (Patient.Compare(new string[0], length, name => 0.25, true).Count != 1) return "a length that is gone";
            length[0][6] = "shorter: nothing hangs";
            if (Patient.Compare(new[] { "trip A.Waits" }, length, name => 0.15, true).Count != 0) return "a wait that is shorter for a reason";
            var silent = new List<string[]> { new[] { "trip", "A.Waits", "A.Tick", "it stands on" } };
            if (WhileSilent.Compare(new[] { "trip A.Waits" }, silent, name => true).Count != 0) return "a wait that lasts while the host is silent";
            if (WhileSilent.Compare(new[] { "trip A.Waits" }, silent, name => false).Count != 1) return "a wait that a silent host outlasts";
            if (WhileSilent.Compare(new[] { "trip A.Waits", "trip B.Waits" }, silent, name => true).Count != 1) return "a wait of which nobody says what a silent host does to it";
            if (WhileSilent.Compare(new string[0], silent, name => true).Count != 1) return "a wait on silent-host.tsv that is gone";
            var blows = new List<string[]> { new[] { "A.MayEnd", "off", "HostsWord.StopBlow" } };
            if (WaitingBlows.Compare(new[] { "A.MayEnd" }, blows, true).Count != 0) return "a thing that waits with its blow off";
            if (WaitingBlows.Compare(new[] { "A.MayEnd", "B.MayEnd" }, blows, true).Count != 1) return "a thing that waits, and nobody says what its blow does";
            if (WaitingBlows.Compare(new string[0], blows, true).Count != 1) return "a thing that waits no more";
            if (WaitingBlows.Compare(new[] { "A.MayEnd" }, blows, true, name => false).Count != 1) return "a blow that is said to be off and is not";
            blows[0][1] = "on";
            if (WaitingBlows.Compare(new[] { "A.MayEnd" }, blows, true).Count != 1) return "a blow that is simply left on";
            if (!Searching.TellsALoop()) return "a search that is reached from a loop, and only that";
            if (!Searching.TellsWhoLooksForAJoiner()) return "a search of its own as somebody joins, and only that";
            var clock = new List<string[]> { new[] { "trip", "A.Waits", "game", "the host's is slow too" } };
            var reads = new Dictionary<string, HashSet<string>> { ["A"] = new HashSet<string> { "game" } };
            if (WaitClocks.Compare(new[] { "trip A.Waits" }, clock, reads).Count != 0) return "a wait whose clock is the one in the list";
            if (WaitClocks.Compare(new[] { "trip A.Waits", "trip B.Waits" }, clock, reads).Count != 1) return "a wait without a word on its clock";
            if (WaitClocks.Compare(new string[0], clock, reads).Count != 1) return "a clock of a wait that is gone";
            clock[0][3] = "comes with NEXT: the host's is slow too";
            if (WaitClocks.Compare(new string[0], clock, reads).Count != 0) return "a clock of a wait that a waiting package brings";
            if (WaitClocks.Compare(new[] { "trip A.Waits" }, clock, reads).Count != 0) return "a clock of a wait that a package has brought";
            clock[0][2] = "real";
            if (WaitClocks.Compare(new[] { "trip A.Waits" }, clock, reads).Count != 1) return "a wait that goes by the other clock";
            clock[0][3] = "";
            if (WaitClocks.Compare(new[] { "trip A.Waits" }, clock, reads).Count != 1) return "a clock without its reason";
            clock[0][3] = "comes with NEXT: ";
            if (WaitClocks.Compare(new[] { "trip A.Waits" }, clock, reads).Count != 1) return "a clock with a package and no reason";
            var still = new List<string[]> { new[] { "length", "A.WaitSec", "real", "why it is so" } };
            var pays = new HashSet<string> { "B" };
            if (WaitClocks.Standstills(still, wait => 0.3, pays).Count != 1) return "a short wait that a standstill uses up";
            if (WaitClocks.Standstills(still, wait => 0.6, pays).Count != 0) return "a wait that outlasts a standstill";
            still[0] = new[] { "length", "A.WaitSec", "real", "why it is so", "paid back" };
            if (WaitClocks.Standstills(still, wait => 0.3, pays).Count != 1) return "a wait that is paid back only by its row";
            pays.Add("A");
            if (WaitClocks.Standstills(still, wait => 0.3, pays).Count != 0) return "a wait that is paid back";
            if (WaitClocks.Forgotten(new[] { "A.MissedSec" }, new List<string[]>(), true).Count != 1) return "a short time that nobody has called a wait or not";
            if (WaitClocks.Forgotten(new[] { "A.MissedSec" }, new List<string[]> { new[] { "A.MissedSec", "no wait: a step" } }, true).Count != 0) return "a short time that is no wait";
            var asked = new Dictionary<string, string> { ["UseA"] = "gone" };
            var refusal = new List<string[]> { new[] { "UseA", "gone", "the press is kept" } };
            if (Refusals.Compare(asked, refusal).Count != 0) return "an arcana whose condition is in the list";
            if (Refusals.Compare(asked, new List<string[]>()).Count != 1) return "a condition that nobody has looked at";
            if (Refusals.Compare(new Dictionary<string, string>(), refusal).Count != 1) return "a condition that is gone";
            asked["UseA"] = "gone, health";
            if (Refusals.Compare(asked, refusal).Count != 1) return "an arcana that asks for something else than its row says";
            refusal[0] = new[] { "UseA", "gone, health", "" };
            if (Refusals.Compare(asked, refusal).Count != 1) return "a condition without an answer";
            var two = new List<string[]> { new[] { "Relic", "shelf", "a-scenario/step", "none: cannot matter" } };
            if (Shared.Compare(new[] { "Relic" }, two, name => true).Count != 0) return "a relic with both answers";
            if (Shared.Compare(new[] { "Relic" }, two, name => false).Count != 1) return "a step of a scenario that is not there";
            if (Shared.Compare(new[] { "Relic", "Other" }, two, name => true).Count != 1) return "a relic that the list misses";
            if (Shared.Compare(new string[0], two, name => true).Count != 1) return "a relic that acts on nothing shared";
            two[0][3] = "";
            if (Shared.Compare(new[] { "Relic" }, two, name => true).Count != 1) return "an empty answer";
            return null;
        }

        // Harmony puts the patched method together, and that is all.
        private sealed class OnlyPutTogether : MethodPatcher
        {
            private static readonly MethodInfo Manipulate = typeof(HarmonyManipulator).GetMethods(All).First(m => m.Name == "Manipulate" && m.GetParameters().Length == 3);

            internal static int Done; // methods put together
            internal static readonly List<MethodBase> Order = new List<MethodBase>(); // as the game compiles them anew, one after another

            internal static readonly HashSet<string> Callers = new HashSet<string>(); // Class.Method of all that was on the way to a patch

            private static string _cause = ""; // the mod's log names only what Harmony makes of it

            internal static string TakeCause()
            {
                string cause = _cause;
                _cause = "";
                return cause;
            }

            public OnlyPutTogether(MethodBase original) : base(original) { }

            public override DynamicMethodDefinition? PrepareOriginal() => null;
            public override DynamicMethodDefinition CopyOriginal() => new DynamicMethodDefinition(Original);

            public override MethodBase DetourTo(MethodBase replacement)
            {
                Done++;
                Order.Add(Original);
                foreach (var frame in new System.Diagnostics.StackTrace(false).GetFrames() ?? new System.Diagnostics.StackFrame[0])
                    if (frame.GetMethod() is { DeclaringType: { } type } caller) Callers.Add(Lookups.Outermost(type) + "." + caller.Name);
                using (var copy = CopyOriginal())
                    try
                    {
                        Manipulate.Invoke(null, new object[] { Original, PatchManager.GetPatchInfo(Original), new ILContext(copy.Definition) });
                    }
                    catch (Exception e)
                    {
                        _cause = $" ({Original.DeclaringType?.Name}.{Original.Name}: {Why(e)})";
                        throw;
                    }
                return Original;
            }
        }
    }
}
