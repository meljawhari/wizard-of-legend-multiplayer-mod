using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;
using Message = WolMultiplayer.Network.StandingThingsMessage;

namespace WolMultiplayer
{
    // Whoever joins a run, or comes back, never saw the casts before. What those had left stood on the host's screen alone: the seven swords around a friend
    // (10 s), a ward (8 s), a trap. So once the guest has taken over the run, the host looks for everything of the kind and says how it is right now.
    // No list of them: a thing counts if it strikes, belongs to a wizard or an enemy, and one of its clocks runs for a while yet. Its fields are read and set
    // by reflection, so a new kind comes along by itself. tools/PatchCheck/Standing.cs says which kinds cannot be told, each with its reason.
    // One keeps its clock in its states: the clone of a dash waits a second between its dashes, up to three times.
    // What is over already and only lies there until the game takes it away is not told, and does not count as there on the guest either (EndSigns.cs).
    // Not here: who has a number or a summoner (enemies, minions, turrets, seekers: EnemyStateSync, WizardHelpers), and shots in flight, gone in a moment.
    [ModFeature]
    internal static class StandingThings
    {
        private const float Least = 1.5f;     // s; less is over before the guest has looked around
        private const float CloneRound = 1.5f; // s; a dash of the clone, its slide and its wait
        private const float StillSpeed = 0.5f; // a shot that is no faster stands, or goes around its wizard
        private const float MostWhole = 1 << 24; // a float carries no more digits of a whole number
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // What of a kind can be told. The same game on both sides, so the same order of fields.
        private sealed class Recipe
        {
            internal readonly List<FieldInfo> Plain = new List<FieldInfo>(), Texts = new List<FieldInfo>(), Clocks = new List<FieldInfo>(),
                Parts = new List<FieldInfo>(), Strikes = new List<FieldInfo>();
            internal FieldInfo? Way, Health; // its Movement and its own Health
            internal PropertyInfo? Prefab;
            internal readonly List<KeyValuePair<FieldInfo, bool>> Ends = new List<KeyValuePair<FieldInfo, bool>>(); // it is over while one of these has this value
            internal FieldInfo? States; // its FSM: over in "Dead"
            internal FieldInfo? Waits; // its FSM: it has no clock of its own but that of its state Idle

            internal FieldInfo ClockAt(int index, object thing, out object of)
            {
                of = Waits == null ? thing : ((FSM)Waits.GetValue(thing)).GetState("Idle");
                return Clocks[index];
            }
        }

        private static readonly Dictionary<Type, Recipe?> _recipes = new Dictionary<Type, Recipe?>();
        private static readonly AccessTools.FieldRef<ChaosClone, int> CloneDashes = AccessTools.FieldRefAccess<ChaosClone, int>("dashCounter");
        private static readonly int MostDashes = (int)AccessTools.Field(typeof(ChaosClone), "maxDashCount").GetValue(null);
        private static readonly FieldInfo FirstSlide = AccessTools.Field(typeof(ChaosClone.CloneSlideState), "firstSlide");
        private static readonly MethodInfo DashWithWizard = AccessTools.DeclaredMethod(typeof(ChaosClone), "SetEventHandlers");
        private static readonly List<FieldInfo> WayFields = PlainOf(typeof(Movement));

        private static void Init(BepInEx.Configuration.ConfigFile cfg)
        {
            NetManager.Handle(MsgType.StandingThings, Hear);
            Pump.Add(492, "standing things", GoOn);
        }

        private static void OnSceneLoaded(string scene) => _begun.Clear();

        private static void OnSessionEnd() => _begun.Clear();

        private static IEnumerable<FieldInfo> FieldsOf(Type type)
        {
            for (var t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
                foreach (var field in t.GetFields(Own).OrderBy(f => f.Name, StringComparer.Ordinal))
                    if (!field.IsInitOnly) yield return field;
        }

        private static bool IsClock(FieldInfo field) => field.FieldType == typeof(ChaosQuickStopwatch)
            || (field.FieldType == typeof(int) && field.Name.EndsWith("topwatchID", StringComparison.Ordinal));

        private static bool IsPlain(FieldInfo field) => !IsClock(field) && !field.Name.EndsWith("ObjID", StringComparison.Ordinal)
            && (field.FieldType == typeof(float) || field.FieldType == typeof(int) || field.FieldType == typeof(bool) || field.FieldType == typeof(Vector2)
                || field.FieldType == typeof(Vector3) || (field.FieldType.IsEnum && Enum.GetUnderlyingType(field.FieldType) == typeof(int)));

        private static List<FieldInfo> PlainOf(Type type) => FieldsOf(type).Where(IsPlain).ToList();

        /// <summary>Null: nothing of this kind is told.</summary>
        private static Recipe? RecipeOf(Type type)
        {
            if (_recipes.TryGetValue(type, out var known)) return known;
            Recipe? recipe = null;
            if (!typeof(Entity).IsAssignableFrom(type) && type.Assembly == typeof(Player).Assembly)
            {
                recipe = new Recipe();
                foreach (var field in FieldsOf(type))
                {
                    var of = field.FieldType;
                    if (of == typeof(bool) && EndSigns.OverAt(field.DeclaringType!.Name, field.Name) is bool over) recipe.Ends.Add(new KeyValuePair<FieldInfo, bool>(field, over));
                    if (of == typeof(FSM)) recipe.States = recipe.States ?? field;
                    if (IsClock(field)) recipe.Clocks.Add(field);
                    else if (IsPlain(field)) recipe.Plain.Add(field);
                    else if (of == typeof(string)) recipe.Texts.Add(field);
                    else if (of == typeof(Attack)) recipe.Strikes.Add(field);
                    else if (of == typeof(Movement)) recipe.Way = recipe.Way ?? field;
                    else if (of == typeof(GameObject) || of == typeof(Transform) || of == typeof(Health) || typeof(Entity).IsAssignableFrom(of)) recipe.Parts.Add(field);
                    if (of == typeof(Health)) recipe.Health = recipe.Health ?? field;
                }
                recipe.Prefab = type.GetProperty("Prefab", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy);
                if (recipe.Prefab != null && recipe.Prefab.PropertyType != typeof(GameObject)) recipe.Prefab = null;
                bool strikes = recipe.Strikes.Count > 0 || recipe.Texts.Any(f => f.Name.StartsWith("skillCat", StringComparison.Ordinal));
                if (type == typeof(ChaosClone))
                {
                    recipe.Waits = AccessTools.Field(type, "fsm");
                    recipe.Clocks.Add(AccessTools.Field(typeof(ChaosClone.CloneIdleState), "delayStopwatchID"));
                }
                if (!strikes || recipe.Clocks.Count == 0) recipe = null;
            }
            _recipes[type] = recipe;
            return recipe;
        }

        // ---- clocks ----

        internal static readonly AccessTools.FieldRef<float> Now = AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(ChaosStopwatch), "currentTime"));

        internal static int IdOf(FieldInfo field, object of) =>
            field.FieldType == typeof(int) ? (int)field.GetValue(of) : (field.GetValue(of) as ChaosQuickStopwatch)?.ID ?? 0;

        private static ChaosTimeValues? Entry(int id) => id != 0 && ChaosStopwatch.entries.TryGetValue(id, out var entry) ? entry : null;

        private static Message.Clock Read(FieldInfo field, object of)
        {
            var clock = new Message.Clock { Whole = (field.GetValue(of) as ChaosQuickStopwatch)?.Delay ?? 0f };
            if (float.IsNaN(clock.Whole) || float.IsInfinity(clock.Whole)) clock.Whole = 0f;
            var entry = Entry(IdOf(field, of));
            if (entry == null || (entry.useInterval && entry.intervalsRemaining <= 0)) return clock;
            clock.Left = Mathf.Clamp(entry.paused ? entry.pauseTime : entry.endTime - Now(), 0f, 3600f);
            if (!entry.useInterval) return clock;
            clock.Rounds = WireFit.Byte("rounds of a clock", entry.intervalsRemaining - 1);
            clock.Round = Mathf.Clamp(entry.intervalTime, 0f, 3600f);
            return clock;
        }

        private static void Set(FieldInfo field, object of, Message.Clock clock)
        {
            int id = IdOf(field, of);
            if (clock.Left <= 0f)
            {
                if (Entry(id) != null) ChaosStopwatch.Stop(id);
                return;
            }
            if (Entry(id) == null)
            {
                if (field.GetValue(of) is ChaosQuickStopwatch quick)
                {
                    quick.IsRunning = true;
                    id = quick.ID;
                }
                else if (field.FieldType == typeof(int))
                    field.SetValue(of, id = ChaosStopwatch.Begin(clock.Left, clock.Round > 0f, clock.Round, clock.Rounds + 1, 0));
            }
            var entry = Entry(id);
            if (entry == null) return;
            entry.endTime = Now() + clock.Left;
            if (!entry.useInterval) return;
            entry.intervalTime = clock.Round;
            entry.intervalsRemaining = clock.Rounds + 1;
        }

        // ---- whose it is ----

        private static ushort NumberOf(Entity? entity)
        {
            if (entity == null) return ushort.MaxValue;
            if (entity is Player wizard) return wizard.playerID < NetManager.MaxSlots ? (ushort)(Message.Wizards + wizard.playerID) : ushort.MaxValue;
            var id = entity.GetComponent<EnemyNetId>();
            return id != null && id.Id >= 0 && id.Id < Message.Wizards ? (ushort)id.Id : ushort.MaxValue;
        }

        private static Entity? EntityOf(ushort number)
        {
            if (number < Message.Wizards) return EnemyStateSync.EntityOf(number);
            int slot = number - Message.Wizards;
            var wizards = GameController.playerScripts;
            return wizards != null && slot < wizards.Length ? wizards[slot] : null;
        }

        private const byte Body = 1, HurtBox = 2, AttackOrigin = 3;

        private static Message.Part PartOf(object? value)
        {
            Entity? entity = null;
            byte what = Body;
            if (value is Entity direct) entity = direct;
            else if (value is Health health) entity = health != null ? health.GetComponent<Entity>() : null;
            else if (value is GameObject body) entity = body != null ? body.GetComponent<Entity>() : null;
            else if (value is Transform place && place != null)
            {
                entity = place.GetComponentInParent<Entity>();
                if (entity == null || place == entity.transform) { }
                else if (place == entity.hurtBoxTransform) what = HurtBox;
                else if (entity is Player wizard && place == wizard.attackOriginTrans) what = AttackOrigin;
                else entity = null;
            }
            ushort who = NumberOf(entity);
            return who == ushort.MaxValue ? new Message.Part() : new Message.Part { Who = who, What = what };
        }

        private static object? Find(Message.Part part, Type wanted)
        {
            if (part.What == 0) return null;
            var entity = EntityOf(part.Who);
            if (entity == null) return null;
            if (wanted == typeof(GameObject)) return entity.gameObject;
            if (wanted == typeof(Health)) return entity.health;
            if (wanted == typeof(Transform))
                return part.What == HurtBox ? entity.hurtBoxTransform : part.What == AttackOrigin ? (entity as Player)?.attackOriginTrans : entity.transform;
            return wanted.IsInstanceOfType(entity) ? entity : null;
        }

        private static string CategoryOf(Recipe recipe, object thing)
        {
            foreach (var field in recipe.Strikes)
                if (field.GetValue(thing) is Attack attack && attack != null && !string.IsNullOrEmpty(attack.atkInfo?.skillCategory)) return attack.atkInfo!.skillCategory;
            foreach (var field in recipe.Texts)
                if (field.Name.StartsWith("skillCat", StringComparison.Ordinal) && field.GetValue(thing) is string text && text != "") return text;
            return "";
        }

        private static ushort OwnerOf(Recipe recipe, MonoBehaviour thing)
        {
            int slot = WizardCategory.SlotOf(CategoryOf(recipe, thing), NetManager.MaxSlots);
            if (slot >= 0) return (ushort)(Message.Wizards + slot);
            foreach (var field in recipe.Strikes)
                if (field.GetValue(thing) is Attack attack && attack != null && attack.atkInfo?.entity != null)
                {
                    ushort who = NumberOf(attack.atkInfo.entity);
                    if (who != ushort.MaxValue) return who;
                }
            foreach (var field in recipe.Parts)
            {
                var part = PartOf(field.GetValue(thing));
                if (part.What != 0) return part.Who;
            }
            return ushort.MaxValue;
        }

        private static bool Stands(MonoBehaviour thing) =>
            !(thing is Projectile shot) || shot.rigidbody2D == null || shot.rigidbody2D.velocity.magnitude < StillSpeed;

        private static Message.Clock ClockOf(Recipe recipe, int index, object thing) => Read(recipe.ClockAt(index, thing, out object of), of);

        private static float LastsFor(Recipe recipe, object thing)
        {
            // Before its Start it has no states yet: made in this very frame, and it goes on without being told.
            if (recipe.Waits != null && (!(recipe.Waits.GetValue(thing) is FSM fsm) || fsm.currentStateName == "Dead")) return 0f;
            float longest = 0f;
            for (int i = 0; i < recipe.Clocks.Count; i++) longest = Mathf.Max(longest, Message.Lasts(ClockOf(recipe, i, thing)));
            return thing is ChaosClone clone ? longest + (CloneDashes(clone) < MostDashes ? CloneRound : 0f) : longest; // at least one more dash and wait
        }

        /// <summary>It lies there until the game takes it away. A copy would begin with the same sign, and nothing would ever end it.</summary>
        internal static bool IsOver(MonoBehaviour thing)
        {
            var recipe = RecipeOf(thing.GetType());
            if (recipe == null) return false;
            foreach (var end in recipe.Ends)
                if ((bool)end.Key.GetValue(thing) == end.Value && (end.Value || LastsFor(recipe, thing) > 0f)) return true; // without a clock: it has not begun yet
            return recipe.States?.GetValue(thing) is FSM states && states.currentState != null && states.currentStateName == "Dead";
        }

        /// <summary>Things of this kind can have clocks that ClocksOf tells of.</summary>
        internal static bool HasClocks(Type kind) => RecipeOf(kind) != null;

        /// <summary>The clocks of this thing, if it strikes, stays where it is or around its wizard, and is somebody's. Else none.</summary>
        internal static IEnumerable<int> ClocksOf(MonoBehaviour thing)
        {
            var recipe = RecipeOf(thing.GetType());
            if (recipe == null || recipe.Waits != null && !(recipe.Waits.GetValue(thing) is FSM)) yield break;
            // One that flies on would fly further than the host's if it lived longer here.
            bool circles = recipe.Way?.GetValue(thing) is Movement way && way.orbit || thing is WhirlingAxe || thing is AquaDragon || thing is VortexOrbital orbital && LastingThings.Circles(orbital);
            var body = thing.GetComponent<Rigidbody2D>();
            if (!circles && (!Stands(thing) || body != null && body.velocity.magnitude >= StillSpeed) || OwnerOf(recipe, thing) == ushort.MaxValue) yield break;
            for (int i = 0; i < recipe.Clocks.Count; i++)
            {
                var field = recipe.ClockAt(i, thing, out object of);
                yield return IdOf(field, of);
            }
        }

        // The oldest first: numbers of things made in play go down.
        private static List<MonoBehaviour> All() => SceneLook.All<MonoBehaviour>()
            .Where(it => RecipeOf(it.GetType()) != null && !IsOver(it)).OrderByDescending(it => it.GetInstanceID()).ToList();

        // ---- the host ----

        /// <summary>Host: this guest has taken over the run just now.</summary>
        internal static void Tell(int slot)
        {
            Message message;
            try { message = Collect(); }
            catch (Exception e) // who joins still has to get everything else
            {
                Plugin.Log.LogError($"[Run] What stands was not told: {e}");
                return;
            }
            if (message.Things.Count + message.Relics.Count == 0) return;
            NetManager.SendToSlot(slot, MsgType.StandingThings, message.Serialize());
            Plugin.Log.LogInfo($"[Run] Told slot {slot} what stands: {Describe(message)}");
        }

        internal static Message Collect()
        {
            var message = new Message();
            foreach (var thing in All())
            {
                var recipe = RecipeOf(thing.GetType())!;
                if (LastsFor(recipe, thing) < Least || !Stands(thing)) continue;
                ushort whose = OwnerOf(recipe, thing);
                if (whose == ushort.MaxValue) continue; // the floor's own, which comes with the floor
                if (message.Things.Count >= Message.Most)
                {
                    Plugin.Log.LogWarning($"[Run] More than {Message.Most} things stand: the others are not told");
                    break;
                }
                message.Things.Add(Describe(recipe, thing, whose));
            }
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null)
                    foreach (var relic in TimedRelics.Of(wizard))
                        if (Math.Max(relic.Left, relic.Second) >= Least && message.Relics.Count < Message.MostRelics) message.Relics.Add(relic);
            return message;
        }

        private static Message.Thing Describe(Recipe recipe, MonoBehaviour thing, ushort whose)
        {
            var place = thing.transform;
            var told = new Message.Thing
            {
                Kind = thing.GetType().Name, Prefab = Short(thing.gameObject.name.Replace("(Clone)", "")), Whose = whose,
                X = place.position.x, Y = place.position.y, Angle = place.eulerAngles.z, Scale = place.localScale.x
            };
            if (EntityOf(whose) is Player wizard)
            {
                told.Held = HeldBy(wizard, thing, out told.Arcana);
                told.Summon = wizard.playerSummonsList.Contains(thing.gameObject);
            }
            foreach (var field in recipe.Plain) Add(told.Numbers, field.GetValue(thing));
            if (recipe.Way?.GetValue(thing) is Movement way && way != null)
                foreach (var field in WayFields) Add(told.Numbers, field.GetValue(way));
            told.Numbers.Add(OwnHealth(recipe, thing) is Health health ? health.CurrentHealthValue : float.NaN);
            foreach (var field in recipe.Texts) told.Texts.Add(Short(field.GetValue(thing) as string));
            for (int i = 0; i < recipe.Clocks.Count; i++) told.Clocks.Add(ClockOf(recipe, i, thing));
            foreach (var field in recipe.Parts) told.Parts.Add(PartOf(field.GetValue(thing)));
            foreach (var field in recipe.Strikes)
            {
                var info = (field.GetValue(thing) as Attack)?.atkInfo;
                told.Strikes.Add(new Message.Strike
                {
                    Category = Short(info?.skillCategory), Id = Short(info?.skillID), Level = WireFit.Byte("level of an attack", info?.skillLevel ?? 0), Signature = info != null && info.isUltimate
                });
            }
            if (told.Arcana == "") told.Arcana = told.Strikes.Select(s => s.Id).FirstOrDefault(id => id != "") ?? "";
            return told;
        }

        private static string Short(string? text) => text == null || System.Text.Encoding.UTF8.GetByteCount(text) > Message.MostOfName ? "" : text;

        // Its own, not that of the wizard it is around.
        private static Health? OwnHealth(Recipe recipe, MonoBehaviour thing) =>
            recipe.Health?.GetValue(thing) is Health health && health != null && health.transform.IsChildOf(thing.transform) && health.healthStat != null ? health : null;

        // The arcana looks for it there: the next swing sends off the sword in that place.
        private static string HeldBy(Player wizard, MonoBehaviour thing, out string arcana)
        {
            foreach (var state in wizard.assignedSkills)
                if (state != null)
                    for (var type = state.GetType(); type != null && type != typeof(Player.SkillState); type = type.BaseType)
                        foreach (var field in type.GetFields(Own))
                        {
                            string held = "";
                            if (field.FieldType.IsInstanceOfType(thing) && ReferenceEquals(field.GetValue(state), thing)) held = field.Name;
                            else if (typeof(IList).IsAssignableFrom(field.FieldType) && field.GetValue(state) is IList all && all.IndexOf(thing) is int at && at >= 0) held = field.Name + "#" + at;
                            if (held == "") continue;
                            arcana = state.skillID;
                            // More than one place: an array says more than "the last one that was made".
                            if (held.Contains("#")) return held;
                            foreach (var other in type.GetFields(Own))
                                if (typeof(IList).IsAssignableFrom(other.FieldType) && other.GetValue(state) is IList row && row.IndexOf(thing) is int index && index >= 0) return other.Name + "#" + index;
                            return held;
                        }
            arcana = "";
            return "";
        }

        private static void Add(List<float> numbers, object value)
        {
            if (value is Vector2 flat)
            {
                numbers.Add(flat.x);
                numbers.Add(flat.y);
            }
            else if (value is Vector3 deep)
            {
                numbers.Add(deep.x);
                numbers.Add(deep.y);
                numbers.Add(deep.z);
            }
            else if (value is bool flag) numbers.Add(flag ? 1f : 0f);
            else if (value is float number) numbers.Add(number);
            else
            {
                int whole = Convert.ToInt32(value);
                numbers.Add(whole > -MostWhole && whole < MostWhole ? whole : float.NaN);
            }
        }

        // ---- the guest ----

        private struct Begun
        {
            internal MonoBehaviour It;
            internal Message.Thing As;
            internal int Frame;
            internal float At; // the game's clocks
        }

        private static readonly List<Begun> _begun = new List<Begun>();

        private static void Hear(int from, byte[] data)
        {
            if (NetManager.IsHost) return;
            var message = Message.Deserialize(data, NetManager.MaxSlots);
            Plugin.Log.LogInfo($"[Run] What stands on the host: {Describe(message)}; made here: {Make(message)}");
        }

        /// <summary>Guest: makes what is missing here. Returns how many.</summary>
        internal static int Make(Message message)
        {
            var here = All().GroupBy(it => Key(it.GetType().Name, OwnerOf(RecipeOf(it.GetType())!, it))).ToDictionary(g => g.Key, g => g.Count());
            int made = 0;
            foreach (var kind in message.Things.GroupBy(t => Key(t.Kind, t.Whose)))
            {
                here.TryGetValue(kind.Key, out int count);
                foreach (var thing in kind.Take(Message.Missing(kind.Count(), count)))
                    try
                    {
                        if (Make(thing)) made++;
                    }
                    catch (Exception e) // the others all the same
                    {
                        Plugin.Log.LogError($"[Run] {ThrottledLog.Printable(thing.Kind, 40)} not made: {e}");
                    }
            }
            foreach (var relic in message.Relics)
                if (EntityOf((ushort)(Message.Wizards + relic.Wizard)) is Player wizard && TimedRelics.GoOn(wizard, relic)) made++;
            return made;
        }

        private static string Key(string kind, ushort whose) => kind + "/" + whose;

        private static bool Make(Message.Thing told)
        {
            var type = typeof(Player).Assembly.GetType(told.Kind);
            var recipe = type != null && typeof(MonoBehaviour).IsAssignableFrom(type) ? RecipeOf(type) : null;
            var owner = EntityOf(told.Whose);
            var arcana = (owner as Player)?.assignedSkills?.FirstOrDefault(a => a != null && a.skillID == told.Arcana);
            var prefab = recipe == null || owner == null ? null : recipe.Prefab?.GetValue(null, null) as GameObject ?? PrefabOf(arcana, told.Prefab);
            if (prefab == null)
            {
                Plugin.Log.LogWarning($"[Run] {ThrottledLog.Printable(told.Kind, 40)} of {told.Whose:X} not made: {(owner == null ? "nobody there" : "no such thing")}");
                return false;
            }
            var place = new Vector3(told.X, told.Y, 0f);
            var turned = Quaternion.Euler(0f, 0f, told.Angle);
            var body = typeof(Projectile).IsAssignableFrom(type)
                ? Projectile.CreateProjectile(owner, prefab, place, turned, null).gameObject
                : (GameObject)UnityEngine.Object.Instantiate(prefab, place, turned);
            var it = (body.GetComponent(type) ?? body.GetComponentInChildren(type)) as MonoBehaviour;
            if (it == null)
            {
                UnityEngine.Object.Destroy(body);
                return false;
            }
            body.name = told.Prefab + "(Clone)";
            // What a boss makes goes with him when he falls, for it hangs under his things (BossSkillState.ChaosInst). Two that he throws do not.
            if (owner is Boss boss && boss.bossObjects != null && !(it is ChaosEraser) && !(it is ChaosSwordProjectile)) body.transform.SetParent(boss.bossObjects, true);
            it.transform.localScale = new Vector3(told.Scale, told.Scale, it.transform.localScale.z);
            try { Dress(recipe!, it, told); }
            catch
            {
                UnityEngine.Object.Destroy(body);
                throw;
            }
            if (it is ChaosClone clone) DashWithWizard.Invoke(clone, new object[] { true }); // as its Initialize: it dashes with its wizard
            if (arcana != null) Hold(arcana, told.Held, it);
            if (told.Summon && owner is Player wizard) wizard.playerSummonsList.Add(it.gameObject); // no aim of its own arcana, and gone with a new round
            _begun.Add(new Begun { It = it, As = told, Frame = Time.frameCount, At = Now() });
            return true;
        }

        // Wards and walls: only their arcana knows what to make them of. A ward's name has that of its wizard behind.
        private static GameObject? PrefabOf(Player.SkillState? arcana, string name)
        {
            if (arcana == null) return null;
            GameObject? best = null;
            for (var type = arcana.GetType(); type != null && type != typeof(Player.SkillState); type = type.BaseType)
                foreach (var field in type.GetFields(Own | BindingFlags.Static))
                {
                    object? value = typeof(GameObject) == field.FieldType || typeof(MonoBehaviour).IsAssignableFrom(field.FieldType) ? field.GetValue(arcana) : null;
                    var one = value as GameObject ?? (value is MonoBehaviour script && script != null ? script.gameObject : null);
                    if (one != null && !one.name.Contains("(Clone)") && !one.scene.IsValid() && name.StartsWith(one.name, StringComparison.Ordinal)
                        && (best == null || one.name.Length > best.name.Length)) best = one;
                }
            return best;
        }

        private static void Hold(Player.SkillState arcana, string held, MonoBehaviour thing)
        {
            string[] words = held.Split('#');
            if (words[0] == "") return;
            var field = AccessTools.Field(arcana.GetType(), words[0]);
            if (field == null) return;
            if (words.Length == 1)
            {
                if (field.FieldType.IsInstanceOfType(thing)) field.SetValue(arcana, thing);
            }
            else if (field.GetValue(arcana) is Array row)
            {
                if (int.TryParse(words[1], out int at) && at >= 0 && at < row.Length && row.GetType().GetElementType()!.IsInstanceOfType(thing)) row.SetValue(thing, at);
            }
            else if (field.GetValue(arcana) is IList list && !list.IsFixedSize) list.Add(thing);
        }

        // Once before its Start, which takes its size and time from these fields, and once after, which has begun everything anew.
        private static void Dress(Recipe recipe, MonoBehaviour it, Message.Thing told)
        {
            int at = 0;
            var way = recipe.Way?.GetValue(it) as Movement;
            int wanted = Width(recipe.Plain) + 1;
            bool hasWay = told.Numbers.Count == wanted + Width(WayFields);
            if ((!hasWay && told.Numbers.Count != wanted) || told.Texts.Count != recipe.Texts.Count || told.Parts.Count != recipe.Parts.Count
                || told.Clocks.Count != recipe.Clocks.Count || told.Strikes.Count != recipe.Strikes.Count)
                throw new System.IO.InvalidDataException($"a {told.Kind} that is another one here");
            foreach (var field in recipe.Plain) Take(field, it, told.Numbers, ref at);
            if (hasWay)
                foreach (var field in WayFields)
                    if (way != null) Take(field, way, told.Numbers, ref at);
            for (int i = 0; i < recipe.Texts.Count; i++)
                if (told.Texts[i] != "") recipe.Texts[i].SetValue(it, told.Texts[i]);
            for (int i = 0; i < recipe.Parts.Count; i++)
                if (Find(told.Parts[i], recipe.Parts[i].FieldType) is UnityEngine.Object part && part != null) recipe.Parts[i].SetValue(it, part);
            for (int i = 0; i < recipe.Strikes.Count; i++)
                if (told.Strikes[i].Id != "" && recipe.Strikes[i].GetValue(it) is Attack attack && attack != null)
                    attack.SetAttackInfo(told.Strikes[i].Category, told.Strikes[i].Id, told.Strikes[i].Level, told.Strikes[i].Signature);
            for (int i = 0; i < recipe.Clocks.Count; i++)
                if (recipe.Waits == null && told.Clocks[i].Whole > 0f && recipe.Clocks[i].GetValue(it) is ChaosQuickStopwatch quick) quick.SetDelay(told.Clocks[i].Whole, false, false);
        }

        private static int Width(List<FieldInfo> fields) =>
            fields.Sum(f => f.FieldType == typeof(Vector2) ? 2 : f.FieldType == typeof(Vector3) ? 3 : 1);

        private static void Take(FieldInfo field, object on, List<float> numbers, ref int at)
        {
            var type = field.FieldType;
            int width = type == typeof(Vector2) ? 2 : type == typeof(Vector3) ? 3 : 1;
            float x = numbers[at], y = width > 1 ? numbers[at + 1] : 0f, z = width > 2 ? numbers[at + 2] : 0f;
            at += width;
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) return;
            field.SetValue(on, type == typeof(Vector2) ? new Vector2(x, y) : type == typeof(Vector3) ? new Vector3(x, y, z) : type == typeof(bool) ? x != 0f
                : type == typeof(float) ? x : type.IsEnum ? Enum.ToObject(type, (int)x) : (object)(int)x);
        }

        private static void GoOn()
        {
            for (int i = _begun.Count - 1; i >= 0; i--)
            {
                var one = _begun[i];
                if (one.It != null && Time.frameCount < one.Frame + 2) continue; // its Start is still to come
                _begun.RemoveAt(i);
                if (one.It == null) continue;
                var recipe = RecipeOf(one.It.GetType())!;
                Dress(recipe, one.It, one.As);
                float health = one.As.Numbers[one.As.Numbers.Count - 1];
                if (health > 0f && OwnHealth(recipe, one.It) is Health own)
                {
                    own.healthStat.CurrentValue = health;
                    WardHealth.CameBack(one.It, health);
                }
                float late = Now() - one.At;
                if (recipe.Waits != null)
                {
                    // It has slid on since its Start. In the middle of a dash on the host: it waits here for a second first.
                    one.It.transform.position = new Vector3(one.As.X, one.As.Y, one.It.transform.position.z);
                    var states = (FSM)recipe.Waits.GetValue(one.It);
                    states.ChangeState("Idle", false);
                    // Its first slide goes straight into a dash. Taken out of that one, its next slide would do so, for one dash too many.
                    FirstSlide.SetValue(states.GetState("Slide"), false);
                    if (one.As.Clocks[0].Left <= 0f) continue;
                }
                for (int c = 0; c < recipe.Clocks.Count; c++) Set(recipe.ClockAt(c, one.It, out object of), of, Message.After(one.As.Clocks[c], late));
            }
        }

        private static string Describe(Message message) => message.Things.Count + message.Relics.Count == 0 ? "nothing" :
            string.Join(", ", message.Things.Select(t => $"{ThrottledLog.Printable(t.Kind, 40)} of {t.Whose:X} for {t.Clocks.Max(c => Message.Lasts(c)):F1} s")
                .Concat(message.Relics.Select(r => $"{ThrottledLog.Printable(r.Id, 40)} of P{r.Wizard} for {Math.Max(r.Left, r.Second):F1} s")).ToArray());
    }
}
