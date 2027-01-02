using System;
using System.Collections.Generic;
using HarmonyLib;
using Chaos.AnimatorExtensions;
using UnityEngine;
using WolMultiplayer.Diagnostics;

namespace WolMultiplayer.Network
{
    // Stable network id of an enemy or a summoned minion. The host owns it and the guest binds
    // the same number:
    //   0 .. DynamicBase-1   placed by level generation: the index in SpawnData
    //   DynamicBase ..       everything else: factory waves, summons, bosses, scene enemies
    public class EnemyNetId : MonoBehaviour
    {
        public int Id = -1;

        internal Entity Entity = null!;
        internal Rigidbody2D? Body;
        internal Transform? AimPlace; // guest: stands in for a target that is gone here, see EnemyTarget.StandIn
        internal Collider2D[]? Bodies; // what other bodies push against, see BodyOverlaps
        internal bool Glides;      // guest: wizards pass through it: dead, and on its last way (LastWay), or cut in a leap or a dash and not yet where the host's was (BehindItsBlow)
        internal bool PassedAll;   // guest: in the last picture its state let wizards through, as leaps and dashes do
        internal bool HadIce;      // guest: the copy was frozen since the host's ice last broke (EnemyRecovers)
        internal float ShieldOverAt = float.NegativeInfinity; // guest: when the host's shield broke before the copy had raised its own (WindShield, Time.time)
        internal float IceSince;   // host: when its last ice came (Time.time), and in which frame
        internal int IceFrame = -1;

        // Guest: when a hit on it was last shown (unscaled time), see HitEffects.

        // Host: bumped on every state the enemy enters, so a guest also sees a state repeated.
        internal byte StateSeq;
        // Host: how long the state before it lasted (Time.time), and when it entered this one (unscaled time).
        internal StateSpan Span;
        // Host: its short states that have just ended, null before the first.
        internal EndedStates? Ended;
        internal float StateSinceReal;
        // Host: when it entered this one (Time.time), and its last attack that had let something off, see NoteAttack.
#if DEBUG
        internal int HeldBack = -1; // the last state that a test kept back here
#endif
        internal bool EndedAttack; // host: this blow ended an attack that guests know of
        internal float StateSince, AttackSec, AttackEnd = float.NegativeInfinity;
        internal byte AttackSeq, AttackSteps, AttackNotes;
        internal bool AttackDone; // EnemyDeath.AttackDone
        internal int SoundedSeq = -1; // host: number of the last state whose picture made a sound
        internal LetOffBefore LetOff;
        internal byte Pieces; // host: of the wave of the last attack that was left (WavePieces.cs)
        // A boss: how far the attack is that it is in.
        internal AttackBeats? Beats;
        internal BeatCount? Deadly; // guest: the number of the last deadly blow, in an attack or not: the next attack begins with it (AttackBeats.Enters)
        internal BeatCount? LastBlow; // guest: the same for a volley or a leap, only for the time between the deadly blow and the death (AttackBeats.AwaitsDeath)
        // How far the volley of a mage is that runs or ran last, see MageVolley.
        internal byte VolleySteps;
        internal int LineFrame; // in which the line of a relic's familiar came up (FamiliarCharge)
        internal WordWait AimWait; // guest: a boss, see AimsAnew
        internal int AimedIn = -1; // the attack (AppliedSeq) in which it has aimed anew already
        // Guest: see ArcherVolley.SoundOfTheDraw.
        internal bool DrawHeard;
        internal float VolleySteppedAt; // Time.time
        // Guest: the host's was cut short before its first shot, so the copy's makes none either.
        internal bool MakesNone;
        internal float HomeAt; // host: when it last went to its summoner at once (unscaled time), see WentHome
        internal bool CalledOrb; // a super summoner called this orb (SummonerOrbs), or the last boss in his ultimate (LaserOrbs)
        // The projectiles it has made in its state, and on the host those of the state before (EnemyShots.cs).
        internal ShotTally Shots;
        // Guest: the health and the maximum that the host's has, 0: not heard yet.
        internal int HostHp, HostMaxHp;
        // A mimic, in the attack that it is in (MimicBite.cs).
        internal bool HasBitten;
        internal readonly PictureOnce OfPicture = new PictureOnce(); // guest: what was made in place of its picture (PictureTwice.cs)
        // Guest: its next state is being held for a shot.
        internal bool Held;
        // Guest: those of its state.
        internal System.Collections.Generic.List<Component>? Made;
        // Guest: which of them the state itself made, in its own Update.
        internal System.Collections.Generic.HashSet<Component>? MadeByState;
        // Guest: its fireballs, if the last step let them fly.
        internal Projectile[]? Flown;
        // What it had decided when it entered that state, see ChoiceOf. On a guest the host's.
        internal bool Choice;
        internal StunClock StunTold; // host: what the last blow at one with a clock said of it (BossStars)
        // Host: where its last dash goes, or its last aim in this state and which pick that was, see HostAims, HostHolds and HostPoints.
        internal Vector2 Goal;
        internal byte GoalNumber, GoalHeading;
        // Host: it stands elsewhere already, and the state that put it there has yet to begin.
        internal PutBeforeState PutAhead;
        internal NextStepPlace AtHome; // host: see WentHome
        // Host: it entered "Dead". One that is gone without that just left, as a dove does.
        internal bool Died;
        // Host: where that was. A minion's object is gone a frame later, before the message goes out.
        internal Vector2 DiedAt;
        internal Vector2? HostDiedAt; // guest: where the host's body was
        internal Vector2? LastTold;   // guest: where the host's was in the last message before its death
        // Guest: where a hit on it showed as it died here, and when (unscaled time). A seeker's object is gone a frame later.
        internal Vector3 FellPlace;
        internal float FellAt = float.NegativeInfinity;
        // Host: when its armor last fell for everybody to see (Time.unscaledTime), see EnemyArmor.
        internal float ArmorFellAt = -1000f;
        // Host: it broke once more though it was off. The stun that comes with it says so.
        internal bool ArmorFellAgain;
        // Guest: the last state message said that its armor was off.
        internal bool HostArmorOff;
        // Host: a seeker that went off, see SeekerSync.
        internal bool Struck;
        // Host: what a joiner needs to create a dynamic enemy.
        internal string Key = "";
        internal ParentRef Parent;
        // Host: the EntitySpawn message of a summoned minion.
        internal byte[]? MinionSpawn;

        // Guest: the last StateSeq that was applied, -1 = none yet.
        internal int AppliedSeq = -1;
        // A boss: how often it has picked a target in the state with that number. Another enemy: at how many places it has aimed.
        internal int PicksIn = -1, Picks;
        internal AimsOut AimsOut; // host, a boss's
        internal Aimed Aimed;     // an ordinary enemy's, see OtherTargets
        internal AimOfVolley VolleyAim; // host: a mage's
        // Guest: since when it waits for the host's place of its next aim, see GroundAims.
        internal AimWait Aims;
        // Guest: which part of an attack in several has begun last, see StateMemory.
        internal AttackParts Parts;
        // Guest: how much later than the host's positions its state runs, and how much later its body is shown (seconds).
        internal float Late, ShownLate;
        // Guest: it stands until it strikes, see OwnKicks. Host: when it does.
        internal StrikeHold Strike;
        internal LetOffWatch LetsOff;
        internal StopWord Stopped; // host
        internal ToldBlows Blows; // guest: whether the number of a blow or what it brought came first
        internal SentPlaces SentAt; // host: where the last messages told its body, see BeginsOnTheWay
        // Guest: the host reported the death.
        internal bool HostDead;
        internal DeathPlace DiedThere; // guest: for what the picture of its death lets off, see DeathPictures
        // Guest: the boss room asked for the boss's exit before the host reported the death.
        internal bool OutroWanted;
        // Guest: whether its armor is on or off as the host's, see EnemyArmor.
        internal ArmorWatch Armor;
        // Guest: the state wanted to end, which only the host decides. It rests until the next one.
        internal bool StateDone;
        // Guest: the first frame in which it was seen active, see HasStarted.
        internal int ActiveFrame = -1;
#if DEBUG
        internal bool WakesAtBlow; // see EnemyStateSync.WakesWithTheBlow
#endif
        // Guest: the frame in which the host's state was applied.
        internal int AppliedFrame = -1;
        // Guest: the copy's state has had a physics step since (ShowsInItsFirstStep).
        internal bool Stepped;
        // Guest: it takes the first one now, as if it stood there (TakesAStep).
        internal bool SetsOff;
        internal Vector2 StoodAt;
        // Guest: when that was (Time.time), see TooEarly.
        internal float AppliedAt;
        // Guest, while the host's next state begins: how much longer the one that ends had run there, in seconds. See LeapStrike.
        internal float? HostRanLonger;
        // Guest: the host's facing, and the one the running animation shows.
        internal FacingDirection HostFacing;
        internal bool IsMirrored; // guest: its update ends as the game's, with Entity.SetXScale (LateTurns)
        internal FacingDirection ShownFacing;
        internal LateMirror Mirror; // guest: which picture it showed as the host's state began here
        // Its pictures that look to a side, see EnemyPictures. Host: the last one it told of. Guest: the last one put up, and when (unscaled time).
        internal readonly PictureSides Pictures = new PictureSides();
        internal int SaidState = -1, SaidNumber, SaidSide;
        internal int PutState = -1, PutNumber, PutSide;
        internal byte PutName;
        internal float PutAt;
        internal string PutPicture = "";
        // Guest: the player the host's enemy is after.
        internal byte Target = EnemyWire.NoTarget;
        internal ushort TargetId;   // guest: see EnemyStateEntry
        internal Vector2 TargetAt;
        internal bool Hurries; // guest: the host's seeker does, see SeekerSync

        // Guest: it has another id now, and nothing of the host's has been applied to it under that one.
        internal void StartOver()
        {
            AppliedSeq = AppliedFrame = AimedIn = -1;
            StateDone = HostDead = false;
            Armor = new ArmorWatch();
            Strike = new StrikeHold();
            DiedThere = new DeathPlace();
        }
    }

    // Host -> guest enemies: ids, a 20 Hz stream (position, facing, HP, state, target) of those that
    // change (EnemyStream) and reliable spawns and deaths. On the guest a state runs, but only the host changes it.
    public static class EnemyStateSync
    {
        private static readonly Dictionary<int, EnemyNetId> _byId = new Dictionary<int, EnemyNetId>();
        // The FSM has no link to its enemy, and the ChangeState patch only gets the FSM.
        private static readonly Dictionary<FSM, EnemyNetId> _byFsm = new Dictionary<FSM, EnemyNetId>();

        internal const int DynamicBase = 0x4000;
        private const int IdLimit = 0xFF00;
        // Not reset per level: a late message about the last floor cannot hit a new enemy.
        private static int _nextId = DynamicBase;

        // Host: what a joiner has to be told about this level.
        private static readonly List<int> _deadStatic = new List<int>();
        private static readonly Dictionary<int, byte[]> _placed = new Dictionary<int, byte[]>();
        private static readonly List<int> _deadPlaced = new List<int>();

        private static readonly EnemyStream _stream = new EnemyStream();                              // host
        private static readonly Dictionary<int, EnemyTrack> _tracks = new Dictionary<int, EnemyTrack>(); // guest
        private const float LongestWait = 2 * EnemyTrack.SendInterval;

        private const string DeadStateName = "Dead", FallStateName = "Fall";
        // What the game's enemies do while nobody is there.
        private static readonly HashSet<string> NoTargetNeeded = new HashSet<string> { "Idle", "Roam", "Ready", "Intro" };
        private const string OutroStateName = "Outro";

        private static float _lastDiag;
        private static float _lastSend;
        private static int _bytesSent;          // host, to each guest
        private static readonly List<EnemyDeath> _deaths = new List<EnemyDeath>(); // host
        private static readonly List<byte[]> _spawns = new List<byte[]>(), _minionSpawns = new List<byte[]>(), _deathNews = new List<byte[]>(); // guest
        private static readonly List<EnemyStateEntry> _entries = new List<EnemyStateEntry>();
        private static readonly List<EnemyStateEntry> _helpers = new List<EnemyStateEntry>(); // host: those of the wizards
        private static readonly HashSet<int> _calm = new HashSet<int>();                      // host: see WizardHelpers.IsCalm
        private static readonly List<Unborn> _unborn = new List<Unborn>(); // guest
#if DEBUG
        internal static bool HoldsStates;
        internal static bool BeginsWithAttack; // guest: the copy of a wizard's minion begins with its first attack
        internal static string? HoldsOnly; // with it, only a state of this name is held: the copy begins it late and hears of its end in time
        /// <summary>Guest: which way the newest message says that the host's looks. Null: it knows of none.</summary>
        internal static FacingDirection? ToldFacing(Entity copy) =>
            copy.GetComponent<EnemyNetId>() is EnemyNetId netId && netId != null && _tracks.TryGetValue(netId.Id, out var track) ? (FacingDirection)track.Entry.Facing : (FacingDirection?)null;
        internal static Action<float>? StillAttacks; // for last-shots: a copy goes on until it has fired as often as the host's, for so many seconds by now
        internal static bool HoldsUntilBlow; // for last-shots: a copy shows an attack only when the blow that ended it is there
        internal const float UsualHold = 1.5f * LongestWait;
        /// <summary>Guest: the copy is as one that lies there inactive, and wakes when a blow is heard of. False: one is what the host told last, so it would wake at once.</summary>
        internal static bool WakesWithTheBlow(EnemyNetId copy)
        {
            if (copy.WakesAtBlow) return true;
            if (!_tracks.TryGetValue(copy.Id, out var track) || EnemyTrack.Interrupts(track.Entry.State)) return false;
            copy.StartOver();
            track.Shown = -1;
            return copy.WakesAtBlow = true;
        }
        internal static float HoldsFor = UsualHold;
#endif
        private static readonly ShotHolds _holds = new ShotHolds(); // guest
#if DEBUG
        /// <summary>Guest: kinds and states whose holds were given up so often that there are no more on that floor.</summary>
        internal static List<string> HoldsGivenUp => _holds.Stopped;
#endif
        private static readonly Dictionary<int, Dying> _dying = new Dictionary<int, Dying>(); // guest
        private static readonly LeftBehind _left = new LeftBehind(); // guest
        private static readonly StreamClock _clock = new StreamClock(); // guest
        private static readonly RollCall _roll = new RollCall();     // host
        private static ushort _tick;            // host: last sent
        private static bool _held;              // guest

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        // Generated enemies that died on this level.
        public static IList<int> DeadStaticIds => _deadStatic;

        // -- Shared ---------------------------------------------------------------------------

        // A new level. Spawns and deaths that are held for it stay held.
        public static void ResetLevel()
        {
            AttackBeats.News.Forget();
            SweepGone(); // once; not from a patch: this class cannot be made without the game's data
#if DEBUG
            _lateDeaths.Clear(); // of the floor that was left, whose numbers begin anew
            WordLate = _wordsFrom = 0f;
            AttackBeats.HeldForWord = HitNumbers.AfterHealth = false;
#endif
            _byId.Clear();
            _byFsm.Clear();
            _stream.Clear();
            _tracks.Clear();
            _aims.Clear();
#if DEBUG
            _lateAims.Clear();
#endif
            _deadStatic.Clear();
            _placed.Clear();
            _deadPlaced.Clear();
            SceneEnemySync.ResetLevel();
            WizardHelpers.ResetLevel();
            _unborn.Clear();
            _dying.Clear();
            _parts.Clear();
            _left.Clear();
            _clock.Clear();
            _fallen.Clear();
            _lastWays.Clear();
            _ofNewOnes.Clear();
            _leaving = false;
            _holds.NewFloor();
            if (NetManager.IsHost) HostMarkNewFloor();
        }

        // Host: the next level is ordered. What still happens on this one is nobody's business any more, and a guest that
        // loads faster would take it for something of the next one.
        private static bool _leaving;

        internal static void HostLeavesLevel() => _leaving = true;

        /// <summary>Host: a spawn or a death on the present level, to all.</summary>
        internal static void HostTell(MsgType type, byte[] data)
        {
            if (_leaving) ThrottledLog.Info("old-level", $"[EnemySync] {type} after the order to leave this level: not sent");
            else NetManager.SendMsg(type, data);
        }

        /// <summary>All enemies and minions that have an id. Not for a loop that adds or removes one.</summary>
        internal static Dictionary<int, EnemyNetId>.ValueCollection Puppets => _byId.Values;

        // Enemies only, without minions.
        internal static Dictionary<int, Enemy> SnapshotIds()
        {
            var enemies = new Dictionary<int, Enemy>();
            SnapshotIds(enemies);
            return enemies;
        }

        /// <summary>Into a list that the caller keeps: for whoever asks in every frame.</summary>
        internal static void SnapshotIds(Dictionary<int, Enemy> enemies)
        {
            enemies.Clear();
            foreach (var kv in _byId)
                if (kv.Value != null && kv.Value.Entity is Enemy enemy) enemies.Add(kv.Key, enemy);
        }

        public static bool TryGetEnemy(int id, out Enemy enemy)
        {
            enemy = (_byId.TryGetValue(id, out var netId) && netId != null ? netId.Entity as Enemy : null)!;
            return enemy != null;
        }

        // An enemy or minion.
        internal static EnemyNetId? NetIdOf(int id) => _byId.TryGetValue(id, out var netId) && netId != null ? netId : null;

        internal static Entity? EntityOf(int id) =>
            _byId.TryGetValue(id, out var netId) && netId != null ? netId.Entity : null;

        // Guest: those that died on this level. The news of a death can be here before the number of the blow that killed.
        private static readonly Dictionary<int, EnemyNetId> _fallen = new Dictionary<int, EnemyNetId>();

        /// <summary>Guest: the bodies that lie on this level, or are on their last way. Some are gone: ask whether each is still there.</summary>
        internal static Dictionary<int, EnemyNetId>.ValueCollection Fallen => _fallen.Values;

        /// <summary>Also one that has just died, for as long as it lies there.</summary>
        internal static Entity? EntityOrFallen(int id) =>
            EntityOf(id) ?? (_fallen.TryGetValue(id, out var netId) && netId != null && netId.Id == id ? netId.Entity : null);

        /// <summary>Guest: one that died here just now, whether its object is still there or not. A seeker and a minion are gone at once, and the news of
        /// the blow that killed them mostly comes in that very frame or the next: the host tells of a death and of a hit in two messages.</summary>
        /// <param name="place">Where what a hit shows belongs.</param>
        internal static bool FellJustNow(int id, out Vector3 place) => Fell(id, out place) && HitNumber.StillBelongs(Time.unscaledTime - _fallen[id].FellAt);

        /// <summary>Guest: the same, however long ago.</summary>
        internal static bool Fell(int id, out Vector3 place)
        {
            place = Vector3.zero;
            // Its fields outlive the object: no comparison by the engine here.
            if (!_fallen.TryGetValue(id, out var netId) || netId is null || netId.Id != id) return false;
            place = netId.FellPlace;
            return true;
        }

        /// <summary>A match in versus is one level, and each round brings the helpers, decoys and turrets of new wizards. What named the old ones kept every one of those
        /// wizards in memory: 73 MB on the host after half an hour (soak-versus-4p 2026-12-30_08-25-10). A late word asks for a fallen one within seconds.</summary>
        internal static void SweepGone()
        {
            GoneThings.Sweep(_byFsm, (_, netId) => netId == null);
            GoneThings.Sweep(_fallen, (_, netId) => netId == null);
        }

        internal static bool IsKnown(int id) => _byId.ContainsKey(id);

        /// <summary>Whether it has an id that is valid on this level.</summary>
        internal static bool HasId(Entity entity)
        {
            var netId = entity.GetComponent<EnemyNetId>();
            return netId != null && _byId.TryGetValue(netId.Id, out var known) && ReferenceEquals(known, netId);
        }

        public static void AssignNetId(Enemy enemy, int id)
        {
            if (enemy != null && id >= 0) Bind(enemy, id);
        }

        internal static EnemyNetId Bind(Entity entity, int id)
        {
            var netId = entity.GetComponent<EnemyNetId>();
            if (netId == null) netId = entity.gameObject.AddComponent<EnemyNetId>();
            netId.Id = id;
            netId.Entity = entity;
            netId.Body = entity.GetComponent<Rigidbody2D>();
            _byId[id] = netId;
            TrackFsm(entity, netId);
            Plugin.Log.LogInfo($"[EnemySync] bind id {id} = {KeyOf(entity)}");
            return netId;
        }

        // The FSM exists once Awake has run, which an enemy in an inactive room has not had yet.
        internal static void TrackFsm(Entity entity, EnemyNetId netId)
        {
            if (entity.fsm != null) _byFsm[entity.fsm] = netId;
        }

        internal static string KeyOf(Entity entity) =>
            entity.gameObject.name.Replace("(Clone)", string.Empty)
                                 .Replace(Globals.generatedPostfix, string.Empty);

        /// <summary>A time as the guests are told it.</summary>
        internal static ushort InMs(float sec) => (ushort)Mathf.Clamp(sec * 1000f, 0f, ushort.MaxValue);

        // The number of the state that an enemy is in, the same on every screen.
        internal static bool StateNumber(FSM fsm, out int id, out byte seq)
        {
            id = -1;
            seq = 0;
            if (!_byFsm.TryGetValue(fsm, out var netId) || (!NetManager.IsHost && netId.AppliedSeq < 0)) return false;
            id = netId.Id;
            seq = NetManager.IsHost ? netId.StateSeq : (byte)netId.AppliedSeq;
            return true;
        }

        // From the FSM.ChangeState prefix. False = the change must not happen.
        internal static bool OnStateChange(FSM fsm, string? target, bool allowSelf)
        {
            if (!NetManager.IsConnected && !NetManager.IsHost) return true;
            if (!_byFsm.TryGetValue(fsm, out var netId)) return true;
            if (NetManager.IsHost)
            {
                if (target != null && Enters(fsm, target, allowSelf))
                {
                    // The game asks for it twice in one call (SuperSummonerBlastState.FireMinions, QueueAttackState), the orb still in its old place. Guests hear of one.
                    bool isPut = SummonerOrbs.Puts && netId.Entity is OrbChargeFamiliar && !EnemyTrack.Interrupts(target);
                    if (isPut && netId.GoalNumber == EnemyStateEntry.PutGoal && netId.StateSince == Time.time) return true;
                    EnemyShots.Settle(); // what has been made belongs to the state that ends
                    bool heardOf = true;
                    if (fsm.currentState != null && (netId.Span.IsTold || netId.GoalNumber == EnemyStateEntry.PutGoal || ShowsAtOnce(fsm.currentState) || WentHomeUntold(netId) || ShowedMore(netId, fsm.currentState, EnemyTrack.Interrupts(target)))) KeepEnded(netId);
                    // Too short for a message of its own, but only it says how many shots the attack before it made, or how far that came: the
                    // last boss lies there for 10 to 44 ms between two forms, and a strike just before the fall was never shown (last boss, 2026-12-27).
                    else if (fsm.currentState != null && (netId.Shots.Before > 0 || SaysHowFar(netId, fsm.currentStateName)
                        // The first of several blows: only it says that nothing came between it and the attack, and how long that lasted.
                        || netId.EndedAttack && EnemyTrack.Interrupts(fsm.currentStateName)))
                        KeepEnded(netId, itsTimeCounts: !EnemyTrack.Interrupts(fsm.currentStateName) || fsm.currentStateName == DeadStateName);
                    // A blow says what the attack before it let off, whether or not guests hear of the blow.
                    else heardOf = fsm.currentState != null && EnemyTrack.Interrupts(fsm.currentStateName);
                    if (heardOf) NoteAttack(netId, fsm.currentState);
                    netId.EndedAttack = heardOf && LateAttack.CanLeaveSomething(fsm.currentState is Enemy.SkillState, fsm.currentStateName) && EnemyTrack.Interrupts(target);
                    // A second blow says the same: a guest may hear only of that one.
                    bool again = netId.GoalNumber == StunNumber && EnemyTrack.Interrupts(fsm.currentStateName);
                    byte notes = again ? (byte)netId.Goal.y : RushNotes(fsm.currentState);
                    byte steps = SaysSteps(fsm.currentState) ? StepsOf(netId, fsm.currentState, out notes) : again ? netId.GoalHeading : (byte)0;
                    if (!again && (AttackBeats.NothingYet(fsm.currentState, steps, notes) || AttackBeats.InParts(fsm.currentState) && fsm.currentState is Enemy.SkillState parts && !HasLetOff(parts))) steps = 0;
                    netId.LetOff.Ends(heardOf, CameOff(netId, fsm.currentState), steps, notes, again ? netId.LetOff.SteppedAt : SteppedAt(netId, fsm.currentState));
                    netId.Shots.Enter(ArcherVolley.CameToNothing(fsm.currentState, netId));
                    // Before the state is left, which stops the wave. A second blow says the same.
                    // One that no guest hears of and that has none leaves those of the state before it.
                    byte cameUp = WavePieces.CameUp(fsm.currentState);
                    if (!EnemyTrack.Interrupts(fsm.currentStateName) && (heardOf || cameUp > 0)) netId.Pieces = cameUp;
                    netId.StateSeq++;
                    netId.StateSince = Time.time;
                    netId.Span.Enter(Time.time, Time.frameCount);
                    netId.StateSinceReal = Time.unscaledTime;
                    netId.Choice = ChoiceOf(netId, fsm.currentState, fsm.GetState(target));
                    if (fsm.GetState(target) is Enemy.DashState dash) netId.Goal = StateMemory.Goal(dash, DashGoal(dash));
                    if (ReckonsFromHere(fsm.GetState(target))) TellLetOff(netId, new LetOff { State = netId.StateSeq, Part = LetOff.Begins, X = netId.Entity.transform.position.x, Y = netId.Entity.transform.position.y });
                    else if (!isPut && BeginsOnTheWay(netId, fsm.GetState(target))) TellLetOff(netId, new LetOff { State = netId.StateSeq, Part = LetOff.Begins, X = netId.Entity.transform.position.x, Y = netId.Entity.transform.position.y }, EnemyTrack.Interrupts(target));
                    else if (EnemyTrack.Interrupts(target) && netId.Stopped.Again(netId.StateSeq, Time.unscaledTime, out var first)) HostTell(MsgType.LetOff, first.Write());
                    bool wentHome = netId.GoalNumber == EnemyStateEntry.HomeGoal && Time.unscaledTime - netId.HomeAt < HomeIsNewsSec;
                    netId.GoalNumber = 0;
                    if (wentHome) netId.GoalNumber = EnemyStateEntry.HomeGoal; // it stands in the next frame, and no message may have gone out yet
                    if (isPut)
                    {
                        netId.Goal = Vector2.zero;
                        netId.GoalNumber = EnemyStateEntry.PutGoal;
                        netId.GoalHeading = notes;
                    }
                    if (HasStunLength(fsm.GetState(target)) || netId.LetOff.Steps > 0 && EnemyTrack.Interrupts(target)
                        || EnemyTrack.Interrupts(target) && (fsm.currentState is EarthMage.EarthMageShootRockState || fsm.currentState is OrbChargeFamiliar.OrbChargeAttackState || fsm.currentState is Cyclops.CyclopsAttackState || fsm.currentState is SuperArcher.SuperArcherSpreadShotState)) // frozen, it says the same
                    {
                        netId.Goal = new Vector2(netId.Entity.hitStunDurationModifier, netId.LetOff.Notes);
                        netId.GoalNumber = StunNumber;
                        netId.GoalHeading = netId.LetOff.Steps;
                    }
                    if (netId.ArmorFellAgain && netId.GoalNumber == 0 && EnemyTrack.Interrupts(target))
                    {
                        netId.Goal = Vector2.zero;
                        netId.GoalNumber = EnemyStateEntry.ArmorGoal;
                        netId.GoalHeading = 0;
                    }
                    netId.ArmorFellAgain = false;
                    BossStars.WillTell(netId, fsm.GetState(target));
                    if (WizardHelpers.Strikes(netId.Entity, target))
                    {
                        netId.Goal = new Vector2(WizardHelpers.TargetId(netId.Entity), 0f);
                        netId.GoalNumber = StrikeNumber;
                        netId.GoalHeading = WizardHelpers.StrikeWay(netId.Entity);
                    }
                    if (netId.Entity is OrbMetalFamiliar orb && fsm.GetState(target) is OrbMetalFamiliar.BurstAttackState)
                    {
                        netId.Goal = MetalOrbs.Burst(orb);
                        netId.GoalNumber = BurstNumber;
                    }
                    // It leaps back after its first burst, or has just gone off for good. Its object does not outlive this frame.
                    if (netId.Entity is Seeker seeker && (netId.Choice || netId.Struck && target == DeadStateName))
                    {
                        netId.Goal = seeker.transform.position;
                        netId.GoalNumber = EnemyStateEntry.TouchGoal;
                        netId.GoalHeading = SeekerSync.WayOf(seeker);
                    }
                    // An archer's attack that goes over into anything else: its copy lets no more fly than this (ArcherVolley.cs).
                    // Read from the attack itself: the last arrow can have flown in the call that ends it.
                    if (netId.GoalNumber == 0 && ArcherVolley.Counts(fsm.currentState) && (ArcherVolley.StepsOf(fsm.currentState) > 0 || ArcherVolley.Sounded(fsm.currentState)))
                    {
                        netId.GoalNumber = EnemyStateEntry.VolleyGoal;
                        netId.GoalHeading = (byte)(ArcherVolley.StepsOf(fsm.currentState) | (ArcherVolley.Sounded(fsm.currentState) ? EnemyStateEntry.BowHeard : 0));
                    }
                    // An ordinary swing that had sounded, whatever comes after it but a blow, which says so by itself (Choice). Told by the length of the attack alone, one that
                    // ended a frame or two after its sound was in doubt, and in doubt there was none (last-shots 2026-12-30_14-47-12, 44.2 s: a knight, 37 ms).
                    if (netId.GoalNumber == 0 && !EnemyTrack.Interrupts(target) && fsm.currentState is Enemy.AttackState swung && !(netId.Entity is MimicEnemy) && SwingSounded(swung))
                    {
                        netId.GoalNumber = EnemyStateEntry.VolleyGoal;
                        netId.GoalHeading = EnemyStateEntry.BowHeard;
                    }
                    // The same for a mage's that something else than a blow breaks off, as a fall into a pit. One that has ended by itself needs no word.
                    if (netId.GoalNumber == 0 && fsm.currentState is Mage.BaseSpreadShotState cut && !cut.windupComplete && netId.VolleySteps > 0)
                    {
                        netId.GoalNumber = EnemyStateEntry.VolleyGoal;
                        netId.GoalHeading = netId.VolleySteps;
                    }
                    // And for a zone enemy's that ends before it has struck, as in a fall. By itself it ends only after that.
                    if (netId.GoalNumber == 0 && fsm.currentState is ZoneEnemy.ZoneAttackState && steps == 0 && !EnemyTrack.Interrupts(target))
                    {
                        netId.GoalNumber = EnemyStateEntry.VolleyGoal;
                        netId.GoalHeading = LateAttack.NothingYet;
                    }
                    // An earth mage whose rock breaks at somebody right in front of its hands leaves its attack in the next frame, thrown or not. In the slow motion of a signature
                    // the copies are behind by their own clocks and not by the real one, so they left before their throw: no burst of air and no sound on both guests' screens
                    // (moments-random-fight 2026-12-29_18-57-21, 35.2 s).
                    if (netId.GoalNumber == 0 && fsm.currentState is EarthMage.EarthMageShootRockState && !EnemyTrack.Interrupts(target) && RushNotes(fsm.currentState) == RockThrown)
                    {
                        netId.GoalNumber = EnemyStateEntry.VolleyGoal;
                        netId.GoalHeading = RockThrown;
                    }
                    if (netId.GoalNumber == 0 && !EnemyTrack.Interrupts(target) && RushNotes(fsm.currentState) == FanHeard && fsm.currentState is SuperArcher.SuperArcherSpreadShotState)
                    {
                        netId.GoalNumber = EnemyStateEntry.VolleyGoal;
                        netId.GoalHeading = EnemyStateEntry.BowHeard;
                    }
                    // The place is free for the aim of the next state then (AimBesideVolley). That of a dash is there already.
                    if (netId.GoalNumber == EnemyStateEntry.VolleyGoal && !(fsm.GetState(target) is Enemy.DashState)) netId.Goal = Vector2.zero;
                    if (target == DeadStateName)
                    {
                        netId.Died = true;
                        netId.DiedAt = netId.Entity.transform.position;
                    }
                    AttackBeats.Enters(netId, fsm.GetState(target));
                }
                return true;
            }
            if (ReferenceEquals(fsm, _applying))
            {
                _applying = null; // only this change: what the state itself starts is the host's call
                AttackBeats.Enters(netId, target == null ? null : StateOf(fsm, target));
                return true;
            }
            if (fsm.currentState == null) return true; // the enemy is being set up
            if (target == OutroStateName)
            {
                if (netId.HostDead) return true;
                netId.OutroWanted = true;
            }
            // Null: the lightning boss's dash goes on to an attack that only the host has chosen.
            if (target == null || Enters(fsm, target, allowSelf)) EndState(netId);
            return false;
        }

        private static readonly AccessTools.FieldRef<SuperRogue, Enemy.SkillState> Healing =
            AccessTools.FieldRefAccess<SuperRogue, Enemy.SkillState>("regenState");

        // A state can be over before a message tells of it: an archer that dashes a short way shoots after 0.03 s. The
        // glow, the smoke and the burst with which it began were then missing on the guests, and a body that had
        // teleported slid there. A metal orb of the lightning boss bursts in the frame after he says so. An earth mage's boulder and an earth
        // knight's shield are there from the beginning, and come down or go off also if the attack ends at once. A relic's familiar
        // that wound up and went with its relic 30 ms after it had set out was in no message, and no guest heard it (cut-charge 2026-12-30_13-04-26, 42.87 s). An orb that is
        // called sounds as its attack begins, and was often struck in the next frame (playthrough-earth 2026-12-29_05-41-22, 260.07 s: 16 ms). Every state of which this has to be asked: coverage/unheard.tsv. Any other state that short shows nothing that stays, and its time counts for the one before
        // (StateSpan).
        private static bool ShowsAtOnce(IState? state) =>
            state is Enemy.DashState || state is Enemy.RandomTeleportState || state is Pinata.PinataTauntState
            || state is Enemy.SkillState skill && skill.usePowerUpEffect && !skill.disablePowerUpEffect && !HadAllItCalls(skill)
            || state is OrbMetalFamiliar.BurstAttackState || state is EarthMage.EarthMageThrowBoulderState
            || state is EarthKnight.EarthKnightExplosionShieldState || state is ChargeFamiliar.AttackState charge && FamiliarCharge.Began(charge)
            || state is OrbShootFamiliar.OrbShootAttackState || state is OrbChargeFamiliar.OrbChargeAttackState || state is OrbMetalFamiliar.SpinAttackState
            || state is MovingStatue.MovingStatueAttackState || state is MiniBoss.MiniBossReadyState
            // The drill and the stones of a thunder zone enemy that a wizard killed after 14 ms were on the host's screen alone (playthrough-air 2026-12-30_15-03-18, 416.88 s).
            || state is ThunderZoneEnemy.ThunderZoneAttackState || state is FlameZoneEnemy.FlameZoneAttackState || state is WindZoneEnemy.WindZoneAttackState
            || state is EarthZoneEnemy.EarthZoneAttackState || state is WindMinion.WindMinionAttackState || state is ChaosMinion.ChaosMinionAttackState;

        // Told if the game ran them for a frame. PatchCheck reads the classes here (Unheard.cs): what extends one of them needs no row in coverage/unheard.tsv.
        // A blow or a death in the very frame in which one began says so too: it had sounded by then. One that leaves by itself in that frame never ran.
        private static bool ToldOnceItRan(IState state) => state is Boss.BossSkillState || state is Enemy.SkillState || state is Coffin.CoffinAttackState;

        // A summoner that still has all it can call goes on at once, without a glow, a sound or an outline (Enemy.SummonState.OnEnter). A guest's
        // copy has none on its list, since they come from the host, and would show all three (enemies-super-2 2026-12-27_23-48-04, 148.3 s).
        // Its wind-up then still counts as complete from the time before: that made it an attack that had come off, and guests heard of it all the
        // same (last-shots 2026-12-28_11-46-22, 612.8 s).
        private static bool HadAllItCalls(Enemy.SkillState skill) =>
            skill is Enemy.SummonState summons && summons.curMinionCount >= summons.maxMinionCount;

        // Host: also every other attack that ran for a frame at least, however short. A thunder archer had drawn and was hit 43 ms after it began, and an attack
        // can hurt before any guest has heard of it. What only warns of it, the sound of a blob that is about to roll or a circle on the floor, is for every player too.
        // Of a boss's attacks many strike as they begin, and what they made stays and hurts. The last boss threw his chaos cluster and went on after 18 ms, and no guest saw the cluster or its seven pillars
        // (boss-sync-last3 2026-12-28_04-29-04, 12.0 s). One that he left in the same moment never ran, as his dash when he is near enough
        // (playthrough-loop, -fire and playthrough 2026-12-27, version 282). For others not within 0.3 s of the last step of an attack
        // that counts them: the blow then says how far that one was, or its javelin would be missing (LetOffBefore). Nor what an archer began and gave up before its
        // arrow was there for a frame: that was one picture with the bow raised, without a sound.
        private static bool ShowedMore(EnemyNetId netId, IState state, bool byBlow)
        {
            bool ran = Time.time > netId.StateSince || byBlow;
            if (state is Boss.BossSkillState) return ran;
            // A lancer's swing right after its leap says itself that the leap had thrown (ChoiceOf). Ended in the frame in which it began, it was in no message for 0.3 s after
            // a leap (ground-aims 2026-12-30_18-04-36, 113.8 and 136.7 s).
            if (netId.LetOff.StillCounts(Time.time) && !(netId.Choice && netId.Entity is Lancer && state is Enemy.AttackState)) return false;
            if (ToldOnceItRan(state)) return (ran || state is Enemy.SkillState skill && HasLetOff(skill)) && !ArcherVolley.CameToNothing(state, netId); // a coffin's circle is there as it begins
            // An ordinary swing only once it has sounded, by the game's clock (Rogue) or by its picture (a lancer: LancerAttackWindup), else for each one that a blow stops at once a guest would hear of nothing.
            if (state is Enemy.AttackState swing) return SwingSounded(swing) || netId.SoundedSeq == netId.StateSeq;
            return AttackBeats.Counts(state) && !AttackBeats.NothingYet(state, StepsOf(netId, state, out byte notes), notes);
        }

        // itsTimeCounts: false for a blow that another one follows. The second then still says how long the attack lasted, for a
        // guest that hears only of that one.
        private static void KeepEnded(EnemyNetId netId, bool itsTimeCounts = true)
        {
            (netId.Ended ??= new EndedStates()).Add(Describe(netId, true), Time.unscaledTime, netId.Span.IsTold && !WentHomeUntold(netId));
            if (itsTimeCounts) netId.Span.Told();
        }

        // The one thing about a state that a guest cannot know and that shows. The last boss: nothing. A blow:
        // the attack that it ended had come off (ComeOff). The super rogue: he can heal next, so he appears among twelve
        // places and not nine. An attack in parts: this is a later one. A flame seeker: it has gone off once and leapt back.
        // After a lancer's leap: it had struck or thrown its javelin (LeapMustThrow). Roaming: it found no place to go to (RoamWays, once the state has begun).
        private static bool ChoiceOf(EnemyNetId netId, IState? current, IState next)
        {
            if (netId.Entity is FinalBoss) return false;
            if (EnemyTrack.Interrupts(next.name)) return netId.LetOff.CameOff;
            if (current is Archer.ArcherAttackSkillState) return !ArcherVolley.CameToNothing(current, netId); // see CameToNothing below
            if (current is Lancer.LancerLeapAttackState leap) return LancerJump.StepsOf(leap) > 0;
            return netId.Entity is SuperRogue rogue && next is SuperRogue.SuperRogueStealthState ? Healing(rogue).IsReady()
                : StateMemory.IsLaterPart(next);
        }

        private static bool CameOff(EnemyNetId netId, IState? current) =>
            current is SuperCoffin.SuperCoffinJumpAttackState jump ? CoffinJump.LandsAnyway(jump)
            : current is OrbChargeFamiliar.OrbChargeAttackState rush ? Rushes(rush)
            : current is Enemy.SkillState skill ? HasLetOff(skill) // the blow after it says the same
            : current is MimicEnemy.MimicAttackState ? netId.HasBitten // it sounds as it begins
            : current is Enemy.AttackState swing ? SwingSounded(swing) // for the news of a death (LastSwingSounds)
            : current != null && EnemyTrack.Interrupts(current.name) && netId.Choice;

        // A summoner's orb winds up and rushes off with a burst of air and a sound. Hit 16 ms after that, it had none on two guests
        // (playthrough-loop 2026-12-28_10-42-21, 623.6 s).
        private static readonly AccessTools.FieldRef<OrbChargeFamiliar.OrbChargeAttackState, bool> Rushes =
            AccessTools.FieldRefAccess<OrbChargeFamiliar.OrbChargeAttackState, bool>("attackStarted");
        private static readonly AccessTools.FieldRef<OrbChargeFamiliar.OrbChargeAttackState, ChaosQuickStopwatch> RushWaits =
            AccessTools.FieldRefAccess<OrbChargeFamiliar.OrbChargeAttackState, ChaosQuickStopwatch>("chargeStopwatch");

        // The rush ends with dust and a sound of its own. Hit a frame before that, the host's orb had neither, and the copies, up to two frames longer in
        // their rush, had both (playthrough-fire 2026-12-28_15-03-34, 737.7 s, both guests).
        private const byte Done = 1, RushOver = Done;
        private static readonly AccessTools.FieldRef<OrbChargeFamiliar.OrbChargeAttackState, bool> RushIsOver =
            AccessTools.FieldRefAccess<OrbChargeFamiliar.OrbChargeAttackState, bool>("attackComplete");
        private static readonly AccessTools.FieldRef<Movement, float> DashTimer = AccessTools.FieldRefAccess<Movement, float>("dashTimer");
        private static readonly AccessTools.FieldRef<Movement, bool> DashBegun = AccessTools.FieldRefAccess<Movement, bool>("dashInitiated");

        // An earth mage's rock is there half a second before it is thrown, and a blow said only that it was there. Hit 50 ms before the throw, the host's went out in
        // its hands, and both guests' mages, up to 53 ms longer in their attack, threw theirs (playthrough 2026-12-28_18-04-39, 365.2 s).
        private const byte RockThrown = Done;

        private static byte RushNotes(IState? state) => state is OrbChargeFamiliar.OrbChargeAttackState rush && RushIsOver(rush) ? RushOver
            : state is EarthMage.EarthMageShootRockState rock && rock.windupComplete ? RockThrown
            : state is Cyclops.CyclopsAttackState eye && BeamHums(BeamOf(CyclopsOf(eye))) ? BeamHeard
            : state is SuperArcher.SuperArcherSpreadShotState fan && FanSounded(fan) ? FanHeard : (byte)0;

        // The draw of a super archer's fan, as of the other bows (EnemyStateEntry.HeardTheBow). See SoundOfTheFan.
        private const byte FanHeard = Done;

        // A cyclops's beam hums from its first Update on, one frame after it came out. Hit in the frame in which it came out, the host's was gone before that, and the
        // copy's, which went on for two frames more, stood there for 72 ms and hummed (attack-meets-1 2026-12-29_21-45-21, 164.1 s).
        private const byte BeamHeard = Done;
        private static readonly Type ShootType = AccessTools.Inner(typeof(Laser), "ShootState");
        private static readonly System.Reflection.FieldInfo BeamHum = AccessTools.Field(ShootType, "beamAudio");

        private static bool BeamHums(Laser laser) =>
            laser != null && LaserFsm(laser)?.currentState is IState shoot && shoot.GetType() == ShootType && BeamHum.GetValue(shoot) is AudioSource hum && hum != null;

        // Guest: the copy's beam is out, and all that the host's had of it has been shown.
        private static bool BeamIsOver(EnemyNetId puppet) =>
            !puppet.StateDone && puppet.Entity.fsm!.currentState is Cyclops.CyclopsAttackState eye
            && LateAttack.HadOnlyItsBeginning(BeamIsOut(BeamOf(CyclopsOf(eye))), NotesAtItsEnd(puppet), BeamHeard);

        // Guest: the copy would throw its rock now, and the host's was hit or killed before that.
        private static bool RockStaysHeld(EnemyNetId puppet, IState state) =>
            state is EarthMage.EarthMageShootRockState rock && BoulderMade(rock) && !rock.windupComplete && ChaosStopwatch.Check(rock.windupStopwatchID)
            && NotesAtItsEnd(puppet) is byte notes && notes != RockThrown;

        // Guest: what the host's enemy had noted as a blow, its death or a call of its summoner ended the attack that the copy is still in. None: that has not been heard of.
        private static byte? NotesAtItsEnd(EnemyNetId puppet)
        {
            if (puppet.AppliedSeq < 0) return null;
            if (_dying.TryGetValue(puppet.Id, out var one) && one.Death.Attack == (byte)puppet.AppliedSeq) return one.Death.AttackDone ? Done : (byte)0;
            if (!_tracks.TryGetValue(puppet.Id, out var track) || !track.Following((byte)puppet.AppliedSeq, out var next)) return null;
            if (next.IsPut) return next.GoalHeading; // called into the next line: four sounded here alone (enemies-super-2 2026-12-28_18-53-06, 79.7 s)
            return EnemyTrack.Interrupts(next.State) && next.HasGoal && next.GoalNumber == StunNumber ? (byte)next.GoalY : (byte?)null;
        }

        // Guest: the host's rush had come to its end before the blow or the death, so the copy's does now. An earth mage's rock is thrown.
        private static void EndRush(EnemyNetId netId, byte notes)
        {
            if (notes == RockThrown && !netId.StateDone && netId.Entity.fsm!.currentState is EarthMage.EarthMageShootRockState rock && BoulderMade(rock) && !rock.windupComplete)
            {
                ChaosStopwatch.Stop(rock.windupStopwatchID);
                RunState(netId, fixedStep: false, justBegun: true);
                if (rock.windupComplete) netId.AppliedFrame = Time.frameCount; // it flies off before the blow
                return;
            }
            if (notes != RushOver || netId.StateDone || !(netId.Entity.fsm!.currentState is OrbChargeFamiliar.OrbChargeAttackState rush) || !Rushes(rush) || RushIsOver(rush)) return;
            DashBegun(netId.Entity.movement) = true;
            DashTimer(netId.Entity.movement) = 0f;
            RunState(netId, fixedStep: true, justBegun: true);
        }

        // These begin with a run, and burst off in the first step of the physics, before their first Update. The fire boss was hit 17 ms after his combo began: his burst of fire
        // and its sound were on the host's screen alone, as a copy has its first step only two frames after it began (hit-count 2026-12-29_01-21-54, 191.6 s, both
        // guests). Which attacks show something in a step: tools/PatchCheck/SettingOff.cs. The last boss's gale is one of the air boss's. A rolling blob is in HasShownSomething.
        internal static bool ShowsInItsFirstStep(IState? state) => state is FireBoss.FireBossFireComboState || state is AirBoss.AirBossGaleBlastState;

        // Guest: the host's attack had that step before it ended, and the copy takes it now. What it made has to begin, so the end comes in a later frame.
        private static bool TakesItsFirstStep(EnemyNetId netId, float ranOnHost)
        {
            if (netId.StateDone || netId.Stepped || !LateAttack.HadAStep(ranOnHost, Time.fixedDeltaTime) || !ShowsInItsFirstStep(netId.Entity.fsm!.currentState)) return false;
            RunState(netId, fixedStep: true, justBegun: true);
            netId.AppliedFrame = Time.frameCount;
            return netId.Stepped;
        }

        // A mage's wind-up counts as complete only after the last of its shots, an archer's never.
        private static bool HasLetOff(Enemy.SkillState skill) =>
            skill.windupComplete && !HadAllItCalls(skill) || skill is Mage.BaseSpreadShotState volley && Initialized(volley) || ArcherVolley.StepsOf(skill) > 0
            || skill is Lancer.LancerLeapAttackState leap && LancerJump.Jumped(leap) || GroundAims.HasMadeItsBlast(skill)
            || HasShownSomething(skill);

        // Attacks that never call their wind-up complete. The cyclops's beam is fired by the laser itself; an earth mage's
        // boulder is there before its wind-up. A blow right after them came first on a guest, and neither was shown there
        // (playthrough-air and -earth, version 363, 592.2 and 250.2 s). The thunder rogue strikes as its way through the air is over: hit 33 ms after that, it had
        // struck on no guest's screen (playthrough-loop 2026-12-28_09-57-30, 1512.5 s). A blob that rolls hums from its first step on: hit 66 ms after that, it had
        // hummed on no guest's screen (playthrough-earth 2026-12-28_11-56-16, 930.4 s, twice).
        private static bool HasShownSomething(Enemy.SkillState skill) =>
            skill is Cyclops.CyclopsAttackState beams && BeamIsOut(beams)
            || skill is EarthMage.EarthMageShootRockState rock && BoulderMade(rock)
            || skill is ThunderRogue.ThunderRogueLightningMoveState strike && HasArrived(strike)
            || skill is FrostLancer.FrostLancerIceBeamState beam && BeamStarted(beam)
            || skill is BlobRoller.BlobRollState roll && Hums(roll) != null || HasSetOff(skill);

        // These strike in the moment in which this is set, with their sound, but call their wind-up complete only when all is done. A thunder lancer was hit 32 ms
        // after its thrust began, and no guest saw the thrust, which hurts (playthrough-loop 2026-12-28_12-45-02, 882.5 s, both guests).
        private static readonly Dictionary<Type, System.Reflection.FieldInfo> SetOffBy = new Dictionary<Type, System.Reflection.FieldInfo>
        {
            { typeof(Enemy.LungeState), AccessTools.Field(typeof(Enemy.LungeState), "lungeStarted") }, // rogue, knights, spike spider
            { typeof(ThunderLancer.ThunderLancerPiercingShockState), AccessTools.Field(typeof(ThunderLancer.ThunderLancerPiercingShockState), "dashStarted") },
            { typeof(ThunderKnight.ThunderKnightThunderChargeState), AccessTools.Field(typeof(ThunderKnight.ThunderKnightThunderChargeState), "dashStarted") },
            { typeof(ThunderRogue.ThunderRogueTeleStabState), AccessTools.Field(typeof(ThunderRogue.ThunderRogueTeleStabState), "lsThrown") },
            { typeof(WindLancer.WindLancerWindLanceState), AccessTools.Field(typeof(WindLancer.WindLancerWindLanceState), "dashStarted") },
            { typeof(WindLancer.WindLancerWindFlurryState), AccessTools.Field(typeof(WindLancer.WindLancerWindFlurryState), "attackStarted") },
            { typeof(WindRogue.WindRogueWindShurikenState), AccessTools.Field(typeof(WindRogue.WindRogueWindShurikenState), "shotStarted") },
            { typeof(WindRogue.WindRogueSlicingBarrageState), AccessTools.Field(typeof(WindRogue.WindRogueSlicingBarrageState), "sliceStarted") },
            // These three were found by the check in tools/PatchCheck/SettingOff.cs, not by a run. The first dashes twice, and the flag is off between the two.
            { typeof(Enemy.DiagonalDashState), AccessTools.Field(typeof(Enemy.DiagonalDashState), "dashEffectPlayed") },
            { typeof(SuperLancer.SuperLancerRainLanceState), AccessTools.Field(typeof(SuperLancer.SuperLancerRainLanceState), "hasJumped") },
            { typeof(SuperArcher.SuperArcherSpreadShotState), AccessTools.Field(typeof(SuperArcher.SuperArcherSpreadShotState), "projectileReleased") },
        };

        // The bolts of a thunder archer's spread come one after another, and the wind-up is complete after the last.
        private static readonly AccessTools.FieldRef<ThunderArcher.ThunderArcherThunderSpreadState, int> BoltsMade =
            AccessTools.FieldRefAccess<ThunderArcher.ThunderArcherThunderSpreadState, int>("atkCounter");

        internal static bool HasSetOff(IState state) => state is ThunderArcher.ThunderArcherThunderSpreadState spread ? BoltsMade(spread) > 0 :
            (SetOffBy.TryGetValue(state.GetType(), out var set) || state is Enemy.LungeState && SetOffBy.TryGetValue(typeof(Enemy.LungeState), out set)) && (bool)set.GetValue(state);

        internal static readonly AccessTools.FieldRef<BlobRoller.BlobRollState, AudioSource> Hums =
            AccessTools.FieldRefAccess<BlobRoller.BlobRollState, AudioSource>("spinAudio");

        // A frost lancer's beam grows for a while after it starts, and only then is the wind-up complete. Hit 33 ms after the start, it had started on no
        // guest's screen (playthrough-loop 2026-12-28_10-42-21, 1874.5 s).
        private static readonly AccessTools.FieldRef<FrostLancer.FrostLancerIceBeamState, bool> BeamStarted =
            AccessTools.FieldRefAccess<FrostLancer.FrostLancerIceBeamState, bool>("beamStarted");

        private static readonly AccessTools.FieldRef<ThunderRogue.ThunderRogueLightningMoveState, bool> HasArrived =
            AccessTools.FieldRefAccess<ThunderRogue.ThunderRogueLightningMoveState, bool>("moveCompleted");

        /// <summary>A cyclops's beam goes by a clock of its own, not by one of the attack.</summary>
        internal static bool BeamIsOut(Cyclops.CyclopsAttackState attack) => BeamIsOut(BeamOf(CyclopsOf(attack)));

        private static bool BeamIsOut(Laser laser) => laser != null && LaserFsm(laser) is FSM beam && beam.currentStateName.Contains("Shoot");

        private static readonly AccessTools.FieldRef<Cyclops, Laser> BeamOf = AccessTools.FieldRefAccess<Cyclops, Laser>("currentLaser");
        private static readonly AccessTools.FieldRef<Laser, FSM> LaserFsm = AccessTools.FieldRefAccess<Laser, FSM>("fsm");

        private static readonly AccessTools.FieldRef<Cyclops.CyclopsAttackState, Cyclops> CyclopsOf =
            AccessTools.FieldRefAccess<Cyclops.CyclopsAttackState, Cyclops>("parent");
        internal static readonly AccessTools.FieldRef<EarthMage.EarthMageShootRockState, bool> BoulderMade =
            AccessTools.FieldRefAccess<EarthMage.EarthMageShootRockState, bool>("isSummoned");

        private static bool CountsSteps(IState? attack) =>
            attack is Mage.BaseSpreadShotState || ArcherVolley.Counts(attack) || AttackBeats.Counts(attack);

        // Those whose steps a blow and a death tell of. A lancer's: it has struck or thrown. The shots of a leap are still counted one by one.
        private static bool SaysSteps(IState? attack) => CountsSteps(attack) || attack is Lancer.LancerLeapAttackState || AttackBeats.InParts(attack);

        // Host: the state that ends now is a blow or a fall, and says how far the attack before it came.
        // Or any other that says so: a wind zone enemy idled for 16 ms after an attack that it left, no guest heard of that, and the copy's
        // arrows, which the host's had not shot, flew on (last-shots 2026-12-28_02-39-29, 40.0 s).
        private static bool SaysHowFar(EnemyNetId netId, string state) =>
            netId.GoalHeading > 0 && (netId.GoalNumber == StunNumber && EnemyTrack.Interrupts(state) || netId.GoalNumber == EnemyStateEntry.VolleyGoal);

        // notes: only of a boss's attack, and whether an archer's bow was heard.
        private static byte StepsOf(EnemyNetId netId, IState? attack, out byte notes)
        {
            notes = ArcherVolley.Sounded(attack) ? (byte)1 : (byte)0;
            return AttackBeats.CountsForDeath(attack) ? AttackBeats.StepsOf(netId, attack, out notes) : OwnSteps(netId, attack);
        }

        // Guest: the attack that runs goes on until it is as far as the host's was, which ended with this many steps.
        private static bool StepsComeFirst(EnemyNetId netId, int hostSteps, int hostNotes, float ranOnHost, float waited, bool falls) =>
            AttackBeats.CountsForDeath(netId.Entity.fsm!.currentState)
                ? AttackBeats.ComesFirst(netId, netId.Entity.fsm.currentState, hostSteps, hostNotes, Time.time - netId.AppliedAt, ranOnHost, FrameSec, waited, falls)
                : LateAttack.ComesFirst(OwnSteps(netId, netId.Entity.fsm.currentState), hostSteps, waited,
                    lacksSound: hostNotes == 1 && ArcherVolley.Counts(netId.Entity.fsm.currentState) && !ArcherVolley.Sounded(netId.Entity.fsm.currentState));

        // Guest: the game's time all but stands (a won room, the death of a boss, a signature), so what the copy's attack lacks does not come by its clock. The host's
        // had made it: the copy does now, and ends in the next frame. True: something came. For the volleys of mages and archers and for all that is counted in beats (AttackBeats): a super
        // lancer that guarded an exit struck nine times, and eight on the guest (pause-alone-floor 2026-12-31_15-50-23, 29.0 s).
        private static bool ComesAtOnce(EnemyNetId netId, int hostSteps, bool bowWasHeard, float ranOnHost)
        {
            var attack = netId.Entity.fsm!.currentState;
            bool inBeats = AttackBeats.CountsForDeath(attack);
            if (netId.StateDone || !(inBeats || attack is Mage.BaseSpreadShotState || ArcherVolley.Counts(attack))) return false;
            int had = StepsOf(netId, attack, out _), has = had;
            if (had == 0 && inBeats) return false; // it was in it when this guest came: how far it is nobody knows
            bool again = false;
            for (int tries = LateAttack.TriesFor(had, hostSteps); tries > 0 && has < hostSteps && !netId.StateDone && ReferenceEquals(netId.Entity.fsm.currentState, attack); tries--)
            {
                bool inStep = false;
                if (inBeats)
                {
                    if (!AttackBeats.MakeDue(netId, again, out inStep)) break;
                }
                else if (attack is Mage.BaseSpreadShotState volley) MageVolley.MakeDue(volley);
                else ArcherVolley.MakeDue(attack);
                RunState(netId, inStep, justBegun: true);
                int now = StepsOf(netId, attack, out _);
                again = now == has;
                has = now;
            }
            int made = has - had;
            if (made <= 0) return false;
            if (bowWasHeard && ArcherVolley.Counts(attack)) ArcherVolley.SoundOfTheBow(netId.Entity, ranOnHost); // or the end would wait for it
            netId.AppliedFrame = Time.frameCount; // what it made has to begin
            ThrottledLog.Info("volley-at-once", $"[EnemySync] {netId.Id}: {made} steps of its attack at once, as the game's time stands (the host's had {hostSteps})");
            return true;
        }

        // Guest: the host's lancer was hit in the air before it had thrown or struck, and the copy is in the air too.
        private static bool NothingMoreToThrow(EnemyNetId netId, int hostSteps) =>
            netId.Entity.fsm!.currentState is Lancer.LancerLeapAttackState leap && LateAttack.LeapIsOver(LancerJump.Jumped(leap), hostSteps);

        // Guest: the host's lancer threw its javelin in the leap that the copy is still in, went over to its strike and was killed or hit right
        // after. That blow speaks of the strike, of which guests had heard, and the copy went on to it without a throw. The javelin came
        // down and hurt with nobody else seeing it (ground-aims 2026-12-28_00-05-26, 67.2 s).
        private static bool LeapMustThrow(EnemyNetId netId, EnemyTrack track) =>
            netId.Entity.fsm!.currentState is Lancer.LancerLeapAttackState leap && LancerJump.StepsOf(leap) == 0 && track.HadLetOff(netId.AppliedSeq);

        // Host: when this attack came to its last step. A lancer's leap does not note it: now, so it counts for longer.
        private static float SteppedAt(EnemyNetId netId, IState? attack) =>
            AttackBeats.CountsForDeath(attack) && netId.Beats != null ? netId.Beats.SteppedAt : attack is Lancer.LancerLeapAttackState ? Time.time : netId.VolleySteppedAt;

        private static byte OwnSteps(EnemyNetId netId, IState? attack) =>
            attack is Lancer.LancerLeapAttackState leap ? LancerJump.StepsOf(leap) : attack is ChargeFamiliar.AttackState charge ? LateAttack.ChargeSteps(FamiliarCharge.Began(charge), false, FamiliarCharge.ShowedLine(netId, charge)) : netId.VolleySteps;

        // Guest: what the copy let off after the step at which the host's attack was ended goes out. A lancer's throw is made.
        private static void TakeBackSteps(EnemyNetId netId, int hostSteps, int hostNotes)
        {
            var attack = netId.Entity.fsm?.currentState;
            if (AttackBeats.CountsForDeath(attack)) AttackBeats.TakeBack(netId, hostSteps, hostNotes, onlyStrikes: !AttackBeats.Counts(attack));
            else if (netId.Entity.fsm?.currentState is Lancer.LancerLeapAttackState leap) LancerJump.LetThrow(leap);
            else MageVolley.TakeBack(netId, hostSteps);
        }

        /// <summary>
        /// Guest: the running attack of an archer went over into something else on the host before an arrow was there. The game lets
        /// an archer change its mind as it draws. What comes next is known here already and only waits for its time.
        /// </summary>
        internal static bool CameToNothing(FSM fsm) =>
            !NetManager.IsHost && _byFsm.TryGetValue(fsm, out var netId) && netId.AppliedSeq >= 0 && _tracks.TryGetValue(netId.Id, out var track)
            && track.Following((byte)netId.AppliedSeq, out var next) && !next.Choice;

        /// <summary>Guest: of those, no blow ended it: the host's archer had its first look and took something else.</summary>
        internal static bool ChangedItsMind(FSM fsm) =>
            _byFsm.TryGetValue(fsm, out var netId) && _tracks.TryGetValue(netId.Id, out var track)
            && track.Following((byte)netId.AppliedSeq, out var next) && !EnemyTrack.Interrupts(next.State);

        /// <summary>Guest: how far the host's volley went in the attack that the copy is still in, 0: not known.</summary>
        internal static int HostsSteps(FSM fsm) =>
            !NetManager.IsHost && _byFsm.TryGetValue(fsm, out var netId) && netId.AppliedSeq >= 0 && _tracks.TryGetValue(netId.Id, out var track)
            && track.Following((byte)netId.AppliedSeq, out var next) ? next.HostSteps : 0;

        private static readonly AccessTools.FieldRef<Mage.BaseSpreadShotState, bool> Initialized =
            AccessTools.FieldRefAccess<Mage.BaseSpreadShotState, bool>("attackInitalized");

        /// <summary>Guest: the host's is dead, and the copy only finishes its attack here.</summary>
        internal static bool IsDeadOnHost(Entity enemy) => _dying.Count > 0 && enemy.GetComponent<EnemyNetId>() is EnemyNetId copy && _dying.ContainsKey(copy.Id);

        /// <summary>Guest: the host's is dead, and says nothing of the attack that the copy is in.</summary>
        internal static bool GoesNow(EnemyNetId copy) => _dying.TryGetValue(copy.Id, out var one) && one.Death.Attack != (byte)copy.AppliedSeq;

        /// <summary>Guest: the host's familiar is dead, and went as it wound up in this attack.</summary>
        internal static bool WentInWindup(EnemyNetId copy) =>
            _dying.TryGetValue(copy.Id, out var one) && one.Death.Attack == (byte)copy.AppliedSeq && one.Death.AttackSteps == LateAttack.WindsUp;

        /// <summary>Guest: or a little later, when the line of its charge had been seen.</summary>
        internal static bool WentWithLine(EnemyNetId copy) =>
            _dying.TryGetValue(copy.Id, out var one) && one.Death.Attack == (byte)copy.AppliedSeq && one.Death.AttackSteps == LateAttack.ShowsLine;

        // Host: one that has let something off can have more to come, as the three fireballs of a mage. Not every one says
        // whether it has begun: a boss's and a familiar's count as begun, any other when the clock of its wind-up is over.
        // Check also says so of a clock that never ran: a mage's volley, a dash and all others with a clock of their own count from their first moment.
        private static void NoteAttack(EnemyNetId netId, IState? state)
        {
            bool begun = state is Boss.BossSkillState
                || (state is ChargeFamiliar.AttackState charge ? FamiliarCharge.Began(charge) : state is Enemy.SkillState skill ? skill.windupComplete || ChaosStopwatch.Check(skill.windupStopwatchID) : state is OrbMetalFamiliar.BurstAttackState || state != null && state.name.Contains("Attack"));
            if (!begun && !ArcherVolley.Counts(state)) return;
            netId.AttackSeq = netId.StateSeq;
            netId.AttackSec = Time.time - netId.StateSince;
            netId.AttackNotes = 0;
            netId.AttackSteps = state is ChargeFamiliar.AttackState winds ? LateAttack.ChargeSteps(true, FamiliarCharge.IsWoundUp(winds), FamiliarCharge.ShowedLine(netId, winds)) : SaysSteps(state) || AttackBeats.CountsForDeath(state) ? StepsOf(netId, state, out netId.AttackNotes) : (byte)0;
            netId.AttackDone = RushNotes(state) != 0;
            netId.AttackEnd = Time.time;
        }

        // Guest: a state is shown up to 0.2 seconds late, but a blow and a death at once. An attack that the host's
        // enemy had just let off was then missing here, and its shot or its flames could still hurt. So the copy lets
        // it off before it is hit.
        private static void ComeOff(EnemyNetId netId)
        {
            if (netId.Entity.fsm!.currentState is SuperCoffin.SuperCoffinJumpAttackState jump)
            {
                CoffinJump.LetLand(jump);
                return;
            }
            if (netId.Entity.fsm!.currentState is OrbChargeFamiliar.OrbChargeAttackState rush)
            {
                if (Rushes(rush)) return;
                RushWaits(rush).IsRunning = false;
                RunState(netId, fixedStep: false, justBegun: true);
                if (Rushes(rush)) netId.AppliedFrame = Time.frameCount;
                return;
            }
            if (!(netId.Entity.fsm!.currentState is Enemy.SkillState skill) || HasLetOff(skill)) return;
            ChaosStopwatch.Stop(skill.windupStopwatchID);
            if (skill is SuperArcher.SuperArcherSpreadShotState arrows) ArcherAim.LetFly(arrows);
            RunState(netId, fixedStep: false, justBegun: true); // it can have waited until now
            if (SetsOffInPhysics(skill))
            {
                // The host's had done it, but no beat tells of it: a clock of the copy that was over a frame earlier than the host's (its dust) then
                // forbade the step, and a blob that was killed as it set off did not hum (last-shots 2026-12-29_01-26-37, 559.6 s).
                netId.Beats?.GoOn();
#if DEBUG
                ComingOff = true;
#endif
                RunState(netId, fixedStep: true, justBegun: true);
#if DEBUG
                ComingOff = false;
#endif
                // Without a goal a blob takes no step. A wizard's minion strikes it and is gone with that very blow, here before the copy has come so far: the host's had hummed for 35 ms, the copy
                // never did (target-gone 2026-12-31_02-41-28, 73.8 s). The host's word that it had is enough.
                if (skill is BlobRoller.BlobRollState roll) SoundOfTheRoll(roll);
            }
            if (HasLetOff(skill)) netId.AppliedFrame = Time.frameCount; // what it made has to begin
        }

        // Those whose mark (HasLetOff) is set in a step of the physics: a blob sets off and hums, a thunder rogue arrives and strikes. Which these are: tools/PatchCheck/SettingOff.cs.
        private static bool SetsOffInPhysics(Enemy.SkillState skill) => skill is BlobRoller.BlobRollState || skill is ThunderRogue.ThunderRogueLightningMoveState;

#if DEBUG
        internal static bool ComingOff; // for last-shots
        internal static void TellsLater() => _lastSend = Time.unscaledTime; // the next message goes out an interval from now, for helpers
        internal static bool TellsNow => EnemyTrack.IsDue(SinceSend, Time.unscaledDeltaTime); // a message goes out in this frame, after the scenario
#endif

        // Guest: a super rogue teleports only out of a blow that met it, and that blow first ends its hiding. Both are over in one moment on the host, so no guest
        // hears of the blow: hit just after it had hidden, it kept its armor's outline here and had no aura for 1.6 s (playthrough-loop 2026-12-28_11-33-22,
        // 1589.7 s, both guests).
        private static void ComesOutOfHiding(SuperRogue rogue, IState? next)
        {
            if (next is SuperRogue.SuperRogueTeleportState && HidingOf(rogue) is SuperRogue.SuperRogueStealthState hiding && IsHidden(hiding)) hiding.EndStealth();
        }

        internal static readonly AccessTools.FieldRef<SuperRogue, SuperRogue.SuperRogueStealthState> HidingOf =
            AccessTools.FieldRefAccess<SuperRogue, SuperRogue.SuperRogueStealthState>("stealthState");
        internal static readonly AccessTools.FieldRef<Enemy.StealthState, bool> IsHidden = AccessTools.FieldRefAccess<Enemy.StealthState, bool>("isStealthed");

        private static readonly AccessTools.FieldRef<BlobRoller.BlobRollState, bool> RollTouched =
            AccessTools.FieldRefAccess<BlobRoller.BlobRollState, bool>("targetHit");

        /// <summary>
        /// Guest: a rolling blob is heard from its first step of the physics. A bounce of the host's can come here before the copy's own first
        /// step (playthrough-lightning 2026-12-28_12-22-49, 68.5 s: a roll of 0 ms). The sound goes where the roll keeps it, and ends with it as
        /// on the host. A blow takes that step in ComeOff.
        /// </summary>
        internal static void SoundOfTheRoll(BlobRoller.BlobRollState roll)
        {
            if (Hums(roll) != null || RollTouched(roll) || roll.parent == null) return;
            Hums(roll) = SoundManager.PlayIfNotPlaying("BlobSpin", null, roll.parent.transform, false, -1f, -1f);
        }

        private static readonly AccessTools.FieldRef<SuperArcher.SuperArcherSpreadShotState, bool> FanSounded =
            AccessTools.FieldRefAccess<SuperArcher.SuperArcherSpreadShotState, bool>("drawSoundPlayed");
        private static readonly AccessTools.FieldRef<SuperArcher.SuperArcherSpreadShotState, float> FanCharge =
            AccessTools.FieldRefAccess<SuperArcher.SuperArcherSpreadShotState, float>("chargeTime");
        private const float FanSoundsAt = 0.25f; // of its charge (Update)

        // Guest: a super archer's fan of arrows sounds a quarter into its charge. The host's blow, fall or next state says whether it had. The length of the attack said it before, but
        // the game's stopwatches go on only in steps of the physics and begin up to 0.01 s behind: a quarter of the charge, 0.156 s, was over after 0.15 s (attack-meets-3 2026-12-31_19-48-17, 278.5 s).
        private static void SoundOfTheFan(EnemyNetId netId, SuperArcher.SuperArcherSpreadShotState fan, bool heard, float ranOnHost, bool byABlow)
        {
            // What comes after it can have a place of its own to tell and no word of this (a dash). Then the length says it, but not of the last frame: one that had nobody left to
            // aim at goes before it looks at that clock.
            float heardFor = ranOnHost - FanSoundsAt * FanCharge(fan);
            if (FanSounded(fan) || !heard && (byABlow || heardFor <= HostFrameSec)) return;
            FanSounded(fan) = true;
            ArcherVolley.DrawFor(netId.Entity, heardFor);
        }

        // Guest: the copy leaves its state now, and the host's had made a sound in it that the copy has not. That was looked at only when a blow or a death ended the attack. An
        // archer drew its bow 47 ms before the last wizard fell. Its copy, 73 ms behind, had nobody to aim at any more and left by itself, before the sound, and in the slow motion
        // no wait of a tenth of a second would have brought it there (memory-floors 2026-12-30_13-53-29, 55.7 s). Each of these looks whether the copy has made its sound, and
        // nothing runs between here and the next state: so it comes once. Which states can leave before they sound: coverage/leaves-first.tsv.
        private static void MakeUp(EnemyNetId netId, EnemyStateEntry end)
        {
            float ranOnHost = end.LastedMs / 1000f;
            if (MakesUp(netId.Entity.fsm!.currentState)) MakeUpBow(netId, end.HeardTheBow, end.HostSteps, ranOnHost, EnemyTrack.Interrupts(end.State));
            SoundOfTheSwing(netId, end);
            SoundsOfThePicture(netId, ranOnHost, bites: !EnemyTrack.Interrupts(end.State));
        }

        // These strike in the very call in which they end, so a copy that is put into the next state a frame too soon has lost it. A flame rogue's rush bursts at its goal; a copy that was 0.17 s
        // behind had waited as long as it may (LongestWait) and went on 6 ms before that: no explosion, no mark and no sound on that screen, and the host's hurts for 0.125 s
        // (enemies-flame+fps120 2027-01-01_10-45-50, 76.4 s). In the game only the end of the rush itself leads on to something other than a blow, so then it has burst.
        private static bool BurstsAsItEnds(IState? state) => state is FlameRogue.FlameRogueFlameRushState;

        // Apart from the marks that HasLetOff asks for (tools/PatchCheck/SettingOff.cs reads those out of this class): they say that the burst has come, not that something was let off.
        private static class RushEnd
        {
            internal static readonly AccessTools.FieldRef<FlameRogue.FlameRogueFlameRushState, bool> Burst = AccessTools.FieldRefAccess<FlameRogue.FlameRogueFlameRushState, bool>("dashComplete");
            internal static readonly AccessTools.FieldRef<Enemy.DashState, bool> Dashes = AccessTools.FieldRefAccess<Enemy.DashState, bool>("isDashing");
        }

        // Guest: the host's came to its end, and the copy has not, so it does now. ended: when this screen shows the body where it was then. pieces: of its fire that had come up. What it made has to
        // begin: it goes on in a later frame, and one that was still in its wind-up in the one after that, as its fire begins first.
        private static bool BurstFirst(EnemyNetId netId, EnemyTrack track, float? ended, byte pieces)
        {
            if (!BurstsAsItEnds(netId.Entity.fsm!.currentState) || !(netId.Entity.fsm.currentState is FlameRogue.FlameRogueFlameRushState rush)) return false;
            if (!rush.windupComplete && !netId.StateDone)
            {
                ChaosStopwatch.Stop(rush.windupStopwatchID);
                RunState(netId, fixedStep: false, justBegun: true);
                netId.AppliedFrame = Time.frameCount;
                if (rush.windupComplete) return true;
            }
            // The host's may stand there for a moment after its burst, and its fire still comes up: a copy that has burst too can lack the last of it.
            bool burst = netId.StateDone || RushEnd.Burst(rush);
            var wave = WavePieces.Of(rush);
            if (burst && (wave == null || WavePieces.Owed(wave, pieces) <= 0)) return false;
            if (ended is float then)
            {
                track.PlaceAt(then, out float x, out float y);
                var body = netId.Entity.transform;
                body.position = new Vector3(x, y, body.position.z);
            }
            if (wave != null) WavePieces.LayOwed(wave, pieces, netId.Entity.transform);
            if (burst) return false;
            RushEnd.Dashes(rush) = false;
            ChaosStopwatch.Stop(rush.exitStopwatchID);
            RunState(netId, fixedStep: false, justBegun: true);
            if (!RushEnd.Burst(rush)) return false;
            netId.AppliedFrame = Time.frameCount;
            EnemyShots.Settle();
            ThrottledLog.Info("burst-first", $"[EnemySync] {netId.Entity.name} bursts at the end of its rush, which the host's had come to");
            return true;
        }

        // Those that leave by themselves when nobody is left, before they come to their sound. The copy's own end does not count for them.
        private static bool MakesUp(IState? state) =>
            state is Archer.ArcherAttackSkillState || state is SuperArcher.SuperArcherAttackState || state is SuperArcher.SuperArcherSpreadShotState;

        private static void MakeUpBow(EnemyNetId netId, bool heard, int hostSteps, float ranOnHost, bool byABlow)
        {
            if (hostSteps > 0) ArcherVolley.SoundOfTheArrow(netId.Entity.fsm!.currentState); // the arrow of some sounds as it appears
            if (netId.Entity.fsm!.currentState is SuperArcher.SuperArcherSpreadShotState fan) SoundOfTheFan(netId, fan, heard, ranOnHost, byABlow);
            else if (heard) ArcherVolley.SoundOfTheBow(netId.Entity, ranOnHost);
        }

        // Guest: the same for a death, which waits for the copy only for a moment of real time.
        private static void MakeUp(EnemyNetId netId, EnemyDeath death)
        {
            if (netId.AppliedSeq != death.Attack || netId.Entity.fsm?.currentState == null) return;
            float ranOnHost = death.AttackMs / 1000f;
            if (MakesUp(netId.Entity.fsm.currentState)) MakeUpBow(netId, death.AttackNotes == 1 || death.AttackDone, death.AttackSteps, ranOnHost, byABlow: true);
            if (death.Sounded) SoundsOfThePicture(netId, ranOnHost, bites: false);
        }

        // Guest: only the rogue and the super rogue hide at the end of a state of their own. The other two of that kind strike in it.
        private static void HideFirst(EnemyNetId netId, EnemyStateEntry end, float ranOnHost)
        {
            if (netId.StateDone || !(netId.Entity.fsm!.currentState is Enemy.StealthState hides)
                || !(hides is Rogue.RogueStealthState || hides is SuperRogue.SuperRogueStealthState)
                || !LateAttack.HidesFirst(end.State, ranOnHost, hides.stealthEnterTime)) return;
            ChaosStopwatch.Stop(hides.stealthStopwatchID); // a clock that is gone counts as run out
            RunState(netId, fixedStep: false, justBegun: true);
        }

        private static readonly AccessTools.FieldRef<Enemy.AttackState, bool> SwingSounded = AccessTools.FieldRefAccess<Enemy.AttackState, bool>("soundPlayed");
        private static readonly AccessTools.FieldRef<Enemy, float> SwingSoundsAt = AccessTools.FieldRefAccess<Enemy, float>("attackAnimAudioPlayTime");
        private static readonly System.Reflection.MethodInfo SwingSound = AccessTools.DeclaredMethod(typeof(Enemy.AttackState), "PlayAttackAudio");
        private const float HostFrameSec = 1f / 60;

        // Guest: a blow ends the attack of an ordinary enemy, whose sound the host's had made and the copy has not. The blow says so (ChoiceOf). Until
        // now the length of the host's attack told it, and a rogue, which sounds in its first frame, was left out
        // (last-shots 2026-12-28_05-32-16, 249.3 s). That is for an attack that something else had ended before the blow.
        private static void SoundOfTheSwing(EnemyNetId netId, EnemyStateEntry end)
        {
            if (netId.Entity is MimicEnemy)
            {
                if (EnemyTrack.Interrupts(end.State) && end.Choice) MimicBite.BiteFirst(netId);
                return;
            }
            if (netId.StateDone || !(netId.Entity is Enemy enemy) || !(enemy.fsm!.currentState is Enemy.AttackState swing)
                || SwingSounded(swing) || enemy.anim == null) return;
            if (EnemyTrack.Interrupts(end.State))
            {
                if (end.Choice) LetSound(enemy, swing);
                return;
            }
            if (end.HeardTheBow)
            {
                LetSound(enemy, swing);
                return;
            }
            // No word of it, as the next state had an aim or a place to tell: its length says it.
            if (Time.frameCount <= netId.AppliedFrame + 1) return; // the picture is not on yet
            float at = SwingSoundsAt(enemy);
            // Slowed, it takes longer to come there. Whether the engine's length has that in it already is not sure, and in doubt there is no sound.
            float length = enemy.anim.GetCurrentAnimatorStateInfo(0).length / Mathf.Min(1f, enemy.anim.speed);
            if (!LateAttack.HadSounded(enemy.anim.GetAnimTime(), at, length, Time.time - netId.AppliedAt, end.LastedMs / 1000f, HostFrameSec)) return;
            LetSound(enemy, swing);
        }

        // Guest: a blow stops a picture that makes a sound by itself, a little later than the copy has come. The ball of air that the air boss holds up while he rests turns with a
        // swing: he was hit 66 ms after that sound, and on both guests, a tenth of a second behind, before it (playthrough-rush 2026-12-28_14-40-19, 317.7 s). So does the next attack:
        // a copy that comes to its rest later than usual and begins the attack in time rests for less than the 0.28 s until then (attack-meets-2 2026-12-30_17-53-30, 207.3 s).
        // The super coffin's stomp and catch, and the lightning boss's hammer, sound and show in the same way (PictureTwice.Parts). What else pictures do: tools/PatchCheck/SettingOff.cs.
        // bites: also a mimic's bite. A blow and a death say by themselves whether it had come (MimicBite).
        private static void SoundsOfThePicture(EnemyNetId netId, float ranOnHost, bool bites)
        {
            if (netId.StateDone || !(netId.Entity is Enemy enemy) || enemy.anim == null
                || Time.frameCount <= netId.AppliedFrame + 1) return; // the picture is not on yet
            float ran = Time.time - netId.AppliedAt;
            if (ranOnHost <= ran) return;
            SoundsOf(enemy.anim, enemy, ran, ranOnHost, bites);
            var beside = PictureBeside(enemy);
            if (beside == null || !beside.isActiveAndEnabled) return;
            SoundsOf(beside, enemy, ran, ranOnHost, bites: false);
            // The ball forms once and then turns, over and over: the swing is the first moment of that next picture.
            if (enemy is AirBoss && beside.GetCurrentAnimatorStateInfo(0).IsName("Form") && LengthOf(beside, out float forms) is float shown && LateAttack.HadSounded(shown, 1f, forms, ran, ranOnHost, HostFrameSec))
                LetSound(beside, enemy, "PlayAudioWithDistance", "HeavySwing");
        }

        // An enemy whose picture is in two objects: that beside its own has sounds too. PatchCheck (SettingOff.cs) fails for one that is not here.
        private static readonly AccessTools.FieldRef<AirBoss, Animator> AirBall = AccessTools.FieldRefAccess<AirBoss, Animator>("airBallAnim");
        private static readonly AccessTools.FieldRef<IceBoss, Animator> IceWheel = AccessTools.FieldRefAccess<IceBoss, Animator>("iceWheelAnim");

        private static Animator? PictureBeside(Enemy enemy) => enemy is AirBoss air ? AirBall(air) : enemy is IceBoss ice ? IceWheel(ice) : null;

        // How far its picture is, 1 = once through, and how many seconds once through takes. Null: it shows none, or stands still.
        private static float? LengthOf(Animator picture, out float length)
        {
            var clips = picture.GetCurrentAnimatorClipInfo(0);
            length = clips.Length == 0 || picture.speed <= 0f ? 0f : clips[0].clip.length / picture.speed;
            return length <= 0f ? (float?)null : picture.GetCurrentAnimatorStateInfo(0).normalizedTime;
        }

        private static void SoundsOf(Animator picture, Enemy enemy, float ran, float ranOnHost, bool bites)
        {
            if (!(LengthOf(picture, out float length) is float shown)) return;
            var clip = picture.GetCurrentAnimatorClipInfo(0)[0].clip;
            foreach (var sound in clip.events)
                if ((PictureTwice.IsOne(sound.functionName) || bites && sound.functionName == PictureTwice.Bite)
                    && LateAttack.HadSounded(shown, sound.time / clip.length, length, ran, ranOnHost, HostFrameSec)) LetSound(picture, enemy, sound.functionName, sound.stringParameter);
        }

        private static void LetSound(Animator picture, Enemy enemy, string what, string sound)
        {
            if (!(IdOf(enemy.fsm) is EnemyNetId copy)) return;
            PictureTwice.Make(copy, what, sound, () => picture.SendMessage(what, sound, SendMessageOptions.DontRequireReceiver)); // as the engine does
            ThrottledLog.Info("picture-sound", $"[EnemySync] A sound of the picture of {enemy.name} that was cut short comes with its end");
        }

        /// <summary>
        /// Guest: the picture of an enemy's attack makes a sound. The copy shows every attack for a frame at least, and the host's enemy had died before
        /// the first frame of its picture: nobody heard that sound there (last-shots 2026-12-28_05-32-16, 361.9 s, a lancer). The death says whether it had come: by the
        /// length of the attack it could not be told, one killed after 15 ms had made it (ground-aims 2026-12-28_08-10-22, 88.6 s).
        /// </summary>
        internal static bool DiedBeforeItsPicture(EnemyNetId netId) =>
            _dying.TryGetValue(netId.Id, out var one) && one.Death.Attack is byte attack && netId.AppliedSeq == attack
            && Time.frameCount <= netId.AppliedFrame + 1 && !one.Death.Sounded;

        // Guest: the same for a death. Its news does not say how long the attack had lasted, but whether its sound had come (CameOff).
        private static void LastSwingSounds(EnemyNetId netId)
        {
            if (netId.Entity is MimicEnemy) MimicBite.BiteFirst(netId);
            else if (!netId.StateDone && netId.Entity is Enemy enemy && enemy.anim != null && enemy.fsm!.currentState is Enemy.AttackState swing && !SwingSounded(swing))
                LetSound(enemy, swing);
        }

        private static void LetSound(Enemy enemy, Enemy.AttackState swing)
        {
            float at = SwingSoundsAt(enemy);
            // The game's own, which looks at the picture first.
            SwingSoundsAt(enemy) = 0f;
            try { SwingSound.Invoke(swing, null); }
            finally { SwingSoundsAt(enemy) = at; }
            ThrottledLog.Info("swing-sound", $"[EnemySync] The sound of an attack of {enemy.name} that a blow or a death ended comes with it");
        }

        /// <summary>Guest: the newest place of the host's enemy that is known.</summary>
        internal static Vector2? ToldPlace(EnemyNetId copy) =>
            copy.HostDiedAt ?? (_tracks.TryGetValue(copy.Id, out var track) ? new Vector2(track.Entry.X, track.Entry.Y) : (Vector2?)null);

        // Guest: the running state is over as far as it can tell; the next one is the host's to choose.
        internal static void EndState(EnemyNetId puppet)
        {
            // A zone enemy walks to a place that each screen rolls for itself. Where that was close by, the copy was there before its first
            // update and walked on with the host's without the wind around it (last-shots 2026-12-28_03-28-14, 90.9 s).
            if (ReferenceEquals(puppet, _running) && !KeepsRunning(puppet.Entity, puppet.Entity.fsm.currentState)
                && !(puppet.Entity.fsm.currentState is ZoneEnemy.ZoneRepositionState)) puppet.StateDone = true;
        }

        // States that go on after asking for a change: those that turn the running animation, and
        // those that only animate and clean up. A boss's exit removes the boss, which its room
        // waits for.
        private static bool KeepsRunning(Entity entity, IState state) => OnlyWalks(state) || RunsAlways(entity, state.name);

        internal static bool OnlyWalks(IState state) =>
            state is Enemy.ChaseState || state is Enemy.GoBackState || state is Enemy.SurroundState
            || state is BasicMinion.FollowParentState || state is BasicMinion.MoveToEnemyState || state is ChargeFamiliar.FollowState;

        internal static bool RunsAlways(Entity entity, string state) =>
            state == DeadStateName || (entity is Boss && (state == "Intro" || state == OutroStateName));

        // The game ignores a change to the current state, with these exceptions.
        private static bool Enters(FSM fsm, string target, bool allowSelf) =>
            fsm.HasState(target)
            && (fsm.currentState == null || allowSelf || fsm.currentStateName != target
                || target.Contains("Hurt") || target.Contains("Frozen"));

        // -- Host -----------------------------------------------------------------------------

        // Pump stage: deaths and snapshots at 20 Hz. Nothing is sent while a level loads: the
        // enemies of the old one disappear then, which is not a death.
        internal static float SinceSend => Time.unscaledTime - _lastSend; // for last-shots
        // Likewise: a message went out in the frame before. Scenarios run before the stream, so for them it is always a frame old at least.
        internal static bool JustSent => EnemyTrack.LeavesAFrame(SinceSend, Time.unscaledDeltaTime);
        // Host, in every frame: which of them has let something off that moves it (OwnKicks).
        internal static void TellLetOff()
        {
            if (!NetManager.IsHost || !NetManager.IsConnected || LoadingScreen.loading) return;
            foreach (var netId in _byId.Values)
            {
                if (netId == null || netId.Entity == null) continue;
                Vector2 at = netId.Entity.transform.position;
                if (!netId.LetsOff.Look(OwnKicks.NextOf(netId.Entity), netId.StateSeq, at.x, at.y, out var word)) continue;
                TellLetOff(netId, word);
            }
        }

        private static void TellLetOff(EnemyNetId netId, LetOff word, bool isStop = false)
        {
            if (!NetManager.IsConnected) return;
            word.Enemy = (ushort)netId.Id;
            word.At = unchecked((ushort)(long)(Time.unscaledTime * 1000.0)); // as HostTick says it
            HostTell(MsgType.LetOff, word.Write());
            if (isStop) netId.Stopped.Told(word, Time.unscaledTime);
        }

        // These divide the way from where they stand by their speed as they begin, and that is how long they dash. The copy had been drawn on its way already, 0.3 units: the wind
        // rogue dashed 1.57 s in place of 1.58, and its burst and dust came beside the host's (own-kicks 2026-12-29_17-11-39, 21.6 s).
        // The last boss's dash has its portal, its burst and its gust there, and in his last form goes 6 units from there: after his eraser, whose recoil he still glides with, and after another
        // dash the copy stood 0.6 to 1.2 units on its way already (playthrough-air 2026-12-29_21-23-36).
        private static bool ReckonsFromHere(IState state) => state is Enemy.DashState || state is Enemy.DiagonalDashState || state is FinalBoss.FinalBossDashState
            || ShowsInItsFirstStep(state); // these ask in their first step how far their target is: TakesAStep

        // Any other state too, whatever it is called, that begins while the body is on a fast way: a blow or a death shows at once, and the body is drawn a message or more behind. The
        // last boss, hit in his dash, stopped 1.7 units before the place of the host's and came after (playthrough-rush 2026-12-29_02-10-51, 456.2 s: 6 of 66 such blows over half a unit).
        // One that is put elsewhere has its place in the stream. A blow stops no leap: the host's body flies on to its goal, and the copy, put at the place of the blow, jumped there by up to
        // 3.6 units in one picture and stood until the stream had come as far (leap-strike 2026-12-30_07-18-28, ten lancers of ten). It flies on too, and what lands does so at the host's
        // place (LeapStrike). Nor does it stop a body that an earlier blow still throws: every tenth second blow meets one that goes 14 units a second, and the copy jumped, stood for
        // three pictures and hurried after it.
        private static bool BeginsOnTheWay(EnemyNetId netId, IState? next)
        {
            Vector2 at = netId.Entity.transform.position;
            float far = next?.name == DeadStateName && netId.Entity is BasicMinion ? SentPlaces.FarForABurst : SentPlaces.Far;
            return next != null && !Teleports(next) && netId.SentAt.IsOnTheWay(at.x, at.y, far) && !StrikeHold.FliesOn(netId.Entity.fsm.currentStateName, next.name, LeapStrike.IsInTheAir(netId.Entity));
        }

        internal static void HearLetOff(byte[] data)
        {
            if (NetManager.IsHost) return;
            var word = LetOff.Read(data);
            if (!Hears(word)) _ofNewOnes.Add(word);
        }

        private static readonly List<LetOff> _ofNewOnes = new List<LetOff>(); // guest: words about an enemy whose spawn came in the same frame and is shown after them

        private static bool Hears(LetOff word)
        {
            if (!_byId.TryGetValue(word.Enemy, out var netId) || netId == null) return false;
            netId.Strike.Hear(word);
            return true;
        }

        private static void TellTheNewOnes()
        {
            if (_ofNewOnes.Count == 0) return;
            foreach (var word in _ofNewOnes) Hears(word);
            _ofNewOnes.Clear();
        }

        internal static void HostTick()
        {
            if (!NetManager.IsHost || LoadingScreen.loading
                || !EnemyTrack.IsDue(SinceSend, Time.unscaledDeltaTime)) return;
            _lastSend = Time.unscaledTime;

            EnemyShots.Settle();
            HostCollectDeaths();
            foreach (var death in _deaths)
                HostTell(MsgType.EnemyDied, death.Write());

            _entries.Clear();
            _helpers.Clear();
            _calm.Clear();
            foreach (var netId in _byId.Values)
            {
                var told = Describe(netId);
                (WizardHelpers.IsOne(netId.Entity) ? _helpers : _entries).Add(told);
                netId.SentAt.Told(told.X, told.Y);
                netId.Span.Told();
                if (WizardHelpers.IsCalm(netId.Entity)) _calm.Add(netId.Id);
            }
            _entries.AddRange(_helpers); // the enemies come first, so that no helper makes one of them wait or get lost with it
            int all = _entries.Count;
            _tick++;
            _stream.KeepDue(_tick, _entries, _calm);
            foreach (var netId in _byId.Values)
            {
                if (netId.Ended == null) continue;
                var ended = netId.Ended.Due(Time.unscaledTime);
                if (ended.Count > 0) EnemyStream.AddMissed(_entries, ended);
            }
            ushort sentAt = unchecked((ushort)(long)(Time.unscaledTime * 1000.0));
            if (_roll.Speaks(all) && _entries.Count == 0)
            {
                byte[] nobody = EnemyWire.WithTime(EnemyWire.WriteNobody(_tick), sentAt);
                NetManager.SendMsg(MsgType.EnemyState, nobody);
                _bytesSent += nobody.Length;
            }
            foreach (byte[] state in EnemyWire.WriteState(_tick, _entries, NetManager.UnreliableRoom - EnemyWire.TimeSize))
            {
                byte[] message = EnemyWire.WithTime(state, sentAt);
                NetManager.SendMsg(MsgType.EnemyState, message);
                _bytesSent += message.Length;
            }
            if (MaybeDiag("host streaming", all, $", {_bytesSent} bytes since the last report")) _bytesSent = 0;
        }

        // A short stun does not end a longer one: as the game enters the state again, it takes what is left of the first. A
        // guest that heard only of the second blow of a frame had the short one, and no stars over the enemy.
        // Not the enemy's own number: the next blow writes that before its state begins. One that killed in the next frame gave the blow before it stars
        // on both guests that the host's never had (playthrough-loop 2026-12-28_09-57-30, 260.4 s).
        private static void KeepLongerStun(EnemyNetId netId)
        {
            var state = netId.Entity.fsm?.currentState;
            if (netId.GoalNumber == StunNumber && state is Entity.HurtState hurt && HasStunLength(state))
                netId.Goal.x = StunShows.Said(StunOf(hurt), HasStars(netId.Entity, hurt));
            else BossStars.Tell(netId, state);
        }

        private static readonly AccessTools.FieldRef<Entity.HurtState, float> StunOf = AccessTools.FieldRefAccess<Entity.HurtState, float>("prevHitStunDuration");
        internal static readonly AccessTools.FieldRef<Entity.HurtState, StunEffect> StarsOf = AccessTools.FieldRefAccess<Entity.HurtState, StunEffect>("stunEffect");

        private static readonly AccessTools.FieldRef<StunEffect, bool> StarsTurn = AccessTools.FieldRefAccess<StunEffect, bool>("playing");
        private static readonly AccessTools.FieldRef<StunEffect, FollowTransform> StarsFollow = AccessTools.FieldRefAccess<StunEffect, FollowTransform>("followTransform");

        /// <summary>
        /// The stars of a stun go by themselves when their time is over, and the state keeps them. A rogue was hit in the very moment in which the host's went. The host
        /// still said that it had some, and on one guest, where they had 12 ms left, the blow gave them the time of the new stun, blow after blow: they turned
        /// for 0.7 s longer, until it died (playthrough 2026-12-28_18-04-39, 806.2 s).
        /// </summary>
        internal static bool HasStars(Entity enemy, Entity.HurtState hurt) => StarsOf(hurt) is StunEffect stars && stars != null && stars.gameObject.activeSelf
            && StarsTurn(stars) && StarsFollow(stars) != null && StarsFollow(stars).followTransform == enemy.transform;

        /// <summary>Guest: these are the stars of an enemy whose stuns come from the host with their length, and it is still stunned.</summary>
        internal static bool StunIsTheHosts(Entity enemy, StunEffect stars) => enemy.fsm?.currentState is Entity.HurtState hurt && HasStunLength(hurt)
            && ReferenceEquals(StarsOf(hurt), stars) && IdOf(enemy.fsm) != null;

        private static void PrepareStun(Entity enemy, Entity.HurtState hurt, float said)
        {
            enemy.hitStunDurationModifier = StunShows.LengthOf(said);
            StunOf(hurt) = 0f; // what is left of the blow before it is in the host's number already
            EnemyRecovers.WithoutStars = StunShows.HasStars(said) ? null : enemy;
            if (StunShows.HasStars(said) || StarsOf(hurt) == null) return;
            if (HasStars(enemy, hurt)) StarsOf(hurt).Stop(false); // else they may turn over somebody else by now
            StarsOf(hurt) = null!;
        }

        // Two blows in one frame: the first stunned a sleeping mage for long, with stars, and the game took off from that how far its picture was, which was that of its
        // sleep. The stars stayed on the host. A guest heard of the short stun alone, which has none (playthrough 2026-12-28_14-43-34, 201.0 s, both guests).
        internal static readonly AccessTools.FieldRef<Entity.HurtState, float> LengthOfStun = AccessTools.FieldRefAccess<Entity.HurtState, float>("hurtAnimDuration");

        // Those that did not appear (EnemyRecovers) go back to the pool, or they would be taken for the enemy's.
        private static void StunHasBegun(Entity enemy)
        {
            if (EnemyRecovers.WithoutStars == null) return;
            EnemyRecovers.WithoutStars = null;
            if (enemy.fsm.currentState is Entity.HurtState hurt && (HasStunLength(hurt) || BossStars.Has(hurt)) && StarsOf(hurt) is StunEffect unseen && unseen != null && !HasStars(enemy, hurt))
            {
                unseen.gameObject.SetActive(false);
                StarsOf(hurt) = null!;
            }
        }

        private static void ShowStars(Entity enemy, Entity.HurtState hurt, float said)
        {
            if (enemy.fsm.currentState != hurt) return;
            // The game gives an effect that has ended only a new time, and shows none even of a long stun. The copy, which has forgotten it, began new ones.
            if (!StunShows.HasStars(said) && HasStars(enemy, hurt)) StarsOf(hurt).Stop(false);
            if (!StunShows.LacksStars(said, HasStars(enemy, hurt))) return;
            float length = LengthOfStun(hurt);
            var stars = StarsOf(hurt) = PoolManager.GetPoolItem<StunEffect>();
            stars.duration = length;
            stars.Play(-1, enemy.transform, 2.5f * Vector3.up);
            stars.Readjust(length, -1); // as many as the host's has left
        }

        // ends: the state is over now. However long it was, a guest has to know when it began and where a dash went.
        private static EnemyStateEntry Describe(EnemyNetId netId, bool ends = false)
        {
            KeepLongerStun(netId);
            var e = netId.Entity;
            Vector2 pos = e.transform.position;
            if (netId.PutAhead.IsAhead(netId.StateSeq, Time.time, out float beforeX, out float beforeY)) pos = new Vector2(beforeX, beforeY);
            if (netId.AtHome.IsToCome(Time.fixedTime, out float homeX, out float homeY)) pos = new Vector2(homeX, homeY);
            byte age = (byte)Mathf.Clamp((Time.unscaledTime - netId.StateSinceReal) * 1000f, 0f, ends ? EnemyWire.OldState - 1 : EnemyWire.OldState);
            bool hasGoal = netId.GoalNumber > 0 || age != EnemyWire.OldState && e.fsm != null && e.fsm.currentState is Enemy.DashState;
            byte target = EnemyTarget.Name(e, out ushort targetId, out var targetAt);
            return new EnemyStateEntry
            {
                Id = (ushort)netId.Id,
                X = pos.x,
                Y = pos.y,
                Facing = (byte)e.facingDirection,
                Hp = e.health != null ? e.health.CurrentHealthValue : 0,
                MaxHp = e.health != null ? (int)e.health.healthStat.ModifiedValue : 0,
                Shield = e.health != null ? e.health.CurrentShieldValue : 0,
                MaxShield = e.health != null && (int)e.health.shieldStat.ModifiedValue != EnemyWire.UsualMaxShield ? (int)e.health.shieldStat.ModifiedValue : 0,
                StateSeq = netId.StateSeq,
                LastedMs = InMs(netId.Span.Before),
                Shots = netId.Shots.Before,
                Pieces = netId.Pieces,
                AgeMs = age,
                Ultimate = e.fsm != null && e.fsm.currentState is Boss.BossUltimateState attack && attack.isUltimate || e is FrostKnight knight && KnightBarrier.Has(knight)
                    || e is Seeker hunter && SeekerSync.Hurries(hunter),
                ArmorOff = EnemyArmor.IsOff(e),
                Choice = netId.Choice,
                Target = target,
                TargetId = targetId,
                TargetX = targetAt.x,
                TargetY = targetAt.y,
                State = e.fsm != null ? e.fsm.currentStateName : string.Empty,
                HasGoal = hasGoal,
                GoalX = hasGoal ? netId.Goal.x : 0f,
                GoalY = hasGoal ? netId.Goal.y : 0f,
                GoalNumber = netId.GoalNumber,
                GoalHeading = netId.GoalHeading
            };
        }

        private static void HostCollectDeaths()
        {
            _deaths.Clear();
            foreach (var kv in _byId)
                if (IsDead(kv.Value)) _deaths.Add(DeathOf(kv.Key, kv.Value));
            foreach (var death in _deaths)
            {
                int id = death.Id;
                if (!death.Vanished && _byId[id] is EnemyNetId dead && dead != null) FallenBodies.Watch(id, dead.Entity);
                _byId.Remove(id);
                if (id < DynamicBase) _deadStatic.Add(id);
                else if (_placed.ContainsKey(id)) _deadPlaced.Add(id);
            }
        }

        private static EnemyDeath DeathOf(int id, EnemyNetId netId)
        {
            var death = new EnemyDeath
            {
                Id = (ushort)id, Killed = HasNoHealth(netId), Vanished = HasVanished(netId),
                Struck = netId is EnemyNetId its && its.Struck, LetOff = HadComeOff(netId)
            };
            // A minion takes its object away in the frame after its death, mostly before this. What this component noted is still there: without it a guest did
            // not learn that the minion had not landed yet, and its copy's blast stayed (attack-meets 2026-12-28_03-37-30, 301.0 s).
            bool there = netId != null, known = there || netId is EnemyNetId left && left.Died;
            if (known)
            {
                // "Dead" is a state of its own. A shot of its last frame is counted to that one.
                death.LastState = (byte)(netId!.StateSeq - (netId.Died ? 1 : 0));
                death.Shots = WireFit.Byte("shots before a death", netId.Shots.Now + (netId.Died ? netId.Shots.Before : 0));
                death.Pieces = netId.Entity is ThunderArcher archer && archer.health != null ? AnchorBeats.Made(archer.health) : netId.Pieces;
            }
            if (known && !death.Vanished)
            {
                Vector2 pos = there ? (Vector2)netId!.Entity.transform.position : netId!.DiedAt;
                death.Before = netId.Ended?.LastBeforeDeath(Time.unscaledTime);
                death.Placed = true;
                death.X = pos.x;
                death.Y = pos.y;
                if (there && netId!.Entity.rigidbody2D is Rigidbody2D body && body != null)
                {
                    death.SpeedX = body.velocity.x;
                    death.SpeedY = body.velocity.y;
                }
            }
            if (netId is EnemyNetId gone && gone.Struck && gone.GoalNumber == EnemyStateEntry.TouchGoal) // also if its object is destroyed by now
            {
                death.Placed = true;
                death.X = gone.Goal.x;
                death.Y = gone.Goal.y;
                death.Heading = gone.GoalHeading;
            }
            if (known && netId!.Died && netId.StateSince - netId.AttackEnd <= LateAttack.ShownWithinSec)
            {
                death.Attack = netId.AttackSeq;
                death.Sounded = netId.SoundedSeq == netId.AttackSeq;
                death.AttackMs = WireFit.Ms("attack before a death", netId.AttackSec);
                death.AttackSteps = netId.AttackSteps;
                death.AttackNotes = netId.AttackNotes;
                death.AttackDone = netId.AttackDone;
            }
            death.ArmorFell = known && netId!.Died && Time.unscaledTime - netId.ArmorFellAt < ArmorWatch.UntoldSec;
            death.Summoned = netId?.Entity is Enemy brought && !death.Vanished && (brought.summoned || brought.parentSummoner != null);
            // Where the game looks when the enemy enters "Dead" (Enemy.EnemyDeadState): a pit, a burn or a minion counts
            // for the wizard whose blow it was, a trap or another enemy for nobody. Nothing hits a dead enemy.
            if (death.Vanished || !(netId!.Entity is Enemy enemy) || !(enemy.health?.lastAttack is AttackInfo blow)) return death;
            death.Element = (byte)blow.elementType;
            // One who has left does not count, nor does somebody new in that slot.
            if (blow.entity is Player killer && killer == GameController.playerScripts[killer.playerID])
            {
                death.Killer = (byte)killer.playerID;
                death.Arcana = blow.skillID;
            }
            return death;
        }

        // The final boss also enters "Dead" between two of its forms.
        private static bool IsDead(EnemyNetId netId)
        {
            if (netId == null) return true;
            var e = netId.Entity;
            if (e.fsm == null || e.fsm.currentStateName != DeadStateName) return false;
            var final = e as FinalBoss;
            return final == null
                || !(final.chaosMode || (final.superModeAvailable && !final.superMode));
        }

        private static bool HadComeOff(EnemyNetId netId) => netId is EnemyNetId its && its.Died && its.Choice;

        private static bool HasVanished(EnemyNetId netId) => !(netId is EnemyNetId its) || netId == null && !its.Died;

        // Also of one whose object is gone: these are plain numbers.
        private static bool HasNoHealth(EnemyNetId netId) =>
            netId is EnemyNetId its && (netId != null || its.Died) && its.Entity is Entity body && body.health is Health health && health.CurrentHealthValue <= 0;

        private static int HostAllocId()
        {
            for (int tries = DynamicBase; tries < IdLimit; tries++)
            {
                int id = _nextId++;
                if (_nextId >= IdLimit) _nextId = DynamicBase;
                if (!_byId.ContainsKey(id) && !_placed.ContainsKey(id)) return id;
            }
            throw new InvalidOperationException("no free enemy id");
        }

        // The ids of generated enemies start at 0 on every floor, and what a guest still has queued
        // when it changes floor may be from either. An empty message says that
        // everything before it was about the floor before.
        private static void HostMarkNewFloor()
        {
            NetManager.SendMsg(MsgType.EnemySpawn, new byte[0]);
            NetManager.SendMsg(MsgType.EntitySpawn, new byte[0]);
            NetManager.SendMsg(MsgType.EnemyDied, new byte[0]);
        }

        // A minion a summoner just created.
        internal static EnemyNetId HostAddMinion(Entity minion) => Bind(minion, HostAllocId());

        // An enemy the game spawned during play: gives it an id and returns the message that
        // makes the guests spawn it too.
        public static byte[]? HostBuildDynamicSpawn(Enemy enemy, Transform parentTrans, bool card)
        {
            if (enemy == null) return null;
            return HostAdd(enemy, KeyOf(enemy), enemy.transform.position, SpawnSync.EncodeParent(parentTrans), card);
        }

        // A part of an enemy that split. Who joins later is told of it like of any other.
        internal static byte[] HostBuildPartSpawn(Enemy enemy, Vector2 lands, EnemyWire.Throw how, ParentRef part, Transform parentTrans)
        {
            byte[] message = HostAdd(enemy, KeyOf(enemy), lands, part, card: false, how);
            enemy.GetComponent<EnemyNetId>().Parent = SpawnSync.EncodeParent(parentTrans);
            return message;
        }

        // An enemy that every instance creates by itself (a boss, or part of a scene).
        internal static void HostAnnouncePlaced(Enemy enemy, string key, Vector2 startedAt)
        {
            byte[] message = HostAdd(enemy, key, startedAt, SceneEnemySync.PlacedParent, card: false);
            var netId = enemy.GetComponent<EnemyNetId>();
            _placed[netId.Id] = message;
            // With its state: the last boss's room lets him go within a frame, and his copies stood there with their arms crossed until
            // the stream told of him, up to 61 ms. Not for who joins: that news would be old by the time the level is there.
            if (enemy.fsm != null && enemy.fsm.currentState != null)
            {
                message = EnemyWire.WithState(message, _tick, Describe(netId));
                netId.Span.Announced(Time.time, Time.frameCount);
            }
            HostTell(MsgType.EnemySpawn, message);
        }

        // One of those that has left before it could be announced.
        internal static void HostAnnounceGone(string key, Vector2 startedAt)
        {
            int id = HostSayItWasThere(key, startedAt);
            HostSayItIsGone(id);
            Plugin.Log.LogInfo($"[EnemySync] id {id} = {key} was gone before the level began");
        }

        // The two messages can reach a guest in two frames. In between it has the enemy.
        internal static int HostSayItWasThere(string key, Vector2 startedAt)
        {
            int id = HostAllocId();
            byte[] message = EnemyWire.WriteSpawn(id, key, startedAt.x, startedAt.y, SceneEnemySync.PlacedParent, card: false);
            _placed[id] = message;
            _deadPlaced.Add(id);
            HostTell(MsgType.EnemySpawn, message);
            return id;
        }

        internal static void HostSayItIsGone(int id) =>
            HostTell(MsgType.EnemyDied, new EnemyDeath { Id = (ushort)id, Vanished = true }.Write());

#if DEBUG
        /// <summary>Host: those of the scene that died or had left before they were announced.</summary>
        internal static List<int> GoneOfTheScene => new List<int>(_deadPlaced);

        /// <summary>Host, for enemy-gone: an enemy goes and no guest is told.</summary>
        internal static void LoseWithoutAWord(Enemy enemy)
        {
            _byId.Remove(enemy.GetComponent<EnemyNetId>().Id);
            UnityEngine.Object.Destroy(enemy.gameObject);
        }

        /// <summary>Guest: how many the last net has caught.</summary>
        internal static int TakenAway;
#endif

        private static byte[] HostAdd(Enemy enemy, string key, Vector2 pos, ParentRef parent, bool card, EnemyWire.Throw how = default)
        {
            int id = HostAllocId();
            AssignNetId(enemy, id);
            var netId = enemy.GetComponent<EnemyNetId>();
            netId.Key = key;
            netId.Parent = parent;
            netId.CalledOrb = enemy is OrbFamiliar && SummonerOrbs.Calls || enemy is LaserOrb && LaserOrbs.CallsSlow;
            return EnemyWire.WriteSpawn(id, key, pos.x, pos.y, parent, card, how, netId.CalledOrb);
        }

        /// <summary>Host: a spawn with the health that this enemy has now.</summary>
        internal static byte[] WithHealthOf(Entity entity, byte[] spawn)
        {
            if (entity == null || entity.health == null) return spawn;
            int max = (int)entity.health.healthStat.ModifiedValue;
            return max > 0 ? EnemyWire.WithHealth(spawn, max, Mathf.Max(0, entity.health.CurrentHealthValue)) : spawn;
        }

        // A guest that joined: the enemies its generated floor does not contain.
        public static void SendLiveDynamicTo(int slot)
        {
            foreach (byte[] message in _placed.Values)
                NetManager.SendToSlot(slot, MsgType.EnemySpawn, message);
            foreach (int id in _deadPlaced)
                NetManager.SendToSlot(slot, MsgType.EnemyDied, new EnemyDeath { Id = (ushort)id }.Write());

            int spawned = 0;
            foreach (var kv in _byId)
            {
                if (kv.Key < DynamicBase || _placed.ContainsKey(kv.Key) || IsDead(kv.Value)) continue;
                var netId = kv.Value;
                if (!(netId.Entity is Enemy)) continue;
                var pos = netId.transform.position;
                NetManager.SendToSlot(slot, MsgType.EnemySpawn, WithHealthOf(netId.Entity,
                    EnemyWire.WriteSpawn(kv.Key, netId.Key, pos.x, pos.y, netId.Parent, card: false, called: netId.CalledOrb)));
                spawned++;
            }
            // An enemy's seekers live for two seconds only.
            foreach (var netId in _byId.Values)
                if (netId != null && netId.MinionSpawn != null && (!(netId.Entity is Seeker) || WizardHelpers.IsOne(netId.Entity)) && !IsDead(netId))
                {
                    NetManager.SendToSlot(slot, MsgType.EntitySpawn, netId.MinionSpawn);
                    spawned++;
                }
            Plugin.Log.LogInfo($"[EnemySync] Enemies -> slot {slot}: {spawned} spawned, " +
                               $"{_placed.Count} placed ({_deadPlaced.Count} dead)");
        }

        // -- Guest ----------------------------------------------------------------------------

        // While held, spawns and deaths wait in their queues for the level they belong to.
        // The release applies them at once, without death animations.
        public static void HoldUntilLevelReady(bool hold)
        {
            bool release = _held && !hold;
            _held = hold;
            if (release && IsGuest) ClientApplyEvents(quiet: true); // no session: queues are empty
        }

        // Pump stage: spawns first (so ids exist), then deaths, then snapshots.
        internal static void ClientTick()
        {
            if (_holds.Report(Time.unscaledTime) is string held) Plugin.Log.LogInfo($"[EnemySync] {held}");
            if (!IsGuest) return;
            AttackBeats.News.Read(Time.realtimeSinceStartup);
            while (NetManager.TryDequeueSurvivalCleared(out int clearedRoom))
            {
                if (clearedRoom == NetManager.NewFloor) SurvivalRoomSync.GuestLeaveFloor();
                else SurvivalRoomSync.ClientMarkCleared(clearedRoom);
            }

            // A pending relay means that what arrives now may belong to the next level.
            if (_held || NetManager.PendingSceneName != null)
            {
                while (NetManager.DequeueEnemyState() != null) { }
                return;
            }
            ClientApplyEvents(quiet: false);
            EndTheUnborn();
            EndTheDying();
#if DEBUG
            if (Time.unscaledTime >= _wordsFrom)
#endif
            Pump.Drain("enemy state", NetManager.DequeueEnemyState, ClientReceive);
            NetManager.DeliverAhead(); // again: more can have come since the deaths were taken
            TellTheNewOnes();
            ClientInterpolate();
            GlideTheDead();
        }

#if DEBUG
        /// <summary>For the test: after the number of the next blow this guest hears nothing of the stream for so long, as after a lost message. 0: no.</summary>
        internal static float WordLate;
        private static float _wordsFrom;

        internal static void WordIsLate()
        {
            if (WordLate > 0f) _wordsFrom = Time.unscaledTime + WordLate;
            WordLate = 0f;
        }

        /// <summary>For the test: this guest hears of each death so much later, as after a lost packet.</summary>
        internal static float DeathLate;
        private static readonly List<KeyValuePair<float, byte[]>> _lateDeaths = new List<KeyValuePair<float, byte[]>>();

        internal static bool HoldsADeath => _lateDeaths.Count > 0;

        /// <summary>For the test: an enemy that is dead on the host goes on here until this is over, as one that finishes its attack does for a moment.</summary>
        internal static bool TheDeadGoOn;

        private static void HoldDeaths()
        {
            foreach (var data in _deathNews) _lateDeaths.Add(new KeyValuePair<float, byte[]>(Time.unscaledTime + DeathLate, data));
            _deathNews.Clear();
            while (_lateDeaths.Count > 0 && Time.unscaledTime >= _lateDeaths[0].Key)
            {
                _deathNews.Add(_lateDeaths[0].Value);
                _lateDeaths.RemoveAt(0);
            }
        }
#endif

        private static void ClientApplyEvents(bool quiet)
        {
            NetManager.TakeEnemyNews(_spawns, _minionSpawns, _deathNews);
            NetManager.DeliverAhead();
#if DEBUG
            if (DeathLate > 0f || _lateDeaths.Count > 0) HoldDeaths();
#endif
            if (_spawns.Count + _minionSpawns.Count + _deathNews.Count > 0) ApplyNews(quiet);
        }

        // Apart: a method with lambdas makes garbage as soon as it is entered, and the one above runs in every frame.
        private static void ApplyNews(bool quiet)
        {
            ApplyAll("enemy spawn", _spawns, data =>
            {
                if (quiet || !WaitsForItsWhole(data)) ClientApplySpawn(data, quiet);
            });
            ApplyAll("minion spawn", _minionSpawns, EntitySpawnSync.ClientSpawn); // may refer to one of those
            ApplyAll("enemy death", _deathNews, data => ClientKill(EnemyDeath.Read(data), quiet));
        }

        // The host's blob is gone as its parts come. The copy may finish its attack first (AttackComesFirst), and its parts jumped out of a blob that stood there for up to
        // 0.16 s more (enemies-super-2 2026-12-29_16-59-54, 52.8 s: every puff seen twice). So they wait for it.
        private static readonly HeldParts _parts = new HeldParts();

        private static bool WaitsForItsWhole(byte[] data)
        {
            EnemyWire.ReadSpawn(data, out int id, out _, out _, out _, out ParentRef parent, out _, out _);
            if (!BlobSplitSync.IsPart(parent) || EntityOf(parent.Index) == null && !_parts.Holds(parent.Index)) return false;
            _parts.Hold(parent.Index, id, data, Time.unscaledTime);
            return true;
        }

        private static void ShowParts(List<byte[]> parts)
        {
            foreach (var data in parts)
            {
                try { ClientApplySpawn(data, quiet: false); }
                catch (Exception e) { Pump.Fault("enemy spawn", e); }
            }
        }

        private static void ApplyAll(string name, List<byte[]> messages, Action<byte[]> apply)
        {
            int i = 0;
            Pump.Drain(name, () => i < messages.Count ? messages[i++] : null, apply);
        }

        // quiet: the news has waited for the level, so what it says of the state is old.
        private static void ClientApplySpawn(byte[] data, bool quiet)
        {
            EnemyWire.ReadSpawn(data, out int id, out string key, out float x, out float y,
                                out ParentRef parent, out bool card, out var thrown, out var state, out ushort tick, out bool called, out int maxHp, out int hp);
            if (_byId.ContainsKey(id)) return; // already spawned (dup delivery)
            if (parent.Kind == SceneEnemySync.PlacedParent.Kind)
            {
                if (!quiet && state is EnemyStateEntry entry && EnemyTrack.Begin(_tracks, tick, entry, Time.unscaledTime)) _left.Heard(id);
                SceneEnemySync.GuestExpect(id, key, new Vector2(x, y));
                return;
            }

            // The key is what the host spawned; this relic would pick another element here.
            bool randomElements = EnemyDecorator.useRandomElementalEnemies;
            EnemyDecorator.useRandomElementalEnemies = false;
            try
            {
                var enemy = BlobSplitSync.IsPart(parent) ? BlobSplitSync.GuestSplit(parent, new Vector2(x, y), thrown) : null;
                if (enemy == null) enemy = Enemy.Spawn(key, new Vector3(x, y, 0f), SpawnSync.DecodeParent(parent),
                    dropLoot: true, alerted: false, spawnCard: card);
                if (enemy == null)
                {
                    Plugin.Log.LogWarning($"[EnemySync] guest spawn of '{key}' (id {id}) returned null");
                    return;
                }
                enemy.name += Globals.generatedPostfix;
                if (BlobSplitSync.IsPart(parent)) BlobSplitSync.LookNoFurther(enemy);
                if (enemy is OrbMetalFamiliar orb) MetalOrbs.Arm(orb);
                else if (called && enemy is OrbFamiliar summoned) SummonerOrbs.Arm(summoned);
                else if (called && enemy is LaserOrb laser) LaserOrbs.Arm(laser);
                AssignNetId(enemy, id);
                if (called) enemy.GetComponent<EnemyNetId>().CalledOrb = true;
                if (maxHp > 0)
                {
                    var its = enemy.GetComponent<EnemyNetId>();
                    its.HostMaxHp = maxHp;
                    its.HostHp = hp;
                    KeepHostsHealth(enemy); // and again as it starts, see there
                }
                if (card) CardOpening.Brought(enemy.GetComponent<EnemyNetId>());
            }
            finally { EnemyDecorator.useRandomElementalEnemies = randomElements; }
        }

        private static void ClientReceive(byte[] data)
        {
            ushort tick = EnemyWire.ReadState(data, _entries, out ushort sentAt);
            bool look = _left.Message(tick);
            float late = _clock.HearIn(sentAt, Time.unscaledTime, Time.realtimeSinceStartup);
            for (int i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                float now = EnemyTrack.EndOf(_entries, i, Time.unscaledTime);
                if (!_tracks.TryGetValue(entry.Id, out var track)) _tracks[entry.Id] = new EnemyTrack(tick, entry, now);
                else if (!track.Knows(_entries, i)) track.Receive(tick, entry, now, Jumps(track, entry), Time.unscaledTime, late, _clock.HostSec);
                _left.Heard(entry.Id);
            }
            if (look) TakeAwayLeftBehind();
            MaybeDiag("guest knows", _tracks.Count, "");
        }

        // The last net, see LeftBehind. Not a boss: its room waits for its death. Helpers of wizards end by themselves.
        private static void TakeAwayLeftBehind()
        {
            List<int>? gone = null;
            foreach (var pair in _byId)
                if (_left.IsGone(pair.Key) && pair.Value != null && pair.Value.Entity is Enemy enemy && !(enemy is Boss) && !WizardHelpers.IsOne(enemy))
                    (gone ??= new List<int>()).Add(pair.Key);
            if (gone == null) return;
            foreach (int id in gone)
            {
                Plugin.Log.LogWarning($"[EnemySync] {KeyOf(_byId[id].Entity)} {id} is not on the host any more, and no news of that came; taken away");
#if DEBUG
                TakenAway++;
#endif
                ClientKill(new EnemyDeath { Id = (ushort)id, Vanished = true }, quiet: false);
            }
        }

        /// <summary>Guest: see EnemyTrack.LeaptJustNow.</summary>
        internal static bool LeaptJustNow(int id, System.Func<float, float, float, float, bool> isIt, float withinSec) =>
            _tracks.TryGetValue(id, out var track) && track.LeaptJustNow(isIt, withinSec);

        // Whether the host's enemy was put where the entry says and did not walk there. Shows that for a clone and a minion.
        private static bool Jumps(EnemyTrack track, EnemyStateEntry entry)
        {
            Vector2 before = new Vector2(track.Entry.X, track.Entry.Y), place = new Vector2(entry.X, entry.Y);
            var enemy = entry.StateSeq != track.Entry.StateSeq ? EntityOf(entry.Id) as Enemy : null;
            var state = enemy != null ? StateOf(enemy.fsm, entry.State) : null;
            bool teleports = Teleports(state) && !(state is SuperRogue.SuperRogueStealthState && Vector2.Distance(before, place) < CloneJump)
                || enemy != null && entry.IsPut
                || enemy is FinalBoss { chaosMode: true } && BossForms.Evaded(track.Entry.State, entry.State);
            bool summoned = enemy != null && IsCloneSummoned(enemy, entry.State, before, place);
            if (summoned) Enemy.PlayTeleportSmokeEffect(before);
            return WizardHelpers.Jumped(EntityOf(entry.Id), track.Entry, entry) || teleports || summoned
                || TrainingDummies.IsPutHome(EntityOf(entry.Id), before, place);
        }

        private static bool Teleports(IState? state) => state is Enemy.RandomTeleportState or FireBoss.FireBossDragonLineState or Pinata.PinataTauntState
            or SuperRogue.SuperRogueStealthState or FinalBoss.FinalBossIntroState;

        // The super rogue hides somewhere else, up to 10 units away, or stays where it is if it is hidden already. The guest's copy glided there, still in the
        // picture of what it had done before (last-moments 2026-12-28_16-24-06, 25.5 and 37.1 s).
        // The super summoner calls its orbs around itself or in a line before it: each begins to stand anew, elsewhere. The host says so (PutGoal). In a line it stands for
        // one frame and winds up: taken from distance and state, that was no leap, and the warnings of six orbs began 2.5 to 5 units beside
        // their places (enemies-super-2 2026-12-28_18-53-06, 78.6 s).

        private const float HomeIsNewsSec = 0.25f;

        // Host: it did so in the present state, and no message has gone out since. The next state says it too, but an attack has a goal of its own: then only this state can say it.
        private static bool WentHomeUntold(EnemyNetId netId) =>
            netId.GoalNumber == EnemyStateEntry.HomeGoal && netId.HomeAt >= netId.StateSinceReal && netId.HomeAt >= _lastSend;

        /// <summary>Host: a minion has gone to its summoner or its wizard at once, who stood there.</summary>
        /// <param name="rolled">Close by, where the next step of the physics takes it.</param>
        internal static void WentHome(BasicMinion minion, Vector2 to, Vector2 rolled)
        {
            if (minion.fsm == null || !_byFsm.TryGetValue(minion.fsm, out var netId)) return;
            netId.Goal = to;
            netId.GoalNumber = EnemyStateEntry.HomeGoal;
            netId.GoalHeading = 0;
            netId.HomeAt = Time.unscaledTime;
            netId.AtHome.Roll(rolled.x, rolled.y, Time.fixedTime);
        }

        // The super rogue moves a clone it already has and lets it lunge or hide there (SuperRogue.SummonClone), with
        // smoke where it was. Neither state begins with a step, and a dash before it goes 1.5 units between two messages.
        private const float CloneJump = 2f;

        /// <summary>Host: a clone was put elsewhere, and its next state waits for the next frame (FSM.QueueChangeState).</summary>
        internal static void PutBeforeItsState(Enemy enemy, Vector2 from)
        {
            if (enemy.fsm != null && _byFsm.TryGetValue(enemy.fsm, out var netId)) netId.PutAhead.Put(from.x, from.y, netId.StateSeq, Time.time);
        }

        private static bool IsCloneSummoned(Enemy clone, string state, Vector2 from, Vector2 to)
        {
            if (!(state is "Lunge" or "Stealth") || Vector2.Distance(from, to) < CloneJump || clone.GetType() != typeof(Rogue)) return false;
            foreach (var other in _byId.Values)
                if (other != null && other.Entity is SuperRogue) return true;
            return false;
        }

        private static void ClientInterpolate()
        {
            float now = Time.unscaledTime;
            foreach (var kv in _tracks)
            {
                if (!_byId.TryGetValue(kv.Key, out var netId) || netId == null) continue;
                // One enemy that cannot take a state must not stop the others.
                try { ClientDrive(netId, kv.Value, now); }
                catch (Exception e) { Pump.Fault("enemy puppet", e); }
            }
        }

        /// <summary>A copy that this screen made itself has its id now. It shows the host's state in the same frame, if that is known.</summary>
        internal static void GuestShowFirst(int id, int startedInFrame)
        {
            if (!_byId.TryGetValue(id, out var netId) || !_tracks.TryGetValue(id, out var track)) return;
            netId.ActiveFrame = startedInFrame;
            try { ClientDrive(netId, track, Time.unscaledTime); }
            catch (Exception e) { Pump.Fault("enemy puppet", e); }
        }

        private static void ShowHealth(Health health, int max, int hp)
        {
            // The stream says whole numbers. The host's of 121.25 had 121 here (moments-random-fight 2026-12-30_20-34-44, 190.7 s).
            if (max > 0 && (int)health.healthStat.ModifiedValue != max) health.healthStat.ModifiedValue = max;
            if (health.CurrentHealthValue != hp) health.CurrentHealthValue = hp;
        }

        // Guest: an enemy that starts works its health out anew and fills it up, from what its prefab has. A summoner gives those that it
        // calls another maximum (Enemy.SummonState.SummonEnemy), and only the host's has done that: an orb had 40 here and 25 there. The stream puts
        // it right a frame later, but not for one that dies in that frame.
        internal static void KeepHostsHealth(Enemy enemy)
        {
            var netId = enemy.GetComponent<EnemyNetId>();
            if (netId != null && netId.HostMaxHp > 0) ShowHealth(enemy.health, netId.HostMaxHp, netId.HostHp);
        }

        private static void ClientDrive(EnemyNetId netId, EnemyTrack b, float now)
        {
            var enemy = netId.Entity;
            ShowBody(netId, b, now);
            var own = enemy is Seeker ? netId.HostFacing : enemy.facingDirection;
            netId.HostFacing = (FacingDirection)netId.Pictures.Facing(netId.AppliedSeq, b.LooksSoIn(netId.AppliedSeq) ? b.Entry.Facing : (int?)null,
                (int)netId.HostFacing, (int)own, now);
            netId.Target = b.Entry.Target;
            netId.TargetId = b.Entry.TargetId;
            netId.TargetAt = new Vector2(b.Entry.TargetX, b.Entry.TargetY);
            if (enemy is Seeker rolls)
            {
                if (b.LooksSoIn(netId.AppliedSeq)) netId.Hurries = b.Entry.Ultimate;
                SeekerSync.Go(rolls, netId.HostFacing, netId.Hurries); // its picture goes with the turn
            }
            else enemy.facingDirection = netId.HostFacing;
            netId.HostHp = b.Entry.Hp;
            netId.HostMaxHp = b.Entry.MaxHp;
            // A fall into a pit takes all health away, and both come in one word. That is no blow whose death is still to tell how far the attack was: the copy waited for one, and its rogue stood
            // in the wind-up until it fell, where the host's had struck (playthrough 2026-12-30_14-26-02, 697.6 s, both guests).
            if (b.Entry.Hp <= 0 && b.Entry.State == FallStateName && netId.AppliedSeq >= 0 && b.WentOn(netId.AppliedSeq)) AttackBeats.KnowsItsEnd(netId);
#if DEBUG
            bool fellNow = enemy.health != null && b.Entry.Hp < enemy.health.CurrentHealthValue;
#endif
            if (enemy.health != null)
            {
                netId.Blows.HealthIs(enemy.health.CurrentHealthValue, b.Entry.Hp, now);
                ShowHealth(enemy.health, b.Entry.MaxHp, b.Entry.Hp);
            }
            // Whoever came after the state that called the shield up has not the maximum that it set. The bar was too short or too long, and a
            // shield of more than that was cut.
            int maxShield = b.Entry.MaxShield == 0 ? EnemyWire.UsualMaxShield : b.Entry.MaxShield;
            if (enemy.health != null && (int)enemy.health.shieldStat.ModifiedValue != maxShield)
                enemy.health.shieldStat.ModifiedValue = maxShield;
            // Hits on a shield take no health, so only the host knows what is left of it. Not through
            // CurrentShieldValue, which makes the sound of a new shield.
            // The last boss's shield burst here before the fall was shown (playthrough-hard 2026-12-28_06-41-42, 1070.2 s; with 1 health again
            // playthrough-air 2026-12-28_10-42-22, 1112.5 s).
            bool fell = enemy is FinalBoss && BossForms.FallsWithHisShield(b.Entry.Hp, b.Entry.Shield, b.Entry.State, enemy.fsm.currentStateName);
            if (enemy.health != null && !fell && enemy.health.CurrentShieldValue != b.Entry.Shield)
                enemy.health.shieldStat.CurrentValue = b.Entry.Shield;

            TakeState(netId, b, now);
            if (SkippedDash(netId, b)) TakeState(netId, b, now); // what he does instead begins in the same moment there
#if DEBUG
            if (fellNow) HitNumbers.HealthFell(); // for last-shots: the numbers come after the stream in a frame
#endif
            EnemyArmor.Follow(netId, b.Entry, now);
            if (enemy is FrostKnight knight && b.Entry.Ultimate && netId.AppliedSeq == b.Entry.StateSeq) KnightBarrier.Raise(knight);
            BehindItsBlow(netId, b, now);
        }

        // A leap or a dash lets wizards through, and is solid again as soon as it ends. A blow ends it here at once, before the body is due where the host's was hit: that one had passed the
        // wizards already, and the copy went the rest of its way as a solid body and took the own wizard along, 1.04 units (leap-strike 2027-01-02_10-25-52 at 120 pictures, 46.0 s).
        // So it lets them through until it is where the host's was in that state. One that dies on its way does so too (Die).
        private static void BehindItsBlow(EnemyNetId netId, EnemyTrack b, float now)
        {
            bool passes = LetsWizardsThrough(netId.Entity);
            netId.Glides = !passes && (netId.PassedAll || netId.Glides) && netId.AppliedSeq >= 0 && EnemyTrack.Interrupts(netId.Entity.fsm.currentStateName)
                && b.IsBefore((byte)netId.AppliedSeq, now - netId.ShownLate);
            netId.PassedAll = passes;
        }

        // By the feet, whatever the state does to them: a leap takes them away, a dash puts them on a layer that meets no wizard.
        private static bool LetsWizardsThrough(Entity enemy) =>
            enemy.floorContact != null && (!enemy.floorContact.activeInHierarchy || Physics2D.GetIgnoreLayerCollision(LayerMask.NameToLayer("AllyFloorContact"), enemy.floorContact.layer));

        private static void ShowBody(EnemyNetId netId, EnemyTrack b, float now)
        {
            netId.ShownLate = Mathf.MoveTowards(netId.ShownLate, netId.Late, LateChange * Time.unscaledDeltaTime);
            b.PositionAt(now - netId.ShownLate, out float x, out float y);
            var pos = new Vector2(x, y);
            Vector2 shown = netId.Entity.transform.position;
            if (netId.Strike.Find(netId.AppliedSeq, OwnKicks.NextOf(netId.Entity), out var word) && b.ShownAgo(_clock.At(word.At), now - netId.ShownLate) is float ago
                && netId.Strike.Stays(word, ago, shown.x, shown.y, x, y, Time.time, b.DrawnBefore(_clock.At(word.At)))) pos = new Vector2(word.X, word.Y);
            // A blow began at once, before the body was due there: it does not go back.
            else if (netId.AppliedSeq >= 0 && EnemyTrack.Interrupts(netId.Entity.fsm.currentStateName) && netId.Strike.StoppedAt((byte)netId.AppliedSeq, out var began))
            {
                b.FromTheStop(began, _clock.At(began.At), now - netId.ShownLate, ref x, ref y);
                pos = new Vector2(x, y);
            }
            var rb = netId.Body;
            if (rb != null) { rb.velocity = Vector2.zero; rb.position = pos; }
            var body = netId.Entity.transform;
            body.position = new Vector3(pos.x, pos.y, body.position.z);
        }

        // What a dash leaves behind is laid by the state but where the body is, and each came on its own clock: the
        // state when it was noticed, the body one send interval after its message. A dash is 50 units a second fast.
        // So a state starts when the body is shown where it was as the state began on the host. When it can only
        // start later, because the one before is not over, the body is shown that much later too.
        private const float MaxLate = 0.25f;
        private const float LateChange = 0.5f; // seconds a second: the body goes at half to one and a half times its speed

        // The last boss begins a dash and leaves it at once where he need not dash: it makes nothing then. Each of them cost the copy a frame, and what follows
        // without a pause came later and later (playthrough-rush 2026-12-29_04-24-07: 106 ms at 430.3 s, 171 ms at 432.1 s).
        private static bool SkippedDash(EnemyNetId netId, EnemyTrack b) =>
            netId.StateDone && netId.AppliedSeq >= 0 && netId.Entity.fsm?.currentState is FinalBoss.FinalBossDashState && b.LeftAtOnce((byte)netId.AppliedSeq);

        // dying: the host's enemy is dead, so nothing waits any more (AttackComesFirst has).
        private static void TakeState(EnemyNetId netId, EnemyTrack b, float now, bool dying = false)
        {
            var enemy = netId.Entity;
            var fsm = enemy.fsm;
            if (fsm == null || fsm.currentState == null || !HasStarted(netId)) return;
            if (!LateAttack.MayEnd(netId.AppliedFrame, Time.frameCount, SkippedDash(netId, b))) return;
            if (!b.NextState(netId.AppliedSeq, now, out var news)) return;
            EnemyShots.Settle(); // what the copy has made so far belongs to the state that it is in
            var entry = news.Entry;
            // There may be no wizard on this screen yet (a guest just arrived, a cutscene). Attacks
            // and most other states read their target unchecked, so they wait for one.
            if (!EnemyTarget.Refresh(netId) && !NoTargetNeeded.Contains(entry.State)) return;
            if (!WizardHelpers.Aim(netId, entry)) return;
            bool first = netId.AppliedSeq < 0;
            bool interrupts = EnemyTrack.Interrupts(entry.State);
            // What the host said as the state ended that still runs here. Of several blows close together it is the first: the
            // wait counts from there, or they would hold the attack for ever.
            bool heardEnd = b.EndOfState(netId.AppliedSeq, news, out var end);
            var blow = heardEnd && EnemyTrack.Interrupts(end.Entry.State) ? end : news;
            // What the host's attack has let off comes first, and is real there. The last boss tells no Choice, only how far his attack was.
            bool counted = SaysSteps(fsm.currentState) && blow.Entry.HasGoal && blow.Entry.GoalNumber == StunNumber && blow.Entry.GoalHeading > 0;
            if (heardEnd && interrupts && !counted && blow.Entry.Choice) MageVolley.HostEnded(netId, 0);
            if (interrupts && blow.Entry.Choice) netId.Beats?.WordIsHere();
            bool noThrow = blow.Entry.HasGoal && blow.Entry.GoalNumber == StunNumber && NothingMoreToThrow(netId, blow.Entry.GoalHeading);
            // How long the attack ran, says what followed it: that can have been a moment of standing before the blow.
            float ranOnHost = (heardEnd ? end : blow).Entry.LastedMs / 1000f;
            if (!first && interrupts && !noThrow && !BeamIsOver(netId) && (counted || blow.Entry.Choice && fsm.currentState is Enemy.SkillState or OrbChargeFamiliar.OrbChargeAttackState) && !netId.StateDone
                && (counted
                    ? StepsComeFirst(netId, blow.Entry.GoalHeading, (int)blow.Entry.GoalY, blow.Entry.LastedMs / 1000f, WolMultiplayer.OwnActionPrediction.Played.Waited(blow.Ready, now), falls: blow.Entry.State == DeadStateName)
                    : LateAttack.ComesFirst(Time.time - netId.AppliedAt, ranOnHost, FrameSecOf(fsm.currentState), WolMultiplayer.OwnActionPrediction.Played.Waited(blow.Ready, now), GroundAims.BlastIsComing(fsm.currentState)))
                && (LateAttack.CanStillCome(Time.timeScale, MissingPartHasBegun(netId, counted ? blow.Entry.GoalHeading : 0)) || counted && ComesAtOnce(netId, blow.Entry.GoalHeading, blow.Entry.GoalY == 1f, ranOnHost))) return;
            if (!first && interrupts && heardEnd && !dying && fsm.currentState is Enemy.DiagonalDashState
                && !LateAttack.HasItsFirstFrame(Time.time - netId.AppliedAt, ranOnHost, Time.deltaTime)) return;
            // Others show something then too: a wind knight's swirl, the mark on the floor before a wave of fire. Also when it goes on by itself: the knight dashed
            // off in the frame after its swirl (last-shots 2026-12-28_15-28-25, 568.5 s).
            if (!first && heardEnd && !dying && !netId.StateDone && fsm.currentState is Enemy.SkillState
                && !LateAttack.HadItsFirstUpdate(netId.AppliedFrame, Time.frameCount, ranOnHost, fsm.currentState is FrostLancer.FrostLancerIceBeamState or LaserOrb.LaserOrbAttackState ? 1 : 0)) return;
            if (!first && heardEnd && !dying && TakesItsFirstStep(netId, ranOnHost)) return;
            if (!first && interrupts && !dying && !netId.StateDone && ranOnHost > 0f && ShieldCount.StillRises(fsm.currentState)) return;
            // A metal orb bursts in the frame after it was told to, and the host's had. A blow right after that came first here, and the
            // burst, which hurts, was missing on that screen (playthrough-loop 2026-12-27, version 282, 2213.9 s). Between the two it is idle for 1 ms,
            // of which nothing is told (attack-meets 2026-12-27_22-59-44_L1, 143.9 s).
            if (!first && !dying && !netId.StateDone && fsm.currentState is OrbMetalFamiliar.BurstAttackState
                && b.CameToItsEnd(netId.AppliedSeq, news) && Time.time - netId.AppliedAt < LateAttack.LongestSec) return;
            if (!first && !interrupts && now < news.Due) return;
            bool mustThrow = !first && LeapMustThrow(netId, b);
            if (mustThrow && !dying && !netId.StateDone && LateAttack.ComesFirst(0, 1, WolMultiplayer.OwnActionPrediction.Played.Waited(end.Ready, now))) return;
            // The host's enemy fired more than the copy has so far (EnemyShots.cs).
#if DEBUG
            if (BeginsWithAttack && first && enemy is BasicMinion minion && !minion.isEnemy && entry.State != "Attack") return; // for helpers: as if the news of what came before had not been there in time
            if (HoldsStates && !first && (HoldsOnly == null || entry.State == HoldsOnly) && now - news.Ready < HoldsFor) // for last-shots: a copy that is held late
            {
                // Whatever waits behind it is held as well: a walk of 164 ms was over before the copy was let go, and only the standing before it had been named (last-shots-3 2026-12-31_00-50-16, 20.1 s).
                foreach (string state in b.WaitingAfter(netId.HeldBack, out netId.HeldBack)) SyncRecorder.HeldBack(netId.Id, state);
                return;
            }
            if (HoldsUntilBlow && !first && interrupts) HoldsUntilBlow = false; // what comes after the blow is not to be late (last-shots 2026-12-29_01-26-37, 1066.2 s)
            if (HoldsUntilBlow && !first && !news.Hurried) return;
#endif
            // A wizard's helper is not held for it.
            if (heardEnd && !dying && !netId.StateDone && !WizardHelpers.IsOne(enemy)
                && ShotCount.Awaits(netId.Shots.Now, end.Entry.Shots, WolMultiplayer.OwnActionPrediction.Played.Waited(end.Ready, now))
                && !_holds.Stops(netId.Held, enemy.GetType().Name, fsm.currentStateName))
            {
                netId.Held = true;
#if DEBUG
                StillAttacks?.Invoke(now - end.Ready);
#endif
                return;
            }
            if (netId.Held)
            {
                netId.Held = false;
                _holds.Add($"{enemy.GetType().Name}.{fsm.currentStateName}", now - end.Ready, netId.Shots.Now >= end.Entry.Shots);
            }
            if (!first && !dying && GroundAims.ComesFirst(netId, fsm.currentState, interrupts, !interrupts || entry.Choice, WolMultiplayer.OwnActionPrediction.Played.Waited(heardEnd ? end.Ready : news.Ready, now))) return;
            if (!first && !news.Hurried && now - news.Ready < LongestWait && TooEarly(netId, entry)) return;
            // Also the first state of a new copy, but not one that somebody who joined finds in the middle: its place went out before.
            if (!dying && (!first || news.Due != null)
                && GroundAims.WaitsToBegin(netId, StateOf(fsm, entry.State), entry.StateSeq, news.Hurried, WolMultiplayer.OwnActionPrediction.Played.Waited(news.Ready, now), now)) return;
            // The game's room answers the fall with his next form, in this frame or the next; the entrance waits for that.
            bool fellUnseen = !first && enemy is FinalBoss && BossForms.FellUnseen(fsm.currentStateName, entry.State, enemy.health.showDamageNumbers);
            if (!first && heardEnd && enemy is FinalBoss falls && (fellUnseen || entry.State == BossForms.Fall)) LastBossPuppet.Falls(falls, fsm.currentStateName, end.Entry.LastedMs);
            if (fellUnseen)
            {
                Plugin.Log.LogInfo("[EnemySync] The last boss fell on the host between two messages");
                Apply(netId, DeadStateName);
                return;
            }
            if (!first) AttackTouchSync.ShowBeforeEnd(netId.Id);
            netId.Late = first || interrupts || news.Due == null ? 0f : Mathf.Clamp(now - news.Due.Value, 0f, MaxLate);
            if (!first && b.CameToItsEnd(netId.AppliedSeq, news) && BurstFirst(netId, b, heardEnd ? end.Due : news.Due, (heardEnd ? end : news).Entry.Pieces)) return; // it goes on in the next frame
            if (!first && heardEnd && end.Entry.IsPut) EndRush(netId, end.Entry.GoalHeading);
            if (!first && heardEnd) HideFirst(netId, end.Entry, ranOnHost);
            if (!first && interrupts && entry.Choice)
            {
                ComeOff(netId);
                if (blow.Entry.HasGoal && blow.Entry.GoalNumber == StunNumber) EndRush(netId, (byte)blow.Entry.GoalY);
                EnemyShots.Settle(); // made before the blow
                if (!LateAttack.MayEnd(netId.AppliedFrame, Time.frameCount)) return; // the blow comes in the next frame
            }
            // The host's teleport had come out of its portal before it went on; the copy could go on in the frame before that
            // (playthrough-loop 2026-12-28_09-57-30, 935.5 s, one guest).
            else if (!first && heardEnd && !netId.StateDone && fsm.currentState is Enemy.RandomTeleportState && !EnemyTrack.Interrupts(end.Entry.State)) ComeOff(netId);
            // The host's rock had been thrown before its mage went on.
            else if (!first && heardEnd && fsm.currentState is EarthMage.EarthMageShootRockState && end.Entry.GoalNumber == EnemyStateEntry.VolleyGoal && end.Entry.HostSteps == RockThrown)
            {
                EndRush(netId, RockThrown);
                EnemyShots.Settle();
                if (!LateAttack.MayEnd(netId.AppliedFrame, Time.frameCount)) return; // it goes on in the next frame
            }
            // Three blows in one frame: the guest heard of the last alone, and the swing made no sound (spells-chaos 2026-12-28_06-16-24, 20.3 and 22.8 s).
            // The first is told of now (EndedAttack). If that is lost, the last one says the same about the attack.
            // Any other end too: what is behind by more than the wait above allows, as in slow motion, or has left by itself, is cut short as by a blow (MakeUp).
            if (!first && (interrupts || heardEnd)) MakeUp(netId, heardEnd ? end.Entry : entry);
            if (!first && heardEnd && !netId.StateDone) ArcherVolley.SoundAsItLeaves(fsm.currentState, end.Entry);
            if (SyncRecorder.On && heardEnd && fsm.currentState is Archer.ArcherAttackSkillState)
                NoteShardsThatGo(netId, fsm.currentState, (byte)(end.Entry.StateSeq - 1), end.Entry.Shots);
            if (interrupts && SaysSteps(fsm.currentState) && entry.HasGoal && entry.GoalNumber == StunNumber && entry.GoalHeading > 0)
                TakeBackSteps(netId, entry.GoalHeading, (int)entry.GoalY);
            // The copy can have struck before the news came. A blow that names no steps, and any other end that names the first, came before the host's did.
            else if (!first && heardEnd && fsm.currentState is ZoneEnemy.ZoneAttackState
                && LateAttack.HadNotStruck(EnemyTrack.Interrupts(end.Entry.State), end.Entry.HostSteps)) TakeBackSteps(netId, LateAttack.NothingYet, 0);
            // An ordinary enemy's blow only says whether the wind-up was over.
            else if (!first && heardEnd && EnemyTrack.Interrupts(end.Entry.State) && !end.Entry.Choice && !AttackBeats.Counts(fsm.currentState)
                && AttackBeats.CountsForDeath(fsm.currentState) && !(fsm.currentState is SuperCoffin.SuperCoffinJumpAttackState)) AttackBeats.TakeBackAll(netId, died: false);
            else if (mustThrow) LancerJump.LetThrow((Lancer.LancerLeapAttackState)fsm.currentState);
            // Also what flew before the copy had heard that the host's archer went on to something else.
            else if (heardEnd && CountsSteps(fsm.currentState) && !AttackBeats.Counts(fsm.currentState) && end.Entry.GoalNumber == EnemyStateEntry.VolleyGoal && end.Entry.HostSteps > 0)
                MageVolley.TakeBack(netId, end.Entry.HostSteps);
            // Volleys of mages and archers are counted by their steps, above. The others, as a wind zone enemy's arrows, by what flew.
            if (!first && interrupts && (!CountsSteps(fsm.currentState) || AttackBeats.Counts(fsm.currentState)))
                TakeBackShots(netId, (byte)(end.Entry.StateSeq - 1), end.Entry.Shots);
            // Also without a blow: the copy can shoot in the very frame in which it hears that the host's had left the attack just before.
            else if (!first && !interrupts && heardEnd && (!CountsSteps(fsm.currentState) || fsm.currentState is ZoneEnemy.ZoneAttackState) && !WizardHelpers.IsOne(enemy))
                TakeBackShots(netId, (byte)(end.Entry.StateSeq - 1), end.Entry.Shots, onlyTheStates: true);
            if (!first) GroundAims.Leaves(netId, fsm.currentState);
            // The wave of the attack that a blow ends now, and whether the blow speaks of this attack.
            var wave = !first && interrupts && (heardEnd || entry.StateSeq == (byte)(netId.AppliedSeq + 1)) ? WavePieces.Of(fsm.currentState) : null;
            if (heardEnd) netId.HostRanLonger = end.Entry.LastedMs / 1000f - (Time.time - netId.AppliedAt);
            else if (!dying) netId.HostRanLonger = null; // of an earlier state. Dying: the death has just told it
            bool stoodBetween = !first && enemy is BasicMinion && EnemyTrack.StoodBetween(fsm.currentStateName, (byte)netId.AppliedSeq, entry.State, entry.StateSeq)
                && StateOf(fsm, "Idle") is BasicMinion.MinionIdleState;
            bool walkedBetween = enemy is BasicMinion && (first ? EnemyTrack.WalkedToItsFirst(entry.State, entry.StateSeq)
                : EnemyTrack.WalkedBetween(fsm.currentStateName, (byte)netId.AppliedSeq, entry.State, entry.StateSeq));
            netId.AppliedSeq = b.Shown = entry.StateSeq;
            netId.HostFacing = (FacingDirection)entry.Facing;
            if (!(enemy is Seeker)) enemy.facingDirection = netId.HostFacing;
            netId.Choice = entry.Choice;
            var lastBoss = enemy as FinalBoss;
            if (lastBoss != null) LastBossPuppet.Prepare(lastBoss, entry, b.Entry.Shield, first);
            if (first && fsm.currentStateName == entry.State) return;
            // As the boss's own attack choice does; read when the state starts. Also when it is not one: the copy chooses at the end of
            // its own states too, and that choice stayed (boss-sync 2026-12-27_17-24-41, 53.8 s: 20 orbs here, 7 on the host).
            if (StateOf(fsm, entry.State) is Boss.BossUltimateState attack) attack.queueUltimate = entry.Ultimate;
            // It was shown later than this state is, and would stand in the old place as the attack begins.
            if (news.Jumps)
            {
                netId.ShownLate = netId.Late;
                b.Leaps();
            }
            PrepareMove(netId, news);
            if (lastBoss != null && BossForms.Evades(fsm.currentState is FinalBoss.FinalBossHurtState, lastBoss.chaosMode, entry.State))
                LastBossPuppet.ShowEvade(lastBoss, new Vector2(news.FromX, news.FromY));
            if (stoodBetween || !first && MissedIdle(enemy, entry.State))
            {
                Apply(netId, "Idle");
                netId.Pictures.StartOver();
            }
            if (walkedBetween) ((BasicMinion)enemy).PlayMoveAudio(); // not again within its own pause
            if (enemy is SuperRogue rogue) ComesOutOfHiding(rogue, StateOf(fsm, entry.State));
            bool armorAfter = EnemyArmor.BeforeState(enemy, entry, first);
            if (enemy is OrbMetalFamiliar orb && entry.HasGoal && entry.GoalNumber == BurstNumber)
                ApplyBurst(netId, orb, entry);
            else if (!first && entry.Choice && enemy is Seeker seeker && SeekerSync.LeapsNext(seeker)) ApplyLeap(netId, seeker, entry);
            else Apply(netId, entry.State);
            StunHasBegun(enemy);
            // Also if the copy took itself for hidden, and stayed.
            if (news.Jumps && fsm.currentState is SuperRogue.SuperRogueStealthState) enemy.transform.position = new Vector3(entry.X, entry.Y, enemy.transform.position.z);
            if (entry.HasGoal && entry.GoalNumber == StunNumber && StateOf(fsm, entry.State) is Entity.HurtState stun && HasStunLength(stun)) ShowStars(enemy, stun, entry.GoalX);
            BossStars.Begun(enemy, entry);
            WavePieces.HideIfStopped(wave, blow.Entry.Pieces);
            if (stoodBetween && !WalksInAPicture(enemy.anim, entry.State)) enemy.anim.PlayDirectional("Idle", -1, 0f);
            if (armorAfter) EnemyArmor.AfterState(enemy);
            if (lastBoss != null && !first) LastBossPuppet.ShowElement(lastBoss, entry.State);
        }

        // The lightning minion has no picture for walking. The game asks for it all the same, and of two pictures asked for in one frame the animator takes
        // the last: that was none, and the standing one did not begin anew as on the host (spells-lightning 2026-12-28_08-04-12, 154.8 s).
        private static readonly int WalkPicture = Animator.StringToHash("Run"), WalkPictureAside = Animator.StringToHash("RunRight");

        private static bool WalksInAPicture(Animator anim, string state) =>
            !(state is "FollowParent" or "MoveToEnemy") || anim.HasState(0, WalkPicture) || anim.HasState(0, WalkPictureAside);

        // Apart, as ApplyNews: TakeState runs in every frame for every enemy.
        private static void ApplyBurst(EnemyNetId netId, OrbMetalFamiliar orb, EnemyStateEntry entry) =>
            Apply(netId, entry.State, () => MetalOrbs.Queue(orb, entry.State, new Vector2(entry.GoalX, entry.GoalY)));

        private static void ApplyLeap(EnemyNetId netId, Seeker seeker, EnemyStateEntry entry) =>
            Apply(netId, entry.State, () =>
            {
                if (entry.HasGoal && entry.GoalNumber == EnemyStateEntry.TouchGoal)
                    SeekerSync.StandAsOnHost(seeker, new Vector2(entry.GoalX, entry.GoalY), entry.GoalHeading);
                SeekerSync.Leap(seeker);
            });

        // An enemy that a card brings lies there inactive for about a second. It has its states, but the game gives it
        // the rest (the cyclops its laser) in the first frame after that.
        private static bool HasStarted(EnemyNetId netId)
        {
            if (netId.ActiveFrame < 0 && netId.Entity.gameObject.activeInHierarchy) netId.ActiveFrame = Time.frameCount;
#if DEBUG
            if (netId.WakesAtBlow)
            {
                if (!_tracks.TryGetValue(netId.Id, out var track)) return false;
                if (!EnemyTrack.Interrupts(track.Entry.State))
                {
                    if (netId.HeldBack != track.Entry.StateSeq) SyncRecorder.HeldBack(netId.Id, track.Entry.State); // the test keeps it back, not the mod
                    netId.HeldBack = track.Entry.StateSeq;
                    return false;
                }
                netId.WakesAtBlow = false;
            }
#endif
            return netId.ActiveFrame >= 0 && Time.frameCount > netId.ActiveFrame;
        }

        /// <summary>Guest: the number of the newest state that the host told of it, shown or not. -1: none.</summary>
        internal static int NewestState(int id) => _tracks.TryGetValue(id, out var track) ? track.Entry.StateSeq : -1;

        /// <summary>Guest: whether the host's does more than stand and walk, by the newest state it told.</summary>
        internal static bool IsBusy(EnemyNetId puppet) =>
            _tracks.TryGetValue(puppet.Id, out var track) && StateOf(puppet.Entity.fsm, track.Entry.State) is IState state
            && !OnlyWalks(state) && !(state is Enemy.IdleState || state is Enemy.RoamState);

        /// <summary>Guest: whether an enemy of the host's stands on this screen, or still lies there inactive.</summary>
        internal static Arrival ArrivalOf(Entity? entity)
        {
            if (entity == null) return Arrival.Gone;
            if (entity.gameObject.activeInHierarchy) return Arrival.Here;
            var netId = PuppetOf(entity);
            return netId != null && netId.ActiveFrame < 0 && !netId.HostDead ? Arrival.ToCome : Arrival.Gone;
        }

        /// <summary>The same by its number. One that this screen has not heard of is still to come: spawns are held back while a level loads.</summary>
        internal static Arrival ArrivalOf(int id) =>
            EntityOf(id) is Entity entity ? ArrivalOf(entity) : _fallen.ContainsKey(id) || _byId.ContainsKey(id) ? Arrival.Gone : Arrival.ToCome;

        // A boss aims at the place his target had when he picked it. Close to it a small difference turns the attack
        // round, so a guest takes the host's place, if it is here yet.
        internal static void HostAims(Boss boss, Vector2 place)
        {
            if (!NetManager.IsHost || !(boss.fsm.currentState is Boss.BossSkillState) || !_byFsm.TryGetValue(boss.fsm, out var netId)) return;
            netId.Goal = place;
            netId.GoalNumber = (byte)netId.Picks;
            netId.GoalHeading = 0;
            TellAim(netId);
        }

        // Also at once: the stream can be too late for it (BossAims).
        private static void TellAim(EnemyNetId boss)
        {
            if (!NetManager.IsConnected || !boss.AimsOut.Goes(boss.StateSeq, boss.Picks, Time.unscaledTime)) return;
            byte slot = EnemyTarget.SlotOf(boss.Entity);
            Vector2 stands = boss.Entity.transform.position;
            NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
            {
                What = ShotEvent.BossAims, By = slot == EnemyWire.NoTarget ? ShotPlace.Boss : slot, Number = boss.GoalNumber, Enemy = (ushort)boss.Id,
                State = boss.StateSeq, Heading = boss.GoalHeading, X = boss.Goal.x, Y = boss.Goal.y, DirX = stands.x, DirY = stands.y
            }));
        }

        private static readonly BossAims _aims = new BossAims(); // guest

        internal static void HearAim(ShotPlace news)
        {
#if DEBUG
            if (AimsLateSec == NeverSec) return;
            // Only a word for an attack that already runs here. The first one of an attack comes before it.
            // None overtakes one that is still held back.
            if ((AimsLateSec > 0f || _lateAims.Count > 0) && EntityOf(news.Enemy) is Entity boss && PuppetOf(boss) is EnemyNetId puppet && puppet.AppliedSeq == news.State)
            {
                _lateAims.Enqueue(new KeyValuePair<float, ShotPlace>(Time.unscaledTime + AimsLateSec, news));
                return;
            }
#endif
            _aims.Hear(news, Time.unscaledTime);
        }
#if DEBUG
        internal const float NeverSec = float.PositiveInfinity;
        internal static float AimsLateSec; // for attack-meets: guest: such a word comes so much later, as when it was lost and sent again
        private static readonly Queue<KeyValuePair<float, ShotPlace>> _lateAims = new Queue<KeyValuePair<float, ShotPlace>>();
        internal static bool AimsOnlyAtOnce; // for attack-meets: guest: as if the stream were always too late for a boss's aim
#endif

        // Host: which way the target of that aim moves, for a boss that aims ahead of it (AimAhead).
        internal static void HostAimsAhead(Boss boss, byte heading)
        {
            if (!_byFsm.TryGetValue(boss.fsm, out var netId)) return;
            netId.GoalHeading = heading;
            if (netId.GoalNumber == (byte)netId.Picks && boss.fsm.currentState is Boss.BossSkillState) TellAim(netId);
        }

        // Guest: where the host's boss stood himself with the same pick, if that word came at once.
        internal static bool HostStood(EnemyNetId puppet, out Vector2 place) => HostStood(puppet, puppet.Picks, out place);

        private static bool HostStood(EnemyNetId puppet, int number, out Vector2 place)
        {
            place = Vector2.zero;
            if (puppet.AppliedSeq < 0 || !_aims.Stood(puppet.Id, (byte)puppet.AppliedSeq, number, out float x, out float y)) return false;
            place = new Vector2(x, y);
            return true;
        }

        // Host: he lets this part of his attack off from where he stands now, without a pick (BossAimPlaces.EndOfDash).
        internal static void HostLetsOff(Boss boss, int part)
        {
            if (!NetManager.IsConnected || !NetManager.IsHost || !_byFsm.TryGetValue(boss.fsm, out var netId)) return;
            Vector2 stands = boss.transform.position;
            NetManager.SendMsg(MsgType.ShotPlace, ShotPlaceWire.Write(new ShotPlace
            {
                What = ShotEvent.BossAims, By = ShotPlace.Boss, Number = (byte)BossAims.PartNumber(part), Enemy = (ushort)netId.Id,
                State = netId.StateSeq, X = stands.x, Y = stands.y, DirX = stands.x, DirY = stands.y
            }));
        }

        // Guest: from where, if that word is here.
        internal static bool HostLetOff(EnemyNetId puppet, int part, out Vector2 place) => HostStood(puppet, BossAims.PartNumber(part), out place);

        // Guest: which way the target of this pick was from the host's boss. ofBody: added where he aims from his arm at the middle of a wizard.
        internal static bool HostsWay(EnemyNetId puppet, Vector2 ofBody, out Vector2 way)
        {
            way = Vector2.zero;
            if (puppet.AppliedSeq < 0 || !_aims.Find(puppet.Id, (byte)puppet.AppliedSeq, puppet.Picks, out var told)
                || !BossAims.Way(told, ofBody.x, ofBody.y, out float x, out float y)) return false;
            way = new Vector2(x, y);
            return true;
        }

        // Guest: the host's boss has already aimed once more than this copy has in its state.
        internal static bool HasNextAim(EnemyNetId puppet)
        {
            // Only a look: whom the host's boss aims at is for the pick itself to take over.
            return ToldAim(puppet, puppet.Picks + 1, false, out _, out _, out _);
        }

        // Guest: where the host's boss aimed with the same pick.
        internal static bool HostAim(EnemyNetId puppet, bool nobodyLeft, out Vector2 place) => HostAim(puppet, nobodyLeft, out place, out _);

        internal static bool HostAim(EnemyNetId puppet, bool nobodyLeft, out Vector2 place, out byte heading)
        {
            if (!ToldAim(puppet, puppet.Picks, nobodyLeft, out place, out heading, out byte target)) return false;
            if (target != ShotPlace.Boss) puppet.Target = target;
            return true;
        }

        // target: at whom, if that word came at once, or Boss: not said, or nobody.
        private static bool ToldAim(EnemyNetId puppet, int pick, bool nobodyLeft, out Vector2 place, out byte heading, out byte target)
        {
            place = Vector2.zero;
            heading = 0;
            target = ShotPlace.Boss;
            bool streamed = Said(puppet, out var said) && said.IsAimOf(puppet.AppliedSeq, pick, nobodyLeft);
#if DEBUG
            streamed &= !AimsOnlyAtOnce;
            while (_lateAims.Count > 0 && _lateAims.Peek().Key <= Time.unscaledTime) _aims.Hear(_lateAims.Dequeue().Value, Time.unscaledTime);
#endif
            if (!streamed)
            {
                if (puppet.AppliedSeq < 0 || !_aims.Find(puppet.Id, (byte)puppet.AppliedSeq, pick, out var told)) return false;
                target = told.By;
                place = new Vector2(told.X, told.Y);
                heading = told.Heading;
                return true;
            }
            place = new Vector2(said.GoalX, said.GoalY);
            heading = said.GoalHeading;
            return true;
        }

        // Host: an archer has drawn and holds its bow in this direction until it shoots (ArcherAim). It goes the way of a
        // boss's aim, but is a direction, not a place.
        internal static void HostHolds(Enemy archer, Vector2 aim)
        {
            if (!_byFsm.TryGetValue(archer.fsm, out var netId) || netId.GoalNumber == HoldNumber) return;
            netId.Goal = aim * HoldScale;
            netId.GoalNumber = HoldNumber;
            netId.GoalHeading = 0;
        }

        // Guest: that direction, once it is here.
        internal static bool HostHeld(Enemy archer, out Vector2 aim) => HostDirection(archer, HoldNumber, out aim);

        // Host: an ordinary enemy aims this way (OtherTargets). Whatever else its state tells counts more: a hold, a stun. Beside a volley there is room for the first aim.
        internal static void HostPoints(Entity enemy, Vector2 aim)
        {
            if (!_byFsm.TryGetValue(enemy.fsm, out var netId)) return;
            if (netId.GoalNumber == EnemyStateEntry.VolleyGoal && netId.Goal == Vector2.zero) netId.Goal = aim.normalized * AimBesideVolley.LengthOf(PointNumber, 0);
            if (!AimWait.MayTellAim(netId.GoalNumber, PointNumber)) return;
            netId.Goal = aim * HoldScale;
            netId.GoalNumber = PointNumber;
            netId.GoalHeading = netId.Aimed.Next(netId.StateSeq, Time.time, Time.frameCount);
        }

        // Host: a mage looks at its target for its volley. The second look right after the first keeps that aim (AimOfVolley).
        internal static void HostAimsVolley(Enemy mage, ref Vector2 way)
        {
            if (!_byFsm.TryGetValue(mage.fsm, out var netId)) return;
            var at = mage.closestTargetInfo?.entity;
            netId.VolleyAim.Keeps(netId.StateSeq, Time.time, Time.frameCount, at != null ? at.GetInstanceID() : 0, ref way.x, ref way.y);
        }

        // Guest: that way, if it is this aim's. One at no wizard counts even if it is an older one: the copy knows only wizards.
        internal static bool HostPointed(Entity enemy, out Vector2 aim)
        {
            aim = Vector2.zero;
            var puppet = PuppetOf(enemy);
            if (puppet == null || puppet.AppliedSeq < 0) return false;
            byte number = puppet.Aimed.Next((byte)puppet.AppliedSeq, Time.time, Time.frameCount);
            if (HostAimedBesideVolley(puppet, PointNumber, out aim, out _)) return number == 1;
            return HostDirection(enemy, PointNumber, out aim) && Said(puppet, out var said) && (said.GoalHeading >= number || said.Target >= NetManager.MaxSlots);
        }

        // Host: a super archer begins to strafe this way (SuperArcherStrafe). kind: which sort of strafe it is. What else its state tells counts more.
        /// <summary>That way as the guests read it, by which the host's goes too. A wizard straight above or below it leaves the archer no side: 0.0000007 decided it, the guests read 0, and it
        /// leapt with another picture and turned to the other side there (attack-meets-3 2027-01-01_06-58-51, 365.7 s).</summary>
        internal static Vector2 HostStrafes(Enemy archer, Vector2 way, byte kind)
        {
            if (!_byFsm.TryGetValue(archer.fsm, out var netId)) return way;
            bool besideVolley = netId.GoalNumber == EnemyStateEntry.VolleyGoal;
            if (besideVolley) netId.Goal = way.normalized * AimBesideVolley.LengthOf(StrafeNumber, kind);
            if (AimWait.MayTellAim(netId.GoalNumber, StrafeNumber))
            {
                netId.Goal = way * HoldScale;
                netId.GoalNumber = StrafeNumber;
                netId.GoalHeading = kind;
            }
            else if (!besideVolley) return way;
            var told = new Vector2(EnemyWire.AsTold(netId.Goal.x), EnemyWire.AsTold(netId.Goal.y)).normalized;
            return told == Vector2.zero ? way : told;
        }

        // Guest: that way, for the strafe that begins now.
        internal static bool HostStrafed(Enemy archer, out Vector2 way, out byte kind)
        {
            kind = 0;
            if (PuppetOf(archer) is EnemyNetId puppet && HostAimedBesideVolley(puppet, StrafeNumber, out way, out kind)) return true;
            if (!HostDirection(archer, StrafeNumber, out way) || !Said(PuppetOf(archer)!, out var said)) return false;
            kind = said.GoalHeading;
            return true;
        }

        // Guest: that aim, if the state tells of the volley before it.
        private static bool HostAimedBesideVolley(EnemyNetId puppet, byte number, out Vector2 aim, out byte kind)
        {
            aim = Vector2.zero;
            kind = 0;
            if (!Said(puppet, out var said) || !said.IsAimOf(puppet.AppliedSeq, EnemyStateEntry.VolleyGoal, false)) return false;
            if (!AimBesideVolley.Tells(said.GoalX, said.GoalY, number, out kind)) return false;
            aim = new Vector2(said.GoalX, said.GoalY).normalized;
            return true;
        }

        // What the host said of the state that the copy is in, which may be over there.
        private static bool Said(EnemyNetId puppet, out EnemyStateEntry said)
        {
            bool known = _tracks.TryGetValue(puppet.Id, out var track);
            said = known ? track!.SaidIn(puppet.AppliedSeq) : default(EnemyStateEntry);
            return known;
        }

        private static bool HostDirection(Entity enemy, byte number, out Vector2 aim)
        {
            aim = Vector2.zero;
            var puppet = PuppetOf(enemy);
            if (puppet == null || !Said(puppet, out var said) || !said.IsAimOf(puppet.AppliedSeq, number, false)) return false;
            aim = new Vector2(said.GoalX, said.GoalY).normalized;
            return aim != Vector2.zero;
        }

        // Host: a wizard's turret has another target now, in the middle of a volley.
        internal static void HostStrikes(Entity helper, int target)
        {
            if (!_byFsm.TryGetValue(helper.fsm, out var netId)) return;
            netId.Goal = new Vector2(target, 0f);
            netId.GoalNumber = StrikeNumber;
            netId.GoalHeading = WizardHelpers.StrikeWay(helper);
        }

        // Host: a wizard's minion begins to strike this way.
        internal static void HostStrikesTowards(Entity helper, Vector2 way)
        {
            if (_byFsm.TryGetValue(helper.fsm, out var netId) && netId.GoalNumber == StrikeNumber) netId.GoalHeading = Heading.Of(way.x, way.y);
        }

        // Guest: that way. False: the host has not said it.
        internal static bool HostStruckTowards(Entity helper, out Vector2 way)
        {
            way = Vector2.zero;
            var puppet = PuppetOf(helper);
            if (puppet == null || !Said(puppet, out var said) || !said.IsAimOf(puppet.AppliedSeq, StrikeNumber, false)) return false;
            Heading.Read(said.GoalHeading, out way.x, out way.y);
            return said.GoalHeading != 0;
        }

        /// <summary>Host: a helper has got its id in the middle of an attack. That began without one, so nothing was said of whom it strikes at.</summary>
        internal static void HostNamed(Entity helper)
        {
            if (WizardHelpers.Strikes(helper, helper.fsm.currentStateName)) HostStrikes(helper, WizardHelpers.TargetId(helper));
        }

        /// <summary>Host: a familiar has come close enough to its target and charges now, this way.</summary>
        internal static void HostCharges(Entity familiar, Vector2 way)
        {
            if (!_byFsm.TryGetValue(familiar.fsm, out var netId) || netId.GoalNumber != StrikeNumber) return;
            netId.GoalHeading = Math.Max((byte)1, Heading.Of(way.x, way.y));
            netId.Goal.y = way.magnitude;
        }

        /// <summary>Guest: the host's familiar does so in the attack that the copy is in.</summary>
        internal static bool HostHasCharged(EnemyNetId puppet, out byte way, out float length)
        {
            bool told = Said(puppet, out var said) && said.IsAimOf(puppet.AppliedSeq, StrikeNumber, false);
            way = told ? said.GoalHeading : (byte)0;
            length = told ? Mathf.Clamp01(said.GoalY) : 0f;
            return way != 0;
        }

        // Guest: that target, or the one with which the attack began.
        internal static bool HostStrikesAt(EnemyNetId puppet, out int target)
        {
            target = 0;
            if (!Said(puppet, out var said) || !said.IsAimOf(puppet.AppliedSeq, StrikeNumber, false)) return false;
            target = (int)said.GoalX;
            return true;
        }

        private const byte HoldNumber = 1, PointNumber = AimWait.Point, StunNumber = EnemyStateEntry.StunGoal, StrafeNumber = AimWait.Strafe, BurstNumber = 6;
        internal const byte StrikeNumber = 4; // see WizardHelpers
        private const float HoldScale = 100f; // places go in steps of 1/128

        // Each orb of the lightning boss flies past its target, away from the orb before it. Where the target stands
        // close to that orb, a small difference turns the way round, and the next orb starts from there. So a guest
        // takes the host's place. It keeps its own when that has not come yet. Each orb picks its target first.
        internal static void OrbPlace(Boss boss, ref Vector2 place)
        {
            HostAims(boss, place);
            var puppet = PuppetOf(boss);
            if (puppet != null && HostAim(puppet, false, out var hosts)) place = hosts;
        }

        // A boss can only be hurt from its Idle on, which follows every attack. A blow often ends that Idle before a
        // message tells of it, or before it is due here. The lightning boss calls his partner as it begins, and the
        // ice boss folds his wheel. The last boss has his own rules for when he can be hurt.
        private static bool MissedIdle(Entity enemy, string next) =>
            next == "Hurt" && enemy.fsm.currentState is Boss.BossSkillState && !(enemy is FinalBoss)
            && StateOf(enemy.fsm, "Idle") is Boss.BossIdleState;

        private static readonly AccessTools.FieldRef<Enemy.DashState, Vector2> DashGoal =
            AccessTools.FieldRefAccess<Enemy.DashState, Vector2>("destinationPosition");
        private static readonly AccessTools.FieldRef<Enemy.RandomTeleportState, Vector2> TeleportGoal =
            AccessTools.FieldRefAccess<Enemy.RandomTeleportState, Vector2>("teleportLocation");
        private static readonly AccessTools.FieldRef<Enemy.RandomTeleportState, Vector2> TeleportTarget =
            AccessTools.FieldRefAccess<Enemy.RandomTeleportState, Vector2>("targetPosition");

        internal static IState? StateOf(FSM? fsm, string state) => fsm != null && fsm.HasState(state) ? fsm.GetState(state) : null;

        // The blow says how long it stuns, and only the host has it. From a certain length on stars show over the enemy.
        // Bosses, small ones too, have a clock of their own for that.
        private static bool HasStunLength(IState state) =>
            state is Enemy.EnemyHurtState && !(state is Boss.BossHurtState) && !(state is MiniBoss.MiniBossHurtState);

        // These states choose where to go when they are asked whether they are ready, and only the host asks. A dash
        // turns its dust, its fire and its wave that way. A teleport leaves smoke or a portal here and arrives there.
        private static void PrepareMove(EnemyNetId netId, EnemyTrack.StateNews news)
        {
            var enemy = netId.Entity;
            var entry = news.Entry;
            var state = StateOf(enemy.fsm, entry.State);
            bool aims = entry.HasGoal && (entry.GoalNumber != EnemyStateEntry.VolleyGoal || state is Enemy.DashState);
            Vector2 goal = aims ? new Vector2(entry.GoalX, entry.GoalY) : new Vector2(entry.X, entry.Y);
            StateMemory.Prepare(state, entry.Choice, goal, ref netId.Parts);
            if (news.Jumps) enemy.transform.position = new Vector3(entry.X, entry.Y, enemy.transform.position.z);
            if (state != null && ReckonsFromHere(state) && netId.Strike.Began(entry.StateSeq, out var stood)) enemy.transform.position = new Vector3(stood.X, stood.Y, enemy.transform.position.z);
            else if (!news.Jumps && netId.Strike.Began(entry.StateSeq, out var onItsWay)) enemy.transform.position = new Vector3(onItsWay.X, onItsWay.Y, enemy.transform.position.z);
            if (state is Enemy.DashState dash) DashGoal(dash) = goal;
            else if (state != null && HasStunLength(state))
            {
                if (entry.HasGoal && state is Entity.HurtState hurt) PrepareStun(enemy, hurt, entry.GoalX);
            }
            else if (state != null && BossStars.Has(state)) BossStars.Prepare(enemy, entry, state);
            else if (state is Enemy.RandomTeleportState teleport)
            {
                TeleportGoal(teleport) = new Vector2(entry.X, entry.Y);
                var target = ((Enemy)enemy).closestTargetInfo;
                if (target != null) TeleportTarget(teleport) = target.position;
                enemy.transform.position = new Vector3(news.FromX, news.FromY, enemy.transform.position.z);
            }
            // He goes into hiding with smoke where he stood and smoke where he comes out. The copy had slid over there in the two frames before, and both puffs
            // were in the new place (last-shots 2026-12-28_15-28-25, 599.0 and 602.8 s). One who is hidden already goes nowhere.
            else if (state is SuperRogue.SuperRogueStealthState hides && news.Jumps && !IsHidden(hides))
                enemy.transform.position = new Vector3(news.FromX, news.FromY, enemy.transform.position.z);
            // After a fall the last boss leaves from where he lies and gets up in the middle: the game sounds at both places and puts him there itself. The copy had slid over there as it
            // lay, up to 9.9 units in two frames, and both sounds came from the middle (26 of 82 falls in the runs of 2026-12-29).
            else if (state is FinalBoss.FinalBossIntroState && news.Jumps)
                enemy.transform.position = new Vector3(news.FromX, news.FromY, enemy.transform.position.z);
            else if (state is Pinata.PinataTauntState && news.Jumps)
                PinataSync.GetUp((Pinata)enemy, new Vector2(news.FromX, news.FromY), new Vector2(entry.X, entry.Y));
            // The fire boss vanishes in flames here and appears at the end of the line that he will burn. The ice boss makes the ice sword and the
            // trail of snow where it stands, and rushes off with 40 units a second: in a long frame its body was 2 units on already
            // (ground-aims 2026-12-27_21-59-49, 129.3 s).
            // An earth mage lifts its boulder where it stands, and the boulder flies until something is in its way. The copies stood 0.1 units beside the
            // host's, and a wall there stopped the boulder at once: it came down 6.6 units from where it hurt (playthrough-loop 2026-12-28_07-58-39, 1950.6 s).
            else if (state is EarthMage.EarthMageThrowBoulderState)
                enemy.transform.position = new Vector3(entry.X, entry.Y, enemy.transform.position.z);
            // His lances hang before him, where he stood as he began, for a second. A wizard inside him pushed him 0.6 units on in the next step, and the guest's lances hung that much
            // further. The nearer their target is, the more that turns the outer two: 18 degrees (attack-meets-2 2026-12-29_11-49-34, 322.8 s).
            // So do the orbs of the last boss's beam and the fire balls of the fire boss's barrage: where he stood as he began. All three stand still before it, so the place before is
            // exact. The last boss's strong lunge has a burst there too, but follows on a dash that has not come to rest: up to 1.5 units in the last 50 ms.
            else if (state is FireBoss.FireBossDragonLineState or IceBoss.IceBossIceSwordState
                || state is IceBoss.IceBossIceLanceState or FinalBoss.FinalBossChaosBeamState or FireBoss.FireBossFireBarrageState && !news.Jumps)
                enemy.transform.position = new Vector3(news.FromX, news.FromY, enemy.transform.position.z);
        }

        // A state is noticed up to one send interval after it began. When the next one is noticed sooner, the
        // state would be cut short here, and with it an attack that comes at its very end. Walking has no such
        // end, and waiting for it could make the guest miss a short state that follows.
        // Slow motion must not stretch the wait.
        private static bool TooEarly(EnemyNetId netId, EnemyStateEntry entry)
        {
            // The last boss gets up right after a fall on the host. Here the slow motion would hold him down for the whole wait.
            if (netId.Entity.fsm!.currentStateName == DeadStateName) return false;
            if (EnemyTrack.OnlyStands(netId.Entity.fsm!.currentStateName)) return false; // nothing comes at their end
            if (netId.StateDone || OnlyWalks(netId.Entity.fsm.currentState)) return false;
            if (EnemyTrack.Interrupts(entry.State)) return false;
            // It lasted one frame on the host; here the burst comes a frame later, and then the state says it is done.
            if (netId.Entity.fsm.currentState is OrbMetalFamiliar.BurstAttackState) return true;
            // The game's stopwatches move with the physics step, so the state may need one more than it did on the host.
            return Time.time - netId.AppliedAt < entry.LastedMs / 1000f + Time.fixedDeltaTime;
        }

        private static readonly AccessTools.FieldRef<EnemyTurret, int> TurretPause =
            AccessTools.FieldRefAccess<EnemyTurret, int>("attackCDStopwatchID");
        private static FSM? _applying; // the FSM whose next change comes from the host
        private static EnemyNetId? _entering; // the copy whose state of the host's begins right now

        /// <summary>Guest: which way the host's enemy looked in the state that this copy enters just now. Null: it enters none.</summary>
        internal static FacingDirection? EntersNow(Entity entity) =>
            !(_entering is null) && ReferenceEquals(_entering.Entity, entity) && !(entity is Seeker) ? _entering.HostFacing : (FacingDirection?)null;

        /// <param name="change">The game's own way into the state, where that does more than to change it.</param>
        private static void Apply(EnemyNetId netId, string state, Action? change = null)
        {
            var fsm = netId.Entity.fsm;
            if (!fsm.HasState(state)) return;
            netId.StateDone = false;
            EnemyShots.Settle();
            netId.Shots.Now = 0;
            netId.Made?.Clear();
            netId.MadeByState?.Clear();
            netId.AppliedFrame = Time.frameCount;
            if (netId.IsMirrored && LateTurns.Shows(netId.Entity, out int picture, out float at)) netId.Mirror.Enters(Time.frameCount, picture, at);
            netId.Stepped = false;
            netId.AppliedAt = Time.time;
            EnemyTarget.Refresh(netId); // attack states expect one
            // The only enemy whose attack waits for its pause to end. The host's has ended; this one began later.
            if (netId.Entity is EnemyTurret turret) ChaosStopwatch.Stop(TurretPause(turret));
            _applying = fsm;
            _entering = netId;
            try
            {
                if (change == null) fsm.ChangeState(state, true);
                else change();
            }
            finally
            {
                _applying = null;
                _entering = null;
                netId.HostRanLonger = null;
                netId.ShownFacing = netId.Entity.facingDirection;
            }
            // It never ran on the host. Here it would go on with what its last use has left in it: the lightning boss struck his
            // drum once before he dashed to it, and from then on each blow came from the other side.
            if (LeftAtOnce(netId) && !KeepsRunning(netId.Entity, fsm.currentState)) netId.StateDone = true;
        }

        /// <summary>Guest: the host's enemy went from the state that begins here now to the next one in the same moment.</summary>
        internal static bool LeftAtOnce(EnemyNetId copy) =>
            copy.AppliedSeq >= 0 && _tracks.TryGetValue(copy.Id, out var track) && track.LeftAtOnce((byte)copy.AppliedSeq);

        private static EnemyNetId? _running; // the puppet whose state is being updated

        // Guest: made or launched just now, whoever it may name as its owner.
        internal static void ShotInAttack(Projectile shot)
        {
            if (_running == null) return;
            // What a state makes after it has asked for its end belongs to the next one on the host.
            if (!_running.StateDone) (_running.MadeByState ??= new HashSet<Component>()).Add(shot);
            _running.Beats?.Made(shot);
        }

        // Guest: the same for what is no shot. Only the attack's beats tell whether the host's had it.
        internal static void StrikeInAttack(Component strike, string skill)
        {
            if (_running != null && strike != null) _running.Beats?.Made(strike, skill);
        }

        internal static void NoteWait(EnemyNetId copy, float waited, bool came) => _holds.Add(KindOf(copy) + "." + AimHold, waited, came);

        private const string AimHold = "aims";
        private static string KindOf(EnemyNetId copy) => copy.Entity.GetType().Name;

        // Guest: this kind has waited for places in vain so often that it does not on this floor any more. One wait that has begun goes on.
        internal static bool AimsStopped(EnemyNetId copy, float waited) => _holds.Stops(waited > 0f, KindOf(copy), AimHold);

        internal static EnemyNetId? IdOf(FSM fsm) => _byFsm.TryGetValue(fsm, out var netId) ? netId : null;

        // Guest: the id of an entity that the host drives, else null.
        internal static EnemyNetId? PuppetOf(Entity entity)
        {
            if (!IsGuest || entity.fsm == null) return null;
            return _byFsm.TryGetValue(entity.fsm, out var netId) ? netId : null;
        }

        // Guest: a blob spitter spits every 0.15 s, by its own clock. While the copy waits to begin the next volley, as the place for it is not
        // here yet, that clock ran on and it spat a blob that the host's never did (ground-aims 2026-12-27_19-21-58, 58.4 s).
        // What the host's did spit still comes.
        private static bool SpitsNoMore(EnemyNetId puppet, IState state) =>
            state is BlobSpitter.BlobSpitState && puppet.AppliedSeq >= 0 && _tracks.TryGetValue(puppet.Id, out var track)
            && track.Following((byte)puppet.AppliedSeq, out var next) && puppet.Shots.Now >= next.Shots && LateAttack.IsOver(Time.time - puppet.AppliedAt, next.LastedMs / 1000f);

        // Guest: a wind knight that evades a blow behind its shield dashes at once, also out of the wind-up of its slash. The copy, a frame ahead, let its slash
        // fly, with its sounds, and had it taken back 15 ms later (playthrough-earth 2026-12-28_11-56-16, 709.6 s, one guest). What the host's did let fly still comes.
        private static bool SlashesNoMore(EnemyNetId puppet, IState state) =>
            state is WindKnight.WindKnightWindSlashState slash && !slash.windupComplete && ChaosStopwatch.Check(slash.windupStopwatchID) && puppet.AppliedSeq >= 0
            && _tracks.TryGetValue(puppet.Id, out var track) && track.Following((byte)puppet.AppliedSeq, out var next)
            && !EnemyTrack.Interrupts(next.State) && puppet.Shots.Now >= next.Shots;

        // Guest: the host's orb died or was hit before it rushed off. The copy, which goes on for a frame or two longer than that, did, with a burst of
        // air and a sound (playthrough-loop 2026-12-28_10-42-21, 1115.6 and 1845.8 s, both guests).
        private static bool RushesNoMore(EnemyNetId puppet, IState state)
        {
            if (!(state is OrbChargeFamiliar.OrbChargeAttackState rush) || Rushes(rush) || puppet.AppliedSeq < 0) return false;
            if (_dying.TryGetValue(puppet.Id, out var one) && one.Death.Attack == (byte)puppet.AppliedSeq) return !one.Death.LetOff;
            return _tracks.TryGetValue(puppet.Id, out var track) && track.Following((byte)puppet.AppliedSeq, out var next)
                && EnemyTrack.Interrupts(next.State) && !next.Choice;
        }

        // Guest: the host's attack was ended by a blow or a death that says that nothing of it had come off, and the copy's wind-up is over now. It goes on for as long as the
        // host's ran (LateAttack.ComesFirst), and the frame that ends that can also be the one that ends the wind-up: a lancer jumped, with its sound and its dust, in the frame in
        // which it fell (attack-meets-3 2026-12-29_23-30-10, one in three). A mage has MageVolley for it, and all that is counted in beats has its Limit (AttackBeats).
        private static bool LetsGoNoMore(EnemyNetId puppet, IState state) =>
            puppet.AppliedSeq >= 0 && !AttackBeats.CountsForDeath(state) && IsAboutToLetGo(puppet.Entity, state) && HostLetNothingGo(puppet);

        // Every kind that AttackBeats leaves out because it has its own steps is here, or a mage: tools/PatchCheck/SettingOff.cs.
        private static bool IsAboutToLetGo(Entity enemy, IState state) =>
            state is Archer.ArcherAttackSkillState bow ? !HasLetOff(bow) && IsOut(ArcherDraws(bow)) && IsOut(ArcherHolds(bow))
            : state is Lancer.LancerLeapAttackState leap ? !HasLetOff(leap) && IsOut(leap.windupStopwatchID)
            : state is Enemy.AttackState swing && !(state is MimicEnemy.MimicAttackState) && enemy is Enemy one && !SwingSounded(swing) && !string.IsNullOrEmpty(SwingSoundId(one))
                && one.anim != null && one.anim.AnimPlayed(SwingSoundsAt(one));

        private static readonly AccessTools.FieldRef<Enemy, string> SwingSoundId = AccessTools.FieldRefAccess<Enemy, string>("attackAudioID");

        private static bool IsOut(int clock) => clock >= 0 && ChaosStopwatch.Check(clock); // -1: it has none

        private static readonly AccessTools.FieldRef<Archer.ArcherAttackSkillState, int> ArcherDraws = AccessTools.FieldRefAccess<Archer.ArcherAttackSkillState, int>("chargeStopwatchID"),
            ArcherHolds = AccessTools.FieldRefAccess<Archer.ArcherAttackSkillState, int>("chargeDelayStopwatchID");

        private static bool HostLetNothingGo(EnemyNetId puppet)
        {
            if (_dying.TryGetValue(puppet.Id, out var one) && one.Death.Attack == (byte)puppet.AppliedSeq) return !one.Death.LetOff && one.Death.AttackSteps == 0;
            return _tracks.TryGetValue(puppet.Id, out var track) && track.Following((byte)puppet.AppliedSeq, out var next) && EnemyTrack.Interrupts(next.State) && !next.Choice
                && !(next.HasGoal && next.GoalNumber == StunNumber && next.GoalHeading > 0);
        }

        // Guest: this step of the physics would bring the copy's rush to its end, and the host's was hit or killed before that.
        private static bool RushStaysOpen(EnemyNetId puppet, IState state)
        {
            if (!(state is OrbChargeFamiliar.OrbChargeAttackState rush) || !Rushes(rush) || RushIsOver(rush) || puppet.AppliedSeq < 0) return false;
            var movement = puppet.Entity.movement;
            if (!DashBegun(movement) || DashTimer(movement) > Time.fixedDeltaTime) return false;
            return NotesAtItsEnd(puppet) is byte notes && notes != RushOver;
        }

        // A ghoul that rushes shows the first picture of its attack, put back to its beginning in every frame. The copy is through with its rush a few frames
        // before it hears of the host's next state, and the picture ran on by up to a third (playthrough-hard 2026-12-28_06-41-42, nine times).
        private static void HoldPose(EnemyNetId puppet, IState state)
        {
            if (state is Enemy.RushState && !puppet.HostDead) puppet.Entity.anim.PlayDirectional("Attack" + puppet.Entity.facingDirection, -1, 0f);
        }

        // Many attacks put their picture back to its beginning in every frame: an archer while it draws, a frost or thunder lancer in the air. While such a state waits, the picture
        // ran on by up to three frames (rooms-ice-1 2026-12-30_00-19-39, 233.1 s: 0.06 of a leap). One that is no further than the last frame took is such a one.
        // What was put up in this very frame the animator does not name before its next step. A frost lancer's landing puts its picture to the end and makes a wave, which took 125 ms; so the copy
        // waited in that frame (UnreadNews), and its picture went back to the beginning (ground-aims 2026-12-30_21-36-13, 145.8 s). So the animator takes it over first.
        internal static float FrameBefore { get; private set; } // how much the animators went on in the last frame: Time.deltaTime of then
        private static float _thisFrame;
        private static int _frameOfIt;

        private static void NoteFrame()
        {
            if (_frameOfIt == Time.frameCount) return;
            FrameBefore = _thisFrame;
            _thisFrame = Time.deltaTime;
            _frameOfIt = Time.frameCount;
        }

        private static void HoldPut(Animator? anim)
        {
            if (anim == null) return;
            anim.Update(0f);
            var shown = anim.GetCurrentAnimatorStateInfo(0);
            if (shown.normalizedTime * shown.length <= FrameBefore + 0.001f) anim.Play(shown.fullPathHash, -1, 0f);
        }

        // The air boss's gale and the fire boss's combo ask in their first step whether they have to run up, and only then burst off. The host's stood just out of reach and was there in a
        // few steps of 0.4 units. The copy, 0.06 to 0.11 s behind, was at that new place already and knew that he had stopped, and made no burst of air (attack-meets-2 2026-12-31_02-32-32,
        // 30.8 s, and five more since 28 December). So it takes that step where the host's body stood, and stops in the next one.
        private static void TakesAStep(EnemyNetId puppet, IState state)
        {
            bool fromThere = puppet.Strike.StepsFrom((byte)puppet.AppliedSeq, puppet.Stepped, ShowsInItsFirstStep(state), out var stood);
            puppet.Stepped = true;
            puppet.SetsOff = fromThere;
            puppet.StoodAt = new Vector2(stood.X, stood.Y);
            var body = puppet.Entity.transform;
            var now = body.position;
            if (fromThere) body.position = new Vector3(stood.X, stood.Y, now.z);
            try
            {
                state.FixedUpdate();
            }
            finally
            {
                puppet.SetsOff = false;
                if (fromThere) body.position = now;
            }
        }

        // Guest: this is the copy's first step, and the host's boss had left his place by the time he stopped to aim: he ran up.
        internal static bool RanUpFirst(EnemyNetId puppet) =>
            puppet.SetsOff && HostStood(puppet, puppet.Picks + 1, out var stopped) && StrikeHold.RanUp(stopped.x - puppet.StoodAt.x, stopped.y - puppet.StoodAt.y);

        // Guest: lets the state animate, attack and show its effects.
        internal static void RunState(EnemyNetId puppet, bool fixedStep, bool justBegun = false)
        {
            if (!fixedStep) NoteFrame();
            var state = puppet.Entity.fsm.currentState;
            if (state == null) return;
            if (puppet.StateDone)
            {
                if (!fixedStep) HoldPose(puppet, state);
                return;
            }
            // States are applied after the animators ran. In the next frame a state would still read the
            // time of the animation before it, take that for its own end and stop (a dying minion just vanished).
            // The last boss's dash reads none, and a frame later at each of five in a row added up (LateAttack.MayRun).
            if (!justBegun && !LateAttack.MayRun(puppet.AppliedFrame, Time.frameCount, !(state is FinalBoss.FinalBossDashState))) return;
            if (!fixedStep && (GroundAims.Waits(puppet, state, Time.unscaledTime) || SpitsNoMore(puppet, state) || SlashesNoMore(puppet, state) || RushesNoMore(puppet, state) || RockStaysHeld(puppet, state))) return;
            if (fixedStep && (RushStaysOpen(puppet, state) || GroundAims.AimsInAStep(state) && GroundAims.Waits(puppet, state, Time.unscaledTime))) return;
            if (puppet.Beats != null && !puppet.Beats.Runs(state, fixedStep)) return;
            if (LetsGoNoMore(puppet, state))
            {
                if (!fixedStep) HoldPut(puppet.Entity.anim);
                return;
            }
            if (!(state is Mage.BaseSpreadShotState) && AttackBeats.AwaitsDeath(puppet, state)) // a mage holds its pose meanwhile: MageVolley.Before
            {
                if (!fixedStep) HoldPut(puppet.Entity.anim);
                return;
            }
            _running = puppet;
            var before = fixedStep ? default(EnemyStrikes.Moment) : EnemyStrikes.Before(puppet, state);
            try
            {
                if (fixedStep)
                {
                    TakesAStep(puppet, state);
                }
                else state.Update();
            }
            catch (Exception e)
            {
                puppet.StateDone = true;
                Pump.Fault($"enemy state {puppet.Entity.GetType().Name}.{state.name}", e);
            }
            finally
            {
                _running = null;
                EnemyStrikes.Over();
            }
            EnemyStrikes.After(puppet, state, before);
            // A dash moves the body in every physics step, by speed or towards a place chosen here, and the host's
            // position puts it back in every frame. In between it would push the wizards it touches. A dead enemy
            // is not in the stream any more and may slide.
            if (fixedStep && puppet.Body != null && puppet.AppliedSeq >= 0 && !puppet.HostDead)
            {
                puppet.Body.velocity = Vector2.zero;
                puppet.Body.MovePosition(puppet.Body.position); // replaces the state's
            }
        }

        // quiet: the enemy died before this guest got here, so it is simply not there.
        internal static void ClientKill(EnemyDeath death, bool quiet)
        {
            int id = death.Id;
            if (!quiet && !_byId.ContainsKey(id) && WizardHelpers.DeathWaits(id, _dying.TryGetValue(id, out var held) ? Time.unscaledTime - held.Since : 0f))
            {
                if (!_dying.ContainsKey(id)) _dying[id] = new Dying { Death = death, Since = Time.unscaledTime };
                return; // EndTheDying asks again
            }
            if (_parts.Any) ShowParts(_parts.WithPart(id)); // it died before it was shown
            EnemyShots.Settle();
            if (_byId.TryGetValue(id, out var shooter) && shooter != null) TakeBackShots(shooter, death.LastState, death.Shots);
            if (shooter != null && shooter.Entity is ThunderArcher thrower) AnchorBeats.Heard(thrower.health, death.Pieces);
            // As if a message of the stream had told of it: what it shows, and an attack that had come off, comes before the death.
            if (!quiet && death.Before is EnemyStateEntry last && !EnemyTrack.BeginWithTheLast(_tracks, last, Time.unscaledTime)
                && _tracks.TryGetValue(id, out var its) && its.IsNews(last))
                its.ReceiveLast(last, Time.unscaledTime, Jumps(its, last));
#if DEBUG
            if (TheDeadGoOn && !quiet)
            {
                if (!_dying.ContainsKey(id)) _dying[id] = new Dying { Death = death, Since = Time.unscaledTime };
                return;
            }
#endif
            if (!quiet && AttackComesFirst(death))
            {
                bool itRuns = shooter != null && shooter.AppliedSeq == death.Attack;
                if (LateAttack.CanStillCome(Time.timeScale, itRuns && MissingPartHasBegun(shooter!, death.AttackSteps)) || itRuns && ComesAtOnce(shooter!, death.AttackSteps, death.AttackNotes == 1, death.AttackMs / 1000f)) return;
            }
            if (!quiet && !death.Vanished && !ShowLastState(id, death, death.LetOff, death.AttackDone ? Done : (byte)0))
            {
                if (!_dying.ContainsKey(id)) _dying[id] = new Dying { Death = death, Since = Time.unscaledTime };
                return; // it dies in the next frame
            }
            if (_parts.Any) ShowParts(_parts.Of(id));
            _dying.Remove(id);
            _left.Forget(id);
            _tracks.TryGetValue(id, out var track);
            _tracks.Remove(id);
            WizardHelpers.Forget(id);
            if (!_byId.TryGetValue(id, out var netId))
            {
                SceneEnemySync.GuestExpectDead(id);
                return;
            }
            _byId.Remove(id);
            if (netId == null) return;
            _fallen[id] = netId;
            // Since the last frame other bodies may have pushed it: the parts of a super blob, two units far.
            if (track != null && netId.AppliedSeq >= 0) ShowBody(netId, track, Time.unscaledTime);
            if (death.AttackSteps > 0 && netId.AppliedSeq == death.Attack) TakeBackSteps(netId, death.AttackSteps, death.AttackNotes);
            // It died in an attack of which it says nothing: still in its wind-up (NoteAttack).
            else if (!death.Vanished && netId.AppliedSeq == death.LastState && death.Attack != death.LastState && AttackBeats.CountsForDeath(netId.Entity.fsm?.currentState))
                AttackBeats.TakeBackAll(netId, died: true);
            if (!quiet && !death.Vanished) GroundAims.Leaves(netId, netId.Entity.fsm?.currentState);
            if (!quiet && !death.Vanished) MakeUp(netId, death);
            if (netId.AppliedSeq == death.Attack) netId.HostRanLonger = death.AttackMs / 1000f - (Time.time - netId.AppliedAt);
            if (death.Placed) netId.HostDiedAt = new Vector2(death.X, death.Y);
            if (track != null) netId.LastTold = new Vector2(track.Entry.X, track.Entry.Y);
            Die(netId, death, quiet, Time.unscaledTime);
            // Also for one that went without dying: a dove was hit as it flew off, and its spark and sound waited for a body that was gone (enemies-creatures-1 2026-12-29_20-59-10, 67.8 s).
            if (quiet || netId.Entity.health == null) return;
            netId.FellPlace = HitLooks.PlaceOf(netId.Entity.health);
            netId.FellAt = Time.unscaledTime;
        }

        // Host and guest, from EnemyShots and EnemyThrows: an enemy has made a projectile, or thrown something. In a state that a blow or a fall puts it in, it
        // does not shoot: the shot is of the state before, however late it was made or announced. The host counts it there,
        // and a guest leaves it alone. In doubt a shot stays.
        internal static void Shot(Entity enemy, Component shot)
        {
            if (!_byFsm.TryGetValue(enemy.fsm, out var netId)) return;
            bool late = ShotTally.Ends(enemy.fsm.currentStateName);
            if (NetManager.IsHost)
            {
                netId.Shots.Add(late);
                return;
            }
            if (late) return;
            netId.Shots.Add(false);
            (netId.Made ??= new List<Component>()).Add(shot);
            // Dead on the host, and going on here for a moment (AttackComesFirst).
            if (_dying.TryGetValue(netId.Id, out var one)) TakeBackShots(netId, one.Death.LastState, one.Death.Shots);
        }

        // Guest, for the recording: what the copy has drawn beyond the host's shots goes out with the attack that ends now
        // (a frost archer that turned as it began). Written as taken back; the comparison still judges how long it was there.
        private static void NoteShardsThatGo(EnemyNetId netId, IState attack, int hostState, int hostShots)
        {
            if (netId.Made == null) return;
            for (int i = ShotCount.FirstTooMany(netId.AppliedSeq, hostState, hostShots); i < netId.Made.Count; i++)
            {
                var shot = netId.Made[i] as Projectile;
                if (shot != null && shot.gameObject.activeInHierarchy && ArcherVolley.StillOnTheBow(attack, shot))
                    SyncRecorder.ProjectileTakenBack(shot, netId.Entity);
            }
        }

        // Guest: the host's enemy is dead, or a blow ended its attack. What the copy here fired beyond its shots could hurt
        // nobody and is not there.
        // onlyTheStates: the attack went over into the next state. A shot that something else made around then can be one that the host's
        // enemy made in that next state, so it stays.
        private static void TakeBackShots(EnemyNetId netId, int hostState, int hostShots, bool onlyTheStates = false)
        {
            if (netId.Made == null) return;
            int others = 0;
            if (onlyTheStates)
                foreach (var shot in netId.Made)
                    if (!IsTheStates(netId, shot)) others++;
            for (int i = netId.Made.Count - 1; i >= ShotCount.FirstTooMany(netId.AppliedSeq, hostState, hostShots); i--)
            {
                var made = netId.Made[i];
                if (onlyTheStates && !IsTheStates(netId, made)) continue;
                if (onlyTheStates && !ShotCount.IsTooMany(netId.Made.Count, others, hostShots)) return;
                netId.Made.RemoveAt(i);
                if (made == null || !made.gameObject.activeInHierarchy) continue;
                if (made is Projectile shot)
                {
                    if (!ReferenceEquals(EnemyShots.OwnerOf(shot), netId.Entity)) continue;
                    if (SyncRecorder.On) SyncRecorder.ProjectileTakenBack(shot, netId.Entity);
                    ShotTakeBack.GoOut(shot, unmade: true);
                }
                else EnemyThrows.GoOut((ThrownItem)made);
                Plugin.Log.LogInfo($"[EnemySync] Took back a shot of {netId.Entity.name} that the host's enemy never made");
            }
        }

        private static bool IsTheStates(EnemyNetId netId, Component shot) => netId.MadeByState != null && netId.MadeByState.Contains(shot);

        /// <summary>Guest: it is dead on the host and had its armor to the end, and the copy here still finishes its attack.</summary>
        internal static bool DiedInArmor(Entity entity) =>
            _dying.Count > 0 && entity.GetComponent<EnemyNetId>() is EnemyNetId netId && _dying.TryGetValue(netId.Id, out var one) && ArmorWatch.StaysOn(netId.HostArmorOff, one.Death.ArmorFell);

        // Dead on the host, and the copy here still has to let off what the host's did (LateAttack).
        private struct Dying
        {
            public EnemyDeath Death;
            public float Since;
        }

        // The game's stopwatches move with the physics step, and each shot of a volley waits for a frame.
        private static float FrameSec => Time.fixedDeltaTime + 2 * Time.deltaTime;

        // One that strikes as it sets off has nothing more to wait for once it has. A wind knight was hit 1 ms after that, and the copy's wave with its snap
        // stood there for 60 ms (last-shots 2026-12-28_15-28-25, 511.7 s).
        private static float FrameSecOf(IState? attack) => attack != null && HasSetOff(attack) ? 0f : FrameSec;

        // Guest: the copy is in the part that the host's attack had last, and only what shows of it a frame later is missing. Else the next part has not begun.
        private static bool MissingPartHasBegun(EnemyNetId netId, int hostSteps)
        {
            var attack = netId.Entity.fsm?.currentState;
            return hostSteps > 0 ? StepsOf(netId, attack, out _) >= hostSteps : attack is Enemy.SkillState skill && HasLetOff(skill);
        }

        private static bool AttackComesFirst(EnemyDeath death)
        {
            if (!(death.Attack is byte attack) || !_byId.TryGetValue(death.Id, out var netId) || netId == null || netId.Entity.fsm == null) return false;
            bool runs = netId.AppliedSeq == attack && !netId.StateDone;
            if (!_tracks.TryGetValue(death.Id, out var track)) track = null;
            if (!runs && (track == null || !track.Awaits(attack))) return false;
            if (!_dying.TryGetValue(death.Id, out var one)) one = _dying[death.Id] = new Dying { Death = death, Since = Time.unscaledTime };
            // The death speaks of a later attack, so the host's was through with the one that runs here, and it waits for nothing more. A lancer that had leapt, thrown, struck and
            // died waited on in its wind-up for 0.3 s, and threw without its jump, dust and sound (last-shots-3 2026-12-30_10-36-59, 302.1 and 331.0 s).
            if (!runs && track!.WentOn(netId.AppliedSeq)) AttackBeats.KnowsItsEnd(netId);
            if (!runs && !netId.StateDone && LeapMustThrow(netId, track!) && LateAttack.ComesFirst(0, 1, WolMultiplayer.OwnActionPrediction.Played.Waited(one.Since, Time.unscaledTime))) return true;
            if (runs && (NothingMoreToThrow(netId, death.AttackSteps) || BeamIsOver(netId))) return false;
            if (runs) MageVolley.HostEnded(netId, death.AttackSteps);
            if (runs) netId.LastBlow?.DeathIsHere();
            if (runs && TakesItsFirstStep(netId, death.AttackMs / 1000f)) return true;
            if (runs && GroundAims.ComesFirst(netId, netId.Entity.fsm.currentState, blow: true, cameOff: true, WolMultiplayer.OwnActionPrediction.Played.Waited(one.Since, Time.unscaledTime))) return true;
            if (death.AttackSteps > 0)
                return runs ? StepsComeFirst(netId, death.AttackSteps, death.AttackNotes, death.AttackMs / 1000f, WolMultiplayer.OwnActionPrediction.Played.Waited(one.Since, Time.unscaledTime),
                        falls: death.LastState != attack || netId.Shots.Now >= death.Shots)
                    : LateAttack.ComesFirst(0, death.AttackSteps, WolMultiplayer.OwnActionPrediction.Played.Waited(one.Since, Time.unscaledTime));
            // An ordinary attack says exactly whether anything of it had come off (CameOff).
            bool nothingCame = runs && !death.LetOff && netId.Entity.fsm.currentState is Enemy.AttackState or Enemy.SkillState;
            return LateAttack.ComesFirst(runs ? Time.time - netId.AppliedAt : 0f, death.AttackMs / 1000f,
                LateAttack.FrameFor(nothingCame, runs ? FrameSecOf(netId.Entity.fsm.currentState) : FrameSec), WolMultiplayer.OwnActionPrediction.Played.Waited(one.Since, Time.unscaledTime));
        }

        private static void EndTheDying()
        {
            if (_parts.Any) ShowParts(_parts.Overdue(Time.unscaledTime, WolMultiplayer.OwnActionPrediction.Played));
            if (_dying.Count == 0) return;
            foreach (var one in new List<Dying>(_dying.Values))
            {
                try { ClientKill(one.Death, false); }
                catch (Exception e) { Pump.Fault("enemy death", e); }
            }
        }

        // Killed on the host before the copy here had its first frame: after a pause both messages come at once, and one
        // that a card brings lies there for a second. The game's "Dead" needs what an enemy gets in that frame.
        private struct Unborn
        {
            public EnemyNetId NetId;
            public EnemyDeath Death;
            public float Since;
            public int? Health; // the host's last word. The first frame fills it up, as it does on the host for a moment
        }

        private const float LongestUnborn = 3f; // then it is taken away without having been seen

        private static void EndTheUnborn()
        {
            if (_unborn.Count == 0) return;
            var all = _unborn.ToArray();
            _unborn.Clear();
            foreach (var one in all)
            {
                if (one.NetId == null) continue; // its room went, as when an arena is reset
                try { Die(one.NetId, one.Death, false, one.Since, one.Health); }
                catch (Exception e) { Pump.Fault("enemy death", e); }
            }
        }

        private const float FarDead = 1f; // closer than this the two bodies are left as they fell
        private const float BossFarDead = 0.1f; // a boss lies there for seconds, before everybody

        // The place in the news is that of the message: a boss stands still by then, another enemy slides on. Of one that died on a fast way the host says it apart (BeginsOnTheWay).
        private static bool DiedWhere(EnemyNetId netId, EnemyDeath death, out Vector2 place)
        {
            place = new Vector2(death.X, death.Y);
            if (!netId.Strike.Began((byte)(death.LastState + 1), out var word)) return death.Placed && netId.Entity is Boss;
            place = new Vector2(word.X, word.Y);
            return true;
        }

        private static void Die(EnemyNetId netId, EnemyDeath death, bool quiet, float since, int? health = null)
        {
            var entity = netId.Entity;

            // A boss always dies properly: its room waits for that to open the exit.
            bool started = entity.fsm != null && entity.fsm.currentState != null;
            bool gone = !started || ((quiet || death.Vanished) && !(entity is Boss));
            if (!gone && entity is Enemy young && young.currentGroup == null) // Enemy.Start gives it one
            {
                if (Time.unscaledTime - since < LongestUnborn)
                {
                    _unborn.Add(new Unborn { NetId = netId, Death = death, Since = since, Health = health ?? young.health?.CurrentHealthValue });
                    return;
                }
                gone = true;
            }
            if (gone)
            {
                if (!quiet && entity.fsm == null && WizardHelpers.End(entity)) return;
                if (entity is Enemy enemy)
                {
                    if (enemy.currentGroup != null) enemy.currentGroup.Remove(enemy.gameObject);
                    if (!death.Vanished) Level.enemiesDefeatedCount++; // otherwise counted by the dead state
                }
                LeftLit.GoesOutWith(entity);
                UnityEngine.Object.Destroy(entity.gameObject);
                return;
            }
            if (death.ArmorFell && !quiet) EnemyArmor.FallsBeforeDeath(entity);
            netId.HostDead = true;
            netId.Glides = false; // alive; as a dead one it begins anew below
            var from = (Vector2)entity.transform.position;
            bool teleports = Teleports(entity.fsm!.currentState);
            if (entity.health != null && (death.Killed || health != null)) entity.health.CurrentHealthValue = death.Killed ? 0 : health!.Value;
            if (entity is Enemy fallen)
            {
                NameKiller(entity, death);
                // The copy here was made from the host's message and knows of no summoner. A kill of a minion would
                // count here for DamageUpWithKills, the outfit that grows and the vampire set, and not on the host.
                if (death.Summoned) fallen.summoned = true;
            }
            if (death.Struck && entity is Seeker seeker)
            {
                if (death.Placed) SeekerSync.StandAsOnHost(seeker, new Vector2(death.X, death.Y), death.Heading);
                SeekerSync.GoOff(seeker);
            }
            // What the death shows and sounds comes from where the host's died; the body glides there after that. The end of a fire, earth or wind minion bursts by itself, before "Dead".
            var diedAt = from;
            bool told = !death.Struck && entity.fsm!.currentStateName != DeadStateName && DiedWhere(netId, death, out diedAt);
            if (told) PutBody(netId, diedAt);
            if (told) netId.DiedThere.Told(diedAt.x, diedAt.y, Time.frameCount);
            if (!death.Killed) WizardHelpers.End(entity);
            if (!netId.StateDone && entity.fsm!.currentState is Enemy.EnemyFallState)
            {
                // Where it fell, and there it stands still. The place in the news of its death is that of the body, which the blow that threw it into the pit takes along again as soon
                // as the fall is over: 3.8 units off on both guests (playthrough-earth 2026-12-29_20-50-34, 420.3 s).
                var fell = netId.LastTold ?? from;
                SparkOfTheFall(new Vector3(fell.x, fell.y, entity.transform.position.z));
            }
            if (entity.fsm!.currentStateName != DeadStateName)
            {
                var wave = WavePieces.Of(entity.fsm.currentState);
                Apply(netId, DeadStateName);
                WavePieces.HideIfStopped(wave, death.Pieces);
            }
            if (told && ((Vector2)entity.transform.position - diedAt).sqrMagnitude < 0.0001f) PutBody(netId, from); // unless the death itself put it elsewhere
            // No position comes after this. A dash that went on here while the news was under way ends where the host's did.
            var place = new Vector2(death.X, death.Y);
            var leap = !death.Struck && LeapStrike.IsInTheAir(entity) ? entity.GetComponent<ThrownItem>() : null;
            if (leap != null && death.Placed && LeapStrike.StaysAtItsStart(leap, place)) leap = null;
            // Which blow was the last can be another one here: the body slid another way, up to 2 units from the host's, and the wizard's knights still ran
            // at it (spells-chaos 2026-12-28_22-15-28, 179 s).
            var pushed = entity.rigidbody2D;
            if (death.Placed && !death.Struck && leap == null && pushed != null) pushed.velocity = new Vector2(death.SpeedX, death.SpeedY);
            float far = entity is Boss ? BossFarDead : FarDead;
            bool isFar = leap != null || death.Placed && (from - place).sqrMagnitude > far * far;
            if (isFar && teleports) PutBody(netId, place);
            else if (isFar)
            {
                var to = leap != null ? LeapStrike.PlaceOf(leap) : place;
                netId.Glides = true;
                _lastWays.Add(new GlidingBody { NetId = netId, Way = new LastWay(from.x, from.y, to.x, to.y), Leap = leap, Place = place, HeardAt = Time.realtimeSinceStartup });
            }
            if (netId.OutroWanted) entity.fsm.ChangeState(OutroStateName, false);
        }

        internal sealed class GlidingBody
        {
            public EnemyNetId? NetId;
            public LastWay Way;
            public ThrownItem? Leap; // the game lets a leap go on after a death, on every screen to the same goal
            public Vector2 Place;    // without one: where the host's lay
            public float HeardAt;    // when the death, or the last word about the body, was heard of: real time
        }

        private static readonly List<GlidingBody> _lastWays = new List<GlidingBody>(); // guest
        internal static List<GlidingBody> Gliding => _lastWays;

        private const float BodyApart = 0.3f;

        // Guest: see FallenBodies. One that has not died here yet hears of it in the next word.
        internal static void BodyLiesAt(DeadBody told)
        {
            if (!_fallen.TryGetValue(told.Id, out var netId) || netId == null || !netId.HostDead || netId.Entity == null || netId.Entity.rigidbody2D == null) return;
            var glides = _lastWays.Find(one => ReferenceEquals(one.NetId, netId));
            if (glides?.Leap != null)
            {
                if (!(netId.Entity is BasicMinion)) return; // it flies on to the same goal
                glides.Leap = null; // each screen rolls where a minion's comes down
            }
            netId.Entity.rigidbody2D.velocity = new Vector2(told.SpeedX, told.SpeedY);
            Vector2 from = netId.Entity.transform.position, place = new Vector2(told.X, told.Y);
            if (glides == null)
            {
                if ((from - place).sqrMagnitude <= BodyApart * BodyApart) return;
                _lastWays.Add(glides = new GlidingBody { NetId = netId });
                netId.Glides = true;
            }
            glides.Way = new LastWay(from.x, from.y, place.x, place.y);
            glides.Place = place;
            glides.HeardAt = Time.realtimeSinceStartup;
        }

        private static void GlideTheDead()
        {
            float now = Time.realtimeSinceStartup;
            for (int i = _lastWays.Count - 1; i >= 0; i--)
            {
                var one = _lastWays[i];
                if (one.NetId == null)
                {
                    _lastWays.RemoveAt(i);
                    continue;
                }
                var slides = one.NetId.Entity.rigidbody2D;
                if (one.Leap == null && slides != null) one.Place += slides.velocity * LastWay.Passed(one.HeardAt, now, Time.deltaTime);
                var to = one.Leap != null ? LeapStrike.PlaceOf(one.Leap) : one.Place;
                bool goesOn = one.Way.Step(LastWay.Passed(one.HeardAt, now, Time.unscaledDeltaTime), to.x, to.y);
                if (!goesOn && (one.Leap == null || one.Leap.throwComplete || !one.Leap.isActiveAndEnabled))
                {
                    one.NetId.Glides = false;
                    _lastWays.RemoveAt(i);
                }
                PutBody(one.NetId, new Vector2(one.Way.X, one.Way.Y));
            }
        }

        private static void PutBody(EnemyNetId netId, Vector2 place)
        {
            var body = netId.Entity.transform;
            body.position = new Vector3(place.x, place.y, body.position.z);
            if (netId.Body != null) netId.Body.position = place;
        }

        // As at the end of Enemy.EnemyFallState.Update. An enemy that falls into a pit dies as its fall ends, and the copy began to
        // fall a little later: the death mostly comes before the end of its own fall, which showed no spark then.
        private static void SparkOfTheFall(Vector3 at) =>
            PoolManager.GetPoolItem<HitSparkEmitter>().EmitSingle((HitSparkType)1, at, at + 2f * Vector3.down, null, null, 0f);

        // The game counts a defeat for the wizard whose blow it saw last. That can be another one on every screen, and a
        // burn does not hurt here at all. An outfit that grows, relics and arcana that wait shorter depended on it.
        private static void NameKiller(Entity entity, EnemyDeath death)
        {
            if (entity.health == null) return;
            var seen = entity.health.lastAttack; // others may hold it
            var blow = seen != null ? new AttackInfo(seen) : new AttackInfo();
            var killer = death.Killer.HasValue ? GameController.playerScripts[death.Killer.Value] : null;
            blow.entity = killer;
            blow.skillCategory = killer != null ? killer.skillCategory : "";
            blow.skillID = death.Arcana ?? "";
            blow.elementType = (ElementType)death.Element;
            entity.health.lastAttack = blow;
        }

        // What the host's enemy did right before it died can still wait here.
        // False: a state began or let off just now, and may not end in this frame (LateAttack.MayEnd).
        private static bool ShowLastState(int id, EnemyDeath death, bool letOff, byte notes)
        {
            if (!_tracks.TryGetValue(id, out var track) || !_byId.TryGetValue(id, out var netId) || netId == null
                || netId.Entity.fsm == null || netId.Entity.fsm.currentState == null) return true;
            try
            {
                track.HurryUp(Time.unscaledTime);
                TakeState(netId, track, Time.unscaledTime, dying: true);
                if (!LateAttack.MayEnd(netId.AppliedFrame, Time.frameCount)) return false;
                // It died in a later state that was too short for a message: what it ran here had come to its end.
                if (HasStarted(netId) && track.EndedBefore(netId.AppliedSeq, death.LastState) && BurstFirst(netId, track, null, death.Pieces)) return false;
                AttackTouchSync.ShowBeforeEnd(id);
                if (letOff && HasStarted(netId))
                {
                    ComeOff(netId);
                    EndRush(netId, notes);
                    LastSwingSounds(netId);
                }
            }
            catch (Exception e)
            {
                Pump.Fault("enemy's last state", e); // it dies all the same
                return true;
            }
            return LateAttack.MayEnd(netId.AppliedFrame, Time.frameCount);
        }

        private static bool MaybeDiag(string what, int count, string more)
        {
            if (Time.unscaledTime - _lastDiag < 2f) return false;
            _lastDiag = Time.unscaledTime;
            Plugin.Log.LogInfo($"[EnemySync] {what} {count} enemies (registry {_byId.Count}, " +
                               $"{SceneEnemySync.Describe()}){more}");
            return true;
        }
    }
}
