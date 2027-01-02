using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Writes down what this copy of the game shows (positions, states, health, items, projectiles,
    /// effects), so that tools/SyncCompare can say where two screens differed. Two uses:
    /// the whole session to a file (test runs, Debug builds only), and the last 30 seconds in memory
    /// (the "Problem Recorder" setting; FeelKey saves them). Off by default.
    /// A recording holds game names and numbers only, never who is playing or from where.
    /// </summary>
    [ModFeature]
    internal static class SyncRecorder
    {
        private const byte ProblemRecorderSetting = 7;
        private const float SampleInterval = 0.1f;
        private const float StatInterval = 0.25f; // numbers and status effects
        private const float ClockInterval = 2f;
        private const float FlushInterval = 1f;
        private const float SameEffectInterval = 0.1f, SameEffectPlace = 1.5f, SameEffectSpot = 0.5f, SameMoment = 0.05f;
        private const float JumpDistance = 1.5f;
        private const long RingMs = 30000;
        private const int FloorSquare = 16;       // tiles; about what is on the screen
        private const float PictureSteps = 65536; // finer than a pixel of any tile set
        private const uint HashStart = 2166136261;
        private static readonly AccessTools.FieldRef<Enemy.LungeState, string> LungesWith =
            AccessTools.FieldRefAccess<Enemy.LungeState, string>("attackSkillID");
        private const int RingMaxRecords = 100000;
        private const string DeadState = "Dead";

        /// <summary>The one test every hook makes first.</summary>
        internal static bool On;

        private sealed class Wizard
        {
            public string Key = "", EntKey = "";
            public Player? Player;
            public Vector2 Recorded; // position in the last record
            public string State = ""; // then
            public FSM? Fsm;
            public int? Hp;
            public bool Dead;
            public readonly LookWatch Look = new LookWatch();
            // Of the slot, not of the wizard object: a new one is made for a round, and what the old one had and the new
            // one has not must still be written as 0.
            public readonly StatMemory Stats = new StatMemory();
            public readonly BodySigns Signs = new BodySigns();
            public readonly HashSet<string> Items = new HashSet<string>();
            public string Outfit = "";
            public readonly string[] Hand = new string[6];
            public readonly Dictionary<string, int> Charges = new Dictionary<string, int>(); // by arcana
        }

        private sealed class Foe
        {
            public string Key = "", EntKey = "";
            public Enemy Enemy = null!;
            public FSM? Fsm;
            public int? Hp;
            public bool Sampled;
            public bool Fallen; // the last boss gets up again
            public bool Lies;   // a card brings it: inactive until that has opened
            public LookWatch Look = new LookWatch();
            public readonly StatMemory Stats = new StatMemory();
            public readonly BodySigns Signs = new BodySigns();
            public Corners Way;
        }

        private struct StateOwner
        {
            public string Kind, Key;
            public Foe? Foe;
            public Entity Body;
        }

        private static bool _toFile, _toRing;
        private static Harmony? _harmony;
        private static WrittenBehind? _file, _closing;
        private static readonly RecordRing _ring = new RecordRing(RingMs, RingMaxRecords);

        private static string _role = "";
        private static int _slot;
        private static int _offsetMs;
        private static float _nextSample, _nextStats, _nextClock, _nextFlush, _longestFrame;
        private static bool _sceneChanged;
        private static string _loadedScene = ""; // the active scene can already be one that is still loading
        private static int? _gold, _plat;
        private static int _projectiles, _attacks, _agains, _pickups, _effects, _warnings;
        private static readonly Dictionary<Projectile, Sighting> _shownSince = new Dictionary<Projectile, Sighting>(); // of those recorded; the game uses them again
        private static readonly Dictionary<Projectile, Entity> _outUnseen = new Dictionary<Projectile, Entity>(); // taken back before recorded
        private static readonly Dictionary<ThrownItem, float> _thrownAt = new Dictionary<ThrownItem, float>(); // of those recorded

        private struct Sighting
        {
            public float Since;
            public int Frame;
            public Vector2 From;
        }
        private static readonly Dictionary<string, int> _minions = new Dictionary<string, int>();
        private struct LastEffect { public float When, Told; public Vector2 Where; public SpotLooks Looks; } // Told: the last record of it, "cos" or "hid"
        private static readonly Dictionary<string, LastEffect> _effectAt = new Dictionary<string, LastEffect>();

        private static readonly Wizard[] _wizards = new Wizard[NetManager.MaxSlots];
        private static readonly Dictionary<int, Foe> _foes = new Dictionary<int, Foe>();
        // Enemies without an id yet. A guest's boss begins its entrance before the host's word for it comes; looked at only from then on,
        // its picture would seem to begin in the middle. The same for a wizard's helper, which a guest's game makes itself (helpers 2026-12-28_06-15-27, 148.8 s).
        private static readonly Dictionary<Entity, LookWatch> _nameless = new Dictionary<Entity, LookWatch>();
        private static readonly List<Enemy> _namelessNow = new List<Enemy>();
        private static readonly List<Entity> _namelessHelpers = new List<Entity>();
        private static readonly Dictionary<int, LookWatch> _helpers = new Dictionary<int, LookWatch>();
        private static readonly Dictionary<FSM, StateOwner> _stateOwners = new Dictionary<FSM, StateOwner>();
        // The floor built last: layer, then square, then what is drawn there. A recording that begins later needs it too.
        // The floor itself is the game's (Level.tileGrid): some 34 MB, and not kept from here when it is over.
        private static readonly WeakReference _drawnOf = new WeakReference(null);
        private static readonly Dictionary<string, Dictionary<int, uint>> _drawn = new Dictionary<string, Dictionary<int, uint>>();
        private static readonly List<int> _gone = new List<int>();

        private static string Folder => Path.Combine(Paths.BepInExRootPath, "wol-recordings");

        private static void Init(ConfigFile cfg)
        {
#if DEBUG
            _toFile = cfg.Bind("Diagnostics", "SyncRecord", false,
                "DEBUG BUILDS ONLY. Record every online session to BepInEx/wol-recordings.").Value;
#endif
            _toRing = Settings.GetBool(ProblemRecorderSetting);
            Settings.Changed += id =>
            {
                if (id != ProblemRecorderSetting) return;
                _toRing = Settings.GetBool(ProblemRecorderSetting);
                _ring.Clear();
            };
#if DEBUG
            Pump.Add(995, "sync recorder", () => TimedTick());
#else
            Pump.Add(995, "sync recorder", () => Turn());
#endif
        }

        private static void Patch(Harmony harmony)
        {
            _harmony = harmony;
            // Whoever has "Problem Recorder" on has these lists too, so they are swept like the mod's own (GoneThings), and PatchCheck (Held.cs) asks for a row for each.
            // The pictures of the helpers were never let go of within a level, and a match in versus is one: every minion, turret and seeker of 51 rounds, with all that
            // hangs on them, 93 to 97 MB (soak-versus-4p 2026-12-30_15-26-47).
            GoneThings.Sweep(_helpers, (_, look) => look.BodyIsGone);
            GoneThings.Sweep(_nameless, (body, _) => body == null);
            // By the state machine, which is no thing of the engine: only its owner says whether it is gone. 96 MB after half an hour of co-op, more than all lists of the mod.
            GoneThings.Sweep(_stateOwners, (_, owner) => owner.Body == null);
            // Most shots are destroyed after their flight. One that stands in a list keeps its attack, whose it was and all that hangs on that one
            // in memory: 3600 after 20 minutes (playthrough-air 2026-12-28_10-42-22). The game has forgotten it, and nobody can ask for it again.
            GoneThings.Sweep(_shownSince, (shot, _) => shot == null);
            GoneThings.Sweep(_outUnseen, (shot, owner) => shot == null || owner == null); // a shot of a pool outlives its wizard
            GoneThings.Sweep(_thrownAt, (item, _) => item == null);
            GoneThings.Sweep(_staged, made => made == null);
            GoneThings.Sweep(_aside, (_, aside) => aside.Shots.TrueForAll(one => one.Value == null) && Time.frameCount - aside.Frame > AsideFrames);
            TurnRecorder.LetGoOfGone();
        }

        // A match in versus makes its wizards anew for each round and loads no scene (GoneThings). The last one of a slot whose player has left would stay.
        private static void ForgetGone()
        {
            foreach (var one in _wizards)
            {
                if (one == null || one.Player is null || one.Player != null) continue;
                one.Player = null;
                one.Fsm = null;
                one.Look.LetGo();
                one.Signs.LetGo();
            }
            BodySigns.LetGoOfGone();
#if DEBUG
            SoundRecorder.LetGoOfGone();
#endif
        }

        /// <summary>The recorder's own patches, if this player records: after all others, before the first connection.</summary>
        internal static void AddHooks(PatchQueue queue)
        {
            if (_toFile || _toRing) queue.Add("recorder", () => RecorderHooks.AddTo(queue, _harmony!));
        }

        private static void OnSessionEnd()
        {
            if (On) Stop();
        }

        private static void OnSceneLoaded(string scene)
        {
            // Scenes loaded on top of the current one are parts of it.
            if (SceneManager.GetActiveScene().name != scene) return;
            _loadedScene = scene;
            if (!On) return;
            _sceneChanged = true;
            RunRecorder.SceneChanged();
            Emit("scene", "-", scene);
        }

        // ── Recording on and off ─────────────────────────────────────────────

        private static void Start()
        {
            _role = NetManager.IsHost ? "host" : "guest";
            _slot = NetManager.OwnSlot;
            _offsetMs = NetManager.HostClockOffsetMs;
            _nextSample = _nextStats = _nextClock = 0f;
            _longestFrame = 0f;
            _sceneChanged = false;
            _gold = _plat = null;
            _projectiles = _attacks = _agains = _pickups = _effects = 0;
            TurnRecorder.Clear();
            EndRecorder.Clear();
            _shownSince.Clear();
            _aside.Clear();
            _outUnseen.Clear();
            _thrownAt.Clear();
            _minions.Clear();
            _effectAt.Clear();
#if DEBUG
            LitEffects.Clear();
            TitleWatch.Clear();
#endif
            for (int i = 0; i < _wizards.Length; i++)
                _wizards[i] = new Wizard { Key = RecordWriter.Int(i), EntKey = "w" + RecordWriter.Int(i) };
            _foes.Clear();
            _fallen.Clear();
            _helpers.Clear();
            _nameless.Clear();
            _toPlace.Clear();
            HandEffects.Clear();
            _staged.Clear();
            _stateOwners.Clear();
            RunRecorder.Reset();
#if DEBUG
            _sounds = 0;
            SoundRecorder.Reset();
#endif

            var hooks = new PatchQueue(); // empty, unless the player turned recording on just now
            RecorderHooks.AddTo(hooks, _harmony!);
            hooks.RunAll();
            if (_toFile) OpenFile();
            On = true;
            Plugin.Log.LogInfo($"[Recorder] on (whole session: {_file != null}, last 30 s: {_toRing})");

            EmitClock();
            Emit("scene", "-", _loadedScene);
            foreach (var known in EnemyStateSync.SnapshotIds())
                if (known.Value != null) EnemyBound(known.Value, known.Key);
            if (Level.tileGrid != null && NextLevelLoader.InTierScene(_loadedScene) && !LoadingScreen.loading)
                FloorBuilt(Level.tileGrid);
            foreach (var drop in FloorLootSync.LyingNow()) LootShown(drop);
        }

        private static void Stop()
        {
            On = false;
            HandEffects.Clear();
            _ring.Clear();
            CloseFile();
            Plugin.Log.LogInfo("[Recorder] off");
        }

#if DEBUG
        // Test scenarios call this when they are through: until the game quits nobody plays the
        // wizards any more, so what the screens show then says nothing. One that cuts its own
        // connection calls it too, and records again (forGood false) from the next session on.
        internal static void EndFile(bool forGood = true)
        {
            if (forGood) _toFile = false;
            CloseFile();
        }
#endif

        private static void OpenFile()
        {
#if DEBUG
            _cost = new RecorderCost(System.Diagnostics.Stopwatch.Frequency);
#endif
            FileWork(() =>
            {
                var utc = DateTime.UtcNow;
                string name = RecordWriter.FileName(_role, _slot, utc, null);
                _file = new WrittenBehind("recording", () => Create(name));
                _file.Write(RecordWriter.FirstLine + "\n");
                _file.Write(RecordWriter.Line(HostMs(), Header(utc)) + "\n");
                // The header's time has whole seconds. With the rest a frame can be laid beside the harness's captures.tsv.
                _file.Write(RecordWriter.Line(HostMs(), RecordWriter.Body("feel", "-", "startMs", N(utc.Millisecond))) + "\n");
#if DEBUG
                // SyncCompare judges the frame rate by what the test asked for (-TargetFps).
                if (AutoTest.SaveSandbox.HeldFps > 0)
                    _file.Write(RecordWriter.Line(HostMs(), RecordWriter.Body("feel", "-", "heldFps", N(AutoTest.SaveSandbox.HeldFps))) + "\n");
#endif
            });
        }

        private static void CloseFile()
        {
#if DEBUG
            foreach (string what in _stepsNamed.ToList()) StepOver(what);
#endif
            if (_file != null) FileWork(() =>
            {
                _file!.Write(RecordWriter.Line(HostMs(), RecordWriter.End) + "\n");
                _file.Close(); // its last lines are written meanwhile, see FinishSaves
                _closing = _file;
#if DEBUG
                Plugin.Log.LogInfo("[Recorder] cost: " + _cost);
#endif
            });
            _file = null;
        }

        private static StreamWriter Create(string name)
        {
            Directory.CreateDirectory(Folder);
            return new StreamWriter(Path.Combine(Folder, name), false, new UTF8Encoding(false));
        }

        // A full or read-only disk must not disturb the game: recording to files ends.
        private static bool FileWork(Action work)
        {
            try
            {
                work();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                FileFailed(e);
                return false;
            }
        }

        private static void FileFailed(Exception e)
        {
            Plugin.Log.LogError($"[Recorder] Could not write a recording: {e.GetType().Name}");
            _file = null;
            _toFile = false;
        }

        private static string Header(DateTime utc)
        {
#if DEBUG
            string scenario = Plugin.AutoTestScenario.Value;
#else
            string scenario = "";
#endif
            return RecordWriter.Header(_role, _slot, PluginInfo.Version, NetManager.ProtocolVersion, scenario, utc);
        }

        /// <summary>True while the last 30 seconds are being kept.</summary>
        internal static bool CanSaveRecent => On && _toRing && _ring.Count > 0;

        private static readonly BackgroundSave _saves = new BackgroundSave();

        /// <summary>
        /// Writes the last 30 seconds to their own file, away from the game's thread: at the moment that felt wrong
        /// the game must not stop as well. Whether it worked is told some frames later. Needs CanSaveRecent.
        /// </summary>
        internal static void SaveRecent(uint dumpId, Action<bool> done)
        {
            var utc = DateTime.UtcNow;
            string name = RecordWriter.FileName(_role, _slot, utc, dumpId), header = Header(utc);
            var records = new RecordRing(_ring);
            _saves.Start(() =>
            {
                using (var file = Create(name)) records.WriteTo(file, header);
            }, error =>
            {
                if (error == null) Plugin.Log.LogInfo($"[Recorder] saved {records.Count} records to {name}");
                else Plugin.Log.LogError($"[Recorder] Could not save the last 30 seconds: {error}");
                done(error == null);
            });
        }

        /// <summary>The game is closing.</summary>
        internal static void FinishSaves()
        {
            bool closed = _closing == null || _closing.IsWritten(2000);
            if (!_saves.Finish(2000) || !closed) Plugin.Log.LogWarning("[Recorder] The last recording is not complete.");
        }

        private static readonly GameClock _gameClock = new GameClock();

        /// <summary>How long ago on the clock something was that was so long ago in the game's time.</summary>
        internal static float OnClock(float since) => _gameClock.Ago(since, Time.time, Time.unscaledTime);

        internal static long HostMs() => LocalMs() + _offsetMs;

        // All rows of one look have the time at which it began (TurnClock.cs).
        private static readonly TurnClock _turn = new TurnClock();
        private static long LocalMs() => _turn.Read(NetManager.LocalClockMs);

        private static void Turn()
        {
            _turn.Begin(NetManager.LocalClockMs);
            try { Tick(); }
            finally { _turn.End(); }
        }

#if DEBUG
        private static readonly System.Collections.Generic.List<Network.StickNotes.Note> _sticks = new System.Collections.Generic.List<Network.StickNotes.Note>();

        // Whether a touch of the stick was lost on the way shows in these (Network/RunOut.cs).
        private static void TickSticks()
        {
            Network.StickNotes.TakeInto(_sticks);
            foreach (var note in _sticks) Emit("stick", N(note.Slot), N(note.Stick.x), N(note.Stick.y), N(note.Seq));
            _sticks.Clear();
        }
#endif

#if DEBUG
        private static RecorderCost? _cost;
        private static bool _inTurn;

        private static void TimedTick()
        {
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            _inTurn = true;
            try { Turn(); }
            finally { _inTurn = false; }
            if (On) _cost?.Turn(System.Diagnostics.Stopwatch.GetTimestamp() - from);
        }

        private static void Emit(string kind, string key, params string[] fields)
        {
            long from = _inTurn ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            Write(kind, key, fields);
            if (!_inTurn) _cost?.Between(System.Diagnostics.Stopwatch.GetTimestamp() - from);
        }

        private static void Write(string kind, string key, string[] fields)
#else
        private static void Emit(string kind, string key, params string[] fields)
#endif
        {
            long local = LocalMs();
            if (_toRing) _ring.Add(local, local + _offsetMs, kind, RecordWriter.Body(kind, key, fields));
            if (_file == null) return;
            // As FileWork, but without something made for each record.
            try { RecordWriter.WriteTo(_file, local + _offsetMs, kind, key, fields); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { FileFailed(e); }
        }

        private static string N(float value) => RecordWriter.Num(value);
        private static string N(int value) => RecordWriter.Int(value);

        // ── Once per frame ───────────────────────────────────────────────────

        private static void Tick()
        {
            _saves.Poll();
            _gameClock.Note(Time.time, Time.unscaledTime);
            // The hooks need the feature to be patched. A guest waits for the first answer to its ping: before that it does not know the host's clock.
            bool want = _harmony != null && (_toFile || _toRing) && NetManager.IsConnected && (NetManager.IsHost || On || NetManager.LastRttMs >= 0);
            if (want != On)
            {
                if (want) Start();
                else Stop();
            }
            if (!On) return;

            float now = Time.unscaledTime;
            _longestFrame = Mathf.Max(_longestFrame, Time.unscaledDeltaTime);
            if (_offsetMs != NetManager.HostClockOffsetMs || now >= _nextClock) EmitClock();

            bool sample = now >= _nextSample;
            if (sample) _nextSample = now + SampleInterval;
            if (_toPlace.Count > 0) WriteUnplaced();
            HandEffects.Tick();
#if DEBUG
            TickSticks();
#endif
            TickWizards(sample);
            TickEnemies(sample);
            TickHelpers();
            TurnRecorder.Tick();
            EndRecorder.Tick();
            if (now >= _nextStats)
            {
                _nextStats = now + StatInterval;
                if (!LoadingScreen.loading)
                {
                    SampleStats();
#if DEBUG
                    long from = System.Diagnostics.Stopwatch.GetTimestamp(), used = GC.GetTotalMemory(false);
                    SampleSigns();
                    _cost?.Look(System.Diagnostics.Stopwatch.GetTimestamp() - from, GC.GetTotalMemory(false) - used);
#else
                    SampleSigns();
#endif
                }
            }
            _sceneChanged = false;
#if DEBUG
            SoundRecorder.Sample(now);
            LitEffects.Sample(now);
            TitleWatch.Tick();
#endif
            if (RunRecorder.LoadingShows() is int covered) Emit("veil", "-", N(covered));
            if (RunRecorder.SlowMotion() is int slow) Emit("slow", "-", N(slow));
            if (sample)
            {
                SampleWallets();
                RunRecorder.Sample((name, value) => Emit("run", name, N(value)));
                if (!LoadingScreen.loading) Feel("frameMs", _longestFrame * 1000f);
                _longestFrame = 0f;
            }

            if (_file != null && now >= _nextFlush)
            {
                _nextFlush = now + FlushInterval;
                FileWork(() => _file!.Flush());
            }
        }

        // The offset in a clk record is the one used from that record on.
        private static void EmitClock()
        {
            _offsetMs = NetManager.HostClockOffsetMs;
            _nextClock = Time.unscaledTime + ClockInterval;
            if (_role != "host") Emit("clk", "-", N(_offsetMs), N(NetManager.LastRttMs));
        }

        private static void TickWizards(bool sample)
        {
            var players = GameController.playerScripts;
            if (players == null) return;
            for (int slot = 0; slot < players.Length && slot < _wizards.Length; slot++)
            {
                var w = _wizards[slot];
                var p = players[slot];
                // Player.Start makes the states, and in the same go the status bar, the robe and the relic.
                // Until then, for one frame, it has a default health that no screen shows.
                if (p == null || p.fsm == null) continue;
                if (!ReferenceEquals(p, w.Player))
                {
                    w.Player = p;
                    w.Hp = null;
                    // Its numbers at once, not by the clock: it may be there for less than one look. The hub showed for 0.09 s between two loading screens;
                    // the host's look fell into it and the guest's did not (join-state 2026-12-29_01-22-18, 10.2 s).
                    _nextStats = 0f;
                }
                w.Fsm = FollowStates(w.Fsm, p.fsm, "wst", w.Key, p);
                PollHp(p.health, ref w.Hp, w.EntKey);
                w.Signs.Follow(p, Time.time);
                CompareCharges(w, p.assignedSkills);
                Watch(w.Look, p, w.EntKey, WizardMoves.PutsOf(slot));

                string state = StateName(p.fsm);
                bool dead = state == DeadState;
                if (dead && !w.Dead) Emit("dead", w.EntKey);
                w.Dead = dead;

                // Also at once when it was put somewhere else, or a short stay there would not be recorded, and with each new
                // state: a dash that a blow ends goes there and back between two samples.
                var pos = p.transform.position;
                if (!sample && state == w.State && Vector2.Distance(pos, w.Recorded) < JumpDistance) continue;
                w.State = state;
                w.Recorded = pos;
                Emit("wiz", w.Key, N(pos.x), N(pos.y), N(w.Hp ?? 0), state, N((int)p.facingDirection), w.Look.Clip);
                if (p.inventory != null) CompareItems(w, p.inventory.itemDict.Keys);
                CompareWear(w, p);
            }
        }

        private static void Watch(LookWatch look, Entity body, string key, int puts = 0)
        {
            var moved = look.Frame(body, puts);
            if (look.TakeOver() is string[] shown) Emit("pic", key, shown);
            if (moved != null) Emit("move", key, moved);
        }

        // Minions, turrets, seekers and familiars of wizards. The host gives each an id, which both screens know.
        private static void TickHelpers()
        {
            foreach (var netId in EnemyStateSync.Puppets)
            {
                if (netId == null || netId.Entity == null || netId.Entity is Enemy) continue;
                if (!_helpers.TryGetValue(netId.Id, out var look))
                {
                    if (_nameless.TryGetValue(netId.Entity, out look)) _nameless.Remove(netId.Entity);
                    else look = new LookWatch();
                    look.Key = "h" + N(netId.Id);
                    _helpers[netId.Id] = look;
                }
                // Not judged: what a helper did when its picture is another one (a minion of water stood for 0.6 s on one screen only, and nothing said why).
                look.States = FollowStates(look.States, netId.Entity.fsm, "hst", look.Key, netId.Entity);
                Watch(look, netId.Entity, look.Key);
            }
            _namelessHelpers.Clear();
            WizardHelpers.UnnamedInto(_namelessHelpers);
            foreach (var helper in _namelessHelpers)
                if (helper != null) WatchNameless(helper);
        }

        private static void CompareCharges(Wizard w, Player.SkillState?[] arcana)
        {
            if (arcana == null) return;
            foreach (var one in arcana)
            {
                if (one == null || !one.isChargeSkill) continue;
                int count = one.cooldownRef.chargeCount;
                if (w.Charges.TryGetValue(one.skillID, out int last) && last == count) continue;
                w.Charges[one.skillID] = count;
                Emit("chg", w.Key, one.skillID, N(count));
            }
            // One that was given away ends at 0: where its count stood then says nothing any more.
            List<string>? gone = null; // this runs in every frame
            foreach (string id in w.Charges.Keys)
                if (!Has(arcana, id)) (gone ??= new List<string>()).Add(id);
            if (gone == null) return;
            foreach (string id in gone)
            {
                w.Charges.Remove(id);
                Emit("chg", w.Key, id, "0");
            }
        }

        private static bool Has(Player.SkillState?[] arcana, string id)
        {
            foreach (var one in arcana)
                if (one != null && one.skillID == id) return true;
            return false;
        }

        // Outfit and arcana, by name and only when they change: a difference can then be told with the build that it belongs to (SyncCompare, Builds.cs). This is
        // asked for with every sample, so nothing is put together unless something is another one than before.
        private static void CompareWear(Wizard w, Player p)
        {
            bool same = p.outfitID == w.Outfit;
            for (int i = 0; i < w.Hand.Length; i++)
            {
                string id = i < p.assignedSkills.Length && p.assignedSkills[i] != null ? p.assignedSkills[i].skillID : "-";
                same &= id == w.Hand[i];
                w.Hand[i] = id;
            }
            if (same) return;
            w.Outfit = p.outfitID;
            Emit("wear", w.Key, string.IsNullOrEmpty(w.Outfit) ? "-" : w.Outfit, string.Join(",", w.Hand));
        }

        private static void CompareItems(Wizard w, ICollection<string> held)
        {
            foreach (string id in held)
                if (w.Items.Add(id)) Emit("item", w.Key, "+" + id);
            if (w.Items.Count == held.Count) return;
            foreach (string id in new List<string>(w.Items))
                if (!held.Contains(id))
                {
                    w.Items.Remove(id);
                    Emit("item", w.Key, "-" + id);
                }
        }

        // Where a body has come to lie, as the last blow pushed it: half a second after the death, or as it went.
        private sealed class Fallen
        {
            public string Key = "";
            public Transform Body = null!;
            public Vector2 At;
            public float Until;
        }

        private const float SlidesSec = 0.5f;
        private static readonly List<Fallen> _fallen = new List<Fallen>();

        private static void TickFallen()
        {
            if (_sceneChanged) _fallen.Clear();
            for (int i = _fallen.Count - 1; i >= 0; i--)
            {
                var one = _fallen[i];
                if (one.Body != null) one.At = one.Body.position;
                if (one.Body != null && Time.time < one.Until) continue;
                Emit("rest", one.Key, N(one.At.x), N(one.At.y));
                _fallen.RemoveAt(i);
            }
        }

        private static void TickEnemies(bool sample)
        {
            TickFallen();
            _gone.Clear();
            foreach (var pair in _foes)
            {
                var foe = pair.Value;
                var e = foe.Enemy;
                if (e == null)
                {
                    // Leaving a level removes its enemies too; that is not a death.
                    if (!_sceneChanged && !foe.Fallen) Emit("edie", foe.Key);
                    _gone.Add(pair.Key);
                    continue;
                }
                if (foe.Lies && e.gameObject.activeInHierarchy)
                {
                    foe.Lies = false;
                    Emit("wake", foe.Key);
                }
                foe.Fsm = FollowStates(foe.Fsm, e.fsm, "est", foe.Key, e, foe);
                PollHp(e.health, ref foe.Hp, foe.EntKey);
                foe.Signs.Follow(e, Time.time);
                Watch(foe.Look, e, foe.EntKey);
                string state = StateName(e.fsm);
                bool fell = state == DeadState && !foe.Fallen;
                foe.Fallen = state == DeadState;
                Vector2 at = e.transform.position;
                if (foe.Way.Turned(at.x, at.y, out float cornerX, out float cornerY) && foe.Sampled && !foe.Fallen) EmitPlace(foe, state, new Vector2(cornerX, cornerY));
                if (sample && (fell || !foe.Fallen))
                {
                    foe.Sampled = true;
                    EmitPlace(foe, state, at);
                }
                if (!fell) continue;
                if (!(e is FinalBoss) && foe.Look.TakeLast() is string[] last) Emit("pic", foe.EntKey, last);
                Emit("edie", foe.Key);
                _fallen.Add(new Fallen { Key = foe.Key, Body = e.transform, At = e.transform.position, Until = Time.time + SlidesSec });
                if (!(e is FinalBoss)) _gone.Add(pair.Key);
            }
            foreach (int id in _gone) Forget(id);
            WatchNameless();
        }

        private static void WatchNameless()
        {
            _namelessNow.Clear();
            SceneEnemySync.UnboundInto(_namelessNow);
            foreach (var enemy in _namelessNow) WatchNameless(enemy);
        }

        private static void WatchNameless(Entity body)
        {
            if (!_nameless.TryGetValue(body, out var look)) _nameless[body] = look = new LookWatch();
            look.Frame(body);
            look.TakeOver(); // without an id there is nothing to write it under
        }

        private static void EmitPlace(Foe foe, string state, Vector2 pos)
        {
            Emit("ene", foe.Key, N(pos.x), N(pos.y), N(foe.Hp ?? 0), state, N((int)foe.Enemy.facingDirection), foe.Look.Clip);
        }

        private static void Forget(int id)
        {
            if (_foes.TryGetValue(id, out var foe) && foe.Fsm != null) _stateOwners.Remove(foe.Fsm);
            _foes.Remove(id);
        }

        private static void PollHp(Health? health, ref int? last, string entKey)
        {
            if (health == null) return;
            int hp = health.CurrentHealthValue;
            if (hp == last) return;
            last = hp;
            Emit("hp", entKey, N(hp));
        }

        private static void SampleStats()
        {
            var players = GameController.playerScripts;
            for (int slot = 0; players != null && slot < players.Length && slot < _wizards.Length; slot++)
            {
                var w = _wizards[slot];
                if (players[slot] == null || !ReferenceEquals(players[slot], w.Player)) continue;
                StatReader.Wizard(players[slot], w.Stats, (name, value) => Emit("num", w.EntKey, name, N(value)));
            }
            foreach (var foe in _foes.Values)
                if (foe.Enemy != null) StatReader.Enemy(foe.Enemy, foe.Stats, (name, value) => Emit("num", foe.EntKey, name, N(value)));
        }

        private static void SampleSigns()
        {
            var players = GameController.playerScripts;
            for (int slot = 0; players != null && slot < players.Length && slot < _wizards.Length; slot++)
            {
                var w = _wizards[slot];
                if (players[slot] == null || !ReferenceEquals(players[slot], w.Player)) continue;
                w.Signs.Wizard(players[slot], (name, value) => Emit("sign", w.EntKey, name, N(value)));
            }
            foreach (var foe in _foes.Values)
                if (foe.Enemy != null) foe.Signs.Enemy(foe.Enemy, (name, value) => Emit("sign", foe.EntKey, name, N(value)));
        }

        internal static void RelicPutOn(Player wizard, Item relic)
        {
            int slot = wizard.playerID;
            if (slot >= 0 && slot < _wizards.Length && ReferenceEquals(wizard, _wizards[slot].Player)) _wizards[slot].Signs.PutsOn(relic);
        }

        // Gold is one purse for all wizards, so it is always recorded under slot 0. Platinum belongs
        // to each player's own save.
        private static void SampleWallets()
        {
            if (Player.goldWallet == null || Player.platWallet == null) return;
            // Whoever has played alone before still has that purse until the first wizard comes; the other screen has none yet (roles 2026-12-29_17-21-35, 0.0 s).
            if (_gold == null && Array.TrueForAll(_wizards, one => one.Player == null)) return;
            int gold = Player.goldWallet.balance, plat = Player.platWallet.balance;
            if (gold == _gold && plat == _plat) return;
            _gold = gold;
            _plat = plat;
            Emit("gold", "0", N(gold), N(plat));
        }

        // ── State machines ───────────────────────────────────────────────────

        private static string StateName(FSM? fsm) => fsm != null ? fsm.currentStateName : "";

        // Makes state entries of this machine count for the given wizard or enemy. The state it is
        // already in is recorded as its first one.
        private static FSM? FollowStates(FSM? followed, FSM? current, string kind, string key, Entity body, Foe? foe = null)
        {
            if (ReferenceEquals(followed, current)) return followed;
            if (followed != null) _stateOwners.Remove(followed);
            if (current == null) return null;
            _stateOwners[current] = new StateOwner { Kind = kind, Key = key, Foe = foe, Body = body };
            if (current.currentState != null) EmitState(kind, key, current.currentState);
            return current;
        }

        // Called before the game's FSM.ChangeState, because entering a state can itself change the
        // state again; recorded afterwards, those two would be in the wrong order.
        internal static void StateChanging(FSM fsm, string target, bool allowSelfTransition)
        {
            if (!_stateOwners.TryGetValue(fsm, out var owner)) return;
            // The game ignores a change to the current state, except for these.
            bool enters = fsm.currentState == null || fsm.currentState.name != target || allowSelfTransition
                          || target.Contains("Hurt") || target.Contains("Frozen");
            if (!enters || !fsm.HasState(target)) return;
            // An enemy that dashes several times turns here; between two samples the corner would be cut off.
            if (owner.Foe is { Sampled: true } foe && foe.Enemy != null) EmitPlace(foe, StateName(fsm), foe.Enemy.transform.position);
            EmitState(owner.Kind, owner.Key, fsm.GetState(target));
        }

        // A paused wizard that has a HUD on this screen is set to Idle while it is being destroyed.
        // No player can see that.
        internal static void WizardRemoved(Player wizard)
        {
            if (wizard.fsm != null) _stateOwners.Remove(wizard.fsm);
        }

        private static void EmitState(string kind, string key, IState state)
        {
            // HandleOverdrive says so before it asks for the state.
            if (kind == "wst" && state is Player.SkillState signature && signature.isUltimate) Emit(kind, key, state.name, signature.skillID, "signature");
            else if (kind == "wst") Emit(kind, key, state.name, state is Player.SkillState skill ? skill.skillID : "");
            else Emit(kind, key, state.name);
        }

        // ── Events from RecorderHooks (only while On) ────────────────────────

#if DEBUG
        // A test's own enemy that is meant to be on this screen only. The other screens record it if they have it.
        internal static Predicate<Enemy>? LeftOut;
#endif

        internal static void EnemyBound(Enemy enemy, int id)
        {
#if DEBUG
            if (enemy != null && LeftOut != null && LeftOut(enemy)) return;
#endif
            if (enemy == null || (_foes.TryGetValue(id, out var known) && ReferenceEquals(known.Enemy, enemy))) return;
            Forget(id);
            var foe = new Foe { Enemy = enemy, Key = N(id), EntKey = "e" + N(id), Lies = !enemy.gameObject.activeInHierarchy };
            if (_nameless.TryGetValue(enemy, out var look))
            {
                foe.Look = look;
                _nameless.Remove(enemy);
            }
            _foes[id] = foe;
            var pos = enemy.transform.position;
            Emit("esp", foe.Key, GameName(enemy), N(pos.x), N(pos.y));
            foe.Fsm = FollowStates(null, enemy.fsm, "est", foe.Key, enemy, foe);
        }

        internal static void LevelReset()
        {
            foreach (int id in new List<int>(_foes.Keys)) Forget(id);
            _helpers.Clear();
            _nameless.Clear();
        }

        // The pictures of one layer as they are drawn: which one a plain tile gets is decided while the
        // meshes are built and kept nowhere else. Every tile has four corners in both lists.
        internal static void LayerDrawn(TileGrid grid, string layer, Vector2[] picture)
        {
            if (!ReferenceEquals(grid, _drawnOf.Target)) _drawn.Clear();
            _drawnOf.Target = grid;
            var corners = grid.layerVertexData[layer].vertices;
            var squares = new Dictionary<int, uint>();
            for (int i = 0; i + 3 < Math.Min(corners.Length, picture.Length); i += 4)
            {
                int col = (int)corners[i + 2].x, row = -(int)corners[i + 2].y; // the tile's own place
                int square = SquareOf(row, col);
                uint hash = Mix(squares.TryGetValue(square, out uint before) ? before : HashStart, PlaceIn(row, col));
                foreach (char c in grid[row, col].layers[layer].tileSetName) hash = Mix(hash, c);
                for (int corner = i; corner < i + 4; corner++)
                    hash = Mix(Mix(hash, (int)Math.Round(picture[corner].x * PictureSteps)), (int)Math.Round(picture[corner].y * PictureSteps));
                squares[square] = hash;
            }
            _drawn[layer] = squares;
        }

        // For each square of the floor one number for its terrain (walls and pits stand on it) and one for
        // each layer of pictures that is drawn there. What is an object on the floor is not in it.
        internal static void FloorBuilt(TileGrid grid)
        {
            foreach (var room in Level.GridRoomTupleList) Emit("room", "-", room.Second.name);
            foreach (var hall in Level.GridHallTupleList) Emit("room", "-", hall.Second.name);
            for (int top = 0; top < grid.RowCount; top += FloorSquare)
                for (int left = 0; left < grid.ColCount; left += FloorSquare)
                {
                    uint terrain = TerrainOf(grid, top, left);
                    if (terrain == 0) continue;
                    var fields = new List<string> { N((float)left), N((float)-top), "terrain=" + terrain.ToString("x8") };
                    foreach (string layer in Tile.tileLayerNames)
                        if (ReferenceEquals(grid, _drawnOf.Target) && _drawn.TryGetValue(layer, out var squares) && squares.TryGetValue(SquareOf(top, left), out uint look))
                            fields.Add(layer + "=" + look.ToString("x8"));
                    Emit("til", N(left) + "," + N(-top), fields.ToArray());
                }
        }

        // 0: there are no tiles.
        private static uint TerrainOf(TileGrid grid, int top, int left)
        {
            uint hash = 0;
            for (int row = top; row < Math.Min(top + FloorSquare, grid.RowCount); row++)
                for (int col = left; col < Math.Min(left + FloorSquare, grid.ColCount); col++)
                {
                    var tile = grid[row, col];
                    if (tile != null) hash = Mix(Mix(hash == 0 ? HashStart : hash, PlaceIn(row, col)), (int)tile.terrain);
                }
            return hash;
        }

        private static int SquareOf(int row, int col) => row / FloorSquare * 10000 + col / FloorSquare;

        private static int PlaceIn(int row, int col) => row % FloorSquare * FloorSquare + col % FloorSquare;

        private static uint Mix(uint hash, int value) => unchecked((hash ^ (uint)value) * 16777619); // FNV-1a

        // What a test makes on each screen for itself, elsewhere or with another part to play: nothing to compare.
        private static readonly HashSet<GameObject> _staged = new HashSet<GameObject>();
        internal static void Staged(GameObject made) => _staged.Add(made);

        /// <param name="owner">Whose it is, for one that has no Start behind it and does not say so yet.</param>
        internal static void ProjectileSpawned(Projectile projectile, Entity? owner = null)
        {
            // The bosses' pools (WaterBarrage, FireArc, IceShard, WindArcherChargedArrow) call Start themselves for each use, and Unity
            // calls it once more for the first, at the latest in the next frame. A guest that came back has a new pool, the host a used one.
            if (_shownSince.TryGetValue(projectile, out var shown) && Time.frameCount - shown.Frame <= 1) return;
            if (_staged.Count > 0 && _staged.Contains(projectile.gameObject)) return;
            var pos = projectile.transform.position;
            EffectLook.Read(projectile, null, out _, out _, out string colour, out string layer);
            Emit("prj", N(++_projectiles), OwnerKey(owner ?? OwnerOf(projectile)), GameName(projectile), N(pos.x), N(pos.y), colour, layer);
            TurnRecorder.Shot(N(_projectiles), projectile);
            if (_aside.Count > 0 && _aside.TryGetValue(OwnerKey(owner ?? OwnerOf(projectile)), out var aside) && Time.frameCount - aside.Frame <= 2)
                aside.Shots.Add(new KeyValuePair<int, Projectile>(_projectiles, projectile));
            EndRecorder.Watch("p" + N(_projectiles), projectile, GameName(projectile));
            _shownSince[projectile] = new Sighting { Since = Time.unscaledTime, Frame = Time.frameCount, From = pos };
            if (_outUnseen.TryGetValue(projectile, out var taker))
            {
                _outUnseen.Remove(projectile);
                ProjectileTakenBack(projectile, taker);
            }
        }

        /// <summary>It was there, however short: written down now if the game has not announced it.</summary>
        internal static void ProjectileEnds(Projectile projectile)
        {
            if (!_shownSince.ContainsKey(projectile)) ProjectileSpawned(projectile);
        }

        // Six attacks of enemies do not write into their shot whose it is. A boss's do not either, some of them: those stay without an owner.
        private static Entity? OwnerOf(Projectile shot) => shot.parentEntity != null ? shot.parentEntity : EnemyShots.MakerOf(shot);

        // The same for one whose maker keeps no time. One can go out in the very call that announces it, before the
        // handler of the recorder has run: it is noted as taken back when that comes.
        internal static void ProjectileTakenBack(Projectile projectile, Entity owner)
        {
            if (!_shownSince.TryGetValue(projectile, out var seen))
            {
                _outUnseen[projectile] = owner;
                return;
            }
            _shownSince.Remove(projectile);
            float flown = Vector2.Distance(seen.From, projectile.transform.position);
            Emit("back", OwnerKey(owner), GameName(projectile), N(Time.unscaledTime - seen.Since), N(flown));
        }

        // One that the host never had goes out again. How long this screen showed it, in seconds.
        // there false: it had ended by itself, and nothing was taken back.
        // It can go out in the very call that makes it, if the host's word was there before: the game announces it only in the next frame, and then no more. Its strike
        // is written down already and stood alone in the comparison (missile-cloud-versus 2026-12-28_23-15-35, 22.7 s). So it is announced here.
        internal static void ProjectileTakenBack(Projectile projectile, Entity owner, float shownFor, bool there)
        {
            if (there && !_shownSince.ContainsKey(projectile)) ProjectileSpawned(projectile, owner);
            Emit("back", OwnerKey(owner), GameName(projectile), N(shownFor), there ? "there" : "ended");
        }

        // One that the game had destroyed already: by its name.
        internal static void ProjectileTakenBack(string name, Entity owner, float shownFor, bool there) =>
            Emit("back", OwnerKey(owner), name, N(shownFor), there ? "there" : "ended");

        /// <summary>A test keeps this state of the host's enemy back here, longer than a guest ever would by itself.</summary>
        internal static void HeldBack(int enemy, string state) => Emit("held", N(enemy), state);

        // The same for a thrown axe, a wave and the like. Its strikes are written down under its own name or that of the arcana.
        // there = 0: it had ended by itself, and nothing was taken back.
        internal static void ThingTakenBack(int slot, string name, string skill, float shownFor, bool there) =>
            Emit("gone", "w" + N(slot), name, skill, N(shownFor), there ? "1" : "0");

        /// <summary>A sound of a refused cast was cut off after that time (RefusedSounds). left: how much of it was still to come. taken: not by the mod, the game needed its source for
        /// another sound. The comparison tells one that the host's cast has too (tools/SyncCompare/SoundsCutOff.cs).</summary>
        internal static void SoundCutOff(int slot, string name, float heardFor, float left, bool taken) => Emit("hush", "w" + N(slot), name, N(heardFor), N(left), taken ? "1" : "0");

        /// <summary>A shot that the host has too struck once more here, and the host's word that his did not came after that and ended it (RoomForStroke). at: where the host's was.</summary>
        internal static void StrokeEndedByTheWord(int slot, string skill, Vector2 at) => Emit("over", "w" + N(slot), skill, N(at.x), N(at.y));

        /// <summary>The host's word which way this strike goes came when it was to be seen already. degrees: the host's way (RogueTurns).</summary>
        internal static void StrikeTooEarly(string which, int degrees) => Emit("late", which, N(degrees));

        /// <summary>A strike at somebody whom the host's did not meet, and nothing takes it back (TouchUndo).</summary>
        internal static void StrikeOnlyHere(string which) => Emit("only", which);

        /// <summary>What a thing showed as it came was wiped away with it after that time (RefusedLooks).</summary>
        internal static void LookTakenBack(int slot, string name, Vector2 at, float shownFor) => Emit("wipe", "w" + N(slot), name, N(at.x), N(at.y), N(shownFor));

        /// <summary>The cast that this wizard is in began here only, because its player's release came a moment too late, and is ended now
        /// (PlayerStateSync.EndExtraCast). To be called before it leaves its state.</summary>
        internal static void ExtraCastEnds(int slot, string skill)
        {
            if (On) Emit("xtra", "w" + N(slot), skill);
        }

        // The same for what an enemy threw. Its owner is the one that its attack is written down with.
        internal static void ThrownTakenBack(ThrownItem item)
        {
            if (!_thrownAt.TryGetValue(item, out float at)) return;
            _thrownAt.Remove(item);
            var attack = item.GetComponentInChildren<Attack>();
            Emit("gone", OwnerOf(attack), GameName(item), attack?.atkInfo?.skillID ?? "", N(Time.unscaledTime - at), "1");
        }

        // The same for what an enemy struck with, as a zone enemy's waves. Several are made at once, so with the place.
        internal static void StrikeTakenBack(Component strike, string skill, float shownFor)
        {
            // An attack is written down where it hurts: at the tip of a lance. A wave has many, of which most lie elsewhere until it comes to them.
            var hurts = strike.GetComponentsInChildren<Attack>(true);
            var at = (hurts.Length == 1 ? hurts[0].transform : strike.transform).position;
            Emit("gone", "-", GameName(strike), skill, N(shownFor), "1", N(at.x), N(at.y));
        }

        internal static void AttackSet(Attack attack)
        {
            var info = attack.atkInfo;
            if (info == null || IsPutBack(attack, info)) return;
            if (_staged.Count > 0 && _staged.Contains(attack.transform.root.gameObject)) return;
            if (IsReused(attack)) _toPlace.Add(attack);
            else Strikes(attack, info.skillID, StrikesFrom(attack));
        }

        // The box of a phantom knight's blow lies where the picture of its dash had it, 2.4 units to the side to which the knight dashed; the blow's own picture moves it a frame later.
        // One that stood on a dead enemy had dashed downwards on the guests and upwards on the host. It struck upwards on all screens, as told (KnightRuns.FaceToStrike), and was
        // written down 4.7 units apart (moments-random-fight 2026-12-29_18-57-21, 298.3 s). So its place is the knight's own; to which side it strikes is in "turn".
        private static Vector2 StrikesFrom(Attack attack) =>
            attack.GetComponentInParent<PhantomKnight>() is PhantomKnight knight && knight != null ? knight.transform.position : attack.transform.position;

        private static void Strikes(Attack attack, string name, Vector2 place)
        {
            EmitAttack(attack, name, place);
            TurnRecorder.Strike(N(_attacks), attack);
            // An enemy's body is recorded itself. Everything else that hurts can move by itself, and is written down where it began and where it was last.
            if (!OwnerOf(attack).StartsWith("w", StringComparison.Ordinal) && attack.GetComponentInParent<Entity>() != null) return;
            if (attack.GetComponentInParent<Player>() != null) EndRecorder.OfTheBody("a" + N(_attacks), place);
            else EndRecorder.Watch("a" + N(_attacks), attack, name);
        }

        /// <summary>
        /// A strike of something that got its data before, elsewhere: a piece of a wave, or an attack that the game lets strike once more. "atk" has only the
        /// place where the data was set, and the ice boss's last pieces of ice hurt 4 units from where a guest saw them with nothing in the recording.
        /// The table of all of them: coverage/strikes.tsv.
        /// </summary>
        /// <param name="nth">Which piece of the wave, 0: none.</param>
        internal static void StrikesAgain(Attack attack, Vector2 place, int nth)
        {
            if (attack.atkInfo != null) Emit("again", N(++_agains), OwnerOf(attack) is { Length: > 0 } owner ? owner : "-", attack.atkInfo.skillID, N(place.x), N(place.y), N(nth));
        }

        // The game's own reused circle or box gets its data first and its place after that. Until then it is where another attack had it: the swords of a Chaos
        // Sword Storm were written down on the grid of the storm before (spells-chaos 2026-12-28_06-16-24, 126.4 and 129.8 s).
        private static readonly List<Attack> _toPlace = new List<Attack>();

        private static bool IsReused(Attack attack) =>
            attack.GetComponent<AttackGeneric>() != null || attack.transform.parent != null && attack.transform.parent.GetComponent<AttackGeneric>() != null;

        internal static void AttackPlaced(Attack attack, Vector2 place)
        {
            if (_toPlace.Remove(attack) && attack.atkInfo != null) Strikes(attack, attack.atkInfo.skillID, place);
        }

        // One that got its data and no place.
        private static void WriteUnplaced()
        {
            foreach (var attack in _toPlace)
                if (attack != null && attack.atkInfo != null) Strikes(attack, attack.atkInfo.skillID, attack.transform.position);
            _toPlace.Clear();
        }

        // Every lunge puts the data of the ordinary attack back as it ends. Nothing strikes then, and a copy that a blow stops in
        // the middle of its lunge does so elsewhere.
        private static bool IsPutBack(Attack attack, AttackInfo info) =>
            attack.entityScript is Enemy enemy && attack == enemy.attack && enemy.fsm != null && enemy.fsm.currentState is Enemy.LungeState lunge
            && info.skillID == enemy.attackSkillID && info.skillID != LungesWith(lunge);

        // With the direction in which it flies, and the one that the archer's line showed until now.
        internal static void ArrowShot(Enemy archer, Projectile? arrow)
        {
            var info = arrow != null && arrow.attackBox != null ? arrow.attackBox.atkInfo : null;
            if (info == null) return;
            var at = arrow!.transform.position;
            var way = arrow.moveVector.normalized;
            var line = ArcherAim.LineOf(archer);
            if (line == null) Emit("atk", N(++_attacks), OwnerKey(archer), info.skillID, N(at.x), N(at.y), N(way.x), N(way.y));
            else Emit("atk", N(++_attacks), OwnerKey(archer), info.skillID, N(at.x), N(at.y), N(way.x), N(way.y), N(line.aimVector.x), N(line.aimVector.y));
        }

        internal static void Thrown(ThrownItem item)
        {
            // An enemy that leaps, a seeker that is called: on guests its body follows the host's and not this target. A guest's seeker
            // gets its id a moment after it is thrown, so only the guest had written it.
            if (item.GetComponent<EnemyNetId>() != null || item.GetComponent<Seeker>() != null) return;
            // A guest's jumps at once and bends in the air when the host's goes for another (PhantomTargetSync): written as it lands.
            if (item.GetComponent<PhantomLancer>() != null) return;
            _thrownAt[item] = Time.unscaledTime;
            var attack = item.GetComponentInChildren<Attack>();
            string by = ThrownBy(item);
            EmitAttack(attack, GameName(item), item.targetPosition, by);
            if (OwnerOf(attack, by).StartsWith("w", StringComparison.Ordinal)) EndRecorder.Watch("a" + N(_attacks), item);
        }

        // It turned in flight to where the host's comes down. The comparison puts the new place into the line that Thrown wrote.
        internal static void ThrownTurned(ThrownItem item, Vector2 from, Vector2 to) =>
            Emit("bend", OwnerOf(item.GetComponentInChildren<Attack>(), ThrownBy(item)), GameName(item), N(from.x), N(from.y), N(to.x), N(to.y));

        // A thrown axe and the like keeps itself whose it is; its attack learns that only as it strikes, if at all.
        private static string ThrownBy(ThrownItem item)
        {
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var field = item.GetType().GetField("skillCat", Own) ?? item.GetType().GetField("skillCategory", Own);
            return field?.GetValue(item) as string ?? "";
        }

        internal static void LancerLands(PhantomLancer lancer)
        {
            var jump = lancer.GetComponent<ThrownItem>();
            if (jump != null) EmitAttack(jump.GetComponentInChildren<Attack>(), GameName(jump), jump.targetPosition);
        }

        // The game knows which wizard an attack comes from, but of an enemy's only when it is part of its body.
        private static string OwnerOf(Attack? attack, string thrownBy = "")
        {
            return RecordWriter.WizardOwner(attack?.atkInfo?.skillCategory, thrownBy) ?? OwnerKey(EntityOf(attack));
        }

        // An attack learns whose it is in the frame after it first became active (ComponentBase.Start, the same search). An enemy that
        // strikes for the first time in the call that switches its attack on was written without an owner, on whichever screen that was.
        private static Entity? EntityOf(Attack? attack)
        {
            if (attack == null || attack.entityScript != null) return attack != null ? attack.entityScript : null;
            var own = attack.GetComponent<Entity>();
            var parent = attack.transform.parent;
            if (own == null && parent != null) own = parent.GetComponent<Entity>();
            if (own != null) return own;
            var shot = attack.GetComponentInParent<Projectile>();
            return shot != null ? EnemyShots.MakerOf(shot) : null;
        }

        private static void EmitAttack(Attack? attack, string name, Vector2 place, string thrownBy = "") =>
            Emit("atk", N(++_attacks), OwnerOf(attack, thrownBy), name, N(place.x), N(place.y));

        private static string OwnerKey(Entity? owner)
        {
            if (owner is Player player) return "w" + N(player.playerID);
            var id = owner != null ? owner.GetComponent<EnemyNetId>() : null;
            return id != null ? "e" + N(id.Id) : "";
        }

        internal static void MinionAppeared(Entity minion)
        {
            string name = GameName(minion);
            _minions.TryGetValue(name, out int seq);
            _minions[name] = ++seq;
            var pos = minion.transform.position;
            Emit("min", N(seq), name, N(pos.x), N(pos.y));
            EndRecorder.Watch("m" + name + "." + N(seq), minion);
        }

        internal static void OrbMade(OrbMetalFamiliar __instance) => Orb(__instance, "made");

        internal static void OrbBursts(OrbMetalFamiliar.BurstAttackState __instance) => Orb(__instance.parent as OrbMetalFamiliar, "burst");

        internal static void OrbGone(OrbMetalFamiliar.MetalDeadState __instance) => Orb(__instance.parent as OrbMetalFamiliar, "gone");

        // By the number that both screens know it by; 0 where it has none yet.
        private static void Orb(OrbMetalFamiliar? orb, string what)
        {
            if (orb == null) return;
            var pos = orb.transform.position;
            int id = orb.fsm != null && EnemyStateSync.IdOf(orb.fsm) is { } netId ? netId.Id : 0;
            Emit("orb", N(id), what, N(pos.x), N(pos.y));
        }

        internal static void PickedUp(string kind, string id, Component pickup)
        {
            var pos = pickup.transform.position;
            Emit("pick", N(++_pickups), kind, id, N(pos.x), N(pos.y));
        }

        // Loot on the floor, under the host's id, with the place where it comes to rest. How it gets there
        // and how it flies to a wizard is decoration and not recorded.
        internal static void LootShown(FloorDrop drop)
        {
            if (!On) return;
            string which = drop.Kind == FloorDropKind.Gold ? N(drop.Coin) : drop.Name;
            Emit("loot", N(drop.Id), drop.Kind.ToString(), which, N(drop.RestX), N(drop.RestY));
        }

        // taker: the wizard that this screen shows it go to; null when it only went.
        internal static void LootGone(int id, Player? taker)
        {
            if (On) Emit("lgon", N(id), taker != null ? OwnerKey(taker) : "-");
        }

        // The own wizard seemed to pick it up, with its sound, and the host's did not.
        internal static void LootTakenBack(FloorDrop drop, float shownFor)
        {
            if (On) Emit("back", "loot", drop.Kind.ToString(), N(shownFor));
        }

        // Some effects are started again every frame; one record per name and tenth of a second is enough.
        // A number that stands over a wizard or an enemy on this screen: "Guard" is -1.
        internal static void NumberShown(HitNumber hit) =>
            Emit("dmg", TargetKey(hit), N(hit.Guard ? -1 : hit.Damage), hit.Critical ? "1" : "0", N((int)hit.Color));

        // Every single hit: on the host those that count, on a guest what its own copy of the attack came to, which is not shown.
        internal static void HitCounted(HitNumber hit, Entity? attacker)
        {
            var enemy = attacker == null || attacker is Player ? null : attacker.GetComponent<EnemyNetId>();
            string by = attacker is Player wizard ? "w" + N(wizard.playerID) : enemy != null ? "e" + N(enemy.Id) : "-";
            Emit("hit", TargetKey(hit), N(hit.Damage), hit.Critical ? "1" : "0", by);
        }

        private static string TargetKey(HitNumber hit) => hit.IsWizard ? "w" + N(hit.Target - HitNumber.Wizards) : "e" + N(hit.Target);

        /// <summary>An Air Sentry shoots from there at this one: where this screen has it.</summary>
        internal static void SentryAims(Vector2 from, GameObject target)
        {
            if (!On) return;
            var entity = target.GetComponentInParent<Entity>();
            Vector2 at = entity != null && entity.hurtBoxTransform != null ? entity.hurtBoxTransform.position : target.transform.position;
            Emit("aims", OwnerKey(entity), N(from.x), N(from.y), N(at.x), N(at.y));
        }

        /// <summary>
        /// A phantom knight sets out for its next strike ("out"), strikes ("hits"), has ended a run ("ends") or is gone before its last strike ("gone"): where, how many strikes it
        /// has left, and whom it goes for. Not compared: for whoever asks why one struck elsewhere than the host's (spells-chaos 2026-12-30_22-16-10, 180.0 s: no recording said which it was).
        /// </summary>
        internal static void Knight(string which, string what, Vector2 at, int left, Entity? target)
        {
            if (On) Emit("knt", which, what, N(at.x), N(at.y), N(left), target != null ? OwnerKey(target) : "-");
        }

        internal static void Went(string which, Vector2 at) => Emit("went", which, N(at.x), N(at.y));

        internal static void Turned(string which, string degrees, string size, string? mark)
        {
            if (mark != null) Emit("turn", which, degrees, size, mark); // LaunchWay.Cut, LaunchWay.Unsent
            else Emit("turn", which, degrees, size);
        }

        /// <summary>What tells a player of an attack before it strikes, with its place.</summary>
        /// <param name="shown">The thing itself, if its size or its turn tells anything.</param>
        internal static void Warned(string name, Component? of, Vector3 at, Component? shown = null)
        {
            string owner = of != null ? OwnerKey(of.GetComponentInParent<Entity>()) : "";
            Emit("warn", N(++_warnings), owner == "" ? "-" : owner, name, N(at.x), N(at.y));
            if (shown == null) return;
            TurnRecorder.Warning(N(_warnings), shown);
            EndRecorder.Watch("w" + N(_warnings), shown);
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<OverdriveEffects, Transform> WearerOf = HarmonyLib.AccessTools.FieldRefAccess<OverdriveEffects, Transform>("parentTrans");

        // The glow of a full meter goes after its wearer only later in the frame.
        internal static string HangsOn(Component effect, out Vector2 at)
        {
            var follows = effect is ParticleEffect particles ? particles.followTransform : effect is OverdriveEffects glow ? WearerOf(glow) : null;
            var body = (follows != null ? follows : effect.transform).GetComponentInParent<Entity>();
            at = body != null ? (Vector2)body.transform.position : Vector2.zero;
            return body != null ? OwnerKey(body) : "";
        }

        internal static void EffectShown(Component effect) => EffectShown(effect, GameName(effect));

        internal static string LastEffectNumber => N(_effects);

        /// <summary>A blow colours the body for 0.1 s. Of a dummy or a thing of the room nothing is written.</summary>
        internal static void BodyFlashed(Health body)
        {
            string who = OwnerKey(body.GetComponent<Entity>());
            if (who.Length > 0) EffectShown(body, "Flash." + who);
        }

        internal static void EffectShown(Component effect, string name) => EffectShown(effect, name, effect.transform.position);

        /// <summary>One that hangs on an enemy's hand is written a picture later (HandEffects.cs).</summary>
        internal static void EffectShown(Component effect, string name, Vector3 pos, ParticleSystem? particles = null)
        {
#if DEBUG
            if (effect is IcicleFormEffect) IceBegan = pos;
#endif
            if (!HandEffects.Waits(effect, name, pos, particles)) EffectSeen(effect, name, pos, particles);
        }

#if DEBUG
        /// <summary>For knight-ice: where the last ice began to grow, where it was written down, and how often any was.</summary>
        internal static Vector2 IceBegan, IceWritten;
        internal static int IceFormed;
#endif

        // Of several of one name at one place in one moment one is enough. Those at other places are written too: up to package BYSPOT the first hid them, and
        // each screen could write another one of the two, so that their places could not be compared.
        internal static void EffectSeen(Component effect, string name, Vector3 pos, ParticleSystem? particles)
        {
#if DEBUG
            if (effect is IcicleFormEffect)
            {
                IceWritten = pos;
                IceFormed++;
            }
#endif
            if (RecorderHooks.OfTheCrowd) name = "CrowdEmote"; // so that a crowd that is still on one screen only is told
            float now = Time.unscaledTime;
            if (_effectAt.TryGetValue(name, out var last) && now - last.When < SameEffectInterval && ((Vector2)pos - last.Where).sqrMagnitude <= SameEffectPlace * SameEffectPlace)
            {
                // Which of two is left out can differ from screen to screen, so the comparison must know where the other one was: two fire arcs burst 1.2 units apart on the
                // guest and 2.1 on the host (relics-5 2026-12-28_23-19-48, 18.5 s).
                // One at the very spot is told as well if it is a moment of its own. A flame at the hand for each fire arc of a series came every 99 ms on the guest, and every second one was
                // missing in its recording; on the host they came 97 to 105 ms after each other: 95 against 69, and both players had seen all of them (feel-100 2026-12-29_22-46-06, 19.7 s).
                bool elsewhere = ((Vector2)pos - last.Where).sqrMagnitude > SameEffectSpot * SameEffectSpot;
                if (!elsewhere && now - last.Told < SameMoment)
                {
                    AnotherLook(effect, name, pos, particles, ref last);
                    return;
                }
                Emit("hid", "-", name, N(pos.x), N(pos.y));
                last.Told = now;
                _effectAt[name] = last;
                return;
            }
            EffectLook.Read(effect, particles, out string size, out string turn, out string colour, out string layer);
            _effectAt[name] = new LastEffect { When = now, Told = now, Where = pos, Looks = new SpotLooks(size, turn, colour, layer) };
            // One that hangs on a wizard or an enemy goes where that goes, and is compared by its place on it: a wizard that had just been put elsewhere was still on its way there on
            // its own screen as its meter lit up (refused-sweep-water 2026-12-28_23-21-05, 111.0 s: 3.6 units).
            string on = HangsOn(effect, out var body);
            if (on.Length == 0) Emit("cos", N(++_effects), name, N(pos.x), N(pos.y), size, turn, colour, layer);
            else Emit("cos", N(++_effects), name, N(pos.x), N(pos.y), size, turn, colour, layer, on, N(effect is OverdriveEffects ? 0f : pos.x - body.x), N(effect is OverdriveEffects ? 0f : pos.y - body.y));
#if DEBUG
            if (name == "HitSparkEmitter") NameWhatWasHit(pos);
#endif
        }

        // See SpotLooks. Of the flash of a body no look is compared.
        private static void AnotherLook(Component effect, string name, Vector3 pos, ParticleSystem? particles, ref LastEffect last)
        {
            if (effect is Health) return;
            if (last.Looks.Room)
            {
                EffectLook.Read(effect, particles, out string size, out string turn, out string colour, out string layer);
                if (last.Looks.Another(size, turn, colour, layer)) Emit("also", "-", name, N(pos.x), N(pos.y), size, turn, colour, layer);
            }
            else if (last.Looks.FirstTooMany()) Emit("also", "-", name, N(pos.x), N(pos.y));
            else return;
            _effectAt[name] = last;
        }

#if DEBUG

        // A spark on a thing of the room: the recordings say where, not what. One comes on the guest only at -9.87, 39.60 of IceBossLevel
        // (smooth 2026-12-28, two runs), with no attack near, and nothing tells what stands there.
        private static void NameWhatWasHit(Vector3 at)
        {
            var things = new List<string>();
            foreach (var near in Physics2D.OverlapCircleAll(at, 0.75f))
            {
                if (near.GetComponentInParent<Enemy>() != null || near.GetComponentInParent<Player>() != null) return;
                things.Add($"{near.name} at ({near.transform.position.x:F2}, {near.transform.position.y:F2}){(near.GetComponentInParent<Health>() != null ? " with health" : "")}");
            }
            ThrottledLog.Info("spark-thing", $"[Spark] at ({at.x:F2}, {at.y:F2}), nobody there: {(things.Count == 0 ? "nothing" : string.Join(", ", things.ToArray()))}", 5);
        }

        // See SoundRecorder.
        private static int _sounds;

        internal static void SoundPlayed(string name, Vector2 at, bool placed, bool goesOn, bool ownPanel, string loud, string high) =>
            Emit("snd", N(++_sounds), name, N(at.x), N(at.y), placed ? "1" : "0", goesOn ? "1" : "0", ownPanel ? "1" : "0", loud, high);

        internal static void MusicAsked(string track) => Emit("mus", "-", track);

        internal static void EffectsAreLit(string name, int count, string bodies) => Emit("lit", name, N(count), bodies);

        internal static void SoundsStay(string name, int count) => Emit("stay", name, N(count));
#endif

        internal static string GameName(Component c) =>
            c.gameObject.name.Replace("(Clone)", "").Replace(Globals.generatedPostfix, "");

        // ── For the test tools ───────────────────────────────────────────────

#if DEBUG
        /// <summary>A test has brought this wizard to wear what it wears in this way (AutoTest/OutfitWays.cs).</summary>
        internal static void OutfitWorn(int slot, string way, float palette)
        {
            if (On) Emit("way", _wizards[slot].EntKey, "Outfit" + way, N(palette));
        }
#endif

        /// <summary>Something that must never happen did. The text must not identify a player.</summary>
        internal static void Invariant(string name, string detail)
        {
            if (On) Emit("inv", "-", name, detail);
        }

        /// <summary>A test has this screen take an attack's place wrongly, ahead of the host's word. The attacks of the next moments are not compared.</summary>
        internal static void PlacesLied()
        {
            if (On) Emit("apart", "lied", "1", "1");
        }

        /// <summary>Host: a test makes the purse of a guest differ on purpose. From here until it says so again with
        /// begins = false the guest shows this much gold. The comparison leaves out that one value there, and nothing else.</summary>
        internal static void PurseApart(int gold, bool begins)
        {
            if (On) Emit("apart", "gold", N(gold), begins ? "1" : "0");
        }

        /// <summary>A test lets this game stand still now, for so long. The comparison leaves out exactly this long frame. Several naps of one frame add up.</summary>
        internal static void StandsStill(int ms)
        {
            if (On) Emit("apart", "nap", N(NetManager.OwnSlot), N(ms));
        }

        /// <summary>Host: from here until begins = false a test keeps presses of this wizard back, and a blow comes first. The comparison
        /// then leaves out the cast that the blow ended on the other screens.</summary>
        internal static void PressHeld(int slot, bool begins)
        {
            if (On) Emit("apart", "press", N(slot), begins ? "1" : "0");
        }

        /// <summary>
        /// A blow that stuns this wizard, by its number, on every screen. how: "stuns", or on a guest why it did not: "passed" (a later blow was shown first) or
        /// "over" (the host's wizard was free again). The first copies of that word were lost, and the comparison has to know that.
        /// </summary>
        internal static void BlowTold(int slot, ushort number, string how)
        {
            if (On) Emit("blow", N(slot), N(number), how);
        }

        /// <summary>A player's pause menu opened or closed. Meanwhile that wizard stays in its cast on its own screen.</summary>
        internal static void MenuOpen(int slot, bool open)
        {
            if (On) Emit("apart", "menu", N(slot), open ? "1" : "0");
        }

        /// <summary>Guest: from here until begins = false a test plays the stun of this wizard slower on this screen. The comparison then does
        /// not judge how fast that one picture went.</summary>
        internal static void StunSlowed(int slot, bool begins)
        {
            if (On) Emit("apart", "stun", N(slot), begins ? "1" : "0");
        }

        /// <summary>Host or guest: from here until begins = false a test plays the cast of this wizard slower on this screen. The comparison
        /// then does not judge how fast the pictures of that time went.</summary>
        internal static void CastSlowed(int slot, bool begins)
        {
            if (On) Emit("apart", "cast", N(slot), begins ? "1" : "0");
        }

        /// <summary>Host or guest: a test ends the cast of this wizard now, on this screen alone. The comparison then judges neither how long exactly this cast took nor that
        /// the wizard stood here in between.</summary>
        internal static void CastEnded(int slot)
        {
            if (On) Emit("apart", "end", N(slot), "1");
        }

        /// <summary>Guest: from here on a test plays the arm of this wizard slower, until the second press of a cast. The comparison then
        /// lets the step back that the game makes in that picture come later than on the host.</summary>
        internal static void ArmSlowed(int slot)
        {
            if (On) Emit("apart", "arm", N(slot), "1");
        }

        /// <summary>Guest: a test lets this enemy wind up so much longer for the attack that it begins now. The comparison takes that time off.</summary>
        internal static void WindUpSlowed(int enemy, float sec)
        {
            if (On) Emit("apart", "windup", N(enemy), N(Mathf.Round(sec * 1000f)));
        }

        /// <summary>Guest: a test has kept the word of a touch back until this enemy's strike was over here, just now. The host's met somebody on its way, so the
        /// comparison leaves out the tip of the line that this one has drawn to its end.</summary>
        internal static void StruckOn(int enemy)
        {
            if (On) Emit("apart", "strike", N(enemy), "1");
        }

        /// <summary>Guest: from here until begins = false a test keeps all news of enemies back on this screen, as when they come late. The comparison
        /// then does not judge the states, the pictures and the signs of enemies there, nor the effects that only this screen shows.</summary>
        /// <param name="enemy">Only of this one, and only its states and pictures. 0: of all.</param>
        internal static void NewsHeld(bool begins, int enemy = 0)
        {
            if (On) Emit("apart", "news", N(enemy), begins ? "1" : "0");
        }

        /// <summary>Guest: from here until begins = false a test lets this screen hear of deaths so much later. The comparison then lets a shot that the
        /// host's enemy never made go out that much later.</summary>
        internal static void DeathsLate(float sec, bool begins)
        {
            if (On) Emit("apart", "death", N(Mathf.Round(sec * 1000f)), begins ? "1" : "0");
        }

        /// <summary>Host: a test has just made a drill here too late in the frame, and it may strike at once. The comparison leaves out that one strike.</summary>
        internal static void DrillMadeLate(Vector2 at)
        {
            if (On) Emit("apart", "drill", N(at.x), N(at.y));
        }

        /// <summary>Guest: the host's Earth Drill met somebody just as the dash of this one was over, so its drill is made once more here (LateMeets). The host has none for it, and the
        /// comparison leaves out what this one shows of itself as it comes and goes.</summary>
        internal static void DrillMadeAgain(int slot, Vector2 at)
        {
            if (On) Emit("apart", "drill", N(at.x), N(at.y), N(slot));
        }

        /// <summary>Guest: a test lets the copy of this enemy shoot once more than the host's. The comparison leaves out that one shot.</summary>
        internal static void ExtraShot(int enemy)
        {
            if (On) Emit("apart", "shot", N(enemy), "1");
        }

        /// <summary>Guest: a test has kept the word about a touch from this enemy's copy until its dash was over here, right now. The host's boss never ended that dash. The comparison leaves
        /// out the one sound with which it ends.</summary>
        internal static void DashRanOut(int enemy)
        {
            if (On) Emit("apart", "dash", N(enemy), "1");
        }

        /// <summary>Guest: a test takes one shot of this enemy's copy away that is still in its hands. The comparison leaves out that one shot of
        /// the host's and the one attack that it becomes.</summary>
        internal static void ShotTaken(int enemy)
        {
            if (On) Emit("apart", "taken", N(enemy), "1");
        }

        /// <summary>Guest: from here until begins = false a test lets every state of an enemy begin so much later here. The comparison lets a picture that
        /// begins again on both screens do so that much later.</summary>
        internal static void StatesLate(float sec, bool begins)
        {
            if (On) Emit("apart", "late", N(Mathf.Round(sec * 1000f)), begins ? "1" : "0");
        }

        /// <summary>Guest: from here until begins = false a test keeps this wizard falling so much longer than the host's. The comparison lets its flight back,
        /// the way of it and its picture, come that much later.</summary>
        internal static void FallLonger(int slot, float sec, bool begins)
        {
            if (On) Emit("apart", "fall", N(slot), N(Mathf.Round(sec * 1000f)), begins ? "1" : "0");
        }

        private static readonly System.Collections.Generic.Dictionary<string, float> _stepsApart = new System.Collections.Generic.Dictionary<string, float>();

        // Guest: attacks whose shots a test sends off another way, by the enemy or helper that makes them.
        private sealed class AsideShots
        {
            public int Attack, Frame;
            public float Degrees;
            public readonly List<KeyValuePair<int, Projectile>> Shots = new List<KeyValuePair<int, Projectile>>(); // by the numbers of their records
        }

        private const int AsideFrames = 600; // 10 s: the host's word, late as it can be, is there by then
        private static readonly Dictionary<string, AsideShots> _aside = new Dictionary<string, AsideShots>();

        /// <summary>Guest: a test turns the shots of this one attack by so many degrees, right before they are made. That alone excuses nothing: see ShotsPutRight.</summary>
        internal static void ShotsAside(int enemy, int attack, float degrees)
        {
            if (On) _aside["e" + N(enemy)] = new AsideShots { Attack = attack, Degrees = degrees, Frame = Time.frameCount };
        }

        /// <summary>Guest: the host's word about that attack has just been taken. Each of its shots says which way it flies now, whatever that is. The comparison judges that way in
        /// place of the one at its appearance, and only if the shot was turned back by just as much as the test had turned it.</summary>
        internal static void ShotsPutRight(int enemy, int attack)
        {
            string whose = "e" + N(enemy);
            if (!_aside.TryGetValue(whose, out var aside) || aside.Attack != attack) return;
            _aside.Remove(whose);
            if (!On) return;
            foreach (var one in aside.Shots)
            {
                if (one.Value == null || !one.Value.gameObject.activeInHierarchy || one.Value.moveVector == Vector2.zero) continue;
                Vector2 way = one.Value.moveVector;
                Emit("apart", "went", N(one.Key), N(Mathf.RoundToInt(Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg)), N(Mathf.RoundToInt(aside.Degrees)), whose, N(attack));
            }
        }

        /// <summary>A step of a test makes this screen show, know or do something that no other does, and none of the words here says it. The comparison excuses nothing for it: a
        /// difference close to it names it. May be called every frame, it is said once a second.
        /// more, fewer: the sounds ("snd/ImpactAir") and effects ("cos/HitSparkEmitter", also the flash of a body, "cos/Flash.w1") that this screen has more or fewer of because of
        /// that, whole names with commas between them. The comparison leaves out just those, from here until StepOver and as long after it as it looks around. Nothing
        /// that a wizard, an enemy, an attack or a shot does can be named.</summary>
        internal static void StepApart(string what, string more = "", string fewer = "")
        {
            string all = what + "|" + more + "|" + fewer;
            if (!On || _stepsApart.TryGetValue(all, out float said) && Time.unscaledTime - said < 1f) return;
            _stepsApart[all] = Time.unscaledTime;
            if (more == "" && fewer == "")
            {
                Emit("apart", "step", N(NetManager.OwnSlot), "1", what);
                return;
            }
            _stepsNamed.Add(what);
            Emit("apart", "step", N(NetManager.OwnSlot), "1", what, more == "" ? "-" : more, fewer == "" ? "-" : fewer);
        }

        // Those that named something and are not over.
        private static readonly System.Collections.Generic.HashSet<string> _stepsNamed = new System.Collections.Generic.HashSet<string>();

        /// <summary>What StepApart said is over. Needed only if it named something: without it nothing is left out. The end of a recording says it too.</summary>
        internal static void StepOver(string what)
        {
            if (!_stepsNamed.Remove(what)) return;
            foreach (string all in _stepsApart.Keys.Where(k => k.StartsWith(what + "|", StringComparison.Ordinal)).ToList()) _stepsApart.Remove(all);
            if (On) Emit("apart", "step", N(NetManager.OwnSlot), "0", what);
        }

        /// <summary>Host: a test has this deal of a guest refused right now. The guest's own talk has just shown the sign of a deal that was made. The comparison
        /// leaves out that one sign on that guest's screen.</summary>
        internal static void DealRefused(int slot, string sign)
        {
            if (On) Emit("apart", "trade", N(slot), "1", sign);
        }

        /// <summary>Host: a test has just put this enemy somewhere else. What it had begun in that very frame is told of from there.</summary>
        internal static void EnemyPut(int enemy)
        {
            if (On) Emit("apart", "put", N(enemy), "1");
        }

        /// <summary>A test lets the copy of this wizard begin a strike in another direction here, and the mod turns it in the middle.</summary>
        internal static void StrikeTurned(int slot)
        {
            if (On) Emit("apart", "turned", N(slot), "1");
        }

        /// <summary>Host: from here until begins = false a test keeps this boss from doing anything. Its copy may go on to the next pose of its rest.</summary>
        internal static void KeptStill(int enemy, bool begins)
        {
            if (On) Emit("apart", "still", N(enemy), begins ? "1" : "0");
        }

        /// <summary>Host: a test throws a lance at this wizard, which no other screen has. The comparison leaves out that one lance, its sounds and its effects.</summary>
        internal static void LanceThrown(int slot)
        {
            if (On) Emit("apart", "lance", N(slot), "1");
        }

        /// <summary>A step of a test has just made this shot on this screen alone, behind the game's back, and no other screen hears of it. The comparison leaves out this one shot, its strike and
        /// what it shows as it ends (tools/SyncCompare/TestMade.cs), and nothing else: not a second one, and not what it does to somebody. Call it right after making the shot, for each one.</summary>
        internal static void MadeHere(Projectile shot, string why)
        {
            if (On) EndRecorder.MadeHere(shot, why);
        }

        internal static void Made(string which, string name, string why) => Emit("apart", "made", N(NetManager.OwnSlot), "1", which, name, why);

        /// <summary>Host: from here until begins = false the guests' screens have other relics for this wizard, or other numbers in them, because the test made it so there. relic: the
        /// one that is lost or found there, "-" = only the numbers. The comparison waits until the end for that relic and for the maximum health and armour of this wizard.</summary>
        internal static void RelicsApart(int slot, string relic, bool begins)
        {
            if (On) Emit("apart", "relic", N(slot), begins ? "1" : "0", relic);
        }

        /// <summary>A test puts this wizard from one place to another at once: the host any, a guest its own, which the host's word is to bring back, or (parry) any for one piece of news. An archer that began to aim in that very moment points to the
        /// old place on one screen and to the new one on another.</summary>
        internal static void WizardPut(int slot, Vector2 from, Vector2 to)
        {
            if (On) Emit("apart", "wizard", N(slot), "1", N(from.x), N(from.y), N(to.x), N(to.y));
        }

        internal static void Feel(string metric, float value)
        {
            if (On) Emit("feel", "-", metric, N(value));
        }

        internal static void Feel(string metric, float value, string more)
        {
            if (On) Emit("feel", "-", metric, N(value), more);
        }

        internal static void Feel(string metric, float value, string more, float itsValue)
        {
            if (On) Emit("feel", "-", metric, N(value), more, N(itsValue));
        }
    }
}
