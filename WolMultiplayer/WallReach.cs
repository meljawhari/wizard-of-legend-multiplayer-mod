using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Many arcana put their thing where the way to it meets a wall (Globals.GetLinecastVector, GetSafeLinecastVector). A wizard stands some tenths of a unit
    // elsewhere on another screen, and along a wall that decides much: a Water Blast was 4.2 units off (moments-random-refused 2026-12-28_15-34). So the host
    // says how far each such way reached, and a guest goes that far its own way. Nothing waits for the word: what a guest has put down before it came is moved.
    // The places that ask are found in the game's code. Those that ask in every frame put themselves right.
    [ModFeature]
    internal static class WallReach
    {
        private const float Same = 0.25f;   // as far apart as two screens' wizards are anyway: left alone
        private const float Beside = 3f;    // things of one answer stand this close to it (the walls of fire beside each other)
        private const float Exactly = 0.000001f; // squared: the answer itself, or a copy of it
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // Things that ask the walls once as they come to be. The wizards' own states are all looked through.
        private static readonly Type[] Things =
        {
            typeof(AirChannel), typeof(AirWave), typeof(IceChargeSword), typeof(IonSpike), typeof(MortalCoil), typeof(PlantBarrage), typeof(ThunderWave)
        };

        // These ask again and again.
        private static readonly string[] EveryFrame = { "Update", "FixedUpdate", "LateUpdate", "UpdateRangeVars" };

        private sealed class Question
        {
            public object Who = null!;
            public Vector2 From, Way, Answer;
            public float Length;
            // And where each was put.
            public readonly List<KeyValuePair<Transform, Vector2>> Made = new List<KeyValuePair<Transform, Vector2>>();
            // Coroutines that were handed the answer: each has its own copy.
            public readonly List<object> Copies = new List<object>();
            // A way of no length ends where it began, and these fields held that place before the answer came: they are the beginning.
            public List<KeyValuePair<object, FieldInfo>>? Starts;
        }

        private static readonly ReachBook<Question> _book = new ReachBook<Question>();
        private static Question? _now; // answered in the method that runs

#if DEBUG
        internal static int Corrected;        // answers that the host's word turned over after the fact, for wall-places
        internal static float Lie = 1f;       // this screen takes its own ways for this much of what they are
        internal static float LastLength;     // of the last question, after the host's word
        private static int _lastSeed;         // which question that is
        private static byte _lastNth;
        internal static float HoldsWordSec;   // for wall-places: the word comes this much later, so a thing is further on by then
        internal static Func<bool>? HoldsWordUntil; // the same, until this is so
        private static readonly List<KeyValuePair<float, ShotPlace>> _heldWords = new List<KeyValuePair<float, ShotPlace>>();

        internal static void HearHeld(float now)
        {
            if (HoldsWordUntil != null && !HoldsWordUntil()) return;
            foreach (var word in _heldWords.FindAll(one => now >= one.Key)) Heard(word.Value);
            _heldWords.RemoveAll(one => now >= one.Key);
        }
#endif

        // Reading the code of all these takes long, and patching each takes its time: shared out over the frames.
        private static IEnumerable<Action> PatchParts(Harmony h)
        {
            var transpiler = new HarmonyMethod(typeof(WallReach), nameof(AsksHere));
            var done = new HarmonyMethod(typeof(WallReach), nameof(Done));
            var types = new List<Type>();
            var asking = new List<MethodInfo>();
            yield return () => types.AddRange(AccessTools.GetTypesFromAssembly(typeof(Player).Assembly).Where(IsOfAWizard));
            const int Parts = 20;
            for (int i = 0; i < Parts; i++)
            {
                int part = i;
                yield return () =>
                {
                    for (int n = part; n < types.Count; n += Parts) asking.AddRange(AccessTools.GetDeclaredMethods(types[n]).Where(Asks));
                };
            }
            // Some forty methods: a few in each frame.
            const int Patches = 12, AFrame = 4;
            for (int i = 0; i < Patches; i++)
            {
                int part = i;
                yield return () =>
                {
                    for (int n = part * AFrame; n < asking.Count && (n < (part + 1) * AFrame || part == Patches - 1); n++)
                        h.Patch(asking[n], transpiler: transpiler, finalizer: done);
                };
            }
            // What the same class hands a place to and runs later (the Meteor Storm after its first strike).
            var handed = new HarmonyMethod(typeof(WallReach), nameof(Handed));
            yield return () =>
            {
                foreach (var type in asking.Select(m => m.DeclaringType).Distinct())
                    foreach (var later in AccessTools.GetDeclaredMethods(type))
                        if (later.ReturnType == typeof(IEnumerator) && later.GetMethodBody() != null && later.GetParameters().Any(p => p.ParameterType == typeof(Vector2)))
                            h.Patch(later, postfix: handed);
            };
            yield return () => h.Patch(AccessTools.DeclaredMethod(typeof(Player.SummonFireWall), "CreateFireWall"), postfix: new HarmonyMethod(typeof(WallReach), nameof(WallMade)));
            yield return () =>
            {
                if (asking.Count == 0) throw new InvalidOperationException("no arcana asks the walls");
            };
        }

        private static bool IsOfAWizard(Type type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type == typeof(Player) || Array.IndexOf(Things, type) >= 0;
        }

        private static bool Asks(MethodInfo method) => method.GetMethodBody() != null && !method.ContainsGenericParameters && Array.IndexOf(EveryFrame, method.Name) < 0
            && Search.Open(method)?.Exists(i => Ours(i) != null) == true;

        internal static readonly CodeSearch Search = FreshSearch();
        internal static CodeSearch FreshSearch() => new CodeSearch(called => called.DeclaringType == typeof(Globals) && (called.Name == Free || called.Name == SafeOne));
        private const string Free = "GetLinecastVector", SafeOne = "GetSafeLinecastVector";

#if DEBUG
        // For the scenario that compares the search with taking everything apart (EarlyStartProof).
        internal static IEnumerable<MethodInfo> ToSearch() => AccessTools.GetTypesFromAssembly(typeof(Player).Assembly).Where(IsOfAWizard)
            .SelectMany(type => AccessTools.GetDeclaredMethods(type)).Where(m => m.GetMethodBody() != null && !m.ContainsGenericParameters && Array.IndexOf(EveryFrame, m.Name) < 0);
        internal static int Count(IEnumerable<CodeInstruction> code) => code.Count(i => Ours(i) != null);
#endif

        // The method of this class that answers instead of the one that this instruction calls.
        private static MethodInfo? Ours(CodeInstruction i)
        {
            if (!(i.operand is MethodInfo called) || called.DeclaringType != typeof(Globals)) return null;
            return called.Name == Free ? AccessTools.Method(typeof(WallReach), nameof(Line))
                : called.Name == SafeOne ? AccessTools.Method(typeof(WallReach), nameof(Safe)) : null;
        }

        private static IEnumerable<CodeInstruction> AsksHere(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            foreach (var instruction in code)
            {
                var mine = Ours(instruction);
                if (mine == null)
                {
                    yield return instruction;
                    continue;
                }
                var who = new CodeInstruction(original.IsStatic ? OpCodes.Ldnull : OpCodes.Ldarg_0);
                who.labels.AddRange(instruction.labels);
                instruction.labels.Clear();
                instruction.operand = mine;
                yield return who;
                yield return instruction;
            }
        }

        private static void Done() => _now = null;

        private static void Handed(IEnumerator __result)
        {
            if (_now != null && __result != null) _now.Copies.Add(__result);
        }

        // Each question names its cast, and that its wizard: without this the last ones waited for the next question, which may come rounds later.
        private static void ForgetGone() => _book.Prune(Time.unscaledTime);

        private static void OnSceneLoaded(string scene) => Forget();
        private static void OnSessionEnd() => Forget();

        private static void Forget()
        {
            _book.Clear();
            _now = null;
#if DEBUG
            _heldWords.Clear();
#endif
        }

        private static Vector2 Line(Vector2 from, Vector2 to, LayerMask walls, object? who)
        {
            var own = Globals.GetLinecastVector(from, to, walls);
            return who == null ? own : Agreed(from, to - from, own, who);
        }

        private static Vector2 Safe(Vector2 from, Vector2 way, float far, LayerMask walls, object? who)
        {
            var own = Globals.GetSafeLinecastVector(from, way, far, walls);
            return who == null ? own : Agreed(from, way, own, who);
        }

        // A coroutine's steps stand for what runs them.
        private static object? Holder(object who) =>
            who.GetType().Name.StartsWith("<", StringComparison.Ordinal) ? AccessTools.Field(who.GetType(), "$this")?.GetValue(who) : who;

        private static int SeedOf(object who) =>
            Holder(who) switch { MonoBehaviour thing => AttackDice.SeedOf(thing), Player.SkillState state => AttackDice.SeedOfCast(state), _ => 0 };

        private static Vector2 Agreed(Vector2 from, Vector2 way, Vector2 own, object who)
        {
            if (!NetManager.SessionActive) return own;
            int seed = SeedOf(who);
            if (seed == 0) return own;
#if DEBUG
            if (Lie != 1f) own = from + (own - from) * Lie;
#endif
            float now = Time.unscaledTime;
            _book.Prune(now);
            byte nth = _book.Next(seed, now);
            float length = (own - from).magnitude;
            if (NetManager.IsHost)
            {
                NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
                {
                    What = ShotEvent.Reached, By = ShotPlace.Boss, Enemy = (ushort)seed, Number = (byte)(seed >> 16), State = (byte)(seed >> 24), Heading = nth, X = length
                }));
#if DEBUG
                LastLength = length;
#endif
                return own;
            }
            var question = new Question { Who = who, From = from, Way = way.normalized, Answer = own, Length = length };
            if (_book.TryTold(seed, nth, now, out float told))
            {
                if (Mathf.Abs(told - length) > Same) question.Answer = from + question.Way * told;
            }
            else
            {
                if (IsOnTheSpot(question)) question.Starts = PlacesOf(question);
                _book.Keep(seed, nth, question, now);
            }
            _now = question;
#if DEBUG
            if (Lie != 1f) Diagnostics.SyncRecorder.PlacesLied(); // until the word comes, what stands there is wrong on purpose
            LastLength = (question.Answer - from).magnitude;
            _lastSeed = seed;
            _lastNth = nth;
#endif
            return question.Answer;
        }

        private static bool IsOnTheSpot(Question question) => (question.Answer - question.From).sqrMagnitude < Exactly;

        private static List<KeyValuePair<object, FieldInfo>> PlacesOf(Question question)
        {
            var all = new List<KeyValuePair<object, FieldInfo>>();
            var holder = Holder(question.Who);
            foreach (var keeper in ReferenceEquals(holder, question.Who) ? new[] { holder } : new[] { question.Who, holder })
                for (var type = keeper?.GetType(); type != null && type != typeof(object) && type != typeof(MonoBehaviour); type = type.BaseType)
                    foreach (var field in type.GetFields(Fields))
                        if (HoldsPlace(field, keeper!, question.From)) all.Add(new KeyValuePair<object, FieldInfo>(keeper!, field));
            return all;
        }

        private static bool HoldsPlace(FieldInfo field, object holder, Vector2 place) =>
            field.FieldType == typeof(Vector2) ? ((Vector2)field.GetValue(holder) - place).sqrMagnitude < Exactly
            : field.FieldType == typeof(Vector3) && ((Vector2)(Vector3)field.GetValue(holder) - place).sqrMagnitude < Exactly;

        /// <summary>Something has been made: if a method has just asked the walls, it may stand where the answer said.</summary>
        internal static void Made(Component thing)
        {
            if (_now != null && !(thing is Player)) _now.Made.Add(new KeyValuePair<Transform, Vector2>(thing.transform, thing.transform.position));
        }

        // A wall of fire gives its flames their data only when it starts, after the method that asked. The two of a signature stand beside the answer, so nothing else
        // finds them: they stayed 1.1 units short of the host's (wall-places 2026-12-29_06-18-08, "0 things moved").
        private static void WallMade(FireWall ___currentFW)
        {
            if (___currentFW != null) Made(___currentFW);
        }

        /// <summary>Guest: the host's word.</summary>
        internal static void Hear(ShotPlace news)
        {
#if DEBUG
            if (HoldsWordSec > 0f || HoldsWordUntil != null)
            {
                _heldWords.Add(new KeyValuePair<float, ShotPlace>(Time.unscaledTime + HoldsWordSec, news));
                return;
            }
#endif
            Heard(news);
        }

        private static void Heard(ShotPlace news)
        {
            int seed = news.Enemy | news.Number << 16 | news.State << 24;
            var question = _book.Hear(seed, news.Heading, news.X, Time.unscaledTime);
            if (question == null || Mathf.Abs(news.X - question.Length) <= Same) return;
            var old = question.Answer;
            var right = question.From + question.Way * news.X;
            // What the cast or the thing keeps of the answer, for what it does later, and what it holds of its own: a Water Blast, a thrown bomb on its way there.
            var moved = new HashSet<Transform>();
            var holder = Holder(question.Who);
            var holds = new HashSet<Transform>();
            // One that leaps on the spot: beginning and end of the leap are the same place, and the end alone was meant. The host's aim is AimReadSync's, which throws the wizard anew.
            // Moved as well, the leap seemed to begin where it ends (swing-turn-versus 2026-12-28_21-55-57, aim-leap-stays-guest).
            if (holder is Player.BaseJumpState && IsOnTheSpot(question)) return;
            foreach (var keeper in ReferenceEquals(holder, question.Who) ? new[] { question.Who } : new[] { question.Who, holder })
            {
                if (keeper == null) continue;
                Rewrite(keeper, old, right, question.Starts);
                foreach (var held in HeldBy(keeper))
                {
                    holds.Add(held.transform);
                    Rewrite(held, old, right);
                    Follow(held, question.From, old, right);
                }
            }
            foreach (var copy in question.Copies) Rewrite(copy, old, right);
            // The great meteor storm has set out its clouds around the answer and noted their places.
            if (holder is Player.SummonMeteorStrikeState storm) WallPlaces.MiddleMoved(storm, old, right, (cloud, by) => MoveWhole(cloud, by, moved));
            if (question.Who is Component self) Follow(self, question.From, old, right);
            // What stands right there, whether anybody holds it or not: a blizzard, a ward, a thunder wave that put itself there.
            var places = new List<Vector2> { old };
            if (holder is Player.UseBoulderDrop drop) places.Add(old - InputOf(drop)); // its boulder begins that much short of the answer
            var standing = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>()
                .Where(one => places.Any(at => ((Vector2)one.transform.position - at).sqrMagnitude < Exactly) && one.GetComponentInParent<Entity>() == null
                    && !moved.Contains(one.transform) && !IsPieceOfAnother(one, question.Who))
                .Select(one => one.transform).Distinct().ToList();
            var there = new HashSet<Transform>(standing);
            foreach (var one in standing)
            {
                if (Carried.ByOneOf(there, one, thing => thing.parent)) continue; // with what it hangs on
                // A ward or a field keeps where it was put and works from there.
                foreach (var part in one.GetComponents<MonoBehaviour>()) Rewrite(part, old, right);
                MoveWhole(one, right - old, moved);
                FlamesGoOn(one, old, right - old);
            }
            there.UnionWith(moved);
            // A stone that has begun to rise stands no longer at the answer, and only its blow is among what was made: see Carried.CarrierOf. The blow may be over by now; the stone
            // is there until it bursts.
            foreach (var made in question.Made)
            {
                if (made.Key == null || (made.Value - old).sqrMagnitude >= Exactly) continue;
                var carrier = Carried.CarrierOf(holds, made.Key, one => one.parent);
                if (carrier == null || there.Contains(carrier) || Carried.ByOneOf(there, carrier, one => one.parent)) continue;
                Move(carrier, right - old, moved);
                there.Add(carrier);
            }
            // And what was made there. One that flies has left by now and still goes beside its way.
            var besides = question.Made.FindAll(made => made.Key != null && made.Key.gameObject.activeInHierarchy && Vector2.Distance(made.Value, old) <= Beside);
            var all = new HashSet<Transform>(there);
            all.UnionWith(besides.Select(made => made.Key));
            foreach (var made in besides)
            {
                var thing = made.Key;
                if (!there.Contains(thing) && !Carried.ByOneOf(all, thing, one => one.parent)) Move(thing, right - old, moved);
                FlamesGoOn(thing, made.Value, right - old);
                foreach (var part in thing.GetComponents<MonoBehaviour>())
                {
                    Rewrite(part, made.Value, made.Value + (right - old));
                    Follow(part, question.From, old, right);
                }
            }
#if DEBUG
            Corrected++;
            // Right at a wall the first of three Ion Spikes is put right, 1.25, and the others, 0.25, are near enough: the host noted the last way, this screen the first (wall-places-versus+fps120 2027-01-01_11-21-12).
            if (seed == _lastSeed && news.Heading == _lastNth) LastLength = news.X;
#endif
            ThrottledLog.Info("wall-reach", $"[Reach] a way to the wall was {question.Length:F1} here and {news.X:F1} on the host; {moved.Count} things moved");
        }

        // Not the wizard or an enemy, nor what hangs on one.
        private static IEnumerable<Component> HeldBy(object keeper)
        {
            for (var type = keeper.GetType(); type != null && type != typeof(object) && type != typeof(MonoBehaviour); type = type.BaseType)
                foreach (var field in type.GetFields(Fields))
                    if (typeof(Component).IsAssignableFrom(field.FieldType) && field.GetValue(keeper) is Component held && held != null
                        && !ReferenceEquals(held, keeper) && held.gameObject.activeInHierarchy && held.GetComponentInParent<Entity>() == null)
                        yield return held;
        }

        private static void Move(Transform thing, Vector2 by, HashSet<Transform> moved)
        {
            if (!moved.Add(thing)) return;
            BodyMoves.By(thing, thing.GetComponent<Rigidbody2D>(), by);
        }

        // With what its parts have noted of where it stands: a cloud of the meteor storm notes that as it begins, and lets its meteors fall round there. Moved without the note, it stood
        // where the host's did and every meteor fell beside (wall-places 2026-12-29_15-02-53, 1.75 units; coverage/keeps.tsv has all things with such a note).
        private static void MoveWhole(Transform thing, Vector2 by, HashSet<Transform> moved)
        {
            if (moved.Contains(thing)) return;
            Vector2 stood = thing.position;
            Move(thing, by, moved);
            foreach (var part in thing.GetComponents<MonoBehaviour>()) Rewrite(part, stood, stood + by);
            MeteorsOf(thing, by, moved);
        }

        // Those that a cloud has let go of and that have not struck yet.
        private static void MeteorsOf(Transform thing, Vector2 by, HashSet<Transform> moved)
        {
            var cloud = thing.GetComponent<MeteorRainCloud>();
            if (cloud == null) return;
            foreach (var meteor in WallPlaces.InTheAir(cloud)) MoveWhole(meteor.transform, by, moved);
        }

        // The pieces of a wave come up step by step and stay for a while. One of an earlier wave stood just where this answer had been, and was moved to the host's
        // (Air Wave, wall-places 2026-12-29_15-02-53: a spent gust at 10.45 where the waves turn at 9.95). Only the wave that asked has put a piece at the answer.
        private static bool IsPieceOfAnother(Component one, object asked)
        {
            var wave = one.GetComponentInParent<Wave>();
            return wave != null && wave.transform != one.transform && !ReferenceEquals(wave, asked);
        }

        // The next flames of a wall or a cross of fire stand beside the last one, wherever the wall itself is by now. That place is not the wall's own but for one moment, and then Rewrite finds it.
        private static void FlamesGoOn(Transform thing, Vector2 place, Vector2 by)
        {
            var wave = thing.GetComponent<Wave>();
            if (!(wave is FireWall || wave is FlameCrossWave) || LastPiece(wave) == Vector2.zero) return; // zero: it has not begun
            if ((LastPiece(wave) - place).sqrMagnitude >= Exactly && (LastPiece(wave) - place - by).sqrMagnitude >= Exactly) LastPiece(wave) += by;
        }

        // What some have worked out from the answer by the time the word comes.
        private static void Follow(Component thing, Vector2 from, Vector2 old, Vector2 right)
        {
            float before = (old - from).magnitude, after = (right - from).magnitude;
            // Where an air wave turns back: half a step short of the answer.
            if (thing is AirWave wave && (WaveTurn(wave) + WaveStep(wave) * 0.5f - old).sqrMagnitude < Exactly) WaveTurn(wave) = right - WaveStep(wave) * 0.5f;
            else if (thing is AirChannel channel && before > 0.01f && (ChannelEnd(channel) - right).sqrMagnitude < Exactly)
                ChannelShare(channel) *= after / before; // how far of its full length the box reaches out
            else if (thing is MortalCoil coil && (CoilEnd(coil) - right).sqrMagnitude < Exactly && CoilLength(coil) != 0f)
            {
                CoilLength(coil) = Vector2.Distance(CoilStart(coil), right);
                var box = CoilBox(coil);
                if (box != null && box.collider is BoxCollider2D line)
                {
                    box.transform.position = (CoilStart(coil) + right) * 0.5f;
                    line.size = new Vector2(line.size.x, CoilLength(coil));
                }
            }
            else if (thing is IonSpike spike && ((Vector2)SpikeEnd(spike) - right).sqrMagnitude < Exactly && SpikeLength(spike) != 0f)
            {
                Vector2 start = SpikeStart(spike), middle = (start + right) * 0.5f;
                float length = Vector2.Distance(start, right);
                SpikeMiddle(spike) = middle;
                SpikeLength(spike) = length;
                var box = SpikeBox(spike);
                box.size = new Vector2(box.size.x, length);
                box.offset = new Vector2(0f, length * 0.5f);
                SpikeSparks(spike).transform.position = middle;
            }
            else if (thing is ShockLace lace)
            {
                // The nodes that stand already hang on the lace and went with it. Their places for the streams between them did not.
                var nodes = LaceNodes(lace);
                for (int i = 0; nodes != null && i < nodes.Length; i++)
                    if (nodes[i] != Vector2.zero) nodes[i] += right - old;
            }
        }

        private static readonly AccessTools.FieldRef<AirWave, Vector2> WaveTurn = AccessTools.FieldRefAccess<AirWave, Vector2>("endPosition");
        private static readonly AccessTools.FieldRef<Wave, Vector2> LastPiece = AccessTools.FieldRefAccess<Wave, Vector2>("lastWavePosition");
        private static readonly AccessTools.FieldRef<Wave, Vector2> WaveStep = AccessTools.FieldRefAccess<Wave, Vector2>("moveVector");
        private static readonly AccessTools.FieldRef<Player.SkillState, Vector2> InputOf = AccessTools.FieldRefAccess<Player.SkillState, Vector2>("inputVector");
        private static readonly AccessTools.FieldRef<AirChannel, Vector2> ChannelEnd = AccessTools.FieldRefAccess<AirChannel, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<AirChannel, float> ChannelShare = AccessTools.FieldRefAccess<AirChannel, float>("rangePercentage");
        private static readonly AccessTools.FieldRef<MortalCoil, Vector2> CoilStart = AccessTools.FieldRefAccess<MortalCoil, Vector2>("lineStartPos");
        private static readonly AccessTools.FieldRef<MortalCoil, Vector2> CoilEnd = AccessTools.FieldRefAccess<MortalCoil, Vector2>("lineEndPos");
        private static readonly AccessTools.FieldRef<MortalCoil, float> CoilLength = AccessTools.FieldRefAccess<MortalCoil, float>("lineLength");
        private static readonly AccessTools.FieldRef<MortalCoil, Attack> CoilBox = AccessTools.FieldRefAccess<MortalCoil, Attack>("attackBox");
        private static readonly AccessTools.FieldRef<IonSpike, Vector3> SpikeStart = AccessTools.FieldRefAccess<IonSpike, Vector3>("attackStartPosition");
        private static readonly AccessTools.FieldRef<IonSpike, Vector3> SpikeEnd = AccessTools.FieldRefAccess<IonSpike, Vector3>("attackEndPosition");
        private static readonly AccessTools.FieldRef<IonSpike, Vector2> SpikeMiddle = AccessTools.FieldRefAccess<IonSpike, Vector2>("attackPosition");
        private static readonly AccessTools.FieldRef<IonSpike, float> SpikeLength = AccessTools.FieldRefAccess<IonSpike, float>("calcRange");
        private static readonly AccessTools.FieldRef<IonSpike, BoxCollider2D> SpikeBox = AccessTools.FieldRefAccess<IonSpike, BoxCollider2D>("attackCollider");
        private static readonly AccessTools.FieldRef<IonSpike, ParticleSystem> SpikeSparks = AccessTools.FieldRefAccess<IonSpike, ParticleSystem>("ionPartSys");
        private static readonly AccessTools.FieldRef<ShatterStone, Vector2> StoneFrom = AccessTools.FieldRefAccess<ShatterStone, Vector2>("originPosition");
        private static readonly AccessTools.FieldRef<ShatterStone, Vector2> StoneTo = AccessTools.FieldRefAccess<ShatterStone, Vector2>("risePosition");
        private static readonly AccessTools.FieldRef<EarthShot, Vector2> RockFrom = AccessTools.FieldRefAccess<EarthShot, Vector2>("spawnPosition");
        private static readonly AccessTools.FieldRef<EarthShot, Vector2> RockTo = AccessTools.FieldRefAccess<EarthShot, Vector2>("spawnOffset");
        private static readonly AccessTools.FieldRef<ShockLace, Vector2[]> LaceNodes = AccessTools.FieldRefAccess<ShockLace, Vector2[]>("vectorArr");

        private static void Rewrite(object holder, Vector2 old, Vector2 right, List<KeyValuePair<object, FieldInfo>>? starts = null)
        {
            // These two rise from their place to another that they worked out from it as they began. With only the first put right they rose back to the old place.
            // Once it is right this no longer holds, so it is done once however often the word finds them.
            if (holder is ShatterStone stone && (StoneFrom(stone) - old).sqrMagnitude < Exactly) StoneTo(stone) += right - old;
            else if (holder is EarthShot rock && (RockFrom(rock) - old).sqrMagnitude < Exactly) RockTo(rock) += right - old;
            for (var type = holder.GetType(); type != null && type != typeof(object) && type != typeof(MonoBehaviour); type = type.BaseType)
                foreach (var field in type.GetFields(Fields))
                    if (starts != null && starts.Exists(s => ReferenceEquals(s.Key, holder) && s.Value == field)) continue;
                    else if (field.FieldType == typeof(Vector2) && ((Vector2)field.GetValue(holder) - old).sqrMagnitude < Exactly) field.SetValue(holder, right);
                    else if (field.FieldType == typeof(Vector3) && field.GetValue(holder) is Vector3 point && ((Vector2)point - old).sqrMagnitude < Exactly)
                        field.SetValue(holder, new Vector3(right.x, right.y, point.z));
        }
    }
}
