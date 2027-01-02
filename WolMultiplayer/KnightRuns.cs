using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A phantom knight strikes three to six times, and each dash begins where the last run ended. All screens name the same target
    // (ShotTargetSync), but in spells-chaos of 2026-12-27 the knights drifted apart around it: the first strikes were at the same
    // place, the later ones up to 4.5 units from each other. Now the host says where each run ended, and a guest's
    // knight dashes on from there (SharedRun). The first strike comes at once as before. The damage is the host's in any case.
    // A knight runs on after that, up to its next dash, which is most of its way. One that had struck from another side, because its enemy
    // was a moment behind, was put to the right place and ran off the wrong way from there: 4.2 units apart at the next strike
    // (spells-chaos of 2026-12-27, 82.2 s). So the host also says which way. Two of the signature's dash on at once: a
    // guest's that is ahead waits for the word, or it would strike before it comes, or on the way over.
    // A knight that finds nobody near its wizard, or does not get to its target in time, is gone before its last strike. A guest's found somebody all
    // the same and struck twice more, at an enemy that nothing happened to (spells-chaos 2026-12-28_06-16-24, 85.0 and 189.5 s). So the host says that too.
    // The other way round, a guest's looked for somebody 2 ms before the enemy appeared there that the host's went for, and was gone two strikes too
    // early (spells-chaos 2026-12-28_06-33-36, 81.7 s). So a guest's that finds nobody stands and goes on looking for a moment (SharedRun.StillLooks).
    // One that vanishes still runs for a third of a second, and strikes if it reaches its target: the game asks only whether it has one. The host's looked 17 ms before an enemy
    // appeared, the guest's 9 ms after; that one vanished by the word at once, and struck all the same (spells-chaos 2026-12-29_01-00-40, 79.7 s). So the word says
    // whether the host's had found nobody, and then the guest's goes for nobody either.
    // To which of four sides it strikes the game takes from where its target stands. Near a diagonal that was another one on the guest in 11 of 122
    // strikes (spells-chaos 2026-12-28_07-10-15), so the host says that as well (StrikeSides).
    // The host's place is seen from the target. While that jumps, a guest's still stands where it was: the knight was put 5 units behind the wall of
    // the room, never came back to its enemy and was gone one strike too early (spells-chaos 2026-12-28_09-51-22, 85.1 s). So the wall stops it here too.
    // A knight goes on striking at an enemy that has died, until the body is gone. The body lay up to 2 units elsewhere, and once it was gone the host said nothing
    // about where a run ended: the next strikes of the same knight came 3 to 5 units apart and to another side (spells-chaos 2026-12-28_22-15-28,
    // 178.9 and 180.3 s). Without a living target the place is one on the floor (SharedRun.Fixed).
    // A guest's that was a tenth of a second behind found the body gone, at which the host's had just struck, and struck 2 units away at a living enemy
    // (shots-apart 2026-12-28_23-07-58, knights-dead-host, 117.5 s). So a guest keeps the body, unseen, as long as such a knight goes for it (BodyEnds).
    // The word about the side also says which way the host's runs on through its target. The end of the last run was never told, as no dash begins there: one whose enemy
    // was 1.6 units behind ran off the other way and vanished 5 units from the host's (spells-chaos 2026-12-29_18-17-01, 184.8 s; 10.9 units in another run).
    // A game that stood still for a moment counts only a part of that. Its knights struck up to 0.3 s later than on every other screen, until they were gone, at a target that was elsewhere by
    // then (soak-versus-4p 2026-12-29_22-02-09, 252.3 and 1054.4 s). So one that is behind the host's words goes twice as fast until it is level (CatchUp).
    // The word about the side can come after the strike here: a guest's knight that was 60 ms ahead had made up to 3 of its 4.5 units its own way by then, and only the rest was turned
    // (shots-apart 2026-12-30_18-51-38 and _18-57-00, knights-last). So it is put over to the host's way, also while it vanishes already.
    // One whose target is thrown away just then may still reach it where the host's, a moment later, does not and goes after it: it struck 0.15 s sooner, 2.6 units away, and its last run
    // ended as far off (moments-random-versus 2026-12-31_17-06-40, 83.2 s). So it does not strike at one that flees that fast before the host's has; it goes on after it (FleeingTarget).
    // Its places show that two frames after the blow only, and one struck in between (moments-random-versus 2027-01-02_11-02-09, 78.5 s). So the blow says it too (IsThrown).
    // The last run ends by itself, and nothing was said of it. But the game also ends it in the frame in which the target's body is gone: three of the host's knights vanished so at once, and a guest's,
    // whose body stayed for another knight, ran on and vanished 2.8 units away (spells-chaos 2027-01-02_04-40-00, 82.8 s). So the host tells that too (SharedRun.EndsEarly).
    // One that is ahead of the host's waits at the end of each run until the host's has gathered too (CatchUp.IsEarly).
    [ModFeature]
    internal static class KnightRuns
    {
        private sealed class Path
        {
            public PhantomKnight Knight = null!;
            public byte Caster, Index;
            public ushort Cast;
            public readonly SharedRun Run = new SharedRun();
            public readonly StrikeSides Sides = new StrikeSides();
            public float AsksSince = -1f; // it waits for the side of its next strike
            public bool Chases; // its target fled as it had it in reach: it waits for the word of the host's strike, also once the target is slower
            public Vector2 End, Ran; // of its last run; how far it has run on since
            public float EndAt, Gathers; // when that was, and how long it gathers from there, by the time of the game
            public bool Held;
            public Vector2 StruckAt; // where it stood at its last strike, with how many left, and whether at the host's target
            public int StruckLeft = -1;
            public bool StruckHosts;
            public int HostsOver = -1; // SharedRun.Progress as the host's was gone
            public bool HostFoundNone; // then
            public readonly CutRun Last = new CutRun(); // its last run, if the host's was cut short in it
            public float LooksSince = -1f; // it has found nobody since then
            public readonly CatchUp Late = new CatchUp();
            public float Pace = 1f;
        }

        private static readonly List<Path> _paths = new List<Path>(); // guest
        private static readonly FleeingTargets _targets = new FleeingTargets(); // of all of them

        // A word that came before this screen had made its knight. The host's strikes in the frame in which it sets off if somebody stands near, 106 ms after the cast, and a guest's
        // cast begins about 130 ms after the host's: the word was lost, and near a diagonal the knight stood for 0.25 s and waited for it (shots-apart 2026-12-30_10-33-14, 56.4 s).
        private struct EarlyWord
        {
            public ShotTarget Word;
            public int HeardMs;
        }
        private const float WordSec = 1f;
        private static readonly EarlyNews<EarlyWord> _early = new EarlyNews<EarlyWord>(WordSec, 64);
        private static readonly FrameClock _frames = new FrameClock();

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(1, "beginning of the frame", () => _frames.Sees(NetManager.NowMs, Time.unscaledTime));

        private static void Keep(ShotTarget word, int heardMs) => _early.AddForgettingOldest(new EarlyWord { Word = word, HeardMs = heardMs }, Time.time);

        /// <summary>Guest: a cast has made this knight, and it knows whom it goes for as far as the host has said so.</summary>
        internal static void HearEarly(byte caster, ushort cast, byte index)
        {
            while (_early.TryTake(Time.time, one => one.Word.IsAbout(caster, cast, index), out var told))
            {
                if (told.Word.Kind == ShotTarget.KnightRun) Show(told.Word, told.HeardMs);
                else if (told.Word.Kind == ShotTarget.KnightOver) HostsIsOver(told.Word, told.HeardMs);
                else HostsSide(told.Word, told.HeardMs);
            }
        }
        private static readonly AccessTools.FieldRef<PhantomKnight, int> StrikesLeft = AccessTools.FieldRefAccess<PhantomKnight, int>("hitCount");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> Struck = AccessTools.FieldRefAccess<PhantomKnight, bool>("moveDone");

        private static readonly AccessTools.FieldRef<Entity, Movement> Moves = AccessTools.FieldRefAccess<Entity, Movement>("movement");
        private static readonly System.Reflection.MethodInfo Vanish = AccessTools.DeclaredMethod(typeof(PhantomKnight), "DestroyKnight");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> Vanishes = AccessTools.FieldRefAccess<PhantomKnight, bool>("destroyQueued");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> Dashes = AccessTools.FieldRefAccess<PhantomKnight, bool>("dashStarted");
        private static readonly AccessTools.FieldRef<PhantomKnight, bool> Gathered = AccessTools.FieldRefAccess<PhantomKnight, bool>("frameSkipped");

        /// <summary>How many strikes of this knight are still to come.</summary>
        internal static int ToCome(PhantomKnight knight) => SharedRun.ToCome(StrikesLeft(knight), Struck(knight));

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(KnightRuns), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomKnight), "Update"), prefix: Own(nameof(Before)), postfix: Own(nameof(After)));
            h.Patch(AccessTools.DeclaredMethod(typeof(PhantomKnight), "FixedUpdate"), prefix: Own(nameof(Step)), transpiler: Own(nameof(StrikesTo)));
            h.Patch(Vanish, prefix: Own(nameof(IsGone)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Enemy.EnemyDeadState), "Update"), prefix: Own(nameof(BodyEnds)));
            h.Patch(AccessTools.Method(typeof(Entity), "ApplyKnockback"), postfix: Own(nameof(IsThrown)));
        }

        // Guest: the blow that the host told throws this wizard. Not an enemy: the word of its stun has no push, and the game takes that of the last blow here.
        private static void IsThrown(Entity __instance, AttackInfo __0, bool __result)
        {
            if (!__result || _paths.Count == 0 || NetManager.IsHost || !(__instance is Player)) return;
            _targets.Thrown(Number(__instance), Time.time, __0.knockbackVector.x, __0.knockbackVector.y);
        }

        private static readonly AccessTools.FieldRef<Enemy.EnemyDeadState, Enemy> Dead = AccessTools.FieldRefAccess<Enemy.EnemyDeadState, Enemy>("parent");
        private static Enemy? _kept; // the last body that was kept, and since when
        private static float _keptSince;

        // False: not yet. The game takes the body away as its last picture ends.
        private static bool BodyEnds(Enemy.EnemyDeadState __instance)
        {
            if (_paths.Count == 0 || NetManager.IsHost || !NetManager.SessionActive) return true;
            var enemy = Dead(__instance);
            if (enemy == null || !enemy.destroyOnDeath || enemy.anim == null || enemy.anim.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f) return true;
            float since = ReferenceEquals(_kept, enemy) ? Time.time - _keptSince : 0f;
            if (!_paths.Exists(p => p.Knight != null && !Vanishes(p.Knight) && ToCome(p.Knight) > 0 && ReferenceEquals(ShotTargetSync.TargetOf(p.Knight), enemy)
                                    && p.Run.WantsBody(p.Sides.IsTold(StrikesLeft(p.Knight), out _), since))) return true;
            if (ReferenceEquals(_kept, enemy)) return false;
            _kept = enemy;
            _keptSince = Time.time;
            foreach (var picture in enemy.GetComponentsInChildren<Renderer>()) picture.enabled = false;
            ThrottledLog.Info("knight-body", "[Shots] a dead enemy stays, unseen, for a phantom knight that is behind the host's");
            return false;
        }

        // The game faces the target twice in this method: on its way to it, and last as it strikes.
        private static IEnumerable<CodeInstruction> StrikesTo(IEnumerable<CodeInstruction> code)
        {
            var face = AccessTools.DeclaredMethod(typeof(Entity), "FaceTarget");
            var all = new List<CodeInstruction>(code);
            var calls = all.FindAll(one => Equals(one.operand, face));
            if (calls.Count != 2) throw new System.InvalidOperationException($"a phantom knight faces its target {calls.Count} times, not twice");
            calls[1].opcode = System.Reflection.Emit.OpCodes.Call;
            calls[1].operand = AccessTools.DeclaredMethod(typeof(KnightRuns), nameof(FaceToStrike));
            return all;
        }

        private static FacingDirection FaceToStrike(Entity it, Vector3 target, int ways, bool fromBody)
        {
            var side = it.FaceTarget(target, ways, fromBody);
            if (!NetManager.SessionActive || !(it is PhantomKnight knight)) return side;
            Note(knight, "hits");
            if (NetManager.IsHost)
            {
                var on = Moves(knight).moveVector;
                ShotTargetSync.TellSide(knight, (byte)StrikesLeft(knight), (byte)side, SharedRun.Way(on.x, on.y));
                return side;
            }
            if (!(Of(knight) is Path path)) return side;
            path.AsksSince = -1f;
            path.Chases = false;
            path.StruckAt = knight.rigidbody2D.position;
            path.StruckLeft = StrikesLeft(knight);
            if (path.StruckLeft == 1) path.Last.Strikes(RunsNow(path));
            path.StruckHosts = GoesForTheHosts(knight);
            if (path.StruckHosts && path.Sides.RunsOn(StrikesLeft(knight), out float x, out float y)) Moves(knight).moveVector = new Vector2(x, y); // the game sets off that way next
            if (!GoesForTheHosts(knight) || !path.Sides.IsTold(StrikesLeft(knight), out byte hosts) || hosts == (byte)side) return side;
            knight.facingDirection = (FacingDirection)hosts;
            knight.isFacingRight = hosts != StrikeSides.Left;
#if DEBUG
            Turned++;
#endif
            ThrottledLog.Info("knight-side", $"[Shots] P{path.Caster}: knight {path.Index} strikes to side {hosts} as the host's, not {(byte)side}");
            return knight.facingDirection;
        }

#if DEBUG
        internal static int Turned; // for shots-apart
        internal static readonly HashSet<int> Fled = new HashSet<int>(); // the same: 10 * knight + strikes left, where the target fled as it was in reach

        /// <summary>Guest, for shots-apart: the host has told to which side this knight strikes now.</summary>
        internal static bool KnowsSide(PhantomKnight knight) => Of(knight) is Path path && path.Sides.IsTold(StrikesLeft(knight), out _);
#endif

        // The side says nothing about another target.
        private static bool GoesForTheHosts(PhantomKnight knight) => ShotTargetSync.HostsTargetOf(knight) == ShotTargetSync.TargetOf(knight);

        /// <summary>Guest: the host's knight strikes to this side and runs on that way.</summary>
        internal static void HostsSide(ShotTarget word, int heardMs)
        {
            var path = Of(word);
            if (path == null)
            {
                Keep(word, heardMs);
                return;
            }
            path.Sides.Told(word.Round, word.Target, (byte)word.EnemyId);
            if (word.Round == 1) path.Last.HostStruckLast(heardMs);
            path.Late.Came(SharedRun.Progress(word.Round, true), heardMs);
            var knight = path.Knight;
            // It has struck before the word came, and runs, or its last run is over and it vanishes.
            if (path.StruckLeft != word.Round || !path.StruckHosts || !path.Sides.RunsOn(word.Round, out float x, out float y)) return;
            bool runs = Struck(knight) && !Vanishes(knight) && StrikesLeft(knight) == word.Round;
            if (!runs && StrikesLeft(knight) != 0) return; // the word about the end of that run puts it right
            var body = knight.rigidbody2D;
            Vector2 ran = body.position - path.StruckAt, over = ran.magnitude * new Vector2(x, y) - ran;
            path.Run.GoesOver(over.x, over.y);
            if (runs) body.velocity = body.velocity.magnitude * new Vector2(x, y);
        }

        private static bool AsksForSide(PhantomKnight knight, Path path)
        {
            var target = ShotTargetSync.TargetOf(knight);
            if (target == null || !GoesForTheHosts(knight)) return false;
            Vector2 way = target.transform.position - knight.transform.position;
            var stands = knight.rigidbody2D.position;
            bool flees = _targets.Flees(Number(target), stands.x, stands.y);
#if DEBUG
            if (flees && way.magnitude < StrikeSides.Reach) Fled.Add(10 * path.Index + StrikesLeft(knight));
#endif
            if (!path.Sides.Waits(StrikesLeft(knight), way.x, way.y, path.AsksSince < 0f ? 0f : HostsWord.Waited(path.AsksSince), NetManager.LastRttMs, !Lives(target), flees || path.Chases)) return false;
            if (flees) path.Chases = true;
            if (flees) ThrottledLog.Info("knight-chases", $"[Shots] P{path.Caster}: knight {path.Index} goes after its target, which is thrown away, until the host's has struck");
            if (path.AsksSince < 0f) path.AsksSince = Time.time;
            return true;
        }

        private static bool Lives(Entity target) => target.health == null || target.health.CurrentHealthValue > 0;

        // False: not yet.
        private static bool IsGone(PhantomKnight __instance)
        {
            if (!NetManager.SessionActive || Vanishes(__instance) || !SharedRun.EndsEarly(StrikesLeft(__instance), Struck(__instance))) return true;
            if (!NetManager.IsHost)
            {
                if (ToCome(__instance) == 0) return true; // in its last run there is nobody to look for
                if (LooksOn(__instance)) return false;
                Note(__instance, "gone");
                return true;
            }
            Note(__instance, "gone");
            ShotTargetSync.TellOver(__instance, (byte)Progress(__instance));
            return true;
        }

        private static bool LooksOn(PhantomKnight knight)
        {
            if (!(Of(knight) is Path path) || knight.parentObj == null || ShotTargetSync.TargetOf(knight) != null
                || SharedRun.IsOver(Progress(knight), path.HostsOver)) return false;
            if (path.LooksSince < 0f) path.LooksSince = Time.time;
            if (!SharedRun.StillLooks(HostsWord.Waited(path.LooksSince))) return false;
            // As before its dash, so that the game shows its burst, sound and picture once it has found one. In the middle of a dash it only asks again.
            if (Gathered(knight) && !Struck(knight)) Dashes(knight) = false;
            knight.rigidbody2D.velocity = Vector2.zero;
            ThrottledLog.Info("knight-looks", $"[Shots] P{path.Caster}: knight {path.Index} finds nobody here, it goes on looking");
            return true;
        }

#if DEBUG
        /// <summary>For shots-apart, on a guest: where on this floor the host's run ended, once its word is here.</summary>
        internal static Vector2? HostsEnd(PhantomKnight knight) => Of(knight) is Path path && path.Run.HostsEnd(out float x, out float y) ? path.End + new Vector2(x, y) : (Vector2?)null;

        /// <summary>The same: how far the host's glides on, as it said.</summary>
        internal static float HostsGlide(PhantomKnight knight) => Of(knight) is Path path ? path.Run.HostsGlide : 0f;

        /// <summary>For the notes of shots-apart, on a guest.</summary>
        internal static string FactsOf(PhantomKnight knight) => Of(knight) is Path path ? $"{path.Run.Facts()}, pace {path.Pace:0}" : "the host's";
#endif

        private static int Progress(PhantomKnight knight) => SharedRun.Progress(StrikesLeft(knight), Struck(knight));

        /// <summary>Guest: the host's knight is gone before the end of its last run.</summary>
        internal static void HostsIsOver(ShotTarget word, int heardMs)
        {
            var path = Of(word);
            if (path == null)
            {
                Keep(word, heardMs);
                return;
            }
            path.HostsOver = word.Round;
            if (word.Round == SharedRun.Progress(1, true)) path.Last.HostIsGone(heardMs);
            path.HostFoundNone = word.Target == ShotTarget.Nobody;
        }

        private static void OnSessionEnd()
        {
            _paths.Clear();
            _targets.Clear();
            _early.Clear();
#if DEBUG
            Fled.Clear();
#endif
            _kept = null;
            _keptSince = 0f;
        }

        // The wizard, or what it made, went with its floor, and nobody asks for it again. Named here it would stay in memory with all that hangs on it.
        private static void ForgetGone()
        {
            _paths.RemoveAll(p => p.Knight == null);
            if (_paths.Count == 0) _targets.Clear();
            if (_kept == null) _kept = null; // Unity's null: a body that is gone
        }

        /// <summary>Guest: a cast has made this knight.</summary>
        internal static void Follow(PhantomKnight knight, byte caster, ushort cast, byte index)
        {
            _paths.RemoveAll(p => p.Knight == null || p.Caster == caster && p.Cast == cast && p.Index == index);
            _paths.Add(new Path { Knight = knight, Caster = caster, Cast = cast, Index = index });
        }

        /// <summary>Guest: a run of the host's knight has ended.</summary>
        internal static void Show(ShotTarget word, int heardMs)
        {
            var path = Of(word);
            if (path == null)
            {
                Keep(word, heardMs);
                return;
            }
            if (path.Knight == null) return;
            path.Late.Came(SharedRun.Progress(SharedRun.LeftOf(word.Round), false), heardMs);
            // The host said before this whom its knight went for.
            path.Run.EndedThere(word.Round, SharedRun.X(word.EnemyId), SharedRun.Y(word.EnemyId), word.Target,
                Number(ShotTargetSync.HostsTargetOf(path.Knight)));
        }

        // Only the picture: what moves the body is in Hurry.
        private static void Hurries(PhantomKnight knight, Path path)
        {
            path.Late.Reads(Time.time, _frames.BeganMs(Time.unscaledTime), Time.timeScale);
            float pace = path.Late.Look(Progress(knight), Time.time, Time.deltaTime);
            if (pace == path.Pace || knight.anim == null) return;
            knight.anim.speed = path.Pace = pace;
            if (pace > 1f) ThrottledLog.Info("knight-hurries", $"[Shots] P{path.Caster}: knight {path.Index} is behind the host's and hurries");
        }

        private const float StrikesFrom = 2.5f; // of its target, PhantomKnight.FixedUpdate

        // The rest of the way that it makes in a step at its pace.
        private static void Hurry(PhantomKnight knight, Path path)
        {
            if (path.Pace <= 1f || path.Held) return;
            var body = knight.rigidbody2D;
            bool dashes = Dashes(knight) && !Struck(knight);
            // Its dash has the same speed in every step. On its run it gets slower, by its own time.
            if (!dashes) body.velocity *= CatchUp.Slowed(body.drag, path.Pace, Time.fixedDeltaTime);
            Vector2 step = (path.Pace - 1f) * Time.fixedDeltaTime * body.velocity;
            if (dashes)
            {
                var target = ShotTargetSync.TargetOf(knight);
                if (target == null) return;
                step = Vector2.ClampMagnitude(step, Mathf.Max(0f, Vector2.Distance(body.position, target.transform.position) - StrikesFrom));
            }
            if (step != Vector2.zero) body.position += UpToWall(body.position, step);
        }

        private static int Number(Entity? target) => target != null ? target.GetInstanceID() : 0;

        // Not one that is gone: the knights of the cast before stay in the list until the next are made, and the number of a cast comes again. A word that was here before its knight went to
        // such a one and was lost, and the knight stood for 0.27 s and waited for it (shots-apart 2026-12-30_18-51-38, knights-dead-host).
        private static Path? Of(ShotTarget word) => _paths.Find(p => p.Knight != null && word.IsAbout(p.Caster, p.Cast, p.Index));

        private static Path? Of(PhantomKnight knight) => _paths.Find(p => ReferenceEquals(p.Knight, knight));

        private struct Was { internal int Left; internal bool Dashes; }

        private static void Note(PhantomKnight knight, string what)
        {
            if (Diagnostics.SyncRecorder.On) Diagnostics.SyncRecorder.Knight(ShotTargetSync.NameOf(knight), what, knight.rigidbody2D.position, StrikesLeft(knight), ShotTargetSync.TargetOf(knight));
        }

        private static void Before(PhantomKnight __instance, out Was __state)
        {
            __state = new Was { Left = StrikesLeft(__instance), Dashes = Dashes(__instance) };
            if (_paths.Count == 0 || !(Of(__instance) is Path path)) return;
            if (!Vanishes(__instance)) Hurries(__instance, path);
            if (Dashes(__instance)) return;
            // The game dashes one frame after it has gathered.
            path.Held = (path.Run.Waits(HostsWord.Waited(path.EndAt), NetManager.LastRttMs) || path.Late.IsEarly(Progress(__instance), path.EndAt, path.Gathers, Time.time)) && (path.Held || Gathered(__instance));
            if (path.Held) Gathered(__instance) = false;
        }

        // By the clock on the wall, as the host's words come, also in slow motion.
        private static float RunsNow(Path path) => Time.timeScale > 0f ? Time.deltaTime / Time.timeScale * path.Pace : 0f;

        // Guest: the host's knight was cut short in its last run (CutRun).
        private static void EndsAsTheHosts(PhantomKnight knight, Path path)
        {
            Vector2 ran = knight.rigidbody2D.position - path.StruckAt;
            if (!path.Last.Ends(RunsNow(path), ran.magnitude, Vanishes(knight), out float back)) return;
            if (!Vanishes(knight))
            {
                Vanish.Invoke(knight, null);
                if (path.HostFoundNone) ShotTargetSync.GoesForNobody(knight);
            }
            if (back > 0f) path.Run.GoesOver(-back * ran.normalized.x, -back * ran.normalized.y);
        }

        private static void After(PhantomKnight __instance, Was __state)
        {
            if (Dashes(__instance) && !__state.Dashes) Note(__instance, "out");
            if (_paths.Count > 0 && Of(__instance) is Path last && last.StruckLeft == 1) EndsAsTheHosts(__instance, last);
            if (_paths.Count > 0 && !Vanishes(__instance) && Of(__instance) is Path its)
            {
                if (ShotTargetSync.TargetOf(__instance) != null) its.LooksSince = -1f;
                if (SharedRun.IsOver(Progress(__instance), its.HostsOver) && its.HostsOver != SharedRun.Progress(1, true)) // that one: EndsAsTheHosts
                {
                    Vanish.Invoke(__instance, null);
                    if (its.HostFoundNone) ShotTargetSync.GoesForNobody(__instance);
                    return;
                }
            }
            int left = StrikesLeft(__instance);
            if (left < __state.Left) Note(__instance, "ends");
            if (left >= __state.Left || left <= 0 || !NetManager.SessionActive) return;
            var target = ShotTargetSync.TargetOf(__instance);
            var body = __instance.rigidbody2D;
            Vector2 at = body.position, seen = target != null ? at - (Vector2)target.transform.position : Vector2.zero, speed = body.velocity;
            if (NetManager.IsHost)
            {
                bool lives = target != null && Lives(target);
                float glides = SharedRun.Glides(speed.magnitude, body.drag, GathersFor(__instance));
                if (glides > SharedRun.FarthestGlide)
                    ThrottledLog.Info("knight-glide", $"[Shots] a phantom knight glides {glides:0.0} units, the word to the guests ends at {SharedRun.FarthestGlide:0.0}: theirs stays behind");
                ShotTargetSync.TellRunEnd(__instance, SharedRun.RoundOf(left, !lives, glides),
                    lives ? SharedRun.Pack(seen.x, seen.y) : SharedRun.PackFixed(at.x, at.y), SharedRun.Way(speed.x, speed.y));
                return;
            }
            if (Of(__instance) is Path path)
            {
                path.Run.EndsHere(left, seen.x, seen.y, target != null ? Number(target) : SharedRun.NoTarget, at.x, at.y);
                path.End = body.position;
                path.Ran = Vector2.zero;
                path.EndAt = Time.time;
                path.Gathers = GathersFor(__instance);
                path.Held = false;
            }
            ShotTargetSync.TurnsNow(__instance);
        }

        // By the picture of its blow, which goes on until the next dash. The length of the clip itself: that of the state could be the one at the knight's pace.
        private static float GathersFor(PhantomKnight knight)
        {
            if (knight.anim == null) return 0f;
            var state = knight.anim.GetCurrentAnimatorStateInfo(0);
            var clips = knight.anim.GetCurrentAnimatorClipInfo(0);
            float pace = state.speed * state.speedMultiplier;
            return SharedRun.Gathers(knight.chargeAnimThreshold, state.normalizedTime, clips.Length > 0 && clips[0].clip != null && pace > 0f ? clips[0].clip.length / pace : 0f);
        }

        private const float WallGap = 0.3f; // about half a knight

        // Only the walls: over a crate it came before, and its dash could not from the wrong side.
        private static Vector2 UpToWall(Vector2 from, Vector2 step)
        {
            return CopyPath.UpToWalls(from, step, WallGap, SeesWall);
        }

        private static bool SeesWall(Vector2 from, Vector2 way, out float distance, out Vector2 normal)
        {
            var wall = Physics2D.Linecast(from, from + way, ChaosCollisions.layerAllWall);
            distance = wall.distance;
            normal = wall.normal;
            return wall.collider != null;
        }

        // False: the game's own step, the dash, waits.
        private static bool Step(PhantomKnight __instance)
        {
            if (_paths.Count == 0 || !(Of(__instance) is Path path)) return true;
            Hurry(__instance, path);
            if (ShotTargetSync.TargetOf(__instance) is Entity target && target != null)
            {
                Vector2 stands = target.transform.position;
                _targets.Sees(Number(target), Time.time, stands.x, stands.y);
            }
            if (Struck(__instance))
            {
                path.Run.Strikes();
                if (path.Run.Step(path.Pace * Time.fixedDeltaTime, out float overX, out float overY)) __instance.rigidbody2D.position += UpToWall(__instance.rigidbody2D.position, new Vector2(overX, overY));
                return true;
            }
            var body = __instance.rigidbody2D;
            bool dashes = Dashes(__instance);
            if (!dashes) path.Ran = body.position - path.End;
            float still = dashes || path.Held ? 0f : SharedRun.Glides(body.velocity.magnitude, body.drag, path.Gathers - path.Pace * (Time.time - path.EndAt));
            float lacks = SharedRun.Lacks(path.Run.HostsGlide, path.Ran.magnitude, still);
            if (path.Run.Turns(path.Ran.x, path.Ran.y, out float wayX, out float wayY, lacks) && !dashes) body.velocity = body.velocity.magnitude * new Vector2(wayX, wayY);
            if (path.Held) body.velocity = Vector2.zero; // it would have dashed by now
            if (!path.Run.Step(path.Pace * Time.fixedDeltaTime, out float x, out float y))
            {
                if (!dashes || !AsksForSide(__instance, path)) return true;
                body.velocity = Vector2.zero;
                return false;
            }
            body.position += UpToWall(body.position, new Vector2(x, y));
            if (!dashes) return true;
            body.velocity = Vector2.zero;
            return false;
        }
    }
}
